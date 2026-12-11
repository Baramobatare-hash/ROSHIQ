# Сервер ИИ-объяснения матча

`worker.js` — Cloudflare Worker `roshiq-ai` (адрес `https://roshiq-ai.baramobatare.workers.dev/explain`).

- Принимает POST от программы ROSHIQ (заголовок `X-Roshiq-Client: desktop/<версия>`) и от сайта (Origin `https://baramobatare-hash.github.io`).
- В запросе — ID матча и факты разбора, без ника и Steam ID.
- Сервер сам берёт полный матч из OpenDota и считает факты: линия до 10:00 и соперники, время мёртвым, участие в драках, кто бил и убивал, предметы.
- Нейросеть — Cloudflare Workers AI через привязку `AI` (Settings → Bindings → Workers AI, имя `AI`). Ключей нет.
- Ответ кэшируется на неделю по матчу, игроку, языку и версии инструкции (`PROMPT_VERSION`). При изменении инструкции поднимите версию.

Анонимный счётчик пользователей (0.42):
- `POST /ping` — программа раз в сутки присылает случайный номер установки, версию и язык. Хранится только хеш номера.
- `GET /stats` — сколько пользователей сегодня, вчера, за 7 и 30 дней, всего установок, версии и график по дням.
- Нужна KV-привязка: Cloudflare → Storage & Databases → KV → Create namespace `roshiq-stats`;
  затем Workers & Pages → roshiq-ai → Settings → Bindings → Add → KV namespace, имя переменной `STATS`.
- Чтобы цифры видели только вы: Settings → Variables and Secrets → секрет `STATS_KEY`; тогда `/stats?key=<секрет>`.

Как обновить: Cloudflare → Workers & Pages → roshiq-ai → Edit code → вставить `worker.js` → Deploy.
