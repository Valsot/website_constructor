#!/usr/bin/env bash
# Обновление из релизов GitHub: sudo ./update.sh [версия]. Резервная копия сайта — в backups перед установкой.
set -euo pipefail
DIR=/opt/site-constructor; REPO="Valsot/website_constructor"; PORT=8080
[[ -f "$DIR/config/update.env" ]] && source "$DIR/config/update.env"
WANT="${1:-}"
api="https://api.github.com/repos/$REPO/releases/latest"
[[ -n "$WANT" ]] && api="https://api.github.com/repos/$REPO/releases/tags/v$WANT"
json="$(curl -fsSL -H 'User-Agent: SiteConstructor-Updater' "$api")"
latest="$(printf '%s' "$json" | grep -m1 '"tag_name"' | sed 's/.*"v\{0,1\}\([0-9.]*\)".*/\1/')"
installed="$(cat "$DIR/app/version.txt" 2>/dev/null || echo 0.0.0)"
if [[ -z "$WANT" ]] && [[ "$(printf '%s\n%s\n' "$latest" "$installed" | sort -V | tail -1)" == "$installed" ]]; then
  echo "Установлена $installed, последняя $latest — обновлять нечего."; exit 0
fi
echo "Обновляю $installed → $latest"
url="$(printf '%s' "$json" | grep -o '"browser_download_url": *"[^"]*SiteConstructor-linux-x64.tar.gz"' | sed 's/.*"\(http[^"]*\)"/\1/')"
[[ -n "$url" ]] || { echo "В релизе нет SiteConstructor-linux-x64.tar.gz"; exit 1; }
work="$(mktemp -d)"; trap 'rm -rf "$work"' EXIT
curl -fsSL -o "$work/pkg.tar.gz" "$url"
if curl -fsSL -o "$work/pkg.sha256" "$url.sha256"; then
  [[ "$(cut -d' ' -f1 "$work/pkg.sha256")" == "$(sha256sum "$work/pkg.tar.gz" | cut -d' ' -f1)" ]] || { echo "Контрольная сумма не совпала"; exit 1; }
fi
tar -xzf "$work/pkg.tar.gz" -C "$work"
(cd "$DIR/app" && sudo -u site-constructor env ASPNETCORE_ENVIRONMENT=Production ./SiteConstructor.Web backup --out "$DIR/backups/before-update-$installed-$(date +%Y%m%d-%H%M).json") || true
ls -1t "$DIR"/backups/before-update-*.json 2>/dev/null | tail -n +11 | xargs -r rm -f
bash "$(find "$work" -name install.sh | head -1)" --port "$PORT" --dir "$DIR"
