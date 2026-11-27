# StarChat

## Grafo de conhecimento (graphify)

Existe um grafo do projeto em `graphify-out/graph.json`, com relatório em `graphify-out/GRAPH_REPORT.md`.

- Para perguntas sobre arquitetura, relações entre classes, quem chama o quê ou como os módulos se agrupam, consulte o grafo primeiro com `graphify query "<pergunta>"` antes de ler arquivos manualmente.
- Para buscas pontuais, como "onde está definido X", use busca de texto (`Grep`/`Glob`), que é mais rápida.
- Se o grafo não existir, não o construa sem pedido; mencione que pode ser gerado com `/graphify`.
- O grafo pode estar desatualizado após mudanças no código. Se a resposta parecer inconsistente com o código atual, rode `/graphify . --update` antes de confiar nela.
