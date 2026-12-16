# StarChat

## Grafo de conhecimento (graphify)

Existe um grafo do projeto em `graphify-out/graph.json`, com relatório em `graphify-out/GRAPH_REPORT.md`.

- Para perguntas sobre arquitetura, relações entre classes, quem chama o quê ou como os módulos se agrupam, consulte o grafo primeiro com `graphify query "<pergunta>"` antes de ler arquivos manualmente.
- Para buscas pontuais, como "onde está definido X", use busca de texto (`Grep`/`Glob`), que é mais rápida.
- Se o grafo não existir, não o construa sem pedido; mencione que pode ser gerado com `/graphify`.
- O grafo pode estar desatualizado após mudanças no código. Se a resposta parecer inconsistente com o código atual, rode `/graphify . --update` antes de confiar nela.

## Convenções do código

- O `ChatService` do Blazor é dividido em `partial class` por assunto (`ChatService.<Assunto>.cs`), e a tela do chat em `Chat.<Assunto>.cs`. Siga esse padrão.
- A API valida e grava; o Blazor só publica no `ChatEventBus` depois da confirmação da API. Estado em memória que atravessa circuitos (presença, chamadas, canais de voz) fica em singletons como `ChatEventBus`, `CallRegistry` e `VoiceRoomRegistry`.
- Ao guardar um novo tipo de arquivo no storage, atualize o `MaintenanceService`, senão a limpeza de órfãos o apaga.
- Valores de enums gravados no banco (como `UserStatus`) não podem ser reordenados.
- Ao testar no navegador, a sessão aberta é do usuário: não envie mensagens de teste nas salas reais.
- Limitações conhecidas das funcionalidades ficam no README ("Limitações conhecidas"); atualize-as ao resolver ou criar uma.
