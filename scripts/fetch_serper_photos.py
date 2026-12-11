"""Фото закладів через Serper.dev — один раз і назавжди (spec §4.9).

Serper викликається ЛИШЕ цим скриптом (ніколи на показі сторінок чи в тестах).
Безкоштовно 2 500 кредитів, запит Maps — 3 кредити; лічильник — settings.serper.credits_used,
зупинка на settings.serper.credits_limit (за замовчуванням 2 400).

Для кожної локації з порожнім photo_paths і serper_status IS NULL (по одному запиту):
1. POST https://google.serper.dev/maps  {q: "<назва> <адреса> Київ", ll: "@lat,lng,17z", hl: uk, gl: ua}
2. Зіставлення: ≤ 100 м і схожа назва (нормалізована схожість ≥ 0.5) або ≤ 300 м і майже однакова
   назва (≥ 0.9, для великих об'єктів; погоджено 10.12.2026); кілька — найближчий.
3. Фото: thumbnailUrl лише з lh3.googleusercontent.com (Street View пропускаємо), збільшений розмір.
4. Завантаження в uploads/locations/<id>/serper_1.jpg і додавання в кінець photo_paths.
5. google_place_id, serper_status, serper_lookup_at.

Порядок: спершу кураторські (Manual) локації, потім ті, що частіше трапляються в сценаріях,
потім категорії food → culture → nightlife → history. Фото шукаються лише для published-локацій.

--verify — перевірка pending OSM-локацій (spec §4.4d): збіг у Google Maps ≤ 100 м зі схожою назвою →
published (і фото, якщо є), немає збігу або «закрито назавжди» → rejected. Черга пріоритетна й рівномірна:
по колу між кошиками (район × інтерес), у кошику — спершу змінені в OSM з 2023 р. і з найбільшою кількістю
контактних полів. Усього не більше VERIFY_TOTAL_LIMIT перевірок і не менше CREDITS_RESERVE кредитів у запасі.

Запуск:  scripts/.venv/Scripts/python scripts/fetch_serper_photos.py [--limit 200] [--retry] [--dry-run]
         scripts/.venv/Scripts/python scripts/fetch_serper_photos.py --verify [--limit 100] [--dry-run]
         scripts/.venv/Scripts/python scripts/fetch_serper_photos.py --hours [--limit 200]   # і локації без годин чи адреси
         scripts/.venv/Scripts/python scripts/fetch_serper_photos.py --images [--limit 50]   # Google Images, 1 кредит
"""
from __future__ import annotations

import argparse
import json
import math
import os
import re
import sys
import urllib.error
import urllib.request
from pathlib import Path

from common import REPO_ROOT, USER_AGENT, connect, load_dotenv

SERPER_URL = "https://google.serper.dev/maps"
SERPER_IMAGES_URL = "https://google.serper.dev/images"
IMAGES_CACHE_DIR = REPO_ROOT / "data" / "serper" / "images"
# Пошук картинок — 1 кредит; беремо лише зображення, у підписі якого впізнається назва локації.
IMAGES_CREDITS_PER_REQUEST = 1
IMAGES_MIN_WIDTH = 500
IMAGES_TITLE_SIMILARITY = 0.5
UPLOADS_DIR = Path(os.environ.get("UPLOADS_DIR", REPO_ROOT / "uploads"))
# Сирі відповіді Serper: повторне зіставлення (--retry) бере їх звідси й не витрачає кредити.
CACHE_DIR = REPO_ROOT / "data" / "serper"
CREDITS_PER_REQUEST = 3
MATCH_RADIUS_M = 100
MATCH_SIMILARITY = 0.5
# Великі об'єкти (Лавра, парки, зоопарк): пін Google далі від нашої точки, але назва майже та сама.
STRONG_RADIUS_M = 300
STRONG_SIMILARITY = 0.9
MAX_PHOTO_BYTES = 10 * 1024 * 1024
PHOTO_HOST = "lh3.googleusercontent.com"
PHOTO_SIZE_SUFFIX = "=w800-h600-k-no"
# Квота перевірки pending: ~500 запитів, щоб ~600 кредитів лишилось на тести й демо (погоджено 10.12.2026).
VERIFY_TOTAL_LIMIT = 500
CREDITS_RESERVE = 600
CLOSED_MARKERS = ("закрито назавжди", "назавжди закрито", "permanently closed")
# Великі об'єкти: пін Google може бути далеко від точки OSM (центр полігона), тож радіус більший,
# а «не знайшли» — ще не доказ, що місця немає: такі лишаються pending.
LARGE_CATEGORIES = ("park", "viewpoint", "landmark")
MAX_FAILED_IN_ROW = 5
LARGE_MATCH_RADIUS_M = 800


