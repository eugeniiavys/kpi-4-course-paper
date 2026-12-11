"""Майданчики подій і аліаси назв — ідемпотентний seed (spec §4.5, S-07).

Доповнює scripts/import_curated.py (нові майданчики й точки КПІ — у curated_locations.csv):
1. Наявні в довіднику OSM-локації, які найчастіше трапляються в черзі модерації як «майданчик не знайдено»
   (МЦКМ, Будинок кіно, Stereo Plaza, Docker Pub…) → status = 'Published', is_venue = true.
   Шукаються за (osm_type, osm_id), тож повторний запуск нічого не дублює.
2. venue_aliases — синоніми й скорочення київських сцен («Жовтневий палац» → МЦКМ, «Докер Паб» → Docker Pub).
3. Демо-маршрут біля КПІ: «Парк КПІ» (OSM) і «Япіко» (Берестейський просп., 45); корпус №1 — у curated_locations.csv.
Схему не змінює — лише EF-міграції.

Запуск (після import_curated.py):  scripts/.venv/Scripts/python scripts/seed_venues.py
"""
from __future__ import annotations

from common import connect

# (osm_type, osm_id, аліаси)
OSM_VENUES: list[tuple[str, int, list[str]]] = [
    ("way", 62805186, ["МЦКМ", "Жовтневий палац", "Міжнародний центр культури і мистецтв України"]),
    ("node", 1361030123, ["Бочка PUB", "Бочка Паб", "Бочка на Хрещатику"]),
    ("node", 9524265280, ["Music Pub Pepper's Club", "Pepper's", "Пепперс клаб"]),
    ("way", 45590734, ["Будинок кіно НСКУ", "Будинок Кіно"]),
    ("way", 52116618, ["Краків", "Культурний кластер Краків"]),
    ("node", 3990445380, ["Мала Опера", "Мала опера Києва"]),
    ("node", 5021424819, ["Театр Особистості", "Театр «Особистості»"]),
    ("node", 3487526792, ["Стерео Плаза", "Stereo Plaza Kyiv"]),
    ("node", 2595259723, ["Докер Паб", "Docker Pub Оболонь"]),
    ("node", 5974999107, ["Докер-Джі Паб", "Docker-G"]),
    ("way", 45776512, ["Київський національний академічний театр оперети", "Театр оперети", "Оперета"]),
    ("way", 30601076, ["Театр ім. Лесі Українки", "Театр Лесі Українки"]),
    ("node", 2110477000, ["НМАУ", "Київська консерваторія", "Національна музична академія України",
                                "Національна музична академія Чайковського", "НМАУ ім. Чайковського"]),
]

# Аліаси для кураторських (Manual) майданчиків: назва в довіднику → синоніми.
MANUAL_ALIASES: dict[str, list[str]] = {
    "Театр імені Івана Франка": ["Національний академічний драматичний театр ім. І. Франка", "Театр ім. І. Франка"],
    "Софія Київська": ["Софійський собор"],
    "ВДНГ — «Зимова Країна»": ["Ковзанка на ВДНГ", "Зимова країна на ВДНГ"],
    "Національна філармонія України": ["Колонна зала ім. Лисенка", "Філармонія ім. Лисенка"],
}

# (osm_type, osm_id, visit_minutes, avg_check_uah, години, теги атмосфери)
DEMO_POINTS = [
    ("way", 309760755, 40, 0, "24/7", ["quiet", "romantic", "cozy"]),  # Парк КПІ
    # «Япіко» на Берестейському, 45 — найближчий до кампусу КПІ заклад мережі (≈ 250 м від м. Шулявська).
    ("node", 8593210561, 65, 450, "Mo-Su 11:00-22:00", ["cozy", "with_kids"]),
]


def main() -> None:
    stats = {"venues": 0, "aliases": 0, "missing": []}
    with connect() as conn, conn.cursor() as cur:
        for osm_type, osm_id, aliases in OSM_VENUES:
            cur.execute(
                """
                UPDATE locations
                SET status = 'Published', is_venue = true, updated_at = now()
                WHERE osm_type = %s AND osm_id = %s
                RETURNING id
                """,
                (osm_type, osm_id),
            )
            row = cur.fetchone()
            if row is None:
                stats["missing"].append(f"{osm_type}/{osm_id}")
                continue
            stats["venues"] += 1
            stats["aliases"] += add_aliases(cur, row[0], aliases)

        for name, aliases in MANUAL_ALIASES.items():
            cur.execute("SELECT id FROM locations WHERE source = 'Manual' AND name = %s", (name,))
            row = cur.fetchone()
            if row is None:
                stats["missing"].append(name)
                continue
            cur.execute("UPDATE locations SET is_venue = true WHERE id = %s AND NOT is_venue", (row[0],))
            stats["aliases"] += add_aliases(cur, row[0], aliases)

        for osm_type, osm_id, minutes, avg_check, hours, tags in DEMO_POINTS:
            cur.execute(
                """
                UPDATE locations
                SET status = 'Published', visit_minutes = %s, avg_check_uah = %s,
                    opening_hours = COALESCE(NULLIF(btrim(opening_hours), ''), %s),
                    atmosphere_confidence = 1.0, updated_at = now()
                WHERE osm_type = %s AND osm_id = %s
                RETURNING id
                """,
                (minutes, avg_check, hours, osm_type, osm_id),
            )
            row = cur.fetchone()
            if row is None:
                stats["missing"].append(f"{osm_type}/{osm_id}")
                continue
            # Теги задано вручну: автоматичні (Haiku) замінюємо.
            cur.execute("DELETE FROM location_tags WHERE location_id = %s AND source <> 'Admin'", (row[0],))
            for tag in tags:
                cur.execute(
                    """
                    INSERT INTO location_tags (location_id, tag_code, confidence, source)
                    VALUES (%s, %s, 1.0, 'Admin')
                    ON CONFLICT (location_id, tag_code) DO UPDATE SET confidence = 1.0, source = 'Admin', updated_at = now()
                    """,
                    (row[0], tag),
                )

        cur.execute("SELECT count(*) FROM locations WHERE status = 'Published' AND is_venue")
        total_venues = cur.fetchone()[0]
        conn.commit()

    print(f"Майданчиків з OSM оновлено: {stats['venues']}, нових аліасів: {stats['aliases']}, "
          f"усього опублікованих майданчиків: {total_venues}")
    if stats["missing"]:
        print("Не знайдено в довіднику: " + ", ".join(stats["missing"]))


def add_aliases(cur, location_id, aliases: list[str]) -> int:
    added = 0
    for alias in aliases:
        cur.execute(
            "INSERT INTO venue_aliases (location_id, alias) VALUES (%s, %s) ON CONFLICT DO NOTHING RETURNING id",
            (location_id, alias),
        )
        added += cur.fetchone() is not None
    return added


if __name__ == "__main__":
    main()
