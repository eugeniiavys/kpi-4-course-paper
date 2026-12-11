"""Збагачення опублікованих локацій для «Повноти карток» (spec §4.7) — ідемпотентно, лише порожні поля.

Повнота картки = адреса + години роботи + хоча б одне фото. Кроки (усі за замовчуванням, вибір — --steps):
  wiki     Wikidata / uk.wikipedia: короткий опис (1–2 речення) у порожній description і фото, якщо його немає.
           OSM-локації — за тегом wikidata (Nominatim lookup), решта — за точною назвою статті, лише якщо
           координати статті в межах 1.5 км (3 км для парків і пам'яток) від точки.
  defaults Відкриті просто неба категорії (парк, оглядовий майданчик, пам'ятка, архітектура, пам'ятник,
           мистецький об'єкт, природа) з порожніми годинами → «24/7». Музеї, театри, заклади не чіпаються.
  hours    Години й адреса з уже закешованих відповідей Serper (data/serper/, кредити не витрачаються) — лише
           для закладу, що зіставився раніше (google_place_id).
  address  Nominatim: адреса самого OSM-об'єкта (lookup), інакше — reverse geocoding за координатами.
           Не частіше 1 запиту на 1.1 с, кеш у data/enrich/nominatim/.
  haiku    Claude Haiku: описи для решти локацій без опису, пачками по 20, строго за переданими полями.
           Спершу оцінка вартості (count_tokens, безкоштовно); зупинка, якщо оцінка > --max-cost.
           Кеш у data/enrich/haiku.json, фактичні витрати — у data/enrich/haiku_usage.json.
Фото: uploads/locations/<id>/wiki_1.<jpg|png>, шлях додається в кінець photo_paths. Схему не змінює.

Запуск:  scripts/.venv/Scripts/python scripts/enrich_locations.py [--steps wiki,defaults,hours,address,haiku]
         [--max-cost 0.30] [--dry-run]
"""
from __future__ import annotations

import argparse
import hashlib
import json
import math
import os
import re
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

from common import REPO_ROOT, USER_AGENT, connect, load_dotenv

CACHE_DIR = REPO_ROOT / "data" / "enrich"
SERPER_CACHE_DIR = REPO_ROOT / "data" / "serper"
UPLOADS_DIR = Path(os.environ.get("UPLOADS_DIR", REPO_ROOT / "uploads"))

NOMINATIM_URL = "https://nominatim.openstreetmap.org"
NOMINATIM_DELAY_S = 1.1
WIKIDATA_URL = "https://www.wikidata.org/w/api.php"
WIKI_SUMMARY_URL = "https://uk.wikipedia.org/api/rest_v1/page/summary/"

OPEN_AIR_CATEGORIES = ("park", "viewpoint", "landmark", "architecture", "monument", "artwork", "nature")
LARGE_CATEGORIES = ("park", "landmark", "nature")
WIKI_MATCH_RADIUS_M = 1500
WIKI_LARGE_RADIUS_M = 3000
MAX_PHOTO_BYTES = 10 * 1024 * 1024
# Стандартна ширина мініатюр Wikimedia: інші розміри й оригінали віддаються з 429.
WIKI_PHOTO_WIDTH = 960

HAIKU_MODEL = "claude-haiku-5-5"
HAIKU_PRICE_IN, HAIKU_PRICE_OUT = 0.10, 0.50  # $ за 1 млн токенів
HAIKU_BATCH = 20
# Орієнтовний вихід на одну локацію (опис + JSON + міркування при effort=low).
HAIKU_EST_OUTPUT_PER_ITEM = 150

DAY_CODES = ["Mo", "Tu", "We", "Th", "Fr", "Sa", "Su"]
SERPER_DAYS = {"понеділок": 0, "вівторок": 1, "середа": 2, "четвер": 3, "пʼятниця": 4, "п'ятниця": 4,
               "субота": 5, "неділя": 6}


