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

O Caddy gera uma CA própria. Para o navegador não alertar, instale o certificado raiz em cada dispositivo:

```bash
docker compose cp starchat.proxy:/data/caddy/pki/authorities/local/root.crt ./caddy-root.crt
```

Importe `caddy-root.crt` como autoridade raiz confiável no sistema/navegador. Isso vale também para a porta 9443,
senão imagens e anexos não carregam.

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
- Só o autor exclui a própria mensagem; `DELETE /api/v1/chat` (apagar tudo) só responde em Development.
- Histórico paginado (50 mensagens por vez, botão "Carregar mensagens anteriores").

## Pendências

Veja [docs/PENDENCIAS.md](docs/PENDENCIAS.md).
