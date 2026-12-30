#!/usr/bin/env bash
# localtunnel クライアントの再接続ラッパー。落ちたら5秒後に張り直す。
# 固定サブドメイン punipuni-private -> https://punipuni-private.loca.lt -> 127.0.0.1:8080
set -u
BASE="$HOME/workspace/punipuni_private"
cd "$BASE/tunnel" || exit 1
if [ -z "${https_proxy:-}" ] && [ -z "${HTTPS_PROXY:-}" ]; then
  echo "$(date '+%F %T') WARNING: https_proxy/HTTPS_PROXY unset; localtunnel client needs the egress proxy in this VM" >&2
fi
while true; do
  echo "$(date '+%F %T') starting localtunnel punipuni-private -> 127.0.0.1:8080"
  python3 "$BASE/tunnel/localtunnel_client.py" punipuni-private 8080
  echo "$(date '+%F %T') localtunnel client exited (rc=$?), restarting in 5s"
  sleep 5
done
