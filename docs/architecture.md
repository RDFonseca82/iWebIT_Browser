# Arquitetura do iWebIT Browser Control Agent

## Componentes

### 1. Serviço Windows

Responsável por:

- enrollment inicial usando o IDSync existente;
- descoberta de browsers e perfis;
- aplicação de políticas através de adapters;
- instalação/estado da extensão gerida;
- fila offline;
- sincronização de políticas e telemetria;
- estado de saúde.

O serviço não renderiza páginas e não distribui um browser próprio.

### 2. Extensões geridas

As extensões observam a navegação e comunicam apenas com o serviço local através de Native Messaging. Não enviam telemetria diretamente para a Internet.

Deve existir um pacote compatível com Chromium e um pacote compatível com Firefox quando as APIs/permissões exigirem diferenças.

### 3. Adapters de browsers

Cada browser tem um adapter responsável por:

- detetar a instalação;
- ler a versão e os perfis;
- aplicar apenas o namespace de políticas iWebIT;
- confirmar a instalação da extensão;
- reportar capacidades reais.

Chrome, Edge, Firefox/ESR, Opera, Brave, Vivaldi e Chromium não devem partilhar lógica de políticas sem uma validação por browser.

### 4. Agent API

Único ponto de comunicação do agente e das extensões:

```text
https://agent.iwebit.app
```

O endpoint trata enrollment, políticas, categorias, telemetria e atualizações do agente/extensões. O agente nunca chama diretamente o portal de gestão.

### 5. Cloud Portal

```text
https://cloud.iwebit.app
```

O portal é usado pelos administradores para configurar políticas, categorias, consultar telemetria e gerir browsers. Não é um endpoint de sincronização do agente.

## Modelo de confiança

1. O utilizador introduz o IDSync existente.
2. O serviço de enrollment valida o IDSync através do Agent API.
3. A empresa é determinada pelo servidor.
4. O agente é associado ao dispositivo iWebIT.
5. O agente descobre browsers e envia as capacidades.
6. O servidor devolve a política da empresa.
7. O agente aplica a política local e confirma o estado.
8. As extensões enviam eventos para o agente, que os entrega ao Agent API.

## Comportamento offline

O agente pode continuar a aplicar a última política válida em cache. A ausência de conectividade nunca deve:

- desbloquear sites;
- desativar políticas;
- remover a extensão gerida;
- aceitar uma lista de categorias não verificada;
- instalar um pacote não assinado.

A duração da validade offline deve ser definida pela política da empresa e pelo contrato existente dos agentes iWebIT.

## Estado de proteção

O portal deve distinguir deteção de proteção:

- `detected`: executável encontrado;
- `extension-missing`: extensão não confirmada;
- `policy-pending`: política ainda não aplicada;
- `managed`: extensão e política confirmadas;
- `degraded`: existe uma limitação conhecida;
- `unsupported`: browser detetado sem adapter compatível.
