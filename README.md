# iWebIT Secure Browser

Browser empresarial baseado em Chromium e integrado com a plataforma iWebIT.

## Princípios obrigatórios

- O **IDSync existente da empresa** é obrigatório no primeiro arranque/instalação.
- Sem um IDSync válido, a instalação não deve concluir e o browser não deve ficar funcional.
- Todas as sincronizações do browser são feitas exclusivamente através de `https://agent.iwebit.app`.
- `https://cloud.iwebit.app` é apenas o portal de gestão para administradores.
- O browser deve reutilizar o modelo existente de empresas, dispositivos e agentes iWebIT.
- As políticas devem continuar a ser aplicadas localmente quando o dispositivo fica temporariamente offline.
- Todos os binários de produção devem ser assinados e atualizados através de um canal controlado.

## Arquitetura

```text
iWebIT Cloud Portal
  Administração de empresas, políticas, dispositivos, telemetria e releases
                  │
                  │ configuração/gestão
                  ▼
agent.iwebit.app
  Enrollment por IdSync, sincronização de políticas, telemetria e atualizações
                  │
                  │ HTTPS
                  ▼
iWebIT Secure Browser
  Chromium + políticas locais + cliente de sincronização + updater
```

O browser nunca deve usar `cloud.iwebit.app` como endpoint de sincronização.

## Estado atual

A fundação do produto está implementada:

- arquitetura e fronteiras de segurança;
- contrato de enrollment por IDSync;
- bootstrapper interactivo com entrada protegida;
- armazenamento DPAPI do estado de enrollment;
- modelo inicial de políticas;
- fila offline de telemetria;
- verificação SHA-256 e assinatura RSA de pacotes;
- serviço Windows runtime com cache local de políticas;
- validação automática do repositório.

O próximo bloco é integrar o payload Chromium e fechar o MSI assinado, mantendo as alterações iWebIT isoladas e atualizáveis face ao upstream Chromium.

## Documentação

- [Arquitetura](docs/architecture.md)
- [Enrollment por IDSync](docs/idsync-enrollment.md)
- [Sincronização com o agente](docs/agent-sync.md)
- [Atualizações seguras](docs/updates.md)
- [Windows Runtime](docs/windows-runtime.md)
- [Roadmap](docs/roadmap.md)
- [Modelo de políticas](src/management/policy.schema.json)
- [Política de segurança](SECURITY.md)

## Repositórios e endpoints

- Código do browser: [iWebIT_Browser](https://github.com/RDFonseca82/iWebIT_Browser)
- Endpoint de sincronização: [agent.iwebit.app](https://agent.iwebit.app)
- Portal de gestão: [cloud.iwebit.app](https://cloud.iwebit.app)

## Licenciamento

O fork Chromium deverá preservar todos os avisos, licenças e créditos das dependências upstream. A licença final deste produto deve ser definida antes da distribuição de binários.
