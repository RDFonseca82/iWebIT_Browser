[CmdletBinding()]
param(
    [Parameter(Mandatory = $false)]
    [string]$IdSync,

    [Parameter(Mandatory = $false)]
    [string]$AgentClientPath = ".\iWebIT.SecureBrowser.WindowsBootstrapper.exe"
)

$ErrorActionPreference = "Stop"
$AgentBaseUrl = "https://agent.iwebit.app"

function Fail-Enrollment([string]$Message) {
    Write-Error $Message
    exit 20
}

if (-not (Test-Path -LiteralPath $AgentClientPath)) {
    Fail-Enrollment "Cliente Agent API não encontrado: $AgentClientPath"
}

Write-Host "A validar o IDSync através de $AgentBaseUrl ..."

# Quando não é fornecido explicitamente, o executável apresenta uma entrada
# protegida. Assim o IDSync não fica exposto na linha de comandos.
if ([string]::IsNullOrWhiteSpace($IdSync)) {
    & $AgentClientPath enroll
} else {
    & $AgentClientPath enroll --idsync $IdSync
}

if ($LASTEXITCODE -ne 0) {
    Fail-Enrollment "O IDSync não foi validado pela plataforma iWebIT. A instalação foi cancelada."
}

Write-Host "Enrollment validado. O instalador MSI pode continuar."
exit 0
