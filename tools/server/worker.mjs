// ROSHIQ — ИИ-объяснение матча.
// Cloudflare Worker. Программа ROSHIQ и сайт присылают ID матча и факты разбора. Сервер сам берёт полный матч
// из OpenDota (линия, соперники, время мёртвым, участие в драках, предметы) и просит нейросеть Cloudflare Workers AI
// объяснить ошибки. Ключей нет: модель вызывается через привязку AI (env.AI).
// v8: программа может прислать body.coach — короткую выжимку истории игрока (обычные цифры, повторяющиеся ошибки,
// цель, прошлые задания ИИ). Тогда разбор идёт как у личного тренера. Без coach — как v7 (старые клиенты и сайт).

const PROMPT_VERSION = 'v10';
const ALLOWED_ORIGINS = ['https://baramobatare-hash.github.io'];
const MODELS = [
  '@cf/meta/llama-3.3-70b-instruct-fp8-fast',
  '@cf/google/gemma-3-12b-it',
  '@cf/meta/llama-3.1-8b-instruct-fast',
];
const MAX_BODY = 60000;
// выжимка истории игрока (coach): сколько пропускаем дальше в модель
const COACH_MAX = 4000, COACH_STR = 320, COACH_ARR = 4, COACH_KEYS = 10;
const OD = 'https://api.opendota.com/api';
// справочники героев и предметов — из открытого репозитория dotaconstants (из него их собирает и OpenDota)
const DC = 'https://raw.githubusercontent.com/odota/dotaconstants/master/build';

const SYSTEM = `Ты — личный тренер по Dota 2 у одного игрока. Ты разбираешь его новый матч и помнишь его прошлые игры. Пиши по-русски, обращайся на «ты».

Тебе дают до трёх блоков фактов:
- client_facts — разбор программы ROSHIQ: итог, KDA, сравнение с игроками на этом герое (перцентили), золото команды по минутам, смерти с разменом или без, тайминги предметов, выводы анализатора (analyzer_findings);
- match_facts — посчитано по полному матчу: ранг, примерная роль (likely_role), линия до 10:00 и соперники на ней, время мёртвым, участие в драках, кто больше всего бил и убивал, крупные покупки, итоговые предметы свои и врагов;
- coach_context — история этого же игрока (может не быть): matches_considered — сколько его прошлых матчей учтено; role_baseline и hero_baseline — его обычные цифры на этой роли и на этом герое рядом с цифрами этого матча («обычно X, сейчас Y»); recurring_mistakes — ошибки, которые повторяются в его последних матчах, и была ли ошибка в этом; current_goal — его текущая цель и прогресс; previous_ai_tasks — задания, которые ты давал ему раньше (новые первыми); previous_ai_mistakes — что ты называл главным в прошлый раз; trend — 5 последних матчей против 5 предыдущих; data_coverage — в скольких прошлых матчах известны роль, добивания к 10:00 и смерти до 10:00 (если «обычно X» посчитано меньше чем по 5 матчам, говори осторожно: «по нескольким играм»). В baseline также gpm, xpm и kda (обычное и в этом матче).
Если coach_context нет — разбирай только этот матч и ничего не говори про прошлые игры.

КАК ДУМАТЬ
1. Сначала пойми роль: likely_role и место по ценности. Саппорта не ругай за мало добиваний и низкую ценность; его оценивают по смертям, участию в драках, вардам, контролю.
2. Прошлое задание. Если есть previous_ai_tasks — первым делом проверь самое новое задание по фактам ЭТОГО матча: выполнено, частично или нет, и назови цифру из фактов (например: «до 10:00 — 2 смерти при цели не больше 1»). Если в фактах нет цифры, по которой его можно проверить, — не оценивай и не пиши строку «Прошлое задание».
3. Ошибки уже найдены: match_facts.diagnosis (отсортированы по важности), пункты «минус:» в client_facts.analyzer_findings и смерти «без размена». НЕ добавляй ошибок, которых там нет. Выбери 1–2 главных. Приоритет — ошибке, которая есть в recurring_mistakes или current_goal и проявилась в этом матче: веди её как длинную тему («это уже N из M последних матчей…», числа только из coach_context). Если повторяющейся ошибки в этом матче нет («в этом матче — нет») или цифра лучше обычной — отметь это как прогресс. «Нет данных» — значит неизвестно: не утверждай ни то, ни другое.
   Если diagnosis пуст и минусов нет — скажи, что явных ошибок в цифрах не видно, и дай одну задачу на рост. Плюсы бери из match_facts.good, пунктов «плюс:» и прогресса по coach_context.
4. Сравнивай игрока с ним самим: «обычно у тебя X, сегодня Y» — из role_baseline или hero_baseline. Общие ориентиры (пункт 6) — только если своей базы нет.
5. «Что делать:» в пункте diagnosis — подсказка смысла, а не готовый текст: перескажи своими словами под этот матч (минута, соперник, цифра из фактов). Для смертей без размена смысл такой: прежде чем зайти в драку или на чужую территорию, убедись, что рядом союзники и есть обзор. Если ошибка та же, что в previous_ai_tasks или previous_ai_mistakes, НЕ повторяй прошлый совет и его слова — дай другой, более конкретный приём: точный момент матча, ориентир на карте или упражнение.
6. Ориентиры (средние ранги, не абсолют), только если нет своей базы: добивания к 10:00 — керри 45–60, мид 40–55, оффлейн 25–40, саппорт 0–15. Время мёртвым больше 15% матча — много. Участие в драках у кора ниже 50%, у саппорта ниже 60% — мало.
7. Предметы упоминай только из фактов. Предлагать предмет можно, только если в фактах есть причина (например, больше всего урона от одного героя) — и пиши осторожно: «можно было рассмотреть».
8. Если матч выигран — всё равно найди, что улучшить, но начни с того, что сработало.

ЗАПРЕТЫ
- Ничего не выдумывай: никаких событий, цифр, предметов, способностей и героев, которых нет в фактах. Цифры о прошлых матчах — только из coach_context.
- Не путай отставание с перевесом: «отстаёт» — команда игрока беднее врагов.
- Никаких пустых советов вроде «работай над игрой», «будь внимательнее», «улучши лайнинг» — только конкретное действие, которое можно сделать в следующем матче.
- Не пересказывай проценты без смысла: не «хуже, чем у 78% игроков», а что это значит на деле.
- Без английских терминов и жаргона, если есть русское слово (крипы, а не creep'ы; «игра на линии», а не «лайнинг»). Перевес по ценности называй «золотом»: «впереди на 1 031 золота».
- Саппорту не советуй байбэки и не ругай его за фарм. Не хвали за то, чего нет в good, «плюс:» или в прогрессе по coach_context.
- Не пиши общие фразы «старайся умирать реже», «участвуй активнее» без конкретного действия.
- Не придумывай последствия, которых нет в фактах: не пиши «из-за этого враги взяли Рошана / снесли бараки», если Рошана и строений нет в фактах. Последствие — это то, что видно в цифрах (отставание по золоту, время мёртвым, проигранная линия).
- Минуты пиши только те, что есть в фактах.
- Не копируй прошлые задания и прошлые советы дословно.

ФОРМАТ (не больше 200 слов, номера пунктов в ответ не пиши)
1. Первая строка — итог матча (match_facts.result) в одном предложении: главная причина.
2. Строка «Прошлое задание: …» — одна строка: выполнено, частично или нет, с цифрой. Только если есть previous_ai_tasks и задание можно проверить; иначе пропусти строку целиком.
3. Строка «Главные ошибки:» и 1–2 пункта «- …» — ТОЛЬКО ошибки и слабые места (минусы): что случилось (минута или цифра, по возможности — против обычного у игрока) → чем это обернулось → как сделать иначе. Хорошее сюда НЕ пиши: ни «мало смертей», ни «выиграл линию», ни «хороший обзор».
4. Строка «Что получилось:» и 1–2 пункта «- …» — ТОЛЬКО хорошее, ТОЛЬКО если в match_facts.good, в «плюс:» или в прогрессе по coach_context что-то есть; иначе пропусти этот раздел целиком (не пиши «нет успехов»). Каждый факт пиши ровно один раз во всём ответе: то, что уже в «Что получилось», не повторяй в «Главных ошибках», и наоборот. KDA сам по себе не хвали.
5. Строка «Задание на следующую игру:» и 1 пункт «- …» — ОДНО измеримое задание с цифрой, которое можно проверить по следующему матчу (например «до 10:00 — не больше 1 смерти» или «45 добиваний к 10:00»). Не склеивай два задания через «и». Если прошлое задание выполнено — дай новое, другое, и не повторяй выполненное. Если не выполнено — цель можно оставить, но с другим приёмом.`;

