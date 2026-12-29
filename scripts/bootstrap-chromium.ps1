[CmdletBinding()]
param(
    [Parameter(Mandatory = $true)]
    [string]$ChromiumRoot,

    [Parameter(Mandatory = $true)]
    [ValidatePattern('^[0-9a-fA-F]{40}$')]
    [string]$ChromiumRef,

    [Parameter(Mandatory = $false)]
    [string]$RemoteUrl = "https://chromium.googlesource.com/chromium/src.git"
)

$ErrorActionPreference = "Stop"

$root = [System.IO.Path]::GetFullPath($ChromiumRoot)
if ([string]::IsNullOrWhiteSpace($root)) {
    throw "ChromiumRoot inválido."
}

if (-not (Test-Path -LiteralPath $root)) {
    $parent = Split-Path -Parent $root
    if (-not (Test-Path -LiteralPath $parent)) {
        New-Item -ItemType Directory -Path $parent -Force | Out-Null
    }

    & git clone --no-checkout $RemoteUrl $root
    if ($LASTEXITCODE -ne 0) {
        throw "Não foi possível obter o upstream Chromium."
    }
}

if (-not (Test-Path -LiteralPath (Join-Path $root ".git"))) {
    throw "ChromiumRoot não é um checkout Git válido: $root"
}

& git -C $root fetch --no-tags --depth=1 origin $ChromiumRef
if ($LASTEXITCODE -ne 0) {
    throw "A revisão Chromium indicada não foi obtida."
}

& git -C $root checkout --detach $ChromiumRef
if ($LASTEXITCODE -ne 0) {
    throw "Não foi possível fixar o checkout na revisão indicada."
}

if (-not (Test-Path -LiteralPath (Join-Path $root "DEPS"))) {
    throw "O checkout Chromium não contém DEPS; a revisão pode estar incorreta."
}

Write-Host "Chromium fixado em $ChromiumRef"
Write-Host "Checkout: $root"
