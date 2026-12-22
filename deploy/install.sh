#!/usr/bin/env bash
# Instala (ou atualiza) o AutoFipe para o usuário atual, no Linux:
#   - publica o App e o Worker (self-contained) em ~/.local/opt/autofipe
#   - cria o atalho no menu de aplicativos e o comando "autofipe"
#   - configura e inicia o Worker como serviço de usuário do systemd
#
# Uso: ./install.sh [--linger] [--sem-servico] [--help]
#
# Variáveis opcionais:
#   AUTOFIPE_PREFIX   pasta de instalação (padrão: ~/.local/opt/autofipe)
#   AUTOFIPE_RID      runtime de destino (padrão: detectado, ex.: linux-x64)
#
# Rodar de novo atualiza a instalação. Configurações próprias do Worker devem ficar em
# worker/appsettings.Production.json, que a atualização nunca sobrescreve.
set -euo pipefail

SERVICO="autofipe-worker"
PREFIX="${AUTOFIPE_PREFIX:-$HOME/.local/opt/autofipe}"
DADOS_XDG="${XDG_DATA_HOME:-$HOME/.local/share}"
CONFIG_XDG="${XDG_CONFIG_HOME:-$HOME/.config}"
UNIT_DIR="$CONFIG_XDG/systemd/user"
UNIT_FILE="$UNIT_DIR/$SERVICO.service"
DESKTOP_FILE="$DADOS_XDG/applications/autofipe.desktop"
ICON_FILE="$DADOS_XDG/icons/hicolor/scalable/apps/autofipe.svg"
BIN_LINK="$HOME/.local/bin/autofipe"
RAIZ="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"   # raiz do projeto (o script fica em deploy/)

LINGER=0
SERVICO_ATIVO=1

info()  { printf '\033[1;34m==>\033[0m %s\n' "$*"; }
ok()    { printf '\033[1;32m ✓\033[0m %s\n' "$*"; }
aviso() { printf '\033[1;33m !\033[0m %s\n' "$*" >&2; }
erro()  { printf '\033[1;31m ✗\033[0m %s\n' "$*" >&2; exit 1; }

uso() { sed -n '2,15p' "$0" | sed 's/^# \{0,1\}//'; }

for arg in "$@"; do
    case "$arg" in
        --linger)      LINGER=1 ;;
        --sem-servico) SERVICO_ATIVO=0 ;;
        -h|--help)     uso; exit 0 ;;
        *)             uso; erro "Opção desconhecida: $arg" ;;
    esac
done

[[ "$(uname -s)" == "Linux" ]] || erro "Este script é para Linux."
[[ $EUID -ne 0 ]] || erro "Não rode como root: a instalação é por usuário (sem sudo)."
command -v dotnet >/dev/null || erro "dotnet não encontrado. Instale o .NET SDK 10."
[[ -f "$RAIZ/AutoFipe.slnx" ]] || erro "Rode o script a partir da pasta do projeto AutoFipe."

if [[ -z "${AUTOFIPE_RID:-}" ]]; then
    case "$(uname -m)" in
        x86_64)  AUTOFIPE_RID="linux-x64" ;;
        aarch64) AUTOFIPE_RID="linux-arm64" ;;
        armv7l)  AUTOFIPE_RID="linux-arm" ;;
        *)       erro "Arquitetura $(uname -m) não suportada; defina AUTOFIPE_RID." ;;
    esac
fi

TEM_SYSTEMD=0
if [[ $SERVICO_ATIVO -eq 1 ]]; then
    if command -v systemctl >/dev/null && systemctl --user show-environment >/dev/null 2>&1; then
        TEM_SYSTEMD=1
    else
        erro "systemd de usuário indisponível nesta sessão. Use --sem-servico para instalar só os arquivos."
    fi
fi

# ---------------------------------------------------------------------------------------------
info "Publicando App e Worker ($AUTOFIPE_RID, Release)…"
STAGE="$(mktemp -d "${TMPDIR:-/tmp}/autofipe-install.XXXXXX")"
trap 'rm -rf "$STAGE"' EXIT

publicar() {
    local projeto="$1" destino="$2"
    dotnet publish "$RAIZ/$projeto/$projeto.csproj" \
        -c Release -r "$AUTOFIPE_RID" --self-contained true \
        -p:DebugType=None -p:DebugSymbols=false \
        -o "$destino" --nologo -v quiet \
        || erro "Falha ao publicar $projeto."
}
publicar AutoFipe.App "$STAGE/app"
publicar AutoFipe.Worker "$STAGE/worker"
ok "Publicação concluída."

# ---------------------------------------------------------------------------------------------
ESTAVA_RODANDO=0
if [[ $TEM_SYSTEMD -eq 1 ]] && systemctl --user is-active --quiet "$SERVICO"; then
    ESTAVA_RODANDO=1
    info "Parando o serviço para atualizar…"
    systemctl --user stop "$SERVICO"
