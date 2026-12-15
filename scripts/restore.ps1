# Restaura um backup do StarChat: banco, anexos, CA do Caddy e chaves do Data Protection.
# Uso:
#   ./scripts/restore.ps1                                  # lista os backups disponíveis
#   ./scripts/restore.ps1 daily/2026-12-15_030000          # restaura (pede confirmação)
#   ./scripts/restore.ps1 daily/2026-12-15_030000 -Force   # restaura sem pedir confirmação
# O chat fica fora do ar durante a restauração. Antes de substituir qualquer coisa, o estado atual é salvo
# em pre-restore/ (dentro de BACKUP_DIR), então dá para desfazer restaurando esse backup.
param(
    [string]$Backup,
    [switch]$Force
)

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)

function Invoke-Compose {
    & docker compose @args
    if ($LASTEXITCODE -ne 0) { throw "docker compose $($args -join ' ') falhou (código $LASTEXITCODE)." }
}

if (-not $Backup) {
    Invoke-Compose --profile restore run --rm --no-deps starchat.restore list
    Write-Host ''
    Write-Host 'Para restaurar: ./scripts/restore.ps1 <nome>   (ex.: ./scripts/restore.ps1 daily/2026-12-15_030000)'
    return
}

Write-Warning ("A restauração SUBSTITUI o banco, os anexos, a CA do Caddy e as chaves do Data Protection pelo " +
    "conteúdo de '$Backup'. O chat fica fora do ar durante o processo; o estado atual é salvo antes em pre-restore/.")
if (-not $Force) {
    $answer = Read-Host 'Digite RESTAURAR para continuar'
    if ($answer -cne 'RESTAURAR') {
        Write-Host 'Cancelado.'
        return
    }
}

Invoke-Compose stop starchat.proxy starchat.blazor starchat.api starchat.storage starchat.backup
try {
    Invoke-Compose --profile restore run --rm starchat.restore restore $Backup
}
catch {
    Write-Host ''
    Write-Host 'A restauração falhou e os serviços do chat continuam parados.' -ForegroundColor Red
    Write-Host 'Se a falha ocorreu depois de salvar o estado atual, ele está em pre-restore/ (veja ./scripts/restore.ps1).'
    Write-Host "Corrija o problema e tente de novo, ou suba o chat como está com 'docker compose up -d'."
    exit 1
}

Invoke-Compose up -d
Write-Host 'Restauração concluída e chat no ar.'
