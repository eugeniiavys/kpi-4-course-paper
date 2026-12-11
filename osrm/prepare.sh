#!/usr/bin/env bash
# Підготовка даних OSRM для Києва (S-11): Geofabrik Ukraine → osmium по bbox Києва →
# osrm-extract / osrm-partition / osrm-customize з профілем foot (алгоритм MLD).
# Запуск з кореня репозиторію: bash osrm/prepare.sh   (потрібен лише Docker)
# Результат — osrm/data/kyiv.osrm*; після цього: docker compose up -d osrm
set -euo pipefail

cd "$(dirname "$0")"
mkdir -p data

OSRM_IMAGE="ghcr.io/project-osrm/osrm-backend:v5.27.1"
PBF_URL="https://download.geofabrik.de/europe/ukraine-latest.osm.pbf"
# bbox Києва з невеликим запасом: мін. довгота, мін. широта, макс. довгота, макс. широта
KYIV_BBOX="30.23,50.20,30.84,50.60"

# Git Bash на Windows перетворює /data на шлях Windows — вимикаємо це для docker-аргументів.
export MSYS_NO_PATHCONV=1
DATA_DIR="$(pwd)/data"

if [ ! -f data/ukraine-latest.osm.pbf ]; then
  echo "==> Завантаження екстракту України (~900 МБ)…"
  curl -fL --retry 3 -o data/ukraine-latest.osm.pbf.part "$PBF_URL"
  mv data/ukraine-latest.osm.pbf.part data/ukraine-latest.osm.pbf
fi

if [ ! -f data/kyiv.osm.pbf ]; then
  echo "==> Обрізання до bbox Києва (osmium)…"
  docker run --rm -v "$DATA_DIR:/data" debian:bookworm-slim sh -c \
    "apt-get update -qq && apt-get install -y -qq osmium-tool >/dev/null && \
     osmium extract -b $KYIV_BBOX /data/ukraine-latest.osm.pbf -o /data/kyiv.osm.pbf --overwrite"
fi

echo "==> osrm-extract (profile foot)…"
docker run --rm -v "$DATA_DIR:/data" "$OSRM_IMAGE" osrm-extract -p /opt/foot.lua /data/kyiv.osm.pbf
echo "==> osrm-partition…"
docker run --rm -v "$DATA_DIR:/data" "$OSRM_IMAGE" osrm-partition /data/kyiv.osrm
echo "==> osrm-customize…"
docker run --rm -v "$DATA_DIR:/data" "$OSRM_IMAGE" osrm-customize /data/kyiv.osrm

echo "==> Готово: osrm/data/kyiv.osrm. Запуск: docker compose up -d osrm"
