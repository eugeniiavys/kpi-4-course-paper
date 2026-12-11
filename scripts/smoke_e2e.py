"""Легкий E2E smoke-прогін шляху користувача на захисті (без браузера) — проти живого оточення docker compose.

Перевіряє: головна й /api/health → генерація як гість (денний Солом'янський + вечірній центр) → альтернативи
й заміна точки → вхід демо-користувача й «Мої сценарії» → /p/kpi-walk (3 точки, кожне фото — 200) →
каталог локацій, подій і сценаріїв → адмінка (джерела, модерація, показники, CSV) → доступ гостя 401 і користувача 403.
Спершу потрібен scripts/seed_demo.py. Викликає генератор (Haiku пише опис), але лише 2 рази за прогін.

Запуск:  scripts/.venv/Scripts/python scripts/smoke_e2e.py  [--base http://localhost:8080]
Код виходу 0 — усе пройшло, 1 — є збої (список у кінці).
"""
from __future__ import annotations

import argparse
import os
import sys
from datetime import datetime, timedelta, timezone

import httpx

ADMIN = ("admin@cityscript.local", os.environ.get("DEMO_ADMIN_PASSWORD", "Admin2026!"))
DEMO = ("demo@cityscript.local", os.environ.get("DEMO_USER_PASSWORD", "Demo2026!"))
KPI_POINTS = ("Корпус №1", "Парк КПІ", "Япіко")
KYIV = timezone(timedelta(hours=2))

failures: list[str] = []


def check(name: str, ok: bool, detail: str = "") -> bool:
    """Друкує результат кроку й запам'ятовує збій."""
    print(f"  [{'OK' if ok else 'FAIL'}] {name}{' — ' + detail if detail else ''}")
    if not ok:
        failures.append(f"{name}: {detail}")
    return ok


def login(client: httpx.Client, email: str, password: str) -> dict[str, str]:
    """Заголовок Authorization для акаунта або порожній словник, якщо вхід не вдався."""
    r = client.post("/api/auth/login", json={"email": email, "password": password})
    if not check(f"вхід {email}", r.status_code == 200, f"HTTP {r.status_code}"):
        return {}
    return {"Authorization": f"Bearer {r.json()['accessToken']}"}


