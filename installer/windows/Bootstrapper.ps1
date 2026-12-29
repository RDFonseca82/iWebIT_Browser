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

if ([string]::IsNullOrWhiteSpace($IdSync)) {
    $IdSync = Read-Host "Introduza o IDSync da empresa iWebIT"
}

if ([string]::IsNullOrWhiteSpace($IdSync)) {
    Fail-Enrollment "O IDSync é obrigatório. A instalação foi cancelada."
}

if (-not (Test-Path -LiteralPath $AgentClientPath)) {
    Fail-Enrollment "Cliente Agent API não encontrado: $AgentClientPath"
}

Write-Host "A validar o IDSync através de $AgentBaseUrl ..."

# O cliente deve terminar com código diferente de zero em qualquer falha.
# O IDSync nunca é escrito no output nem passado para logs persistentes.
& $AgentClientPath enroll --idsync $IdSync
if ($LASTEXITCODE -ne 0) {
    Fail-Enrollment "O IDSync não foi validado pela plataforma iWebIT. A instalação foi cancelada."
}

Write-Host "Enrollment validado. O instalador MSI pode continuar."
exit 0
