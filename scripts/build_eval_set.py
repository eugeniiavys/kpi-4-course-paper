"""Тестовий набір для показника релевантності (GEN-08, spec §4.8).

1. Будує 25–30 різноманітних анкет (компанія × інтереси × атмосфера × бюджет × тривалість × подія × старт),
   проганяє їх через генератор `POST /api/scenarios/generate` (сервер має бути запущений).
2. Оцінює сценарії незалежним LLM-суддею Claude Sonnet 5.5 через Message Batches API (−50 % вартості):
   суддя бачить лише анкету й дані точок, без балів генератора.
3. Записує оцінки в `scenario_judgements`; фонова задача сервера протягом хвилини перераховує показники.

Кеш: `data/eval/eval_set.json` (анкети й id сценаріїв) і `data/eval/batch.json` (незавершений батч) —
повторний запуск не генерує й не оцінює заново те, що вже є. Перед відправкою показує оцінку вартості
й питає підтвердження, якщо вона більша за `--max-cost`.

    scripts/.venv/Scripts/python scripts/build_eval_set.py --dry-run     # лише анкети, без викликів
    scripts/.venv/Scripts/python scripts/build_eval_set.py               # генерація + оцінка
"""
from __future__ import annotations

import argparse
import json
import math
import os
import random
import sys
import time
import urllib.error
import urllib.request
from datetime import datetime, timedelta, timezone
from pathlib import Path

from common import REPO_ROOT, connect, load_dotenv

try:
    from zoneinfo import ZoneInfo

    KYIV = ZoneInfo("Europe/Kyiv")
except Exception:  # на Windows без пакета tzdata
    KYIV = timezone(timedelta(hours=2))

JUDGE_MODEL = "claude-sonnet-5-5"
# Ціни Sonnet 5.5 за 1M токенів (вхід / вихід); Message Batches — −50 %.
PRICE_IN, PRICE_OUT = 2.00, 10.00
BATCH_DISCOUNT = 0.5
# Орієнтовний вихід на сценарій: міркування (effort medium) + JSON з коментарями.
EST_OUTPUT_TOKENS = 1500

EVAL_DIR = REPO_ROOT / "data" / "eval"
EVAL_SET = EVAL_DIR / "eval_set.json"
BATCH_FILE = EVAL_DIR / "batch.json"

COMPANIES = ["Solo", "Couple", "Friends", "Family"]
INTERESTS = ["History", "Culture", "Architecture", "Food", "Nature", "Nightlife"]
ATMOSPHERES = ["Romantic", "Introvert", "Instagrammable", "HiddenGem"]
BUDGETS = [None, 0, 200, 400, 700, 1200]
DURATIONS = [2, 3, 4, 5, 6, 8]
WANT_EVENT = ["Any", "Yes", "No"]
START_HOURS = [10, 12, 14, 17, 19]
# Категорії, які генератор не пропонує родині з дітьми (Scoring.AdultOnlyCategories).
ADULT_ONLY = {"nightclub", "bar", "pub"}
# Нічне життя шукають у центрі, а не в спальному районі.
CENTRAL_DISTRICTS = ["shevchenkivskyi", "podilskyi", "pecherskyi"]
# Старт точкою на карті — частина анкет; решта — район зі списку.
START_POINTS = [(50.4501, 30.5234), (50.4655, 30.5155), (50.4416, 30.5196), (50.4510, 30.5980)]

LABELS = {
    "Solo": "alone",
    "Couple": "a couple (date)",
    "Friends": "a group of friends",
    "Family": "a family with children",
    "History": "history",
    "Culture": "culture (museums, theatres, galleries)",
    "Architecture": "architecture",
    "Food": "food and cafes",
    "Nature": "nature and parks",
    "Nightlife": "nightlife (bars, clubs)",
    "Romantic": "romantic",
    "Introvert": "quiet, few people (introvert-friendly)",
    "Instagrammable": "photogenic / instagrammable",
    "HiddenGem": "hidden gems (lesser-known places)",
    "Yes": "wants to attend an event (concert, show) during the walk",
    "Any": "an event is optional",
    "No": "does not want events",
}

