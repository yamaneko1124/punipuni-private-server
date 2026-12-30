ぷにぷに私設サーバー（Muse側で立ててるやつ）のファイル一式
2026-12-30 版

中身
- Src/ Resources/ appsettings.json puni_config.json modmenu.html : Puniemu本体(C#)＋マスタ＋設定
- hosted_server/start_hosted.sh : サーバー＋トンネル起動スクリプト
- start_tunnel.sh tunnel/ : localtunnelクライアント（固定サブドメイン punipuni-private）
- data/ : 空。起動すると puniemu_db.json がここに作られる

入れてないもの
- リソース素材キャッシュ data/resource_cache（1.4GB、punidata由来）
- アカウントDB、管理画面トークン、ログ、ビルド生成物(bin/obj)

立て方（Ubuntu想定）
1. .NET SDK 8 を入れる
2. このフォルダで: dotnet run -c Release
   → http://0.0.0.0:8080 で待受。PostgreSQL不要（JSONファイルDB）
3. 外部公開するなら localtunnel 等で 8080 を公開し、
   appsettings.json の GameServerURL / DataDownloadURL をそのURLに合わせる
4. APK側は接続先をそのURLにし、全通信に Bypass-Tunnel-Reminder: 1 を付ける（localtunnelの場合）

設定
- appsettings.json: GameVersion 4.181.0 / 接続先URL / Urls
- puni_config.json: ワイポ・Yマネー初期値、全キャラ解放、ガシャ設定
