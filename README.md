# StarChat

Chat em grupo em tempo real para rodar na rede local. Blazor Server + SignalR (front, porta 8080), API ASP.NET com Identity/JWT, PostgreSQL e AWS S3 para anexos.

## Como rodar

1. Copie `.env.example` para `.env` e preencha os valores (veja abaixo).
2. Suba os serviços:

```bash
docker compose up --build
```

3. Acesse `http://<ip-da-maquina>:8080` de qualquer dispositivo da mesma rede. Somente a porta 8080 é publicada; API e banco ficam na rede interna do Docker.

As migrations do banco são aplicadas automaticamente na inicialização da API.

## Configuração do Arquivo .env

Use o `.env.example` como modelo. Estrutura de referência:

```md
# ===============================
# Docker Configuration
# ===============================

# Nome do projeto utilizado pelo Docker Compose
COMPOSE_PROJECT_NAME=starchat


# ===============================
# Database Configuration (PostgreSQL)
# ===============================

# Nome do banco de dados
POSTGRES_DB=starchat_db

# Usuário do banco
POSTGRES_USER=postgres

# Senha do banco
POSTGRES_PASSWORD=postgres


# ===============================
# Application Connection String
# ===============================

# String de conexão utilizada pela aplicação (.NET)
# Substitua os valores entre <> pelas suas configurações
ConnectionString_Database=Host=<DatabaseHost>;Port=<Port>;Database=<DatabaseName>;Username=<Username>;Password=<Password>;Include Error Detail=true


# ===============================
# JWT (compartilhado entre API e Blazor)
# ===============================

# Segredo de assinatura: use uma string longa e aleatória (mínimo 32 caracteres)
JWT_SECRET_KEY=<segredo-longo-e-aleatorio>
JWT_ISSUER=StarChat
JWT_AUDIENCE=StarChat.Clients
```

> Fora do Docker, defina os mesmos valores com `dotnet user-secrets` nos dois projetos
> (`Jwt:SecretKey`, `Jwt:Issuer`, `Jwt:Audience`; na API também `ConnectionStrings:Database`).

> Credenciais do S3 (`AWS_S3_*`) são obrigatórias para enviar anexos.
> O token JWT vale `JWT_EXPIRATION_MINUTES` (padrão 480). Após 5 tentativas de login falhas a conta é bloqueada por 5 minutos.
