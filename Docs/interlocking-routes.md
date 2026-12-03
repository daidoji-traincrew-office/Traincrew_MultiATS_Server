# 連動盤向けの進路情報配信

`DataToInterlocking.Routes` は、既存の進路・物理てこ・着点ボタン対応と `IsRouteSecured` を読み取り専用で配信する。
`LeverState` は Left=0 / Right=2、`IsRouteSecured` は Drop=0 / Raise=1。進路状態が欠けた対応は削除せず、確保状態をnullとして伝える。
`IsRouteSecured` は進路確保中かどうかを表す。
問い合わせは既存の `route_lever_destination_button` と進路から取得し、既存スナップショットのmutex内で呼ぶ。
DB定義やマスター、連動処理は変更しない。操作は既存の物理てこ・着点ボタンHub契約を使い、このDTOを操作入力には使わない。

`InterlockingRouteDataTest` は既存WebApplicationFixtureのHub経由で対応一覧と既存設備配信を確認する。
同じ試験DBのトランザクション内で確保・未確保・状態欠落を切り替え、問い合わせが区別することを検証し、終了時にロールバックする。
実認証、実時間の連動処理、運用サーバーとの信号盤接続はこの試験には含まない。
