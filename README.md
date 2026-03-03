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
```