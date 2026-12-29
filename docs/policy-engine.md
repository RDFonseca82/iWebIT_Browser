# Local policy enforcement

O browser deve tomar a decisão de navegação localmente. A telemetria pode ser enviada posteriormente, mas não deve ser necessária para decidir se um site é permitido.

## Ordem de decisão

1. URL inválida: rejeitar.
2. URL presente na allowlist: permitir.
3. URL presente na blocklist: bloquear.
4. Sem regra aplicável: permitir.
5. Se a política exigir modo allowlist-only, a implementação deve representar isso através de uma regra global de bloqueio e exceções explícitas.

As regras de domínio abrangem o domínio e os subdomínios. As regras com esquema ou caminho podem usar `*` como wildcard.

## Fail closed

A aplicação Chromium deve bloquear a navegação quando:

- a política local não puder ser interpretada;
- uma política expirada não puder ser renovada, se a empresa tiver configurado fail-closed;
- uma regra obrigatória tiver formato inválido;
- houver conflito entre versões de política.

A decisão local deve incluir a versão da política e a regra correspondente para permitir auditoria e explicação ao utilizador.

## Validação fail-closed

Antes de aplicar uma política, o cliente valida a versão, as datas de validade, as listas de URLs e os valores enumerados. Uma política expirada, futura, vazia ou malformada é rejeitada.

Quando a política é rejeitada, a decisão de navegação é **Blocked**. O browser não deve substituir silenciosamente uma política inválida por uma configuração permissiva.