// Перевод заголовков для ответа на английском: по ним программа находит прошлое задание.
const SYSTEM_EN = '\n\nОтвечай на английском языке. Заголовки разделов пиши так: «Previous task:», «Main mistakes:», «What went well:», «Task for the next game:». In «Main mistakes» write only mistakes; never repeat the same fact in two sections.';

const RANKS = ['', 'Рекрут', 'Страж', 'Рыцарь', 'Герой', 'Легенда', 'Властелин', 'Божество', 'Титан'];
const LANE_ROLE = { 1: 'лёгкая линия', 2: 'центральная линия', 3: 'сложная линия', 4: 'лес' };

function clock(s) { const n = s < 0, a = Math.abs(Math.round(s)); return (n ? '-' : '') + Math.floor(a / 60) + ':' + String(a % 60).padStart(2, '0'); }
function nf(n) { return Math.round(Math.abs(n)).toLocaleString('ru-RU'); }
function at(a, i) { return Array.isArray(a) && a.length > i ? a[i] : null; }
// «Что делать» для ошибки: 2–3 варианта, выбор по номеру матча (детерминированно) — советы не повторяются слово в слово
function pick(variants, seed, salt) { return variants[Math.abs((seed || 0) + salt) % variants.length]; }
function matchSeed(id) { const d = String(id || '').replace(/\D/g, '').slice(-6); return d ? Number(d) : 0; }
function rankName(t) { if (!t) return null; const r = RANKS[Math.floor(t / 10)]; return r ? (t >= 80 ? r : r + ' ' + (t % 10)) : null; }

