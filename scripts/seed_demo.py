"""Демо-дані для захисту — ідемпотентний seed (spec §5, Етап 10).

Що робить (повторний запуск нічого не дублює — upsert за email і slug):
1. Акаунти: адмін admin@cityscript.local (роль Admin) і демо-користувач demo@cityscript.local (роль User).
   Паролі — з DEMO_ADMIN_PASSWORD / DEMO_USER_PASSWORD або типові демо-значення; хеш — у форматі
   ASP.NET Core PasswordHasher V3 (PBKDF2-HMAC-SHA512, 100 000 ітерацій), тож вхід працює через звичайний /auth/login.
2. Точки демо-маршруту КПІ: фото з Wikimedia Commons (scripts/data/photos/kpi_*.jpg, CC BY-SA, див. PHOTO_CREDITS)
   і фото страв мережі «Япіко» → uploads/locations/<id>/demo_*.jpg; робочий сайт «Япіко».
3. Сценарії демо-користувача: 5 публічних у каталозі (/p/kpi-walk, /p/podil-evening, /p/sophia-christmas,
   /p/vdng-family, /p/center-friends) і 1 приватний збережений. Переходи й лінія маршруту — пішим профілем OSRM
   (як TimelineCalculator на сервері), без OSRM — по прямій × 1.3 при 4.5 км/год.
Схему не змінює — лише EF-міграції.

Запуск:  scripts/.venv/Scripts/python scripts/seed_demo.py   [--osrm http://localhost:5000]
"""
from __future__ import annotations

import argparse
import base64
import hashlib
import json
import math
import os
import secrets
import shutil
import urllib.request
from dataclasses import dataclass
from datetime import datetime, timedelta, timezone

from common import DATA_DIR, REPO_ROOT, connect

ADMIN_EMAIL = "admin@cityscript.local"
DEMO_EMAIL = "demo@cityscript.local"
DEFAULT_ADMIN_PASSWORD = "Admin2026!"
DEFAULT_DEMO_PASSWORD = "Demo2026!"

PHOTO_CREDITS = {
    "kpi_main_1.jpg": "commons: Kyiv - KPI entrance.jpg (CC BY-SA 4.0)",
    "kpi_main_2.jpg": "commons: KPI-1st building-stairs.jpg (CC BY-SA)",
    "kpi_park_1.jpg": "commons: Kyiv Polytechnic Institute Park (1).jpg (CC BY-SA)",
    "kpi_park_2.jpg": "commons: Kyiv-Polytechnic Institute park-view in 2024-1.jpg (CC BY-SA)",
}

KYIV = timezone(timedelta(hours=2))  # грудень — зимовий час (UTC+2)


@dataclass
class Stop:
    """Точка сценарію: локація (name — назва в довіднику) або подія (event_title)."""
    name: str | None = None
    stay: int = 40
    event_title: str | None = None
    osm: tuple[str, int] | None = None


@dataclass
class DemoScenario:
    slug: str | None
    title: str
    atmosphere: str
    start_local: datetime
    start: tuple[float, float]  # (lat, lng)
    district: str
    params: dict
    stops: list[Stop]


