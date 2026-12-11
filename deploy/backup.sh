#!/usr/bin/env bash
# Backup do Atendente: o banco (pg_dump) e as chaves do Data Protection, que abrem os tokens
# das clínicas gravados no banco. Um sem o outro não serve.
#
# Roda no servidor, de qualquer pasta (o cron chama uma vez por dia):
#   bash /srv/atendente/deploy/backup.sh
# Configuração no deploy/.env: BACKUP_DIR, BACKUP_DIAS e, opcional, BACKUP_REMOTO (remote crypt do rclone).
set -euo pipefail

cd "$(dirname "$0")"

# Lê uma variável do ambiente ou, sem ela, do .env (só linhas simples CHAVE=valor).
config() {
    local valor="${!1:-}"
    if [[ -z "$valor" && -f .env ]]; then
        valor="$(grep -E "^$1=" .env | tail -n 1 | cut -d= -f2- || true)"
    fi
    printf '%s' "${valor:-$2}"
}

destino="$(config BACKUP_DIR /var/backups/atendente)"
dias="$(config BACKUP_DIAS 14)"
remoto="$(config BACKUP_REMOTO "")"
carimbo="$(date -u +%Y%m%dT%H%M%SZ)"
# O volume das chaves tem o nome do projeto do compose na frente (ex.: atendente_chaves).
volume_das_chaves="$(docker compose config --format json | grep -m1 -o '"name": *"[^"]*"' | sed 's/.*"\([^"]*\)"$/\1/')_chaves"

# Os arquivos têm dados de pacientes: só o dono lê.
umask 077
mkdir -p "$destino"

banco="$destino/banco-$carimbo.dump"
chaves="$destino/chaves-$carimbo.tar.gz"

echo "Backup do banco em $banco"
docker compose exec -T postgres sh -c 'pg_dump -U "$POSTGRES_USER" -d "$POSTGRES_DB" --format=custom' > "$banco.parcial"
# Confere que o arquivo abre antes de considerá-lo um backup.
docker compose exec -T postgres pg_restore --list < "$banco.parcial" > /dev/null
mv "$banco.parcial" "$banco"

echo "Backup das chaves em $chaves"
docker run --rm -v "$volume_das_chaves:/chaves:ro" postgres:18 tar -czf - -C /chaves . > "$chaves.parcial"
mv "$chaves.parcial" "$chaves"

if [[ -n "$remoto" ]]; then
    echo "Enviando para $remoto"
    rclone copy "$banco" "$remoto"
    rclone copy "$chaves" "$remoto"
fi

echo "Apagando backups locais com mais de $dias dias"
find "$destino" -maxdepth 1 -type f \( -name 'banco-*.dump' -o -name 'chaves-*.tar.gz' \) -mtime +"$dias" -delete

echo "Backup concluído: $carimbo"
