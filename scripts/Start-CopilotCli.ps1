param(
    [string]$ProxyUrl = "http://localhost:4000",
    [string]$DirectBaseUrl,
    [string]$ProviderType = "openai",
    [string]$Model,
    [string]$HealthPath = "/health",
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$CopilotArgs
)

$ErrorActionPreference = "Stop"

if ([string]::IsNullOrWhiteSpace($DirectBaseUrl)) {
    throw "DirectBaseUrl is required. Example: https://api.openai.com/v1"
}

if ([string]::IsNullOrWhiteSpace($Model)) {
    throw "Model is required. Example: gpt-4.1"
}

function Test-ProxyHealthy {
    param(
        [string]$BaseUrl,
        [string]$Path
    )

    try {
        $null = Invoke-RestMethod -Uri ($BaseUrl.TrimEnd("/") + $Path) -TimeoutSec 2
        return $true
    }
    catch {
        return $false
    }
}

$env:COPILOT_PROVIDER_TYPE = $ProviderType
$env:COPILOT_MODEL = $Model

if (Test-ProxyHealthy -BaseUrl $ProxyUrl -Path $HealthPath) {
    $env:COPILOT_PROVIDER_BASE_URL = $ProxyUrl
    Write-Host "Prompt proxy is healthy. Copilot CLI will use $ProxyUrl"
}
else {
    $env:COPILOT_PROVIDER_BASE_URL = $DirectBaseUrl
    Write-Warning "Prompt proxy is unavailable. Copilot CLI will go direct to $DirectBaseUrl"
}

& copilot @CopilotArgs
