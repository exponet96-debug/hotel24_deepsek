#!/usr/bin/env python3
"""
Отчёт из Google Analytics 4 (Data API v1beta, метод runReport).

Это инструмент для разбора статистики, а НЕ часть сайта: запускается в контейнере
Claude Code, на IIS-сервере не исполняется. Лежит в репозитории только потому, что
контейнер между сессиями не сохраняется, а репозиторий сохраняется. Папка /tools
закрыта от веба в web.config (hiddenSegments) — проверьте, что https://www.hotel24.ru/tools/
отдаёт 404, если правило когда-нибудь потеряется.

СЕКРЕТОВ В ФАЙЛЕ НЕТ. Ключ сервисного аккаунта и идентификатор ресурса читаются из
переменных окружения среды:

    GA4_SERVICE_ACCOUNT_JSON  — содержимое JSON-ключа целиком ЛИБО путь к файлу с ним

Идентификатор ресурса зашит в DEFAULT_PROPERTY_ID ниже: это не секрет, такой же открытый
номер, как measurement ID G-SKK0LCWDQ7 в Footer.ascx или счётчик Метрики 9288445. Переменная
GA4_PROPERTY_ID его перекрывает, если понадобится смотреть другой ресурс.

Подпись JWT делается через openssl, а не через python-библиотеку: в контейнере
пакеты cryptography/PyJWT стоят, но их бинарная часть не грузится (_cffi_backend
отсутствует, pyo3 падает с PanicException), а openssl 3.0 есть и работает.

Примеры:

    # Трафик по страницам за сентябрь
    python3 tools/ga4_report.py --start 2026-09-01 --end 2026-09-30 \
        --dimensions pagePath --metrics screenPageViews,totalUsers --limit 200

    # Источники трафика по дням
    python3 tools/ga4_report.py --start 28daysAgo --end yesterday \
        --dimensions date,sessionDefaultChannelGroup --metrics sessions

Вывод — TSV (удобно считать дальше), либо сырой JSON ответа с --json.
"""

import argparse
import base64
import json
import os
import subprocess
import sys
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request

TOKEN_URL = "https://oauth2.googleapis.com/token"
DATA_API = "https://analyticsdata.googleapis.com/v1beta"
SCOPE = "https://www.googleapis.com/auth/analytics.readonly"
JWT_GRANT = "urn:ietf:params:oauth:grant-type:jwt-bearer"

# Ресурс GA4 сайта hotel24.ru. Числовой идентификатор ресурса, а не measurement ID: Data API
# принимает только его. Не секрет — лежит в коде по той же причине, что и G-SKK0LCWDQ7.
DEFAULT_PROPERTY_ID = "308049320"


def b64url(raw):
    """base64url без выравнивающих '=' — так требует формат JWT."""
    return base64.urlsafe_b64encode(raw).rstrip(b"=")


def load_credentials():
    """Ключ сервисного аккаунта из переменной окружения: само содержимое или путь к файлу."""
    value = os.environ.get("GA4_SERVICE_ACCOUNT_JSON", "").strip()
    if not value:
        sys.exit(
            "Не задана переменная окружения GA4_SERVICE_ACCOUNT_JSON.\n"
            "Положите в неё содержимое JSON-ключа сервисного аккаунта (или путь к файлу)\n"
            "в настройках среды: меню облачной среды в заголовке сессии -> Edit."
        )

    # Путь к файлу — удобно локально; в настройках среды обычно лежит сам JSON.
    if not value.startswith("{"):
        try:
            with open(value, "r", encoding="utf-8") as f:
                value = f.read()
        except OSError as e:
            sys.exit("Не прочитать файл ключа из GA4_SERVICE_ACCOUNT_JSON: %s" % e)

    try:
        cred = json.loads(value)
    except ValueError as e:
        sys.exit("GA4_SERVICE_ACCOUNT_JSON — не JSON: %s" % e)

    for key in ("client_email", "private_key"):
        if not cred.get(key):
            sys.exit("В ключе сервисного аккаунта нет поля %s." % key)

    return cred


def sign_rs256(signing_input, private_key_pem):
    """
    Подпись RS256 через openssl.

    Приватный ключ кладём во временный файл с правами 0600 и удаляем сразу после:
    openssl умеет читать ключ только из файла, параметра для stdin у -sign нет.
    Контейнер сессионный и локальный, наружу файл не уходит.
    """
    key_file = tempfile.NamedTemporaryFile("w", suffix=".pem", delete=False)
    try:
        os.chmod(key_file.name, 0o600)
        key_file.write(private_key_pem)
        key_file.close()

        result = subprocess.run(
            ["openssl", "dgst", "-sha256", "-sign", key_file.name],
            input=signing_input,
            stdout=subprocess.PIPE,
            stderr=subprocess.PIPE,
        )
        if result.returncode != 0:
            sys.exit("openssl не подписал JWT: %s" % result.stderr.decode("utf-8", "replace"))
        return result.stdout
    finally:
        try:
            os.unlink(key_file.name)
        except OSError:
            pass


