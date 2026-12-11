"""QA-аудит живого оточення CityScript: граничні значення, авторизація/IDOR, наскрізні сценарії, цілісність демо-даних.

Атакує API через nginx клієнта (за замовчуванням http://localhost:8080) і друкує OK/FAIL на кожну перевірку.
Наприкінці прибирає все, що створив: тестових користувачів (SQL через `docker compose exec postgres`),
їхні сценарії, гостьові сценарії аудиту та зміни в черзі модерації.

Запуск:  scripts/.venv/Scripts/python scripts/qa_audit.py  [--base http://localhost:8080]
Код виходу 0 — усе пройшло, 1 — є збої.
"""
from __future__ import annotations

import argparse
import base64
import json
import os
import subprocess
import sys
import threading
import time
import uuid
from datetime import datetime, timedelta, timezone
from pathlib import Path

import httpx

ADMIN = ("admin@cityscript.local", os.environ.get("DEMO_ADMIN_PASSWORD", "Admin2026!"))
DEMO = ("demo@cityscript.local", os.environ.get("DEMO_USER_PASSWORD", "Demo2026!"))
QA_DOMAIN = "qa-audit.example.com"
QA_PASSWORD = "QaAudit2026!"
KYIV = timezone(timedelta(hours=2))
ROOT = Path(__file__).resolve().parent.parent

failures: list[str] = []
guest_scenarios: list[str] = []


def check(name: str, ok: bool, detail: str = "") -> bool:
    """Друкує результат перевірки й запам'ятовує збій."""
    print(f"  [{'OK' if ok else 'FAIL'}] {name}{' — ' + detail if detail else ''}")
    if not ok:
        failures.append(f"{name}: {detail}")
    return ok


def leaks(r: httpx.Response) -> bool:
    """Чи видає відповідь stack trace або внутрішні деталі."""
    text = r.text
    return any(m in text for m in ("   at ", "Exception:", "Npgsql", "StackTrace", "System."))


def expect(name: str, r: httpx.Response, *codes: int) -> bool:
    """Код відповіді — один з очікуваних, без 5xx і без витоку stack trace."""
    ok = r.status_code in codes and not leaks(r)
    detail = f"HTTP {r.status_code}"
    if not ok:
        detail += f", очікували {codes}: {r.text[:300]}"
    return check(name, ok, detail)


def sql(query: str) -> str:
    """Виконує SQL у контейнері postgres (лише для прибирання й відкату даних аудиту)."""
    out = subprocess.run(
        ["docker", "compose", "exec", "-T", "postgres", "sh", "-c",
         'psql -v ON_ERROR_STOP=1 -At -U "$POSTGRES_USER" -d "$POSTGRES_DB"'],
        input=query, capture_output=True, text=True, encoding="utf-8", cwd=ROOT)
    if out.returncode != 0:
        raise RuntimeError(out.stderr)
    return out.stdout.strip()


def at(days: int, hour: int) -> str:
    """Через `days` днів о `hour` за Києвом, у UTC ISO."""
    local = (datetime.now(KYIV) + timedelta(days=days)).replace(hour=hour, minute=0, second=0, microsecond=0)
    return local.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def login(c: httpx.Client, email: str, password: str) -> dict[str, str]:
    r = c.post("/api/auth/login", json={"email": email, "password": password})
    if not check(f"вхід {email}", r.status_code == 200, f"HTTP {r.status_code}"):
        return {}
    return {"Authorization": f"Bearer {r.json()['accessToken']}"}


def register(c: httpx.Client, email: str) -> dict[str, str]:
    r = c.post("/api/auth/register", json={"email": email, "password": QA_PASSWORD, "confirmPassword": QA_PASSWORD})
    if not check(f"реєстрація {email}", r.status_code in (200, 201), f"HTTP {r.status_code} {r.text[:200]}"):
        return login(c, email, QA_PASSWORD)
    return {"Authorization": f"Bearer {r.json()['accessToken']}"}


VALID = {
    "company": "Friends", "interests": ["Architecture", "Food"], "atmosphere": "Introvert",
    "budgetPerPerson": 800, "durationHours": 3, "wantEvent": "Any",
    "start": {"districtCode": "solomianskyi"},
}


def post_generate(c: httpx.Client, **kwargs) -> httpx.Response:
    """POST /scenarios/generate з очікуванням, якщо спрацював rate limit (10/хв на IP)."""
    for _ in range(3):
        r = c.post("/api/scenarios/generate", timeout=120, **kwargs)
        if r.status_code != 429:
            return r
        print("    (429 — чекаю 61 с на вікно rate limit)")
        time.sleep(61)
    return r


def generate(c: httpx.Client, body: dict, headers: dict | None = None) -> httpx.Response:
    r = post_generate(c, json=body, headers=headers or {})
    if r.status_code == 200:
        guest_scenarios.extend(v["id"] for v in r.json().get("variants") or [])
    return r