JUDGE_SYSTEM = """You are an independent evaluator of walking leisure plans in Kyiv, Ukraine.
You get a user's questionnaire answers and one generated plan (ordered stops with arrival times).
Judge only whether the plan fits the questionnaire. You do not see how the plan was built.

Check five criteria:
- company: the places suit who is going (e.g. no nightclubs for a family with children, cosy places for a date).
- interest: the stops match the chosen interests; with several interests, most of them are covered.
- atmosphere: the places fit the chosen atmosphere (use their atmosphere tags, category and what you know about well-known Kyiv places).
- budget: the per-person cost stays within the budget (no budget = any cost is fine; budget 0 = free places only).
- time: the plan fits the chosen duration (up to +10 %), places are plausibly open at arrival (opening hours, OSM format), walks between stops are reasonable (about 20 minutes or less each), event start times are met.

Score 1-5 for the whole plan:
5 - fits every criterion well; 4 - fits, with minor issues; 3 - one clear mismatch; 2 - several mismatches; 1 - does not fit the request.
Set ok=false for a criterion with a clear mismatch. Write every comment and the summary in Ukrainian, at most 25 words each."""

CRITERION = {
    "type": "object",
    "additionalProperties": False,
    "required": ["ok", "comment"],
    "properties": {"ok": {"type": "boolean"}, "comment": {"type": "string"}},
}
JUDGE_SCHEMA = {
    "type": "object",
    "additionalProperties": False,
    "required": ["score", "criteria", "summary"],
    "properties": {
        "score": {"type": "integer", "description": "1-5"},
        "criteria": {
            "type": "object",
            "additionalProperties": False,
            "required": ["company", "interest", "atmosphere", "budget", "time"],
            "properties": {k: CRITERION for k in ["company", "interest", "atmosphere", "budget", "time"]},
        },
        "summary": {"type": "string"},
    },
}


def balanced(values: list, n: int, rng: random.Random) -> list:
    """n значень, де кожне з values трапляється майже порівну, у випадковому порядку."""
    items = (values * math.ceil(n / len(values)))[:n]
    rng.shuffle(items)
    return items


