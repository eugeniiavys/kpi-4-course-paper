"""Доразмітка атмосфери опублікованих локацій з бідними тегами через Claude Haiku (spec §4.4) — ідемпотентно.

Цільові локації: Published, у яких менше 2 тегів атмосфери з впевненістю ≥ 0.5 (саме такі генератор бачить як
теги картки). Окремого поля «придатність для компаній» у схемі немає — компанію генератор виводить із тих самих
тегів (with_kids, romantic, lively, quiet, introvert, loud), тож вони теж у довіднику для Haiku.

Пачки по 22 локації (назва, категорія, район, опис, середній чек, години) → 2–4 теги з таблиці atmosphere_tags.
Теги адміністратора (source = Admin) ніколи не змінюються; наявні теги LLM лише підвищують впевненість;
нічого не видаляється — доповнюються лише бідні картки. Схему БД скрипт не змінює.

Спершу оцінка вартості (count_tokens, безкоштовно); зупинка, якщо оцінка > --max-cost.
Кеш відповідей — data/enrich/atmosphere.json (повтор без витрат), фактичні витрати — data/enrich/atmosphere_usage.json.

    scripts/.venv/Scripts/python scripts/tag_atmosphere.py --dry-run
    scripts/.venv/Scripts/python scripts/tag_atmosphere.py --max-cost 0.20
"""
from __future__ import annotations

import argparse
import hashlib
import json

from common import REPO_ROOT, connect, load_dotenv

CACHE_DIR = REPO_ROOT / "data" / "enrich"
CACHE_PATH = CACHE_DIR / "atmosphere.json"
USAGE_PATH = CACHE_DIR / "atmosphere_usage.json"

HAIKU_MODEL = "claude-haiku-5-5"
HAIKU_PRICE_IN, HAIKU_PRICE_OUT = 0.10, 0.50  # $ за 1 млн токенів
BATCH = 22
# Орієнтовний вихід на одну локацію (теги + JSON + міркування при effort=low).
EST_OUTPUT_PER_ITEM = 90
MIN_CONFIDENT = 0.5

SYSTEM = (
    "Ти розмічаєш атмосферу місць Києва для генератора піших сценаріїв дозвілля. Для кожної локації обери 2–4 "
    "найдоречніші теги СТРОГО з переданого довідника (коди англійською) і впевненість 0.5–1.0 для кожного. "
    "Спирайся на назву, категорію, район, опис, середній чек і години роботи, а також на загальновідоме про "
    "відомі місця Києва. Будь реалістичним: «romantic» — для побачення (затишні кав'ярні, оглядові, набережні), "
    "«with_kids» — лише якщо місце справді підходить родині з дітьми, «loud»/«lively» — бари, клуби, людні місця, "
    "«quiet»/«introvert» — тихі, малолюдні, «hidden_gem» — маловідомі, не туристичні, «historic» — історичні "
    "будівлі й музеї, «educational» — музеї, виставки, «art» — галереї, вуличне мистецтво, театри. "
    "Не став суперечливих тегів (quiet і loud разом). Поверни відповідь строго за JSON-схемою, id — як у вхідних даних."
)


def schema(codes: list[str]) -> dict:
    tag = {"type": "object", "additionalProperties": False, "required": ["code", "confidence"],
           "properties": {"code": {"type": "string", "enum": codes}, "confidence": {"type": "number"}}}
    item = {"type": "object", "additionalProperties": False, "required": ["id", "tags"],
            "properties": {"id": {"type": "integer"}, "tags": {"type": "array", "items": tag}}}
    return {"type": "object", "additionalProperties": False, "required": ["items"],
            "properties": {"items": {"type": "array", "items": item}}}


def load_vocabulary(cur) -> dict[str, str]:
    cur.execute("SELECT code, name_uk FROM atmosphere_tags ORDER BY code")
    return dict(cur.fetchall())


def load_targets(cur) -> list[dict]:
    cur.execute(
        """
        SELECT l.id::text, l.name, l.category_code, c.name_uk, d.name_uk, l.description, l.avg_check_uah, l.opening_hours,
               coalesce((SELECT json_agg(json_build_array(t.tag_code, t.confidence, t.source))
                         FROM location_tags t WHERE t.location_id = l.id), '[]')
        FROM locations l
        JOIN categories c ON c.code = l.category_code
        LEFT JOIN districts d ON d.code = l.district_code
        WHERE l.status = 'Published'
          AND (SELECT count(*) FROM location_tags t WHERE t.location_id = l.id AND t.confidence >= %s) < 2
        ORDER BY l.id
        """,
        (MIN_CONFIDENT,),
    )
    keys = ["id", "name", "category", "category_uk", "district_uk", "description", "avg_check", "hours", "tags"]
    return [dict(zip(keys, row)) for row in cur.fetchall()]


def payload(batch: list[dict], vocabulary: dict[str, str]) -> str:
    rows = [{"id": i, "назва": l["name"], "категорія": l["category_uk"], "район": l["district_uk"],
             "опис": (l["description"] or "")[:300] or None,
             "середній_чек_грн": l["avg_check"], "години": l["hours"] or None}
            for i, l in enumerate(batch)]
    return ("Довідник тегів: " + json.dumps(vocabulary, ensure_ascii=False)
            + "\nЛокації: " + json.dumps(rows, ensure_ascii=False))


def fields_key(loc: dict) -> str:
    raw = json.dumps([loc["name"], loc["category"], loc["district_uk"], loc["description"], loc["avg_check"],
                      loc["hours"]], ensure_ascii=False)
    return hashlib.sha1(raw.encode()).hexdigest()