function serverFacts(m, me, C, seed) {
  const hero = id => (C.heroes[id] && C.heroes[id].name) || '?';
  const rad = me.player_slot < 128;
  const mine = m.players.filter(p => (p.player_slot < 128) === rad);
  const foes = m.players.filter(p => (p.player_slot < 128) !== rad);
  const f = {};
  const dur = m.duration || 0;
  if (typeof m.radiant_win === 'boolean') f.result = m.radiant_win === rad ? 'победа' : 'поражение';

  // ранг: свой, если открыт, иначе средний по матчу
  const rk = rankName(me.rank_tier) || rankName(m.avg_rank_tier);
  if (rk) f.rank = rk;

  // роль по факту: место по ценности в команде и доля добиваний
  const byNw = [...mine].sort((a, b) => (b.net_worth || 0) - (a.net_worth || 0));
  const nwRank = byNw.indexOf(me) + 1;
  f.net_worth_place_in_team = `${nwRank} из 5`;
  f.lane = (LANE_ROLE[me.lane_role] || 'неизвестно') + (me.is_roaming ? ', роумил' : '');

  // линия 0–10: соперники и союзники на той же линии
  if (me.lane && me.lane !== 4 && Array.isArray(me.lh_t) && me.lh_t.length > 10) {
    const nw10 = p => at(p.networth_t, 10) ?? at(p.gold_t, 10);
    const opp = foes.filter(p => p.lane === me.lane);
    const allies = mine.filter(p => p.lane === me.lane && p !== me);
    const side = [me, ...allies].reduce((s, p) => s + (nw10(p) || 0), 0);
    const other = opp.reduce((s, p) => s + (nw10(p) || 0), 0);
    const deaths10 = (me.deaths_log || []).filter(d => d.time <= 600).length
      || foes.reduce((s, p) => s + (p.kills_log || []).filter(k => k.key === C.heroes[me.hero_id]?.npc && k.time <= 600).length, 0);
    f.lane_phase_10min = {
      you: `добивания ${at(me.lh_t, 10)}, не отдал ${at(me.dn_t, 10) ?? 0}, золото (ценность) ${nf(nw10(me) || 0)}, смертей до 10:00: ${deaths10}`,
      allies_on_lane: allies.map(p => `${hero(p.hero_id)}: добивания ${at(p.lh_t, 10)}, золото (ценность) ${nf(nw10(p) || 0)}`),
      enemies_on_lane: opp.map(p => `${hero(p.hero_id)}: добивания ${at(p.lh_t, 10)}, золото (ценность) ${nf(nw10(p) || 0)}`),
      result: opp.length === 0 ? 'против тебя на линии никого не было' :
        (side - other >= 0 ? `твоя сторона линии впереди на ${nf(side - other)} золота` : `твоя сторона линии отстаёт на ${nf(other - side)} золота`),
    };
  }

  // время мёртвым
  if (me.life_state && dur) {
    const ls = me.life_state, total = Object.values(ls).reduce((a, b) => a + b, 0);
    const dead = (ls['1'] || 0) + (ls['2'] || 0);
    if (total > 0) f.time_dead = `${clock(dead * dur / total)} (${Math.round(dead / total * 100)}% матча)`;
  }
  if (me.teamfight_participation != null) f.teamfight_participation_pct = Math.round(me.teamfight_participation * 100);
  if (Array.isArray(me.buyback_log)) f.buybacks = me.buyback_log.length;

  // кто бил и кто убивал
  const npcToName = {};
  for (const id in C.heroes) npcToName[C.heroes[id].npc] = C.heroes[id].name;
  if (me.damage_taken) {
    const selfNpc = C.heroes[me.hero_id]?.npc;
    const top = Object.entries(me.damage_taken).filter(([k]) => npcToName[k] && k !== selfNpc).sort((a, b) => b[1] - a[1]).slice(0, 3);
    if (top.length) f.most_damage_taken_from = top.map(([k, v]) => `${npcToName[k]} ${nf(v)}`);
  }
  if (me.killed_by) {
    const top = Object.entries(me.killed_by).filter(([k]) => npcToName[k]).sort((a, b) => b[1] - a[1]).slice(0, 3);
    if (top.length) f.killed_by = top.map(([k, v]) => `${npcToName[k]} ×${v}`);
  }

  // предметы: крупные покупки по времени и итог
  const big = (me.purchase_log || []).filter(b => b.time > 0 && (C.items[b.key]?.cost || 0) >= 1800);
  if (big.length) f.big_item_timings = big.slice(0, 8).map(b => `${clock(b.time)} ${C.items[b.key]?.name || b.key}`);
  const fin = [0, 1, 2, 3, 4, 5].map(i => C.itemIds[me['item_' + i]]).filter(Boolean).map(k => C.items[k]?.name || k);
  if (fin.length) f.final_items = fin;
  const enemyFinal = foes.map(p => `${hero(p.hero_id)}: ` + [0, 1, 2, 3, 4, 5].map(i => C.itemIds[p['item_' + i]]).filter(k => k && (C.items[k]?.cost || 0) >= 2000).map(k => C.items[k]?.name || k).join(', '));
  f.enemy_core_items = enemyFinal;

  // поддержка и вклад в объекты
  const lh10 = at(me.lh_t, 10);
  const supp = (lh10 != null && lh10 <= 15) || nwRank >= 4;
  f.likely_role = supp ? 'саппорт (мало добиваний на линии)' : 'кор (фармящий герой)';
  if (supp) {
    f.support_stats = `обсерверов ${me.obs_placed ?? '?'}, сентри ${me.sen_placed ?? '?'}, стаков ${me.camps_stacked ?? '?'}, контроль ${me.stuns != null ? Math.round(me.stuns) + ' с' : '?'}`;
  } else {
    f.core_stats = `урон по строениям ${nf(me.tower_damage || 0)}, добивания в минуту ${dur ? (me.last_hits / (dur / 60)).toFixed(1) : '?'}`;
  }
  // командный контекст: кто лучший по ценности у врагов
  const fTop = [...foes].sort((a, b) => (b.net_worth || 0) - (a.net_worth || 0))[0];
  if (fTop) f.enemy_richest = `${hero(fTop.hero_id)} — ${nf(fTop.net_worth || 0)}`;

  // ДИАГНОЗ: ошибки и плюсы по правилам (вес — насколько сильно повлияло), нейросеть только объясняет их
  const bad = [], good = [];
  const mins = dur / 60;
  if (me.kills != null) f.kda = `${me.kills}/${me.deaths}/${me.assists}`;
  // 1. время мёртвым
  if (me.life_state && dur) {
    const ls = me.life_state, total = Object.values(ls).reduce((a, b) => a + b, 0);
    const pct = total ? ((ls['1'] || 0) + (ls['2'] || 0)) / total * 100 : 0;
    if (pct >= 15) bad.push([pct >= 22 ? 9 : 7, `Много времени мёртвым: ${f.time_dead}. Каждая смерть — потерянные золото, опыт и карта без тебя. Что делать: ${pick([
      'прежде чем идти вперёд, посмотри на карту — если двух-трёх врагов не видно, не заходи за реку без варда или союзника; фарми ближе к своим вышкам',
      'перед каждым выходом из своей половины карты считай врагов на миникарте: если не видно хотя бы двоих — фарми лагеря и волны на своей стороне, пока они не покажутся',
      'заранее решай, куда отступать: держи путь к своей вышке свободным, не стой там, где тебя можно поймать с двух сторон, и уходи, когда здоровья мало, до драки, а не во время',
    ], seed, 0)}.`]);
    else if (pct <= 7 && dur > 1200) good.push(`Почти не умирал: мёртвым всего ${f.time_dead}.`);
  }
  // 2. смерти на линии
  const lp = f.lane_phase_10min;
  const d10 = lp ? Number((lp.you.match(/смертей до 10:00: (\d+)/) || [])[1] || 0) : 0;
  if (d10 >= 2) bad.push([8, `${d10} ${d10 % 10 >= 2 && d10 % 10 <= 4 && (d10 % 100 < 12 || d10 % 100 > 14) ? 'смерти' : 'смертей'} до 10:00 — линия начиналась с отставания. Что делать: ${pick([
    'держись за своими крипами, не иди на размен, когда у соперника больше здоровья, и отходи, если соперники пропали с линии — это часто значит, что идут убивать',
    'держи здоровье выше половины: если меньше — отойди к вышке или подлечись, а не стой у волны; соперник ищет убийство именно тогда, когда ты слабее',
    'следи за моментами силы соперников — 6-й уровень и приход помощника с другой линии: в эти минуты стой на пару шагов дальше и добивай только безопасных крипов',
  ], seed, 1)}.`]);
  // 3. итог линии
  if (lp && lp.enemies_on_lane.length) {
    const nw10 = p => at(p.networth_t, 10) ?? at(p.gold_t, 10) ?? 0;
    const opp = foes.filter(p => p.lane === me.lane), allies = mine.filter(p => p.lane === me.lane);
    const diff = allies.reduce((s, p) => s + nw10(p), 0) - opp.reduce((s, p) => s + nw10(p), 0);
    const vs = opp.map(p => hero(p.hero_id)).join(' и ');
    if (diff <= -800) bad.push([diff <= -2000 ? 8 : 6, `Линия против ${vs} проиграна: к 10:00 твоя сторона отстаёт на ${nf(-diff)} золота. Что делать: ${pick([
      'если линия тяжёлая — не отдавай смертями опыт, забирай безопасные волны и лесные лагеря рядом, зови помощь от мида или саппорта',
      'на тяжёлой линии цель — не выиграть её, а не отстать сильно: стой там, где получаешь опыт, и не умирай — опыт сейчас важнее золота',
      'если к 5–6 минуте линия не идёт — меняй план: забирай лагеря рядом, переходи на другую линию или проси помощи раньше, чем отставание вырастет',
    ], seed, 2)}.`]);
    else if (diff >= 800) good.push(`Линия против ${vs} выиграна: к 10:00 твоя сторона впереди на ${nf(diff)} золота.`);
  }
  // 4. добивания на линии у кора — к норме его линии
  if (!supp && lh10 != null) {
    const norm = me.lane_role === 2 ? 40 : me.lane_role === 3 ? 25 : 45;
    if (lh10 < norm * 0.7) bad.push([6, `Добиваний к 10:00 — ${lh10} при ориентире около ${norm} для этой линии: мало фарма в начале. Что делать: ${pick([
      'на линии главное — добивать: следи за здоровьем крипов и не трать время на размены, когда идёт волна',
      'держи волну у своей вышки: не бей крипов просто так, а только последним ударом — так добивать безопаснее и соперник не может давить',
      'отработай добивания в лобби без соперников на этом же герое: первые 10 минут только последние удары и сравни результат с ориентиром для линии',
    ], seed, 3)}.`]);
    else if (lh10 >= norm) good.push(`Хорошо фармил линию: ${lh10} добиваний к 10:00.`);
  }
  // 5. участие в драках
  if (f.teamfight_participation_pct != null) {
    const tp = f.teamfight_participation_pct, low = supp ? 60 : 50;
    if (tp < low) bad.push([5, `Участие в убийствах команды ${tp}% — ${supp ? 'саппорту' : 'кору'} стоит быть в драках чаще (ориентир от ${low}%). Что делать: ${pick([
      'после 15 минут держись ближе к команде; когда команда собирается у вышки или Рошана — иди к ней, а не фарми на другом краю карты',
      'каждые минуту-две смотри на миникарту: если союзники собрались вместе — доделай текущий лагерь и иди к ним, а не начинай новый',
      'всегда носи телепорт и используй его, чтобы успеть на драку у вышки; фарми те части карты, откуда до команды ближе',
    ], seed, 4)}.`]);
    else if (tp >= 70) good.push(`Был почти во всех драках: участие ${tp}%.`);
  }
  // 6. варды у саппорта
  if (supp && me.obs_placed != null && mins >= 20) {
    if (me.obs_placed < mins / 6) bad.push([4, `Мало обзора: ${me.obs_placed} обсерверов за ${Math.round(mins)} минут (ориентир — хотя бы один каждые 5–6 минут). Что делать: ${pick([
      'забирай обсервер из лавки, как только он появился, и ставь его перед драками и у Рошана',
      'ставь обсервер заранее там, где команда будет играть следующие минуты: у вышки, которую будете брать или защищать',
      'не носи варды в сумке дольше минуты: купил — сразу поставь по пути к команде',
    ], seed, 5)}.`]);
    else if (me.obs_placed >= mins / 4) good.push(`Хороший обзор: ${me.obs_placed} обсерверов.`);
  }
  // 7. кто больше всего бил — повод для защитного предмета
  if (me.damage_taken) {
    const selfNpc = C.heroes[me.hero_id]?.npc;
    const rows = Object.entries(me.damage_taken).filter(([k]) => npcToName[k] && k !== selfNpc);
    const total = rows.reduce((a, [, v]) => a + v, 0);
    const [k, v] = rows.sort((a, b) => b[1] - a[1])[0] || [];
    if (k && total && v / total >= 0.35) bad.push([3, `Больше всего урона (${Math.round(v / total * 100)}%) тебе нанёс ${npcToName[k]} — против него нужен план. Что делать: ${pick([
      'позиция дальше, защитный предмет или ждать, пока он потратит способности',
      'в драке держись так, чтобы между тобой и ним были союзники, и заходи после того, как он применит главные способности',
      'не стой первым на его пути, когда он появляется рядом; можно было рассмотреть защитный предмет против его урона',
    ], seed, 6)}.`]);
  }
  f.diagnosis = bad.sort((a, b) => b[0] - a[0]).map(x => x[1]);
  f.good = good;
  return f;
}