def build_questionnaires(n: int, districts: list[str], events: list[tuple[datetime, str, int | None, str]], seed: int) -> list[dict]:
    """
    Анкети, що покривають усі значення кожного кроку (spec §4.8), без суперечливих комбінацій:
    нічне життя — не для родини, не зранку й у центрі; бюджет 0 — без «їжі» й нічного життя (безкоштовних закладів немає);
    «хочу подію» — на дату й у районі реальної опублікованої події, яку генератор може взяти: бюджет вміщає квиток,
    для родини — не в клубі, для нічного життя — увечері (events: початок, район, мінімальна ціна, категорія майданчика).
    """
    rng = random.Random(seed)
    companies = balanced(COMPANIES, n, rng)
    primary = balanced(INTERESTS, n, rng)
    interest_counts = balanced([1, 1, 2, 2, 3], n, rng)
    atmospheres = balanced(ATMOSPHERES, n, rng)
    budgets = balanced(BUDGETS, n, rng)
    durations = balanced(DURATIONS, n, rng)
    want_events = balanced(WANT_EVENT, n, rng)
    hours = balanced(START_HOURS, n, rng)
    starts = balanced([{"districtCode": d} for d in districts]
                      + [{"lat": lat, "lng": lng} for lat, lng in START_POINTS], n, rng)

    today = datetime.now(KYIV).date()
    earliest = datetime.now(KYIV) + timedelta(hours=2)
    yes_count = want_events.count("Yes")
    yes_seen = 0
    result = []
    for i in range(n):
        interests = [primary[i]] + rng.sample([x for x in INTERESTS if x != primary[i]], interest_counts[i] - 1)
        if companies[i] == "Family" and "Nightlife" in interests:
            interests = [x for x in interests if x != "Nightlife"] or ["Nature"]
        budget = budgets[i]
        if budget == 0 and ({"Food", "Nightlife"} & set(interests)):
            budget = 200
        duration = durations[i]
        start = starts[i]
        if "Nightlife" in interests and start.get("districtCode") not in CENTRAL_DISTRICTS:
            start = {"districtCode": CENTRAL_DISTRICTS[i % len(CENTRAL_DISTRICTS)]}

        hour = max(hours[i], 17) if "Nightlife" in interests else hours[i]
        # Природа взимку — удень: після 17:00 генератор не пропонує парки (spec §4.1, сезонність).
        cold = today.month in (11, 12, 1, 2, 3)
        if cold and {"Nature", "Nightlife"} <= set(interests):
            interests = [("Culture" if "Culture" not in interests else "Architecture") if x == "Nature" else x for x in interests]
        if cold and "Nature" in interests:
            hour = min(hour, 12)
        day = today + timedelta(days=1 + i % 12)
        start_at = datetime(day.year, day.month, day.day, hour, 0, tzinfo=KYIV)
        # Пізній старт із довгою прогулянкою виходить за північ — зсуваємо раніше.
        if hour + duration > 23:
            start_at = start_at.replace(hour=max(10, 23 - duration))

        # Події, які генератор справді може взяти для цієї анкети: для родини — не в клубах і барах,
        # для нічного життя — увечері.
        suitable = [ev for ev in events
                    if not (companies[i] == "Family" and ev[3] in ADULT_ONLY)
                    and not ("Nightlife" in interests and ev[0].astimezone(KYIV).hour < 18)]
        if want_events[i] == "Yes" and suitable:
            # Події рівномірно по списку; подія — наприкінці прогулянки (≈ 2 год до кінця), старт — у районі майданчика.
            event_start, event_district, price_min, _ = suitable[(yes_seen * len(suitable) // max(1, yes_count)) % len(suitable)]
            yes_seen += 1
            # Бюджет має вміщати квиток (генератор відсіює події дорожчі за бюджет) і ще хоча б одну кав'ярню.
            if budget is not None and price_min and budget < price_min + 200:
                budget = (price_min + 300 + 99) // 100 * 100
            duration = max(duration, 4 if "Nature" in interests else 3)
            local = event_start.astimezone(KYIV).replace(minute=0, second=0, microsecond=0)
            if "Nightlife" in interests:
                # Нічне життя — від вечора: подія через годину після старту, прогулянка не до ранку.
                duration = min(duration, 6)
                lead = 1
            else:
                lead = duration - 2
            start_at = max(local - timedelta(hours=lead),
                           earliest.replace(minute=0, second=0, microsecond=0) + timedelta(hours=1))
            # З природою — подовжуємо прогулянку, щоб парк вмістився до 17:00.
            while cold and "Nature" in interests and start_at.hour >= 16 and duration < 8 and start_at - timedelta(hours=1) >= earliest:
                duration += 1
                start_at -= timedelta(hours=1)
            start = {"districtCode": event_district}

        result.append({
            "company": companies[i],
            "interests": interests,
            "atmosphere": atmospheres[i],
            "budgetPerPerson": budget,
            "durationHours": duration,
            "wantEvent": want_events[i],
            "start": start,
            "startAt": start_at.isoformat(),
        })
    return result


def load_events(conn) -> list[tuple[datetime, str, int | None, str]]:
    """Опубліковані події з майданчиком у довіднику, які генератор може взяти (від +3 год до +29 днів)."""
    with conn.cursor() as cur:
        cur.execute(
            """
            SELECT e.starts_at, l.district_code, e.price_min, l.category_code FROM events e JOIN locations l ON l.id = e.venue_id
            WHERE e.status = 'Published' AND e.duplicate_of_id IS NULL AND l.status = 'Published'
              AND e.starts_at BETWEEN now() + interval '3 hours' AND now() + interval '29 days'
            ORDER BY e.starts_at
            """
        )
        return cur.fetchall()


def post_json(url: str, body: dict) -> tuple[int, dict]:
    """POST JSON → (статус, тіло)."""
    request = urllib.request.Request(url, data=json.dumps(body).encode(), method="POST",
                                     headers={"Content-Type": "application/json", "Accept": "application/json"})
    try:
        with urllib.request.urlopen(request, timeout=120) as response:
            return response.status, json.loads(response.read())
    except urllib.error.HTTPError as error:
        try:
            return error.code, json.loads(error.read())
        except json.JSONDecodeError:
            return error.code, {}


def generate(api: str, questionnaires: list[dict], variants: int, conn) -> list[dict]:
    """Проганяє анкети через генератор; оцінювані сценарії позначає збереженими, щоб їх не видалило прибирання гостьових."""
    items = []
    for i, q in enumerate(questionnaires, 1):
        for attempt in range(6):
            status, body = post_json(f"{api}/scenarios/generate", q)
            if status != 429:
                break
            # Ліміт генерацій — 10 за хвилину з одного IP (NFR-11).
            time.sleep(15)
        if status != 200:
            print(f"  [{i}] помилка {status}: {body.get('title') or body}")
            items.append({"questionnaire": q, "scenario_ids": [], "notice": f"http_{status}"})
            continue
        ids = [v["id"] for v in body.get("variants", [])[:variants]]
        print(f"  [{i}/{len(questionnaires)}] {q['company']}, {'+'.join(q['interests'])}, {q['atmosphere']}, "
              f"{q['budgetPerPerson']} грн, {q['durationHours']} год → {len(ids)} сценар. {body.get('notice') or ''}")
        items.append({"questionnaire": q, "scenario_ids": ids, "notice": body.get("notice")})
        if ids:
            with conn.transaction(), conn.cursor() as cur:
                cur.execute("UPDATE scenarios SET is_saved = true WHERE id = ANY(%s::uuid[])", (ids,))
        time.sleep(6.5)
    return items


def load_scenario(conn, scenario_id: str) -> dict | None:
    """
    Дані сценарію для судді: анкета, підсумки й фактичні атрибути карток, з якими працював генератор (назва, категорія,
    короткий опис, теги атмосфери, години, середній чек, час перебування, перехід) — без балів генератора (match_score).
    """
    with conn.cursor() as cur:
        cur.execute("SELECT params, total_minutes, total_cost_uah FROM scenarios WHERE id = %s", (scenario_id,))
        row = cur.fetchone()
        if row is None:
            return None
        params, total_minutes, total_cost = row
        cur.execute(
            """
            SELECT p.arrive_at, p.stay_minutes, p.walk_minutes_from_prev, p.walk_meters_from_prev, p.est_cost_uah,
                   p.is_fixed_time, coalesce(e.title, l.name), vl.name, c.name_uk, vl.opening_hours, vl.price_level,
                   vl.avg_check_uah, left(nullif(btrim(coalesce(e.description, l.description, '')), ''), 220),
                   CASE WHEN e.id IS NOT NULL
                        THEN (SELECT array_agg(t.name_uk) FROM atmosphere_tags t WHERE t.code = ANY(e.atmosphere_tags))
                        ELSE (SELECT array_agg(t.name_uk) FROM location_tags lt JOIN atmosphere_tags t ON t.code = lt.tag_code
                              WHERE lt.location_id = l.id) END
            FROM scenario_points p
            LEFT JOIN events e ON e.id = p.event_id
            LEFT JOIN locations l ON l.id = p.location_id
            LEFT JOIN locations vl ON vl.id = coalesce(p.location_id, e.venue_id)
            LEFT JOIN categories c ON c.code = vl.category_code
            WHERE p.scenario_id = %s ORDER BY p.position
            """,
            (scenario_id,),
        )
        points = cur.fetchall()
    return {"params": params, "total_minutes": total_minutes, "total_cost": total_cost, "points": points}


def local(dt: datetime) -> str:
    return dt.astimezone(KYIV).strftime("%a %H:%M")


def judge_prompt(s: dict) -> str:
    """Текст для судді: анкета і точки сценарію."""
    p = s["params"]
    budget = p.get("budgetPerPerson")
    start = p.get("startDistrictCode") or f"{p.get('startLat'):.4f}, {p.get('startLng'):.4f}"
    start_at = datetime.fromisoformat(p["startAt"].replace("Z", "+00:00"))
    lines = [
        "Questionnaire:",
        f"- company: {LABELS.get(p['company'], p['company'])}",
        f"- interests: {', '.join(LABELS.get(i, i) for i in p.get('interests', []))}",
        f"- atmosphere: {LABELS.get(p['atmosphere'], p['atmosphere'])}",
        f"- budget per person: {'no limit' if budget is None else f'{budget} UAH'}",
        f"- duration: {p['durationHours']} h, start {start_at.astimezone(KYIV).strftime('%A %Y-%m-%d %H:%M')} (Kyiv time)",
        f"- events: {LABELS.get(p.get('wantEvent', 'Any'))}",
        f"- start: {start}",
        "",
        f"Plan: total {s['total_minutes']} min, estimated cost {s['total_cost']} UAH per person.",
    ]
    for n, (arrive, stay, walk_min, walk_m, cost, fixed, name, venue, category, hours, price, avg_check, description,
            tags) in enumerate(s["points"], 1):
        kind = f"EVENT at {venue}, fixed start" if fixed else "place"
        check = f"average check {avg_check} UAH" if avg_check is not None else "average check unknown"
        lines.append(
            f"{n}. {local(arrive)} — {name} ({kind}); category: {category or '—'}; "
            f"description: {description or '—'}; "
            f"atmosphere tags: {', '.join(tags) if tags else '—'}; price level {price}/3, {check}, est. {cost} UAH; "
            f"opening hours: {hours or 'unknown'}; stay {stay} min; walk from previous: {walk_min} min ({walk_m} m)")
    return "\n".join(lines)


def request_params(prompt: str) -> dict:
    return {
        "model": JUDGE_MODEL,
        "max_tokens": 8000,
        "thinking": {"type": "adaptive"},
        "output_config": {"effort": "medium", "format": {"type": "json_schema", "schema": JUDGE_SCHEMA}},
        "system": JUDGE_SYSTEM,
        "messages": [{"role": "user", "content": prompt}],
    }


def parse_verdict(message) -> dict | None:
    """JSON вердикту з відповіді; None — відмова, обрізана відповідь або некоректний бал."""
    if message.stop_reason in ("refusal", "max_tokens"):
        return None
    text = next((b.text for b in message.content if b.type == "text"), "")
    try:
        verdict = json.loads(text)
    except json.JSONDecodeError:
        return None
    return verdict if isinstance(verdict.get("score"), int) and 1 <= verdict["score"] <= 5 else None


def save_verdict(conn, scenario_id: str, verdict: dict, batch_id: str | None) -> None:
    """Одна оцінка — одна транзакція."""
    with conn.transaction(), conn.cursor() as cur:
        cur.execute(
            "INSERT INTO scenario_judgements (scenario_id, model, score, reasons, summary, batch_id) "
            "VALUES (%s, %s, %s, %s::jsonb, %s, %s)",
            (scenario_id, JUDGE_MODEL, verdict["score"], json.dumps(verdict["criteria"], ensure_ascii=False),
             verdict.get("summary", "")[:2000], batch_id),
        )
        # Оцінений сценарій не має зникнути разом з оцінкою під час прибирання гостьових (24 год).
        cur.execute("UPDATE scenarios SET is_saved = true WHERE id = %s", (scenario_id,))


def estimate_cost(client, prompts: dict[str, str], batch: bool) -> float:
    """Вхідні токени — точно через count_tokens (безкоштовно), вихідні — орієнтовно."""
    tokens_in = 0
    for prompt in prompts.values():
        counted = client.messages.count_tokens(model=JUDGE_MODEL, system=JUDGE_SYSTEM,
                                               messages=[{"role": "user", "content": prompt}])
        # +400 — JSON-схема structured output, яку count_tokens тут не враховує.
        tokens_in += counted.input_tokens + 400
    tokens_out = EST_OUTPUT_TOKENS * len(prompts)
    cost = (tokens_in * PRICE_IN + tokens_out * PRICE_OUT) / 1_000_000 * (BATCH_DISCOUNT if batch else 1)
    print(f"Оцінка вартості: {len(prompts)} сценаріїв, ≈ {tokens_in} вх. + ≈ {tokens_out} вих. токенів "
          f"→ ≈ ${cost:.2f}{' (batch −50 %)' if batch else ''}")
    return cost


def run_batch(client, conn, prompts: dict[str, str]) -> None:
    """Відправляє батч (або продовжує незавершений), чекає результатів і записує оцінки."""
    if BATCH_FILE.exists():
        state = json.loads(BATCH_FILE.read_text(encoding="utf-8"))
        print(f"Продовжую незавершений батч {state['batch_id']}")
    else:
        # custom_id — лише [a-zA-Z0-9_-] до 64 символів; uuid підходить.
        batch = client.messages.batches.create(requests=[
            {"custom_id": sid, "params": request_params(prompt)} for sid, prompt in prompts.items()])
        state = {"batch_id": batch.id, "scenario_ids": list(prompts)}
        BATCH_FILE.write_text(json.dumps(state), encoding="utf-8")
        print(f"Батч {batch.id} відправлено ({len(prompts)} запитів); зазвичай кілька хвилин, максимум 24 год")

    while True:
        batch = client.messages.batches.retrieve(state["batch_id"])
        if batch.processing_status == "ended":
            break
        c = batch.request_counts
        print(f"  {batch.processing_status}: в обробці {c.processing}, готово {c.succeeded}, помилок {c.errored}", flush=True)
        time.sleep(30)

    saved = failed = 0
    for result in client.messages.batches.results(state["batch_id"]):
        verdict = parse_verdict(result.result.message) if result.result.type == "succeeded" else None
        if verdict is None:
            failed += 1
            print(f"  {result.custom_id}: без оцінки ({result.result.type})")
            continue
        save_verdict(conn, result.custom_id, verdict, state["batch_id"])
        saved += 1
    BATCH_FILE.unlink()
    print(f"Записано оцінок: {saved}; без оцінки: {failed}")


def run_sync(client, conn, prompts: dict[str, str]) -> None:
    """Послідовні запити без батчу (повна ціна); кожна оцінка записується одразу — перерваний запуск продовжиться."""
    for i, (sid, prompt) in enumerate(prompts.items(), 1):
        message = client.messages.create(**request_params(prompt))
        verdict = parse_verdict(message)
        if verdict is None:
            print(f"  [{i}] {sid}: без оцінки ({message.stop_reason})")
            continue
        save_verdict(conn, sid, verdict, None)
        print(f"  [{i}/{len(prompts)}] {sid}: {verdict['score']}")


def report(conn, ids: list[str]) -> None:
    """Підсумок по тестовому набору: релевантність і розподіл оцінок."""
    with conn.cursor() as cur:
        cur.execute(
            """
            SELECT DISTINCT ON (scenario_id) score, summary FROM scenario_judgements
            WHERE scenario_id = ANY(%s::uuid[]) ORDER BY scenario_id, created_at DESC
            """,
            (ids,),
        )
        rows = cur.fetchall()
    if not rows:
        return
    good = sum(1 for score, _ in rows if score >= 4)
    print(f"\nРелевантність тестового набору: {good}/{len(rows)} = {100 * good / len(rows):.1f} % (ціль ≥ 80 %)")
    print("Розподіл оцінок: " + ", ".join(f"{s}: {sum(1 for r in rows if r[0] == s)}" for s in range(5, 0, -1)))
    for score, summary in sorted(rows)[:5]:
        if score <= 3:
            print(f"  {score} — {summary}")
    print("Сторінка показників оновиться протягом хвилини (фонова задача сервера).")


def release_previous_set(conn) -> None:
    """
    Новий набір замінює попередній: оцінки старого видаляються (історія значень показника лишається в metric_snapshots),
    його сценарії знову тимчасові й зникнуть під час прибирання гостьових. Файл набору зберігається з датою.
    """
    old = json.loads(EVAL_SET.read_text(encoding="utf-8"))
    ids = [sid for item in old for sid in item["scenario_ids"]]
    with conn.transaction(), conn.cursor() as cur:
        cur.execute("DELETE FROM scenario_judgements WHERE scenario_id = ANY(%s::uuid[])", (ids,))
        deleted = cur.rowcount
        cur.execute("UPDATE scenarios SET is_saved = false WHERE id = ANY(%s::uuid[]) AND owner_id IS NULL", (ids,))
    backup = EVAL_DIR / f"eval_set.{datetime.now(KYIV):%Y%m%d-%H%M}.json"
    EVAL_SET.rename(backup)
    print(f"Попередній набір замінено: видалено оцінок {deleted}, файл → {backup.relative_to(REPO_ROOT)}")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--count", type=int, default=28, help="кількість анкет (25–30)")
    parser.add_argument("--variants", type=int, default=1, choices=[1, 2, 3],
                        help="скільки варіантів кожної анкети оцінювати (1 — найкращий)")
    parser.add_argument("--api", default=os.environ.get("CITYSCRIPT_API_URL", "http://localhost:8080/api"),
                        help="адреса API (у Docker — через nginx клієнта)")
    parser.add_argument("--seed", type=int, default=2026)
    parser.add_argument("--regenerate", action="store_true", help="новий набір замість кешованого (оцінки старого видаляються)")
    parser.add_argument("--sync", action="store_true", help="послідовні запити замість Message Batches (дорожче вдвічі)")
    parser.add_argument("--max-cost", type=float, default=0.5, help="без підтвердження, якщо оцінка вартості не більша ($)")
    parser.add_argument("--yes", action="store_true", help="не питати підтвердження")
    parser.add_argument("--dry-run", action="store_true", help="лише показати анкети, без генерації й оцінки")
    args = parser.parse_args()

    load_dotenv()
    conn = connect()
    # Інакше conn.transaction() — лише savepoint у неявній транзакції, і на виході все відкотиться.
    conn.commit()
    conn.autocommit = True
    EVAL_DIR.mkdir(parents=True, exist_ok=True)

    with conn.cursor() as cur:
        cur.execute("SELECT code FROM districts ORDER BY code")
        districts = [r[0] for r in cur.fetchall()]
    if not districts:
        sys.exit("Немає районів: спершу запустіть scripts/kyiv_boundary.py")
    events = load_events(conn)
    print(f"Опублікованих подій для анкет «хочу подію»: {len(events)}")

    if args.dry_run:
        for i, q in enumerate(build_questionnaires(args.count, districts, events, args.seed), 1):
            print(f"{i:2}. {json.dumps(q, ensure_ascii=False)}")
        n = args.count * args.variants
        est = n * (3000 * PRICE_IN + EST_OUTPUT_TOKENS * PRICE_OUT) / 1_000_000 * BATCH_DISCOUNT
        print(f"\nОрієнтовно {n} сценаріїв → ≈ ${est:.2f} (batch); точна оцінка — після генерації, перед відправкою")
        return

    if EVAL_SET.exists() and not args.regenerate:
        items = json.loads(EVAL_SET.read_text(encoding="utf-8"))
        print(f"Тестовий набір з кешу: {len(items)} анкет ({EVAL_SET.relative_to(REPO_ROOT)})")
    else:
        if EVAL_SET.exists():
            release_previous_set(conn)
        print(f"Генерація сценаріїв через {args.api} …")
        items = generate(args.api, build_questionnaires(args.count, districts, events, args.seed), args.variants, conn)
        EVAL_SET.write_text(json.dumps(items, ensure_ascii=False, indent=1), encoding="utf-8")

    ids = [sid for item in items for sid in item["scenario_ids"]]
    with conn.cursor() as cur:
        cur.execute(
            """
            SELECT s.id::text FROM scenarios s WHERE s.id = ANY(%s::uuid[])
              AND NOT EXISTS (SELECT 1 FROM scenario_judgements j WHERE j.scenario_id = s.id AND j.model = %s)
            """,
            (ids, JUDGE_MODEL),
        )
        pending = [r[0] for r in cur.fetchall()]

    import anthropic  # лише для оцінки: --dry-run і генерація працюють без SDK

    client = anthropic.Anthropic()
    if pending and not BATCH_FILE.exists():
        prompts = {}
        for sid in pending:
            scenario = load_scenario(conn, sid)
            if scenario and scenario["points"]:
                prompts[sid] = judge_prompt(scenario)
        cost = estimate_cost(client, prompts, batch=not args.sync)
        if cost > args.max_cost and not args.yes:
            if input(f"Оцінка вартості ${cost:.2f} більша за ${args.max_cost:.2f}. Відправити? [y/N] ").strip().lower() != "y":
                sys.exit("Скасовано")
        if args.sync:
            run_sync(client, conn, prompts)
        else:
            run_batch(client, conn, prompts)
    elif BATCH_FILE.exists():
        run_batch(client, conn, {})
    else:
        print("Усі сценарії тестового набору вже оцінені")

    report(conn, ids)


if __name__ == "__main__":
    main()
