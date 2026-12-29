# Modelo de telemetria multi-browser

## Princípio

A telemetria deve ser útil para segurança e produtividade sem recolher conteúdo privado. O agente deve enviar eventos para `agent.iwebit.app`; o portal apenas consulta os dados através do backend existente.

## Evento de navegação

Cada evento deve ter um `eventId` idempotente e incluir:

- `occurredAtUtc`;
- `installationId`;
- `companyId` atribuído pelo servidor;
- `windowsUser`;
- `browserFamily`;
- `browserEngine`;
- `browserVersion`;
- `browserProfileId` anonimizado;
- `extensionVersion`;
- `policyVersion`;
- `eventType`;
- `urlMode`;
- `domain`;
- `urlPath` apenas se autorizado;
- `pageTitle` apenas se autorizado;
- `navigationId`;
- `tabId` local, nunca usado como identificador global;
- `transition`;
- `result`: `allowed`, `blocked`, `error` ou `unknown`;
- `category`;
- `blockReason`;
- `activeSeconds` quando a aba terminou de estar ativa;
- `download` quando aplicável.

## Estado de gestão do browser

O evento `browser_detected` também inclui:

- `managementMode`: `native-policy-candidate`, `extension-required`, `detected-only` ou `telemetry-disabled`;
- `policyAdapter`: adaptador previsto, por exemplo `chromium-policy`, `chromium-extension` ou `gecko-extension`;
- `telemetrySource`: origem efetiva da telemetria, normalmente `web-extension`;
- `canApplyPolicies` e `canCollectTelemetry`: capacidades conhecidas, não uma confirmação de que a política já foi aplicada.

O portal deve distinguir “detetado” de “gerido”. Um browser só deve aparecer como protegido depois de o adaptador/extension confirmar a aplicação da política e o estado de telemetria.

## Tipos de evento

- `browser_detected`;
- `profile_detected`;
- `extension_state`;
- `navigation_started`;
- `navigation_committed`;
- `navigation_completed`;
- `navigation_error`;
- `tab_activated`;
- `tab_deactivated`;
- `download_started`;
- `download_completed`;
- `navigation_blocked`;
- `policy_applied`;
- `telemetry_health`.

## Medição de tempo

O tempo na página é uma estimativa do intervalo em que a aba esteve ativa:

1. iniciar quando a navegação principal é confirmada;
2. pausar quando outra aba ou janela fica ativa;
3. pausar quando a sessão fica bloqueada ou inativa;
4. terminar quando a aba é fechada, muda de domínio ou o browser deixa de responder;
5. enviar o total em segundos.

O agente não deve afirmar que este valor representa atenção humana. Deve ser apresentado como **tempo de aba ativa**.

## Privacidade

Predefinições:

- guardar o domínio;
- não guardar query string;
- não guardar conteúdo;
- não guardar credenciais;
- não guardar teclas ou formulários;
- não guardar cookies;
- não guardar dados de cartões;
- anonimizar o identificador do perfil;
- limitar a retenção por política da empresa.

A empresa pode ativar caminho completo e título, mas essa opção deve ser claramente identificada no portal e ter retenção configurável.

## Categorias

A classificação deve ser feita por listas de domínios versionadas e assinadas pela iWebIT. Cada decisão deve registar:

- `categoryListVersion`;
- `category`;
- `classificationSource`;
- `classificationConfidence`, quando existir;
- `decision`.

Se um domínio não estiver classificado, a decisão deve ser `unknown`; não deve ser bloqueado silenciosamente apenas por falta de classificação.

## Entrega

O agente local deve:

- validar o esquema;
- limitar o tamanho dos eventos;
- rejeitar campos desconhecidos quando configurado em modo estrito;
- guardar em fila cifrada;
- reenviar com backoff;
- deduplicar por `eventId`;
- apagar após confirmação do servidor;
- expor o estado da fila e da última sincronização.

## Limitações

A extensão pode não observar páginas internas do browser, browsers sem a extensão ativa, aplicações externas, alguns downloads ou navegações iniciadas antes da extensão ficar pronta. O portal deve mostrar estas limitações no estado de cobertura.
