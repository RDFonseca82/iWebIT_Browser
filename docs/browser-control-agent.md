# iWebIT Browser Control Agent

## Finalidade

O agente controla browsers já instalados no Windows. Não substitui o Chrome, Edge ou outro browser e não distribui um Chromium próprio.

A solução divide-se em quatro componentes:

1. **Browser discovery** deteta executáveis, versões, canais, perfis e instalações de 32/64 bits.
2. **Policy adapters** traduzem a política iWebIT para as políticas específicas de cada browser.
3. **Managed extension** observa navegação, mede utilização e comunica com o agente por Native Messaging.
4. **Sync and queue** recebe a configuração do `agent.iwebit.app`, guarda-a localmente e envia telemetria com reenvio seguro.

## Enrollment

O instalador pede o IDSync existente da empresa. O agente só fica operacional depois de o IDSync ser validado por `agent.iwebit.app`.

O enrollment deve produzir:

- `companyId` validado pelo servidor;
- `installationId` estável do dispositivo;
- credencial de dispositivo protegida por DPAPI;
- versão do agente;
- capacidades detetadas.

O agente não deve aceitar um `companyId` enviado pelo cliente como autoridade. A empresa é sempre determinada pelo servidor a partir do IDSync.

## Descoberta de browsers

A descoberta deve ser executada no arranque, periodicamente e antes de cada sincronização de políticas.

Fontes, por ordem:

- chaves uninstall do Registry;
- App Paths;
- caminhos conhecidos de instalação;
- processos em execução;
- diretórios de perfis.

Cada resultado deve incluir:

- família: `chrome`, `edge`, `chromium`, `brave`, `vivaldi`, `opera` ou `unknown-chromium`;
- canal: `stable`, `beta`, `dev`, `canary`;
- versão;
- caminho do executável;
- arquitetura;
- utilizador Windows;
- perfis encontrados;
- extensão iWebIT instalada e versão;
- capacidade de aplicar políticas;
- capacidade de recolher telemetria;
- último estado de conformidade.

Um browser detetado mas sem extensão gerida deve aparecer no portal como **detetado / não gerido**, nunca como browser totalmente protegido.

## Adapters de políticas

Cada browser deve ter um adaptador isolado:

```text
IBrowserAdapter
  Detect()
  ReadState()
  ApplyPolicy()
  InstallManagedExtension()
  RemoveManagedExtension()
  GetCapabilities()
```

O adaptador não deve alterar definições fora do namespace de políticas iWebIT. Ao remover uma política, deve restaurar apenas o valor anteriormente gerido pelo iWebIT.

Os adapters iniciais serão:

- Chrome: `Software\\Policies\\Google\\Chrome`;
- Edge: `Software\\Policies\\Microsoft\\Edge`;
- Chromium: namespace configurável do pacote;
- Brave: `Software\\Policies\\BraveSoftware\\Brave`;
- Vivaldi: `Software\\Policies\\Vivaldi`;
- Opera: namespace validado durante a deteção.

A política comum deve ser convertida para o formato nativo de cada browser. Quando uma capacidade não existir, o portal deve mostrar **não suportado** em vez de simular sucesso.

## Extensão gerida

A extensão deve ser assinada, identificada por um ID fixo e instalada através do mecanismo empresarial suportado pelo browser.

Responsabilidades:

- observar a aba principal e os eventos de navegação;
- detetar o domínio final após redirects;
- medir o intervalo em que a aba esteve ativa;
- comunicar com o agente local;
- receber a decisão de bloqueio e a versão da política;
- apresentar uma página de bloqueio iWebIT;
- enviar estado de saúde e versão.

A extensão não deve guardar credenciais nem conteúdo de páginas. O Native Messaging host deve validar a origem da extensão e todos os payloads recebidos.

## Sincronização

A extensão nunca comunica com a Internet para enviar telemetria. O fluxo é:

```text
Extension -> Native Messaging -> Windows Agent
Windows Agent -> HTTPS -> agent.iwebit.app
```

O agente deve:

- usar HTTPS;
- validar o certificado normalmente;
- autenticar o dispositivo;
- guardar eventos numa fila limitada;
- aplicar backoff;
- deduplicar por `eventId`;
- apagar apenas eventos confirmados pelo servidor;
- continuar a aplicar a última política válida offline.

O portal fica fora deste fluxo.

## Limites de segurança

A política nativa do browser deve ser o mecanismo principal de bloqueio. A extensão melhora a telemetria e a experiência, mas não consegue observar todas as páginas internas do browser nem tráfego de aplicações externas.

A interface deve diferenciar:

- browser instalado;
- browser detetado;
- browser gerido;
- extensão instalada;
- telemetria operacional;
- política aplicada;
- proteção completa.

Não devemos apresentar um dispositivo como protegido quando apenas o executável foi detetado.

## Ordem de implementação

1. contratos e modelos de browser control;
2. descoberta local;
3. adaptador Chrome;
4. adaptador Edge;
5. extensão e Native Messaging;
6. política URLBlocklist/URLAllowlist;
7. fila de telemetria;
8. categorias e listas assinadas;
9. adaptadores Brave, Chromium, Vivaldi e Opera;
10. portal de gestão e relatórios.