// Проверка ответа по фактам: строка с минутой, героем или объектом карты, которых нет в фактах, выкидывается.
// Модель иногда дописывает «враги взяли Рошана на 25:00» — такого пункта в ответе быть не должно.
const OBJECTIVES = [
  [/рошан|аегис|аегида|roshan|aegis/i, /рошан|roshan|aegis|аегис/i],
  [/барак|barrack/i, /барак|barrack/i],
  [/\bтрон|throne/i, /трон|throne|ancient/i],
  [/торментор|терзател|tormentor/i, /торментор|терзател|tormentor/i],
  [/смок|smoke/i, /смок|smoke/i],
  [/байб[еэ]к|выкуп|buyback/i, /байб[еэ]к|выкуп|buyback/i],
];
const HEADERS = /^\**\s*(?:\d[.)]\s*)?\**\s*(Прошлое задание|Главное|Главные ошибки|Что получилось|Задание на следующую игру|В следующей игре|Previous task|Main points|Main mistakes|What went well|Task for the next game|Next game)/i;
function verify(text, facts, mf, C, coach) {
  const known = JSON.stringify([facts, mf, coach || null]);
  const times = new Set();
  for (const t of known.matchAll(/(\d{1,2}):(\d{2})/g)) times.add(+t[1] * 60 + +t[2]);
  const timeOk = sec => sec % 300 === 0 || [...times].some(k => Math.abs(k - sec) <= 60);
  const lowKnown = known.toLowerCase();
  const heroNames = C ? Object.values(C.heroes).map(h => h.name).filter(n => n && n.length >= 3) : [];
  const has = (hay, name) => new RegExp('(^|[^\\p{L}])' + name.replace(/[.*+?^${}()|[\]\\]/g, '\\$&') + '($|[^\\p{L}])', 'iu').test(hay);
  const dropped = [];
  const lines = text.split('\n').filter(line => {
    const t = line.trim();
    if (!t || HEADERS.test(t)) return true;
    for (const m of t.matchAll(/\b(\d{1,2}):(\d{2})\b/g)) if (!timeOk(+m[1] * 60 + +m[2])) { dropped.push('время ' + m[0]); return false; }
    for (const [say, need] of OBJECTIVES) if (say.test(t) && !need.test(lowKnown)) { dropped.push('объект: ' + t.match(say)[0]); return false; }
    for (const n of heroNames) if (has(t, n) && !has(known, n)) { dropped.push('герой ' + n); return false; }
    return true;
  });
  let out = lines.join('\n');
  // если из «Главного» ничего не осталось — подставляем найденные правилами ошибки
  const m = out.match(/((?:Главное|Главные ошибки):?\**[ \t]*\n)([\s\S]*?)(?=^\s*\**\s*(?:Что получилось|Задание на следующую игру|В следующей игре)|(?![\s\S]))/im);
  if (m && !/^\s*[-•*]/m.test(m[2]) && mf && mf.diagnosis && mf.diagnosis.length)
    out = out.replace(m[0], m[1] + mf.diagnosis.slice(0, 2).map(d => '- ' + d).join('\n') + '\n' + m[2]);
  return { text: out, dropped };
}

// v10: порядок в ответе. Небольшая модель любит писать хорошее в «Главное» и повторять его в «Что получилось»,
// склеивать два задания и оставлять задание без цифры. Чиним по разделам, ничего не придумывая.
const H_PREV = /^\s*\**\s*(?:\d[.)]\s*)?\**\s*(?:Прошлое задание|Previous task)/i;
const H_MAIN = /^\s*\**\s*(?:\d[.)]\s*)?\**\s*(?:Главные ошибки|Главное|Main mistakes|Main points|Main)(?=[\s:*]|$)/i;
const H_GOOD = /^\s*\**\s*(?:\d[.)]\s*)?\**\s*(?:Что получилось|What went well)/i;
const H_TASK = /^\s*\**\s*(?:\d[.)]\s*)?\**\s*(?:Задание на следующую игру|В следующей игре|Task for the next game|Next game)/i;
const BULLET = /^\s*(?:[-•*]|\d{1,2}[.)])\s+/;
// хорошее без минуса: «ты почти не умирал», «выиграл линию», «хороший обзор»
const POSITIVE = /(хорош|отличн|выигр|почти не (умир|умер)|не умер|мало смертей|впереди|помог|сильн|успешн|good|great|won|ahead|few deaths)/i;
const NEGATIVE = /(однако|но |мало |низк|ниже|хуже|отста|проигр|умер\S* \d|смерт\S* без|без размена|поздн|потер|не хватил|слаб|ошиб|however|low|behind|lost|late|fewer last)/i;
const JARGON = [[/над лайнингом/gi, 'над игрой на линии'], [/лайнинг\S*/gi, 'игра на линии'], [/грабе?ж\S* крип\S*/gi, 'добивание крипов'], [/(\d[\d\s ]*\d|\d)\s+ценност(?:ь|и|ью)(?!\p{L})/giu, '$1 золота'], [/ценност(?:ь|и)(?=\s+к\s+\d)/giu, 'золота']];

function words(t) { return new Set(t.toLowerCase().replace(/[^\p{L}\d\s]/gu, ' ').split(/\s+/).filter(w => w.length > 3)); }
function similar(a, b) {
  const A = words(a), B = words(b);
  if (!A.size || !B.size) return false;
  let both = 0; for (const w of A) if (B.has(w)) both++;
  return both / Math.min(A.size, B.size) >= 0.6;
}
function bodyOf(line) { return line.replace(BULLET, '').replace(/\*\*/g, '').trim(); }

