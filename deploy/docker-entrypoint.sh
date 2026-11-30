#!/bin/sh
# Fly.io (and Docker) volumes are mounted root-owned. Fix ownership of the data directory,
# then run the API as the image's non-root "app" user ($APP_UID, provided by the .NET base image).
set -eu

DATA_DIR="${DATA_DIR:-/data}"
APP_UID="${APP_UID:-1654}"

if [ "$(id -u)" = "0" ]; then
  mkdir -p "$DATA_DIR"
  chown -R "$APP_UID:$APP_UID" "$DATA_DIR"
  export HOME=/home/app
  exec setpriv --reuid="$APP_UID" --regid="$APP_UID" --clear-groups dotnet /app/Bellhop.Api.dll "$@"
fi

exec dotnet /app/Bellhop.Api.dll "$@"
