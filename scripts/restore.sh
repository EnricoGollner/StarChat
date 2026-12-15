#!/usr/bin/env bash
# Restaura um backup do StarChat: banco, anexos, CA do Caddy e chaves do Data Protection.
# Uso:
#   ./scripts/restore.sh                                 # lista os backups disponíveis
#   ./scripts/restore.sh daily/2026-12-15_030000         # restaura (pede confirmação)
#   ./scripts/restore.sh daily/2026-12-15_030000 --yes   # restaura sem pedir confirmação
# O chat fica fora do ar durante a restauração. Antes de substituir qualquer coisa, o estado atual é salvo
# em pre-restore/ (dentro de BACKUP_DIR), então dá para desfazer restaurando esse backup.
set -euo pipefail
cd "$(dirname "$0")/.."

backup="${1:-}"
confirm="${2:-}"

if [[ -z "$backup" ]]; then
    docker compose --profile restore run --rm --no-deps starchat.restore list
    echo
    echo "Para restaurar: ./scripts/restore.sh <nome>   (ex.: ./scripts/restore.sh daily/2026-12-15_030000)"
    exit 0
fi

echo "ATENÇÃO: a restauração SUBSTITUI o banco, os anexos, a CA do Caddy e as chaves do Data Protection pelo" >&2
echo "conteúdo de '$backup'. O chat fica fora do ar durante o processo; o estado atual é salvo antes em pre-restore/." >&2
if [[ "$confirm" != "--yes" ]]; then
    read -rp "Digite RESTAURAR para continuar: " answer
    if [[ "$answer" != "RESTAURAR" ]]; then
        echo "Cancelado."
        exit 0
    fi
fi

docker compose stop starchat.proxy starchat.blazor starchat.api starchat.storage starchat.backup
if ! docker compose --profile restore run --rm starchat.restore restore "$backup"; then
    echo >&2
    echo "A restauração falhou e os serviços do chat continuam parados." >&2
    echo "Se a falha ocorreu depois de salvar o estado atual, ele está em pre-restore/ (veja ./scripts/restore.sh)." >&2
    echo "Corrija o problema e tente de novo, ou suba o chat como está com 'docker compose up -d'." >&2
    exit 1
fi

docker compose up -d
echo "Restauração concluída e chat no ar."
