param(
    [string]$ProxyUrl = "http://localhost:4000",
    [string]$DirectBaseUrl = "https://api.anthropic.com",
    [string]$HealthPath = "/health",
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]]$ClaudeArgs
)

$ErrorActionPreference = "Stop"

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

if (Test-ProxyHealthy -BaseUrl $ProxyUrl -Path $HealthPath) {
    $env:ANTHROPIC_BASE_URL = $ProxyUrl
    Write-Host "Prompt proxy is healthy. Claude Code will use $ProxyUrl"
}
else {
    $env:ANTHROPIC_BASE_URL = $DirectBaseUrl
    Write-Warning "Prompt proxy is unavailable. Claude Code will go direct to $DirectBaseUrl"
}

& claude @ClaudeArgs