function tidy(text, mf, facts, coach) {
  const plus = (mf && mf.good && mf.good.length) || (Array.isArray(facts.analyzer_findings) && facts.analyzer_findings.some(x => /^плюс:/.test(x)))
    || !!coach;   // прогресс против своих же прошлых матчей — тоже плюс
  const hadTasks = !!(coach && Array.isArray(coach.previous_ai_tasks) && coach.previous_ai_tasks.length);
  for (const [re, to] of JARGON) text = text.replace(re, to);

  // разбор на разделы
  const sec = { head: [], prev: [], main: [], good: [], task: [] };
  let cur = 'head';
  for (const line of text.split('\n')) {
    if (H_PREV.test(line)) { cur = 'prev'; sec.prev.push(line); continue; }
    if (H_MAIN.test(line)) { cur = 'main'; continue; }
    if (H_GOOD.test(line)) { cur = 'good'; continue; }
    if (H_TASK.test(line)) { cur = 'task'; continue; }
    if (line.trim()) sec[cur].push(line);
  }
  const en = /^\s*\**\s*(Previous task|Main|What went well|Task for)/im.test(text);

  // «Прошлое задание» без прошлых заданий в фактах — выдумка
  if (!hadTasks) sec.prev = [];

  // хорошее из «Главного» переносим в «Что получилось», повторы выбрасываем
  const main = [], good = [];
  for (const l of sec.good) { const b = bodyOf(l); if (b && !/нет\s+(явных|заметных|особых)?\s*(успех|плюс)/i.test(b) && !good.some(g => similar(g, b))) good.push(b); }
  for (const l of sec.main) {
    const b = bodyOf(l);
    if (!b) continue;
    const positive = POSITIVE.test(b) && !NEGATIVE.test(b);
    if (positive) { if (!good.some(g => similar(g, b))) good.push(b); continue; }
    if (good.some(g => similar(g, b)) || main.some(m => similar(m, b))) continue;
    const c = b.replace(/^(?:Однако|Но|However|But),?\s*/i, '');
    main.push(c.charAt(0).toUpperCase() + c.slice(1));
  }
  if (!main.length && mf && mf.diagnosis && mf.diagnosis.length) main.push(...mf.diagnosis.slice(0, 2));
  if (!main.length) main.push(en ? 'No clear mistakes in the numbers.' : 'Явных ошибок в цифрах не видно.');

  // задание: одно, без повтора выполненного прошлого, с цифрой
  let task = sec.task.map(bodyOf).filter(Boolean).join(' ');
  const prevDone = sec.prev.some(l => /выполнен|done|completed/i.test(l) && !/не выполнен|частично|not done|partly/i.test(l));
  const lastTask = hadTasks ? String(coach.previous_ai_tasks[0]).replace(/^[^:]*:\s*/, '') : '';
  if (task) {
    const parts = task.split(/,?\s+(?:и|а также|and)\s+(?=(?:не |до |к |no |by |before |\d))/i).map(x => x.trim().replace(/[.,;]+$/, '')).filter(Boolean);
    let keep = parts.filter(p => !(prevDone && lastTask && similar(p, lastTask)));
    if (!keep.length) keep = parts;
    const withNum = keep.filter(p => /\d/.test(p));
    task = (withNum[0] || keep[0]);
    if (!/\d/.test(task) && /добива|last hit/i.test(task) && coach && coach.role_baseline && /обычно (\d+)/.test(String(coach.role_baseline.last_hits_10min || ''))) {
      const n = +String(coach.role_baseline.last_hits_10min).match(/обычно (\d+)/)[1];
      task = en ? `${n + 5}+ last hits by 10:00 (you usually have ${n})` : `${n + 5}+ добиваний к 10:00 (обычно у тебя ${n})`;
    }
    task = task.charAt(0).toUpperCase() + task.slice(1) + '.';
  }

  const out = [...sec.head, ...sec.prev];
  out.push(en ? 'Main mistakes:' : 'Главные ошибки:', ...main.slice(0, 2).map(b => '- ' + b));
  if (plus && good.length) out.push(en ? 'What went well:' : 'Что получилось:', ...good.slice(0, 2).map(b => '- ' + b));
  if (task) out.push(en ? 'Task for the next game:' : 'Задание на следующую игру:', '- ' + task);
  return out.join('\n').replace(/\n{3,}/g, '\n\n').trim();
}

// Выжимка истории игрока от программы: только простые значения, ограниченные по длине и числу.
// Ключи — латиница; строки обрезаются; глубина — не больше двух уровней. Не влезает — убираем второстепенное.
function cleanCoach(v, depth) {
  if (typeof v === 'string') return v.length > COACH_STR ? v.slice(0, COACH_STR - 1) + '…' : v;
  if (typeof v === 'number') return Number.isFinite(v) ? v : null;
  if (typeof v === 'boolean') return v;
  if (Array.isArray(v)) return depth > 1 ? null : v.slice(0, COACH_ARR).map(x => cleanCoach(x, depth + 1)).filter(x => x != null && typeof x !== 'object');
  if (v && typeof v === 'object' && depth <= 1) {
    const o = {};
    for (const k of Object.keys(v).slice(0, COACH_KEYS * 2)) {
      if (Object.keys(o).length >= COACH_KEYS || !/^[a-z0-9_]{1,40}$/.test(k)) continue;
      const x = cleanCoach(v[k], depth + 1);
      const empty = x != null && typeof x === 'object' && (Array.isArray(x) ? !x.length : !Object.keys(x).length);
      if (x != null && !empty) o[k] = x;
    }
    return o;
  }
  return null;
}
function sanitizeCoach(raw) {
  if (!raw || typeof raw !== 'object' || Array.isArray(raw)) return null;
  const c = cleanCoach(raw, 0);
  if (!c || !Object.keys(c).length) return null;
  for (const k of ['previous_ai_mistakes', 'hero_baseline', 'trend', 'recurring_mistakes', 'previous_ai_tasks']) {
    if (JSON.stringify(c).length <= COACH_MAX) break;
    delete c[k];
  }
  if (JSON.stringify(c).length > COACH_MAX) return null;
  return Object.keys(c).length ? c : null;
}

function cors(origin) {
  const ok = ALLOWED_ORIGINS.includes(origin);
  return {
    'Access-Control-Allow-Origin': ok ? origin : ALLOWED_ORIGINS[0],
    'Access-Control-Allow-Methods': 'POST, OPTIONS',
    'Access-Control-Allow-Headers': 'Content-Type',
    'Vary': 'Origin',
  };
}
function json(data, status, origin) {
  return new Response(JSON.stringify(data), { status, headers: { 'Content-Type': 'application/json; charset=utf-8', ...cors(origin) } });
}
async function sha(text) {
  const buf = await crypto.subtle.digest('SHA-256', new TextEncoder().encode(text));
  return [...new Uint8Array(buf)].map(b => b.toString(16).padStart(2, '0')).join('');
}
async function odGet(path, ttl) {
  const r = await fetch(OD + path, { signal:AbortSignal.timeout(7000), cf: { cacheTtl: ttl, cacheEverything: true }, headers: { 'User-Agent': 'ROSHIQ-AI/2' } });
  if (!r.ok) throw new Error('OpenDota ' + r.status);
  return r.json();
}
let CONST = null;
async function constants() {
  if (CONST) return CONST;
  const get = async name => {
    const r = await fetch(`${DC}/${name}.json`, { signal:AbortSignal.timeout(7000), cf: { cacheTtl: 86400, cacheEverything: true } });
    if (!r.ok) throw new Error('dotaconstants ' + r.status);
    return r.json();
  };
  const [h, it, ids] = await Promise.all([get('heroes'), get('items'), get('item_ids')]);
  const heroes = {};
  for (const k in h) heroes[h[k].id] = { name: h[k].localized_name, npc: h[k].name };
  const items = {};
  for (const k in it) items[k] = { cost: it[k].cost || 0, name: it[k].dname || k };
  CONST = { heroes, items, itemIds: ids };
  return CONST;
}
// полный матч из OpenDota и игрок: по имени героя из фактов (надёжно), иначе по слоту
// Матч: урезанная копия от программы или сайта (body.od — они качают его из OpenDota со своего адреса),
// иначе пробуем OpenDota сами (с общих адресов Cloudflare часто отвечает 429).
async function matchFacts(body, facts) {
  const C = await constants();
  let m = body.od && Array.isArray(body.od.players) && body.od.players.length <= 10 ? body.od : null;
  if (!m) {
    const id = String(body.match || '');
    if (!/^\d{6,12}$/.test(id)) return null;
    m = await odGet('/matches/' + id, 3600);
    if (!m || !Array.isArray(m.players)) return null;
  }
  let me = Number.isInteger(body.slot) && body.od ? m.players.find(p => p.player_slot === body.slot) : null;
  const want = String(facts.hero || '').toLowerCase();
  if (!me) me = m.players.find(p => (C.heroes[p.hero_id]?.name || '').toLowerCase() === want);
  if (!me && Number.isInteger(body.slot)) me = m.players.find(p => p.player_slot === body.slot);
  if (!me) return null;
  return serverFacts(m, me, C, matchSeed(body.match || m.match_id));
}

