# Compatibilidade com sistemas existentes

Foi feita uma revisão do repositório iWebITAgent_Linux apenas para garantir que o novo serviço não interfere com o agente já instalado.

## Separação obrigatória

- o browser usa exclusivamente a nova API `/browser/v1/*` em `https://agent.iwebit.app`;
- `script_linux.php` e `script_api.php` pertencem ao fluxo legado do agente Linux e não são dependências do browser;
- o projeto do browser não chama, altera ou reutiliza esses scripts;
- o portal `cloud.iwebit.app` também não é usado pelo browser;
- o IdSync usado pelo browser é o IdSync existente da empresa.

## Novo serviço

As rotas `/browser/v1/*` devem ser implementadas no serviço próprio do browser dentro de `agent.iwebit.app`, reutilizando apenas a validação e o modelo de empresas/dispositivos já existentes. Essa implementação deve ser aditiva e não pode modificar o comportamento do agente legado.

## Critérios antes de produção

- confirmar a rota real de enrollment com resposta de dispositivo e token;
- confirmar a origem da política e o formato assinado;
- confirmar a ingestão de eventos por lote e a deduplicação por EventId;
- confirmar o endpoint e a assinatura dos pacotes de atualização;
- testar um cliente com IdSync inválido, empresa revogada e dispositivo removido.
## Repositórios revistos

O repositório `RDFonseca82/iWebIT_Agent` contém o agente desktop Rust e a comunicação do dispositivo, não o backend HTTP que publica `agent.iwebit.app`. Por isso, não deve receber as rotas `/browser/v1/*`.

As rotas novas devem ser implementadas no projeto backend que publica `agent.iwebit.app`, com um adaptador para o modelo existente de empresas, dispositivos e IdSync.