def apply(cur, loc: dict, tags: list[dict], known: set[str]) -> int:
    """Доповнює теги однієї локації в одній транзакції; Admin-теги не чіпає. Повертає кількість змінених рядків."""
    changed = 0
    for tag in tags[:4]:
        code, confidence = tag["code"], max(MIN_CONFIDENT, min(1.0, float(tag["confidence"])))
        if code not in known:
            continue
        cur.execute(
            """
            INSERT INTO location_tags (location_id, tag_code, confidence, source) VALUES (%s, %s, %s, 'Llm')
            ON CONFLICT (location_id, tag_code) DO UPDATE SET confidence = EXCLUDED.confidence, updated_at = now()
            WHERE location_tags.source = 'Llm' AND location_tags.confidence < EXCLUDED.confidence
            """,
            (loc["id"], code, confidence),
        )
        changed += cur.rowcount
    if changed:
        cur.execute("UPDATE locations SET atmosphere_confidence = greatest(coalesce(atmosphere_confidence, 0), %s), "
                    "updated_at = now() WHERE id = %s",
                    (max(float(t["confidence"]) for t in tags), loc["id"]))
    return changed


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--max-cost", type=float, default=0.20, help="ліміт витрат на Haiku за запуск, $")
    parser.add_argument("--dry-run", action="store_true", help="лише оцінка вартості, без викликів і змін")
    args = parser.parse_args()
    load_dotenv()
    CACHE_DIR.mkdir(parents=True, exist_ok=True)
    cache = json.loads(CACHE_PATH.read_text(encoding="utf-8")) if CACHE_PATH.exists() else {}
    usage = json.loads(USAGE_PATH.read_text(encoding="utf-8")) if USAGE_PATH.exists() else \
        {"input_tokens": 0, "output_tokens": 0, "cost_usd": 0.0, "requests": 0}

    conn = connect()
    conn.commit()
    conn.autocommit = True
    with conn.cursor() as cur:
        vocabulary = load_vocabulary(cur)
        targets = load_targets(cur)
    codes = list(vocabulary)
    out_schema = schema(codes)
    todo = [l for l in targets if (c := cache.get(l["id"])) is None or c["key"] != fields_key(l)]
    batches = [todo[i:i + BATCH] for i in range(0, len(todo), BATCH)]
    print(f"Довідник ({len(codes)}): {', '.join(codes)}")
    print(f"Локацій з < 2 впевненими тегами: {len(targets)}; з кешу {len(targets) - len(todo)}, "
          f"до розмітки {len(todo)} ({len(batches)} запитів)")

    import anthropic

    client = anthropic.Anthropic()
    est = 0.0
    if batches:
        tokens_in = sum(client.messages.count_tokens(
            model=HAIKU_MODEL, system=SYSTEM, messages=[{"role": "user", "content": payload(b, vocabulary)}]).input_tokens
            + 400 for b in batches)
        est = (tokens_in * HAIKU_PRICE_IN + len(todo) * EST_OUTPUT_PER_ITEM * HAIKU_PRICE_OUT) / 1_000_000
        print(f"Оцінка: ≈ {tokens_in} вх. токенів → ≈ ${est:.4f} (ліміт ${args.max_cost:.2f})")
    if args.dry_run:
        return
    if est > args.max_cost:
        raise SystemExit("Оцінка перевищує --max-cost — нічого не відправлено")

    run_cost = 0.0
    for n, batch in enumerate(batches, 1):
        if run_cost >= args.max_cost:
            print("Досягнуто --max-cost — зупинка")
            break
        response = client.messages.create(
            model=HAIKU_MODEL, max_tokens=8000, system=SYSTEM,
            output_config={"effort": "low", "format": {"type": "json_schema", "schema": out_schema}},
            messages=[{"role": "user", "content": payload(batch, vocabulary)}],
        )
        cost = (response.usage.input_tokens * HAIKU_PRICE_IN + response.usage.output_tokens * HAIKU_PRICE_OUT) / 1_000_000
        run_cost += cost
        usage["input_tokens"] += response.usage.input_tokens
        usage["output_tokens"] += response.usage.output_tokens
        usage["cost_usd"] = round(usage["cost_usd"] + cost, 6)
        usage["requests"] += 1
        USAGE_PATH.write_text(json.dumps(usage, indent=1), encoding="utf-8")
        if response.stop_reason != "end_turn":
            print(f"  Пачка {n}: stop_reason={response.stop_reason} — пропущено")
            continue
        text = next(b.text for b in response.content if b.type == "text")
        for item in json.loads(text)["items"]:
            if 0 <= item["id"] < len(batch) and item["tags"]:
                loc = batch[item["id"]]
                cache[loc["id"]] = {"key": fields_key(loc), "tags": item["tags"]}
        CACHE_PATH.write_text(json.dumps(cache, ensure_ascii=False, indent=1), encoding="utf-8")
        print(f"  Пачка {n}/{len(batches)}: ${cost:.4f}", flush=True)

    known = set(codes)
    rows = locations = 0
    for loc in targets:
        if (c := cache.get(loc["id"])) and c["key"] == fields_key(loc):
            with conn.transaction(), conn.cursor() as cur:
                changed = apply(cur, loc, c["tags"], known)
            rows += changed
            locations += 1 if changed else 0
    with conn.cursor() as cur:
        remaining = len(load_targets(cur))
    print(f"Оновлено локацій: {locations} (рядків тегів: {rows}); лишилось бідних: {remaining}; "
          f"витрати запуску ${run_cost:.4f}, усього ${usage['cost_usd']:.4f}")


if __name__ == "__main__":
    main()
