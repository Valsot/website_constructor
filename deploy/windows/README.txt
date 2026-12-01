КОНСТРУКТОР САЙТА — УСТАНОВКА НА WINDOWS
=========================================

Что нужно: Windows 10/11 или Windows Server 2019+, права администратора, интернет (для установки PostgreSQL через winget;
без интернета — положите установщик PostgreSQL 17 рядом и укажите -PostgresInstaller).

УСТАНОВКА
  1. Распакуйте архив SiteConstructor-win-x64.zip целиком.
  2. Двойной клик по install.cmd. Окно попросит права администратора.
  3. В конце откроется http://localhost:8080/admin — создайте администратора.

  Что ставится: PostgreSQL 17 (если его нет), база «site», служба Windows «SiteConstructor» в C:\SiteConstructor.
  Пароль суперпользователя PostgreSQL сохраняется в C:\SiteConstructor\config\postgres-admin.json
  (читать могут только администраторы) — он нужен для починки базы при переустановке.

ПАРАМЕТРЫ (дописываются после install.cmd)
  -Port 80                 другой порт
  -AutoUpdate              ставить новые версии автоматически (каждую ночь, из релизов GitHub)
  -PublicNetwork           открыть порт и в общественной сети (сервер в интернете)
  -PgHost сервер -PgAdminUser postgres -PgAdminPassword ...   использовать существующий PostgreSQL
  -ResetContent            вернуть исходную вёрстку (текущий сайт сохранится резервной копией)

ПЕРЕУСТАНОВКА И ЧИНКА
  Просто запустите install.cmd ещё раз. Он:
   - не трогает существующую базу и содержимое;
   - создаст базу заново, если её удалили, и наполнит исходной вёрсткой;
   - восстановит службу, правило брандмауэра и файлы программы.
  Если случайно удалили страницы в админке — их можно вернуть: «Страницы» → «История версий» или
  «Вёрстки» → применить сохранённую/автосохранённую вёрстку.

ОБНОВЛЕНИЕ
  Вручную: C:\SiteConstructor\update.ps1 (правой кнопкой → «Выполнить с помощью PowerShell» от администратора).
  Автоматически: install.cmd -AutoUpdate (или update.ps1 -Register).
  Перед обновлением делается резервная копия сайта в C:\SiteConstructor\backups.

РЕЗЕРВНАЯ КОПИЯ И ПЕРЕНОС
  В админке: «Вёрстки» → «Скачать текущий сайт файлом» (один JSON со всеми страницами, статьями и картинками).
  Из командной строки (в папке C:\SiteConstructor\app):
    SiteConstructor.Web.exe backup --out C:\SiteConstructor\backups\site.json
    SiteConstructor.Web.exe apply-layout C:\путь\site.json --mode all       (восстановить)
  Заявки и учётные записи в файл вёрстки не входят — для полной копии используйте pg_dump.

ЗАБЫЛИ ПАРОЛЬ АДМИНКИ
  В папке C:\SiteConstructor\app от администратора:
    set ASPNETCORE_ENVIRONMENT=Production
    SiteConstructor.Web.exe reset-password admin НовыйПароль123

УДАЛЕНИЕ
  uninstall.cmd                  — программа и служба (база и config сохраняются)
  uninstall.cmd -RemoveDatabase  — и база (перед удалением выгружается резервная копия)
  uninstall.cmd -RemoveAll       — всё, включая папку C:\SiteConstructor

ЖУРНАЛЫ
  C:\SiteConstructor\logs\site-*.log, update-*.log
