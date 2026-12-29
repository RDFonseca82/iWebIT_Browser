# Sincronização com agent.iwebit.app

## Regra de endpoint

Todas as comunicações iniciadas pelo browser devem usar:

```text
https://agent.iwebit.app
```

O browser não deve enviar sincronizações, eventos, políticas ou pedidos de update para:

```text
https://cloud.iwebit.app
```

O domínio `cloud.iwebit.app` é exclusivamente a interface de gestão.

## Classes de comunicação

A Agent API deverá suportar, de acordo com o contrato existente da iWebIT:

- enrollment inicial por IDSync;
- sincronização da versão e estado do browser;
- obtenção da política aplicável;
- envio de telemetria;
- consulta de updates;
- confirmação do resultado de um update;
- revogação ou estado inválido do dispositivo.

Os caminhos concretos devem ser definidos na implementação da Agent API. O browser não deve assumir que uma rota do portal de gestão também é uma rota de agente.

## Telemetria inicial

O browser deverá enviar eventos agregados e relacionados com segurança, tais como:

- identificação do dispositivo e versão;
- navegação permitida ou bloqueada;
- domínio e data/hora;
- política que originou a decisão;
- downloads;
- extensões;
- falhas e crashes;
- estado de atualização.

A recolha de conteúdo, passwords, dados de formulários e query strings completas não faz parte da telemetria por defeito.

## Resiliência

- usar timeouts;
- repetir com backoff;
- manter uma fila local limitada;
- evitar duplicados com um identificador de evento;
- nunca bloquear a navegação normal por uma falha temporária de telemetria;
- aplicar imediatamente uma política local válida;
- apagar ou anonimizar eventos segundo a política de retenção.

## Telemetria local

A navegação gera eventos com apenas o domínio normalizado, decisão, versão da política e versão do browser. Caminhos e query strings não são enviados por defeito.

Os eventos são deduplicados por EventId, acumulados numa fila limitada e enviados em lotes. Se o Agent API estiver indisponível, a navegação não fica bloqueada; o lote permanece pendente para nova tentativa pelo runtime.

A fila e o cliente do browser estão preparados para a nova Agent API, mas o envio só deve ser ativado quando as rotas `/browser/v1/*` existirem no novo serviço. Os fluxos legados do agente não são fallback do browser.