def http_json(url: str, timeout: int = 30) -> dict | list | None:
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=timeout) as response:
            return json.loads(response.read())
    except urllib.error.HTTPError as error:
        if error.code == 404:
            return None
        print(f"  HTTP {error.code}: {url[:120]}")
        return None
    except (urllib.error.URLError, TimeoutError, json.JSONDecodeError) as error:
        print(f"  Помилка запиту ({error}): {url[:120]}")
        return None


def distance_m(lat1: float, lng1: float, lat2: float, lng2: float) -> float:
    r = 6_371_000
    p1, p2 = math.radians(lat1), math.radians(lat2)
    dp, dl = p2 - p1, math.radians(lng2 - lng1)
    a = math.sin(dp / 2) ** 2 + math.cos(p1) * math.cos(p2) * math.sin(dl / 2) ** 2
    return 2 * r * math.asin(math.sqrt(a))


def load_locations(cur) -> list[dict]:
    cur.execute(
        """
        SELECT l.id::text, l.name, l.category_code, c.name_uk, d.name_uk, l.address, l.opening_hours, l.description,
               cardinality(l.photo_paths), l.osm_type, l.osm_id, l.google_place_id,
               ST_Y(l.point::geometry), ST_X(l.point::geometry),
               COALESCE((SELECT array_agg(t.tag_code ORDER BY t.tag_code) FROM location_tags t WHERE t.location_id = l.id), '{}')
        FROM locations l
        JOIN categories c ON c.code = l.category_code
        JOIN districts d ON d.code = l.district_code
        WHERE l.status = 'Published'
        ORDER BY l.name
        """
    )
    keys = ("id", "name", "category", "category_uk", "district_uk", "address", "hours", "description",
            "photos", "osm_type", "osm_id", "place_id", "lat", "lng", "tags")
    return [dict(zip(keys, row)) for row in cur.fetchall()]


def blank(value: str | None) -> bool:
    return not (value or "").strip()


class Nominatim:
    """Nominatim з дисковим кешем і паузою ≥ 1.1 с між мережевими запитами (політика OSMF)."""

    def __init__(self) -> None:
        self.dir = CACHE_DIR / "nominatim"
        self.dir.mkdir(parents=True, exist_ok=True)
        self.last_call = 0.0
        self.calls = 0

    def _get(self, key: str, url: str):
        path = self.dir / f"{hashlib.sha1(key.encode()).hexdigest()}.json"
        if path.exists():
            return json.loads(path.read_text(encoding="utf-8"))
        wait = NOMINATIM_DELAY_S - (time.monotonic() - self.last_call)
        if wait > 0:
            time.sleep(wait)
        data = http_json(url)
        self.last_call = time.monotonic()
        self.calls += 1
        if data is not None:
            path.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
        return data

    def lookup(self, osm_refs: list[str]) -> dict[str, dict]:
        """osm_refs — «N123», «W456», «R789»; до 50 за запит. Повертає {ref: результат}."""
        result = {}
        for i in range(0, len(osm_refs), 50):
            chunk = sorted(osm_refs[i:i + 50])
            query = urllib.parse.urlencode({"osm_ids": ",".join(chunk), "format": "jsonv2", "addressdetails": 1,
                                            "extratags": 1, "accept-language": "uk"})
            for item in self._get("lookup:" + ",".join(chunk), f"{NOMINATIM_URL}/lookup?{query}") or []:
                result[item["osm_type"][0].upper() + str(item["osm_id"])] = item
        return result

    def reverse(self, lat: float, lng: float) -> dict | None:
        query = urllib.parse.urlencode({"lat": f"{lat:.6f}", "lon": f"{lng:.6f}", "format": "jsonv2", "zoom": 18,
                                        "addressdetails": 1, "accept-language": "uk"})
        return self._get(f"reverse:{lat:.6f},{lng:.6f}", f"{NOMINATIM_URL}/reverse?{query}")


def osm_ref(loc: dict) -> str | None:
    return f"{loc['osm_type'][0].upper()}{loc['osm_id']}" if loc["osm_type"] else None


