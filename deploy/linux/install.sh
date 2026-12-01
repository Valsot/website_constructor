#!/usr/bin/env bash
# Установка и переустановка конструктора сайта на Linux (Ubuntu 22.04+/Debian 12+; на других — с готовым PostgreSQL).
# Запуск из распакованного архива: sudo ./install.sh [--port 8080] [--auto-update] [--reset-content]
#
# Каждый шаг безопасно повторять (переустановка = починка):
#   1. PostgreSQL: если нет — ставит из репозитория дистрибутива (apt). Запускает службу.
#   2. Роль и база: создаёт, если их нет (через локального суперпользователя postgres, без пароля).
#   3. Файлы — в /opt/site-constructor/app; config, logs, backups сохраняются.
#   4. Миграции и наполнение пустой базы исходной вёрсткой. Существующее содержимое не перезаписывается.
#   5. Служба systemd site-constructor (пользователь site-constructor, автозапуск, перезапуск при сбое).
#   6. По желанию — автообновление из релизов GitHub (таймер systemd, раз в сутки).
set -euo pipefail

PORT=8080
DIR=/opt/site-constructor
DB_NAME=site
DB_USER=siteconstructor
RESET=0
AUTO_UPDATE=0
REPO="Valsot/website_constructor"
while [[ $# -gt 0 ]]; do
  case "$1" in
    --port) PORT="$2"; shift 2 ;;
    --dir) DIR="$2"; shift 2 ;;
    --db) DB_NAME="$2"; shift 2 ;;
    --db-user) DB_USER="$2"; shift 2 ;;
    --reset-content) RESET=1; shift ;;
    --auto-update) AUTO_UPDATE=1; shift ;;
    --repo) REPO="$2"; shift 2 ;;
    *) echo "Неизвестный параметр: $1"; exit 2 ;;
  esac
done

SRC="$(cd "$(dirname "${BASH_SOURCE[0]}")" && pwd)"
APP="$DIR/app"; CONFIG="$DIR/config"; LOGS="$DIR/logs"; BACKUPS="$DIR/backups"
SVC_USER=site-constructor
UNIT=site-constructor
step() { echo; echo "==> $*"; }
fail() { echo "ОШИБКА: $*" >&2; exit 1; }

[[ $EUID -eq 0 ]] || fail "запустите через sudo"
[[ -x "$SRC/app/SiteConstructor.Web" ]] || fail "рядом со скриптом нет папки app с сайтом — распакуйте архив целиком"
VERSION="$(cat "$SRC/app/version.txt" 2>/dev/null || echo '?')"
echo "Установка конструктора сайта $VERSION: $DIR, порт $PORT, база $DB_NAME"

step "PostgreSQL"
if ! id postgres >/dev/null 2>&1; then
  if command -v apt-get >/dev/null 2>&1; then
    echo "PostgreSQL не найден — устанавливаю из репозитория дистрибутива."
    DEBIAN_FRONTEND=noninteractive apt-get update -qq
    DEBIAN_FRONTEND=noninteractive apt-get install -y -qq postgresql >/dev/null
  else
    fail "установите PostgreSQL (14+) средствами дистрибутива и запустите скрипт снова"
  fi
fi
if command -v systemctl >/dev/null 2>&1 && systemctl list-unit-files 2>/dev/null | grep -q '^postgresql'; then
  systemctl enable --now postgresql >/dev/null 2>&1 || true
elif command -v pg_ctlcluster >/dev/null 2>&1; then
  for c in $(pg_lsclusters -h | awk '$4!="online"{print $1" "$2}' | tr ' ' '/'); do pg_ctlcluster ${c%/*} ${c#*/} start || true; done
fi
for i in $(seq 1 20); do sudo -u postgres psql -tAc "select 1" >/dev/null 2>&1 && break; sleep 1; done
sudo -u postgres psql -tAc "select 1" >/dev/null 2>&1 || fail "PostgreSQL не отвечает"

step "Пользователь службы и папки"
id "$SVC_USER" >/dev/null 2>&1 || useradd --system --home "$DIR" --shell /usr/sbin/nologin "$SVC_USER"
mkdir -p "$APP" "$CONFIG" "$LOGS" "$BACKUPS"
chown "$SVC_USER:$SVC_USER" "$CONFIG" "$LOGS" "$BACKUPS"
chmod 700 "$CONFIG"

step "Роль и база «$DB_NAME»"
CONN_FILE="$CONFIG/connection.json"
DB_PASS=""
if [[ -f "$CONN_FILE" ]]; then
  DB_PASS="$(sed -n 's/.*Password=\([^;"]*\).*/\1/p' "$CONN_FILE")"
fi
psql_admin() { sudo -u postgres psql -v ON_ERROR_STOP=1 -tAc "$1" ${2:-postgres}; }
if [[ -n "$DB_PASS" ]] && PGPASSWORD="$DB_PASS" psql -h localhost -U "$DB_USER" -d "$DB_NAME" -tAc "select 1" >/dev/null 2>&1; then
  echo "Подключение сайта к базе работает — оставляю как есть."
