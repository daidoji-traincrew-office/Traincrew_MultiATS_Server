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
2026-12-01の決定に従い、既存のてこ・着点ボタンと同じ配信の影響範囲を維持する。下記の比較ITで状態欠落時の実挙動を確認した。
共通押下状態の自動復帰はこの整合性検査に依存せず継続し、灯テーブルには触れない。
押下・解放は子定義の排他と対応する灯状態の存在をUPDATEの条件に含め、不整合な設備を変更しない。
正常操作は条件付きUPDATEと応答のSELECTの2コマンドとする。
全件・名前指定の読み取りは、親の列、単灯／分割それぞれの存在、共通押下状態、種類別灯状態を1つのSELECTで取得し、
その結果を検査してから具象型を組み立てる。抽象TPTのInclude結果だけから種類を判断しないため、
子なし・両子を取りこぼしたり、一方の種類に見せたりしない。状態の欠落も同じ結果から拒否する。
更新0件のときは追加検査で不整合を `InvalidOperationException`、未登録名を従来どおり `ArgumentException` とする。
応答側の検査は維持し、更新と応答読取の間に起こる構成変更への扱いや配信範囲は変更しない。
灯操作の検査と更新は一つのトランザクションではなく、稼働中のマスター書換え全般との競合までは保証しない。
将来の運用取り込みでは、定義、子定義、押下状態、対応する灯状態を同一トランザクションで扱い、
同名が両方の子を持たない排他検証と必要な状態の存在検証を必須とする。同名の並行登録も直列化するなど、
検証と登録の間に不整合が入り込まない設計が必要。動作中の構成変更は別途設計し、今回は取り込み経路を追加しない。

`20261201060000_add_illuminated_button.sql` 1本で最終形の6テーブルを作成する。
mainには対象テーブルがまだ存在しないため、このPR内の中間スキーマ向け移行は持たない。mainの既存migration履歴は変更しない。
このPRでは運用DBへの適用はしない。通信DTOのnullable灯室とHub契約も変更しない。

## 検証

サービスUTはリポジトリと時計のモックを使用し、EF Core・SQLite・TestServerに依存しない。
ITは既存の `WebApplicationFixture` と `WebApplication` コレクションを使用する。
アプリ本体のDIから取得した `IIlluminatedButtonRepository` の `Create` / `DeleteByName` で準備・後片付けを行い、
各テストの前後で `IT_IlluminatedButton_Hub_*` / `IT_IlluminatedButton_Repository_*` の専用名だけを削除する。
`Create` は定義と従属状態、`DeleteByName` は指定名の定義と従属状態を、それぞれSaveChangesのトランザクションで扱う。
両メソッドは前回のITレビューに従いDIリポジトリに残す低水準APIで、現時点の呼び出しは試験用だけ。
検証を備えた運用マスター取り込み口ではない。削除は現在のグラフを読み込む方式なので、従属関係の追加時は
読み込み・削除対象と再登録試験も見直す。運用の削除処理として流用する前に別途設計する。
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
合成設備2件を使う単灯・分割それぞれの押下／解放／再押下が2コマンド、全件・個別取得が1コマンドであることを検証する。
追加の合成設備32件（単灯16・分割16）でも一覧1コマンドと押下2コマンドを検証し、設備はトランザクションで戻す。
直前の実装は同じCIで押下3コマンドを確認済み。コマンド数はEF/Npgsql更新時の往復増加を検知するための指標であり、
処理時間の改善率や外向きの契約ではない。
取得とUPDATEには相関サブクエリが残る。実設備数・本番でのEXPLAIN、レイテンシー、負荷は未計測。
灯更新は型検査のSELECT、対象列のUPDATE、応答のSELECTの3コマンドを維持する。
単灯・上灯・下灯それぞれの点灯／消灯で、コマンド数と他の灯・押下・操作時刻を変えないことをITで検証する。
追加の合成設備32件を使う試験では、灯室ごとに2回のウォームアップ後、20回の逐次更新の平均・中央値・p95・最大時間を試験出力へ記録する。
既存PostgreSQLのトランザクション内で計測し、設備準備、mutex待ち、コミットは含めない。各回の3コマンドも確認する。
時間に合否閾値は設けず、実設備数、並行負荷、本番の応答時間や最適化の効果を保証する値には使わない。
通常CIは元のログ詳細度で同じ試験を実行する。計測出力を読む場合は、検証用PostgreSQLを用意した上で対象試験だけを詳細表示する。

