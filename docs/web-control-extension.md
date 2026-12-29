# Extensão iWebIT Web Control

## Objetivo

A extensão é o componente comum de telemetria para browsers geridos. Não comunica diretamente com a Internet. Todos os eventos seguem para o Native Messaging host instalado pelo agente Windows.

## Pacotes

- `chrome/`: Manifest V3 para Chrome, Edge e derivados Chromium compatíveis.
- `firefox/`: Manifest V2 para Firefox/ESR e derivados Gecko que suportem o mesmo contrato.
- `background.js`: lógica de navegação, aba ativa e downloads.

## Privacidade

A implementação envia apenas o domínio por defeito. Não envia query string, conteúdo, cookies, passwords, teclas ou formulários.

O caminho completo e o título da página só podem ser ativados por uma política explícita, através de uma futura capacidade negociada com o Native Messaging host.

## Native Messaging

O host deve ser registado com o nome:

```text
com.iwebit.webcontrol
```

O host valida a origem da extensão e reencaminha os eventos para `agent.iwebit.app`. A extensão não deve conter tokens, IDSync ou credenciais.
