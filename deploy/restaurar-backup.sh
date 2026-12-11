#!/usr/bin/env bash
# Restaura um backup feito pelo deploy/backup.sh: o banco e, se informado, as chaves do Data Protection.
# APAGA o que está no banco agora e põe o conteúdo do backup no lugar.
#
#   bash deploy/restaurar-backup.sh /var/backups/atendente/banco-20261211T033000Z.dump \
#                                   /var/backups/atendente/chaves-20261211T033000Z.tar.gz
set -euo pipefail

if [[ $# -lt 1 || $# -gt 2 ]]; then
    echo "Uso: $0 <banco-*.dump> [chaves-*.tar.gz]" >&2
    exit 2
fi

banco="$(cd "$(dirname "$1")" && pwd)/$(basename "$1")"
chaves=""
if [[ $# -eq 2 ]]; then
    chaves="$(cd "$(dirname "$2")" && pwd)/$(basename "$2")"
fi

cd "$(dirname "$0")"
volume_das_chaves="$(docker compose config --format json | grep -m1 -o '"name": *"[^"]*"' | sed 's/.*"\([^"]*\)"$/\1/')_chaves"

if [[ "${CONFIRMAR:-}" != "sim" ]]; then
    read -r -p "Isto apaga o banco atual e restaura $(basename "$banco"). Digite 'sim' para continuar: " resposta
    [[ "$resposta" == "sim" ]] || { echo "Cancelado."; exit 1; }
fi

echo "Parando a Api (o banco continua de pé)"
docker compose stop api

echo "Restaurando o banco"
docker compose exec -T postgres sh -c \
    'pg_restore -U "$POSTGRES_USER" -d "$POSTGRES_DB" --clean --if-exists --no-owner --exit-on-error' < "$banco"

if [[ -n "$chaves" ]]; then
    echo "Restaurando as chaves do Data Protection"
    docker run --rm -i -v "$volume_das_chaves:/chaves" postgres:18 \
        sh -c 'rm -rf /chaves/* && tar -xzf - -C /chaves && chown -R 1654:1654 /chaves' < "$chaves"
fi

echo "Subindo a Api de novo (as migrations rodam antes)"
docker compose up -d api

echo "Restauração concluída"
