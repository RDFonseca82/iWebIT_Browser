# Agent API contract for the browser

This is the contract required by the browser client. The base URL is fixed:

```text
https://agent.iwebit.app
```

The portal at `https://cloud.iwebit.app` must not be used by the browser.

## API version

The first browser contract uses:

```text
/browser/v1
```

These routes belong to the Agent API and must be implemented on `agent.iwebit.app`.

## Enrollment

### Request

```http
POST /browser/v1/enrollment
Content-Type: application/json
```

```json
{
  "idSync": "existing-company-idsync",
  "hostname": "PC-001",
  "operatingSystem": "Windows",
  "operatingSystemVersion": "Windows 11",
  "browserVersion": "0.1.0",
  "architecture": "x64",
  "installationId": "stable-local-id"
}
```

The `idSync` is the existing iWebIT company identifier. It is not created by the browser.

### Successful response

```http
200 OK
Content-Type: application/json
```

```json
{
  "enrolled": true,
  "companyId": "existing-company-id",
  "companyName": "Example Company",
  "deviceId": "existing-or-new-device-id",
  "syncToken": "short-lived-or-rotatable-token",
  "policy": {},
  "policyVersion": 1,
  "nextPolicySyncSeconds": 300
}
```

The real implementation must follow the existing iWebIT device and authentication conventions. The names above are the browser contract proposal, not a replacement for the existing IdSync model.

### Failed enrollment

The agent must return a non-success response for:

- missing IDSync;
- invalid IDSync;
- revoked company;
- unauthorized browser service;
- malformed request;
- invalid browser version;
- invalid device state.

The client treats network errors, invalid TLS, invalid JSON and all non-2xx responses as failed enrollment.

## Policy synchronization

```http
GET /browser/v1/policy
Authorization: Bearer <sync-token>
X-iWebIT-Device-Id: <device-id>
```

Response:

```json
{
  "policyVersion": 2,
  "issuedAt": "2026-01-01T00:00:00Z",
  "expiresAt": null,
  "policy": {}
}
```

The browser must verify that the policy is valid, newer than the current policy and consistent with the device/company context before applying it.

## Telemetry

```http
POST /browser/v1/events
Authorization: Bearer <sync-token>
X-iWebIT-Device-Id: <device-id>
Content-Type: application/json
```

```json
{
  "events": [
    {
      "eventId": "stable-event-id",
      "type": "navigation",
      "occurredAt": "2026-01-01T00:00:00Z",
      "domain": "example.com",
      "decision": "allowed",
      "policyVersion": 2,
      "browserVersion": "0.1.0"
    }
  ]
}
```

Events must be batched, retried with backoff and deduplicated by `eventId`. The client must not block navigation because telemetry is unavailable.

## Updates

```http
GET /browser/v1/update?channel=stable&version=0.1.0
Authorization: Bearer <sync-token>
X-iWebIT-Device-Id: <device-id>
```

The response must include a signed package URL, version, SHA-256 and signature metadata. The updater must verify the package before installation.

## Security requirements

- HTTPS only.
- No browser request to `cloud.iwebit.app`.
- Never log the IDSync or sync token.
- Do not return credentials in error messages.
- Rate-limit enrollment attempts.
- Audit enrollment, policy changes, telemetry ingestion and update results.

## Estado da implementação no backend

O backend de `agent.iwebit.app` já contém uma primeira slice isolada em `browser/index.php` e `app/browser/browser_api_v1.php`, protegida pela feature flag `BROWSER_API_V1`.

Estado atual:

- enrollment por IdSync existente, associação ao `Tbl_Device` e registo dedicado em `Tbl_SecureBrowserEnrollment`;
- token HMAC próprio do browser, validado em cada pedido;
- leitura da política ativa da empresa a partir das tabelas dedicadas do Secure Browser;
- a lista do portal mostra exclusivamente instalações presentes em `Tbl_SecureBrowserEnrollment`, não todos os agentes Windows;
- persistência de telemetria por domínio, utilizador, dispositivo e decisão, com deduplicação por `eventId`;
- endpoint de updates sem pacote até existir o repositório de binários assinados.

O esquema SQL é entregue separadamente no portal, em
`cloud/database/sql/20261229_secure_browser.sql`, e deve ser executado
manualmente antes de ativar `BROWSER_API_V1=true`.

A feature flag permanece desligada por defeito. Os endpoints legados do agente não fazem parte deste fluxo.

## Atualizações Chromium

`GET /browser/v1/update?channel=stable&version=1.0.0` devolve a release mais recente do canal quando a versão publicada é superior à instalada.

O response inclui:

- `releaseId`;
- `channel`;
- `version`;
- `packageUrl`;
- `sha256`;
- `signature`;
- `releasedAt`.

O Agent API só aceita releases cujo `packageUrl` começa por `https://agent.iwebit.app/`. O cliente deve validar o hash, verificar a assinatura embutida no produto e só depois instalar o pacote com rollback.
