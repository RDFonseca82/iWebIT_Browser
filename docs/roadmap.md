# Roadmap do Browser Control Agent

## Fase 0 — fundação e limpeza

- separar o agente multi-browser do browser próprio;
- remover workflow, scripts e UI específicos do Chromium próprio;
- manter enrollment, sincronização, fila offline e atualização segura;
- definir matriz de browsers e capacidades.

## Fase 1 — agente Windows

- bootstrapper com pedido protegido do IDSync;
- validação através de `agent.iwebit.app`;
- associação ao dispositivo iWebIT;
- armazenamento protegido por Windows DPAPI;
- descoberta de browsers, versões, canais e perfis;
- serviço Windows com cache offline.

## Fase 2 — browsers prioritários

- adapter Google Chrome;
- adapter Microsoft Edge;
- adapter Mozilla Firefox e Firefox ESR;
- extensão Chromium;
- extensão Firefox;
- Native Messaging;
- estado de conformidade por browser e perfil.

## Fase 3 — políticas e telemetria

- bloqueio de domínios e URLs;
- allowlist e exceções;
- telemetria de navegação;
- tempo de aba ativa;
- downloads e bloqueios;
- fila offline e reenvio idempotente;
- listas de categorias assinadas.

## Fase 4 — compatibilidade adicional

- Opera;
- Brave;
- Vivaldi;
- Chromium;
- Waterfox;
- LibreWolf;
- outras distribuições depois de testes de compatibilidade.

## Fase 5 — portal

- inventário separado dos agentes Windows normais;
- browsers e perfis por dispositivo;
- políticas por empresa, grupo, dispositivo e utilizador;
- categorias;
- cobertura e estado de gestão;
- relatórios de telemetria e retenção;
- downloads do MSI e da extensão.

## Critério de produção

O agente só deve ser considerado pronto para produção quando:

- não funcionar sem enrollment válido;
- todas as sincronizações passarem por `agent.iwebit.app`;
- o portal distinguir browsers detetados de browsers geridos;
- as políticas continuarem a ser aplicadas offline;
- a telemetria tiver fila, deduplicação e retenção;
- todas as extensões e pacotes forem assinados;
- cada browser indicar claramente as limitações de cobertura.
