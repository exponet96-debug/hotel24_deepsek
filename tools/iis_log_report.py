#!/usr/bin/env python3
"""
Разбор логов IIS (формат W3C) — трафик сайта по сырым записям сервера.

Это инструмент для разбора статистики, а НЕ часть сайта: запускается в контейнере
Claude Code или на любой машине с python3, на IIS не исполняется. Лежит в репозитории по
той же причине, что и ga4_report.py: контейнер между сессиями не сохраняется, а
репозиторий сохраняется. Папка закрыта от веба в web.config (hiddenSegments).

Зачем он, если есть Метрика и GA4. Те считают только тех, у кого выполнился JavaScript:
боты, блокировщики и люди с выключенным JS туда не попадают вовсе. В логе IIS лежат ВСЕ
запросы, дошедшие до сервера, — включая те, что мы сами отбили кодом 403 (Amazonbot,
блокировка по странам), все 404 и время ответа по каждому адресу. Ни один счётчик такого
не покажет.

Чего в логе НЕТ: ухода к партнёру. Клик по карточке уводит человека на travel.yandex.ru
или ostrovok.ru напрямую, мимо нашего сервера, — такого запроса в логе не будет никогда.
Это считают цели Метрики и событие partner_click в GA4 (см. footer.js).

Где лежат логи на сервере: обычно C:\\inetpub\\logs\\LogFiles\\W3SVC<N>\\u_ex*.log, один
файл на сутки. Время в них по умолчанию UTC, а не местное, — отчёт это не меняет и даты
показывает как есть.

Порядок полей НЕ зашит: IIS пишет его строкой "#Fields:" в начале файла и переписывает её
заново при смене настроек, иногда посреди файла. Поэтому разбор идёт по именам колонок, а
не по их номерам.

Примеры:

    # Сводка за сутки
    python3 tools/iis_log_report.py u_ex261011.log

    # Несколько файлов разом, топ-30 в каждом разделе
    python3 tools/iis_log_report.py logs/u_ex2610*.log --top 30

    # Только страницы и только за один день
    python3 tools/iis_log_report.py logs/*.log --since 2026-10-10 --until 2026-10-10 --only pages

    # Со статикой (по умолчанию картинки, css и js отброшены)
    python3 tools/iis_log_report.py u_ex261011.log --with-static
"""

import argparse
import glob
import gzip
import io
import os
import re
import sys
from collections import Counter, defaultdict

# Расширения, которые по умолчанию не считаем страницами. Статика в логе составляет
# большую часть строк, и без этого отсева любой топ страниц состоит из картинок.
STATIC_EXT = {
    ".css", ".js", ".map", ".jpg", ".jpeg", ".png", ".gif", ".webp", ".avif", ".svg",
    ".ico", ".woff", ".woff2", ".ttf", ".eot", ".mp4", ".webm", ".txt", ".xml", ".json",
}

# Боты — по подстроке в User-Agent, без учёта регистра. Список сознательно скромный:
# сюда попадает только то, что называет себя ботом прямо. Всё остальное считается людьми,
# и это честнее, чем записывать в боты по догадке.
BOT_MARKERS = (
    "bot", "crawler", "spider", "slurp", "yandex.com/bots", "mediapartners",
    "facebookexternalhit", "python-requests", "go-http-client", "curl/", "wget",
    "headlesschrome", "apache-httpclient", "java/", "scrapy", "ahrefs", "semrush",
)


def open_log(path):
    """Файл лога: обычный или сжатый gzip (у архивов за старые сутки бывает .gz)."""
    if path.endswith(".gz"):
        return io.TextIOWrapper(gzip.open(path, "rb"), encoding="utf-8", errors="replace")
    return open(path, "r", encoding="utf-8", errors="replace")


def parse_files(paths):
    """
    Разбор логов в список словарей "имя поля -> значение".

    Строки, где число значений не совпало с числом объявленных полей, пропускаются молча:
    IIS иногда дописывает файл, оборванный перезапуском, и ронять из-за этого весь отчёт
    незачем.
    """
    rows = []
    skipped = 0

    for path in paths:
        fields = None
        with open_log(path) as handle:
            for line in handle:
                line = line.rstrip("\r\n")
                if not line:
                    continue

                if line.startswith("#"):
                    # "#Fields: date time cs-method ..." — объявление порядка колонок.
                    # Встречается не только в начале файла: IIS пишет его заново после
                    # смены настроек логирования, поэтому обрабатываем везде.
                    if line.lower().startswith("#fields:"):
                        fields = line.split(":", 1)[1].split()
                    continue

                if not fields:
                    skipped += 1
                    continue

                values = line.split(" ")
                if len(values) != len(fields):
                    skipped += 1
                    continue

                rows.append(dict(zip(fields, values)))

    return rows, skipped


