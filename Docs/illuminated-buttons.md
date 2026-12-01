# 角型点灯式ボタンの基礎

単灯と上下分割は `IlluminatedButtonKind.Single (0)` / `Split (1)` で定義する。
`DataToInterlocking.IlluminatedButtons` で配信し、既存の `PhysicalButtons` / `Lamps` は変更しない。
`SetIlluminatedButtonState({ Name, IsPressed })` は押下・解放だけを受け付ける。
応答は同じ名前の設備の全状態。押下は `true`、解放は `false` で、既存着点ボタンの `RaiseDrop` とは別の値。

- 単灯: `IsLit` は bool、`UpperIsLit` / `LowerIsLit` は null。
- 上下分割: `IsLit` は null、`UpperIsLit` / `LowerIsLit` はそれぞれ bool。
- 未登録の名前、存在しない灯室の更新は拒否する。
- 点灯要求を受ける Hub メソッドは設けない。

連動処理は共有DBの `IIlluminatedButtonService.GetState(name)` で押下と各灯室を個別参照できる。
`SetLamp(name, IlluminatedButtonLamp.Single / Upper / Lower, lit)` で一灯だけ更新する。
更新SQLは対象列だけを変更するため、Crewと連動プロセスの更新が互いの列を上書きしない。
更新メソッドの戻り値は、UPDATE後の再読取時点のスナップショットである。
UPDATEと再読取は一つの原子的操作ではなく、その間に別プロセスが更新した値を含む場合がある。
自分の操作直後の全状態を確定する応答としては使わない。複数状態を一周期の判断に使う場合は、
連動側で必要な読取・更新を同じトランザクション等にまとめる設計が別途必要になる。
連動側からサービスを利用するときは同じ `ApplicationDbContext` のDBと、
`IIlluminatedButtonRepository` / `IIlluminatedButtonService` / `IDateTimeRepository` のDI登録を使う。
実際のリレー条件への割り当てはマスター整備時に行う。

この段階では設備を一件も登録しない。CSV、初期化、運用DBには変更を加えない。
将来の採用時は migration を先に適用する必要がある。旧クライアントは追加配列を無視できる。
新ボタンは明示解放に加え、着点ボタンと同じスケジューラーで押下を自動復帰させる。
インターロック条件・実設備定義・SVG表示は別途確定し、本番採用前に統合検証する。

## 設備定義と状態

`illuminated_button` は名前・駅・種類だけを持つ設備定義、`illuminated_button_state` は押下と灯室の可変状態である。
DBの種類は `illuminated_button_kind` enum (`single` / `split`) とし、複合外部キーで設備定義と状態の種類を一致させる。
C#の状態は `SingleIlluminatedButtonState` / `SplitIlluminatedButtonState` に分け、前者は `IsLit`、後者は `UpperIsLit` / `LowerIsLit` だけを公開する。
リポジトリの灯操作も型別で、名前から操作するサービスは状態型を確認してからUPDATEを呼ぶ。
未定義の灯enumは読取前、設備に存在しない灯室は読取後・UPDATE前に拒否する。
DBのCHECK制約は、サービスを経由しない書込みに対する整合性も保つ。

`20261201060000_add_illuminated_button.sql` 1本で最終形のenum・設備定義・状態テーブルを作成する。
mainには対象テーブルがまだ存在しないため、このPR内の中間スキーマ向け移行は持たない。mainの既存migration履歴は変更しない。
このPRでは運用DBへの適用はしない。
新規設備の採用時には、定義と種類に対応する状態を同じトランザクションで作成する必要がある。
ワイヤ上の `IlluminatedButtonKind` は従来どおり数値、DTOのnullable灯室とHub契約も変更しない。

## 検証

サービスUTはリポジトリと時計のモックを使用し、EF Core・SQLite・TestServerに依存しない。
実リポジトリとHubの検証はITに分け、ローカルPostgreSQL上で専用の一時DBを作成・削除する。
CIの既存Integration Testsにも含まれる。既定の接続は `127.0.0.1:5432` の `postgres` ユーザー・パスワードで、
別ポート等を使う場合は `ILLUMINATED_BUTTON_TEST_CONNECTION` にローカル管理用接続文字列を指定する。

```sh
dotnet test Traincrew_MultiATS_Server.UT
dotnet test Traincrew_MultiATS_Server.IT --filter FullyQualifiedName~IlluminatedButton
```

単灯2状態・分割4組合せの押下独立性、灯操作の型検証、列単位更新、DB enum・CHECK・外部キー、
EF登録時の両状態型と初期時刻の保存／取得、新規DBへの全migration適用とschema.sqlの列・型・null許容・デフォルトの一致、実Hubの押下／解放を検証する。
旧着点ボタンの契約は既存UTで維持を確認する。実信号盤との認証接続・実設備・SVG表示は引き続き対象外。

## 押下の自動復帰

`DestinationButtonScheduler` の既存500ms周期で、`InterlockingService.ResetRaisedButtonsAsync` が
既存の着点ボタン、新しい点灯式ボタンの順に復帰を呼ぶ。同じ連動mutexで押下・明示解放と直列化する。
点灯式ボタンはサーバー側の `IDateTimeRepository` から最終操作時刻 `OperatedAt` を記録し、
最後の押下から **1秒を超えた** `IsPressed=true` だけをfalseへ戻す。再押下でも時刻を更新する。
明示解放は即時に受け付ける。自動復帰が変更する列は押下と時刻だけで、単灯・上灯・下灯は変更しない。
時刻列はDB内部だけで使い、信号盤との通信DTOには追加しない。

通常は最後の押下から約1〜1.5秒で復帰する。切断イベントやクライアントの解放送信には依存しないため、
信号盤の切断・クラッシュでも、サーバーとDBが動いていれば復帰する。長押しも同じ期限で復帰し、
押下を繰り返し送信すると最後の受信時刻から期限を数え直す。接続ごとの所有権やheartbeatは設けない。
既存実装と同じく、処理遅延・mutex待ち・DB障害・サーバー停止・時計の変更で復帰は遅れ得る。
厳密な1秒以内の保証はなく、scheduler停止中は復帰しない。周期内で先行する着点処理が失敗した場合も、
スケジューラーの既存エラー処理でログを出し、次周期に再試行する。

`operated_at` は既存設備と同じデフォルトなしの `TIMESTAMP NOT NULL`。
登録時は `DbRendoTableInitializer` の着点ボタンと同じく、状態の `OperatedAt = dateTimeRepository.GetNow().AddDays(-1)` を明示する。
実設備の登録経路はまだ追加しない。今回のEF登録試験とテスト設備の作成経路でこの初期値を設定・検証する。
採用時はmigration適用とアプリ切替を調整し、復帰schedulerが起動する構成で利用する。

追加ITでは実SignalR Hub・実InterlockingService・実DestinationButtonScheduler・PostgreSQLを接続し、
単灯2状態／分割4組合せで解放を送らない切断、再接続後の押下・明示解放・再押下・期限更新を検証する。
期限の時刻は制御可能なテスト時計、周期は実際の500msループを使う。別DBテストでは1秒ちょうどで
復帰しないことと、1秒超過時の復帰、再押下が古い期限で解除されないことを検証する。