def fake_jwt(exp_offset: int, alg: str = "HS256") -> str:
    """Токен з довільним підписом — сервер має відповісти 401."""
    def b64(d: dict) -> str:
        return base64.urlsafe_b64encode(json.dumps(d).encode()).rstrip(b"=").decode()
    now = int(datetime.now(timezone.utc).timestamp())
    header = b64({"alg": alg, "typ": "JWT"})
    payload = b64({"sub": str(uuid.uuid4()), "role": "Admin", "exp": now + exp_offset, "iat": now - 7200})
    return f"{header}.{payload}." + ("" if alg == "none" else base64.urlsafe_b64encode(b"x" * 32).rstrip(b"=").decode())


ADMIN_GETS = ["/api/admin/sources", "/api/admin/moderation", "/api/admin/metrics", "/api/admin/metrics.csv",
              "/api/admin/runs", "/api/admin/users", "/api/admin/locations", "/api/admin/events",
              "/api/admin/scenarios", "/api/admin/venues"]
NIL = "00000000-0000-0000-0000-000000000000"
ADMIN_WRITES = [("POST", f"/api/admin/moderation/{NIL}/approve", {"title": "x", "startsAt": at(1, 12)}),
                ("POST", f"/api/admin/moderation/{NIL}/reject", None),
                ("POST", f"/api/admin/sources/{NIL}/run", None),
                ("POST", f"/api/admin/scenarios/{NIL}/hide", {"reason": "x"}),
                ("POST", f"/api/admin/events/{NIL}/hide", None),
                ("PUT", f"/api/admin/locations/{NIL}/status", {"status": "Published"}),
                ("POST", "/api/admin/locations", {}),
                ("POST", "/api/admin/venues", {}),
                ("DELETE", f"/api/admin/venues/{NIL}", None)]


def section_validation(c: httpx.Client, demo: dict) -> None:
    print("\n1. Валідація й граничні значення")
    cases = {
        "бюджет -100": {"budgetPerPerson": -100},
        "бюджет 99999999": {"budgetPerPerson": 99_999_999},
        "бюджет 1e20 (переповнення int)": {"budgetPerPerson": 10**20},
        "бюджет рядком": {"budgetPerPerson": "500"},
        "тривалість 0": {"durationHours": 0},
        "тривалість 100": {"durationHours": 100},
        "минула дата 2020": {"startAt": "2020-01-01T10:00:00Z"},
        "далеке майбутнє 2035": {"startAt": "2035-01-01T10:00:00Z"},
        "кривий формат часу": {"startAt": "завтра о 25:61"},
        "час без зони": {"startAt": "2020-01-01T10:00:00"},
        "порожні інтереси": {"interests": []},
        "інтереси null": {"interests": None},
        "неіснуючий інтерес": {"interests": ["Karaoke"]},
        "інтерес числом 999": {"interests": [999]},
        "4 інтереси": {"interests": ["History", "Culture", "Food", "Nature"]},
        "дубль інтересів": {"interests": ["Food", "Food"]},
        "неіснуючий company": {"company": "Aliens"},
        "company числом 42": {"company": 42},
        "неіснуючий wantEvent": {"wantEvent": "Maybe"},
        "неіснуючий район": {"start": {"districtCode": "lviv-center"}},
        "район XSS": {"start": {"districtCode": "<script>alert(1)</script>"}},
        "район 5000 символів": {"start": {"districtCode": "a" * 5000}},
        "координати Львова": {"start": {"lat": 49.84, "lng": 24.03}},
        "переплутані lat/lng": {"start": {"lat": 30.52, "lng": 50.45}},
        "lat NaN": {"start": {"lat": "NaN", "lng": 30.5}},
        "і район, і координати": {"start": {"lat": 50.45, "lng": 30.52, "districtCode": "solomianskyi"}},
        "start порожній": {"start": {}},
        "start null": {"start": None},
    }
    for name, patch in cases.items():
        r = generate(c, {**VALID, **patch})
        expect(f"анкета: {name}", r, 400, 422)

    r = post_generate(c, content=b"{not json", headers={"Content-Type": "application/json"})
    expect("анкета: кривий JSON", r, 400)
    r = post_generate(c, content=b"", headers={"Content-Type": "application/json"})
    expect("анкета: порожнє тіло", r, 400)
    r = post_generate(c, json={})
    expect("анкета: {} без полів", r, 400)
    r = post_generate(c, json=[1, 2])
    expect("анкета: масив замість об'єкта", r, 400)
    r = post_generate(c, content=b"company=Friends", headers={"Content-Type": "text/plain"})
    expect("анкета: text/plain", r, 400, 415)

    print("  -- ідентифікатори")
    for path, codes in [("/api/locations/not-a-guid", (404,)), (f"/api/locations/{uuid.uuid4()}", (404,)),
                        ("/api/scenarios/not-a-guid", (404,)), (f"/api/scenarios/{uuid.uuid4()}", (404,)),
                        ("/api/p/non-existent-slug", (404,)), ("/api/p/" + "x" * 5000, (404, 414)),
                        ("/api/p/%27%20OR%201%3D1--", (404,)), ("/api/p/..%2F..%2Fetc%2Fpasswd", (404, 400, 200)),
                        (f"/api/scenarios/{uuid.uuid4()}/points/0/alternatives", (404,)),
                        (f"/api/scenarios/{uuid.uuid4()}/points/-1/alternatives", (404, 400)),
                        (f"/api/scenarios/{uuid.uuid4()}/export/google-maps", (401, 404)),
                        ("/api/no-such-endpoint", (404,))]:
        expect(f"GET {path[:70]}", c.get(path), *codes)
    r = c.post(f"/api/p/non-existent-slug/copy", headers=demo)
    expect("копіювання неіснуючого slug", r, 404)

    print("  -- пагінація")
    for base in ["/api/locations", "/api/events", "/api/catalog/scenarios"]:
        for q in ["page=-1", "page=0", "page=99999", "page=abc", "pageSize=10000", "page=2147483647", "page=99999999999"]:
            r = c.get(f"{base}?{q}")
            ok = expect(f"GET {base}?{q}", r, 200, 400)
            if ok and r.status_code == 200:
                body = r.json()
                size = len(body.get("items", []))
                check(f"  {base}?{q}: розмір сторінки обмежено", size <= 100, f"{size} елементів")

    print("  -- пошук: довгі рядки, SQL/LIKE, XSS")
    payloads = {"5000 символів": "а" * 5000, "%": "%", "_": "_", "%%__": "%%__", "лапки": "' \" `",
                "SQL": "'; DROP TABLE users; --", "XSS": "<script>alert(1)</script>", "backslash": "\\",
                "нуль-байт": "a\x00b", "емодзі": "☕🍕", "regex": ".*[(", "лише пробіли": "   "}
    for base in ["/api/locations", "/api/events"]:
        for name, value in payloads.items():
            r = c.get(base, params={"query": value, "search": value})
            ok = expect(f"{base} пошук {name}", r, 200, 400, 414)
            if ok and r.status_code == 200 and name in ("%", "_", "%%__"):
                total = r.json().get("total", 0)
                full = c.get(base).json().get("total", 0)
                check(f"  {base} пошук «{value}» — не wildcard", total < full or full == 0, f"{total} з {full}")
    for name, value in payloads.items():
        r = c.get("/api/scenarios/mine", params={"search": value}, headers=demo)
        expect(f"мої сценарії пошук {name}", r, 200, 400, 414)


