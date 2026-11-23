#!/usr/bin/env bash
# Sobe o StarChat descobrindo sozinho o IP desta máquina (STARCHAT_HOST). Equivalente ao up.ps1 para Linux/macOS.
# Uso:
#   ./scripts/up.sh                       # docker compose up -d
#   ./scripts/up.sh --build               # argumentos extras vão direto para "docker compose up -d"
#   ./scripts/up.sh -H meupc              # força um host/IP em vez de detectar
#   ./scripts/up.sh -i eth0               # escolhe a interface de rede (quando há mais de uma ativa)
#   ./scripts/up.sh -p                    # só mostra o IP detectado, sem subir nada
# A variável de ambiente do processo tem precedência sobre o STARCHAT_HOST do ".env".
set -euo pipefail

host=""
iface=""
print_only=0

while [[ $# -gt 0 ]]; do
  case "$1" in
    -H|--host)      host="${2:?informe o valor de $1}"; shift 2 ;;
    -i|--interface) iface="${2:?informe o valor de $1}"; shift 2 ;;
    -p|--print-host) print_only=1; shift ;;
    --) shift; break ;;
    *) break ;;
  esac
done

cd "$(dirname "${BASH_SOURCE[0]}")/.."

detect_ip() {
  local ip=""
  if [[ "$(uname -s)" == "Darwin" ]]; then
    # macOS: interface da rota padrão e seu IPv4.
    local dev="${iface:-$(route -n get default 2>/dev/null | awk '/interface:/{print $2}')}"
    [[ -n "$dev" ]] && ip="$(ipconfig getifaddr "$dev" 2>/dev/null || true)"
  else
    # Linux: IP de origem que o kernel usaria para sair para a rede (respeita a rota/métrica padrão).
    if command -v ip >/dev/null 2>&1; then
      if [[ -n "$iface" ]]; then
        ip="$(ip -4 -o addr show dev "$iface" scope global 2>/dev/null | awk '{print $4}' | cut -d/ -f1 | head -n1)"
      else
        ip="$(ip -4 route get 1.1.1.1 2>/dev/null | awk '{for(i=1;i<=NF;i++) if($i=="src"){print $(i+1); exit}}')"
      fi
    fi
    [[ -z "$ip" && -z "$iface" ]] && ip="$(hostname -I 2>/dev/null | awk '{print $1}')"
  fi
  printf '%s' "$ip"
}

if [[ -z "$host" ]]; then
  host="$(detect_ip)"
  if [[ -z "$host" ]]; then
    echo "Não foi possível detectar o IP da LAN. Informe manualmente: ./scripts/up.sh -H <ip-ou-nome> (ou use -i)." >&2
    exit 1
  fi
fi

echo "STARCHAT_HOST=$host"
[[ $print_only -eq 1 ]] && exit 0

export STARCHAT_HOST="$host"
exec docker compose up -d "$@"
