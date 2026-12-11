"""Спільні утиліти скриптів CityScript: підключення до БД, .env, Overpass з повторами."""
from __future__ import annotations

import json
import os
import sys
import time
import urllib.error
import urllib.parse
import urllib.request
from pathlib import Path

import psycopg

REPO_ROOT = Path(__file__).resolve().parent.parent
DATA_DIR = Path(__file__).resolve().parent / "data"

# Загальна назва клієнта для зовнішніх сервісів (без персональних даних).
USER_AGENT = "CityScript-coursework/1.0 (educational project)"

OVERPASS_URL = os.environ.get("OVERPASS_URL", "https://overpass-api.de/api/interpreter")


def load_dotenv() -> None:
    """Підвантажує змінні з кореневого .env, якщо їх ще немає в оточенні (значення не друкуються)."""
    env_file = REPO_ROOT / ".env"
    if not env_file.exists():
        return
    for line in env_file.read_text(encoding="utf-8").splitlines():
        line = line.strip()
        if not line or line.startswith("#") or "=" not in line:
            continue
        key, value = line.split("=", 1)
        os.environ.setdefault(key.strip(), value.strip())


def connect() -> psycopg.Connection:
    """Підключається до БД за DATABASE_URL і перевіряє, що EF-міграції застосовані (схему скрипти не змінюють)."""
    load_dotenv()
    url = os.environ.get("DATABASE_URL")
    if not url:
        sys.exit("Не задано DATABASE_URL (див. .env.example)")
    conn = psycopg.connect(url)
    with conn.cursor() as cur:
        cur.execute("SELECT to_regclass('public.locations') IS NOT NULL")
        if not cur.fetchone()[0]:
            sys.exit("Таблиці locations немає: спершу застосуйте EF-міграції (запустіть сервер або dotnet ef database update)")
    return conn


def overpass(query: str, attempts: int = 6) -> dict:
    """Виконує запит Overpass з повтором і експоненційною затримкою при 429/502/504 (сервер часто перевантажений)."""
    body = urllib.parse.urlencode({"data": query}).encode()
    delay = 10
    for attempt in range(1, attempts + 1):
        request = urllib.request.Request(OVERPASS_URL, data=body, headers={"User-Agent": USER_AGENT})
        try:
            with urllib.request.urlopen(request, timeout=240) as response:
                return json.loads(response.read())
        except (urllib.error.HTTPError, urllib.error.URLError, TimeoutError, json.JSONDecodeError) as error:
            if attempt == attempts:
                raise
            print(f"  Overpass: спроба {attempt} не вдалася ({error}); повтор через {delay} с", flush=True)
            time.sleep(delay)
            delay *= 2
    raise RuntimeError("unreachable")
