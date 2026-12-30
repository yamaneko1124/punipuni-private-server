#!/usr/bin/env bash
# localtunnel (punipuni-private.loca.lt -> 127.0.0.1:8080) を常駐起動する。
# 既に起動中なら何もしない。停止は: kill -- -$(cat tunnel/tunnel.pid)  (プロセスグループごと)
# 注意: 再起動直後は旧接続がサブドメインを掴んでいて、固定URLが
# 再取得できるまで実測約60秒かかる。その間は外部から到達できない。
set -u
BASE="$HOME/workspace/punipuni_private"
LOG="$BASE/tunnel/tunnel.log"
PIDFILE="$BASE/tunnel/tunnel.pid"
mkdir -p "$BASE/tunnel"
touch "$LOG"

if [ -f "$PIDFILE" ] && kill -0 "$(cat "$PIDFILE")" 2>/dev/null \
   && grep -qa run_tunnel "/proc/$(cat "$PIDFILE")/cmdline" 2>/dev/null; then
  echo "tunnel already running pid=$(cat "$PIDFILE") url=$(cat "$BASE/tunnel/tunnel_url.txt" 2>/dev/null || echo unknown)"
  exit 0
fi
# 今回の起動分だけを見る (過去ログの成功行で誤判定しないため)
offset=$(wc -c <"$LOG")
# setsid で新しいプロセスグループにし、ラッパー+クライアントをまとめて止められるようにする
setsid nohup bash "$BASE/tunnel/run_tunnel.sh" >>"$LOG" 2>&1 </dev/null &
echo $! >"$PIDFILE"
echo "tunnel starting pid=$(cat "$PIDFILE") log=$LOG"
for i in $(seq 1 45); do
  sleep 2
  if tail -c +"$((offset + 1))" "$LOG" 2>/dev/null | grep -q "tunnel client threads="; then
    echo "tunnel up: https://punipuni-private.loca.lt (verify with ./status.sh)"
    exit 0
  fi
done
echo "tunnel did not acquire punipuni-private.loca.lt in 90s; see $LOG" >&2
tail -20 "$LOG" >&2
exit 1
