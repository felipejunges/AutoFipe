#!/usr/bin/env bash
# Desinstala o AutoFipe do usuário atual (o que o install.sh instalou):
#   - para, desabilita e remove o serviço de usuário autofipe-worker
#   - remove os arquivos do App e do Worker, o atalho do menu, o ícone e o comando "autofipe"
#
# O banco de dados (veículos, cotações e log) é PRESERVADO, a menos que se use --remover-dados.
#
# Uso: ./uninstall.sh [--remover-dados] [--sim] [--help]
#   --remover-dados  apaga também ~/.local/share/AutoFipe (banco e preferências)
#   --sim            não pede confirmação
#
# Variável opcional: AUTOFIPE_PREFIX (a mesma usada na instalação).
set -euo pipefail

SERVICO="autofipe-worker"
PREFIX="${AUTOFIPE_PREFIX:-$HOME/.local/opt/autofipe}"
DADOS_XDG="${XDG_DATA_HOME:-$HOME/.local/share}"
CONFIG_XDG="${XDG_CONFIG_HOME:-$HOME/.config}"
UNIT_FILE="$CONFIG_XDG/systemd/user/$SERVICO.service"
DESKTOP_FILE="$DADOS_XDG/applications/autofipe.desktop"
ICON_FILE="$DADOS_XDG/icons/hicolor/scalable/apps/autofipe.svg"
BIN_LINK="$HOME/.local/bin/autofipe"
DADOS_APP="$DADOS_XDG/AutoFipe"

REMOVER_DADOS=0
SIM=0

info()  { printf '\033[1;34m==>\033[0m %s\n' "$*"; }
ok()    { printf '\033[1;32m ✓\033[0m %s\n' "$*"; }
aviso() { printf '\033[1;33m !\033[0m %s\n' "$*" >&2; }
erro()  { printf '\033[1;31m ✗\033[0m %s\n' "$*" >&2; exit 1; }

uso() { sed -n '2,13p' "$0" | sed 's/^# \{0,1\}//'; }

for arg in "$@"; do
    case "$arg" in
        --remover-dados) REMOVER_DADOS=1 ;;
        --sim|-y)        SIM=1 ;;
        -h|--help)       uso; exit 0 ;;
        *)               uso; erro "Opção desconhecida: $arg" ;;
    esac
done

[[ $EUID -ne 0 ]] || erro "Não rode como root: a instalação é por usuário (sem sudo)."

# Proteção: só remove a pasta de instalação se ela parecer mesmo ser do AutoFipe.
if [[ -e "$PREFIX" ]] && [[ ! -e "$PREFIX/app/AutoFipe.App" && ! -e "$PREFIX/worker/AutoFipe.Worker" ]]; then
    erro "$PREFIX não parece ser uma instalação do AutoFipe; nada foi removido."
fi

confirmar() {
    [[ $SIM -eq 1 ]] && return 0
    local resp
    read -r -p "$1 [s/N] " resp
    [[ "$resp" =~ ^[sS]([iI][mM])?$ ]]
}

echo "Serão removidos:"
echo "    - serviço de usuário $SERVICO"
echo "    - $PREFIX"
echo "    - atalho do menu, ícone e comando 'autofipe'"
if [[ $REMOVER_DADOS -eq 1 ]]; then
    echo "    - DADOS em $DADOS_APP (banco de dados, cotações e log) — IRREVERSÍVEL"
else
    echo "  O banco de dados em $DADOS_APP será mantido."
fi
confirmar "Continuar?" || { echo "Cancelado."; exit 0; }

# ---------------------------------------------------------------------------------------------
if command -v systemctl >/dev/null && systemctl --user show-environment >/dev/null 2>&1; then
    if systemctl --user list-unit-files "$SERVICO.service" --no-legend 2>/dev/null | grep -q "$SERVICO" \
        || [[ -f "$UNIT_FILE" ]]; then
        info "Parando e desabilitando o serviço…"
        systemctl --user disable --now "$SERVICO" >/dev/null 2>&1 || true
    fi
    rm -f "$UNIT_FILE"
    systemctl --user daemon-reload
    systemctl --user reset-failed "$SERVICO" >/dev/null 2>&1 || true
    ok "Serviço removido."
elif [[ -f "$UNIT_FILE" ]]; then
    rm -f "$UNIT_FILE"
    aviso "systemd de usuário indisponível; o arquivo do serviço foi removido, mas confira se ele não está rodando."
fi

# Encerra o App se estiver aberto a partir desta instalação. Identifica pelo executável real
# (/proc/PID/exe): aberto pelo comando "autofipe" (symlink) ou por caminho relativo, o nome e a
# linha de comando do processo são outros.
APP_REAL="$(readlink -f "$PREFIX/app/AutoFipe.App" 2>/dev/null || true)"
if [[ -n "$APP_REAL" ]]; then
    for pid in $(pgrep -u "$(id -u)" 2>/dev/null || true); do
        if [[ "$(readlink "/proc/$pid/exe" 2>/dev/null)" == "$APP_REAL" ]]; then
            info "Fechando o AutoFipe aberto (PID $pid)…"
            kill "$pid" 2>/dev/null || true
        fi
    done
    sleep 1
fi

info "Removendo arquivos…"
rm -rf "$PREFIX"
rm -f "$DESKTOP_FILE" "$ICON_FILE"
[[ -L "$BIN_LINK" ]] && rm -f "$BIN_LINK"
command -v update-desktop-database >/dev/null && update-desktop-database -q "$(dirname "$DESKTOP_FILE")" || true
command -v gtk-update-icon-cache >/dev/null && gtk-update-icon-cache -q -t "$DADOS_XDG/icons/hicolor" 2>/dev/null || true
ok "App, Worker e atalhos removidos."

if [[ $REMOVER_DADOS -eq 1 ]]; then
    if [[ -d "$DADOS_APP" ]]; then
        if [[ $SIM -eq 1 ]] || confirmar "Apagar DEFINITIVAMENTE o banco de dados em $DADOS_APP?"; then
            rm -rf "$DADOS_APP"
            ok "Dados removidos."
        else
            aviso "Dados mantidos em $DADOS_APP."
        fi
    fi
elif [[ -d "$DADOS_APP" ]]; then
    echo "  Dados mantidos em $DADOS_APP (use --remover-dados para apagá-los)."
fi

if command -v loginctl >/dev/null && [[ "$(loginctl show-user "$USER" -p Linger --value 2>/dev/null)" == "yes" ]]; then
    echo "  Obs.: o linger do seu usuário continua habilitado (pode ser usado por outros serviços)."
    echo "        Para desabilitar: loginctl disable-linger $USER"
fi

echo
info "AutoFipe desinstalado."
