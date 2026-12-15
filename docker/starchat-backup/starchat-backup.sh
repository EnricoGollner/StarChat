#!/bin/sh
# Backup e restauração do StarChat: banco (pg_dump), anexos (RustFS), CA do Caddy e chaves do Data Protection.
#
# Comandos:
#   schedule         roda um backup por dia no horário BACKUP_TIME (fuso TZ) e fica aguardando (padrão do contêiner)
#   run              faz um backup agora em /backups/daily (e em /backups/weekly uma vez por semana) e aplica a rotação
#   list             lista os backups disponíveis
#   restore <nome>   restaura um backup (ex.: daily/2026-12-15_030000), depois de salvar o estado atual em /backups/pre-restore
#   health           healthcheck: falha se o último backup deu erro ou se o último sucesso tem mais de 26 horas
#
# Cada backup é uma pasta com database.dump (formato custom do pg_dump), storage.tar.gz, caddy.tar.gz,
# dataprotection.tar.gz e SHA256SUMS. A pasta só ganha o nome final quando tudo foi gravado: uma pasta
# ".em-andamento-*" é um backup interrompido e é apagada na próxima execução.
set -eu
umask 077

BACKUP_ROOT=/backups
STATE_DIR=/tmp/starchat-backup
KEEP_DAILY=${BACKUP_KEEP_DAILY:-7}
KEEP_WEEKLY=${BACKUP_KEEP_WEEKLY:-4}
KEEP_PRE_RESTORE=3
BACKUP_TIME=${BACKUP_TIME:-03:00}
# 26 horas: um backup diário atrasado não acusa falha, um dia inteiro sem backup acusa.
MAX_AGE_SECONDS=93600

# Volumes copiados: nome do arquivo no backup e ponto de montagem no contêiner.
VOLUMES="storage:/volumes/storage caddy:/volumes/caddy dataprotection:/volumes/dpkeys"

log() { echo "$(date '+%Y-%m-%d %H:%M:%S') $*"; }
fail() { log "ERRO: $*" >&2; exit 1; }

is_number() { case "$1" in '' | *[!0-9]*) return 1 ;; *) return 0 ;; esac; }

check_config() {
    case "$BACKUP_TIME" in
        [0-1][0-9]:[0-5][0-9] | 2[0-3]:[0-5][0-9]) ;;
        *) fail "BACKUP_TIME inválido: '$BACKUP_TIME' (use HH:MM, ex.: 03:00)." ;;
    esac
    is_number "$KEEP_DAILY" && [ "$KEEP_DAILY" -ge 1 ] || fail "BACKUP_KEEP_DAILY deve ser um número maior que zero."
    is_number "$KEEP_WEEKLY" || fail "BACKUP_KEEP_WEEKLY deve ser um número (0 desativa os semanais)."
    [ -d "$BACKUP_ROOT" ] || fail "A pasta $BACKUP_ROOT não está montada."
}

