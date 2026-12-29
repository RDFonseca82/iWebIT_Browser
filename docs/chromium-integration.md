# Integração Chromium

O Chromium integrado no produto não comunica diretamente com o portal nem com a Internet para obter políticas ou telemetria.

## Políticas

O serviço `iWebIT.SecureBrowser.WindowsRuntime` guarda a última política válida em:

`C:\ProgramData\iWebIT\SecureBrowser\policy-cache.json`

O host Chromium deverá ler apenas a propriedade `chromiumPolicy` desse ficheiro no arranque e depois de receber uma notificação local de alteração. O ficheiro é substituído de forma atómica pelo runtime.

Se não existir uma política válida, o browser deve iniciar em modo bloqueado e apresentar a página interna de estado da política.

## Telemetria

O Chromium envia eventos JSON delimitados por newline para o named pipe local:

`iWebIT.SecureBrowser.Telemetry.v1`

Formato mínimo:

```json
{"eventId":"...","type":"navigation","occurredAt":"2026-01-01T10:00:00Z","domain":"example.com","decision":"allowed","policyVersion":3,"browserVersion":"1.0.0"}
```

O runtime:

1. rejeita URLs completas, caminhos, query strings e dados fora do contrato;
2. valida o domínio e a decisão;
3. coloca os eventos numa fila local;
4. agrupa os eventos;
5. envia-os apenas para `https://agent.iwebit.app/browser/v1/events`.

A implementação final do Chromium deve exigir que o runtime esteja disponível; não deve criar um cliente HTTP próprio para a plataforma.
