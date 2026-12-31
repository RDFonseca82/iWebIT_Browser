# Atualizações seguras

## MSI do Web Control para Windows

O serviço Windows verifica a release estável no arranque e depois aproximadamente
a cada cinco minutos. Todos os agentes x64 registados recebem a mesma versão
estável, quando for mais recente que a versão do executável local.

- A publicação de uma tag `web-control-vX.Y.Z` cria o MSI oficial no repositório
  `RDFonseca82/iWebIT_Browser`. As builds de validação e as pré-releases ficam
  fora do feed automático.
- O feed continua em `agent.iwebit.app`. A API confirma o registo do equipamento,
  lê a release oficial e apenas disponibiliza o MSI x64 com o nome da versão e o
  SHA-256 registado pelo GitHub. Tanto a API como o agente validam o hash antes da
  instalação. Nesta fase o MSI é distribuído sem assinatura Authenticode.
- O Windows Installer instala em modo silencioso, sem reiniciar o computador.
  Uma atualização conserva o registo, a política e os dados locais. O instalador
  faz rollback se a transação de instalação falhar.
- O MSI da primeira versão com o atualizador deve ser instalado uma vez nos
  equipamentos com versões anteriores. A deteção dos próximos MSIs é automática.
- A configuração `BROWSER_MSI_AUTO_UPDATE=false` no Agent API pausa a distribuição
  para todos os agentes. A consulta de updates volta a indicar a versão instalada
  para cada equipamento, mesmo durante a pausa.

## Recuperação da ligação após suspensão ou encerramento

O token de acesso é válido durante 15 minutos. A partir do agente 0.1.44, cada
instalação pode registar uma credencial de recuperação própria. A credencial
fica protegida pelo Windows no perfil do serviço e a API guarda apenas o
SHA-256 no registo do equipamento.

1. Aplique `20261231_web_control_device_recovery.sql` na base SQL Server iWebIT.
2. Publique a versão correspondente do Agent API.
3. Atualize os agentes. Os equipamentos que ainda têm uma sessão válida registam
   a credencial durante a renovação normal. Os registos novos fazem-no ao validar
   o IDSync.

Ao arrancar ou retomar a sincronização, o agente tenta renovar o token.
Quando a API devolve 401, o agente usa a credencial do equipamento para pedir
um novo token em `/browser/v1/refresh`. As políticas, o inventário e as
atualizações passam a partilhar a sessão recuperada. A credencial só funciona
para um equipamento ativo de uma empresa ativa, e fica invalidada quando esse
equipamento é registado de novo com uma credencial diferente.

Se uma instalação perdeu a sessão antes de registar uma credencial de
recuperação, é necessário validar o registo uma vez com o IDSync.

## Contrato de atualizações assinadas preexistente

As atualizações do Secure Browser são negociadas exclusivamente com:

`https://agent.iwebit.app/browser/v1/update`

O browser não deve consultar `cloud.iwebit.app` para obter binários.

## Contrato de atualização

O Agent API devolve:

- `available`;
- `version`;
- `packageUrl`;
- `sha256`;
- `signature`.

Antes de substituir qualquer binário, o cliente deve:

1. confirmar que o URL usa HTTPS e pertence a `agent.iwebit.app`;
2. descarregar para uma área temporária;
3. calcular o SHA-256 e comparar com `sha256`;
4. verificar `signature` com a chave pública de confiança embutida no produto;
5. substituir o pacote de forma atómica;
6. iniciar o browser e confirmar o health-check;
7. fazer rollback se o arranque falhar.

A assinatura é RSA PKCS#1 v1.5 com SHA-256 sobre o texto hexadecimal do SHA-256 do pacote, em minúsculas. A chave privada nunca pode estar no repositório, no MSI ou no portal.

`UpdateVerifier.VerifyFile` implementa os passos criptográficos 3 e 4. `AtomicUpdateInstaller.Install` executa a substituição e restaura automaticamente o pacote anterior quando o health-check falha. A integração com o serviço Windows updater ficará ligada ao payload Chromium assinado.


## Componentes independentes

O pedido inclui `component`:

- `component=chromium`: atualizações de segurança e estabilidade do motor Chromium;
- `component=iwebit`: alterações próprias do runtime, políticas e integração iWebIT.

O browser consulta o componente Chromium com maior frequência. O componente iWebIT só é instalado quando existe uma release própria. Cada componente tem versão, assinatura, rollback e release catalogados separadamente.

Uma atualização Chromium pode reconstruir o browser com os patches iWebIT atuais, mas não representa uma nova funcionalidade iWebIT.
