# StarChat

## Configuração do Arquivo .env

Crie um arquivo .env na raiz do projeto com a seguinte estrutura:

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