SCENARIOS = [
    DemoScenario(
        slug="kpi-walk",
        title="Прогулянка кампусом КПІ",
        atmosphere="Неоготика головного корпусу, тихі алеї Політехнічного парку й теплий обід поруч із кампусом — "
                   "спокійний денний маршрут для тих, хто хоче побачити КПІ без поспіху.",
        start_local=datetime(2026, 12, 13, 12, 0, tzinfo=KYIV),
        start=(50.45095, 30.46640),  # вихід зі станції «Політехнічний інститут»
        district="solomianskyi",
        params={"company": "Friends", "interests": ["Architecture", "Nature", "Food"], "atmosphere": "Introvert",
                "budgetPerPerson": 600, "durationHours": 3, "wantEvent": "No"},
        stops=[Stop("Головний корпус КПІ (Корпус №1)", 40),
               Stop("Парк КПІ", 45, osm=("way", 309760755)),
               Stop("Япіко", 70, osm=("node", 8593210561))],
    ),
    DemoScenario(
        slug="podil-evening",
        title="Вечір удвох на Подолі",
        atmosphere="Захід сонця на Андріївському узвозі, вогні Контрактової з колеса огляду, вечеря в затишному "
                   "ресторані й келих у барі на Подолі — неквапливий романтичний вечір.",
        start_local=datetime(2026, 12, 19, 15, 30, tzinfo=KYIV),
        start=(50.45870, 30.51800),  # Андріївська церква, початок узвозу
        district="podilskyi",
        params={"company": "Couple", "interests": ["History", "Food", "Nightlife"], "atmosphere": "Romantic",
                "budgetPerPerson": 1600, "durationHours": 4, "wantEvent": "No"},
        stops=[Stop("Андріївський узвіз", 40),
               Stop("Колесо огляду на Контрактовій площі", 30),
               Stop("Тісто, сир і тітка Белла", 80),
               Stop("Хвильовий (HVLV)", 60)],
    ),
    DemoScenario(
        slug="sophia-christmas",
        title="Старий Київ і різдвяний концерт у Софії",
        atmosphere="Від Золотих воріт — у старі двори Шевченківського району, кава в маленькій кав'ярні, а ввечері — "
                   "різдвяний хоровий концерт під склепіннями Софії Київської.",
        start_local=datetime(2026, 12, 20, 14, 50, tzinfo=KYIV),
        start=(50.44860, 30.51370),  # станція «Золоті ворота»
        district="shevchenkivskyi",
        params={"company": "Couple", "interests": ["Culture", "History"], "atmosphere": "HiddenGem",
                "budgetPerPerson": 1000, "durationHours": 4, "wantEvent": "Yes"},
        stops=[Stop("Золоті ворота", 40),
               Stop("Дворик із воронами", 20),
               Stop("Idealist Coffee Co.", 40),
               Stop(event_title="Різдво у Софії Київській: концерт камерного хору «Київ»")],
    ),
    DemoScenario(
        slug="vdng-family",
        title="Сімейна субота на ВДНГ",
        atmosphere="Інтерактивні експерименти в Музеї науки, скелет синього кита просто неба й новорічні вогні "
                   "«Зимової країни» — насичений вихідний для всієї родини.",
        start_local=datetime(2026, 12, 19, 11, 0, tzinfo=KYIV),
        start=(50.38270, 30.47750),  # станція «Виставковий центр»
        district="holosiivskyi",
        params={"company": "Family", "interests": ["Culture", "Nature"], "atmosphere": "Instagrammable",
                "budgetPerPerson": 600, "durationHours": 4, "wantEvent": "No"},
        stops=[Stop("Музей Науки", 80),
               Stop("Скелет синього кита", 15),
               Stop("ВДНГ — «Зимова Країна»", 110)],
    ),
    DemoScenario(
        slug="center-friends",
        title="П'ятниця з друзями в центрі",
        atmosphere="Сучасне мистецтво в арт-сквоті, вареники й борщ у «Галушці» та коктейлі в барі неподалік "
                   "Бессарабки — жвавий вечір у центрі для компанії.",
        start_local=datetime(2026, 12, 18, 18, 0, tzinfo=KYIV),
        start=(50.44150, 30.51650),  # станція «Палац спорту»
        district="shevchenkivskyi",
        params={"company": "Friends", "interests": ["Culture", "Food", "Nightlife"], "atmosphere": "HiddenGem",
                "budgetPerPerson": 2000, "durationHours": 3, "wantEvent": "No"},
        stops=[Stop("Squat 17b", 50),
               Stop("Галушка (Galushka)", 60),
               Stop("Loggerhead", 60)],
    ),
    # Приватний збережений сценарій — щоб «Мої сценарії» не складалися лише з опублікованих.
    DemoScenario(
        slug=None,
        title="Кава й старі двори біля Золотих воріт",
        atmosphere="Тиха ранкова прогулянка: дві кав'ярні й прихований дворик між ними.",
        start_local=datetime(2026, 12, 21, 10, 0, tzinfo=KYIV),
        start=(50.44860, 30.51370),
        district="shevchenkivskyi",
        params={"company": "Solo", "interests": ["Food", "Architecture"], "atmosphere": "Introvert",
                "budgetPerPerson": 1100, "durationHours": 2, "wantEvent": "No"},
        stops=[Stop("Fandom Coffee Bar", 40), Stop("Дворик із воронами", 20), Stop("Honey", 45)],
    ),
]

# (osm_type, osm_id або None для пошуку за назвою, назва, фото з scripts/data/photos або з uploads, source_url)
KPI_PHOTOS: list[tuple[str, tuple[str, int] | None, list[str], str | None]] = [
    ("Головний корпус КПІ (Корпус №1)", None, ["photos/kpi_main_1.jpg", "photos/kpi_main_2.jpg"], "https://kpi.ua/"),
    ("Парк КПІ", ("way", 309760755), ["photos/kpi_park_1.jpg", "photos/kpi_park_2.jpg"], None),
    # Фото страв мережі (не конкретного залу) — з кураторської картки «Япіко (Yapiko)».
    ("Япіко", ("node", 8593210561), ["photos/yapiko_3.jpg"], "https://yapiko.ua/ua/"),
]