def format_address(item: dict | None) -> str | None:
    """«вулиця Хрещатик, 2» з addressdetails; без вулиці — None (назва парку чи району адресою не є)."""
    if not item:
        return None
    address = item.get("address") or {}
    street = address.get("road") or address.get("pedestrian") or address.get("square")
    if not street:
        return None
    number = address.get("house_number")
    return f"{street}, {number}" if number else street


# ---------- wiki ----------

def wiki_summary(title: str) -> dict | None:
    """Анотація статті uk.wikipedia; у кеш — лише остаточні відповіді (200 або 404), 429/5xx повторюються з паузою."""
    cache = CACHE_DIR / "wiki" / f"{hashlib.sha1(title.encode()).hexdigest()}.json"
    if cache.exists():
        data = json.loads(cache.read_text(encoding="utf-8"))
        return data or None
    cache.parent.mkdir(parents=True, exist_ok=True)
    url = WIKI_SUMMARY_URL + urllib.parse.quote(title.replace(" ", "_"), safe="")
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "application/json"})
    for attempt in range(5):
        try:
            with urllib.request.urlopen(request, timeout=30) as response:
                data = json.loads(response.read())
            break
        except urllib.error.HTTPError as error:
            if error.code == 404:
                data = {}
                break
            time.sleep(5 * (attempt + 1))
        except (urllib.error.URLError, TimeoutError, json.JSONDecodeError):
            time.sleep(5 * (attempt + 1))
    else:
        print(f"  Wikipedia недоступна для «{title}» — пропущено, без кешу")
        return None
    cache.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
    time.sleep(0.5)
    return data or None


def wikidata_titles(qids: list[str]) -> dict[str, str]:
    """Q-id → назва статті в uk.wikipedia (пакетами по 50, з кешем)."""
    cache_path = CACHE_DIR / "wikidata_ukwiki.json"
    cache = json.loads(cache_path.read_text(encoding="utf-8")) if cache_path.exists() else {}
    missing = [q for q in qids if q not in cache]
    for i in range(0, len(missing), 50):
        chunk = missing[i:i + 50]
        query = urllib.parse.urlencode({"action": "wbgetentities", "ids": "|".join(chunk), "props": "sitelinks",
                                        "sitefilter": "ukwiki", "format": "json"})
        data = http_json(f"{WIKIDATA_URL}?{query}") or {}
        for qid in chunk:
            link = ((data.get("entities") or {}).get(qid) or {}).get("sitelinks", {}).get("ukwiki")
            cache[qid] = link["title"] if link else ""
        time.sleep(0.5)
    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    cache_path.write_text(json.dumps(cache, ensure_ascii=False, indent=1), encoding="utf-8")
    return {q: cache.get(q, "") for q in qids}


def short_extract(text: str, limit: int = 350) -> str:
    """Перші 1–2 речення статті, не довше за limit символів."""
    text = re.sub(r"\s+", " ", re.sub(r"\([^()]*\)", "", text)).replace(" ,", ",").strip()
    sentences = re.split(r"(?<=[.!?])\s+(?=[А-ЯІЇЄҐA-Z0-9«])", text)
    result = sentences[0]
    if len(sentences) > 1 and len(result) + len(sentences[1]) + 1 <= limit:
        result += " " + sentences[1]
    return result if len(result) <= limit else result[:limit].rsplit(" ", 1)[0] + "…"


def wiki_image_url(summary: dict) -> str | None:
    thumb = (summary.get("thumbnail") or {}).get("source")
    if thumb and "/thumb/" in thumb:
        return re.sub(r"/\d+px-", f"/{WIKI_PHOTO_WIDTH}px-", thumb)
    return thumb


def download_photo(url: str) -> tuple[bytes, str] | None:
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT})
    try:
        with urllib.request.urlopen(request, timeout=60) as response:
            data = response.read(MAX_PHOTO_BYTES + 1)
    except (urllib.error.URLError, TimeoutError) as error:
        print(f"  Фото не завантажено ({error})")
        return None
    # Wikimedia обмежує частоту завантажень файлів.
    time.sleep(1.5)
    if len(data) > MAX_PHOTO_BYTES:
        return None
    if data.startswith(b"\xff\xd8\xff"):
        return data, "jpg"
    if data.startswith(b"\x89PNG\r\n\x1a\n"):
        return data, "png"
    return None


