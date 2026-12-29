# iWebIT Web Control Agent

Agente Windows empresarial integrado com a plataforma iWebIT para descobrir, configurar e monitorizar browsers instalados no computador.

O projeto deixou de ter como objetivo distribuir um browser próprio baseado em Chromium. O objetivo passa a ser controlar, dentro dos limites suportados por cada fornecedor, o maior número possível de browsers instalados.

## Objetivos

- detetar browsers instalados e as respetivas versões;
- identificar os perfis e o estado de gestão de cada browser;
- aplicar políticas empresariais;
- bloquear URLs, domínios e categorias;
- instalar e manter uma extensão iWebIT gerida;
- receber telemetria de navegação e utilização;
- manter uma fila offline e sincronizar posteriormente;
- operar exclusivamente através de `https://agent.iwebit.app`.

O portal `https://cloud.iwebit.app` continua a ser apenas a interface de gestão. O agente nunca sincroniza diretamente com o portal.

## Browsers suportados

O agente não fica limitado ao Chromium. A deteção identifica o motor e a família, e cada browser é controlado através de um adapter próprio.

Prioridade inicial:

- Google Chrome;
- Microsoft Edge;
- Mozilla Firefox e Firefox ESR;
- Chromium;
- Opera;
- Brave;
- Vivaldi.

Depois serão avaliados Waterfox, LibreWolf, Tor Browser e outras distribuições. Safari e Internet Explorer podem ser detetados quando aplicável, mas não devem ser apresentados como browsers geridos sem um adapter real.

Um browser detetado sem extensão/política confirmada aparece como **detetado / não gerido**.

## Arquitetura

```text
iWebIT Cloud Portal
  políticas, categorias, dispositivos, browsers, utilizadores e telemetria
                         │
                         │ gestão
                         ▼
agent.iwebit.app
  enrollment IDSync, políticas, listas de categorias e telemetria
                         │
                         │ HTTPS
                         ▼
iWebIT Web Control Agent
  serviço Windows + descoberta + adapters + fila offline
          │                         │
          │ Native Messaging        │ políticas empresariais
          ▼                         ▼
extensões iWebIT geridas      Registry/Enterprise Policies
          │
          ▼
Chrome / Edge / Firefox / Opera / outros browsers
```

O agente e as extensões não enviam dados para `cloud.iwebit.app`.

## Telemetria

A extensão recolhe eventos de navegação e utilização e envia-os para o agente local. O agente valida, associa o evento ao dispositivo/empresa/utilizador Windows e entrega-o ao `agent.iwebit.app`.

O modelo deve suportar:

- browser e versão;
- motor e família;
- perfil e utilizador Windows;
- domínio e URL, de acordo com a política de privacidade da empresa;
- título da página, opcional;
- início, conclusão e erro de navegação;
- tempo de permanência estimado com base na aba ativa;
- downloads;
- bloqueios e motivo da decisão;
- versão da política;
- versão da extensão;
- estado offline e sincronização posterior.

Por defeito, a telemetria deve guardar apenas o domínio. A recolha de caminho completo, query string ou título exige ativação explícita pela empresa e uma política de retenção.

Nunca devem ser recolhidos passwords, conteúdo de páginas, teclas, formulários ou dados de cartões.

## Controlo e categorias

O bloqueio deve ser aplicado primeiro através das políticas empresariais nativas do browser. A extensão serve para telemetria, experiência de bloqueio e compatibilidade adicional; não deve ser o único mecanismo de segurança.

As categorias são listas de domínios geridas pela iWebIT, versionadas, assinadas e descarregadas pelo agente. Cada política pode definir:

- categoria em modo permitido, bloqueado ou auditoria;
- exceções por domínio;
- regras por empresa, grupo, dispositivo ou utilizador;
- horário de aplicação;
- página de bloqueio;
- retenção de telemetria.

## Repositórios e endpoints

- Código: [iWebIT_Browser](https://github.com/RDFonseca82/iWebIT_Browser)
- Sincronização: [agent.iwebit.app](https://agent.iwebit.app)
- Portal: [cloud.iwebit.app](https://cloud.iwebit.app)

## Estado

A branch `browser-control-agent` contém o desenho inicial do novo produto e não altera a branch `main`. A implementação será feita por componentes independentes para não afetar os agentes Windows existentes nem os scripts legados.

## Documentação

- [Arquitetura do agente](docs/browser-control-agent.md)
- [Matriz de browsers](docs/browser-support-matrix.md)
- [Modelo de telemetria](docs/browser-control-telemetry.md)
- [Contrato com agent.iwebit.app](docs/web-control-agent-integration.md)
- [Modelo de política](config/browser-control-policy.schema.json)
- [Política de segurança](SECURITY.md)
