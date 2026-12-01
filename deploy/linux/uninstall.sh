#!/usr/bin/env bash
# Удаление: sudo ./uninstall.sh [--remove-database] [--remove-all]. По умолчанию база, config и backups сохраняются.
set -euo pipefail
DIR=/opt/site-constructor; RMDB=0; RMALL=0
for a in "$@"; do case "$a" in --remove-database) RMDB=1 ;; --remove-all) RMALL=1 ;; esac; done
systemctl disable --now site-constructor-update.timer 2>/dev/null || true
systemctl disable --now site-constructor 2>/dev/null || true
rm -f /etc/systemd/system/site-constructor*.service /etc/systemd/system/site-constructor-update.timer
systemctl daemon-reload 2>/dev/null || true
if [[ $RMDB -eq 1 ]]; then
  (cd "$DIR/app" && sudo -u site-constructor env ASPNETCORE_ENVIRONMENT=Production ./SiteConstructor.Web backup --out "$DIR/backups/before-uninstall-$(date +%Y%m%d-%H%M).json") || true
  db="$(sed -n 's/.*Database=\([^;"]*\).*/\1/p' "$DIR/config/connection.json")"
  sudo -u postgres psql -c "drop database if exists \"$db\" with (force)"
fi
if [[ $RMALL -eq 1 ]]; then rm -rf "$DIR"; userdel site-constructor 2>/dev/null || true; else rm -rf "$DIR/app"; fi
echo "Удалено. $( [[ $RMALL -eq 1 ]] || echo "Папки config и backups в $DIR сохранены.")"
