#!/usr/bin/env bash
# Puniemu本体(C#版)をこちら側(VM)で常駐起動し、localtunnel固定URLで外部公開する。
# URL: https://punipuni-private.loca.lt -> 127.0.0.1:8080
set -u
BASE="$HOME/workspace/punipuni_private"
HOSTED="$BASE/hosted_server"
SERVER="$BASE/server"
DOTNET="$BASE/tools/dotnet/dotnet"
mkdir -p "$BASE/tunnel"
if curl -s -o /dev/null -m 3 http://127.0.0.1:8080/diag; then
  echo "server already up"
else
  cd "$SERVER" || exit 1
  TMPDIR="$BASE/tools/tmp" setsid nohup "$DOTNET" "$SERVER/bin/Release/net8.0/Puniemu.dll" --urls http://0.0.0.0:8080 >>"$HOSTED/server_csharp.log" 2>&1 </dev/null &
  echo $! >"$HOSTED/server.pid"
  echo "Puniemu C# server starting pid=$(cat "$HOSTED/server.pid")"
  for i in $(seq 1 30); do
    sleep 1
    curl -s -o /dev/null -m 3 http://127.0.0.1:8080/diag && { echo "server up"; break; }
  done
fi
bash "$BASE/start_tunnel.sh" || true
echo "public URL: https://punipuni-private.loca.lt"
echo "diag: https://punipuni-private.loca.lt/diag"
echo "modmenu: https://punipuni-private.loca.lt/modmenu"