def distance_m(lat1: float, lng1: float, lat2: float, lng2: float) -> float:
    r = 6_371_000
    p1, p2 = math.radians(lat1), math.radians(lat2)
    dp, dl = p2 - p1, math.radians(lng2 - lng1)
    a = math.sin(dp / 2) ** 2 + math.cos(p1) * math.cos(p2) * math.sin(dl / 2) ** 2
    return 2 * r * math.asin(math.sqrt(a))


def get_setting(cur, key: str, default: float) -> float:
    cur.execute("SELECT value::text FROM settings WHERE key = %s", (key,))
    row = cur.fetchone()
    return float(json.loads(row[0])) if row else default


def add_credits(cur, used: int) -> None:
    cur.execute(
        """
        INSERT INTO settings (key, value) VALUES ('serper.credits_used', to_jsonb(%s::int))
        ON CONFLICT (key) DO UPDATE
          SET value = to_jsonb((settings.value::text)::int + %s), updated_at = now()
        """,
        (used, used),
    )


def serper_search(api_key: str, name: str, address: str | None, lat: float, lng: float) -> dict:
    body = json.dumps({
        "q": " ".join(part for part in (name, address, "Київ") if part),
        "ll": f"@{lat},{lng},17z",
        "hl": "uk",
        "gl": "ua",
    }).encode()
    request = urllib.request.Request(
        SERPER_URL, data=body, method="POST",
        headers={"X-API-KEY": api_key, "Content-Type": "application/json", "User-Agent": USER_AGENT},
    )
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.loads(response.read())


def serper_images(api_key: str, query: str) -> dict:
    """Google Images (/images, 1 кредит) — для локацій, яким /maps не дав фото."""
    body = json.dumps({"q": query, "hl": "uk", "gl": "ua"}).encode()
    request = urllib.request.Request(
        SERPER_IMAGES_URL, data=body, method="POST",
        headers={"X-API-KEY": api_key, "Content-Type": "application/json", "User-Agent": USER_AGENT},
    )
    with urllib.request.urlopen(request, timeout=30) as response:
        return json.loads(response.read())


