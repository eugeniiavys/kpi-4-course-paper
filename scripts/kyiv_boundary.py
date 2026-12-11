"""Полігони 10 районів Києва з OSM → таблиця districts (Етап 1).

Межа міста = об'єднання районів, тож окремо її не зберігаємо.
Overpass віддає лінії-члени relation'ів, а полігони з них збирає PostGIS (ST_BuildArea) —
зовнішні Python-бібліотеки для геометрії не потрібні.

Результат кешується в scripts/data/kyiv_districts.geojson (його можна комітити);
повторний запуск читає кеш, --refresh — завантажити з Overpass заново.

Запуск:  scripts/.venv/Scripts/python scripts/kyiv_boundary.py [--refresh]
"""
from __future__ import annotations

import argparse
import json

from common import DATA_DIR, connect, overpass

CACHE = DATA_DIR / "kyiv_districts.geojson"

# relation Києва в OSM; area id = 3 600 000 000 + id relation'а
KYIV_RELATION_ID = 421866

DISTRICT_CODES = {
    "Голосіївський район": "holosiivskyi",
    "Дарницький район": "darnytskyi",
    "Деснянський район": "desnianskyi",
    "Дніпровський район": "dniprovskyi",
    "Оболонський район": "obolonskyi",
    "Печерський район": "pecherskyi",
    "Подільський район": "podilskyi",
    "Святошинський район": "sviatoshynskyi",
    "Солом'янський район": "solomianskyi",
    "Шевченківський район": "shevchenkivskyi",
}


def normalize(name: str) -> str:
    """Уніфікує апостроф (в OSM трапляються ’ і ʼ)."""
    return name.replace("’", "'").replace("ʼ", "'").strip()


def fetch_from_overpass(conn) -> dict:
    """Завантажує межі районів і збирає з ліній мультиполігони засобами PostGIS → GeoJSON FeatureCollection."""
    query = f"""
    [out:json][timeout:180];
    area({3600000000 + KYIV_RELATION_ID})->.kyiv;
    rel(area.kyiv)["boundary"="administrative"]["admin_level"="10"]["name"~"район$"];
    out geom;
    """
    print("Overpass: завантаження меж районів…", flush=True)
    data = overpass(query)

    features = []
    with conn.cursor() as cur:
        for rel in data["elements"]:
            name = normalize(rel["tags"].get("name:uk") or rel["tags"]["name"])
            code = DISTRICT_CODES.get(name)
            if code is None:
                print(f"  Пропущено невідомий район: {name}")
                continue
            # Лінії зовнішніх членів relation'а у WKT: LINESTRING(lng lat, …)
            lines = [
                "LINESTRING(" + ",".join(f"{p['lon']} {p['lat']}" for p in m["geometry"]) + ")"
                for m in rel["members"]
                if m["type"] == "way" and m.get("role") in ("outer", "") and len(m.get("geometry", [])) >= 2
            ]
            cur.execute(
                """
                SELECT ST_AsGeoJSON(ST_Multi(ST_CollectionExtract(ST_MakeValid(
                    ST_BuildArea(ST_Collect(ST_GeomFromText(l, 4326)))), 3)), 6)
                FROM unnest(%s::text[]) AS l
                """,
                (lines,),
            )
            geometry = cur.fetchone()[0]
            if geometry is None:
                print(f"  Не вдалося зібрати полігон: {name}")
                continue
            features.append({
                "type": "Feature",
                "properties": {"code": code, "name_uk": name, "osm_relation": rel["id"]},
                "geometry": json.loads(geometry),
            })

    return {"type": "FeatureCollection", "features": features}


def main() -> None:
    parser = argparse.ArgumentParser(description="Полігони районів Києва → districts")
    parser.add_argument("--refresh", action="store_true", help="завантажити з Overpass, ігноруючи кеш")
    args = parser.parse_args()

    with connect() as conn:
        if CACHE.exists() and not args.refresh:
            print(f"Читаю кеш {CACHE.name}")
            collection = json.loads(CACHE.read_text(encoding="utf-8"))
        else:
            collection = fetch_from_overpass(conn)
            CACHE.write_text(json.dumps(collection, ensure_ascii=False), encoding="utf-8")
            print(f"Збережено кеш {CACHE.name}")

        with conn.cursor() as cur:
            for feature in collection["features"]:
                props = feature["properties"]
                cur.execute(
                    """
                    INSERT INTO districts (code, name_uk, geom)
                    VALUES (%s, %s, ST_GeomFromGeoJSON(%s)::geography)
                    ON CONFLICT (code) DO UPDATE
                      SET name_uk = EXCLUDED.name_uk, geom = EXCLUDED.geom, updated_at = now()
                    """,
                    (props["code"], props["name_uk"], json.dumps(feature["geometry"])),
                )
            cur.execute("SELECT count(*), round((sum(ST_Area(geom)) / 1e6)::numeric, 1) FROM districts")
            count, area = cur.fetchone()
        conn.commit()

    print(f"Готово: районів у БД — {count}, загальна площа ≈ {area} км² (Київ ≈ 839 км²)")
    if count != 10:
        print("УВАГА: очікувалося 10 районів")


if __name__ == "__main__":
    main()
