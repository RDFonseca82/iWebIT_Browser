# Chromium upstream

O código Chromium não é duplicado neste repositório devido ao tamanho e ao ciclo de licenciamento/upstream. O build deve usar uma revisão de 40 caracteres fixada no processo de release.

## Obter uma revisão

No ambiente de build Windows, execute:

    .\scripts\bootstrap-chromium.ps1 -ChromiumRoot C:\Build\chromium\src -ChromiumRef <SHA_DE_40_CARACTERES>

O script:

- usa apenas o upstream Chromium configurado;
- obtém a revisão indicada;
- coloca o checkout em detached HEAD;
- falha se a revisão não for um checkout Chromium válido;
- não usa branches móveis.

Depois do checkout, as alterações iWebIT devem ser aplicadas como um conjunto de patches versionado e verificado no pipeline. A revisão Chromium e o hash dos patches devem acompanhar cada release Stable.

A integração funcional deve ligar:

1. leitura de C:\ProgramData\iWebIT\SecureBrowser\policy-cache.json;
2. aplicação de chromiumPolicy antes da primeira navegação;
3. envio dos eventos através do named pipe local;
4. bloqueio seguro quando o runtime ou a política válida não estão disponíveis.