def hash_password(password: str) -> str:
    """Хеш ASP.NET Core Identity PasswordHasher V3: 0x01 | prf=2 (SHA512) | iter | saltLen | salt | subkey (big-endian)."""
    salt = secrets.token_bytes(16)
    iterations = 100_000
    subkey = hashlib.pbkdf2_hmac("sha512", password.encode(), salt, iterations, dklen=32)
    header = b"\x01" + (2).to_bytes(4, "big") + iterations.to_bytes(4, "big") + len(salt).to_bytes(4, "big")
    return base64.b64encode(header + salt + subkey).decode()


def verify_password(stored: str, password: str) -> bool:
    """Чи відповідає збережений хеш V3 паролю (щоб не міняти хеш і SecurityStamp без потреби)."""
    try:
        raw = base64.b64decode(stored)
    except ValueError:
        return False
    if len(raw) < 13 or raw[0] != 1:
        return False
    prf = int.from_bytes(raw[1:5], "big")
    iterations = int.from_bytes(raw[5:9], "big")
    salt_len = int.from_bytes(raw[9:13], "big")
    algo = {0: "sha1", 1: "sha256", 2: "sha512"}.get(prf)
    salt, expected = raw[13:13 + salt_len], raw[13 + salt_len:]
    return algo is not None and secrets.compare_digest(
        hashlib.pbkdf2_hmac(algo, password.encode(), salt, iterations, dklen=len(expected)), expected)


def upsert_user(cur, email: str, password: str, display_name: str, role: str) -> str:
    """Створює користувача або приводить роль і пароль до демо-значень; повертає id."""
    cur.execute("SELECT id, password_hash FROM users WHERE lower(email) = lower(%s)", (email,))
    row = cur.fetchone()
    if row is None:
        cur.execute(
            """
            INSERT INTO users (email, password_hash, display_name, role, security_stamp)
            VALUES (%s, %s, %s, %s, %s) RETURNING id
            """,
            (email, hash_password(password), display_name, role, secrets.token_hex(16)),
        )
        return str(cur.fetchone()[0])
    user_id, stored = row
    if not verify_password(stored, password):
        # Новий хеш → новий SecurityStamp: старі токени цього акаунта стають недійсними.
        cur.execute("UPDATE users SET password_hash = %s, security_stamp = %s, updated_at = now() WHERE id = %s",
                    (hash_password(password), secrets.token_hex(16), user_id))
    cur.execute("UPDATE users SET role = %s, updated_at = now() WHERE id = %s AND role <> %s", (role, user_id, role))
    return str(user_id)


def find_location(cur, name: str, osm: tuple[str, int] | None) -> dict:
    """Опублікована локація за (osm_type, osm_id) або за точною назвою; кураторська — у пріоритеті."""
    if osm is not None:
        cur.execute("SELECT id FROM locations WHERE osm_type = %s AND osm_id = %s AND status = 'Published'", osm)
    else:
        cur.execute(
            "SELECT id FROM locations WHERE name = %s AND status = 'Published' ORDER BY (source = 'Manual') DESC LIMIT 1",
            (name,))
    row = cur.fetchone()
    if row is None:
        raise SystemExit(f"Не знайдено опубліковану локацію «{name}» — спершу import_curated.py і seed_venues.py")
    cur.execute(
        """
        SELECT id, name, st_y(point::geometry), st_x(point::geometry), avg_check_uah, price_level, photo_paths
        FROM locations WHERE id = %s
        """, (row[0],))
    lid, lname, lat, lng, avg_check, price_level, photos = cur.fetchone()
    cost = avg_check if avg_check is not None else [0, 200, 500, 1000][max(0, min(3, price_level))]
    return {"id": lid, "name": lname, "lat": lat, "lng": lng, "cost": cost, "photos": photos}


def find_event(cur, title: str) -> dict | None:
    """Майбутня опублікована подія з опублікованим майданчиком (за назвою)."""
    cur.execute(
        """
        SELECT e.id, e.starts_at, e.ends_at, e.price_min, st_y(l.point::geometry), st_x(l.point::geometry)
        FROM events e JOIN locations l ON l.id = e.venue_id
        WHERE e.title = %s AND e.status = 'Published' AND l.status = 'Published' AND e.starts_at > now()
        ORDER BY e.starts_at LIMIT 1
        """, (title,))
    row = cur.fetchone()
    if row is None:
        return None
    eid, starts, ends, price, lat, lng = row
    stay = int(max(30, min(240, (ends - starts).total_seconds() / 60))) if ends else 120
    return {"id": eid, "starts": starts, "stay": stay, "cost": price or 0, "lat": lat, "lng": lng}