```sh
dotnet test Traincrew_MultiATS_Server.IT --configuration Release --filter FullyQualifiedName~SyntheticThirtyTwoButtonsStillUseOneReadAndTwoPressCommands --logger "console;verbosity=detailed"
```

`667aaee424fc717ea0ecda44216b01d5d21a7cd8` の[CI計測ログ](https://github.com/daidoji-traincrew-office/Traincrew_MultiATS_Server/actions/runs/46890783166/job/143494042596)で得た参考値を残す。各灯20回、全回3コマンド。上記の測定条件の値であり、本番性能や改善率を示すものではない。

| 灯 | 平均(ms) | 中央値(ms) | p95(ms) | 最大(ms) |
| --- | ---: | ---: | ---: | ---: |
| 単灯 | 3.363 | 3.365 | 3.513 | 4.366 |
| 上灯 | 2.465 | 2.445 | 2.611 | 2.618 |
| 下灯 | 2.476 | 2.504 | 2.556 | 2.594 |

サービスUTでは復帰処理の成功・片側失敗・両側失敗と、両例外の保持・mutex解放を確認する。
読み取り方式の同等性試験だけは、通常登録できない子なし／両子をテスト専用の平坦なEFマッピングで用意する。
DIリポジトリで準備した専用名に限定し、既存IT接続のトランザクション内で状態欠落も作り、個別・一覧と
連動データ集約が例外になることを確認して必ずロールバックする。抽象TPTの通常の登録経路を変えず、他のDB接続から
未コミットの異常形を見せない。自前DB・生SQLは使わない。
同じ5種類の異常形で押下・解放も試し、拒否後も押下・操作時刻・残っている灯状態が変化せず、欠落状態が新設されないことをDBの列で確認する。
ToDefinition、ValidateDefinitions、SetPressedの3か所は、子定義の排他、押下状態、対応する灯状態の存在という同じ条件を保つ。
取得結果の検査、更新0件時のエラー分類、更新前のSQL条件という責務の違いをコメントで相互参照し、条件の変更時はこのITも見直す。
生SQLによる制約違反・スキーマ比較試験は削除した。マイグレーションのAtlas検証と新規DB適用は
前回の検証結果であり、今回スキーマは変更していない。旧着点ボタンの契約は既存UTで維持を確認する。

## 押下の自動復帰

復帰待ち時間の `IlluminatedButtonAutoReleaseDelay` は `DestinationButtonAutoDropDelay` の別名で、
着点と同じ仕様にする決定に従い意図的に共用する。独立した仕様へ変える場合は別名定数の値を分離する。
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

## 再レビューの補足

- 押下・灯更新と応答の読み取りは別段階。UPDATE成功後に構成が変われば、応答の取得だけが失敗し得る。
  エラーは書込み未実施の保証ではないため、無条件の再試行は推奨しない。専用例外型・名称入りメッセージへの変更は
  外向きのエラー分類や情報公開を変えるため今回は見送り、現在の型・メッセージをUTで維持する。
- 灯更新の引数は型による単灯／分割の取り違え防止のため維持する。状態オブジェクトの値を丸ごと保存せず、
  Nameで対象を指定して灯の1列だけを更新する意図がある。SetLampのmutex取得は呼出元の責務。
- 復帰処理は現在2種類なので、例外収集の汎用ヘルパー化は見送る。第三の復帰対象が増えた時点で再検討する。
- リポジトリ内のモデル名はusingエイリアスで区別する。名前空間は変更しない。
- カウンターは複数のEF診断リスナーの購読を保持してすべて破棄し、破棄後は追加購読しない。

## 認可・例外公開設定の確認

公開コードではInterlockingHubにOpenIddictの認証スキームとInterlockingPolicyが指定され、
Crew/Program.csの同ポリシーはIsSignalmanを要求する。Development以外では認可有効となり、
匿名許可の一括設定は認可無効時だけ。共有ITのDevelopment設定は認可無効のままであり、実認証は未検証。
AddSignalRでは詳細例外を有効にする設定はなく、EnableDetailedErrorsの既定値はfalse。
[ASP.NET Core公式設定資料](https://learn.microsoft.com/en-us/aspnet/core/signalr/configuration?view=aspnetcore-8.0#configure-server-options)に基づく構成確認であり、
本番の実際の設定や認証往復を確認したものではない。例外を独自のHubExceptionへ変換する処理は追加しない。


## 既存設備との状態欠落時の比較

状態欠落時の扱いは、既存のてこ・着点ボタンと揃える。
main `096e72fe4e6be5e817c6b3fc367a9bd0b3a6ac7c` のてこ・着点ボタンのモデル、リポジトリ、サービス、初期化、配信スケジューラーを確認した。これらの既存動作はPRブランチでも変更していない。

`InterlockingMissingStateTest` は既存CIのWebApplicationFixture・実PostgreSQL・アプリDIを使用する。
正常な試験専用のてこ、着点ボタン、単灯、上下分割を用意し、まず4種類すべてを含む `DataToInterlocking` が返ることを確認する。
その後、1種類だけ必要状態を削除する4ケースを比較する。てこ・着点は `IGeneralRepository`、新ボタンは `IIlluminatedButtonRepository` で準備し、
欠落の作成は既存DbContextのEF操作で行う。異常形と追加の旧設備はトランザクションから外へコミットせず、必ずロールバックする。
新ボタンは専用名 `IT_MissingState_*` を前後で清掃する。追跡キャッシュを消してDBの取得結果を調べ、復元後の次の取得が成功することも確認する。

| 対象と欠落 | リポジトリの取得結果 | サービスと共通スナップショット |
| --- | --- | --- |
| てこの `lever_state` | 定義は一覧に残り、Includeした `LeverState` がnull | DTO変換でNullReferenceException、共通スナップショットは返らない |
| 着点の `destination_button_state` | 定義は一覧に残り、Includeした `DestinationButtonState` がnull | DTO変換でNullReferenceException、共通スナップショットは返らない |
| 単灯／分割の `illuminated_button_state` | 親定義は存在し、検査付き一覧取得が失敗 | InvalidOperationException、共通スナップショットは返らない |

CIで4ケースとも成功。状態が欠けた旧設備を問い合わせが自動除外するという結果ではなかった。
新ボタンは失敗の検出位置と例外型が異なるが、その回の連動データ全体を返さない影響範囲は一致するため、配信処理の変更は不要と判断した。
新ボタンの灯欠落、子なし・両子については別の既存ITが取得と集約の失敗を確認する。これらに旧設備で同一の構造を作ったわけではない。
例外型・外向き契約は維持し、旧設備を変更したり、新ボタンだけを無条件に除外・空配列化したりしない。

起動時の取り込みと配信時の扱いは分ける。以下はmainのコードで確認した内容であり、今回異常データで初期化を再実行した結果ではない。

- [てこ初期化](https://github.com/daidoji-traincrew-office/Traincrew_MultiATS_Server/blob/096e72fe4e6be5e817c6b3fc367a9bd0b3a6ac7c/Traincrew_MultiATS_Server/Initialization/DbRendoTableInitializer.cs#L154)は対象外の形式、始点なし、既存名をスキップする。新規は定義と状態を同時作成する。
- [着点初期化](https://github.com/daidoji-traincrew-office/Traincrew_MultiATS_Server/blob/096e72fe4e6be5e817c6b3fc367a9bd0b3a6ac7c/Traincrew_MultiATS_Server/Initialization/DbRendoTableInitializer.cs#L313)は空の着点・L/R・既存名をスキップし、新規は定義と状態を同時作成する。既存名の状態欠落をここで必ず補修・拒否する処理はない。
- 状態から定義への外部キーはあるが、定義から状態行の存在を保証するDB制約ではない。既存行が状態を失うケースと、取り込み対象外で初めから定義がないケースは別。
- 新ボタンをCSV等から運用登録する初期化経路はまだなく、このPRでも追加しない。

[InterlockingHubScheduler](https://github.com/daidoji-traincrew-office/Traincrew_MultiATS_Server/blob/096e72fe4e6be5e817c6b3fc367a9bd0b3a6ac7c/Traincrew_MultiATS_Server/Scheduler/InterlockingHubScheduler.cs#L11)は共通スナップショットを取得してから `Clients.All.ReceiveData` を呼ぶ。
取得が例外ならその回の送信には到達しない。[共通Scheduler](https://github.com/daidoji-traincrew-office/Traincrew_MultiATS_Server/blob/096e72fe4e6be5e817c6b3fc367a9bd0b3a6ac7c/Traincrew_MultiATS_Server/Scheduler/Scheduler.cs#L18)は例外をログに残して次周期へ進むため、プロセス全体の停止とは異なる。
この周期・ログ・ネットワーク送信への影響はコードに基づく説明。比較ITは同じ集約メソッドを実行するが、異常を他スコープへ公開しないため、実時間の周期配信、実SignalR接続の受信停止、実認証は今回観測していない。
本番のデータ、事故例、運用DB、非公開連動側の挙動も未確認。
