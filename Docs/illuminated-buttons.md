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