def step_wiki(cur, locations: list[dict], nominatim: Nominatim, dry_run: bool) -> dict:
    stats = {"descriptions": 0, "photos": 0}
    targets = [l for l in locations if blank(l["description"]) or l["photos"] == 0]
    looked_up = nominatim.lookup([r for r in (osm_ref(l) for l in targets) if r])
    qids = {}
    for loc in targets:
        tags = (looked_up.get(osm_ref(loc) or "") or {}).get("extratags") or {}
        if re.fullmatch(r"Q\d+", tags.get("wikidata", "")):
            qids[loc["id"]] = tags["wikidata"]
    titles = wikidata_titles(sorted(set(qids.values())))

    for loc in targets:
        title = titles.get(qids.get(loc["id"], ""), "")
        by_wikidata = bool(title)
        if not title:
            title = re.sub(r"\s*\([^()]*\)", "", loc["name"]).strip()
        summary = wiki_summary(title)
        if not summary or summary.get("type") != "standard":
            continue
        if not by_wikidata:
            coords = summary.get("coordinates")
            radius = WIKI_LARGE_RADIUS_M if loc["category"] in LARGE_CATEGORIES else WIKI_MATCH_RADIUS_M
            if not coords or distance_m(loc["lat"], loc["lng"], coords["lat"], coords["lon"]) > radius:
                continue

        if blank(loc["description"]) and summary.get("extract"):
            description = short_extract(summary["extract"])
            if not dry_run:
                cur.execute("UPDATE locations SET description = %s, updated_at = now() WHERE id = %s AND "
                            "coalesce(btrim(description), '') = ''", (description, loc["id"]))
            loc["description"] = description
            stats["descriptions"] += 1

        if loc["photos"] == 0 and (url := wiki_image_url(summary)):
            photo = None if dry_run else download_photo(url)
            if photo or dry_run:
                if photo:
                    data, extension = photo
                    target = UPLOADS_DIR / "locations" / loc["id"]
                    target.mkdir(parents=True, exist_ok=True)
                    (target / f"wiki_1.{extension}").write_bytes(data)
                    cur.execute("UPDATE locations SET photo_paths = array_append(photo_paths, %s), updated_at = now() "
                                "WHERE id = %s AND cardinality(photo_paths) = 0",
                                (f"locations/{loc['id']}/wiki_1.{extension}", loc["id"]))
                loc["photos"] = 1
                stats["photos"] += 1
    return stats


# ---------- defaults / hours ----------

def step_defaults(cur, locations: list[dict], dry_run: bool) -> dict:
    targets = [l for l in locations if l["category"] in OPEN_AIR_CATEGORIES and blank(l["hours"])]
    if not dry_run and targets:
        cur.execute("UPDATE locations SET opening_hours = '24/7', updated_at = now() "
                    "WHERE id = ANY(%s::uuid[]) AND coalesce(btrim(opening_hours), '') = ''",
                    ([l["id"] for l in targets],))
    for loc in targets:
        loc["hours"] = "24/7"
    return {"hours_24_7": len(targets)}


