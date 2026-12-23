#!/usr/bin/env bash
# Backup criptografado da configuração do servidor (UniqueServer e sites relacionados).
# Ativação e restauração: docs/backup.md
set -euo pipefail
shopt -s nullglob
umask 077

# ROOT só é usado em teste, para apontar para uma árvore de arquivos falsa
ROOT="${ROOT:-}"
BACKUP_DIR="${BACKUP_DIR:-/var/backups/servidor}"
REMOTE="${REMOTE:-gdrive:Backups/servidor}"
RETENTION_COUNT="${RETENTION_COUNT:-8}"

# Caminhos relativos à raiz. O que não existir no servidor é apenas listado no log.
CAMINHOS=(
  etc/systemd/system
  etc/nginx
  etc/apache2
  etc/caddy
  etc/cloudflared
  etc/letsencrypt
  etc/ssl/private
  etc/postgresql
  etc/mysql
  etc/cron.d
  etc/crontab
  var/spool/cron
  etc/hosts
  etc/fstab
  etc/netplan
  etc/ufw
  etc/environment
  etc/apt/sources.list.d
  etc/gitea
  var/lib/gitea
  root/.config/rclone
  root/.pm2/dump.pm2
  root/.aspnet/DataProtection-Keys
)

# Sem este arquivo, o job não está rodando no servidor (ex.: runner dentro de um container)
OBRIGATORIO="etc/systemd/system/xpemuniqueserver.service"

if [ -z "${BACKUP_PASSPHRASE:-}" ]; then
  echo "ERRO: defina o secret BACKUP_PASSPHRASE no Gitea (ver docs/backup.md)"
  exit 1
fi

if [ ! -e "$ROOT/$OBRIGATORIO" ]; then
  echo "ERRO: $ROOT/$OBRIGATORIO não encontrado"
  exit 1
fi

trabalho=$(mktemp -d)
export GNUPGHOME="$trabalho/gnupg"
mkdir -m 700 "$GNUPGHOME"
limpar() {
  gpgconf --kill gpg-agent 2>/dev/null || true
  rm -rf "$trabalho"
}
trap limpar EXIT

lista="$trabalho/lista"
: > "$lista"

incluir() {
  if [ -e "$ROOT/$1" ]; then
    echo "$1" >> "$lista"
  else
    echo "não existe: /$1"
  fi
}

for caminho in "${CAMINHOS[@]}"; do
  incluir "$caminho"
done

for pasta in "$ROOT"/home/*/.aspnet/DataProtection-Keys "$ROOT"/home/*/.config/rclone; do
  incluir "${pasta#"$ROOT"/}"
done

# Configuração de produção dos sites: os deploys não a trazem do Git
if [ -d "$ROOT/var/www" ]; then
  find "$ROOT/var/www" -maxdepth 4 -name node_modules -prune -o -type f \
    \( -name 'appsettings*.json' -o -name '.env' -o -name '.env.*' -o -name 'ecosystem.config.*' \) -print \
    > "$trabalho/apps"

  while IFS= read -r arquivo; do
    incluir "${arquivo#"$ROOT"/}"
  done < "$trabalho/apps"

  echo "Arquivos de configuração em /var/www: $(wc -l < "$trabalho/apps")"
fi

# Arquivos de ambiente apontados pelas units (EnvironmentFile=)
for unit in "$ROOT"/etc/systemd/system/*.service; do
  [ -f "$unit" ] || continue

  while IFS= read -r arquivo; do
    arquivo="${arquivo#-}"
    arquivo="${arquivo%\"}"
    arquivo="${arquivo#\"}"
    incluir "${arquivo#/}"
  done < <(sed -n 's/^[[:space:]]*EnvironmentFile=//p' "$unit" | tr -d '\r')
done

sort -u -o "$lista" "$lista"

# Inventário para remontar o servidor: pacotes, serviços e runtimes
inventario="$trabalho/inventario"
mkdir "$inventario"
anotar() {
  local nome="$1"
  shift
  "$@" > "$inventario/$nome.txt" 2>&1 || true
}

anotar sistema cat /etc/os-release
anotar pacotes apt-mark showmanual
anotar servicos systemctl list-unit-files --state=enabled
anotar crontab crontab -l
anotar dotnet dotnet --list-runtimes
anotar node bash -c 'node -v; ls /root/.nvm/versions/node'
anotar containers docker ps -a
anotar firewall ufw status verbose

mkdir -p "$BACKUP_DIR"
arquivo="$BACKUP_DIR/servidor_$(date +%Y-%m-%d_%H-%M-%S).tar.gz.gpg"

# Nada é gravado em disco sem criptografia: o tar vai direto para o gpg
set +e
tar -czf - \
  --exclude='var/lib/gitea/log' \
  --exclude='var/lib/gitea/data/indexers' \
  --exclude='var/lib/gitea/data/sessions' \
  --exclude='var/lib/gitea/data/queues' \
  --exclude='var/lib/gitea/data/tmp' \
  --exclude='var/lib/gitea/data/actions_log' \
  --exclude='var/lib/gitea/data/actions_artifacts' \
  -C "${ROOT:-/}" -T "$lista" \
  -C "$trabalho" inventario \
  | gpg --batch --pinentry-mode loopback --passphrase-fd 3 --no-symkey-cache \
      --symmetric --cipher-algo AES256 -o "$arquivo.parcial" 3<<< "$BACKUP_PASSPHRASE"
status=("${PIPESTATUS[@]}")
set -e

# tar retorna 1 quando um arquivo muda durante a leitura; 2 ou mais é falha
if [ "${status[0]}" -gt 1 ] || [ "${status[1]}" -ne 0 ]; then
  rm -f "$arquivo.parcial"
  echo "ERRO: falha no backup (tar=${status[0]} gpg=${status[1]})"
  exit 1
fi

# Confere que o arquivo abre com a senha e que o conteúdo é legível
gpg --batch --quiet --pinentry-mode loopback --passphrase-fd 3 --no-symkey-cache \
  --decrypt "$arquivo.parcial" 3<<< "$BACKUP_PASSPHRASE" | tar -tzf - > "$trabalho/conteudo"

mv "$arquivo.parcial" "$arquivo"
echo "Backup criado: $arquivo ($(du -h "$arquivo" | cut -f1), $(wc -l < "$trabalho/conteudo") itens)"

rclone copy "$arquivo" "$REMOTE/"
echo "Backup enviado para $REMOTE"

# Limpa só as cópias locais; as do Drive são mantidas, como no backup do banco
ls -t "$BACKUP_DIR"/servidor_*.tar.gz.gpg \
  | tail -n +$((RETENTION_COUNT + 1)) \
  | xargs -r rm --
