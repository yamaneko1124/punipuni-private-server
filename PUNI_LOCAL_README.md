# Puniemu ローカル個人利用版

upstream (SuperTavor/puniemu) を個人利用向けに改変したもの。公開配布しないこと。

## 起動

```bash
cd ~/workspace/punipuni_private/server
export TMPDIR=$HOME/workspace/punipuni_private/tools/tmp   # /tmp が小さい環境向け
~/workspace/punipuni_private/tools/dotnet/dotnet run -c Release
# http://0.0.0.0:8080 で待受 (appsettings.json の Urls)
```

- DB: PostgreSQL/Supabase 不要。`data/puniemu_db.json` にファイル保存
  (環境変数 `PUNIEMU_DB_PATH` で変更可)。
- 設定: `appsettings.json` (GameVersion=4.180.0 / IsWibWob=false /
  DataDownloadURL=https://punipuni-private.loca.lt/eal ※リソースDLは /eal プロキシ+キャッシュ経由 (上流 ResourceUpstreamURL=公式CDN) /
  UseHttpsRedirect=false)。
- マスタ: `Resources/*.txt`。起動時にディスク上のファイルが埋め込みより優先される。
  生の tableData テキスト (`ywp_mst_*.txt`) を置けば自動で
  `{"tableData": ...}` にラップして読む。全文マスタが来たら
  `Tools_local/import_master.py` (ZIP用) または単に Resources/ へ .txt を
  コピーするだけで差し替え可能。再ビルド不要 (再起動は必要)。

## いじれる化: puni_config.json

新規アカウント作成時に反映される (既存垢には遡及しない)。変更後は再起動。

| キー | 既定値 | 意味 |
|---|---|---|
| `initialYPoint` | 999999999 | 初期Yポイント(ワイポ)。item 80101 の所持数として付与 |
| `initialYMoney` | 999999999 | 初期Yマネー |
| `unlockAllYoukai` | true | 全キャラ解放。false で初期5体のみ |
| `youkaiLevel` | "max" | 解放時のレベル。"max" か数値 (各妖怪の上限でクランプ) |
| `youkaiSkillLevel` | 7 | わざレベル (1〜7)。7だとガシャ排出は変換アイテム化する |
| `youkaiTypes` | [1] | 解放対象の妖怪タイプ (ywp_mst_youkai 3列目)。1=通常妖怪 |
| `minRarity` | 1 | 解放対象の最低レアリティ (1=E … 14=UZ+) |
| `gacha.poolMode` | "choiceOrAll" | 排出プール。choiceOrAll=ywp_mst_gacha_youkai_choice があればそれ、無ければ全妖怪 / all=常に全妖怪 |
| `gacha.rarityWeights` | 高レア重め | レアリティ別相対ウェイト (1=E…14=UZ+) |
| `gacha.priceOverride` | null | null=マスタ価格。`{"type":"free"}` / `{"type":"ymoney","amount":3000}` / `{"type":"ypoint","amount":1}` |
| `gacha.maxedMode` | "convert" | わざMAX排出時: convert=変換アイテム / reroll=未MAXまで引き直し |
| `gacha.customYoukaiIds` | [] | 非空なら全ガシャのプールがこの妖怪ID一覧になる |

全キャラ解放の実数: ywp_mst_youkai 4727件中、type=1・レアリティ>=1・
MaxLevel>0 の 2726体を所持+図鑑登録 (見た/友達) 状態で付与。
ボス系 (type=3等) は含まない。含めたい場合は youkaiTypes に追加
(クライアントが壊れる可能性あり、未検証)。

## マスタデータの状態 (2026-12-24 更新)

- 実データ: 2026-12-24 06:31 取得の master_latest.zip 由来 153テーブル
  (.txt 97件 = 生tableData、.json 56件 = {"data":[...],"version":N} 形式。
  appVer 4.180.0 / mstVersionMaster 16958 / manifest missing 48件)。
  `Tools_local/import_master.py [zip]` で取り込み (.json は公式形状のまま
  Resources/<table>.txt として保存。ywp_mst_event は素のJSONリスト)。
  取り込み前の Resources は `../backups/resources_pre_master2_20261224_0638.tar.gz`。
- getMaster (ALL_TABLE 114件): 実データ107件。空は公式でも空の5件
  (event_match / event_watch_assist / event_group_assist /
  event_group_assist_disp / event_level) と未取得2件
  (ywp_mst_sound / ywp_mst_key_value)。
- コード直接参照でまだ不足 (暫定スタブ): ywp_mst_daily_event_mission,
  ywp_mst_game_const, 極系4件 (goku_menu/story/youkai_intro/
  youkai_intro_release), コレクション系4件 (youkai_collect/effect/reward,
  youkai_intro), ywp_mst_score_attack_league。