def next_day(hour: int) -> str:
    """Завтра о вказаній годині за Києвом, у UTC (валідатор приймає до 30 днів наперед)."""
    local = (datetime.now(KYIV) + timedelta(days=1)).replace(hour=hour, minute=0, second=0, microsecond=0)
    return local.astimezone(timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def generate(client: httpx.Client, label: str, body: dict) -> list[dict]:
    r = client.post("/api/scenarios/generate", json=body, timeout=120)
    if not check(f"генерація: {label}", r.status_code == 200, f"HTTP {r.status_code}"):
        return []
    data = r.json()
    variants = data.get("variants") or []
    check(f"генерація: {label} — є варіанти", len(variants) > 0,
          f"{len(variants)} варіант(и), точок: {[len(v['points']) for v in variants]}, notice: {data.get('notice')}")
    return variants


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("--base", default=os.environ.get("SMOKE_BASE_URL", "http://localhost:8080"))
    args = parser.parse_args()

    with httpx.Client(base_url=args.base.rstrip("/"), timeout=30, follow_redirects=True) as client:
        print("1. Головна й health")
        r = client.get("/")
        check("GET /", r.status_code == 200 and "<div id=\"root\"" in r.text, f"HTTP {r.status_code}")
        r = client.get("/api/health")
        check("GET /api/health", r.status_code == 200, f"HTTP {r.status_code}")

        print("2. Генерація як гість")
        day = generate(client, "день, Солом'янський район", {
            "company": "Friends", "interests": ["Architecture", "Food"], "atmosphere": "Introvert",
            "budgetPerPerson": 800, "durationHours": 3, "wantEvent": "Any",
            "start": {"districtCode": "solomianskyi"}, "startAt": next_day(12)})
        generate(client, "вечір у центрі", {
            "company": "Couple", "interests": ["Nightlife", "Food"], "atmosphere": "Romantic",
            "budgetPerPerson": 1500, "durationHours": 3, "wantEvent": "Any",
            "start": {"lat": 50.4501, "lng": 30.5234}, "startAt": next_day(19)})

        print("3. Заміна точки")
        # Альтернатив може не бути для окремої точки (напр. першої: заклад харчування першим не ставиться),
        # тож беремо першу точку першого варіанта, для якої вони є.
        found = None
        for scenario in day:
            for position in range(len(scenario["points"])):
                r = client.get(f"/api/scenarios/{scenario['id']}/points/{position}/alternatives")
                if r.status_code != 200:
                    check(f"альтернативи для точки {position + 1}", False, f"HTTP {r.status_code}")
                    continue
                if r.json():
                    found = (scenario["id"], position, r.json())
                    break
            if found:
                break
        if check("альтернативи повертаються", found is not None,
                 f"точка {found[1] + 1}, {len(found[2])} шт." if found else "жодної точки з альтернативами"):
            scenario_id, position, alternatives = found
            place = alternatives[0]["place"]
            r = client.post(f"/api/scenarios/{scenario_id}/points/{position}/replace",
                            json={"locationId": place["locationId"]})
            new_name = r.json()["points"][position]["place"]["name"] if r.status_code == 200 else None
            check("заміна точки застосована", r.status_code == 200 and new_name == place["name"],
                  f"HTTP {r.status_code}, тепер: {new_name}")

        print("4. Демо-користувач")
        demo = login(client, *DEMO)
        if demo:
            r = client.get("/api/scenarios/mine", headers=demo)
            items = r.json() if r.status_code == 200 else []
            if isinstance(items, dict):
                items = items.get("items") or []
            check("мої сценарії", r.status_code == 200 and len(items) >= 5, f"HTTP {r.status_code}, {len(items)} шт.")

        print("5. Публічний сценарій /p/kpi-walk")
        r = client.get("/p/kpi-walk")
        check("сторінка /p/kpi-walk (SPA)", r.status_code == 200, f"HTTP {r.status_code}")
        r = client.get("/api/p/kpi-walk")
        if check("GET /api/p/kpi-walk", r.status_code == 200, f"HTTP {r.status_code}"):
            points = r.json()["scenario"]["points"]
            names = [p["place"]["name"] for p in points]
            check("3 точки: КПІ → Парк КПІ → Япіко",
                  len(points) == 3 and all(k in n for k, n in zip(KPI_POINTS, names)), " → ".join(names))
            for p in points:
                place = p["place"]
                urls = place.get("photoUrls") or []
                statuses = [client.get(u).status_code for u in urls]
                check(f"фото «{place['name']}»", len(urls) >= 2 and all(s == 200 for s in statuses),
                      f"{len(urls)} фото, HTTP {statuses}")
                card = client.get(f"/api/locations/{place['locationId']}")
                info = card.json() if card.status_code == 200 else {}
                check(f"картка «{place['name']}»: опис, адреса, посилання",
                      bool(info.get("description")) and bool(info.get("address")),
                      f"HTTP {card.status_code}, сайт: {place.get('websiteUrl')}, instagram: {place.get('instagramUrl')}")

        print("6. Каталог")
        for name, path in [("локації", "/api/locations"), ("події", "/api/events"), ("сценарії", "/api/catalog/scenarios")]:
            r = client.get(path)
            total = r.json().get("total", 0) if r.status_code == 200 else 0
            check(f"каталог: {name}", r.status_code == 200 and total > 0, f"HTTP {r.status_code}, усього {total}")

        print("7. Адмінка")
        admin = login(client, *ADMIN)
        if admin:
            for path in ["/api/admin/sources", "/api/admin/moderation", "/api/admin/metrics", "/api/admin/metrics.csv"]:
                r = client.get(path, headers=admin)
                check(f"адмін GET {path}", r.status_code == 200, f"HTTP {r.status_code}")

        print("8. Захист адмінки")
        r = client.get("/api/admin/metrics")
        check("гість → 401", r.status_code == 401, f"HTTP {r.status_code}")
        if demo:
            r = client.get("/api/admin/metrics", headers=demo)
            check("користувач → 403", r.status_code == 403, f"HTTP {r.status_code}")

    if failures:
        print(f"\nЗБОЇ ({len(failures)}):")
        for failure in failures:
            print("  - " + failure)
        sys.exit(1)
    print("\nУсі перевірки пройдено.")


if __name__ == "__main__":
    main()
