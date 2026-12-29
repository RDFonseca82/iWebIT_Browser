# Estado de enrollment no Windows

Depois de o Agent API validar o IDSync, o resultado do enrollment é guardado localmente para permitir sincronizações posteriores.

O estado é guardado em:

```text
%ProgramData%\iWebIT\SecureBrowser\enrollment.dat
```

O conteúdo é protegido com Windows DPAPI usando `DataProtectionScope.LocalMachine`.

## Dados guardados

- ID da empresa;
- ID do dispositivo;
- credencial técnica devolvida pelo Agent API;
- versão da política;
- data do enrollment.

O IDSync original não é guardado.

O ficheiro não deve ser escrito em logs nem incluído em backups de diagnóstico. A futura implementação do serviço Windows deverá controlar o acesso ao diretório e apagar o estado quando o dispositivo for removido da organização.
