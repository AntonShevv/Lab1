# Проверка развёрнутой версии приложения через Service (ЛР №10, этап Deploy).
#
# Открывает port-forward на Service, выполняет контрольные операции предметной
# области и завершается с кодом 1, если операция не выполнена.
#
# Использование (из корня репозитория):
#   powershell -NoProfile -ExecutionPolicy Bypass -File scripts\cicd-verify.ps1
#   powershell -File scripts\cicd-verify.ps1 -LocalPort 3011

param(
    [int]$LocalPort = 3010,
    [string]$ServiceName = 'flowershop-server',
    [string]$Namespace = 'default',
    [int]$TimeoutSeconds = 90
)

$ErrorActionPreference = 'Stop'
$baseUrl = "http://127.0.0.1:$LocalPort/"

function Invoke-Operation {
    param([string]$Operation, [string]$Data = '')

    $body = @{ Operation = $Operation; Data = $Data; ClientId = 'cicd-check' } | ConvertTo-Json -Compress
    $response = Invoke-RestMethod -Uri $baseUrl -Method Post -ContentType 'application/json' `
        -Body $body -TimeoutSec 120

    if (-not $response.Success) {
        throw "Операция $Operation завершилась ошибкой: $($response.Error)"
    }

    Write-Host ("[OK] {0}: {1}" -f $Operation, $response.Result)
    return $response
}

Write-Host "Проверка версии, развёрнутой в Kubernetes (Service $ServiceName, localhost:$LocalPort)"
Write-Host ('-' * 70)

$forward = Start-Process -FilePath 'kubectl' `
    -ArgumentList @('port-forward', '--namespace', $Namespace, "service/$ServiceName", "${LocalPort}:3000") `
    -PassThru -WindowStyle Hidden

try {
    $ready = $false
    for ($attempt = 1; $attempt -le $TimeoutSeconds; $attempt++) {
        Start-Sleep -Seconds 1
        try {
            $info = Invoke-Operation -Operation 'GetAppInfo'
            $ready = $true
            break
        }
        catch {
            if ($attempt -eq $TimeoutSeconds) { throw }
            Write-Host ("Ожидание готовности приложения ({0}/{1})..." -f $attempt, $TimeoutSeconds)
        }
    }

    if (-not $ready) { throw 'Приложение не ответило через Service.' }

    # Минимум три операции предметной области (вариант 14 — заказ и доставка цветов)
    $bouquets = Invoke-Operation -Operation 'GetBouquets'
    Write-Host ("     Букетов получено: {0}" -f (($bouquets.Result | ConvertFrom-Json).Count))

    $order = Invoke-Operation -Operation 'CreateOrder' -Data '{"CustomerId":1,"BouquetId":1}'
    Write-Host ("     Создан заказ: {0}" -f $order.Result)

    $orders = Invoke-Operation -Operation 'GetOrders'
    Write-Host ("     Заказов получено: {0}" -f (($orders.Result | ConvertFrom-Json).Count))

    Write-Host ('-' * 70)
    Write-Host 'Проверка развёрнутой версии пройдена.'
}
finally {
    if ($forward -and -not $forward.HasExited) {
        Stop-Process -Id $forward.Id -Force -ErrorAction SilentlyContinue
    }
}