- `stage_data` / `mission_cfg` 等の Puniemu 独自リソースは空スタブのまま。
  マップ表示 (map.nhn: mst_map 122件/mst_event 23件) とミッション一覧
  (getMission: mst_mission 914件) は API レベルで応答するが、
  ステージ進行 (gameStart は "Missing stageId" 応答) と
  ミッション進行・報酬は実質未対応。実機での表示は未確認。

## 疎通テスト

```bash
~/workspace/punipuni_private/tools/venv/bin/python Tools_local/test_client.py
# init -> L5ID active/create_gdkey -> createUser -> login -> getMaster -> executeGacha
```

## 接続先・L5IDエイリアス

- `appsettings.json` の `GameServerURL` (既定
  `https://punipuni-private.loca.lt`) が init 応答の `gameServerUrl` /
  `webServerIp` としてクライアントに渡る。リソース (`imgServer`) は
  公式CDNのまま。トンネルの詳細は `../tunnel/README_tunnel.md`。
- uniplay形式の初期URL (ホストだけ差し替え) に対応するため、
  `/api/v1/active` と `/api/v1/create_gdkey` (末尾スラッシュ有無・GET/POST
  どちらも) を L5ID ハンドラのエイリアスとして追加済み。従来の
  `/l5id/api/v1/...` もそのまま使える。

## 全ガシャ表示: gacha.showAll

`puni_config.json` の `gacha.showAll` (既定 true):

- true: `ywp_mst_gacha` 全345件の開始日/終了日/表示終了日を
  常時開催 (2015-01-01〜9999-01-01) に書き換えて配信するので、
  コラボ・期間限定を含む全ガシャが一覧に出る。バナー/名前/価格等の
  他列はマスタ値のまま。getMaster / initGacha / login で同じ表を返す。
  コインガシャはコイン未所持でも実行できる (減算なし)。
- false: マスタの期間・価格どおり (従来動作)。
- 345件表示でクライアントが重くなる/落ちるかは実機未確認。
  重い場合は管理画面かこのキーで false に戻す。
- 反映はクライアントのマスタ再取得 (アプリ再起動等) 後。
  mstVersionMaster は変えていないため、キャッシュ済みマスタでは
  切り替わりが見えないことがある。

## 管理画面 (mod menu) と管理API

スマホブラウザで `https://punipuni-private.loca.lt/modmenu` を開く
(トンネルの警告ページが出たら進むボタンを押す。ゲーム内WebViewの
`/help/inquiry/top.nhn` でも同じ画面が出る)。現在値表示、ワイポ/
Yマネー/ひとだまの数値入力+反映、プリセット (全部MAX等)、
全キャラ再付与、ガシャ全表示/プール/確率ウェイト/価格上書きを
その場で変更できる。

- 認証: トークン必須。サーバー側 `modmenu_token.txt` (chmod 600) に
  保存され、画面で一度入力すると端末の localStorage に残る。
  トークン値はこのREADMEには書かない。
- 適用範囲: 既存の全アカウント (画面で userId 指定も可) ＋
  `puni_config.json` の新規作成時初期値。変更は JSON DB と
  puni_config.json に即時書き込まれ、サーバー再起動でも消えない。
- ゲーム内反映: 再ログイン (またはユーザーデータ再取得の画面遷移) 後。
  ガシャ一覧はマスタ再取得後。
- 管理API契約 (画面も同じAPIを使う):

```
POST /admin/api
Header: X-Mod-Token: <トークン>
{"action":"get"}                        -> {"ok":true,"ypoint":N,"ymoney":N,"hitodama":N,"showAll":bool}
{"action":"set","ypoint":N,"ymoney":N,"hitodama":N}   (各項目省略可)
{"action":"unlockAll"}                  -> 全キャラ再付与
{"action":"gacha","showAll":bool}       -> ガシャ全表示切替
認証失敗は 401 {"ok":false}。応答は常にJSON。
```

- `initialHitodama` (既定5) も puni_config / 管理画面で変更可能。
  ひとだま合計値で、無料分は最大5、残りは有料分として付与される。
  5未満に設定すると時間回復で5まで増えることがある。

## 疎通テスト (追加分)

```bash
# 外部トンネル経由 (Dalvik UAは511で遮断されるため単純UA+Bypassヘッダ)
PUNIEMU_BASE=https://punipuni-private.loca.lt PUNIEMU_UA=Puniemu/4.180.0 \
  PUNIEMU_BYPASS=1 ~/workspace/punipuni_private/tools/venv/bin/python Tools_local/test_client.py
# 管理API: 401 / get / set後のlogin反映 / unlockAll / gacha切替
~/workspace/punipuni_private/tools/venv/bin/python Tools_local/test_modmenu.py
```
