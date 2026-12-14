# Сервер ROSHIQ — api.roshiq.ru

Тот же `tools/ai-worker/worker.js`, что работает на Cloudflare, только на своём сервере (Selectel, Debian 13).

- `server.mjs` — HTTP-сервер на Node.js: запускает обработчик из `worker.mjs`, данные хранит в файле `/var/lib/roshiq/kv.json` (`kv.mjs` — замена Cloudflare KV).
- `/explain` (ИИ-разбор) пересылается в Cloudflare Worker `roshiq-ai`: нейросеть Workers AI есть только там.
- Конкурс, анонимный счётчик и статистика работают на сервере. OpenDota не блокирует его адрес, в отличие от общих адресов Cloudflare.
- Caddy принимает HTTPS на `api.roshiq.ru` и сам получает сертификат Let's Encrypt.
- Секреты (`CONTEST_KEY`, `STATS_KEY`) лежат на сервере в `/etc/roshiq.env`, в репозиторий не попадают.

Установка и обновление: `dist\server\deploy-server.cmd` (копирует файлы по SSH и запускает `setup.sh`). Ключ SSH — `%USERPROFILE%\.ssh\roshiq_vps`.