def route(osrm: str, coords: list[tuple[float, float]]) -> tuple[list[tuple[float, float]], list[list[float]], bool]:
    """Ноги (секунди, метри) і лінія [lng, lat] пішим профілем OSRM; без OSRM — по прямій (як StraightLineRouting)."""
    path = ";".join(f"{lng:.6f},{lat:.6f}" for lat, lng in coords)
    try:
        with urllib.request.urlopen(f"{osrm}/route/v1/foot/{path}?overview=full&geometries=geojson&steps=false",
                                    timeout=15) as response:
            data = json.loads(response.read())
        if data.get("code") == "Ok":
            r = data["routes"][0]
            legs = [(leg["duration"], leg["distance"]) for leg in r["legs"]]
            line = [[round(c[0], 6), round(c[1], 6)] for c in r["geometry"]["coordinates"]]
            return legs, line, False
    except (OSError, ValueError, KeyError) as error:
        print(f"  OSRM недоступний ({error}) — переходи по прямій")
    legs = []
    for (lat1, lng1), (lat2, lng2) in zip(coords, coords[1:]):
        meters = haversine(lat1, lng1, lat2, lng2) * 1.3
        legs.append((meters / (4.5 * 1000 / 3600), meters))
    return legs, [[round(lng, 6), round(lat, 6)] for lat, lng in coords], True


def haversine(lat1: float, lng1: float, lat2: float, lng2: float) -> float:
    r = 6_371_000
    p1, p2 = math.radians(lat1), math.radians(lat2)
    a = math.sin((p2 - p1) / 2) ** 2 + math.cos(p1) * math.cos(p2) * math.sin(math.radians(lng2 - lng1) / 2) ** 2
    return 2 * r * math.asin(math.sqrt(a))


def seed_kpi_photos(cur) -> int:
    """Додає фото в photo_paths точок маршруту КПІ (копії в uploads/locations/<id>/demo_*.jpg); повертає кількість нових."""
    added = 0
    for name, osm, files, url in KPI_PHOTOS:
        loc = find_location(cur, name, osm)
        folder = REPO_ROOT / "uploads" / "locations" / str(loc["id"])
        folder.mkdir(parents=True, exist_ok=True)
        paths = list(loc["photos"] or [])
        for file in files:
            source = DATA_DIR / file
            if not source.exists():
                print(f"  немає файлу {source} — пропущено")
                continue
            target_name = "demo_" + source.name
            relative = f"locations/{loc['id']}/{target_name}"
            if not (folder / target_name).exists():
                shutil.copyfile(source, folder / target_name)
            if relative not in paths:
                paths.append(relative)
                added += 1
        cur.execute(
            "UPDATE locations SET photo_paths = %s, source_url = COALESCE(%s, source_url), updated_at = now() WHERE id = %s",
            (paths, url, loc["id"]))
    return added


