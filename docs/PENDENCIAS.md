# Pendências

Itens que ainda **não** foram feitos, em ordem de prioridade.

## Segurança (requer ação do dono do repositório)

1. **Limpar o histórico do git.** A senha antiga do banco, o `Jwt:SecretKey` antigo e a chave do Data Protection
   (`key-*.xml`) continuam em commits antigos. `git filter-repo` não está instalado nesta máquina. Passos:
   instalar (`pip install git-filter-repo`), rodar em um clone novo com `--invert-paths --path-glob "StarChat.Blazor/wwwroot/key-*.xml"`
   e `--replace-text` para os segredos antigos, conferir e fazer `git push --force`
   (avisar quem tiver clones). Antes disso, considerar os segredos antigos como comprometidos.
2. **Rotacionar segredos em uso.** `scripts/new-env.ps1 -Force` gera tudo novo, mas o Postgres só aplica
   `POSTGRES_PASSWORD` ao criar o volume: para banco existente, usar `ALTER USER` ou recriar o volume (apaga dados).
3. **Instalar a CA do Caddy** nos dispositivos da rede (ver README), senão o navegador alerta e anexos não carregam.

## Dependências

4. **`SixLabors.ImageSharp` segue na 3.1.12, com vulnerabilidades conhecidas.** As versões 3.2.0 e 4.x exigem licença
   da Six Labors e quebram o `docker build` ("No Six Labors license found"). Opções: obter a licença (gratuita para
   código aberto, consulte sixlabors.com/pricing) e configurar `SixLaborsLicenseKey`, ou trocar a biblioteca de
   compressão (ex.: SkiaSharp). Já resolvido: `Swashbuckle` 11.0.1 e remoção do `Microsoft.AspNetCore.OpenApi`
   eliminaram o aviso do `Microsoft.OpenApi`.
5. **Fixar a versão da imagem `rustfs/rustfs`** (hoje `latest`). O MinIO deixou de publicar imagens no Docker Hub/Quay,
   por isso o storage é o RustFS; avaliar maturidade ou migrar para SeaweedFS/Garage se necessário.

## Funcionalidades e robustez

6. **Testes automatizados** (nenhum existe): `ChatService` da API (rollback e limpeza do storage), autorização do
   controller, validação de arquivos, hub (identidade e exclusão).
7. **Rate limit no cadastro/login** além do bloqueio por tentativas; política de senha mais forte (hoje mínimo de 6).
8. **Token do hub:** ao expirar o JWT (padrão 8h) a reconexão do SignalR falha até novo login; implementar refresh
   ou reautenticação automática.
9. **UX da paginação:** ao carregar mensagens antigas, preservar a posição de rolagem.
10. **Healthcheck do storage** no compose (a API hoje tenta criar o bucket até 10 vezes na subida).
11. **Exclusão de mensagem no hub** depende da API estar acessível (o hub confirma na API antes de propagar).
12. **`DELETE /api/v1/chat`** não tem perfil de administrador; criar roles se a função for necessária em produção.
13. **Avisos de build** restantes e `UseHttpsRedirection` da API (só em Development, sem porta HTTPS no container).
14. **README/infra:** healthchecks para API e Blazor; backup do volume `pg_data` e `storage_data`.