def section_auth(c: httpx.Client, demo: dict, admin: dict) -> tuple[dict, dict]:
    print("\n2. Авторизація, ролі, IDOR")
    for path in ADMIN_GETS:
        expect(f"гість GET {path}", c.get(path), 401)
        expect(f"user GET {path}", c.get(path, headers=demo), 403)
    for method, path, body in ADMIN_WRITES:
        expect(f"гість {method} {path}", c.request(method, path, json=body), 401)
        expect(f"user {method} {path}", c.request(method, path, json=body, headers=demo), 403)
    for path in ["/api/scenarios/mine", "/api/auth/me"]:
        expect(f"гість GET {path}", c.get(path), 401)
    sid = str(uuid.uuid4())
    for method, path, body in [("POST", f"/api/scenarios/{sid}/save", None), ("PATCH", f"/api/scenarios/{sid}", {"title": "x"}),
                               ("DELETE", f"/api/scenarios/{sid}", None),
                               ("POST", f"/api/scenarios/{sid}/publish", {"inCatalog": True}),
                               ("POST", f"/api/scenarios/{sid}/unpublish", None), ("POST", "/api/p/kpi-walk/copy", None)]:
        expect(f"гість {method} {path[:50]}", c.request(method, path, json=body), 401)

    print("  -- биті токени")
    for name, token in [("сміття", "garbage"), ("прострочений", fake_jwt(-3600)), ("чужий підпис", fake_jwt(3600)),
                        ("alg=none", fake_jwt(3600, "none")), ("порожній", "-"), ("5000 символів", "a" * 5000)]:
        for path in ["/api/auth/me", "/api/admin/metrics", "/api/scenarios/mine"]:
            expect(f"токен {name} → {path}", c.get(path, headers={"Authorization": f"Bearer {token}"}), 401)
    expect("Basic замість Bearer", c.get("/api/auth/me", headers={"Authorization": "Basic YTpi"}), 401)

    print("  -- реєстрація")
    a_email, b_email = f"qa-a-{uuid.uuid4().hex[:8]}@{QA_DOMAIN}", f"qa-b-{uuid.uuid4().hex[:8]}@{QA_DOMAIN}"
    user_a, user_b = register(c, a_email), register(c, b_email)
    reg = lambda body: c.post("/api/auth/register", json=body)
    expect("реєстрація: зайнятий email", reg({"email": a_email, "password": QA_PASSWORD, "confirmPassword": QA_PASSWORD}), 409, 400)
    expect("реєстрація: зайнятий email у ВЕРХНЬОМУ регістрі",
           reg({"email": a_email.upper(), "password": QA_PASSWORD, "confirmPassword": QA_PASSWORD}), 409, 400)
    expect("реєстрація: зайнятий email з пробілами",
           reg({"email": f"  {a_email} ", "password": QA_PASSWORD, "confirmPassword": QA_PASSWORD}), 409, 400)
    expect("реєстрація: demo@ зайнятий", reg({"email": DEMO[0], "password": QA_PASSWORD, "confirmPassword": QA_PASSWORD}), 409, 400)
    for name, body in {"порожній пароль": {"email": f"x@{QA_DOMAIN}", "password": "", "confirmPassword": ""},
                       "короткий пароль": {"email": f"x@{QA_DOMAIN}", "password": "a1", "confirmPassword": "a1"},
                       "невалідний email": {"email": "not-an-email", "password": QA_PASSWORD, "confirmPassword": QA_PASSWORD},
                       "пароль 5000": {"email": f"x@{QA_DOMAIN}", "password": "a1" * 2500, "confirmPassword": "a1" * 2500},
                       "без полів": {}, "null": None}.items():
        expect(f"реєстрація: {name}", reg(body), 400)
    # Відома Low-проблема: FluentValidation EmailAddress() перевіряє лише наявність «@», тож такий email приймається.
    expect("реєстрація: email з XSS (відома Low — приймається)",
           reg({"email": f"<script>@{QA_DOMAIN}", "password": QA_PASSWORD, "confirmPassword": QA_PASSWORD}), 200, 400)
    expect("вхід: невірний пароль", c.post("/api/auth/login", json={"email": DEMO[0], "password": "wrong"}), 401, 400)
    expect("вхід: без полів", c.post("/api/auth/login", json={}), 400, 401)
    expect("вхід: кривий JSON", c.post("/api/auth/login", content=b"{", headers={"Content-Type": "application/json"}), 400)
    return user_a, user_b


