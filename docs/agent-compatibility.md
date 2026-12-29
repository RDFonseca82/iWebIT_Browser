# Compatibilidade com o agente existente

Foi feita uma revisão do repositório [iWebITAgent_Linux](https://github.com/RDFonseca82/iWebITAgent_Linux) antes de definir a integração do browser.

## Factos confirmados

- o agente existente usa o IdSync já atribuído à empresa;
- o agente usa `https://agent.iwebit.app/scripts/script_linux.php` para o sync normal;
- ações e atualizações legadas usam `https://agent.iwebit.app/scripts/script_api.php`;
- o payload legado inclui `IdSync`, `uniqueid`, `Hostname`, `AgentVersion` e dados do dispositivo;
- o repositório do agente revisto não contém as rotas `/browser/v1/*`.

## Decisão de integração

O contrato `/browser/v1/*` do browser continua a ser uma API específica para o browser e está marcado como proposta. Não será implementado um desvio que envie políticas ou telemetria do browser para o executor genérico de scripts.

As rotas do browser devem ser adicionadas no serviço real de `agent.iwebit.app`, reutilizando a validação de IdSync e o modelo existente de empresas/dispositivos. O portal `cloud.iwebit.app` permanece fora do caminho de comunicação do browser.

## Critérios antes de produção

- confirmar a rota real de enrollment com resposta de dispositivo e token;
- confirmar a origem da política e o formato assinado;
- confirmar a ingestão de eventos por lote e a deduplicação por EventId;
- confirmar o endpoint e a assinatura dos pacotes de atualização;
- testar um cliente com IdSync inválido, empresa revogada e dispositivo removido.