def is_bot(user_agent):
    ua = (user_agent or "").lower()
    if not ua or ua == "-":
        # Пустой агент — почти всегда не браузер. В людей его записывать нельзя, но и в
        # известные боты тоже: это отдельная строка в отчёте.
        return False
    return any(marker in ua for marker in BOT_MARKERS)


def bot_name(user_agent):
    """
    Короткое имя бота из его User-Agent.

    Наивное "взять до первой косой черты" тут не работает, и это не мелочь: половина
    обходчиков представляется как "Mozilla/5.0 (compatible; YandexBot/3.0; ...)", и отчёт
    получался с "Mozilla" на первом месте — то есть врал. Поэтому ищем среди токенов вида
    Имя/версия тот, чьё имя само похоже на бота, и берём его.
    """
    ua = user_agent or ""

    for name in re.findall(r"([A-Za-z][A-Za-z0-9._-]*)/[0-9]", ua):
        low = name.lower()
        if any(marker in low for marker in BOT_MARKERS):
            return name

    # Бот без версии в имени ("Googlebot-Image", "PetalBot") — отдаём само слово.
    for word in re.findall(r"[A-Za-z][A-Za-z0-9._-]*", ua):
        low = word.lower()
        if any(marker in low for marker in BOT_MARKERS):
            return word

    return (ua.split("/")[0].split(";")[0].strip() or "(без имени)")[:60]


def is_static(uri):
    ext = os.path.splitext((uri or "").split("?")[0])[1].lower()
    return ext in STATIC_EXT


def percentile(values, share):
    """Процентиль по уже отсортированному списку. Пустой список — None."""
    if not values:
        return None
    index = int(round((len(values) - 1) * share))
    return values[index]


def number(value):
    """Число из поля лога. Прочерк и мусор — None, а не ноль: "нет данных" и "ноль" это
    разные вещи, и смешивать их в среднем времени ответа нельзя."""
    try:
        return int(value)
    except (TypeError, ValueError):
        return None


def table(title, pairs, total=None, width=70):
    """Раздел отчёта: заголовок и строки "значение — число (доля)"."""
    print()
    print(title)
    print("-" * len(title))
    if not pairs:
        print("  (пусто)")
        return
    for key, count in pairs:
        key = str(key)
        if len(key) > width:
            key = key[: width - 1] + "…"
        if total:
            print("  %-*s %8d  %5.1f%%" % (width, key, count, 100.0 * count / total))
        else:
            print("  %-*s %8d" % (width, key, count))


