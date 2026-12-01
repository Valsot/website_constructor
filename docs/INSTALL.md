# Установка, переустановка, обновление

## Windows (10/11, Server 2019+)
1. Распаковать `SiteConstructor-win-x64.zip`, запустить `install.cmd` (права администратора).
2. Установщик: PostgreSQL 17 через winget (если нет) → роль `siteconstructor` и база `site` (если нет) → файлы в
   `C:\SiteConstructor\app` → миграции и наполнение пустой базы → служба `SiteConstructor` (LOCAL SERVICE, автозапуск) → брандмауэр.
3. Открыть `http://localhost:8080/admin`, создать администратора.

Параметры: `-Port`, `-AutoUpdate`, `-PublicNetwork`, `-PgHost/-PgAdminUser/-PgAdminPassword` (свой PostgreSQL),
`-PostgresInstaller путь.exe` (без интернета), `-ResetContent`. Полный список — `deploy/windows/README.txt`.

## Linux (Ubuntu 22.04+/Debian 12+)
```bash
tar -xzf SiteConstructor-linux-x64.tar.gz -C /tmp/sc && sudo /tmp/sc/install.sh --port 8080 [--auto-update]
```
PostgreSQL ставится из apt, если его нет; служба systemd `site-constructor`, файлы в `/opt/site-constructor`.
Для домена и HTTPS поставьте перед сайтом nginx или Caddy (сайт понимает заголовки X-Forwarded-*), например Caddy:
```
example.ru {
    reverse_proxy localhost:8080
}
```

## Переустановка = починка
Повторный запуск установщика безопасен:
- существующая база и содержимое не перезаписываются;
- если базу удалили — создаётся заново и наполняется исходной вёрсткой;
- если сайт не может подключиться (сменили пароль роли) — пароль роли выставляется заново;
- служба, права и правило брандмауэра восстанавливаются.

Случайно удалили страницу или блоки в админке — «Страницы → История версий» или «Вёрстки» (автосохранения «До применения…»).
`-ResetContent` / `--reset-content` — вернуть исходную вёрстку целиком (текущий сайт сохранится в `backups`).

## Обновления
Релиз создаётся тегом `vX.Y.Z` (workflow «Релиз»). Установленный сайт обновляется:
- вручную: `update.ps1` / `sudo /opt/site-constructor/update.sh`;
- автоматически: установщик с `-AutoUpdate` / `--auto-update` (раз в сутки ночью).
Перед обновлением — резервная копия сайта в `backups/before-update-*.json`, архив проверяется по SHA-256.
Миграции базы применяются автоматически.

## Резервные копии
- Файл вёрстки (страницы, статьи, оформление, картинки): админка «Вёрстки → Скачать текущий сайт» или `SiteConstructor.Web backup --out файл.json`.
- Полная копия (с заявками и учётными записями): `pg_dump`.
