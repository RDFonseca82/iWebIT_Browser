# Chromium policy adapter

O adaptador ChromiumPolicyMapper transforma a política iWebIT validada num objeto JSON compatível com as políticas empresariais do Chromium.

## Mapeamento inicial

| iWebIT | Chromium |
|---|---|
| urlBlocklist | URLBlocklist |
| urlAllowlist | URLAllowlist |
| incognitoMode=allowed | IncognitoModeAvailability=0 |
| incognitoMode=disabled | IncognitoModeAvailability=1 |
| incognitoMode=forced | IncognitoModeAvailability=2 |
| guestMode=allowed/disabled | BrowserGuestModeEnabled=true/false |
| devTools=allowed/disabled | DeveloperToolsAvailability=1/2 |
| downloads=allowed | DownloadRestrictions=0 |
| downloads=blocked | DownloadRestrictions=3 |
| downloads=restricted | DownloadRestrictions=4 |

O valor restricted aplica a restrição de downloads perigosos do Chromium. Não significa bloquear todos os downloads; para isso deve ser usado blocked.

O adaptador rejeita políticas inválidas antes de produzir o JSON. A escrita no mecanismo real de preferências/políticas do Chromium será integrada quando o checkout Chromium for adicionado ao repositório.

## Segurança

O adaptador não comunica com a Internet e não usa cloud.iwebit.app. Recebe uma política já sincronizada pelo cliente e produz apenas a configuração local do browser.

## Extensões geridas

A secção iWebIT `extensions` é convertida para `ExtensionInstallAllowlist`, `ExtensionInstallBlocklist` e `ExtensionInstallForcelist`. A instalação forçada deve usar o formato de ID de extensão aceite pelo Chromium; quando necessário, pode incluir o URL de atualização separado por ponto e vírgula.

As extensões force-installed e as regras de allowlist/blocklist são políticas empresariais do Chromium e devem ser mantidas sob controlo administrativo. O browser não deve permitir que o utilizador altere essas regras localmente.
