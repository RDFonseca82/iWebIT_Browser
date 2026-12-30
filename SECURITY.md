# Política de segurança

O iWebIT Web Control Agent é um componente empresarial que descobre browsers, aplica políticas autorizadas e envia telemetria para o serviço de agente da iWebIT.

## Limites de confiança

- O agente comunica exclusivamente com `https://agent.iwebit.app`.
- `https://cloud.iwebit.app` é o portal de gestão e não é um endpoint de sincronização do agente.
- O enrollment só é válido quando concluído com um IDSync autorizado.
- Um agente sem enrollment válido permanece bloqueado.
- Os serviços e scripts dos agentes Windows existentes não fazem parte deste projeto e não devem ser alterados pelo Web Control.

## Regras de desenvolvimento

- Nunca guardar credenciais, tokens, segredos ou IDSync em texto simples no repositório.
- Validar origem, assinatura, hash, versão e validade de todas as políticas.
- Não interpretar falha de comunicação como autorização.
- Não aplicar uma política expirada ou inválida.
- Não instalar MSI, extensão ou update sem validação de assinatura e integridade.
- Usar fila cifrada, deduplicação e eliminação após confirmação do servidor.
- Não enviar telemetria diretamente para o portal.
- Recolher apenas os dados de telemetria autorizados pela empresa.
- Não recolher passwords, conteúdo, teclas, formulários, cookies ou dados de cartões.
- Não apresentar browsers apenas detetados como browsers geridos.
- Separar sempre os eventos Web Control dos heartbeats e inventários dos agentes Windows.
- Manter o princípio do menor privilégio no serviço, Native Messaging host e extensões.
- Não introduzir alterações SQL automáticas; as migrações devem ser fornecidas como scripts para execução manual pelo administrador.

## Atualizações

As atualizações de segurança dos browsers continuam a ser feitas pelos canais oficiais dos respetivos fornecedores. As atualizações próprias da iWebIT devem validar:

1. origem autorizada em `agent.iwebit.app`;
2. hash SHA-256;
3. assinatura digital;
4. versão e componente esperados;
5. health check após instalação;
6. rollback em caso de falha.

## Telemetria e privacidade

O modo predefinido lê os históricos locais em intervalos de cinco minutos e regista apenas o domínio, browser, perfil, utilizador, hostname, hora e tempo disponível no registo do browser. O Agent API atual não persiste caminho completo, query string ou título. Navegação privada/incógnita não é recolhida.

## Reportar vulnerabilidades

Até existir um endereço dedicado, comunicar vulnerabilidades através das funcionalidades privadas de segurança do GitHub. Não publicar detalhes exploráveis em issues públicas.

Ao reportar, incluir:

- componente afetado;
- versão ou commit;
- passos para reproduzir;
- impacto observado;
- evidência mínima necessária.

Não incluir dados de empresas, IDSync, tokens, URLs privadas ou telemetria real.