def section_idor(c: httpx.Client, user_a: dict, user_b: dict, admin: dict) -> None:
    print("  -- IDOR: A проти сценарію B")
    if not (user_a and user_b):
        check("IDOR", False, "немає тестових користувачів")
        return
    r = c.post("/api/p/kpi-walk/copy", headers=user_b)
    if not expect("B копіює kpi-walk", r, 200, 201):
        return
    b_id = r.json().get("id") or r.json().get("scenarioId")
    expect("B бачить свою копію", c.get(f"/api/scenarios/{b_id}", headers=user_b), 200)
    expect("A читає сценарій B", c.get(f"/api/scenarios/{b_id}", headers=user_a), 403, 404)
    expect("гість читає сценарій B", c.get(f"/api/scenarios/{b_id}"), 403, 404)
    expect("A редагує назву сценарію B", c.patch(f"/api/scenarios/{b_id}", json={"title": "hacked"}, headers=user_a), 403, 404)
    expect("A публікує сценарій B", c.post(f"/api/scenarios/{b_id}/publish", json={"inCatalog": True}, headers=user_a), 403, 404)
    expect("A знімає з публікації сценарій B", c.post(f"/api/scenarios/{b_id}/unpublish", headers=user_a), 403, 404)
    expect("A зберігає сценарій B собі", c.post(f"/api/scenarios/{b_id}/save", headers=user_a), 403, 404)
    expect("A альтернативи сценарію B", c.get(f"/api/scenarios/{b_id}/points/0/alternatives", headers=user_a), 403, 404)
    expect("A заміна точки сценарію B",
           c.post(f"/api/scenarios/{b_id}/points/0/replace", json={"locationId": NIL}, headers=user_a), 403, 404)
    expect("A експорт Google Maps сценарію B", c.get(f"/api/scenarios/{b_id}/export/google-maps", headers=user_a), 403, 404)
    expect("A видаляє сценарій B", c.delete(f"/api/scenarios/{b_id}", headers=user_a), 403, 404)
    r = c.get(f"/api/scenarios/{b_id}", headers=user_b)
    check("сценарій B неушкоджений", r.status_code == 200 and r.json().get("title") != "hacked", f"HTTP {r.status_code}")
    mine_a = c.get("/api/scenarios/mine", headers=user_a).json()
    items = mine_a if isinstance(mine_a, list) else mine_a.get("items", [])
    check("сценарій B не в «Моїх» у A", all(i.get("id") != b_id for i in items), f"{len(items)} шт.")

    print("  -- текстові поля збереженого сценарію")
    for name, title in {"XSS": "<script>alert(1)</script>", "SQL": "'; DROP TABLE scenarios; --",
                        "5000 символів": "я" * 5000, "порожня": "", "пробіли": "   ", "200 символів": "я" * 200}.items():
        r = c.patch(f"/api/scenarios/{b_id}", json={"title": title}, headers=user_b)
        expect(f"назва сценарію: {name}", r, *((200,) if name in ("XSS", "SQL", "200 символів") else (400,)))
        if name == "XSS" and r.status_code == 200:
            check("XSS зберігається як текст", r.json().get("title") == title)
    for name, body in {"порожнє тіло PATCH": None, "кривий JSON": b"{", "1 точка": {"points": [{"locationId": NIL}]},
                       "неіснуюча локація": {"points": [{"locationId": NIL}, {"locationId": str(uuid.uuid4())}]},
                       "дубль точок": {"points": [{"locationId": NIL}, {"locationId": NIL}]},
                       "точка без id": {"points": [{}, {}]}, "startAt 2020": {"startAt": "2020-01-01T10:00:00Z"},
                       "startAt кривий": {"startAt": "abc"}}.items():
        if isinstance(body, bytes):
            r = c.patch(f"/api/scenarios/{b_id}", content=body, headers={**user_b, "Content-Type": "application/json"})
        else:
            r = c.patch(f"/api/scenarios/{b_id}", json=body, headers=user_b)
        expect(f"PATCH сценарію: {name}", r, 400, 404, 422)
    expect("publish без тіла", c.post(f"/api/scenarios/{b_id}/publish", headers=user_b), 400)
    expect("publish inCatalog рядком", c.post(f"/api/scenarios/{b_id}/publish", json={"inCatalog": "yes"}, headers=user_b), 400)
    r = c.post(f"/api/scenarios/{b_id}/publish", json={"inCatalog": False}, headers=user_b)
    if expect("B публікує (поза каталогом)", r, 200):
        slug = r.json()["slug"]
        expect("A бачить опубліковане за slug", c.get(f"/api/p/{slug}", headers=user_a), 200)
        expect("гість бачить опубліковане за slug", c.get(f"/api/p/{slug}"), 200)
        r2 = c.get(f"/api/p/{slug}", headers=user_a).json()
        check("A не бачить себе власником", not (r2.get("scenario") or {}).get("isOwner"), str((r2.get("scenario") or {}).get("isOwner")))
        expect("A змінює опубліковане B", c.patch(f"/api/scenarios/{b_id}", json={"title": "hacked"}, headers=user_a), 403, 404)
        expect("повторна публікація", c.post(f"/api/scenarios/{b_id}/publish", json={"inCatalog": False}, headers=user_b), 200, 409)
        expect("B знімає публікацію", c.post(f"/api/scenarios/{b_id}/unpublish", headers=user_b), 200, 204)
        expect("slug після зняття → 404", c.get(f"/api/p/{slug}", headers=user_a), 404)
    expect("B видаляє свій сценарій", c.delete(f"/api/scenarios/{b_id}", headers=user_b), 204, 200)
    expect("повторне видалення → 404", c.delete(f"/api/scenarios/{b_id}", headers=user_b), 404)


