# Arquitetura do iWebIT Secure Browser

## Componentes

### 1. Browser Chromium

Responsável por:

- renderização e navegação;
- aplicação das políticas de navegação;
- bloqueio local de URLs;
- perfil e dados do utilizador;
- comunicação com o cliente de gestão.

As alterações iWebIT devem ficar isoladas em patches/componentes próprios para facilitar a atualização da base Chromium.

### 2. Cliente de gestão

Componente executado no contexto do browser ou num serviço Windows separado, conforme a capacidade necessária.

Responsável por:

- enrollment inicial usando o IDSync existente;
- obtenção da configuração da empresa;
- sincronização de eventos;
- verificação de updates;
- cache da última configuração válida;
- estado de saúde do browser.

### 3. Serviço de atualização

Serviço separado, com privilégios adequados, responsável por:

- descarregar apenas pacotes assinados;
- validar hash, assinatura e versão;
- instalar silenciosamente;
- permitir rollback;
- comunicar o estado para `agent.iwebit.app`.

### 4. Agent API

Único ponto de comunicação do browser com a plataforma:

```text
https://agent.iwebit.app
```

Este endpoint deve tratar enrollment, políticas, telemetria e updates do browser. O browser não deve chamar diretamente o portal de gestão.

### 5. Cloud Portal

```text
https://cloud.iwebit.app
```

O portal é usado pelos administradores para configurar políticas, consultar telemetria, gerir dispositivos e disponibilizar releases. Não é um endpoint de sincronização do browser.

## Modelo de confiança

1. O utilizador introduz o IDSync existente.
2. O serviço de enrollment valida o IDSync através do Agent API.
3. A empresa é identificada pelo modelo já existente da iWebIT.
4. O browser é associado ao dispositivo/identidade existente ou ao processo de registo definido pela plataforma.
5. O browser recebe a política assinada da empresa.
6. A política é aplicada localmente e só pode ser substituída por uma versão válida e autorizada.

## Comportamento offline

O browser pode continuar a aplicar a última política válida em cache. A ausência de conectividade nunca deve:

- desbloquear sites;
- desativar políticas;
- autorizar extensões proibidas;
- permitir um update não verificado.

A duração da validade offline deve ser definida pela política da empresa e pelo contrato existente dos agentes iWebIT.