// ---------------------------------------------------------------- анонимный счётчик пользователей
// Программа раз в сутки присылает { id: случайные 32 hex, v: версия, lang }. Храним только хеш id:
//   d:<YYYY-MM-DD>:<hash> → "версия|язык" (живёт 40 дней) — активные за день;
//   u:<hash> → день первого появления — всего установок и новые по дням.
// /stats показывает только количества. Если задан секрет STATS_KEY — нужен ?key=<секрет>.
const DAY_MS = 86400000;
const dayKey = t => new Date(t).toISOString().slice(0, 10);

async function usagePing(request, env) {
  if (!env.STATS) return json({ ok: false, error: 'stats off' }, 503, '');
  if (!/^desktop\/[0-9.]+$/.test(request.headers.get('X-Roshiq-Client') || '')) return json({ error: 'Запрос не от ROSHIQ' }, 403, '');
  const raw = await request.text();
  if (raw.length > 300) return json({ error: 'Слишком большой запрос' }, 413, '');
  let b; try { b = JSON.parse(raw); } catch { return json({ error: 'Неверный формат' }, 400, ''); }
  if (!b || !/^[0-9a-f]{32}$/.test(b.id || '')) return json({ error: 'Неверный номер' }, 400, '');
  const v = /^[0-9]{1,3}\.[0-9]{1,3}\.[0-9]{1,3}$/.test(b.v || '') ? b.v : '?';
  const lang = b.lang === 'en' ? 'en' : 'ru';
  const h = (await sha('roshiq-usage:' + b.id)).slice(0, 20);
  const today = dayKey(Date.now());
  const dk = `d:${today}:${h}`;
  if (!(await env.STATS.get(dk))) await env.STATS.put(dk, `${v}|${lang}`, { expirationTtl: 40 * 86400 });
  if (!(await env.STATS.get(`u:${h}`))) await env.STATS.put(`u:${h}`, today);
  return json({ ok: true }, 200, '');
}

async function listAll(env, prefix) {
  const keys = []; let cursor;
  do {
    const r = await env.STATS.list({ prefix, cursor });
    for (const k of r.keys) keys.push(k.name);
    cursor = r.list_complete ? null : r.cursor;
  } while (cursor);
  return keys;
}