def serper_hours_to_osm(hours: dict[str, str]) -> str | None:
    """{"понеділок": "10:00–22:00", …} → «Mo-Fr 10:00-22:00; Sa,Su 11:00-20:00». Невідомий формат → None."""
    week: list[str | None] = [None] * 7
    for day, value in hours.items():
        index = SERPER_DAYS.get(day.strip().lower())
        if index is None:
            return None
        value = value.strip().lower()
        if "цілодобово" in value or "24 години" in value:
            week[index] = "00:00-24:00"
        elif "зачинено" in value or "closed" in value:
            week[index] = "off"
        else:
            spans = re.findall(r"(\d{1,2}):(\d{2})\s*[–-]\s*(\d{1,2}):(\d{2})", value)
            if not spans:
                return None
            week[index] = ",".join(f"{int(a):02d}:{b}-{int(c):02d}:{d}" for a, b, c, d in spans)
    if any(v is None for v in week):
        return None
    if all(v == "00:00-24:00" for v in week):
        return "24/7"
    rules, start = [], 0
    for i in range(1, 8):
        if i == 7 or week[i] != week[start]:
            days = DAY_CODES[start] if i - 1 == start else f"{DAY_CODES[start]}-{DAY_CODES[i - 1]}"
            rules.append(f"{days} {week[start]}")
            start = i
    return "; ".join(rules)


def serper_address(value: str | None) -> str | None:
    """«вулиця Хрещатик, 2, Київ, Україна, 01001» → «вулиця Хрещатик, 2»."""
    if not value:
        return None
    parts = [p.strip() for p in value.split(",")]
    while parts and (re.fullmatch(r"\d{5}", parts[-1]) or parts[-1] in ("Україна", "Київ", "Київська область")):
        parts.pop()
    # Google іноді ставить номер будинку ще й на початок: «2A, вулиця Василя Касіяна, 2А».
    if len(parts) > 2 and re.fullmatch(r"\d+\s*[\w/-]{0,3}", parts[0]):
        parts.pop(0)
    return ", ".join(parts) or None


def step_hours(cur, locations: list[dict], dry_run: bool) -> dict:
    hours_filled = address_filled = 0
    for loc in locations:
        if (not blank(loc["hours"]) and not blank(loc["address"])) or not loc["place_id"]:
            continue
        cache = SERPER_CACHE_DIR / f"{loc['id']}.json"
        if not cache.exists():
            continue
        places = json.loads(cache.read_text(encoding="utf-8")).get("places") or []
        place = next((p for p in places if p.get("placeId") == loc["place_id"]), None)
        if not place:
            continue
        hours = serper_hours_to_osm(place["openingHours"]) if blank(loc["hours"]) and place.get("openingHours") else None
        address = serper_address(place.get("address")) if blank(loc["address"]) else None
        if hours:
            if not dry_run:
                cur.execute("UPDATE locations SET opening_hours = %s, updated_at = now() WHERE id = %s",
                            (hours, loc["id"]))
            loc["hours"] = hours
            hours_filled += 1
        if address:
            if not dry_run:
                cur.execute("UPDATE locations SET address = %s, updated_at = now() WHERE id = %s",
                            (address[:300], loc["id"]))
            loc["address"] = address
            address_filled += 1
    return {"hours_from_serper_cache": hours_filled, "addresses_from_serper_cache": address_filled}


# ---------- address ----------

def step_address(cur, locations: list[dict], nominatim: Nominatim, dry_run: bool) -> dict:
    targets = [l for l in locations if blank(l["address"])]
    looked_up = nominatim.lookup([r for r in (osm_ref(l) for l in targets) if r])
    filled = 0
    for n, loc in enumerate(targets, 1):
        address = format_address(looked_up.get(osm_ref(loc) or ""))
        if not address:
            address = format_address(nominatim.reverse(loc["lat"], loc["lng"]))
        if address:
            if not dry_run:
                cur.execute("UPDATE locations SET address = %s, updated_at = now() WHERE id = %s AND "
                            "coalesce(btrim(address), '') = ''", (address[:300], loc["id"]))
            loc["address"] = address
            filled += 1
        if n % 50 == 0:
            print(f"  адреси: {n}/{len(targets)}")
    return {"addresses": filled, "nominatim_requests": nominatim.calls}


# ---------- haiku ----------

