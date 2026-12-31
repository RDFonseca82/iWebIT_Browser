# iWebIT Web Control Agent

Agente Windows empresarial da iWebIT para descobrir, configurar e monitorizar browsers instalados nos computadores das empresas.

O projeto não distribui um browser próprio nem substitui as atualizações de segurança dos browsers. O Web Control integra-se com browsers existentes e utiliza as políticas nativas, extensões geridas e o serviço Windows da iWebIT dentro das capacidades suportadas por cada browser.

## Objetivos

- detetar browsers instalados, versões, canais e executáveis;
- distinguir browsers apenas detetados de browsers efetivamente geridos;
- aplicar políticas empresariais de URLs, domínios, categorias, downloads, extensões e funcionalidades;
- recolher incrementalmente o histórico local dos browsers, incluindo domínio, utilizador, perfil, hora e tempo disponível;
- enviar o histórico a cada cinco minutos sem duplicar visitas;
- usar extensões apenas como componente opcional para telemetria em tempo real;
- associar a atividade ao computador, utilizador e empresa corretos;
- manter fila offline, reenvio com backoff e deduplicação;
- sincronizar exclusivamente com `https://agent.iwebit.app`;
- exigir enrollment válido com IDSync antes de ativar o serviço.

O portal `https://cloud.iwebit.app` é apenas a interface de gestão. O agente nunca sincroniza diretamente com o portal.

## Browsers

A arquitetura suporta famílias Chromium e Gecko através de adaptadores independentes.

Deteção inicial:

- Google Chrome;
- Microsoft Edge;
- Mozilla Firefox e Firefox ESR;
- Chromium;
- Opera;
- Brave;
- Vivaldi;
- Waterfox;
- LibreWolf;
- Tor Browser, com telemetria limitada.

A deteção não significa que todas as políticas sejam suportadas. O portal deve mostrar claramente o estado de cada browser:

- **Detetado** — executável encontrado, ainda sem gestão confirmada;
- **Histórico Windows** — telemetria recolhida pelo serviço através das bases SQLite locais do browser;
- **Extensão opcional** — pode acrescentar eventos em tempo real, mas não é necessária para o histórico;
- **Candidato a política nativa** — pode usar políticas empresariais do browser;
- **Gerido** — política e telemetria confirmadas;
- **Telemetria desativada** — não existe recolha permitida.

## Segurança e privacidade

Por defeito, a recolha Windows envia o domínio e os metadados mínimos da visita. O serviço não envia o conteúdo da página. Caminho completo, query string e título não são persistidos pelo contrato atual do Agent API.

O agente não deve recolher:

- passwords;
- conteúdo das páginas;
- teclas;
- formulários;
- cookies;
- dados de cartões.

Chrome, Edge, Firefox e os restantes browsers continuam a atualizar-se pelos próprios canais dos fornecedores. O Web Control recebe o MSI x64 pelo Agent API, que aceita apenas a release oficial e valida o digest publicado pelo GitHub.

## Arquitetura

```text
iWebIT Cloud Portal
  políticas, categorias, dispositivos, browsers e telemetria
                         │
                         │ gestão
                         ▼
agent.iwebit.app
  enrollment IDSync, políticas, listas e eventos
                         │
                         │ HTTPS
                         ▼
iWebIT Web Control Agent
  serviço Windows + descoberta + adaptadores + fila offline
          │                         │
          │ Native Messaging        │ políticas empresariais
          ▼                         ▼
extensões iWebIT geridas      Registry/Enterprise Policies
          │
          ▼
Chrome / Edge / Firefox / Opera / outros browsers
```

Os agentes Windows existentes, os seus heartbeats e os seus scripts permanecem separados do Web Control.

## Atualizações

- as atualizações de segurança dos browsers permanecem sob responsabilidade dos canais oficiais de cada fornecedor;
- o MSI do Web Control é atualizado pelo canal iWebIT;
- as extensões são opcionais e, quando usadas, podem ser instaladas manualmente pelo portal;
- o MSI só é instalado após validação da origem, da versão e do SHA-256. A primeira fase funciona sem assinatura Authenticode;
- a instalação mantém o registo da máquina e usa o rollback do Windows Installer se a transação falhar;
- a instalação deve ficar bloqueada sem enrollment IDSync válido.

## Desenvolvimento

A branch `browser-control-agent` contém o desenvolvimento do novo produto e não altera `main`.

## Documentação

- [Arquitetura do agente](docs/browser-control-agent.md)
- [Matriz de browsers](docs/browser-support-matrix.md)
- [Modelo de telemetria](docs/browser-control-telemetry.md)
- [Contrato com agent.iwebit.app](docs/web-control-agent-integration.md)
- [Modelo de política](config/browser-control-policy.schema.json)
- [Política de segurança](SECURITY.md)