def process_images(conn, api_key: str, location: tuple) -> str:
    """Фото з Google Images для локації без фото; підпис картинки має містити назву (pg_trgm). Одна транзакція."""
    location_id, name = location[0], location[1]
    query_name = re.sub(r"\s*\([^()]*\)", "", name).strip()
    with conn.cursor() as cur:
        cache_file = IMAGES_CACHE_DIR / f"{location_id}.json"
        try:
            if cache_file.exists():
                data = json.loads(cache_file.read_text(encoding="utf-8"))
            else:
                data = serper_images(api_key, f"{query_name} Київ")
                IMAGES_CACHE_DIR.mkdir(parents=True, exist_ok=True)
                cache_file.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
                add_credits(cur, int(data.get("credits") or IMAGES_CREDITS_PER_REQUEST))
        except (urllib.error.URLError, TimeoutError, json.JSONDecodeError) as error:
            print(f"  помилка запиту: {error}")
            if isinstance(error, urllib.error.HTTPError) or not isinstance(error, urllib.error.URLError):
                add_credits(cur, IMAGES_CREDITS_PER_REQUEST)
            conn.commit()
            return "Failed"

        status = "NoPhoto"
        for image in data.get("images") or []:
            if (image.get("imageWidth") or 0) < IMAGES_MIN_WIDTH or not image.get("imageUrl"):
                continue
            cur.execute("SELECT word_similarity(lower(%s), lower(%s))", (query_name, image.get("title") or ""))
            if cur.fetchone()[0] < IMAGES_TITLE_SIMILARITY:
                continue
            photo = download_image(image["imageUrl"])
            if photo is None:
                continue
            target = UPLOADS_DIR / "locations" / str(location_id)
            target.mkdir(parents=True, exist_ok=True)
            extension = "png" if photo.startswith(b"\x89PNG") else "jpg"
            (target / f"serper_img_1.{extension}").write_bytes(photo)
            cur.execute(
                "UPDATE locations SET photo_paths = array_append(photo_paths, %s), updated_at = now() "
                "WHERE id = %s AND cardinality(photo_paths) = 0",
                (f"locations/{location_id}/serper_img_1.{extension}", location_id),
            )
            print(f"    ← {image.get('domain')}: {image.get('title')}")
            status = "Found"
            break
    conn.commit()
    return status


def larger_photo_url(url: str) -> str:
    """lh3-мініатюра → більший розмір: замінюємо суфікс «=w…-h…» або додаємо свій."""
    if re.search(r"=[^/]*$", url):
        return re.sub(r"=[^/]*$", PHOTO_SIZE_SUFFIX, url)
    return url + PHOTO_SIZE_SUFFIX


def download_image(url: str) -> bytes | None:
    """Завантажує JPEG/PNG ≤ 10 МБ (перевірка сигнатури); інакше None."""
    request = urllib.request.Request(url, headers={"User-Agent": USER_AGENT, "Accept": "image/jpeg,image/png"})
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            data = response.read(MAX_PHOTO_BYTES + 1)
    except (urllib.error.URLError, TimeoutError):
        return None
    if len(data) > MAX_PHOTO_BYTES:
        return None
    if data.startswith(b"\xff\xd8\xff") or data.startswith(b"\x89PNG\r\n\x1a\n"):
        return data
    return None


def select_locations(cur, limit: int, retry: bool, hours: bool = False) -> list[tuple]:
    cur.execute("SELECT to_regclass('public.scenario_points') IS NOT NULL")
    has_points = cur.fetchone()[0]
    usage = (
        "(SELECT count(*) FROM scenario_points sp WHERE sp.location_id = l.id)" if has_points else "(SELECT 0)"
    )
    status_filter = (
        "(l.serper_status IS NULL OR l.serper_status <> 'Found')" if retry else
        "(l.serper_status IS NULL OR (l.serper_status <> 'Found' AND l.serper_lookup_at < now() - interval '30 days'))"
    )
    # --hours: ще й локації з фото, але без годин роботи чи адреси — їх з відповіді бере enrich_locations.py --steps hours.
    missing = ("(cardinality(l.photo_paths) = 0 OR coalesce(btrim(l.opening_hours), '') = '' "
               "OR coalesce(btrim(l.address), '') = '')" if hours
               else "cardinality(l.photo_paths) = 0")
    cur.execute(
        f"""
        SELECT l.id, l.name, l.address, ST_Y(l.point::geometry) AS lat, ST_X(l.point::geometry) AS lng
        FROM locations l
        JOIN categories c ON c.code = l.category_code
        WHERE {missing} AND l.status = 'Published' AND {status_filter}
        ORDER BY (l.source = 'Manual') DESC,
                 {usage} DESC,
                 CASE c.interest WHEN 'Food' THEN 0 WHEN 'Culture' THEN 1 WHEN 'Nightlife' THEN 2
                                 WHEN 'History' THEN 3 ELSE 4 END,
                 l.name
        LIMIT %s
        """,
        (limit,),
    )
    return cur.fetchall()


