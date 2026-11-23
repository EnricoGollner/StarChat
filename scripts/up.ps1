# Sobe o StarChat descobrindo sozinho o IP desta máquina (STARCHAT_HOST).
# Uso:
#   ./scripts/up.ps1                      # docker compose up -d
#   ./scripts/up.ps1 --build              # argumentos extras vão direto para "docker compose up -d"
#   ./scripts/up.ps1 -HostName meupc      # força um host/IP em vez de detectar
#   ./scripts/up.ps1 -Interface "Wi-Fi"   # escolhe a interface de rede (quando há mais de uma ativa)
# A variável de ambiente do processo tem precedência sobre o STARCHAT_HOST do ".env".
param(
    [string]$HostName,
    [string]$Interface,
    [Parameter(ValueFromRemainingArguments = $true)][string[]]$ComposeArgs
)

$ErrorActionPreference = 'Stop'
Set-Location (Split-Path -Parent $PSScriptRoot)

function Get-LanIp {
    param([string]$Alias)

    # Só interfaces com gateway padrão entram (redes internas de WSL/Docker não têm). Também ignora VPNs e
    # adaptadores de VM. "vEthernet" não é excluído: um switch externo do Hyper-V pode ser a placa real da LAN.
    $virtual = 'WSL|VirtualBox|VMware|Docker|Loopback|Tailscale|ZeroTier|VPN|TAP-|TUN'

    $candidates = Get-NetIPConfiguration | Where-Object {
        $_.IPv4DefaultGateway -and $_.IPv4Address -and $_.NetAdapter.Status -eq 'Up' -and
        ($Alias -and $_.InterfaceAlias -eq $Alias -or (-not $Alias -and $_.InterfaceAlias -notmatch $virtual -and $_.InterfaceDescription -notmatch $virtual))
    }

    # Entre várias, usa a de menor métrica (a que o Windows prefere para sair para a rede).
    $best = $candidates | Sort-Object { ($_.NetIPv4Interface.InterfaceMetric) + ($_.IPv4DefaultGateway.RouteMetric) } | Select-Object -First 1
    if (-not $best) { return $null }
    return $best.IPv4Address[0].IPAddress
}

if (-not $HostName) {
    $HostName = Get-LanIp -Alias $Interface
    if (-not $HostName) {
        Write-Error "Não foi possível detectar o IP da LAN. Informe manualmente: ./scripts/up.ps1 -HostName <ip-ou-nome> (ou use -Interface)."
    }
}

$env:STARCHAT_HOST = $HostName
Write-Host "STARCHAT_HOST=$HostName"

docker compose up -d @ComposeArgs
exit $LASTEXITCODE
