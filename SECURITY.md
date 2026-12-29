# Segurança

O iWebIT Secure Browser é um componente de segurança empresarial. Vulnerabilidades devem ser comunicadas de forma responsável.

## Regras de desenvolvimento

- Nunca guardar credenciais, tokens ou IDSync em texto simples no repositório.
- Não enviar telemetria para `cloud.iwebit.app`.
- Não aceitar alterações de políticas sem validação de origem e versão.
- Não instalar ou aplicar updates sem verificar assinatura e integridade.
- Não permitir que uma falha de comunicação seja interpretada como autorização.
- Não recolher conteúdo de páginas, passwords ou dados de formulários por defeito.
- Todas as alterações ao fork Chromium devem ser identificáveis e documentadas.

## Reportar vulnerabilidades

Até existir um endereço dedicado, comunicar vulnerabilidades ao proprietário do repositório através das funcionalidades privadas de segurança do GitHub. Não publicar detalhes exploráveis em issues públicas.