def verified_count(cur) -> int:
    cur.execute(
        "SELECT count(*) FROM locations WHERE source = 'Osm' AND serper_lookup_at IS NOT NULL "
        "AND serper_status IS DISTINCT FROM 'Failed'"
    )
    return cur.fetchone()[0]


def select_pending(cur, limit: int) -> list[tuple]:
    """Pending OSM-локації по колу між кошиками (район × інтерес), у кошику — найсвіжіші й найповніші."""
    cur.execute(
        """
        SELECT id, name, address, lat, lng, category_code FROM (
            SELECT l.id, l.name, l.address, ST_Y(l.point::geometry) AS lat, ST_X(l.point::geometry) AS lng,
                   l.category_code,
                   l.district_code, c.interest,
                   row_number() OVER (
                       PARTITION BY l.district_code, c.interest
                       ORDER BY (l.osm_updated_at >= '2023-01-01') IS TRUE DESC,
                                coalesce(l.osm_completeness, 0) DESC,
                                l.osm_updated_at DESC NULLS LAST,
                                l.name) AS rank
            FROM locations l
            JOIN categories c ON c.code = l.category_code
            WHERE l.source = 'Osm' AND l.status = 'Pending'
              AND (l.serper_lookup_at IS NULL OR l.serper_status = 'Failed')
        ) q
        ORDER BY rank, district_code, interest
        LIMIT %s
        """,
        (limit,),
    )
    return cur.fetchall()


def is_closed(place: dict) -> bool:
    text = " ".join(str(place.get(k) or "") for k in ("type", "description", "title")).lower()
    return any(marker in text for marker in CLOSED_MARKERS)


