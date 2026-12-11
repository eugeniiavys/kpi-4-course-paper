"""Кураторський імпорт — перше наповнення БД (spec §4.4b).

Читає scripts/data/curated_locations.csv і фото з scripts/data/photos/.
- Ідемпотентно: ключ lower(name) + lower(address); повторний запуск оновлює запис.
- osm_id = null, source = 'Manual'; район — ST_Contains(districts.geom, point); поза Києвом — пропуск.
- Фото: відсутні файли тихо пропускаються (рядок у лозі), наявні JPEG/PNG ≤ 10 МБ копіюються
  в uploads/locations/<location_id>/, шляхи — у photo_paths у тому ж порядку.
- Заповнені теги → location_tags (source = 'Admin', confidence = 1.0); порожні — дотегує Haiku.
- is_venue = true → aliases у venue_aliases.
Схему не змінює — лише EF-міграції.

Запуск (після міграцій і kyiv_boundary.py):  scripts/.venv/Scripts/python scripts/import_curated.py
"""
from __future__ import annotations

import csv
import os
import shutil
import sys
from pathlib import Path

from common import DATA_DIR, REPO_ROOT, connect

CSV_PATH = DATA_DIR / "curated_locations.csv"
PHOTOS_DIR = DATA_DIR / "photos"
UPLOADS_DIR = Path(os.environ.get("UPLOADS_DIR", REPO_ROOT / "uploads"))

MAX_PHOTO_BYTES = 10 * 1024 * 1024
JPEG_SIGNATURE = b"\xff\xd8\xff"
PNG_SIGNATURE = b"\x89PNG\r\n\x1a\n"


def split_list(value: str | None) -> list[str]:
    return [part.strip() for part in (value or "").split("|") if part.strip()]


def parse_int(value: str | None) -> int | None:
    value = (value or "").strip()
    return int(value) if value else None


def parse_coords(value: str) -> tuple[float, float]:
    """«широта, довгота» як копіює Google Maps → (lat, lng)."""
    lat, lng = (float(part) for part in value.split(","))
    return lat, lng


def is_valid_photo(path: Path) -> bool:
    """Лише JPEG/PNG (за сигнатурою) розміром ≤ 10 МБ."""
    if path.stat().st_size > MAX_PHOTO_BYTES:
        return False
    with path.open("rb") as f:
        head = f.read(8)
    return head.startswith(JPEG_SIGNATURE) or head.startswith(PNG_SIGNATURE)