def upsert_scenario(cur, owner_id: str, demo: DemoScenario, osrm: str) -> tuple[str, int, int]:
    """Створює або перебудовує сценарій (точки й маршрут — заново); повертає (slug/назву, хвилини, вартість)."""
    resolved = []
    for stop in demo.stops:
        if stop.event_title:
            event = find_event(cur, stop.event_title)
            if event is None:
                print(f"  подію «{stop.event_title}» не знайдено — замість неї Софія Київська")
                resolved.append(("location", find_location(cur, "Софія Київська", None), 40))
                continue
            resolved.append(("event", event, event["stay"]))
        else:
            resolved.append(("location", find_location(cur, stop.name, stop.osm), stop.stay))

    coords = [demo.start] + [(item["lat"], item["lng"]) for _, item, _ in resolved]
    legs, line, approximate = route(osrm, coords)

    start_utc = demo.start_local.astimezone(timezone.utc)
    time = start_utc
    points = []
    for (kind, item, stay), (seconds, meters) in zip(resolved, legs):
        arrive = time + timedelta(seconds=seconds)
        fixed = kind == "event"
        if fixed and item["starts"] > arrive:
            arrive = item["starts"]  # прийшли раніше — чекаємо початку події
        points.append((kind, item, stay, arrive, round(seconds / 60), round(meters), fixed))
        time = arrive + timedelta(minutes=stay)
    total_minutes = round((time - start_utc).total_seconds() / 60)
    total_cost = sum(item["cost"] for _, item, *_ in points)

    lat, lng = demo.start
    params = {**demo.params, "startLat": lat, "startLng": lng, "startDistrictCode": demo.district,
              "startAt": start_utc.strftime("%Y-%m-%dT%H:%M:%SZ")}

    if demo.slug:
        cur.execute("SELECT id FROM scenarios WHERE public_slug = %s", (demo.slug,))
    else:
        cur.execute("SELECT id FROM scenarios WHERE owner_id = %s AND title = %s AND public_slug IS NULL",
                    (owner_id, demo.title))
    row = cur.fetchone()
    values = (owner_id, demo.title, demo.atmosphere, json.dumps(params, ensure_ascii=False), lng, lat, start_utc,
              total_minutes, total_cost, demo.slug, demo.slug is not None, approximate)
    if row is None:
        cur.execute(
            """
            INSERT INTO scenarios (owner_id, title, atmosphere_text, params, start_point, start_at, total_minutes,
                                   total_cost_uah, is_saved, public_slug, is_in_catalog, routing_is_approximate,
                                   published_at, is_hidden_by_admin, copies_count, views_count)
            VALUES (%s, %s, %s, %s::jsonb, ST_SetSRID(ST_MakePoint(%s, %s), 4326)::geography, %s, %s, %s, true, %s, %s,
                    %s, CASE WHEN %s::text IS NULL THEN NULL ELSE now() END, false, 0, 0)
            RETURNING id
            """, values + (demo.slug,))
        scenario_id = cur.fetchone()[0]
    else:
        scenario_id = row[0]
        # Повторний запуск повертає сценарій у демо-стан (і з прихованих адміном), лічильники не скидає.
        cur.execute(
            """
            UPDATE scenarios SET owner_id = %s, title = %s, atmosphere_text = %s, params = %s::jsonb,
                start_point = ST_SetSRID(ST_MakePoint(%s, %s), 4326)::geography, start_at = %s, total_minutes = %s,
                total_cost_uah = %s, is_saved = true, public_slug = %s, is_in_catalog = %s, routing_is_approximate = %s,
                published_at = CASE WHEN public_slug IS NULL THEN NULL ELSE COALESCE(published_at, now()) END,
                is_hidden_by_admin = false, hidden_reason = NULL, updated_at = now()
            WHERE id = %s
            """, values + (scenario_id,))
        cur.execute("DELETE FROM scenario_points WHERE scenario_id = %s", (scenario_id,))

    for position, (kind, item, stay, arrive, walk_min, walk_m, fixed) in enumerate(points):
        cur.execute(
            """
            INSERT INTO scenario_points (scenario_id, position, location_id, event_id, arrive_at, stay_minutes,
                                         walk_minutes_from_prev, walk_meters_from_prev, est_cost_uah, match_score,
                                         is_fixed_time)
            VALUES (%s, %s, %s, %s, %s, %s, %s, %s, %s, %s, %s)
            """,
            (scenario_id, position, item["id"] if kind == "location" else None,
             item["id"] if kind == "event" else None, arrive, stay, walk_min, walk_m, item["cost"], 0.8, fixed))

    cur.execute(
        """
        INSERT INTO scenario_route (scenario_id, polyline) VALUES (%s, %s::jsonb)
        ON CONFLICT (scenario_id) DO UPDATE SET polyline = EXCLUDED.polyline, updated_at = now()
        """, (scenario_id, json.dumps({"type": "LineString", "coordinates": line})))
    return demo.slug or demo.title, total_minutes, total_cost


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--osrm", default=os.environ.get("OSRM_URL", "http://localhost:5000"))
    args = parser.parse_args()

    admin_password = os.environ.get("DEMO_ADMIN_PASSWORD", DEFAULT_ADMIN_PASSWORD)
    demo_password = os.environ.get("DEMO_USER_PASSWORD", DEFAULT_DEMO_PASSWORD)

    with connect() as conn, conn.cursor() as cur:
        upsert_user(cur, ADMIN_EMAIL, admin_password, "Адміністратор", "Admin")
        demo_id = upsert_user(cur, DEMO_EMAIL, demo_password, "Олена (демо)", "User")
        photos = seed_kpi_photos(cur)
        results = [upsert_scenario(cur, demo_id, demo, args.osrm.rstrip("/")) for demo in SCENARIOS]
        conn.commit()

    print(f"Акаунти: {ADMIN_EMAIL} (Admin), {DEMO_EMAIL} (User); нових фото точок КПІ: {photos}")
    for name, minutes, cost in results:
        link = f"/p/{name}" if " " not in name else f"(приватний) {name}"
        print(f"  {link}: {minutes // 60} год {minutes % 60:02d} хв, {cost} грн")


if __name__ == "__main__":
    main()