def process(conn, api_key: str, location: tuple, force: bool = False, search_name: str | None = None,
            verify: bool = False) -> str:
    """Один запит Serper для однієї локації; усе — в одній транзакції. Повертає serper_status.

    search_name — інша назва закладу (як у Google): кеш ігнорується, шукаємо й зіставляємо за нею.
    verify — перевірка pending: ≤ 100 м (park/viewpoint/landmark — ≤ 800 м) зі схожою назвою → Published;
    інакше Rejected, а великий об'єкт без збігу лишається Pending.
    """
    location_id, name, address, lat, lng = location[:5]
    large = verify and len(location) > 5 and location[5] in LARGE_CATEGORIES
    radius = LARGE_MATCH_RADIUS_M if large else MATCH_RADIUS_M
    with conn.cursor() as cur:
        cache_file = CACHE_DIR / f"{location_id}.json"
        try:
            if cache_file.exists() and not search_name:
                data = json.loads(cache_file.read_text(encoding="utf-8"))
            else:
                data = serper_search(api_key, search_name or name, address, lat, lng)
                CACHE_DIR.mkdir(parents=True, exist_ok=True)
                cache_file.write_text(json.dumps(data, ensure_ascii=False), encoding="utf-8")
                add_credits(cur, int(data.get("credits") or CREDITS_PER_REQUEST))
        except (urllib.error.URLError, TimeoutError, json.JSONDecodeError) as error:
            print(f"  помилка запиту: {error}")
            # HTTP-помилка чи зламана відповідь могли списати кредити — рахуємо обережно. Немає мережі (DNS,
            # з'єднання) — запит до Serper не дійшов, кредитів не списано.
            if isinstance(error, urllib.error.HTTPError) or not isinstance(error, urllib.error.URLError):
                add_credits(cur, CREDITS_PER_REQUEST)
            cur.execute(
                "UPDATE locations SET serper_status = 'Failed', serper_lookup_at = now(), updated_at = now() WHERE id = %s",
                (location_id,),
            )
            conn.commit()
            return "Failed"

        best = None
        for place in data.get("places") or []:
            if place.get("latitude") is None or place.get("longitude") is None:
                continue
            dist = distance_m(lat, lng, place["latitude"], place["longitude"])
            if dist > max(STRONG_RADIUS_M, radius):
                continue
            # Нормалізована схожість: «Києво-Печерська лавра» ⊂ «Національний заповідник "Києво-Печерська лавра"».
            cur.execute(
                "SELECT greatest(similarity(a, b), word_similarity(a, b), word_similarity(b, a)) "
                "FROM (SELECT lower(%s) AS a, lower(%s) AS b) t",
                (search_name or name, place.get("title") or ""),
            )
            similarity = cur.fetchone()[0]
            # force: людина підтвердила, що це той самий заклад («Софія Київська» = «Софійський собор») —
            # беремо найближчий результат ≤ 100 м без перевірки назви.
            if force or verify:
                if dist > (radius if verify else MATCH_RADIUS_M) or (verify and similarity < MATCH_SIMILARITY):
                    continue
            elif not ((dist <= MATCH_RADIUS_M and similarity >= MATCH_SIMILARITY) or similarity >= STRONG_SIMILARITY):
                continue
            if best is None or dist < best[0]:
                best = (dist, place)

        status, place_id, photo_path = "NotFound", None, None
        closed = best is not None and is_closed(best[1])
        if verify:
            outcome = "Published" if best is not None and not closed else "Pending" if best is None and large else "Rejected"
            cur.execute("UPDATE locations SET status = %s, updated_at = now() WHERE id = %s", (outcome, location_id))
        cur.execute("SELECT cardinality(photo_paths) > 0 FROM locations WHERE id = %s", (location_id,))
        has_photo = cur.fetchone()[0]
        if best is not None and closed:
            status = "NotFound"
        elif best is not None and has_photo:
            status, place_id = "Found", best[1].get("placeId")
        elif best is not None:
            place = best[1]
            place_id = place.get("placeId")
            thumbnail = place.get("thumbnailUrl") or ""
            if PHOTO_HOST not in thumbnail:
                status = "NoPhoto"  # напр. панорама streetviewpixels 80×92
            else:
                image = download_image(larger_photo_url(thumbnail)) or download_image(thumbnail)
                if image is None:
                    status = "NoPhoto"
                else:
                    target = UPLOADS_DIR / "locations" / str(location_id)
                    target.mkdir(parents=True, exist_ok=True)
                    extension = "png" if image.startswith(b"\x89PNG") else "jpg"
                    (target / f"serper_1.{extension}").write_bytes(image)
                    photo_path = f"locations/{location_id}/serper_1.{extension}"
                    status = "Found"

        cur.execute(
            """
            UPDATE locations
            SET serper_status = %s, serper_lookup_at = now(),
                google_place_id = COALESCE(%s, google_place_id),
                photo_paths = CASE WHEN %s::text IS NULL THEN photo_paths ELSE array_append(photo_paths, %s::text) END,
                updated_at = now()
            WHERE id = %s
            """,
            (status, place_id, photo_path, photo_path, location_id),
        )
    conn.commit()
    if verify:
        return outcome
    return status


