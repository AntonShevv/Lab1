#!/usr/bin/env bash
# Проверка развёрнутой версии приложения через Service (ЛР №10, этап Deploy).
# Аналог scripts/cicd-verify.ps1 для Jenkins на Linux.
#
# Использование (из корня репозитория):
#   bash scripts/cicd-verify.sh
#   LOCAL_PORT=3012 SERVICE=flowershop-server bash scripts/cicd-verify.sh
set -euo pipefail

LOCAL_PORT="${LOCAL_PORT:-3010}"
SERVICE="${SERVICE:-flowershop-server}"
NAMESPACE="${NAMESPACE:-default}"
TIMEOUT="${TIMEOUT:-90}"
BASE_URL="http://127.0.0.1:${LOCAL_PORT}/"

kubectl port-forward --namespace "$NAMESPACE" "service/$SERVICE" "${LOCAL_PORT}:3000" \
    > /tmp/cicd-port-forward.log 2>&1 &
PORT_FORWARD_PID=$!
trap 'kill "$PORT_FORWARD_PID" 2>/dev/null || true' EXIT

# Поле Data — это JSON-строка внутри JSON-запроса, поэтому кавычки и
# обратные косые черты в ней должны быть экранированы.
json_escape() {
    local value="$1"
    value=${value//\\/\\\\}
    value=${value//\"/\\\"}
    printf '%s' "$value"
}

request() {
    local operation="$1" data="${2:-}"
    printf '{"Operation":"%s","Data":"%s","ClientId":"cicd-check"}' \
        "$operation" "$(json_escape "$data")" \
        | curl -sS -m 120 -X POST "$BASE_URL" -H 'Content-Type: application/json' --data-binary @-
}

# Ожидание готовности приложения после обновления Deployment
for attempt in $(seq 1 "$TIMEOUT"); do
    sleep 1
    if response="$(request GetAppInfo 2>/dev/null)" && [[ "$response" == *'"Success":true'* ]]; then
        echo "[OK] GetAppInfo: $(echo "$response" | head -c 500)"
        break
    fi
    if [[ "$attempt" -eq "$TIMEOUT" ]]; then
        echo "[FAIL] Приложение не ответило через Service $SERVICE"
        exit 1
    fi
    echo "Ожидание готовности приложения (${attempt}/${TIMEOUT})..."
done

check() {
    local operation="$1" data="${2:-}" response
    response="$(request "$operation" "$data")"
    if [[ "$response" != *'"Success":true'* ]]; then
        echo "[FAIL] $operation: $response"
        exit 1
    fi
    echo "[OK] $operation: $(echo "$response" | head -c 500)"
}

# Контрольные операции предметной области (вариант 14 — заказ и доставка цветов)
check GetBouquets
check CreateOrder '{"CustomerId":1,"BouquetId":1}'
check GetOrders

echo "--------------------------------------------------------------"
echo "Проверка развёрнутой версии пройдена."
