#!/usr/bin/env bash
# Сборка архивов для установки: dist/SiteConstructor-win-x64.zip и dist/SiteConstructor-linux-x64.tar.gz (+ .sha256).
# Автономная сборка (.NET внутри), на сервере ничего, кроме PostgreSQL, не нужно.
# Использование: deploy/build-package.sh [версия]   (по умолчанию — из тега git или 0.0.0-dev)
set -euo pipefail
ROOT="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd)"
VERSION="${1:-$(git -C "$ROOT" describe --tags --abbrev=0 2>/dev/null | sed 's/^v//' || true)}"
VERSION="${VERSION:-0.0.0}"
DIST="$ROOT/dist"; rm -rf "$DIST"; mkdir -p "$DIST"
for rid in win-x64 linux-x64; do
  out="$DIST/$rid"
  dotnet publish "$ROOT/src/SiteConstructor.Web/SiteConstructor.Web.csproj" -c Release -r "$rid" --self-contained true \
    -p:Version="$VERSION" -p:PublishSingleFile=false -p:DebugType=none -o "$out/app" --nologo -v q
  echo "$VERSION" > "$out/app/version.txt"
  rm -f "$out/app/appsettings.Development.json"
  if [[ $rid == win-x64 ]]; then
    cp "$ROOT"/deploy/windows/* "$out/"
    (cd "$out" && zip -qr "$DIST/SiteConstructor-win-x64.zip" .)
    (cd "$DIST" && sha256sum SiteConstructor-win-x64.zip > SiteConstructor-win-x64.zip.sha256)
  else
    cp "$ROOT"/deploy/linux/* "$out/"
    chmod +x "$out"/*.sh "$out/app/SiteConstructor.Web"
    tar -czf "$DIST/SiteConstructor-linux-x64.tar.gz" -C "$out" .
    (cd "$DIST" && sha256sum SiteConstructor-linux-x64.tar.gz > SiteConstructor-linux-x64.tar.gz.sha256)
  fi
done
ls -la "$DIST"
