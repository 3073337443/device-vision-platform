param(
    [string]$BaseUrl = "http://localhost:5080",
    [string]$UserName = "admin",
    [string]$Password = "Admin@12345",
    [string]$CollectorApiKey = "dev-collector-api-key-change-me"
)

$ErrorActionPreference = "Stop"

function Assert-True {
    param([bool]$Condition, [string]$Message)
    if (-not $Condition) { throw "Smoke test failed: $Message" }
}

$health = Invoke-WebRequest -Uri "$BaseUrl/health" -UseBasicParsing
Assert-True ($health.StatusCode -eq 200) "health endpoint returned $($health.StatusCode)"

$login = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/auth/login" -ContentType "application/json" `
    -Body (@{ userName = $UserName; password = $Password } | ConvertTo-Json)
Assert-True (-not [string]::IsNullOrWhiteSpace($login.token)) "login did not return a token"

$headers = @{ Authorization = "Bearer $($login.token)" }
$dashboard = Invoke-RestMethod -Uri "$BaseUrl/api/dashboard/summary" -Headers $headers
$devices = Invoke-RestMethod -Uri "$BaseUrl/api/devices?page=1&pageSize=5" -Headers $headers
Assert-True ($devices.total -ge 1) "no devices found (is Seed:DemoData enabled in Development?)"

$sample = @{
    samples = @(@{
        deviceId = $devices.items[0].id
        value = 42.5
        sampleId = "smoke-$([guid]::NewGuid().ToString('N'))"
    })
} | ConvertTo-Json -Depth 5

$batch = Invoke-RestMethod -Method Post -Uri "$BaseUrl/api/telemetry/batch" -ContentType "application/json" `
    -Headers @{ "X-Api-Key" = $CollectorApiKey } -Body $sample
Assert-True ($batch.accepted -eq 1) "telemetry batch was not accepted"

Write-Output ("Smoke test passed: health=OK, user={0}, devices={1}, online={2}, telemetryAccepted={3}" -f `
    $login.user.userName, $devices.total, $dashboard.deviceOnline, $batch.accepted)
