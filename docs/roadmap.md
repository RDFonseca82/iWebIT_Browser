# Roadmap

## Fase 0 — fundação

- repositório e documentação;
- contrato Agent API;
- separação rígida entre agent e cloud;
- modelo de políticas;
- pipeline de validação.

## Fase 1 — enrollment Windows

- bootstrapper/MSI;
- interface para introdução do IDSync;
- validação real através de `agent.iwebit.app`;
- associação ao modelo de dispositivos iWebIT;
- armazenamento protegido da configuração;
- falha segura sem instalação funcional.

## Fase 2 — Chromium empresarial

- checkout de uma branch Chromium estável;
- branding iWebIT;
- políticas URLBlocklist/URLAllowlist;
- extensões geridas;
- controlo de downloads, incógnito, DevTools e protocolos;
- página interna de estado da política;
- testes automatizados de bloqueio.

## Fase 3 — sincronização

- política assinada e cache local;
- telemetria por lotes;
- fila offline;
- controlo de versão;
- relatórios de saúde;
- integração com o serviço de updates.

## Fase 4 — distribuição empresarial

- MSI assinado;
- canais Stable/Beta/Preview;
- rollout faseado;
- rollback;
- módulo de downloads no portal;
- integração com GPO/Intune/RMM;
- documentação de instalação.

## Critério de produção

O browser só deve ser considerado pronto para produção quando:

- uma empresa não consiga utilizá-lo sem enrollment válido;
- todas as sincronizações passem por `agent.iwebit.app`;
- as políticas continuem a ser aplicadas offline;
- os binários e updates sejam assinados;
- exista auditoria de políticas, eventos e versões;
- o fork Chromium tenha processo definido de atualização de segurança.
