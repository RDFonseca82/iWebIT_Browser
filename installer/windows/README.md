# Instalador Windows do iWebIT Web Control

O produto é um agente Windows para gerir browsers existentes. Não instala nem substitui um browser Chromium próprio.

O MSI atual instala apenas os componentes essenciais:

- runtime Windows como serviço;
- bootstrapper de enrollment IDSync;
- descoberta de browsers, políticas nativas e recolha incremental do histórico local.

Não instala extensões nem um Native Messaging Host. A telemetria atual funciona através do serviço Windows e das bases de histórico dos browsers suportados.

## Instalação interactiva

Execute o MSI normalmente:

```powershell
msiexec.exe /i .\iWebIT.WebControl.msi
```

Durante a instalação é apresentado um diálogo para introduzir o IDSync da empresa. O MSI só termina com sucesso depois de o IDSync ser validado exclusivamente em `https://agent.iwebit.app`.

## Instalação por linha de comandos

Para instalação silenciosa, passe o IDSync como propriedade pública do MSI:

```powershell
msiexec.exe /i .\iWebIT.WebControl.msi IDSYNC="IDSYNC_DA_EMPRESA" /qn /norestart /L*v "%TEMP%\iWebIT-WebControl-install.log"
```

Sem `IDSYNC`, uma instalação `/qn` falha de forma controlada. O IDSync é utilizado apenas durante o enrollment e não é guardado em texto simples.

O bootstrapper incluído também pode ser executado diretamente para validar/enrolar um computador:

```powershell
.\iWebIT.SecureBrowser.WindowsBootstrapper.exe enroll --idsync "IDSYNC_DA_EMPRESA"
```

O MSI instala o runtime como serviço Windows por máquina. O serviço deteta browsers instalados em todos os perfis locais e associa os eventos ao DNS hostname, utilizador, browser e versão.

O MSI e o bootstrapper de produção devem ser assinados digitalmente. Os artefactos não assinados do CI são apenas para validação técnica.
