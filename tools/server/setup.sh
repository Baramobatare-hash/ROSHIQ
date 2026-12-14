#!/bin/bash
# Первичная установка и обновление сервера ROSHIQ. Запускается от root из /tmp/roshiq.
set -euo pipefail
SRC=/tmp/roshiq
echo "== $(date -Is) setup on $(hostname) =="
export DEBIAN_FRONTEND=noninteractive
if ! command -v node >/dev/null || ! command -v caddy >/dev/null; then
  apt-get update -q
  apt-get install -y -q nodejs caddy curl ca-certificates unattended-upgrades ufw
fi
# снаружи открыты только SSH и веб
ufw allow 22/tcp >/dev/null; ufw allow 80/tcp >/dev/null; ufw allow 443/tcp >/dev/null
ufw --force enable >/dev/null; ufw status | head -8
node --version; caddy version | head -1
# своп 512 МБ: на сервере всего 512 МБ памяти
if ! swapon --show | grep -q /swapfile; then
  fallocate -l 512M /swapfile && chmod 600 /swapfile && mkswap /swapfile && swapon /swapfile
  grep -q /swapfile /etc/fstab || echo '/swapfile none swap sw 0 0' >> /etc/fstab
fi
id roshiq >/dev/null 2>&1 || useradd --system --home /opt/roshiq --shell /usr/sbin/nologin roshiq
mkdir -p /opt/roshiq /var/lib/roshiq /var/log/caddy
install -m 644 $SRC/server.mjs $SRC/kv.mjs $SRC/worker.mjs /opt/roshiq/
[ -f $SRC/import.mjs ] && install -m 644 $SRC/import.mjs /opt/roshiq/
chown -R roshiq:roshiq /var/lib/roshiq
if [ -f $SRC/roshiq.env ]; then install -m 600 -o root -g root $SRC/roshiq.env /etc/roshiq.env; rm -f $SRC/roshiq.env; fi
[ -f /etc/roshiq.env ] || { echo "PORT=8787" > /etc/roshiq.env; chmod 600 /etc/roshiq.env; }
# перенос данных из Cloudflare KV (один раз)
if [ -f $SRC/kv-export.json ]; then
  systemctl stop roshiq-api 2>/dev/null || true
  sudo -u roshiq KV_PATH=/var/lib/roshiq/kv.json node /opt/roshiq/import.mjs $SRC/kv-export.json
  rm -f $SRC/kv-export.json
fi
install -m 644 $SRC/roshiq-api.service /etc/systemd/system/roshiq-api.service
install -m 644 $SRC/Caddyfile /etc/caddy/Caddyfile
chown -R caddy:caddy /var/log/caddy 2>/dev/null || true
systemctl daemon-reload
systemctl enable --now roshiq-api
systemctl restart roshiq-api
caddy validate --config /etc/caddy/Caddyfile --adapter caddyfile
systemctl enable caddy; systemctl reload caddy || systemctl restart caddy
sleep 2
echo "-- local check:"; curl -s http://127.0.0.1:8787/server; echo
curl -s http://127.0.0.1:8787/contest | head -c 300; echo
systemctl --no-pager -l status roshiq-api | head -12
echo "== done =="