def main() -> None:
    stats = {"created": 0, "updated": 0, "skipped_rows": 0, "skipped_photos": 0}
    curated_photo_names = {p.name for p in PHOTOS_DIR.iterdir()} if PHOTOS_DIR.exists() else set()

    with connect() as conn, conn.cursor() as cur:
        cur.execute("SELECT code, default_price_level, default_visit_minutes FROM categories")
        categories = {code: (price, minutes) for code, price, minutes in cur.fetchall()}
        cur.execute("SELECT code FROM atmosphere_tags")
        known_tags = {row[0] for row in cur.fetchall()}
        cur.execute("SELECT count(*) FROM districts")
        if cur.fetchone()[0] == 0:
            sys.exit("Таблиця districts порожня: спершу запустіть scripts/kyiv_boundary.py")

        with CSV_PATH.open(encoding="utf-8-sig", newline="") as f:
            rows = list(csv.DictReader(f))

        for line_no, row in enumerate(rows, start=2):
            name = (row.get("name") or "").strip()
            address = (row.get("address") or "").strip()
            category = (row.get("category_code") or "").strip()
            label = f"рядок {line_no} «{name}»"

            if not name or not address or not row.get("coords"):
                print(f"Пропуск {label}: немає назви, адреси або координат")
                stats["skipped_rows"] += 1
                continue
            if category not in categories:
                print(f"Пропуск {label}: невідома категорія «{category}»")
                stats["skipped_rows"] += 1
                continue
            try:
                lat, lng = parse_coords(row["coords"])
            except ValueError:
                print(f"Пропуск {label}: некоректні координати «{row['coords']}»")
                stats["skipped_rows"] += 1
                continue

            # PostGIS: спочатку довгота, потім широта!
            cur.execute(
                "SELECT code FROM districts WHERE ST_Contains(geom::geometry, ST_SetSRID(ST_MakePoint(%s, %s), 4326))",
                (lng, lat),
            )
            district = cur.fetchone()
            if district is None:
                print(f"Пропуск {label}: точка {lat}, {lng} поза межами Києва")
                stats["skipped_rows"] += 1
                continue

            default_price, default_minutes = categories[category]
            price_level = parse_int(row.get("price_level"))
            visit_minutes = parse_int(row.get("visit_minutes"))
            is_venue = (row.get("is_venue") or "").strip().lower() == "true"
            tags = split_list(row.get("tags"))
            unknown_tags = [t for t in tags if t not in known_tags]
            if unknown_tags:
                print(f"  {label}: невідомі теги пропущено: {', '.join(unknown_tags)}")
            tags = [t for t in tags if t in known_tags]

            cur.execute(
                """
                INSERT INTO locations (name, address, category_code, district_code, point, opening_hours,
                                       price_level, avg_check_uah, visit_minutes, description, source,
                                       is_venue, status, source_url, atmosphere_confidence)
                VALUES (%(name)s, %(address)s, %(category)s, %(district)s,
                        ST_SetSRID(ST_MakePoint(%(lng)s, %(lat)s), 4326)::geography, %(hours)s,
                        %(price)s, %(avg_check)s, %(minutes)s, %(description)s, 'Manual',
                        %(is_venue)s, 'Published', %(source_url)s, %(confidence)s)
                ON CONFLICT ((lower(name)), (lower(address))) WHERE source = 'Manual'
                DO UPDATE SET name = EXCLUDED.name, address = EXCLUDED.address,
                    category_code = EXCLUDED.category_code, district_code = EXCLUDED.district_code,
                    point = EXCLUDED.point, opening_hours = EXCLUDED.opening_hours,
                    price_level = EXCLUDED.price_level, avg_check_uah = EXCLUDED.avg_check_uah,
                    visit_minutes = EXCLUDED.visit_minutes, description = EXCLUDED.description,
                    is_venue = EXCLUDED.is_venue, source_url = EXCLUDED.source_url,
                    atmosphere_confidence = COALESCE(EXCLUDED.atmosphere_confidence, locations.atmosphere_confidence),
                    updated_at = now()
                RETURNING id, (xmax = 0) AS inserted, photo_paths
                """,
                {
                    "name": name, "address": address, "category": category, "district": district[0],
                    "lat": lat, "lng": lng, "hours": (row.get("opening_hours") or "").strip() or None,
                    "price": price_level if price_level is not None else default_price,
                    "avg_check": parse_int(row.get("avg_check_uah")),
                    "minutes": visit_minutes if visit_minutes is not None else default_minutes,
                    "description": (row.get("description") or "").strip() or None,
                    "is_venue": is_venue, "source_url": (row.get("source_url") or "").strip() or None,
                    # Теги задано вручну → тегування Haiku цій локації не потрібне.
                    "confidence": 1.0 if tags else None,
                },
            )
            location_id, inserted, existing_paths = cur.fetchone()
            stats["created" if inserted else "updated"] += 1

            # Фото: копіюємо наявні, відсутні тихо пропускаємо.
            target_dir = UPLOADS_DIR / "locations" / str(location_id)
            curated_paths = []
            for file_name in split_list(row.get("photo_file")):
                source = PHOTOS_DIR / file_name
                if not os.path.exists(source):
                    print(f"  {label}: фото {file_name} не знайдено — пропущено")
                    stats["skipped_photos"] += 1
                    continue
                if not is_valid_photo(source):
                    print(f"  {label}: фото {file_name} не JPEG/PNG або > 10 МБ — пропущено")
                    stats["skipped_photos"] += 1
                    continue
                target_dir.mkdir(parents=True, exist_ok=True)
                shutil.copyfile(source, target_dir / file_name)
                curated_paths.append(f"locations/{location_id}/{file_name}")

            # Фото з інших джерел (Serper, адмінка) зберігаємо після кураторських.
            others = [p for p in existing_paths or []
                      if p not in curated_paths and Path(p).name not in curated_photo_names]
            cur.execute("UPDATE locations SET photo_paths = %s WHERE id = %s", (curated_paths + others, location_id))

            if tags:
                cur.execute("DELETE FROM location_tags WHERE location_id = %s AND source = 'Admin'", (location_id,))
                for tag in tags:
                    cur.execute(
                        """
                        INSERT INTO location_tags (location_id, tag_code, confidence, source)
                        VALUES (%s, %s, 1.0, 'Admin')
                        ON CONFLICT (location_id, tag_code)
                        DO UPDATE SET confidence = 1.0, source = 'Admin', updated_at = now()
                        """,
                        (location_id, tag),
                    )

            if is_venue:
                for alias in split_list(row.get("aliases")):
                    cur.execute(
                        "INSERT INTO venue_aliases (location_id, alias) VALUES (%s, %s) ON CONFLICT DO NOTHING",
                        (location_id, alias),
                    )

        conn.commit()

    print(
        f"Готово: створено {stats['created']}, оновлено {stats['updated']}, "
        f"пропущено рядків {stats['skipped_rows']}, пропущено фото {stats['skipped_photos']}"
    )


if __name__ == "__main__":
    main()
