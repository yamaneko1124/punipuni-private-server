#!/usr/bin/env python3
"""localtunnel クライアント（標準ライブラリのみ、HTTPプロキシ経由）。
固定サブドメインで 127.0.0.1:<port> を https://<sub>.loca.lt に公開する。
使い方: python3 localtunnel_client.py <subdomain> [port=8080]

注意 (2026-12-30 監査):
- localtunnel の max_conn_count は実測2。待機ソケットをそれより多く
  張ると、使われないソケットが egress プロキシ側で静かに切断され
  (半開き)、localtunnel がその死んだソケットへリクエストを割り当てて
  空応答 (curl rc=52、サーバー未到達) が約10%発生した。
  そのため待機ソケットは max_conn_count 本だけにする。
- 待機ソケットは 35〜55秒 (ランダム) で自ら張り直す。プロキシの
  アイドル切断より先に更新し、スレッド同士の同時失効も避ける。
- Keep-Alive で掴んだままの接続があると2本枠が詰まるため relay に
  アイドル上限 (15秒) を付けている。
"""
import base64
import json
import os
import random
import select
import socket
import sys
import threading
import time
import urllib.request
from urllib.parse import unquote, urlparse

SUBDOMAIN = sys.argv[1]
LOCAL = ("127.0.0.1", int(sys.argv[2]) if len(sys.argv) > 2 else 8080)
stop = threading.Event()


def log(msg):
    print(f"{time.strftime('%F %T')} {msg}", flush=True)


def proxy_connect(host, port):
    """プロキシ経由で接続し (socket, CONNECT応答の余りバイト) を返す。"""
    proxy_url = os.environ.get("https_proxy") or os.environ.get("HTTPS_PROXY")
    if not proxy_url:
        # プロキシ無しの普通のLinux: 直接接続
        s = socket.create_connection((host, port), timeout=20)
        s.setsockopt(socket.SOL_SOCKET, socket.SO_KEEPALIVE, 1)
        return s, b""
    proxy = urlparse(proxy_url)
    s = socket.create_connection((proxy.hostname, proxy.port or 3128), timeout=20)
    s.setsockopt(socket.SOL_SOCKET, socket.SO_KEEPALIVE, 1)
    auth = ""
    if proxy.username:
        cred = f"{unquote(proxy.username)}:{unquote(proxy.password or '')}"
        auth = "Proxy-Authorization: Basic " + base64.b64encode(cred.encode()).decode() + "\r\n"
    s.sendall(f"CONNECT {host}:{port} HTTP/1.1\r\nHost: {host}:{port}\r\n{auth}\r\n".encode())
    resp = b""
    while b"\r\n\r\n" not in resp:
        chunk = s.recv(4096)
        if not chunk:
            raise ConnectionError("proxy closed")
        resp += chunk
    head, _, leftover = resp.partition(b"\r\n\r\n")
    if b" 200 " not in head.split(b"\r\n")[0]:
        raise ConnectionError(f"proxy CONNECT failed: {head[:200]!r}")
    return s, leftover


def relay(a, b):
    a.setblocking(False)
    b.setblocking(False)
    idle_rounds = 0
    while not stop.is_set():
        r, _, _ = select.select([a, b], [], [], 5)
        if not r:
            # 15秒無通信なら接続を解放して次のリクエストに回す
            # (max_conn=2 のため Keep-Alive の掴みっぱなしが致命的)
            idle_rounds += 1
            if idle_rounds >= 3:
                return
            continue
        idle_rounds = 0
        for src, dst in ((a, b), (b, a)):
            if src in r:
                try:
                    data = src.recv(65536)
                except OSError:
                    return
                if not data:
                    return
                dst.setblocking(True)
                dst.settimeout(30)
                try:
                    dst.sendall(data)
                except OSError:
                    return
                dst.setblocking(False)


def tunnel_conn(port, idx, start_delay):
    """トンネル接続1本: リクエストが来たらローカルへ中継し、終わったら張り直す。"""
    if start_delay:
        time.sleep(start_delay)
    while not stop.is_set():
        remote = None
        local = None
        try:
            remote, first = proxy_connect("localtunnel.me", port)
            if not first:
                # プロキシのアイドル切断で半開きになる前に自ら更新する。
                # ランダム化して全スレッド同時失効 (その間の空応答) を避ける。
                remote.settimeout(random.uniform(35, 55))
                first = remote.recv(65536)
            if not first:
                # localtunnel側が待機ソケットを閉じた。以前は無言で
                # 張り直していたため空応答の原因が見えなかった。
                log(f"tunnel conn[{idx}] closed by peer while idle; reconnecting")
                remote.close()
                time.sleep(random.uniform(0.5, 2))
                continue
            local = socket.create_connection(LOCAL, timeout=10)
            local.sendall(first)
            relay(remote, local)
        except socket.timeout:
            # 待機ソケットの定期更新 (正常系)。ログは出さない。
            pass
        except Exception as e:  # noqa: BLE001
            log(f"tunnel conn[{idx}] error: {e}")
            time.sleep(random.uniform(1, 4))
        finally:
            for s in (local, remote):
                if s is not None:
                    try:
                        s.close()
                    except OSError:
                        pass


def main():
    backoff = 5
    while not stop.is_set():
        try:
            req = urllib.request.Request(
                f"https://localtunnel.me/{SUBDOMAIN}",
                headers={"User-Agent": "localtunnel-client/1.0",
                         "Bypass-Tunnel-Reminder": "1"})
            with urllib.request.urlopen(req, timeout=20) as r:
                info = json.loads(r.read())
            log(f"tunnel: {info['url']} port={info['port']} "
                f"max_conn={info['max_conn_count']}")
            if f"//{SUBDOMAIN}." not in info["url"]:
                # 固定サブドメインが旧接続に掴まれている間はランダムURLが返る。
                # APKに焼いたホストと一致しないので使わず、解放を待って再試行する。
                log("subdomain not granted yet; retrying in 15s")
                time.sleep(15)
                continue
            backoff = 5
            with open(os.path.join(os.path.dirname(os.path.abspath(__file__)), "tunnel_url.txt"), "w") as f:
                f.write(info["url"])
            # 待機ソケットは max_conn_count 本だけ (冒頭の注意参照)。
            # TUNNEL_CONNS で明示指定した場合のみその本数にする。
            n_conns = int(os.environ.get("TUNNEL_CONNS", "0")) or info["max_conn_count"]
            threads = [
                threading.Thread(
                    target=tunnel_conn,
                    # 起動をずらして定期更新のタイミングを分散させる
                    args=(info["port"], i, i * 11),
                    daemon=True,
                )
                for i in range(max(1, n_conns))
            ]
            log(f"tunnel client threads={len(threads)}")
            for t in threads:
                t.start()
            # 接続スレッドは内部で張り直し続ける。ここでは生存確認だけ。
            while all(t.is_alive() for t in threads):
                time.sleep(30)
            log("a tunnel thread died; restarting client")
        except Exception as e:  # noqa: BLE001
            log(f"tunnel setup error: {e}; retrying in {backoff}s")
            time.sleep(backoff)
            backoff = min(backoff * 2, 120)
            backoff = min(backoff * 2, 60)


if __name__ == "__main__":
    main()