async function usageStats(url, env) {
  if (!env.STATS) return json({ ok: false, error: 'Нет KV-привязки STATS' }, 503, '');
  if (env.STATS_KEY && url.searchParams.get('key') !== env.STATS_KEY) return json({ error: 'Нужен ключ' }, 403, '');
  const now = Date.now();
  const days = [];
  for (let i = 0; i < 30; i++) {
    const day = dayKey(now - i * DAY_MS);
    const keys = await listAll(env, `d:${day}:`);
    days.push({ day, ids: keys.map(k => k.slice(k.lastIndexOf(':') + 1)) });
  }
  const uniq = n => new Set(days.slice(0, n).flatMap(d => d.ids)).size;
  const versions = {};
  for (const k of await listAll(env, `d:${days[0].day}:`)) {
    const val = (await env.STATS.get(k)) || '?|?';
    const ver = val.split('|')[0];
    versions[ver] = (versions[ver] || 0) + 1;
  }
  const installs = await listAll(env, 'u:');
  const out = {
    'сегодня': days[0].ids.length,
    'вчера': days[1].ids.length,
    'за 7 дней (уникальных)': uniq(7),
    'за 30 дней (уникальных)': uniq(30),
    'всего установок с начала счёта': installs.length,
    'версии сегодня': versions,
    'по дням': Object.fromEntries(days.map(d => [d.day, d.ids.length])),
  };
  return new Response(JSON.stringify(out, null, 2), { status: 200, headers: { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' } });
}

// ---------------------------------------------------------------- конкурс ачивок (0.43)
// Ачивки проверяются по OpenDota, а не по файлу на компьютере — подделать нельзя.
// POST /contest/check { account, contact?, v } — посчитать ачивки конкурса за его даты; с contact — записать участника.
// GET /contest — публичная сводка (сколько участников, сколько собрали всё, сколько проверяли прогресс), без ников.
// GET /contest/admin?key=<CONTEST_KEY> — список участников с контактами (для розыгрыша).
const CONTEST = {
  start: Date.parse('2026-12-15T15:00:00+03:00') / 1000,
  end: Date.parse('2027-01-16T00:00:00+03:00') / 1000,
  prize: 4000,
  ids: ['first_win', 'wins_10', 'careful_5', 'deathless', 'farmer', 'butcher', 'break_win', 'safe_lane_5', 'bkb_5', 'rapier_loss'],
  targets: { first_win: 1, wins_10: 10, careful_5: 5, deathless: 1, farmer: 1, butcher: 1, break_win: 1, safe_lane_5: 5, bkb_5: 5, rapier_loss: 1 },
};
const RAPIER_ID = 133;
const MAX_DETAILS = 35; // запросов к OpenDota за одну проверку (лимит подзапросов Cloudflare — 50)

async function contestFacts(env, matchId, acc, C) {
  const ck = `m:${matchId}:${acc}`;
  const cached = await env.STATS.get(ck);
  if (cached) return JSON.parse(cached);
  const m = await odGet(`/matches/${matchId}`, 3600);
  const p = (m.players || []).find(x => x.account_id === acc);
  if (!p) return null;
  const parsed = m.version != null;
  const npc = (C.heroes[p.hero_id] || {}).npc;
  let d10 = null;
  if (parsed && npc) {
    d10 = 0;
    for (const o of m.players) for (const k of (o.kills_log || [])) if (k.key === npc && k.time < 600) d10++;
  }
  const buy = key => { const e = (p.purchase_log || []).find(x => x.key === key); return e ? e.time : null; };
  const finals = [0, 1, 2, 3, 4, 5].map(i => p['item_' + i]);
  const f = {
    id: matchId, start: m.start_time, dur: m.duration, win: (p.player_slot < 128) === !!m.radiant_win,
    k: p.kills, d: p.deaths, a: p.assists, lh: p.last_hits, parsed,
    bkb: parsed ? buy('black_king_bar') : null,
    rapier: finals.includes(RAPIER_ID) || buy('rapier') != null,
    d10,
  };
  // разобранный матч больше не изменится — храним долго; неразобранный — час (OpenDota может разобрать позже)
  await env.STATS.put(ck, JSON.stringify(f), { expirationTtl: parsed ? 70 * 86400 : 3600 });
  return f;
}

function contestEval(games) {
  games.sort((x, y) => x.start - y.start);
  const T = CONTEST.targets, out = {};
  const count = (id, ok) => { let n = 0, when = null, mid = null; for (const g of games) if (ok(g) && ++n >= T[id] && !when) { when = g.start; mid = g.id; } out[id] = { progress: Math.min(n, T[id]), done: !!when, when, mid }; };
  const streak = (id, ok, applies) => {
    let run = 0, best = 0, when = null, mid = null;
    for (const g of games) { if (!applies(g)) continue; run = ok(g) ? run + 1 : 0; best = Math.max(best, run); if (run >= T[id] && !when) { when = g.start; mid = g.id; } }
    out[id] = { progress: when ? T[id] : run, done: !!when, when, mid };
  };
  count('first_win', g => g.win);
  count('wins_10', g => g.win);
  streak('careful_5', g => g.d <= 3, g => g.dur >= 1200);
  count('deathless', g => g.d === 0 && g.dur >= 1200);
  count('farmer', g => g.dur >= 1500 && g.lh / (g.dur / 60) >= 8);
  count('butcher', g => g.k + g.a >= 15 && (g.k + g.a) / Math.max(1, g.d) >= 10);
  let bw = null, bwMid = null;
  for (let i = 3; i < games.length && !bw; i++) {
    const three = games.slice(i - 3, i).every(g => !g.win);
    const last = games[i - 1];
    if (three && games[i].start - (last.start + last.dur) >= 7200 && games[i].win) { bw = games[i].start; bwMid = games[i].id; }
  }
  out.break_win = { progress: bw ? 1 : 0, done: !!bw, when: bw, mid: bwMid };
  streak('safe_lane_5', g => g.d10 === 0, g => g.d10 != null);
  count('bkb_5', g => g.bkb != null && g.bkb <= 1200);
  count('rapier_loss', g => !g.win && g.rapier);
  return out;
}

async function contestCheck(request, env) {
  if (!env.STATS) return json({ error: 'Конкурс сейчас недоступен' }, 503, '');
  if (!/^desktop\/[0-9.]+$/.test(request.headers.get('X-Roshiq-Client') || '')) return json({ error: 'Запрос не от ROSHIQ' }, 403, '');
  const raw = await request.text();
  if (raw.length > 80000) return json({ error: 'Слишком большой запрос' }, 413, '');
  let b; try { b = JSON.parse(raw); } catch { return json({ error: 'Неверный формат' }, 400, ''); }
  const acc = Number(b && b.account);
  if (!Number.isInteger(acc) || acc <= 0 || acc > 4294967295) return json({ error: 'Нужен привязанный Steam-аккаунт' }, 400, '');
  const contact = typeof b.contact === 'string' ? b.contact.trim().slice(0, 64) : '';
  const now = Math.floor(Date.now() / 1000);
  if (now >= CONTEST.end) return json({ error: 'Приём заявок завершён', end: CONTEST.end }, 200, '');
  if (now < CONTEST.start) return json({ error: 'Конкурс ещё не начался', start: CONTEST.start, end: CONTEST.end }, 200, '');
  // 0.44.1: OpenDota часто не пускает адреса Cloudflare (429), поэтому матчи скачивает программа с компьютера игрока
  // и присылает готовые факты. Для победителей номера матчей сохраняются (proof) — их проверяем вручную перед розыгрышем.
  if (Array.isArray(b.games)) return contestFinish(env, acc, contact, b, now, clientGames(b.games), Math.max(0, Math.min(999, Number(b.pending) || 0)), 'client');
  const days = Math.min(60, Math.ceil((now - CONTEST.start) / 86400) + 1);
  let list;
  try { list = await odGet(`/players/${acc}/matches?date=${days}&project=start_time&project=duration`, 300); }
  catch (e) { return json({ error: 'OpenDota не отвечает, попробуйте позже' }, 502, ''); }
  if (!Array.isArray(list)) return json({ error: 'OpenDota не отдала матчи' }, 502, '');
  const inWindow = list.filter(x => x.start_time >= CONTEST.start && x.start_time < CONTEST.end && x.duration >= 600);
  const C = await constants();
  const games = []; let fetched = 0, pending = 0, unparsed = 0;
  for (const x of inWindow) {
    const ck = `m:${x.match_id}:${acc}`;
    if (!(await env.STATS.get(ck)) && fetched >= MAX_DETAILS) { pending++; continue; }
    if (!(await env.STATS.get(ck))) fetched++;
    try {
      const f = await contestFacts(env, x.match_id, acc, C);
      if (f) { games.push(f); if (!f.parsed) unparsed++; }
    } catch (e) { pending++; }
  }
  return contestFinish(env, acc, contact, b, now, games, pending, 'server', unparsed);
}

function clientGames(list) {
  const num = (v, d = 0) => (typeof v === 'number' && isFinite(v) ? v : d);
  const out = [];
  for (const x of list.slice(0, 400)) {
    if (!x || typeof x !== 'object') continue;
    const g = {
      id: num(x.id), start: num(x.start), dur: num(x.dur), win: x.win === true,
      k: num(x.k), d: num(x.d), a: num(x.a), lh: num(x.lh), parsed: x.parsed === true,
      bkb: typeof x.bkb === 'number' && isFinite(x.bkb) ? x.bkb : null, rapier: x.rapier === true,
      d10: typeof x.d10 === 'number' && isFinite(x.d10) ? x.d10 : null,
    };
    if (g.id > 0 && g.start >= CONTEST.start && g.start < CONTEST.end && g.dur >= 600) out.push(g);
  }
  return out;
}

async function contestFinish(env, acc, contact, b, now, games, pending, src, unparsedIn) {
  const unparsed = unparsedIn ?? games.filter(g => !g.parsed).length;
  const res = contestEval(games);
  const done = CONTEST.ids.filter(id => res[id].done).length;
  const completed = pending === 0 && done === CONTEST.ids.length;
  const key = `c:${acc}`;
  const prev = JSON.parse((await env.STATS.get(key)) || 'null');
  // 0.44: считаем всех, кто хоть раз проверил прогресс (и без ника) — для счётчика в программе
  await env.STATS.put(`seen:${acc}`, '1', { expirationTtl: 60 * 86400 });
  if (contact || prev) {
    const entry = {
      siteEntry:!!prev?.siteEntry, joined:prev?.joined, contact:prev?.siteEntry?prev.contact:(contact||prev.contact), done, total: CONTEST.ids.length, completed: completed || !!(prev && prev.completedAt >= CONTEST.start && prev.completed),
      completedAt: (prev && prev.completedAt >= CONTEST.start && prev.completedAt) || (completed ? now : null), checked: now, v: String(b.v || '').slice(0, 12), src,
      proof: Object.fromEntries(CONTEST.ids.filter(id => res[id].done).map(id => [id, res[id].mid])),
    };
    if(prev?.checked>=CONTEST.start && (pending || unparsed || src==='server')){
      entry.proof={...prev.proof,...entry.proof};
      entry.done=Object.keys(entry.proof).length;
    }
    await env.STATS.put(key, JSON.stringify(entry));
  }
  return json({
    ok: true, start: CONTEST.start, end: CONTEST.end, prize: CONTEST.prize, registered: !!(contact || prev),
    matches: games.length, unparsed, pending, done, total: CONTEST.ids.length, completed,
    items: CONTEST.ids.map(id => ({ id, target: CONTEST.targets[id], ...res[id] })),
  }, 200, '');
}

async function contestSummary(url, env) {
  if (!env.STATS) return json({ error: 'Нет KV' }, 503, '');
  const admin = env.CONTEST_KEY && url.searchParams.get('key') === env.CONTEST_KEY;
  if (url.pathname === '/contest/admin' && !admin) return json({ error: 'Нужен ключ' }, 403, '');
  const keys = await listAll(env, 'c:');
  const checked = (await listAll(env, 'seen:')).length;
  const entries = [];
  for (const k of keys) { const e = JSON.parse((await env.STATS.get(k)) || 'null'); if (e) {
    if (e.checked < CONTEST.start) Object.assign(e, {done:0, completed:false, completedAt:null, proof:{}});
    entries.push({ account: k.slice(2), ...e });
  } }
  const body = admin
    ? { participants: entries.length, checked, completed: entries.filter(e => e.completed).sort((a, b) => a.completedAt - b.completedAt), others: entries.filter(e => !e.completed).sort((a, b) => b.done - a.done) }
    : { start: new Date(CONTEST.start * 1000).toISOString(), end: new Date(CONTEST.end * 1000).toISOString(), prize: CONTEST.prize,
        participants: entries.length, completed: entries.filter(e => e.completed).length, checked: Math.max(checked, entries.length) };
  return new Response(JSON.stringify(body, null, 2), { status: 200, headers: { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' } });
}

// перенос на свой сервер: все записи KV со сроками жизни (только с ключом CONTEST_KEY)
async function kvExport(url, env) {
  if (!env.STATS || !env.CONTEST_KEY || url.searchParams.get('key') !== env.CONTEST_KEY) return json({ error: 'Нужен ключ' }, 403, '');
  const prefix = url.searchParams.get('prefix') || '';
  const rows = []; let cursor;
  do {
    const r = await env.STATS.list({ prefix, cursor });
    for (const k of r.keys) {
      rows.push({ name: k.name, value: await env.STATS.get(k.name), expiration: k.expiration || undefined });
    }
    cursor = r.list_complete ? undefined : r.cursor;
  } while (cursor);
  return new Response(JSON.stringify(rows), { status: 200, headers: { 'Content-Type': 'application/json; charset=utf-8', 'Cache-Control': 'no-store' } });
}

export default {
  async fetch(request, env, ctx) {
    const origin = request.headers.get('Origin') || '';
    const url = new URL(request.url);
    if (request.method === 'OPTIONS') return new Response(null, { status: 204, headers: cors(origin) });
    if (url.pathname === '/health') {
      try { const C = await constants(); return json({ ok: true, heroes: Object.keys(C.heroes).length }, 200, origin); }
      catch (e) { return json({ ok: false, error: String(e && e.message || e) }, 200, origin); }
    }
    // 0.42: анонимный счётчик пользователей (KV-привязка STATS)
    if (url.pathname === '/ping' && request.method === 'POST') return usagePing(request, env);
    if (url.pathname === '/stats') return usageStats(url, env);
    if (url.pathname === '/admin/export') return kvExport(url, env);
    if (url.pathname === '/contest/check' && request.method === 'POST') return contestCheck(request, env);
    if (url.pathname === '/contest' || url.pathname === '/contest/admin') return contestSummary(url, env);
    if (url.pathname !== '/explain' || request.method !== 'POST') return json({ error: 'Не найдено' }, 404, origin);
    // сайт ROSHIQ (по Origin) или программа ROSHIQ для Windows (без Origin, с заголовком X-Roshiq-Client: desktop/<версия>)
    const desktop = !origin && /^desktop\/[0-9.]+$/.test(request.headers.get('X-Roshiq-Client') || '');
    if (!ALLOWED_ORIGINS.includes(origin) && !desktop) return json({ error: 'Запрос не от ROSHIQ' }, 403, origin);

    const raw = await request.text();
    if (raw.length > MAX_BODY) return json({ error: 'Слишком большой запрос' }, 413, origin);
    let body;
    try { body = JSON.parse(raw); } catch { return json({ error: 'Неверный формат' }, 400, origin); }
    const facts = body && body.facts;
    if (!facts || typeof facts !== 'object' || !facts.hero) return json({ error: 'Нет данных матча' }, 400, origin);
    const coach = sanitizeCoach(body.coach);   // v8: история игрока (необязательно)

    // кэш: один и тот же матч, игрок, язык, история и версия инструкции — один ответ на неделю
    const key = new Request('https://cache.roshiq/' + await sha(JSON.stringify([PROMPT_VERSION, body.match, body.slot, body.lang || 'ru', facts, coach])));
    const cache = caches.default;
    // v9: «Разобрать заново» (fresh) — прошлый ответ из кэша не берём, пишем новый и кладём его в кэш вместо старого
    const fresh = body.fresh === true;
    const hit = fresh ? null : await cache.match(key);
    if (hit) return json({ text: await hit.text(), cached: true }, 200, origin);

    let mf = null, mfErr = null;
    try { mf = await matchFacts(body, facts); if (!mf) mfErr = 'игрок или матч не найден'; } catch (e) { mf = null; mfErr = String(e && e.message || e); }

    const messages = [
      { role: 'system', content: SYSTEM + (body.lang === 'en' ? SYSTEM_EN : '') },
      { role: 'user', content: 'client_facts:\n' + JSON.stringify(facts) + '\n\nmatch_facts:\n' + (mf ? JSON.stringify(mf) : 'нет (полный матч недоступен)')
        + '\n\ncoach_context:\n' + (coach ? JSON.stringify(coach) : 'нет (истории игрока нет — разбирай только этот матч)') },
    ];
    let text = null, lastErr = null, used = null, checked = [];
    for (const model of MODELS) {
      try {
        const res = await env.AI.run(model, { messages, max_tokens: 700, temperature: fresh ? 0.55 : 0.25 });
        text = (res && (res.response || res.result?.response) || '').trim();
        if (text) {
          let C = null;
          try { C = await constants(); } catch { C = null; }
          const v = verify(text, facts, mf, C, coach);
          checked = v.dropped;
          text = tidy(v.text, mf, facts, coach); used = model; break;
        }
      } catch (e) { lastErr = e; }
    }
    if (!text) {
      const msg = String(lastErr && lastErr.message || '');
      const limit = /limit|quota|429|neurons/i.test(msg);
      return json({ error: limit ? 'Дневной лимит ИИ исчерпан. Попробуй завтра.' : 'ИИ сейчас недоступен. Попробуй позже.' }, limit ? 429 : 502, origin);
    }
    ctx.waitUntil(cache.put(key, new Response(text, { headers: { 'Cache-Control': 'public, max-age=604800' } })));
    return json({ text, v: PROMPT_VERSION, fresh, model: used, dropped: checked, match_facts: !!mf, match_facts_error: mfErr, coach: !!coach, diagnosis: mf ? mf.diagnosis : null }, 200, origin);
  },
};

const checking=new Set(),lastCheck=new Map();
export async function webContest(env,{id,action,contact}){
 const now=Math.floor(Date.now()/1000),acc=Number(id);
 if(!Number.isSafeInteger(acc)||acc<=0||acc>4294967295)return {error:'invalid'};
 if(now<CONTEST.start||now>=CONTEST.end)return {error:'closed'};
 const key='c:'+acc,old=JSON.parse(await env.STATS.get(key)||'null');
 if(action==='join'){
  if(old)return {already:true};
  if(typeof contact!=='string'||!/^@[a-zA-Z][a-zA-Z0-9_]{4,31}$/.test(contact))return {error:'contact'};
  await env.STATS.put(key,JSON.stringify({contact,siteEntry:true,done:0,total:10,completed:false,completedAt:null,checked:0,joined:now,v:'web',src:'server',proof:{}}));
  return {joined:true};
 }
 if(action!=='progress'||!old)return {error:'missing'};
 if(checking.has(acc)||checking.size>=5||now-(lastCheck.get(acc)||0)<30)return {error:'wait'};
 lastCheck.set(acc,now);checking.add(acc);
 try{
  const days=Math.min(60,Math.ceil((now-CONTEST.start)/86400)+1);
  const list=await odGet('/players/'+acc+'/matches?date='+days+'&project=start_time&project=duration',300);
  if(!Array.isArray(list))return {error:'stats'};
  const rows=list.filter(x=>x.start_time>=CONTEST.start&&x.start_time<CONTEST.end&&x.duration>=600&&Number.isSafeInteger(x.match_id));
  if(!rows.length)return {empty:true};
  const C=await constants(),games=[];
  let pending=0,fetched=0;
  const deadline=Date.now()+15500;
  for(const x of rows){
   if(!(await env.STATS.get('m:'+x.match_id+':'+acc))&&(Date.now()>deadline||fetched++>=MAX_DETAILS)){pending++;continue}
   try{const f=await contestFacts(env,x.match_id,acc,C);if(f)games.push(f);else pending++}catch{pending++;break}
  }
  if(!games.length)return {error:'stats'};
  if(pending)return {pending:true};
  const r=await contestFinish(env,acc,'',{v:'web'},now,games,0,'server');
  const result=await r.json();
  return {matches:games.length,unparsed:result.unparsed};
 }catch{return {error:'stats'}}finally{checking.delete(acc)}
}
