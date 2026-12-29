# Enrollment por IDSync

O IDSync não é uma nova licença ou um código criado pelo browser. É o identificador existente da empresa na iWebIT e deve ser usado com o mesmo significado que já é usado pelos agentes e soluções da plataforma.

## Requisitos

- O instalador deve pedir o IDSync.
- O IDSync deve ser validado através de `https://agent.iwebit.app`.
- A instalação não deve concluir sem uma resposta válida de enrollment.
- Um IDSync inválido, inexistente, revogado ou não autorizado deve interromper a instalação.
- O browser não deve ficar utilizável sem associação a uma empresa.
- A empresa apresentada após o enrollment deve ser a empresa devolvida pela plataforma, nunca um nome introduzido localmente.
- O IDSync não deve ser escrito em logs, mensagens de erro públicas ou telemetria.

## Reutilização do modelo iWebIT

O browser deve reutilizar, sempre que aplicável:

- o identificador do dispositivo já conhecido pelo agente;
- a relação empresa/dispositivo existente;
- as regras de revogação existentes;
- o modelo de autenticação usado pelos restantes agentes.

Não deve ser criado um segundo cadastro independente de clientes apenas para o browser.

## Falha segura

Se a validação não puder ser concluída, o instalador deve mostrar uma mensagem clara e sair sem deixar um browser funcional instalado. Falhas de rede, respostas inválidas, certificados inválidos e erros de integridade devem ser tratados como falha de enrollment.

O endpoint exato e o formato da resposta devem ser alinhados com o contrato real da Agent API antes de ligar o instalador a produção. Este repositório fixa o endereço e as regras, mas não inventa um endpoint incompatível com a plataforma existente.