HAIKU_SYSTEM = (
    "Ти пишеш короткі описи місць Києва для каталогу дозвілля. Для кожної локації — 1–2 речення українською "
    "(до 220 символів). Спирайся ЛИШЕ на передані поля: назва, категорія, район, адреса, теги атмосфери. "
    "Не вигадуй цін, годин роботи, дат, історичних фактів, імен архітекторів чи меню. Якщо назва сама нічого "
    "не говорить, опиши, чим місце може бути цікаве для прогулянки з огляду на категорію й розташування. "
    "Без реклами, оцінок «найкращий» і емодзі. Поверни відповідь строго за JSON-схемою, id — як у вхідних даних."
)
HAIKU_SCHEMA = {
    "type": "object",
    "properties": {"items": {"type": "array", "items": {
        "type": "object",
        "properties": {"id": {"type": "integer"}, "description": {"type": "string"}},
        "required": ["id", "description"], "additionalProperties": False}}},
    "required": ["items"], "additionalProperties": False,
}

TAG_NAMES = {"art": "мистецтво", "cozy": "затишно", "educational": "пізнавально", "hidden_gem": "маловідоме",
             "historic": "історичне", "instagrammable": "фотогенічне", "introvert": "для інтровертів",
             "live_music": "жива музика", "lively": "жваво", "loud": "гучно", "quiet": "тихо",
             "romantic": "романтично", "with_kids": "з дітьми"}


def haiku_payload(batch: list[dict]) -> str:
    rows = [{"id": i, "назва": l["name"], "категорія": l["category_uk"], "район": l["district_uk"],
             "адреса": l["address"] or None, "атмосфера": [TAG_NAMES.get(t, t) for t in l["tags"]] or None}
            for i, l in enumerate(batch)]
    return json.dumps(rows, ensure_ascii=False)


def fields_key(loc: dict) -> str:
    raw = json.dumps([loc["name"], loc["category"], loc["district_uk"], loc["address"], loc["tags"]], ensure_ascii=False)
    return hashlib.sha1(raw.encode()).hexdigest()


def step_haiku(cur, locations: list[dict], max_cost: float, dry_run: bool) -> dict:
    import anthropic

    cache_path = CACHE_DIR / "haiku.json"
    usage_path = CACHE_DIR / "haiku_usage.json"
    cache = json.loads(cache_path.read_text(encoding="utf-8")) if cache_path.exists() else {}
    usage = json.loads(usage_path.read_text(encoding="utf-8")) if usage_path.exists() else \
        {"input_tokens": 0, "output_tokens": 0, "cost_usd": 0.0, "requests": 0}

    targets = [l for l in locations if blank(l["description"])]
    from_cache = [l for l in targets if (c := cache.get(l["id"])) and c["key"] == fields_key(l)]
    todo = [l for l in targets if l not in from_cache]
    batches = [todo[i:i + HAIKU_BATCH] for i in range(0, len(todo), HAIKU_BATCH)]

    client = anthropic.Anthropic()
    est_cost = 0.0
    if batches:
        tokens_in = sum(client.messages.count_tokens(
            model=HAIKU_MODEL, system=HAIKU_SYSTEM,
            messages=[{"role": "user", "content": haiku_payload(b)}]).input_tokens + 300 for b in batches)
        tokens_out = len(todo) * HAIKU_EST_OUTPUT_PER_ITEM
        est_cost = (tokens_in * HAIKU_PRICE_IN + tokens_out * HAIKU_PRICE_OUT) / 1_000_000
    print(f"  Haiku: без опису {len(targets)}, з кешу {len(from_cache)}, до генерації {len(todo)} "
          f"({len(batches)} запитів), оцінка ${est_cost:.4f} (ліміт ${max_cost:.2f})")
    if est_cost > max_cost:
        print("  Оцінка перевищує --max-cost — генерацію пропущено")
        batches = []
    if dry_run:
        batches = []

    run_cost = 0.0
    for n, batch in enumerate(batches, 1):
        if run_cost >= max_cost:
            print("  Досягнуто --max-cost — зупинка")
            break
        response = client.messages.create(
            model=HAIKU_MODEL, max_tokens=8000, system=HAIKU_SYSTEM,
            output_config={"effort": "low", "format": {"type": "json_schema", "schema": HAIKU_SCHEMA}},
            messages=[{"role": "user", "content": haiku_payload(batch)}],
        )
        cost = (response.usage.input_tokens * HAIKU_PRICE_IN + response.usage.output_tokens * HAIKU_PRICE_OUT) / 1_000_000
        run_cost += cost
        usage["input_tokens"] += response.usage.input_tokens
        usage["output_tokens"] += response.usage.output_tokens
        usage["cost_usd"] = round(usage["cost_usd"] + cost, 6)
        usage["requests"] += 1
        if response.stop_reason != "end_turn":
            print(f"  Пачка {n}: stop_reason={response.stop_reason} — пропущено")
            continue
        text = next(b.text for b in response.content if b.type == "text")
        for item in json.loads(text)["items"]:
            if 0 <= item["id"] < len(batch) and item["description"].strip():
                loc = batch[item["id"]]
                cache[loc["id"]] = {"key": fields_key(loc), "description": item["description"].strip()}
        CACHE_DIR.mkdir(parents=True, exist_ok=True)
        cache_path.write_text(json.dumps(cache, ensure_ascii=False, indent=1), encoding="utf-8")
        usage_path.write_text(json.dumps(usage, indent=1), encoding="utf-8")
        print(f"  Пачка {n}/{len(batches)}: ${cost:.4f}")

    written = 0
    if not dry_run:
        for loc in targets:
            if (c := cache.get(loc["id"])) and c["key"] == fields_key(loc):
                cur.execute("UPDATE locations SET description = %s, updated_at = now() WHERE id = %s AND "
                            "coalesce(btrim(description), '') = ''", (c["description"], loc["id"]))
                written += 1
    return {"descriptions": written, "run_cost_usd": round(run_cost, 4), "total_cost_usd": usage["cost_usd"]}


