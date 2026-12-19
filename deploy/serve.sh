#!/bin/sh
# Starts winforms-nt serve with the applications in /opt/apps (deploy/Dockerfile):
#   PORT                  the port (8080; Railway sets it)
#   WINFORMS_NT_TOKEN     the pages need ?token=<it>; unset, anyone with the address can start sessions
#   WINFORMS_NT_SESSIONS  at most this many sessions of each application at once (10)
set -eu
set -- --host 0.0.0.0 --port "${PORT:-8080}" --max-sessions "${WINFORMS_NT_SESSIONS:-10}"
if [ -n "${WINFORMS_NT_TOKEN:-}" ]; then
  set -- "$@" --token "$WINFORMS_NT_TOKEN"
else
  set -- "$@" --insecure
fi

# The application of a folder: the one with a .runtimeconfig.json.
entry() {
  config=$(ls "$1"/*.runtimeconfig.json | head -n 1)
  echo "${config%.runtimeconfig.json}.dll"
}

count=$(ls -d /opt/apps/*/ | wc -l)
if [ "$count" -eq 1 ]; then
  set -- "$@" "$(entry /opt/apps/*/)"
else
  for dir in /opt/apps/*/; do
    name=$(basename "$dir")
    set -- "$@" --app "/$name=$(entry "$dir")"
  done
fi

exec dotnet /opt/winforms-nt/winforms-nt.dll serve "$@"