else
  [[ -n "$DB_PASS" ]] || DB_PASS="$(set +o pipefail; tr -dc 'A-Za-z0-9' </dev/urandom | head -c 24)"
  if [[ "$(psql_admin "select 1 from pg_roles where rolname='$DB_USER'")" == "1" ]]; then
    psql_admin "alter role \"$DB_USER\" with login password '$DB_PASS'" >/dev/null; echo "Роль $DB_USER есть — пароль обновлён."
  else
    psql_admin "create role \"$DB_USER\" with login password '$DB_PASS'" >/dev/null; echo "Создана роль $DB_USER."
  fi
  if [[ "$(psql_admin "select 1 from pg_database where datname='$DB_NAME'")" == "1" ]]; then
    psql_admin "alter database \"$DB_NAME\" owner to \"$DB_USER\"" >/dev/null; echo "База $DB_NAME уже есть — данные сохранены."
  else
    psql_admin "create database \"$DB_NAME\" owner \"$DB_USER\" encoding 'UTF8' template template0" >/dev/null; echo "Создана база $DB_NAME."
  fi
  psql_admin "create schema if not exists site authorization \"$DB_USER\"" "$DB_NAME" >/dev/null
  printf '{\n  "ConnectionString": "Host=localhost;Port=5432;Database=%s;Username=%s;Password=%s"\n}\n' "$DB_NAME" "$DB_USER" "$DB_PASS" > "$CONN_FILE"
fi
chown "$SVC_USER:$SVC_USER" "$CONN_FILE"; chmod 600 "$CONN_FILE"

step "Файлы программы"
if systemctl is-active --quiet "$UNIT" 2>/dev/null; then systemctl stop "$UNIT"; fi
rm -rf "$APP"; mkdir -p "$APP"
cp -a "$SRC/app/." "$APP/"
cp -f "$SRC"/install.sh "$SRC"/update.sh "$SRC"/uninstall.sh "$DIR/" 2>/dev/null || true
cat > "$APP/appsettings.Production.json" <<JSON
{
  "Urls": "http://*:$PORT",
  "Site": { "ConfigDirectory": "$CONFIG" },
  "Logging": { "File": { "Directory": "$LOGS" } }
}
JSON
chmod -R a+rX "$APP"

step "Таблицы и содержимое"
run_app() { (cd "$APP" && sudo -u "$SVC_USER" env ASPNETCORE_ENVIRONMENT=Production HOME="$DIR" ./SiteConstructor.Web "$@"); }
run_app migrate || fail "не удалось подготовить базу"
if [[ $RESET -eq 1 ]]; then
  run_app backup --out "$BACKUPS/before-reset-$(date +%Y%m%d-%H%M).json"
  run_app apply-layout forward --mode all
fi

step "Служба systemd"
cat > /etc/systemd/system/$UNIT.service <<UNITFILE
[Unit]
Description=Конструктор сайта (порт $PORT)
After=network-online.target postgresql.service
Wants=postgresql.service

[Service]
Type=notify
User=$SVC_USER
WorkingDirectory=$APP
ExecStart=$APP/SiteConstructor.Web --contentRoot $APP
Environment=ASPNETCORE_ENVIRONMENT=Production
Environment=DOTNET_NOLOGO=1
Restart=always
RestartSec=10
NoNewPrivileges=true
ProtectSystem=full
ReadWritePaths=$CONFIG $LOGS $BACKUPS

[Install]
WantedBy=multi-user.target
UNITFILE
if command -v systemctl >/dev/null 2>&1 && [[ -d /run/systemd/system ]]; then
  systemctl daemon-reload
  systemctl enable --now "$UNIT" >/dev/null
else
  echo "systemd не запущен (контейнер?) — запускаю в фоне без службы."
  pkill -u "$SVC_USER" -f "$APP/SiteConstructor.Web" 2>/dev/null || true
  cd "$APP"
  setsid sudo -u "$SVC_USER" env ASPNETCORE_ENVIRONMENT=Production ./SiteConstructor.Web --contentRoot "$APP" >"$LOGS/stdout.log" 2>&1 </dev/null &
  disown
  cd - >/dev/null
fi

step "Проверка"
for i in $(seq 1 40); do
  code="$(curl -s -o /dev/null -w '%{http_code}' "http://localhost:$PORT/" || true)"
  [[ "$code" == "200" ]] && break
  sleep 1
done
[[ "${code:-}" == "200" ]] || fail "сайт не ответил за 40 секунд (код ${code:-нет}). Журнал: journalctl -u $UNIT, $LOGS"

if [[ $AUTO_UPDATE -eq 1 ]]; then
  step "Автообновление"
  printf 'REPO=%s\nPORT=%s\nDIR=%s\n' "$REPO" "$PORT" "$DIR" > "$CONFIG/update.env"
  cat > /etc/systemd/system/$UNIT-update.service <<U
[Unit]
Description=Обновление конструктора сайта из релизов GitHub
[Service]
Type=oneshot
ExecStart=$DIR/update.sh
U
  cat > /etc/systemd/system/$UNIT-update.timer <<U
[Unit]
Description=Ежедневная проверка обновлений конструктора сайта
[Timer]
OnCalendar=*-*-* 04:10
RandomizedDelaySec=1h
Persistent=true
[Install]
WantedBy=timers.target
U
  systemctl daemon-reload && systemctl enable --now $UNIT-update.timer >/dev/null
  echo "Включено: таймер $UNIT-update.timer"
fi

echo
echo "Готово! Версия $VERSION работает."
echo "  Сайт:    http://localhost:$PORT/"
echo "  Админка: http://localhost:$PORT/admin  (при первом входе создайте администратора)"
echo "  Для домена и HTTPS поставьте перед сайтом nginx/Caddy (см. docs/INSTALL.md)."
