# Windows Runtime

O `iWebIT.SecureBrowser.WindowsRuntime` é o serviço local responsável por:

- ler o enrollment protegido pelo Windows DPAPI;
- sincronizar políticas exclusivamente com `https://agent.iwebit.app`;
- rejeitar políticas inválidas ou expiradas;
- converter a política para chaves geridas pelo Chromium;
- guardar a última política válida numa cache local atómica;
- continuar a disponibilizar a última política válida quando o Agent API está temporariamente indisponível.

Sem um estado de enrollment válido, o serviço não aplica uma política nova e permanece bloqueado.

A cache é um artefacto local de configuração, não substitui a validação do Agent API e será consumida pelo host Chromium quando o payload do browser for integrado.