def main() -> None:
    parser = argparse.ArgumentParser(description="Фото закладів через Serper.dev")
    parser.add_argument("--limit", type=int, default=200, help="скільки локацій обробити (за замовчуванням 200)")
    parser.add_argument("--retry", action="store_true", help="повторити NotFound/NoPhoto/Failed без чекання 30 днів")
    parser.add_argument("--hours", action="store_true",
                        help="шукати й локації з фото, але без годин чи адреси (їх бере enrich_locations.py --steps hours)")
    parser.add_argument("--images", action="store_true",
                        help="фото з Google Images (1 кредит) для опублікованих локацій, яким /maps фото не дав")
    parser.add_argument("--dry-run", action="store_true", help="лише показати, які локації будуть оброблені")
    parser.add_argument("--verify", action="store_true",
                        help=f"перевірити pending OSM-локації (published/rejected), усього до {VERIFY_TOTAL_LIMIT}")
    parser.add_argument("--search-as", metavar="NAME=OTHER", action="append", default=[],
                        help="шукати кураторську локацію NAME за іншою назвою OTHER (новий запит, 3 кредити), "
                             "напр. «Боулінг-клуб «Бруклін»=Brooklyn боулінг»; можна кілька разів")
    parser.add_argument("--force", metavar="NAME", action="append", default=[],
                        help="точна назва локації, для якої взяти найближчий результат ≤ 100 м без перевірки назви "
                             "(коли ви знаєте, що це той самий заклад); можна кілька разів")
    args = parser.parse_args()

    load_dotenv()
    api_key = os.environ.get("SERPER_API_KEY")
    if not api_key and not args.dry_run:
        sys.exit("Не задано SERPER_API_KEY")

    counts: dict[str, int] = {}
    failed_in_row = 0
    with connect() as conn:
        with conn.cursor() as cur:
            search_as = dict(item.split("=", 1) for item in args.search_as)
            if search_as:
                cur.execute(
                    "SELECT id, name, address, ST_Y(point::geometry), ST_X(point::geometry) FROM locations "
                    "WHERE source = 'Manual' AND status = 'Published' AND name = ANY(%s)",
                    (list(search_as),),
                )
                locations = cur.fetchall()
            elif args.force:
                cur.execute(
                    "SELECT id, name, address, ST_Y(point::geometry), ST_X(point::geometry) FROM locations "
                    "WHERE source = 'Manual' AND status = 'Published' AND name = ANY(%s) "
                    "AND (cardinality(photo_paths) = 0 OR serper_status IS DISTINCT FROM 'Found')",
                    (args.force,),
                )
                locations = cur.fetchall()
            elif args.images:
                cur.execute(
                    "SELECT id, name, address, ST_Y(point::geometry), ST_X(point::geometry) FROM locations "
                    "WHERE status = 'Published' AND cardinality(photo_paths) = 0 ORDER BY name LIMIT %s",
                    (args.limit,),
                )
                locations = cur.fetchall()
            elif args.verify:
                left = max(0, VERIFY_TOTAL_LIMIT - verified_count(cur))
                print(f"Квота перевірки: лишилось {left} з {VERIFY_TOTAL_LIMIT}")
                locations = select_pending(cur, min(args.limit, left))
            else:
                locations = select_locations(cur, args.limit, args.retry, args.hours)
            used = get_setting(cur, "serper.credits_used", 0)
            limit = get_setting(cur, "serper.credits_limit", 2400)
            if args.verify:
                limit -= CREDITS_RESERVE
        print(f"До обробки: {len(locations)}; кредитів використано {used:.0f} з {limit:.0f}")

        for index, location in enumerate(locations, start=1):
            if args.dry_run:
                print(f"  {index}. {location[1]} ({location[2] or 'без адреси'})")
                continue
            with conn.cursor() as cur:
                used = get_setting(cur, "serper.credits_used", 0)
            if used + CREDITS_PER_REQUEST > limit:
                print(f"Досягнуто ліміт кредитів ({used:.0f} / {limit:.0f}) — зупинка")
                break
            if args.images:
                status = process_images(conn, api_key, location)
            else:
                status = process(conn, api_key, location, force=bool(args.force),
                                 search_name=search_as.get(location[1]), verify=args.verify)
            counts[status] = counts.get(status, 0) + 1
            print(f"  {index}/{len(locations)} {location[1]}: {status}", flush=True)
            failed_in_row = failed_in_row + 1 if status == "Failed" else 0
            if failed_in_row >= MAX_FAILED_IN_ROW:
                print(f"{MAX_FAILED_IN_ROW} помилок поспіль — імовірно, немає мережі; зупинка (Failed буде повторено)")
                break

        with conn.cursor() as cur:
            used = get_setting(cur, "serper.credits_used", 0)

    if not args.dry_run:
        summary = ", ".join(f"{k}: {v}" for k, v in sorted(counts.items())) or "нічого"
        print(f"Готово — {summary}; кредитів використано {used:.0f}")


if __name__ == "__main__":
    main()
