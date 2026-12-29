# Atualizações seguras

As atualizações do Secure Browser são negociadas exclusivamente com:

`https://agent.iwebit.app/browser/v1/update`

O browser não deve consultar `cloud.iwebit.app` para obter binários.

## Contrato de atualização

O Agent API devolve:

- `available`;
- `version`;
- `packageUrl`;
- `sha256`;
- `signature`.

Antes de substituir qualquer binário, o cliente deve:

1. confirmar que o URL usa HTTPS e pertence a `agent.iwebit.app`;
2. descarregar para uma área temporária;
3. calcular o SHA-256 e comparar com `sha256`;
4. verificar `signature` com a chave pública de confiança embutida no produto;
5. substituir o pacote de forma atómica;
6. iniciar o browser e confirmar o health-check;
7. fazer rollback se o arranque falhar.

A assinatura é RSA PKCS#1 v1.5 com SHA-256 sobre o texto hexadecimal do SHA-256 do pacote, em minúsculas. A chave privada nunca pode estar no repositório, no MSI ou no portal.

`UpdateVerifier.VerifyFile` implementa os passos criptográficos 3 e 4. `AtomicUpdateInstaller.Install` executa a substituição e restaura automaticamente o pacote anterior quando o health-check falha. A integração com o serviço Windows updater ficará ligada ao payload Chromium assinado.


## Componentes independentes

O pedido inclui `component`:

- `component=chromium`: atualizações de segurança e estabilidade do motor Chromium;
- `component=iwebit`: alterações próprias do runtime, políticas e integração iWebIT.

O browser consulta o componente Chromium com maior frequência. O componente iWebIT só é instalado quando existe uma release própria. Cada componente tem versão, assinatura, rollback e release catalogados separadamente.

Uma atualização Chromium pode reconstruir o browser com os patches iWebIT atuais, mas não representa uma nova funcionalidade iWebIT.
