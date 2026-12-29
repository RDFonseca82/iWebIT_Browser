# Integração Web Control com agent.iwebit.app

Este documento define a integração do agente Web Control com o serviço existente em
`https://agent.iwebit.app`. O portal `cloud.iwebit.app` não é utilizado pelo agente.

## Regra de separação

Os agentes iWebIT Windows existentes não devem ser apresentados como browsers.

Um registo só pode entrar na área **Web Control** quando cumprir pelo menos uma destas
condições:

1. o evento tem `type = browser_detected` e `browserFamily` preenchido;
2. o evento tem `type = extension_state` e `browserFamily` preenchido;
3. existe uma instalação em `Tbl_BrowserControlInstallation` associada ao
   `deviceId` do agente.

Eventos de heartbeat, inventário do sistema, versão do agente ou comunicação normal
não podem criar nem atualizar um browser Web Control.

## Payload de inventário

O runtime envia os seguintes campos no endpoint de eventos existente:

```json
{
  "eventId": "idempotent-event-id",
  "type": "browser_detected",
  "occurredAt": "2026-12-29T15:00:00Z",
  "policyVersion": 1,
  "browserVersion": "131.0.0.0",
  "userName": "user",
  "browserFamily": "edge",
  "browserEngine": "chromium",
  "browserChannel": "stable",
  "executablePath": "C:\\Program Files\\Microsoft\\Edge\\Application\\msedge.exe",
  "canApplyPolicies": true,
  "canCollectTelemetry": true,
  "managementMode": "native-policy-candidate",
  "policyAdapter": "chromium-policy",
  "telemetrySource": "web-extension"
}
```

O endpoint deve aceitar estes campos como opcionais para não quebrar agentes
anteriores. Campos desconhecidos podem ser ignorados em modo compatível.

## Idempotência

A combinação `deviceId + browserFamily + executablePath` identifica uma instalação
local. O `eventId` impede duplicação do mesmo evento.

O serviço deve:

- atualizar a versão e `lastSeenAt` quando a instalação já existir;
- criar um registo apenas quando `browserFamily` for conhecido;
- conservar `managementMode` e `telemetrySource`;
- não apagar imediatamente browsers offline;
- marcar a instalação como offline após a política de retenção configurada.

## Estado apresentado no portal

O portal deve mostrar estados diferentes:

- **Detetado**: o executável foi encontrado, mas ainda não confirmou gestão;
- **Extensão necessária**: o browser precisa da extensão Web Control;
- **Candidato a política nativa**: o browser suporta o adaptador previsto, mas ainda não confirmou aplicação;
- **Gerido**: a extensão ou adaptador confirmou a política e a telemetria;
- **Telemetria desativada**: não existe recolha permitida para esse browser.

Apenas os estados **Gerido** e **Extensão necessária** devem aparecer como cobertura
Web Control. “Detetado” não significa protegido.

## Compatibilidade com o serviço existente

Esta integração é aditiva:

- não altera o heartbeat dos agentes Windows;
- não altera o endpoint de atualizações do agente;
- não altera os scripts existentes;
- utiliza apenas o endpoint do agente em `agent.iwebit.app`;
- qualquer alteração SQL deve ser executada manualmente pelo administrador através do
  script de migração fornecido no projeto.

## Critérios de aceitação

A implementação do endpoint está correta quando:

1. um agente Windows sem browser não aparece em **Browsers registados**;
2. um agente com Chrome/Edge/Firefox instalado cria apenas os respetivos registos;
3. uma segunda sincronização atualiza o mesmo registo, sem duplicar;
4. o browser pode estar detetado sem ser apresentado como gerido;
5. os eventos de navegação continuam associados ao browser e ao utilizador correto;
6. os dados continuam limitados à empresa atribuída pelo enrollment/IDSync.
