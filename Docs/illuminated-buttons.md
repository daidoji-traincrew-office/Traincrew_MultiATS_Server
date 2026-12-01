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

`IlluminatedButton` は抽象基底で、`SingleIlluminatedButton` / `SplitIlluminatedButton` をTPTで保存する。
共通定義 `illuminated_button` は名前・駅、子定義 `single_illuminated_button` / `split_illuminated_button` は名前を持つ。
共通の `IlluminatedButtonState` (`illuminated_button_state`) は押下と最終操作時刻だけを持つ。
`SingleIlluminatedButtonLampState` (`single_illuminated_button_lamp_state`) は `IsLit`、
`SplitIlluminatedButtonLampState` (`split_illuminated_button_lamp_state`) は `UpperIsLit` / `LowerIsLit` を持つ。
状態3クラスは継承しない。各状態は対応する定義とNameの主キー・外部キーで1対1に対応し、灯はすべてNOT NULL。
DBのkind列・enum・複合FK・種別CHECKは使わない。ワイヤ互換のためDTOの `IlluminatedButtonKind` 数値enumだけは保持し、定義のC#型から変換する。

リポジトリの灯操作は種類別の灯状態型を受け取る。サービスは定義型を確認してから対応するUPDATEを呼び、
未定義の灯enumは読取前、設備に存在しない灯室は読取後・UPDATE前に拒否する。
親のない子・違う種類の定義に対する灯状態・nullの灯・同じテーブル内の重複名はDB制約で拒否する。
**同名が単灯と分割の両子を持たないこと、および定義に対応する状態の存在はマスター側の責務**とする。
読み取り時は子定義がちょうど1種類で、共通押下状態と対応する灯状態が揃っているかを確認する。
不足や重複があれば `InvalidOperationException` とし、一覧・個別参照・押下・灯操作を拒否する。
一覧取得は連動データ配信の一部なので、不整合が1件あれば既存設備を含むその回の配信も失敗する。
不正な設備だけを除外する方式への変更は、欠落表示の扱いを含めて採用前に判断する。
共通押下状態の自動復帰はこの整合性検査に依存せず継続し、灯テーブルには触れない。
押下・解放は子定義の排他と対応する灯状態の存在をUPDATEの条件に含め、不整合な設備を変更しない。
正常操作は条件付きUPDATE、応答の整合性検査、応答のSELECTの3コマンドとし、独立した事前検査の1往復を省く。
更新0件のときは追加検査で不整合を `InvalidOperationException`、未登録名を従来どおり `ArgumentException` とする。
応答側の検査は維持し、更新と応答読取の間に起こる構成変更への扱いや配信範囲は変更しない。
灯操作の検査と更新は一つのトランザクションではなく、稼働中のマスター書換え全般との競合までは保証しない。
登録・変更は定義、子定義、押下状態、対応する灯状態を同一トランザクションで扱い、動作中の構成変更は別途設計する。

`20261201060000_add_illuminated_button.sql` 1本で最終形の6テーブルを作成する。
mainには対象テーブルがまだ存在しないため、このPR内の中間スキーマ向け移行は持たない。mainの既存migration履歴は変更しない。
このPRでは運用DBへの適用はしない。通信DTOのnullable灯室とHub契約も変更しない。

## 検証

サービスUTはリポジトリと時計のモックを使用し、EF Core・SQLite・TestServerに依存しない。
ITは既存の `WebApplicationFixture` と `WebApplication` コレクションを使用する。
アプリ本体のDIから取得した `IIlluminatedButtonRepository` の `Create` / `DeleteByName` で準備・後片付けを行い、
各テストの前後で `IT_IlluminatedButton_Hub_*` / `IT_IlluminatedButton_Repository_*` の専用名だけを削除する。
`Create` は定義と従属状態、`DeleteByName` は指定名の定義と従属状態を、それぞれSaveChangesのトランザクションで扱う。
自前のDB作成、テスト内の生SQL、schema/migrationのテスト出力へのコピーは行わない。
既存ITと同じく、検証用PostgreSQLのschemaはCIのDatabase/compose.ymlで準備する。

```sh
dotnet test Traincrew_MultiATS_Server.UT
dotnet test Traincrew_MultiATS_Server.IT --filter FullyQualifiedName~IlluminatedButton
```

