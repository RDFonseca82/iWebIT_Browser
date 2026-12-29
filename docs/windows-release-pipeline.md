# Windows release pipeline

O pipeline de release tem três gates obrigatórios:

1. revisão Chromium fixa por SHA de 40 caracteres;
2. payload Chromium compilado e testado;
3. MSI e executáveis assinados.

O workflow de preparação compila os componentes iWebIT e gera um manifesto, mas não publica um MSI vazio ou não assinado.

## Ordem da release

1. resolver automaticamente a tag Chromium oficial mais recente, ou fornecer um SHA fixo para uma release reproduzível;
2. obter o checkout com scripts/bootstrap-chromium.ps1;
3. aplicar e testar os patches iWebIT;
4. compilar o Chromium para Windows x64;
5. compilar o bootstrapper e o Windows Runtime;
6. gerar o MSI;
7. assinar MSI e executáveis;
8. calcular SHA-256;
9. gerar a assinatura RSA da release;
10. alojar o MSI no Agent API;
11. executar o script SQL de registo da release;
12. testar enrollment, update, rollback e política offline.

A chave privada de assinatura nunca deve ser colocada no GitHub, no MSI, no portal ou na máquina cliente. O pipeline deve receber a chave através de um mecanismo de signing protegido.

O release endpoint continua a ser exclusivamente:

https://agent.iwebit.app/browser/v1/update

O portal cloud apenas administra a release e disponibiliza a operação de gestão.


O workflow usa scripts/resolve-latest-chromium.ps1 quando o input chromium_ref é latest. O script consulta as tags oficiais do repositório Chromium, escolhe a maior versão publicada, guarda o SHA escolhido no manifesto e usa esse SHA durante todo o build.
