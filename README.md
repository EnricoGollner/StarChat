# StarChat

Chat em grupo em tempo real para rodar na rede local. Blazor Server + SignalR (front), API ASP.NET com Identity/JWT,
PostgreSQL e armazenamento de anexos compatível com S3 (RustFS), tudo atrás de um proxy reverso com TLS (Caddy).

## Como rodar

1. Gere o `.env` com segredos aleatórios (informe o IP ou nome da máquina como os outros dispositivos a acessam):

```powershell
./scripts/new-env.ps1 -HostName 192.168.0.10
```

   Ou copie `.env.example` para `.env` e preencha os valores manualmente.

2. Suba os serviços:

```bash
docker compose up --build
```

3. Acesse `https://<STARCHAT_HOST>` de qualquer dispositivo da mesma rede. Só as portas **443** (app) e **9443**
   (download de anexos) são publicadas; API, banco e storage ficam na rede interna do Docker.

As migrations do banco e a criação do bucket são feitas automaticamente na inicialização da API.

## Certificado TLS (confiar na CA interna)

O Caddy gera uma CA própria. Para o navegador não alertar, instale o certificado raiz (público, sem chave privada) em cada dispositivo.
O próprio proxy o serve: abra `https://<STARCHAT_HOST>/ca.crt` no dispositivo (o navegador alerta só nesse primeiro download),
baixe o arquivo e importe-o como autoridade raiz confiável no sistema/navegador. Isso vale também para a porta 9443,
senão imagens e anexos não carregam.

No Windows (PowerShell como administrador): `certutil -addstore -f "ROOT" starchat-ca.crt`.

Alternativa pela linha de comando, na máquina do Docker:

```bash
docker compose cp starchat.proxy:/data/caddy/pki/authorities/local/root.crt ./caddy-root.crt
```

Se o volume `caddy_data` for apagado, a CA é recriada e os dispositivos precisam instalar o certificado de novo.

## Configuração (.env)

Veja `.env.example`. Principais variáveis: `STARCHAT_HOST`, `POSTGRES_*`, `ConnectionString_Database`,
`JWT_SECRET_KEY` / `JWT_ISSUER` / `JWT_AUDIENCE` / `JWT_EXPIRATION_MINUTES` (padrão 480) e `S3_ACCESS_KEY` /
`S3_SECRET_KEY` / `S3_BUCKET_NAME`.

Fora do Docker, defina os mesmos valores com `dotnet user-secrets` nos dois projetos
(`Jwt:SecretKey`, `Jwt:Issuer`, `Jwt:Audience`; na API também `ConnectionStrings:Database` e `AWS:S3:*`).

## Segurança e regras

- Login bloqueado por 5 minutos após 5 tentativas falhas.
- Anexos: até 10 por mensagem, 10 MB cada; tipos PNG, JPG, SVG (sem scripts), PDF, ZIP e RAR, validados no servidor
  por extensão, MIME e assinatura do conteúdo.
- Só o autor exclui a própria mensagem. Apagar todo o chat (`DELETE /api/v1/chat`, botão "Apagar chat") é restrito ao papel `Admin`.
- Administrador: defina `ADMIN_USERNAME` e `ADMIN_PASSWORD` no `.env`; o usuário é criado na subida da API (se já existir, só recebe o papel,
  sem trocar a senha). Para promover um usuário existente, coloque o nome dele em `ADMIN_USERNAME` e reinicie a API.
- Histórico paginado (50 mensagens por vez, botão "Carregar mensagens anteriores").

## Testes

```bash
dotnet test StarChat.Tests
```

Cobrem validação de anexos, compressão de imagens, `Result` e o `ChatService` (SQLite em memória, storage simulado).

## Operação

- **Backup** dos dados (banco e anexos):

```bash
docker compose exec starchat.db pg_dump -U <POSTGRES_USER> <POSTGRES_DB> > backup.sql
docker run --rm -v starchat_storage_data:/data -v "$PWD:/backup" alpine tar czf /backup/storage.tgz -C /data .
```

- **Rotação de segredos:** `./scripts/new-env.ps1 -HostName <ip> -Force` gera um `.env` novo. O Postgres só aplica
  `POSTGRES_PASSWORD` ao criar o volume; em banco existente use `ALTER USER` ou recrie o volume (apaga os dados).
- **Sessão:** o token JWT é renovado automaticamente (`POST /api/v1/auth/refresh`) quando falta menos de 1 hora para
  expirar, inclusive nas reconexões do hub.
- **Senha:** mínimo de 8 caracteres, com letra minúscula e número. Login/cadastro/refresh têm limite de requisições.
- **Imagens:** são comprimidas com SkiaSharp (licença permissiva), sem dependência de licença comercial.