def access_token(cred, scope=SCOPE):
    """Сервисный аккаунт -> access token: самоподписанный JWT меняется на токен у Google."""
    now = int(time.time())
    header = {"alg": "RS256", "typ": "JWT"}
    claims = {
        "iss": cred["client_email"],
        "scope": scope,
        "aud": cred.get("token_uri", TOKEN_URL),
        "iat": now,
        # Час — максимум, который принимает Google; обновлять в рамках одного запуска не нужно.
        "exp": now + 3600,
    }

    signing_input = (
        b64url(json.dumps(header, separators=(",", ":")).encode("utf-8"))
        + b"."
        + b64url(json.dumps(claims, separators=(",", ":")).encode("utf-8"))
    )
    assertion = signing_input + b"." + b64url(sign_rs256(signing_input, cred["private_key"]))

    body = urllib.parse.urlencode(
        {"grant_type": JWT_GRANT, "assertion": assertion.decode("ascii")}
    ).encode("ascii")

    request = urllib.request.Request(
        cred.get("token_uri", TOKEN_URL),
        data=body,
        headers={"Content-Type": "application/x-www-form-urlencoded"},
    )
    try:
        with urllib.request.urlopen(request, timeout=30) as response:
            return json.loads(response.read().decode("utf-8"))["access_token"]
    except urllib.error.HTTPError as e:
        # Текст ошибки Google содержит причину (нет доступа, не включён API, кривой ключ) —
        # показываем его целиком, иначе отладка превращается в гадание.
        sys.exit("Google не выдал токен (%s): %s" % (e.code, e.read().decode("utf-8", "replace")))


def run_report(token, property_id, body):
    request = urllib.request.Request(
        "%s/properties/%s:runReport" % (DATA_API, property_id),
        data=json.dumps(body).encode("utf-8"),
        headers={
            "Authorization": "Bearer " + token,
            "Content-Type": "application/json; charset=utf-8",
        },
    )
    try:
        with urllib.request.urlopen(request, timeout=60) as response:
            return json.loads(response.read().decode("utf-8"))
    except urllib.error.HTTPError as e:
        sys.exit("Data API вернул ошибку (%s): %s" % (e.code, e.read().decode("utf-8", "replace")))


def print_tsv(report):
    headers = [h["name"] for h in report.get("dimensionHeaders", [])]
    headers += [h["name"] for h in report.get("metricHeaders", [])]
    print("\t".join(headers))

    for row in report.get("rows", []):
        cells = [c.get("value", "") for c in row.get("dimensionValues", [])]
        cells += [c.get("value", "") for c in row.get("metricValues", [])]
        print("\t".join(cells))

    total = report.get("rowCount")
    if total is not None:
        print("# строк всего: %s, показано: %s" % (total, len(report.get("rows", []))),
              file=sys.stderr)


def main():
    parser = argparse.ArgumentParser(description="Отчёт GA4 через Data API")
    parser.add_argument("--start", default="28daysAgo",
                        help="начало периода: YYYY-MM-DD, NdaysAgo, yesterday, today")
    parser.add_argument("--end", default="yesterday", help="конец периода, те же форматы")
    parser.add_argument("--dimensions", default="pagePath",
                        help="через запятую: pagePath, date, sessionDefaultChannelGroup, country, deviceCategory")
    parser.add_argument("--metrics", default="screenPageViews,totalUsers",
                        help="через запятую: screenPageViews, totalUsers, sessions, engagementRate, averageSessionDuration")
    parser.add_argument("--limit", type=int, default=100, help="сколько строк вернуть")
    parser.add_argument("--offset", type=int, default=0, help="смещение для постраничного чтения")
    parser.add_argument("--order", default=None,
                        help="метрика для сортировки по убыванию, например screenPageViews")
    parser.add_argument("--json", action="store_true", help="выводить сырой ответ API")
    args = parser.parse_args()

    property_id = os.environ.get("GA4_PROPERTY_ID", "").strip() or DEFAULT_PROPERTY_ID

    body = {
        "dateRanges": [{"startDate": args.start, "endDate": args.end}],
        "dimensions": [{"name": d.strip()} for d in args.dimensions.split(",") if d.strip()],
        "metrics": [{"name": m.strip()} for m in args.metrics.split(",") if m.strip()],
        "limit": args.limit,
        "offset": args.offset,
    }
    if args.order:
        body["orderBys"] = [{"metric": {"metricName": args.order}, "desc": True}]

    cred = load_credentials()
    report = run_report(access_token(cred), property_id, body)

    if args.json:
        print(json.dumps(report, ensure_ascii=False, indent=2))
    else:
        print_tsv(report)


if __name__ == "__main__":
    main()