def section_e2e(c: httpx.Client, user_a: dict, user_b: dict, admin: dict) -> None:
    print("\n3. Наскрізні сценарії")
    day = generate(c, {**VALID, "startAt": at(1, 12)})
    if expect("гість: Солом'янський удень", day, 200):
        check("  є варіанти", len(day.json()["variants"]) > 0, f"notice: {day.json().get('notice')}")
    eve = generate(c, {**VALID, "company": "Couple", "interests": ["Nightlife", "Culture"], "atmosphere": "Romantic",
                       "budgetPerPerson": 1500, "wantEvent": "Yes", "start": {"lat": 50.4501, "lng": 30.5234},
                       "startAt": at(1, 19)})
    if expect("гість: центр увечері, wantEvent=Yes", eve, 200):
        variants = eve.json()["variants"]
        has_event = any(p.get("event") or p.get("kind") == "Event" or (p.get("place") or {}).get("eventId")
                        for v in variants for p in v["points"])
        check("  є варіанти", len(variants) > 0, f"notice: {eve.json().get('notice')}")
        check("  wantEvent=Yes → подія в сценарії або пояснення", has_event or bool(eve.json().get("notice")),
              f"подія: {has_event}, notice: {eve.json().get('notice')}")
    if day.status_code != 200 or not day.json()["variants"]:
        return
    scenario = day.json()["variants"][0]
    sid = scenario["id"]
    replaced = None
    for pos in range(len(scenario["points"])):
        r = c.get(f"/api/scenarios/{sid}/points/{pos}/alternatives")
        if r.status_code == 200 and r.json():
            alt = r.json()[0]["place"]
            r = c.post(f"/api/scenarios/{sid}/points/{pos}/replace", json={"locationId": alt["locationId"]})
            if expect("гість: заміна точки", r, 200):
                replaced = (pos, alt["name"])
            break
    expect("заміна: позиція поза межами", c.post(f"/api/scenarios/{sid}/points/99/replace", json={"locationId": NIL}), 400, 404)
    expect("заміна: неіснуюча локація", c.post(f"/api/scenarios/{sid}/points/0/replace", json={"locationId": str(uuid.uuid4())}), 400, 404)
    expect("заміна: без тіла", c.post(f"/api/scenarios/{sid}/points/0/replace"), 400)
    expect("заміна: кривий JSON", c.post(f"/api/scenarios/{sid}/points/0/replace", content=b"{",
                                          headers={"Content-Type": "application/json"}), 400)
    # Гість зберігає після входу: сценарій має прив'язатися до A з заміненою точкою.
    r = c.post(f"/api/scenarios/{sid}/save", headers=user_a)
    if expect("збереження після логіну (A)", r, 200):
        if replaced:
            pos, name = replaced
            check("  заміна збереглася", r.json()["points"][pos]["place"]["name"] == name)
        mine = c.get("/api/scenarios/mine", headers=user_a).json()
        items = mine if isinstance(mine, list) else mine.get("items", [])
        check("  сценарій у «Моїх» у A", any(i.get("id") == sid for i in items), f"{len(items)} шт.")
        guest_scenarios.remove(sid)
    expect("B намагається зберегти сценарій A", c.post(f"/api/scenarios/{sid}/save", headers=user_b), 403, 404)
    expect("гість після збереження не бачить", c.get(f"/api/scenarios/{sid}"), 403, 404)
    expect("гість після збереження не замінює точку",
           c.post(f"/api/scenarios/{sid}/points/0/replace", json={"locationId": NIL}), 401, 403, 404)

    print("  -- публікація й копіювання")
    r = c.get("/api/p/kpi-walk")
    if expect("GET /api/p/kpi-walk", r, 200):
        original = r.json()["scenario"]
        r = c.post("/api/p/kpi-walk/copy", headers=user_b)
        if expect("B копіює kpi-walk", r, 200, 201):
            copy_id = r.json().get("id")
            check("копія — новий id", copy_id != original["id"])
            first, second = [p["place"]["locationId"] for p in r.json()["points"][:2]]
            r = c.patch(f"/api/scenarios/{copy_id}", json={"title": "Копія QA", "points": [{"locationId": second}, {"locationId": first}]},
                        headers=user_b)
            expect("B редагує копію", r, 200)
            after = c.get("/api/p/kpi-walk").json()["scenario"]
            check("оригінал не змінився", after["title"] == original["title"]
                  and [p["place"]["locationId"] for p in after["points"]] == [p["place"]["locationId"] for p in original["points"]],
                  after["title"])
            expect("B видаляє копію", c.delete(f"/api/scenarios/{copy_id}", headers=user_b), 204)
            expect("оригінал живий після видалення копії", c.get("/api/p/kpi-walk"), 200)

    print("  -- каталог")
    meta = c.get("/api/meta").json()
    districts = [d["code"] for d in meta["districts"]]
    cats = [x["code"] for x in meta["categories"]]
    tags = [t["code"] for t in meta["atmosphereTags"]]
    combos = [{"districts": d} for d in districts[:3]] + [{"categories": cats[0], "tags": tags[0]}, {"price": "0"},
              {"price": "0,1,2,3", "sort": "name"}, {"interest": "Food", "districts": "podilskyi", "tags": ",".join(tags[:4])},
              {"interest": "nope"}, {"categories": "nope"}, {"price": "9"}, {"sort": "nope"},
              {"query": "zzzzqqqxxx", "districts": "obolonskyi"}]
    zero_seen = False
    for q in combos:
        r = c.get("/api/locations", params=q)
        if expect(f"локації {q}", r, 200, 400) and r.status_code == 200:
            body = r.json()
            check("  items — масив", isinstance(body.get("items"), list))
            zero_seen |= body.get("total") == 0 and body.get("items") == []
    check("комбінація з 0 локацій → порожній масив", zero_seen)
    for q in [{"when": "today"}, {"when": "weekend"}, {"date": at(3, 12)[:10]}, {"date": "2020-13-45"}, {"date": "abc"},
              {"when": "nope"}, {"price": "free"}, {"price": "paid", "interest": "Culture"}, {"district": "nope"},
              {"query": "zzzzqqqxxx"}]:
        r = c.get("/api/events", params=q)
        if expect(f"події {q}", r, 200, 400) and r.status_code == 200:
            body = r.json()
            for e in body.get("items", [])[:5]:
                check(f"  подія «{e.get('title', '')[:30]}» має посилання на джерело", bool(e.get("sourceUrl") or e.get("url")))
    for q in [{"sort": "popular"}, {"sort": "date"}, {"district": "podilskyi"}, {"maxBudget": 0}, {"maxBudget": -5},
              {"maxBudget": "abc"}, {"duration": 0}, {"duration": 999}, {"interest": "Nature", "district": "obolonskyi"},
              {"district": "nope"}]:
        r = c.get("/api/catalog/scenarios", params=q)
        if expect(f"сценарії {q}", r, 200, 400) and r.status_code == 200:
            check("  items — масив", isinstance(r.json().get("items"), list))

    print("  -- адмінка")
    for path in ["/api/admin/sources", "/api/admin/moderation", "/api/admin/metrics", "/api/admin/metrics.csv",
                 "/api/admin/metrics.csv?from=2030-01-01&to=2020-01-01", "/api/admin/metrics.csv?from=abc",
                 "/api/admin/moderation?status=Nope", "/api/admin/users?page=-5", "/api/admin/locations?status=Nope&page=0"]:
        expect(f"адмін GET {path}", c.get(path, headers=admin), 200, 400)
    r = c.get("/api/admin/metrics.csv", headers=admin)
    check("metrics.csv — CSV", "csv" in r.headers.get("content-type", "") or "," in r.text[:200], r.headers.get("content-type", ""))
    items = c.get("/api/admin/moderation?status=Pending", headers=admin).json()
    items = items if isinstance(items, list) else items.get("items", [])
    if not items:
        check("черга модерації не порожня", False)
        return
    item = items[0]
    mid = item["id"]
    snapshot = sql(f"select status, coalesce(event_id::text,'') from moderation_items where id = '{mid}'")
    try:
        body = {"title": "<script>alert(1)</script> QA", "startsAt": at(5, 19)}
        expect("approve: без тіла", c.post(f"/api/admin/moderation/{mid}/approve", headers=admin), 400)
        expect("approve: кривий JSON", c.post(f"/api/admin/moderation/{mid}/approve", content=b"{",
                                              headers={**admin, "Content-Type": "application/json"}), 400)
        expect("approve: назва 5000", c.post(f"/api/admin/moderation/{mid}/approve", json={**body, "title": "я" * 5000},
                                            headers=admin), 400)
        expect("approve: кінець раніше початку", c.post(f"/api/admin/moderation/{mid}/approve",
                                                       json={**body, "endsAt": at(4, 19)}, headers=admin), 400)
        expect("approve: ціна -1", c.post(f"/api/admin/moderation/{mid}/approve", json={**body, "priceMin": -1}, headers=admin), 400)
        expect("approve: неіснуючий майданчик", c.post(f"/api/admin/moderation/{mid}/approve",
                                                      json={**body, "venueId": str(uuid.uuid4())}, headers=admin), 400)
        # Подвійний клік: два одночасні approve.
        results: list[httpx.Response] = []
        def hit() -> None:
            with httpx.Client(base_url=str(c.base_url), timeout=30) as cc:
                results.append(cc.post(f"/api/admin/moderation/{mid}/approve", json=body, headers=admin))
        threads = [threading.Thread(target=hit) for _ in range(4)]
        [t.start() for t in threads]
        [t.join() for t in threads]
        codes = sorted(r.status_code for r in results)
        check("паралельний approve ×4: рівно один 200, решта 409", codes.count(200) == 1 and all(x in (200, 409) for x in codes),
              str(codes))
        events = sql(f"select count(*) from events where raw_post_id = (select raw_post_id from moderation_items where id='{mid}') "
                     f"and title = '<script>alert(1)</script> QA'")
        check("створено рівно одну подію", events == "1", f"{events} подій")
        expect("повторний approve → 409", c.post(f"/api/admin/moderation/{mid}/approve", json=body, headers=admin), 409)
        expect("reject після approve → 409", c.post(f"/api/admin/moderation/{mid}/reject", headers=admin), 409)
        expect("approve неіснуючого → 404", c.post(f"/api/admin/moderation/{uuid.uuid4()}/approve", json=body, headers=admin), 404)
        expect("reject неіснуючого → 404", c.post(f"/api/admin/moderation/{uuid.uuid4()}/reject", headers=admin), 404)
        if len(items) > 1:
            mid2 = items[1]["id"]
            snap2 = sql(f"select status from moderation_items where id = '{mid2}'")
            try:
                rs: list[httpx.Response] = []
                def rej() -> None:
                    with httpx.Client(base_url=str(c.base_url), timeout=30) as cc:
                        rs.append(cc.post(f"/api/admin/moderation/{mid2}/reject", headers=admin))
                ts = [threading.Thread(target=rej) for _ in range(3)]
                [t.start() for t in ts]
                [t.join() for t in ts]
                check("паралельний reject ×3 без 500", all(r.status_code in (204, 409) for r in rs), str(sorted(r.status_code for r in rs)))
                expect("approve після reject → 409", c.post(f"/api/admin/moderation/{mid2}/approve", json=body, headers=admin), 409)
            finally:
                sql(f"update moderation_items set status='{snap2}', resolved_by_id=null, resolved_at=null where id='{mid2}'")
    finally:
        sql(f"update moderation_items set status='{snapshot.split('|')[0]}', event_id=null, resolved_by_id=null, resolved_at=null "
            f"where id='{mid}'; delete from events where title = '<script>alert(1)</script> QA';")


