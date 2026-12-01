# Архитектура

## 1. Состав
- `src/SiteConstructor.Ui` — Razor-библиотека без зависимостей от сервера: `Blocks/`, модели и вёрстки (`Site/` — разметка,
  тема, значки, `LayoutPackage`, встроенные вёрстки), компоненты блоков и сайта, формы редактора (`ObjectEditor` и др.).
  Данные и картинки компоненты берут через интерфейсы `ISiteData` и `IMediaCatalog` (`Site/Contracts.cs`).
- `src/SiteConstructor.Web` — сервер (ASP.NET Core, .NET 10): БД, админка, установка. Реализует интерфейсы через `SiteStore` и `ServerMediaCatalog`.
- `src/SiteConstructor.Demo` — Blazor WebAssembly для GitHub Pages (§7).

Папки сервера (`src/SiteConstructor.Web`) и библиотеки:

| Папка | Что внутри |
|---|---|
| `Data/` | `SiteDbContext` (схема `site`), сущности, миграции, подключение к БД, начальное наполнение |
| `Blocks/` | типы блоков: классы настроек с атрибутами `[Field]` и реестр `BlockTypes` |
| `Site/` | чтение для сайта (`SiteStore` + кэш), тема, значки, разметка текста, медиатека, вёрстки, демо-содержимое, эндпоинты |
| `Admin/` | сервисы админки: страницы и версии, статьи, заявки, настройки, редакторы |
| `Components/Blocks` | отрисовка блоков (статический SSR) |
| `Components/Admin` | интерактивная админка; `ObjectEditor` строит форму по `[Field]` |
| `Cli.cs` | команды migrate / backup / apply-layout / reset-password / export |

## 2. Данные (PostgreSQL, схема `site`)
- `Pages` — адрес, заголовок, SEO, своё меню (`OptionsJson`).
- `PageVersions` — `Draft` / `Published` / `Archived`. Правится только черновик; публикация архивирует прежнюю версию.
- `Blocks` — тип, порядок, видимость, фон (`Style`), якорь, настройки JSON в тексте.
- `Settings` — одна строка: контакты и меню (`SettingsJson`), тема (`ThemeJson`).
- `MediaFiles` — картинки в `bytea` (JPEG/PNG/WebP/GIF, без SVG), отдаются по `/media/{id}` с годовым кэшем.
- `Articles`, `Leads`, `Editors` (PBKDF2), `Layouts` (сохранённые вёрстки, JSON-пакет).

Время — UTC (`timestamptz`), показ — Europe/Moscow. Телефоны заявок — E.164. Миграции — EF Core, применяются при запуске
и командой `migrate`; история — `site.__EFMigrationsHistory`.

## 3. Блоки
Новый тип блока = класс настроек в `Blocks/BlockSettings.cs` (свойства с `[Field]`) + компонент в `Components/Blocks`
+ строка в `BlockTypes.List`. Форма в админке строится сама: строки, многострочный текст, разметка, картинка, ссылка,
значок, цвет, перечисления, списки строк и списки объектов (вложенные). `OnlyFor` скрывает поля чужого варианта вёрстки.
Тексты — без HTML: упрощённая разметка (`Site/MiniMarkup.cs`), всё экранируется; ссылки — только безопасные схемы.

## 4. Вёрстки
`LayoutPackage` (`site-constructor/layout@1`) — весь сайт в одном JSON: тема, настройки, страницы с блоками, статьи,
картинки (base64). Встроенные вёрстки — в коде (`BuiltInLayouts`), поэтому есть в любой установке.
Применение: только тема / тема и страницы / всё; перед применением — автосохранение текущего сайта (хранится 10 последних).
Ссылки `/media/{id}` при переносе пересчитываются.

## 5. Сайт и админка
- Публичные страницы — статический SSR, лёгкий `site.js` (шапка, меню, появление, лента отзывов, форма). Работает без JS.
- `/admin` — Blazor interactive server, вход по куке (`.SiteConstructor.Admin`), защита от перебора, первый вход создаёт администратора.
- Предпросмотр черновика — `/admin/preview/{versionId}` в iframe конструктора (`preview.js` ↔ `admin.js`, postMessage).
- `/ustanovka` — подключение к PostgreSQL вручную (только с localhost), если установщик не использовался.
- Кэш опубликованного содержимого в памяти, сбрасывается при любом изменении.

## 6. Развёртывание
- `deploy/windows` — install/update/uninstall (PowerShell), служба Windows, PostgreSQL через winget.
- `deploy/linux` — install/update/uninstall (bash), systemd, PostgreSQL из apt.
- `deploy/build-package.sh` — автономные сборки win-x64 и linux-x64; workflow «Релиз» по тегу `v*`.
- Workflow «Предпросмотр на GitHub Pages» — команда `export` по трём встроенным вёрсткам, демо-админка (`/demo/`) и скриншоты админки.

## 7. Демо-админка в браузере (`SiteConstructor.Demo`)
- Весь демо-сайт — один `LayoutPackage` в `localStorage` (`DemoState`). Без сервера, без входа; «Сбросить демо» возвращает исходную вёрстку.
- Одна страница `index.html` в трёх режимах: админка; `?mode=preview&page=/…` — предпросмотр в iframe конструктора
  (перерисовывается по событию `storage`, клик по блоку → `postMessage` в админку); `?mode=site&path=/…` — демо-сайт.
- Блоки, вёрстки, формы — те же компоненты из `SiteConstructor.Ui`; стили, `site.js` и картинки подключаются из `SiteConstructor.Web/wwwroot` (ссылки в csproj).
- Нет черновиков/публикации, истории версий, заявок и учётных записей — это есть только в установленной версии.