# ---------- main ----------

def completeness(cur) -> str:
    cur.execute(
        """
        SELECT count(*),
               count(*) FILTER (WHERE coalesce(btrim(address), '') <> '' AND coalesce(btrim(opening_hours), '') <> ''
                                  AND cardinality(photo_paths) > 0),
               count(*) FILTER (WHERE coalesce(btrim(address), '') = ''),
               count(*) FILTER (WHERE coalesce(btrim(opening_hours), '') = ''),
               count(*) FILTER (WHERE cardinality(photo_paths) = 0),
               count(*) FILTER (WHERE coalesce(btrim(description), '') = '')
        FROM locations WHERE status = 'Published'
        """
    )
    total, full, no_addr, no_hours, no_photo, no_descr = cur.fetchone()
    return (f"повнота {100 * full / max(total, 1):.1f}% ({full}/{total}); без адреси {no_addr}, "
            f"без годин {no_hours}, без фото {no_photo}, без опису {no_descr}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--steps", default="wiki,defaults,hours,address,haiku")
    parser.add_argument("--max-cost", type=float, default=0.30, help="ліміт витрат на Haiku за запуск, $")
    parser.add_argument("--dry-run", action="store_true", help="лише показати, що буде змінено")
    args = parser.parse_args()
    steps = [s.strip() for s in args.steps.split(",") if s.strip()]
    load_dotenv()
    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    nominatim = Nominatim()

    with connect() as conn, conn.cursor() as cur:
        print("До: " + completeness(cur))
        locations = load_locations(cur)
        for step in steps:
            if step == "wiki":
                result = step_wiki(cur, locations, nominatim, args.dry_run)
            elif step == "defaults":
                result = step_defaults(cur, locations, args.dry_run)
            elif step == "hours":
                result = step_hours(cur, locations, args.dry_run)
            elif step == "address":
                result = step_address(cur, locations, nominatim, args.dry_run)
            elif step == "haiku":
                result = step_haiku(cur, locations, args.max_cost, args.dry_run)
            else:
                raise SystemExit(f"Невідомий крок: {step}")
            conn.commit()
            print(f"{step}: {result}")
        print(("Після (dry-run, без змін): " if args.dry_run else "Після: ") + completeness(cur))


if __name__ == "__main__":
    main()
