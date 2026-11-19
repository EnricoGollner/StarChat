<#
.SYNOPSIS
    Gera um arquivo .env a partir do .env.example com segredos aleatórios novos (rotação de segredos).

.EXAMPLE
    ./scripts/new-env.ps1 -HostName 192.168.0.10
    ./scripts/new-env.ps1 -HostName 192.168.0.10 -Force   # sobrescreve um .env existente
    ./scripts/new-env.ps1 -HostName 192.168.0.10 -HttpMode redirect   # HTTP redireciona para HTTPS (CA já instalada)
#>
param(
    [Parameter(Mandatory)] [string] $HostName,
    # "serve" atende por HTTP simples (padrão); "redirect" manda o HTTP para HTTPS (veja STARCHAT_HTTP_MODE no .env.example).
    [ValidateSet('serve', 'redirect')] [string] $HttpMode = 'serve',
    [switch] $Force
)

$root = Split-Path -Parent $PSScriptRoot
$example = Join-Path $root '.env.example'
$target = Join-Path $root '.env'

if ((Test-Path $target) -and -not $Force) {
    throw "O arquivo .env já existe. Use -Force para sobrescrever (os segredos atuais serão substituídos)."
}

function New-Secret([int] $bytes = 48) {
    $buffer = New-Object byte[] $bytes
    $rng = [System.Security.Cryptography.RandomNumberGenerator]::Create()
    $rng.GetBytes($buffer)
    $rng.Dispose()
    # Base64 URL-safe: evita caracteres problemáticos em .env e em strings de conexão.
    return [Convert]::ToBase64String($buffer).Replace('+', '-').Replace('/', '_').TrimEnd('=')
}

$dbPassword = New-Secret 24
$content = (Get-Content $example -Raw)
$content = $content.Replace('<ip-ou-nome-da-maquina>', $HostName)
$content = $content.Replace('STARCHAT_HTTP_MODE=serve', "STARCHAT_HTTP_MODE=$($HttpMode.ToLowerInvariant())")
$content = $content.Replace('<senha-do-banco>', $dbPassword)
$content = $content.Replace('<segredo-longo-e-aleatorio>', (New-Secret 48))
$content = $content.Replace('<chave-secreta-do-storage>', (New-Secret 24))
# Prefixo "a1" garante dígito e letra minúscula exigidos pela política de senha.
$content = $content.Replace('<senha-do-administrador>', ('a1' + (New-Secret 16)))

# UTF-8 sem BOM: o BOM poderia corromper o nome da primeira variável do .env.
[System.IO.File]::WriteAllText($target, $content, (New-Object System.Text.UTF8Encoding($false)))
Write-Host ".env gerado em $target"
Write-Host "A senha do administrador (ADMIN_PASSWORD) está no .env; use o usuário definido em ADMIN_USERNAME para entrar."
Write-Host "Atenção: o Postgres só aplica POSTGRES_PASSWORD na criação do volume. Para trocar a senha de um banco existente,"
Write-Host "recrie o volume (docker compose down -v, apaga os dados) ou execute ALTER USER no banco."