fi

# Preserva a configuração própria do Worker entre atualizações.
if [[ -f "$PREFIX/worker/appsettings.Production.json" ]]; then
    cp "$PREFIX/worker/appsettings.Production.json" "$STAGE/worker/"
fi

info "Instalando em $PREFIX…"
mkdir -p "$PREFIX"
rm -rf "$PREFIX/app" "$PREFIX/worker"
mv "$STAGE/app" "$PREFIX/app"
mv "$STAGE/worker" "$PREFIX/worker"
chmod +x "$PREFIX/app/AutoFipe.App" "$PREFIX/worker/AutoFipe.Worker"
ok "Arquivos instalados."

# ---------------------------------------------------------------------------------------------
info "Criando atalho no menu e o comando 'autofipe'…"
mkdir -p "$(dirname "$ICON_FILE")" "$(dirname "$DESKTOP_FILE")" "$(dirname "$BIN_LINK")"
install -m 644 "$RAIZ/AutoFipe.App/Assets/autofipe.svg" "$ICON_FILE"

cat > "$DESKTOP_FILE" <<EOF
[Desktop Entry]
Type=Application
Version=1.0
Name=AutoFipe
GenericName=Cotações de veículos
Comment=Acompanhe a cotação FIPE dos seus veículos
Exec="$PREFIX/app/AutoFipe.App"
Path=$PREFIX/app
Icon=autofipe
Terminal=false
Categories=Office;Finance;
Keywords=fipe;carro;veículo;cotação;tabela;
EOF
chmod 644 "$DESKTOP_FILE"
ln -sfn "$PREFIX/app/AutoFipe.App" "$BIN_LINK"

command -v update-desktop-database >/dev/null && update-desktop-database -q "$(dirname "$DESKTOP_FILE")" || true
command -v gtk-update-icon-cache >/dev/null && gtk-update-icon-cache -q -t "$DADOS_XDG/icons/hicolor" 2>/dev/null || true
ok "Atalho criado (menu de aplicativos → AutoFipe)."
case ":$PATH:" in
    *":$HOME/.local/bin:"*) ;;
    *) aviso "~/.local/bin não está no PATH; o comando 'autofipe' só funcionará após um novo login." ;;
esac

# ---------------------------------------------------------------------------------------------
if [[ $SERVICO_ATIVO -eq 1 ]]; then
    info "Configurando o serviço $SERVICO (systemd de usuário)…"
    mkdir -p "$UNIT_DIR"
    cat > "$UNIT_FILE" <<EOF
[Unit]
Description=AutoFipe Worker - cotações FIPE mensais
Documentation=file://$RAIZ/README.md
Wants=network-online.target
After=network-online.target

[Service]
Type=notify
ExecStart="$PREFIX/worker/AutoFipe.Worker"
WorkingDirectory=$PREFIX/worker
Environment=DOTNET_ENVIRONMENT=Production
Restart=on-failure
RestartSec=60

[Install]
WantedBy=default.target
EOF
    systemctl --user daemon-reload
    systemctl --user enable --now "$SERVICO" >/dev/null 2>&1 \
        || erro "Não foi possível iniciar o serviço. Veja: journalctl --user -u $SERVICO"

    # Espera o Worker sinalizar que iniciou (Type=notify).
    for _ in $(seq 1 20); do
        systemctl --user is-active --quiet "$SERVICO" && break
        sleep 0.5
    done
    if systemctl --user is-active --quiet "$SERVICO"; then
        ok "Serviço $( [[ $ESTAVA_RODANDO -eq 1 ]] && echo reiniciado || echo ativo ) e habilitado no login."
    else
        erro "O serviço não ficou ativo. Veja: journalctl --user -u $SERVICO -e"
    fi

    if [[ $LINGER -eq 1 ]]; then
        if loginctl enable-linger "$USER" 2>/dev/null; then
            ok "Linger habilitado: o serviço sobe com a máquina, mesmo sem login."
        else
            aviso "Não foi possível habilitar o linger (talvez precise de: sudo loginctl enable-linger $USER)."
        fi
    fi
fi

# ---------------------------------------------------------------------------------------------
echo
info "AutoFipe instalado!"
echo "    App:       menu de aplicativos → AutoFipe   (ou: autofipe)"
echo "    Arquivos:  $PREFIX"
echo "    Dados:     $DADOS_XDG/AutoFipe/autofipe.db"
if [[ $SERVICO_ATIVO -eq 1 ]]; then
    echo "    Serviço:   systemctl --user status $SERVICO"
    echo "    Logs:      journalctl --user -u $SERVICO -f"
    [[ $LINGER -eq 1 ]] || echo "    Dica:      o serviço inicia no seu login; para subir com a máquina, rode de novo com --linger."
fi