Hub試験は `WebApplicationFixture.CreateInterlockingHub()` の型付きプロキシで押下・解放・再押下を送り、
応答の名前・種別・押下・灯室を検証する。単灯2状態・分割4組合せで、解放なし切断と再接続後の明示解放、
`SendData_Interlocking` の返す設備状態と既存 `PhysicalButtons` との分離も確認する。
DBは実PostgreSQL、Hub・サービス・リポジトリ・DI登録は実アプリの構成を通る。
認可は既存ITホストのDevelopment設定で無効のため、本番の認証・認可を検証したことにはならない。
Hub試験では復帰スケジューラーの実時間経過を待たない。

1秒ちょうどでは復帰せず、1秒超過で復帰する境界と再押下の期限更新は、DIで取得したリポジトリへ
時刻を直接渡す決定的な試験に分離する。共有ホストの実時計の復帰と競合しない未来時刻を使う。
別scopeからの列単位更新、登録時の型・灯・初期時刻、指定名だけの削除と繰り返し後片付けも確認する。
追加ITではDIリポジトリで灯状態の欠落だけを作り、サービスが押下・解放を拒否した後に、
DBの押下と時刻が変わっていないことを読み取りで確認する。準備・清掃は引き続きリポジトリ経由とする。
正常操作のDBコマンド数は、対象DIスコープのDbContextだけをEF診断イベントで数え、共有スケジューラーを除外する。
合成設備2件を使う単灯・分割それぞれの押下／解放／再押下が3コマンドであることを検証する。
旧実装の4コマンドはコード経路からの比較であり、処理時間が25%減るという意味ではない。
UPDATEにも相関サブクエリが残る。実設備数・本番でのEXPLAIN、レイテンシー、負荷は未計測。
サービスUTでは復帰処理の成功・片側失敗・両側失敗と、両例外の保持・mutex解放を確認する。
生SQLによる制約違反・スキーマ比較試験は削除した。マイグレーションのAtlas検証と新規DB適用は
前回の検証結果であり、今回スキーマは変更していない。旧着点ボタンの契約は既存UTで維持を確認する。

## 押下の自動復帰

`DestinationButtonScheduler` の既存500ms周期で、`InterlockingService.ResetRaisedButtonsAsync` が
既存の着点ボタン、新しい点灯式ボタンの順に復帰を呼ぶ。同じ連動mutexで押下・明示解放と直列化する。
点灯式ボタンはサーバー側の `IDateTimeRepository` から最終操作時刻 `OperatedAt` を記録し、
最後の押下から **1秒を超えた** `IsPressed=true` だけをfalseへ戻す。再押下でも時刻を更新する。
明示解放は即時に受け付ける。自動復帰が変更する列は押下と時刻だけで、単灯・上灯・下灯は変更しない。
復帰した行の `OperatedAt` は、その復帰処理に渡したサーバー時刻に更新する。既に解放済みの行は時刻も変更しない。
時刻列はDB内部だけで使い、信号盤との通信DTOには追加しない。

通常は最後の押下から約1〜1.5秒で復帰する。切断イベントやクライアントの解放送信には依存しないため、
信号盤の切断・クラッシュでも、サーバーとDBが動いていれば復帰する。長押しも同じ期限で復帰し、
押下を繰り返し送信すると最後の受信時刻から期限を数え直す。接続ごとの所有権やheartbeatは設けない。
既存実装と同じく、処理遅延・mutex待ち・DB障害・サーバー停止・時計の変更で復帰は遅れ得る。
厳密な1秒以内の保証はなく、scheduler停止中は復帰しない。
着点側が例外で失敗しても、同じ周期内で点灯式側の復帰を試行する。単独の例外は元の例外を再送出し、
両方が失敗した場合は2件を `AggregateException` に保持する。既存スケジューラーのエラー記録と次周期の再試行は維持する。
着点側が完了せず待ち続ける場合や共通DB障害は、この順次実行では解消しない。

`operated_at` は既存設備と同じデフォルトなしの `TIMESTAMP NOT NULL`。
登録時は `DbRendoTableInitializer` の着点ボタンと同じく、状態の `OperatedAt = dateTimeRepository.GetNow().AddDays(-1)` を明示する。
実マスター登録の自動実行は追加しない。DIリポジトリを使うテスト設備の作成経路でこの初期値を設定・検証する。
採用時はmigration適用とアプリ切替を調整し、復帰schedulerが起動する構成で利用する。

Hub試験での実時間待ちは行わず、復帰までの経過時間の判定は上記のリポジトリ試験で確認する。

## エラー契約

未登録名・不適切な灯指定は引数エラー、不整合は状態エラーというサービス内の分類を維持する。
Hubでこれらを独自のエラーコードへ変換する変更は行わない。既存SignalRの失敗応答では区別できない場合があり、
公開する分類や詳細メッセージを変えるにはクライアントとの契約判断が必要なため、今回は見送る。
