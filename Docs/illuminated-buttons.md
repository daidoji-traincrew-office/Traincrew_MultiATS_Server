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
`IIlluminatedButtonRepository` / `IIlluminatedButtonService` のDI登録を使う。
実際のリレー条件への割り当てはマスター整備時に行う。

この段階では設備を一件も登録しない。CSV、初期化、運用DBには変更を加えない。
将来の採用時は migration を先に適用する必要がある。旧クライアントは追加配列を無視できる。
新ボタンは明示的な押下・解放を保持する。既存着点ボタンの1秒自動復帰を流用しない。
切断時の復帰・インターロック条件・実設備定義・SVG表示は別途確定し、本番採用前に統合検証する。

## 設備定義と状態

`illuminated_button` は名前・駅・種類だけを持つ設備定義、`illuminated_button_state` は押下と灯室の可変状態である。
DBの種類は `illuminated_button_kind` enum (`single` / `split`) とし、複合外部キーで設備定義と状態の種類を一致させる。
C#の状態は `SingleIlluminatedButtonState` / `SplitIlluminatedButtonState` に分け、前者は `IsLit`、後者は `UpperIsLit` / `LowerIsLit` だけを公開する。
リポジトリの灯操作も型別で、名前から操作するサービスは状態型を確認してからUPDATEを呼ぶ。
未定義の灯enumは読取前、設備に存在しない灯室は読取後・UPDATE前に拒否する。
DBのCHECK制約は、サービスを経由しない書込みに対する整合性も保つ。

`20261201070000_split_illuminated_button_state.sql` は既存migrationを変更せず、旧テーブルの押下・点灯値を状態テーブルへコピーしてから旧列を削除する。
適用はアプリケーション更新と調整し、旧バージョンからの書込みがない状態で行う。このPRでは運用DBへの適用はしない。
新規設備の採用時には、定義と種類に対応する状態を同じトランザクションで作成する必要がある。
ワイヤ上の `IlluminatedButtonKind` は従来どおり数値、DTOのnullable灯室とHub契約も変更しない。

## 検証

サービスUTは `IIlluminatedButtonRepository` のモックのみを使用し、EF Core・SQLite・TestServerに依存しない。
実リポジトリとHubの検証はITに分け、ローカルPostgreSQL上で専用の一時DBを作成・削除する。
CIの既存Integration Testsにも含まれる。既定の接続は `127.0.0.1:5432` の `postgres` ユーザー・パスワードで、
別ポート等を使う場合は `ILLUMINATED_BUTTON_TEST_CONNECTION` にローカル管理用接続文字列を指定する。

```sh
dotnet test Traincrew_MultiATS_Server.UT
dotnet test Traincrew_MultiATS_Server.IT --filter FullyQualifiedName~IlluminatedButton
```

単灯2状態・分割4組合せの押下独立性、灯操作の型検証、列単位更新、DB enum・CHECK・外部キー、
EFでの両状態型の保存／取得、状態を持つ旧schemaの前進移行と新規schemaとの一致、実Hubの押下／解放を検証する。
旧着点ボタンの契約は既存UTで維持を確認する。実信号盤との認証接続・実設備・SVG表示は引き続き対象外。
