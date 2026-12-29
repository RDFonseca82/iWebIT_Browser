[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [string]$RemoteUrl = "https://chromium.googlesource.com/chromium/src.git"
)

$ErrorActionPreference = "Stop"

$lines = & git ls-remote --tags $RemoteUrl
if ($LASTEXITCODE -ne 0 -or $null -eq $lines) {
    throw "Não foi possível consultar as tags oficiais do Chromium."
}

$tags = foreach ($line in $lines) {
    if ($line -match "^(?<sha>[0-9a-fA-F]{40})s+refs/tags/(?<version>[0-9]+.[0-9]+.[0-9]+.[0-9]+)$") {
        [pscustomobject]@{
            Sha = $Matches.sha.ToLowerInvariant()
            Version = [version]$Matches.version
            VersionLabel = $Matches.version
        }
    }
}

$latest = $tags | Sort-Object Version -Descending | Select-Object -First 1
if ($null -eq $latest) {
    throw "Não foi encontrada uma tag Chromium oficial com versão válida."
}

[ordered]@{
    version = $latest.VersionLabel
    sha = $latest.Sha
    remote = $RemoteUrl
    resolvedAt = [DateTimeOffset]::UtcNow.ToString("O")
} | ConvertTo-Json -Compress