# Grava um backup completo em <pasta>/<data_hora> e guarda o caminho em BACKUP_PATH.
# Não chame dentro de $(...): no BusyBox o "set -e" não vale ali, então cada etapa confere o próprio erro.
backup_into() {
    parent=$1
    name=$(date +%Y-%m-%d_%H%M%S)
    mkdir -p "$parent"
    rm -rf "$parent"/.em-andamento-*
    work="$parent/.em-andamento-$name"
    mkdir "$work"

    # Banco primeiro: um anexo enviado durante a cópia fica sobrando no backup (inofensivo), em vez de faltando.
    log "Banco de dados..."
    pg_dump --format=custom --file="$work/database.dump" || fail "pg_dump falhou."

    for entry in $VOLUMES; do
        file=${entry%%:*}
        dir=${entry#*:}
        [ -d "$dir" ] || fail "Volume não montado em $dir."
        log "Arquivos: $file..."
        tar -czf "$work/$file.tar.gz" -C "$dir" . || fail "Falha ao compactar $dir."
    done

    (cd "$work" && sha256sum database.dump ./*.tar.gz > SHA256SUMS) || fail "Falha ao gerar o SHA256SUMS."
    mv "$work" "$parent/$name" || fail "Falha ao renomear $work."
    BACKUP_PATH="$parent/$name"
}

# Mantém só os <quantidade> backups mais recentes da pasta.
rotate() {
    dir=$1
    keep=$2
    [ -d "$dir" ] || return 0
    ls -1 "$dir" | grep -E '^[0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{6}$' | sort -r | tail -n +"$((keep + 1))" | while read -r old; do
        log "Removendo backup antigo: $dir/$old"
        rm -rf "${dir:?}/$old"
    done
}

# Guarda uma cópia semanal quando o semanal mais recente tem 7 dias ou mais (funciona mesmo se a máquina fica desligada no fim de semana).
keep_weekly() {
    source=$1
    [ "$KEEP_WEEKLY" -gt 0 ] || return 0
    mkdir -p "$BACKUP_ROOT/weekly"
    newest=$(ls -1 "$BACKUP_ROOT/weekly" | grep -E '^[0-9]{4}-' | sort | tail -n 1 | cut -c1-10)
    limit=$(date -d "@$(($(date +%s) - 7 * 86400))" +%Y-%m-%d)
    if [ -z "$newest" ] || awk -v a="$newest" -v b="$limit" 'BEGIN { exit !(a <= b) }'; then
        # Hard link quando o sistema de arquivos permite (não ocupa espaço de novo); senão, cópia.
        cp -al "$source" "$BACKUP_ROOT/weekly/" 2>/dev/null || cp -a "$source" "$BACKUP_ROOT/weekly/"
        log "Cópia semanal guardada."
    fi
}

cmd_run() {
    check_config
    mkdir -p "$STATE_DIR"
    exec 9>"$STATE_DIR/lock"
    flock -n 9 || fail "Outro backup já está em andamento."
    trap 'status=$?; [ "$status" -eq 0 ] || date +%s > "$STATE_DIR/last-failure"' EXIT

    log "Iniciando backup."
    backup_into "$BACKUP_ROOT/daily"
    path=$BACKUP_PATH
    keep_weekly "$path"
    rotate "$BACKUP_ROOT/daily" "$KEEP_DAILY"
    rotate "$BACKUP_ROOT/weekly" "$KEEP_WEEKLY"
    date +%s > "$STATE_DIR/last-success"
    log "Backup concluído: ${path#"$BACKUP_ROOT"/} ($(du -sh "$path" | cut -f1))."
}

cmd_schedule() {
    check_config
    log "Backup diário às $BACKUP_TIME (${TZ:-UTC}). Mantém $KEEP_DAILY diários e $KEEP_WEEKLY semanais."
    while true; do
        now=$(date +%s)
        next=$(date -d "$BACKUP_TIME" +%s)
        [ "$next" -gt "$now" ] || next=$((next + 86400))
        log "Próximo backup: $(date -d "@$next" '+%Y-%m-%d %H:%M')."
        sleep $((next - now))
        # Processo separado: uma falha é registrada e o agendamento continua.
        "$0" run || log "O backup falhou; nova tentativa no próximo horário."
    done
}

cmd_list() {
    found=0
    for kind in daily weekly pre-restore; do
        [ -d "$BACKUP_ROOT/$kind" ] || continue
        for name in $(ls -1 "$BACKUP_ROOT/$kind" | grep -E '^[0-9]{4}-' | sort -r); do
            echo "$kind/$name  $(du -sh "$BACKUP_ROOT/$kind/$name" | cut -f1)"
            found=1
        done
    done
    [ "$found" -eq 1 ] || echo "Nenhum backup encontrado em $BACKUP_ROOT."
}

cmd_restore() {
    [ $# -ge 1 ] || fail "Informe o backup, ex.: restore daily/2026-12-15_030000 (veja o comando list)."
    echo "$1" | grep -qE '^(daily|weekly|pre-restore)/[0-9]{4}-[0-9]{2}-[0-9]{2}_[0-9]{6}$' \
        || fail "Nome de backup inválido: '$1' (veja o comando list)."
    source="$BACKUP_ROOT/$1"
    [ -d "$source" ] || fail "Backup não encontrado: $1."
    [ -f "$source/SHA256SUMS" ] || fail "Backup incompleto (sem SHA256SUMS): $1."

    log "Conferindo a integridade do backup..."
    (cd "$source" && sha256sum -c -s SHA256SUMS) || fail "O backup está corrompido (SHA256SUMS não confere)."

    log "Salvando o estado atual antes de restaurar..."
    backup_into "$BACKUP_ROOT/pre-restore"
    safety=$BACKUP_PATH
    rotate "$BACKUP_ROOT/pre-restore" "$KEEP_PRE_RESTORE"
    log "Estado atual salvo em ${safety#"$BACKUP_ROOT"/}."

    log "Restaurando o banco de dados..."
    psql -v ON_ERROR_STOP=1 -q -d postgres \
        -c "DROP DATABASE IF EXISTS \"$PGDATABASE\" WITH (FORCE)" \
        -c "CREATE DATABASE \"$PGDATABASE\" OWNER \"$PGUSER\"" || fail "Não foi possível recriar o banco."
    pg_restore --exit-on-error --no-owner --dbname="$PGDATABASE" "$source/database.dump" || fail "pg_restore falhou."

    for entry in $VOLUMES; do
        file=${entry%%:*}
        dir=${entry#*:}
        log "Restaurando arquivos: $file..."
        find "$dir" -mindepth 1 -delete || fail "Não foi possível limpar $dir."
        tar -xzf "$source/$file.tar.gz" -C "$dir" || fail "Falha ao extrair $file.tar.gz."
    done

    log "Restauração concluída a partir de $1. Para desfazer, restaure ${safety#"$BACKUP_ROOT"/}."
}

cmd_health() {
    last_success=$(cat "$STATE_DIR/last-success" 2>/dev/null || echo 0)
    last_failure=$(cat "$STATE_DIR/last-failure" 2>/dev/null || echo 0)
    if [ "$last_failure" -gt "$last_success" ]; then
        echo "O último backup falhou (veja: docker compose logs starchat.backup)."
        exit 1
    fi
    if [ "$last_success" -gt 0 ] && [ $(($(date +%s) - last_success)) -gt "$MAX_AGE_SECONDS" ]; then
        echo "O último backup concluído tem mais de 26 horas."
        exit 1
    fi
    echo "ok"
}

command=${1:-schedule}
[ $# -eq 0 ] || shift
case "$command" in
    schedule) cmd_schedule ;;
    run) cmd_run ;;
    list) cmd_list ;;
    restore) cmd_restore "$@" ;;
    health) cmd_health ;;
    *) fail "Comando desconhecido: $command (use schedule, run, list, restore ou health)." ;;
esac
