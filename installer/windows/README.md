# Windows installer flow

O instalador final será um MSI empresarial. Antes de instalar os binários funcionais, o bootstrapper deve executar o enrollment por IDSync através de `https://agent.iwebit.app`.

## Regra

Se o enrollment falhar, o MSI não pode continuar.

```powershell
.\Bootstrapper.ps1 -IdSync "IDSYNC_DA_EMPRESA"
```

Em distribuição silenciosa:

```powershell
.\Bootstrapper.ps1 -IdSync $env:IWEBIT_IDSYNC
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
msiexec.exe /i .\iWebITSecureBrowser.msi /qn
```

O IDSync deve ser obtido a partir do fluxo existente da iWebIT. Não deve ser embutido no MSI, no repositório, no nome do ficheiro ou em logs.

A integração real do bootstrapper com o MSI será feita quando o endpoint de enrollment do Agent API estiver disponível.
