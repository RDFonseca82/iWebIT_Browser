[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-fA-F]{40}$')]
    [string]$ChromiumRef,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9]+\.[0-9]+\.[0-9]+(?:\.[0-9]+)?$')]
    [string]$BrowserVersion,

    [Parameter(Mandatory = $true)]
    [ValidateSet('stable', 'beta', 'preview')]
    [string]$Channel,

    [Parameter(Mandatory = $false)]
    [string]$OutputDirectory = ".\artifacts\release-inputs"
)

$ErrorActionPreference = "Stop"

$root = [System.IO.Path]::GetFullPath($OutputDirectory)
New-Item -ItemType Directory -Path $root -Force | Out-Null

$manifest = [ordered]@{
    product = "iWebIT Secure Browser"
    channel = $Channel
    browserVersion = $BrowserVersion
    chromiumRef = $ChromiumRef.ToLowerInvariant()
    syncEndpoint = "https://agent.iwebit.app"
    managementPortal = "https://cloud.iwebit.app"
    packageState = "chromium-build-required"
    signingState = "signing-required"
    generatedAt = [DateTimeOffset]::UtcNow.ToString("O")
}

$manifestPath = Join-Path $root "release-inputs.json"
$manifest | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath $manifestPath -Encoding utf8

Write-Host "Release inputs prepared: $manifestPath"
Write-Host "Chromium revision: $ChromiumRef"
Write-Host "MSI generation remains blocked until the Chromium payload and signing certificate are available."
