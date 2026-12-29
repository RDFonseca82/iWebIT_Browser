# Windows installer flow

O instalador final será um MSI empresarial. Antes de instalar os binários funcionais, o bootstrapper deve:

1. validar o IDSync no `agent.iwebit.app`;
2. obter a empresa e o dispositivo;
3. guardar o estado de enrollment protegido pelo Windows DPAPI;
4. só depois permitir que o MSI continue.

## Regra

Se o enrollment ou o armazenamento protegido falhar, o MSI não pode continuar.

Em instalação interactiva, execute:

```powershell
.\iWebIT.SecureBrowser.WindowsBootstrapper.exe enroll
```

O executável pede o IDSync sem o mostrar no ecrã nem o guardar na linha de comandos.

Em distribuição silenciosa, o IDSync pode ser fornecido apenas através da variável de ambiente do processo:

```powershell
$env:IWEBIT_IDSYNC = "IDSYNC_DA_EMPRESA"
.\iWebIT.SecureBrowser.WindowsBootstrapper.exe enroll --unattended
if ($LASTEXITCODE -ne 0) { exit $LASTEXITCODE }
msiexec.exe /i .\iWebITSecureBrowser.msi /qn
Remove-Item Env:IWEBIT_IDSYNC
```

O IDSync não é guardado. O resultado do enrollment é escrito no armazenamento protegido do Windows.

A integração final com o MSI será feita através de um bootstrapper assinado ou de uma custom action controlada, mantendo o rollback caso qualquer passo falhe.
