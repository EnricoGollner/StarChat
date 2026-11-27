#!/usr/bin/env bash
# Redefine a senha do administrador principal (MasterAdmin) em caso de emergência.
# A senha é lida de forma oculta e enviada via stdin para o contêiner da API, sem aparecer em argumentos de processo.
set -euo pipefail

read -rsp "Nova senha do administrador principal: " first
echo
read -rsp "Confirme a nova senha: " second
echo

if [[ "$first" != "$second" ]]; then
    echo "As senhas não conferem." >&2
    exit 1
fi

if [[ -z "$first" ]]; then
    echo "A senha não pode estar vazia." >&2
    exit 1
fi

printf '%s\n' "$first" | docker compose exec -T starchat.api dotnet StarChat.API.dll --reset-master-password
