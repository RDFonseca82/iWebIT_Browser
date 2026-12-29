# Instalador Windows do iWebIT Web Control

O produto é um agente Windows para gerir browsers existentes. Não instala nem substitui um browser Chromium próprio.

## Fluxo obrigatório

1. O utilizador executa o bootstrapper Web Control.
2. O bootstrapper pede o IDSync ou lê `IWEBIT_IDSYNC` em modo unattended.
3. O bootstrapper valida o IDSync exclusivamente em `https://agent.iwebit.app`.
4. O enrollment é guardado com Windows DPAPI e é criado o marcador local de enrollment.
5. Só depois o MSI pode ser instalado.
6. O MSI instala o runtime como serviço Windows.

Sem IDSync válido, o MSI é recusado pela condição de instalação.

## Instalação interactiva

```powershell
.\iWebIT.SecureBrowser.WindowsBootstrapper.exe enroll
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
msiexec.exe /i .\iWebIT.WebControl.msi
```

O IDSync não fica na linha de comandos nem é guardado em texto simples.

## Instalação silenciosa

```powershell
$env:IWEBIT_IDSYNC = "IDSYNC_DA_EMPRESA"
.\iWebIT.SecureBrowser.WindowsBootstrapper.exe enroll --unattended
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
msiexec.exe /i .\iWebIT.WebControl.msi /qn
Remove-Item Env:IWEBIT_IDSYNC
```

O MSI e o bootstrapper de produção devem ser assinados digitalmente. Os artefactos não assinados do CI são apenas para validação técnica.
