# Сервер ROSHIQ — api.roshiq.ru

Тот же `tools/ai-worker/worker.js`, что работает на Cloudflare, только на своём сервере (Selectel, Debian 13).

- `server.mjs` — HTTP-сервер на Node.js: запускает обработчик из `worker.mjs`, данные хранит в файле `/var/lib/roshiq/kv.json` (`kv.mjs` — замена Cloudflare KV).
- `/explain` (ИИ-разбор) пересылается в Cloudflare Worker `roshiq-ai`: нейросеть Workers AI есть только там.
- Конкурс, анонимный счётчик и статистика работают на сервере. OpenDota не блокирует его адрес, в отличие от общих адресов Cloudflare.
- Caddy принимает HTTPS на `api.roshiq.ru` и сам получает сертификат Let's Encrypt.
- Секреты (`CONTEST_KEY`, `STATS_KEY`) лежат на сервере в `/etc/roshiq.env`, в репозиторий не попадают.

Установка и обновление: `dist\server\deploy-server.cmd` (копирует файлы по SSH и запускает `setup.sh`). Ключ SSH — `%USERPROFILE%\.ssh\roshiq_vps`.

## Что сейчас работает на сервере (снято 16.12.2026)

Файлы в этой папке — точная копия того, что запущено на сервере.

| Файл | Где на сервере | Служба |
|---|---|---|
| `server.mjs`, `kv.mjs`, `worker.mjs`, `import.mjs` | `/opt/roshiq/` | `roshiq-api` (порт 8787, `api.roshiq.ru`) |
| `event.mjs` | `/opt/roshiq/` | `roshiq-event` (порт 8794, вход через Steam, `/event-api/*`) |
| `meta-update.py` | `/opt/roshiq/` | `roshiq-meta` → `/var/lib/roshiq-meta/meta.json` |
| `public/update.py`, `public/names.json` | `/opt/roshiq-public/` | `roshiq-public` → `/var/www/roshiq/site/pulse/` |
| `hero-pages.py` | `/opt/roshiq/` | `roshiq-heroes` (таймер, каждый день) → `/var/www/roshiq/heroes/` — страницы героев и их sitemap; блок «Что изменилось в патче» берёт официальный список Valve (`dota2.com/datafeed`, копии в `heroes/_data/`), винрейт по неделям копится в `heroes/_data/winrate.json` (начало — `hero-winrate-seed.json` рядом со скриптом) |
| `hero-winrate-seed.json` | `/opt/roshiq/` | винрейт героев по неделям с 25.11.2026 (из истории `hero_meta.txt`) |
| `matches-page.py` | `/opt/roshiq/` | `roshiq-matches` (таймер, каждые 5 минут) → `/var/www/roshiq/matches/` — «Матчи Dota 2» из бесплатного плана PandaScore; ключ — в `/etc/roshiq-matches.env` (`PANDASCORE_TOKEN=…`, права 600) |
| `*.service`, `*.timer` | `/etc/systemd/system/` | |
| `Caddyfile` | `/etc/caddy/Caddyfile` | заголовки безопасности, robots.txt, `/server` закрыт снаружи |

Сайт `roshiq.ru` (`/var/www/roshiq`) — это папка `docs/` репозитория. Папка `docs/site/pulse/` генерируется на сервере и в репозиторий не попадает.
Копия на GitHub Pages перенаправляет посетителей на `roshiq.ru`.

`setup.sh` / `deploy-server.cmd` ставят только `roshiq-api`; `event.mjs`, `meta-update.py` и `public/` копируются на сервер вручную.