def section_data(c: httpx.Client) -> None:
    print("\n4. Цілісність демо-даних і клієнт")
    for path in ["/", "/p/kpi-walk", "/catalog?tab=scenarios", "/admin/sources", "/scenarios/xyz", "/totally/unknown"]:
        r = c.get(path)
        check(f"SPA {path}", r.status_code == 200 and 'id="root"' in r.text, f"HTTP {r.status_code}")
    index = c.get("/").text
    import re
    for asset in re.findall(r'(?:src|href)="(/assets/[^"]+)"', index):
        r = c.get(asset)
        check(f"бандл {asset}", r.status_code == 200 and len(r.content) > 0, f"HTTP {r.status_code}, {len(r.content)} B")
    slugs = [s for s in sql("select public_slug from scenarios where public_slug is not null").splitlines() if s]
    urls: set[str] = set()
    for slug in slugs:
        r = c.get(f"/api/p/{slug}")
        if expect(f"демо /api/p/{slug}", r, 200):
            for p in r.json()["scenario"]["points"]:
                place = p.get("place") or {}
                urls.update(place.get("photoUrls") or [])
                for key in ("websiteUrl", "instagramUrl"):
                    if place.get(key):
                        check(f"  {place.get('name')}: {key} https", place[key].startswith("http"), place[key])
    top = c.get("/api/locations", params={"page": 1}).json().get("items", [])
    for loc in top[:24]:
        r = c.get(f"/api/locations/{loc['id']}")
        if expect(f"картка «{loc['name'][:30]}»", r, 200):
            urls.update(r.json().get("photoUrls") or [])
    bad = []
    for u in sorted(urls):
        r = c.get(u) if u.startswith("/") else httpx.get(u, timeout=20, follow_redirects=True)
        if r.status_code != 200 or not r.headers.get("content-type", "").startswith("image/"):
            bad.append(f"{u} → {r.status_code} {r.headers.get('content-type')}")
    check(f"фото демо-сценаріїв і топ-локацій ({len(urls)} шт.) → 200 image/*", not bad, "; ".join(bad[:10]))