def main():
    parser = argparse.ArgumentParser(
        description="Разбор логов IIS (W3C): трафик, боты, ошибки, время ответа")
    parser.add_argument("paths", nargs="+",
                        help="файлы логов; маски вида logs/u_ex2610*.log тоже годятся")
    parser.add_argument("--top", type=int, default=20, help="сколько строк в каждом разделе")
    parser.add_argument("--since", default=None, help="с какой даты, ГГГГ-ММ-ДД включительно")
    parser.add_argument("--until", default=None, help="по какую дату, ГГГГ-ММ-ДД включительно")
    parser.add_argument("--with-static", action="store_true",
                        help="считать и статику (css/js/картинки), по умолчанию отброшена")
    parser.add_argument("--only", default=None,
                        help="только один раздел: days, pages, status, slow, bots, blocked, "
                             "errors, notfound, referers, ips")
    args = parser.parse_args()

    paths = []
    for pattern in args.paths:
        found = sorted(glob.glob(pattern))
        paths.extend(found if found else [pattern])

    missing = [p for p in paths if not os.path.isfile(p)]
    if missing:
        print("Не найдены файлы: %s" % ", ".join(missing), file=sys.stderr)
        return 1

    rows, skipped = parse_files(paths)
    if not rows:
        print("В логах нет ни одной разобранной строки. Проверьте, что это формат W3C "
              "и что в файле есть строка #Fields.", file=sys.stderr)
        return 1

    # Поля называются по-разному в зависимости от настроек, поэтому берём с запасными
    # вариантами, а не по одному жёсткому имени.
    def get(row, *names):
        for name in names:
            if name in row:
                value = row[name]
                return None if value == "-" else value
        return None

    by_day = Counter()
    status = Counter()
    pages = Counter()
    slow = defaultdict(list)
    agents = Counter()
    blocked_agents = Counter()
    blocked_ips = Counter()
    blocked_ip_agents = defaultdict(set)
    blocked_rows = []
    notfound = Counter()
    server_errors = {}
    referers = Counter()
    ips = Counter()
    human_hits = 0
    bot_hits = 0
    empty_ua_hits = 0
    counted = 0

    for row in rows:
        day = get(row, "date")
        if args.since and (not day or day < args.since):
            continue
        if args.until and (not day or day > args.until):
            continue

        uri = get(row, "cs-uri-stem") or ""
        if not args.with_static and is_static(uri):
            continue

        counted += 1

        code = get(row, "sc-status") or "?"
        ua = get(row, "cs(User-Agent)", "cs(user-agent)") or ""
        ip = get(row, "c-ip") or "?"
        ref = get(row, "cs(Referer)", "cs(referer)") or ""
        taken = number(get(row, "time-taken"))

        if day:
            by_day[day] += 1
        status[code] += 1
        pages[uri] += 1
        ips[ip] += 1

        if taken is not None:
            slow[uri].append(taken)

        if not ua or ua == "-":
            empty_ua_hits += 1
        elif is_bot(ua):
            bot_hits += 1
            agents[bot_name(ua)] += 1
        else:
            human_hits += 1

        if code == "403":
            if not ua or ua == "-":
                blocked_agents["(агент пустой)"] += 1
            else:
                # Агент целиком, а не короткое имя бота: среди отбитых 403 львиная доля —
                # живые браузеры из закрытых стран, и bot_name давал бесполезное "Mozilla".
                blocked_agents[(ua or "").replace("+", " ").strip()[:120]] += 1
            blocked_ips[ip] += 1
            # Разных User-Agent на адрес — тот же столбец, что на /stat?view=logs.
            # 1 значит живой человек из закрытой страны, 4 и больше — перебор через
            # пул прокси, который меняет заголовок от запроса к запросу.
            if len(blocked_ip_agents[ip]) < 10:
                blocked_ip_agents[ip].add((ua or "(агент пустой)").strip())
            # Выборка самих запросов. Адрес вместе со строкой параметров: в сводке
            # по адресам её нет, а перебор каталога узнаётся именно по ней.
            blocked_query = get(row, "cs-uri-query") or ""
            blocked_rows.append((
                ("%s %s" % (get(row, "date") or "", get(row, "time") or "")).strip(),
                ip,
                uri + ("?" + blocked_query if blocked_query and blocked_query != "-" else ""),
                (ua or "").replace("+", " ").strip()[:60],
            ))
            if len(blocked_rows) >= 1000:
                blocked_rows.sort(key=lambda r: r[0], reverse=True)
                del blocked_rows[500:]
        elif code == "404":
            notfound[uri] += 1
        elif len(code) == 3 and code[0] == "5":
            # Ошибка сервера — всегда наша, в отличие от 404. В ключ идёт и строка запроса:
            # у 500 она часто и есть причина, а без неё случай не повторить.
            query = get(row, "cs-uri-query") or ""
            full = uri + ("?" + query if query else "")
            seen = ((day or "") + " " + (get(row, "time") or "")).strip()
            key = code + " " + full
            short_ua = (ua or "(пусто)").replace("+", " ").strip()[:120]
            if key in server_errors:
                item = server_errors[key]
                item["count"] += 1
                # Агент и адрес обновляем вместе со временем: они должны описывать один
                # и тот же случай, а не разные.
                if seen > item["last"]:
                    item["last"], item["ip"], item["ua"] = seen, ip, short_ua
            else:
                item = {"code": code, "url": full, "count": 1, "last": seen,
                        "ip": ip, "ua": short_ua, "ips": set()}
                server_errors[key] = item
            if ip:
                item["ips"].add(ip)

        if ref and not re.search(r"https?://(www\.)?hotel24\.ru", ref, re.I):
            referers[re.sub(r"^https?://", "", ref).split("/")[0][:60]] += 1

    print("Файлов: %d, строк разобрано: %d, учтено в отчёте: %d%s" % (
        len(paths), len(rows), counted,
        "" if not skipped else ", пропущено нечитаемых: %d" % skipped))
    print("Статика %s. Уход к партнёру в логе IIS не виден — он идёт мимо сервера." % (
        "учтена" if args.with_static else "отброшена"))

    want = (lambda name: args.only is None or args.only == name)

    if want("days"):
        table("Запросы по дням", sorted(by_day.items()), counted)

    if want("status"):
        table("Коды ответа", status.most_common(), counted)

    if want("pages"):
        table("Самые частые адреса", pages.most_common(args.top), counted)

    if want("slow"):
        # Медленные адреса: по медиане, а не по максимуму — один случайный выброс не
        # должен выносить страницу в топ. Адреса реже пяти запросов не берём вовсе:
        # медиана по двум значениям ничего не говорит.
        print()
        print("Самые медленные адреса (мс, от 5 запросов)")
        print("------------------------------------------")
        stats = []
        for uri, values in slow.items():
            if len(values) < 5:
                continue
            values.sort()
            stats.append((percentile(values, 0.5), percentile(values, 0.95),
                          values[-1], len(values), uri))
        stats.sort(reverse=True)
        if not stats:
            print("  (нет адресов, набравших пять запросов)")
        else:
            print("  %-56s %7s %7s %7s %6s" % ("адрес", "медиана", "95%", "макс", "раз"))
            for med, p95, mx, cnt, uri in stats[: args.top]:
                shown = uri if len(uri) <= 56 else uri[:55] + "…"
                print("  %-56s %7d %7d %7d %6d" % (shown, med, p95, mx, cnt))

    if want("bots"):
        total_ua = human_hits + bot_hits + empty_ua_hits
        print()
        print("Кто ходил")
        print("---------")
        if total_ua:
            print("  %-70s %8d  %5.1f%%" % ("люди (агент похож на браузер)", human_hits,
                                            100.0 * human_hits / total_ua))
            print("  %-70s %8d  %5.1f%%" % ("боты (назвались сами)", bot_hits,
                                            100.0 * bot_hits / total_ua))
            print("  %-70s %8d  %5.1f%%" % ("агент пустой", empty_ua_hits,
                                            100.0 * empty_ua_hits / total_ua))
        table("Боты по именам", agents.most_common(args.top), bot_hits or None)

    if want("blocked"):
        print()
        print("Разных адресов среди отбитых 403: %d" % len(blocked_ips))
        table("Кого отбили кодом 403 (агенты)", blocked_agents.most_common(args.top))
        print()
        print("Кого отбили кодом 403 (адреса)")
        print("-" * 30)
        if not blocked_ips:
            print("  (пусто)")
        else:
            print("  %-40s %8s %8s" % ("адрес", "запросов", "агентов"))
            for ip_key, count in blocked_ips.most_common(args.top):
                print("  %-40s %8d %8d"
                      % (ip_key, count, len(blocked_ip_agents.get(ip_key, ()))))

        print()
        print("Выборка запросов с отказом 403 (самые свежие)")
        print("-" * 45)
        if not blocked_rows:
            print("  (пусто)")
        else:
            blocked_rows.sort(key=lambda r: r[0], reverse=True)
            print("  %-19s %-16s %-60s %s" % ("время", "адрес", "запрос", "агент"))
            for seen_at, ip_key, url, ua_text in blocked_rows[: args.top]:
                print("  %-19s %-16s %-60s %s" % (seen_at, ip_key, url[:60], ua_text))

    if want("errors"):
        print()
        print("Ошибки сервера (5xx)")
        print("--------------------")
        if not server_errors:
            print("  (не было)")
        else:
            rows = sorted(server_errors.values(), key=lambda r: (-r["count"], r["url"]))
            for item in rows[: args.top]:
                print("  %s %s" % (item["code"], item["url"]))
                print("      раз: %d, разных IP: %d, последний случай: %s"
                      % (item["count"], len(item["ips"]), item["last"]))
                print("      последний IP: %s" % (item["ip"] or "-"))
                print("      агент: %s" % item["ua"])

    if want("notfound"):
        table("Адреса с ответом 404", notfound.most_common(args.top))

    if want("referers"):
        table("Внешние источники переходов", referers.most_common(args.top))

    if want("ips"):
        table("Самые частые адреса клиентов", ips.most_common(args.top))

    return 0


if __name__ == "__main__":
    sys.exit(main())
