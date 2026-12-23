#!/usr/bin/env bash
# Backup criptografado do banco MySQL do XpemMercurio.
# Ativação e restauração: docs/backup.md
set -euo pipefail
umask 077

BACKUP_DIR="${BACKUP_DIR:-/var/backups/mysql}"
REMOTE="${REMOTE:-gdrive:Backups/mysql}"
RETENTION_COUNT="${RETENTION_COUNT:-30}"
MYSQL_DATABASE="${MYSQL_DATABASE:-XpemMercurio}"
MYSQL_PORT="${MYSQL_PORT:-3306}"

for variavel in BACKUP_PASSPHRASE MYSQL_HOST MYSQL_USER MYSQL_PASS; do
  if [ -z "${!variavel:-}" ]; then
    echo "ERRO: $variavel está vazia; confira os secrets no Gitea (ver docs/backup.md)"
    exit 1
  fi
done

if ! command -v mysqldump > /dev/null; then
  echo "ERRO: mysqldump não instalado (apt install default-mysql-client)"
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

# A conexão pode passar pela internet: exige TLS. A opção muda entre os clientes MySQL e MariaDB
if mysqldump --version | grep -qi mariadb; then
  tls="ssl"
else
  tls="ssl-mode=REQUIRED"
fi

# A senha vai num arquivo temporário, para não aparecer na lista de processos
escapar() {
  local valor="${1//\\/\\\\}"
  printf '%s' "${valor//\"/\\\"}"
}
cnf="$trabalho/cliente.cnf"
{
  echo "[client]"
  echo "host=\"$(escapar "$MYSQL_HOST")\""
  echo "port=$MYSQL_PORT"
  echo "user=\"$(escapar "$MYSQL_USER")\""
  echo "password=\"$(escapar "$MYSQL_PASS")\""
  echo "$tls"
} > "$cnf"

mkdir -p "$BACKUP_DIR"
arquivo="$BACKUP_DIR/${MYSQL_DATABASE}_$(date +%Y-%m-%d_%H-%M-%S).sql.gz.gpg"
trap 'rm -f "$arquivo.parcial"; limpar' EXIT

# --single-transaction: cópia consistente sem travar as tabelas
mysqldump --defaults-extra-file="$cnf" \
  --single-transaction --routines --triggers --events --hex-blob --no-tablespaces \
  --databases "$MYSQL_DATABASE" \
  | gzip \
  | gpg --batch --pinentry-mode loopback --passphrase-fd 3 --no-symkey-cache \
      --symmetric --cipher-algo AES256 -o "$arquivo.parcial" 3<<< "$BACKUP_PASSPHRASE"

# Confere que o arquivo abre com a senha e que o dump chegou até o fim
final=$(gpg --batch --quiet --pinentry-mode loopback --passphrase-fd 3 --no-symkey-cache \
  --decrypt "$arquivo.parcial" 3<<< "$BACKUP_PASSPHRASE" | gunzip | tail -n 5)

if [[ "$final" != *"Dump completed"* ]]; then
  echo "ERRO: dump incompleto"
  exit 1
fi

mv "$arquivo.parcial" "$arquivo"
echo "Backup criado: $arquivo ($(du -h "$arquivo" | cut -f1))"

rclone copy "$arquivo" "$REMOTE/"
echo "Backup enviado para $REMOTE"

# Limpa só as cópias locais; as do Drive são mantidas, como nos outros backups
ls -t "$BACKUP_DIR/${MYSQL_DATABASE}"_*.sql.gz.gpg \
  | tail -n +$((RETENTION_COUNT + 1)) \
  | xargs -r rm --