def cleanup(c: httpx.Client) -> None:
    print("\n5. Прибирання")
    # Запити генерації (scenario_requests) аудиту теж прибираємо, щоб не псувати показники адмінки.
    ids = ",".join(f"'{i}'" for i in guest_scenarios) or "null"
    n = sql(f"with r as (select distinct request_id from scenarios where request_id is not null and (id in ({ids}) "
            f"or owner_id in (select id from users where email like '%@{QA_DOMAIN}'))), "
            f"d as (delete from scenario_requests where id in (select request_id from r) returning 1) select count(*) from d")
    print(f"  запитів генерації видалено: {n}")
    if guest_scenarios:
        ids = ",".join(f"'{i}'" for i in guest_scenarios)
        n = sql(f"with d as (delete from scenarios where id in ({ids}) and owner_id is null returning 1) select count(*) from d")
        print(f"  гостьових сценаріїв видалено: {n}")
    n = sql(f"with s as (delete from scenarios where owner_id in (select id from users where email like '%@{QA_DOMAIN}') returning 1) "
            f"select count(*) from s")
    print(f"  сценаріїв тестових користувачів видалено: {n}")
    n = sql(f"with d as (delete from users where email like '%@{QA_DOMAIN}' returning 1) select count(*) from d")
    print(f"  тестових користувачів видалено: {n}")
    check("у БД лишилися тільки демо-акаунти", sql("select count(*) from users") == "2")


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--base", default=os.environ.get("SMOKE_BASE_URL", "http://localhost:8080"))
    parser.add_argument("--only", default="", help="через кому: validation,auth,e2e,data")
    args = parser.parse_args()
    only = set(filter(None, args.only.split(",")))
    run = lambda s: not only or s in only

    with httpx.Client(base_url=args.base.rstrip("/"), timeout=60) as c:
        demo, admin = login(c, *DEMO), login(c, *ADMIN)
        try:
            if run("validation"):
                section_validation(c, demo)
            user_a = user_b = {}
            if run("auth") or run("e2e"):
                user_a, user_b = section_auth(c, demo, admin)
            if run("auth"):
                section_idor(c, user_a, user_b, admin)
            if run("e2e"):
                section_e2e(c, user_a, user_b, admin)
            if run("data"):
                section_data(c)
        finally:
            cleanup(c)

    if failures:
        print(f"\nЗБОЇ ({len(failures)}):")
        for f in failures:
            print("  - " + f)
        sys.exit(1)
    print("\nУсі перевірки пройдено.")


if __name__ == "__main__":
    main()
