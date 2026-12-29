# Página interna de estado da política

O recurso em `src/chromium-ui/policy-status.html` é uma página local, sem rede, para mostrar ao utilizador o estado da política que o browser está a aplicar.

## Injeção de dados

Antes de carregar a página, a camada WebUI do Chromium deve disponibilizar um objeto JavaScript local:

```javascript
window.iwebitPolicyStatus = {
  policyState: "active",
  policyVersion: 12,
  lastSyncAt: "2026-01-01T10:00:00Z",
  nextSyncAt: "2026-01-01T10:15:00Z",
  connectionState: "Ligado ao serviço iWebIT",
  blocklistCount: 34,
  allowlistCount: 8,
  extensionsManaged: true
};
```

Os valores devem ser preparados pelo browser, nunca por conteúdo remoto. A página usa `textContent` para evitar interpretar valores da política como HTML.

## Regras

- não mostrar IDSync, tokens, cabeçalhos ou URLs de endpoints;
- não fazer chamadas HTTP;
- mostrar claramente quando a política está expirada ou inválida;
- manter a aplicação da política independente desta página;
- servir os três ficheiros como recursos internos do Chromium sob uma origem `chrome://` própria do produto.

## PolicyRuntime

PolicyRuntime sincroniza uma política pelo AgentClient, valida-a, prepara o JSON de políticas Chromium e produz o snapshot da página interna.

Se a sincronização falhar mas existir uma política válida em memória, o browser mantém essa política e assinala a ligação como offline. Se não existir política válida, o estado passa a unavailable e a camada Chromium deve impedir a navegação controlada pela política.

O snapshot não inclui IDSync, syncToken ou dados de autenticação.