# Matriz de suporte de browsers

O agente deve mostrar o nível real de suporte por instalação. Uma deteção nunca deve ser apresentada como gestão completa.

| Browser | Motor | Inventário | Extensão/telemetria | Políticas/bloqueio | Prioridade |
|---|---|---:|---:|---:|---:|
| Google Chrome | Chromium | Completo | Completo, quando gerido | Completo para políticas suportadas | P0 |
| Microsoft Edge | Chromium | Completo | Completo, quando gerido | Completo para políticas suportadas | P0 |
| Mozilla Firefox | Gecko | Completo | Completo, quando gerido | Políticas Firefox Enterprise | P0 |
| Firefox ESR | Gecko | Completo | Completo, quando gerido | Políticas Firefox Enterprise | P0 |
| Opera | Chromium | Completo | A validar por versão | A validar por versão | P1 |
| Brave | Chromium | Completo | A validar por versão | A validar por versão | P1 |
| Vivaldi | Chromium | Completo | A validar por versão | A validar por versão | P1 |
| Chromium | Chromium | Completo | A validar por distribuição | A validar por distribuição | P1 |
| Waterfox | Gecko | Completo | A validar | A validar | P2 |
| LibreWolf | Gecko | Completo | A validar | A validar | P2 |
| Tor Browser | Gecko | Deteção | Limitada por desenho do produto | Não prometer gestão completa | P2 |
| Safari | WebKit | Deteção se aplicável | Não previsto no agente Windows | Não previsto | P3 |
| Internet Explorer | Trident | Deteção | Não suportado | Não suportado | P3 |

## Níveis

- **Completo**: o agente deteta, instala a extensão gerida, recebe telemetria e aplica as políticas suportadas.
- **A validar**: existe um adapter previsto, mas cada versão/distribuição deve passar testes antes de ser marcada como gerida.
- **Deteção**: apenas inventário do executável e versão.
- **Não suportado**: o agente não deve fingir que controla esse browser.

## Regras

1. A política do portal deve ser traduzida por adapter e por versão.
2. Uma capacidade ausente deve aparecer como `unsupported`.
3. O estado `managed` só pode ser atribuído quando a extensão, a comunicação local e a política obrigatória estiverem confirmadas.
4. Firefox e derivados Gecko não devem ser tratados como Chromium.
5. Opera e outros derivados Chromium não podem ser assumidos como compatíveis apenas porque partilham o motor.
