#!/usr/bin/env bash
# Нагрузочное тестирование сервера (ЛР №8).
# Отправляет параллельные HTTP-запросы к работающему серверу и считает
# количество успешных ответов, среднее и максимальное время ответа, RPS.
#
# Использование (из папки ClientServer):
#   bash scripts/load-test.sh
#   SERVER_URL=http://localhost:3000/ REQUESTS=500 CONCURRENCY=20 bash scripts/load-test.sh
#   OPERATION=GetOrders bash scripts/load-test.sh
#
# Внимание: операции создания заказа (CreateOrder) содержат задержку 10 с,
# поэтому для нагрузки используются операции чтения.
set -uo pipefail

SERVER_URL="${SERVER_URL:-http://localhost:3000/}"
REQUESTS="${REQUESTS:-200}"
CONCURRENCY="${CONCURRENCY:-10}"
OPERATION="${OPERATION:-GetBouquets}"

echo "Сервер:      $SERVER_URL"
echo "Операция:    $OPERATION"
echo "Запросов:    $REQUESTS (параллельно: $CONCURRENCY)"
echo

out="$(mktemp)"
trap 'rm -f "$out"' EXIT

start_ts=$(date +%s.%N)

seq 1 "$REQUESTS" | xargs -P "$CONCURRENCY" -I{} sh -c '
  curl -s -m 120 -o /dev/null -w "%{http_code} %{time_total}\n" \
    -X POST -H "Content-Type: application/json" \
    -d "{\"Operation\":\"'"$OPERATION"'\",\"Data\":\"\",\"ClientId\":\"load-test\"}" \
    "'"$SERVER_URL"'"
' >> "$out"

end_ts=$(date +%s.%N)

echo "--- Результаты ---"
awk -v start="$start_ts" -v end="$end_ts" '
  {
    code = $1; t = $2; total++;
    if (code == 200) { ok++; sum += t; if (t > max) max = t; }
    else errors++;
  }
  END {
    duration = end - start;
    printf "Всего запросов:      %d\n", total;
    printf "Успешных (HTTP 200): %d\n", ok;
    printf "Ошибочных:           %d\n", errors;
    printf "Общее время:         %.2f c\n", duration;
    if (ok > 0) {
      printf "Среднее время:       %.3f c\n", sum / ok;
      printf "Максимальное время:  %.3f c\n", max;
    }
    if (duration > 0) printf "Пропускная способность: %.1f запросов/с\n", total / duration;
  }
' "$out"

if grep -qv '^200 ' "$out"; then
  echo
  echo "ВНИМАНИЕ: часть запросов завершилась ошибкой. Проверьте docker compose logs server"
  exit 1
fi
