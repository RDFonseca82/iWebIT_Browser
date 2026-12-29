# Windows installer flow

O instalador final será um MSI empresarial. Antes de instalar os binários funcionais, o bootstrapper deve:

1. validar o IDSync no `agent.iwebit.app`;
2. obter a empresa e o dispositivo;
3. guardar o estado de enrollment protegido pelo Windows DPAPI;
4. só depois permitir que o MSI continue.

## Regra

Se o enrollment ou o armazenamento protegido falhar, o MSI não pode continuar.

```powershell
.\iWebIT.SecureBrowser.WindowsBootstrapper.exe enroll -idsync "IDSYNC_DA_EMPRESA"
```

Em distribuição silenciosa:

```powershell
.\iWebIT.SecureBrowser.WindowsBootstrapper.exe enroll -idsync $env:IWEBIT_IDSYNC
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
msiexec.exe /i .\iWebITSecureBrowser.msi /qn
```

O IDSync não é guardado. O resultado do enrollment é escrito no armazenamento protegido do Windows.

A integração final com o MSI será feita através de um bootstrapper assinado ou de uma custom action controlada, mantendo o rollback caso qualquer passo falhe.
