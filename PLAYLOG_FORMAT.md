# プレイログ形式 v2.0.0（2026-12-15）

この変更は `feature/playlog-events-20261215` 上の実装です。既存の配布版を置き換える前に、下の手動確認を行ってください。従来の自動保存名、終了時刻による `yyyyMMdd_HHmmss_fff`、`run_<GUID>`、既存CSVの列名・列順・意味、入力ログの11列は維持します。

## 追加ファイル

各 `run_<GUID>/` に次を追加します。UTF-8、ヘッダあり、数値の小数点は `.`、空欄は「該当なし」です。

- `events_trial1.csv`：出来事の記録。従来のログとは別に作る共通形式です。試行ごとにGUIDが変わるため trial1 です。
- `log_metadata.json`：形式版、ゲーム名、アプリ版、ビルドGUID、コンパイル済みアセンブリのMVID、開始UTC、同期表示設定、ビルド情報を記録します。
- ビルドした場合は、実行ファイルの隣に `playlog_build.json` を生成します。`built_utc`（ISO 8601 UTC）、`git_commit`、`git_status`（未コミット変更）、`unity_version` を含みます。各試行の `log_metadata.json.build_info` に、このJSONを文字列として格納します。Editorやサイドカーのない配置ではその旨を記録し、`assembly_mvid` でコンパイル済みコードを識別します。

`events_trial1.csv` は操作開始時に作り、イベント発生時に追記し、イベントがある間は約0.5秒ごとと終了時にバッファをフラッシュします。強制終了・停電時に全行の永続化を保証するものではありません。カウントダウン開始は時刻とフレームをその場で保持し、操作開始時に同じファイルへ書き込みます。操作開始前にアプリを終了した場合は、この新しいイベントファイルは作られません。従来のCSVの自動保存は従来どおり試行終了時です。

## 出来事CSVの全列

| 列名 | 型 | 意味・例 |
|---|---|---|
| `time` | double秒 | 既存のプレイ時計。通常の操作開始は0。`countdown_start` のみ操作開始との実時間差を負数で記録（例 `-3.01`）。ポーズ中は時計が進まない |
| `frame` | int | Unityの絶対 `Time.frameCount`。同じフレーム内に複数行があり得る。既存CSVの試行内frameとは区別する |
| `unix_ms` | int64 | イベントを処理した瞬間のUTC Unixミリ秒（例 `1797332400123`）。ローカル時刻で付ける従来のファイル名とは別 |
| `event_type` | string | 出来事名。例 `fish_collected` |
| `sequence` | int | 試行内で0からの連番。同一フレームの順序を表す |
| `target_id` | string? | 獲物や衝突相手の識別子。ゲームごとの規則は下記 |
| `target_type` | string? | 魚・敵・獲物の種類。例 `FishGold`、`Shark`、`GoldApple` |
| `position_x`, `position_y`, `position_z` | float? | 発生地点または対象のワールド座標。射撃では狙った地点 |
| `from_x`, `from_y`, `from_z` | float? | 移動前のワールド座標。Penguinの復帰イベントで使用 |
| `speed_before`, `speed_after` | float? | 変更直前・直後の速さ。Penguinでは速度ベクトルの大きさ。イワシはスクロール進行の実効速度 |
| `score_delta` | float? | この出来事で加算した得点。減点は負数 |
| `combo` | int? | 処理後のコンボ数。射撃開始行だけは発射時点 |
| `shot_id` | int? | 試行内で1からの射撃ID。発射と結果・捕獲を結ぶ。開始前から飛んでいた舌の引き継ぎは0 |
| `outcome` | string? | `pending`, `hit`, `miss`, `penalty_hit`, `interrupted`, `reward`, `penalty` |
| `reason` | string? | 原因・終了理由。例 `enemy_collision`、`completed` |
| `distance` | float? | 距離用の予約列。今回の実装では空欄（ニアミスは未実装） |
| `details` | string? | 種別ごとの補足。Chameleonの射撃結果では捕獲した種類を `GoldApple|Fly` のように並べる。各対象のIDと得点は個別の捕獲行を見る |

既存CSVの `time` / `elapsed_seconds` を維持するため、イベントの秒は各ゲームの既存時計を参照します。Unityの更新順によりサンプル時刻とは1フレーム程度ずれる場合があります。`unix_ms` はその場で取得し、時刻同期ではこちらと白い四角を優先してください。OSの時計をプレイ中に変更しないでください。ポーズを挟んだデータを、開始UTCとプレイ秒の単純な足し算だけで動画に合わせないでください。

## 同期用の白い四角

通常は無効です。実験PCで、実行ファイルの隣に `experiment_logging.json` を置いてください（Editorでは `Application.persistentDataPath`）。

```json
{ "sync_markers": true }
```

`false` にするかファイルを外すと無効になります。起動引数 `--experiment-sync-markers` でも有効にできます。その場合は設定ファイルより起動引数が優先されます。

有効時はカウントダウン開始・操作開始・試行終了の3箇所で、右上8px内側の24×24pxの四角を白く3ゲームフレーム表示します。マーカーは結果シーンに移っても残り、入力を遮りません。OBS側のフレームレートがゲームより低いと、録画に写る枚数は3枚とは限りません。

`countdown_start`, `gameplay_start`, `trial_end` の `unix_ms` / `frame` と、録画内で初めて白くなったフレームを照合します。`trial_start` は記録境界であり、`gameplay_start` と別の白点滅を増やすものではありません。通常完了の `trial_end.reason` は `completed`、中断・終了は `aborted` / `application_quit` 等です。

## ログ検査

Python 3 の標準ライブラリだけで実行できます。対象は自動保存された1回分の `run_<GUID>` フォルダです。

```powershell
python Tools/validate_playlog.py "C:\path\PlayLogs\run_<GUID>" --game GAME --baseline "C:\path\old_run_<GUID>"
```

`GAME` は下のゲーム別の値に置き換えます。`--baseline` を省略すると旧列との実ファイル比較を省略します。カウントダウンのない開始経路では `--no-countdown` を指定してください。

検査対象：CSVの列数・引用符、開始終了境界の重複、時刻・フレーム・連番、版情報、既存入力列、イベント数と集計、ゲーム別の詳細、旧CSVの列が新CSVの先頭に同じ順番で残っていること。失敗すると終了コード1です。**PASSだけでは録画上の時刻一致は確認できません。** 実際の録画とログを合わせる作業が別途必要です。

Editorのメニュー操作なしでの回帰チェックは、指定版のUnityを `-batchmode -nographics -quit -projectPath <project> -executeMethod PlayLogChecks.Run -logFile <path>` で実行できます。出力先は環境変数 `OVGL_PLAYLOG_CHECK_DIR`、既存入力テストは `OVGL_INPUT_CHECK_DIR` で指定できます。ゲームのPlayモードには入りません。

## HunterChameleon（検査指定 `--game chameleon`）

保存先は `Application.persistentDataPath/PlayLogs`、Windowsの通常設定では `%USERPROFILE%/AppData/LocalLow/OVGL/New-HunterChameleon/PlayLogs` です。

`<終了時刻>_player_progress.csv` の既存 `time,frame` を残し、末尾に `score`（float、その時点の累計得点、例 `150`）と `combo`（int、現在のコンボ数、例 `3`）を追加します。集計CSVの既存9列は変更しません。

| event_type | 意味 |
|---|---|
| `shot` | 舌が実際に発射された時刻。射撃ID、狙った地点、発射時コンボ。発射中で受理されなかった入力は数えない |
| `shot_carryover` | カウントダウン中に発射し、試行開始後に判定する舌。IDは0。detailsのJSONに `fired_unix_ms`（int64、実際の発射UTC）と `fired_frame`（int、発射フレーム）。この行の時刻は試行開始時の引き継ぎ時刻 |
| `shot_result` | 舌先の判定が完了した時刻。同じshot_idのshotと結ぶ。`outcome=hit/miss/penalty_hit`、その発の全得点、処理後コンボ、捕獲した全種類を記録。試行終了までに判定できなければ `interrupted` |
| `target_caught` | その発で捕まえた獲物ごとの行。種類、ID、得点、処理後コンボ。通常・金は `reward`、毒は `penalty` |
| `target_spawned` | 出現位置、種類、出現ごとの試行内連番ID。プールで同じGameObjectを再利用しても別ID |
| `target_escaped` | 捕獲・体接触以外で非表示になった獲物。画面外か寿命。理由は `offscreen_or_lifetime` |
| `target_removed` | 捕獲 `caught`、体接触 `body_collision`、終了時の片付け `trial_end`。逃走と区別 |
| `score_changed` | 実際に集計へ加算した得点。体接触の得点・減点も含む |
| `body_collision` | カメレオン本体と獲物の接触。追加した出来事 |
| `pause`, `resume` | 一時停止と再開。追加した出来事 |

`hit_count` は良い獲物の捕獲数、`miss_hit_count` は毒など悪い獲物の捕獲数です。空振りの数ではありません。1発で複数を捕ると `hit_count > shot_count` になり得ます。空振りは `shot_result.outcome=miss` を数えてください。同じ獲物の複数Colliderが1発で二重に処理されるのも防ぎました。得点集計は `score_changed` の合計と比べ、shot_resultやtarget_caughtの得点と重ねて合算しないでください。

`shot_count` は従来どおりプレイ中に発射した回数です。`shot_carryover` は加算しませんが、その後の捕獲はhit/得点の集計へ入るため、ID 0の `target_caught` / `shot_result` も記録します。開始前に判定まで完了した射撃は記録対象外です。Chameleonは準備・カウントダウン中も舌を操作できるため、`gameplay_start` は30秒プレイの獲物出現・集計開始の境界を表します。準備操作を有効にした最初の時刻とは区別してください。

手動確認：通常開始し、普通・金・毒を撃ち、空振りし、1発で複数を捕まえ、何匹かを撃たずに逃がし、本体との接触も起こして30秒まで進めます。コンボ成立・自然消滅・毒による中断を含め、進行CSVのscore/comboと画面を照合します。各shotにshot_resultが1行あり、同時捕獲した全種類がtarget_caughtに残ることを検査します。

### 旧配布版からそろえる手順

`log_<時刻>_<ID>/snapshot.csv` と `stream_trial1.csv` だけを出す旧版があれば、過去ログを保存してから、同じ版のWindowsビルド一式に更新してください。exeだけでなく、対応する `_Data`、DLL、`UnityPlayer.dll`、`playlog_build.json` も含めます。設定と過去ログを退避し、必要なものを戻します。過去の試行データは新形式へ変換せず残してください。

更新後に1回プレイし、新しい `run_<GUID>` に `<終了時刻>.csv`、`<終了時刻>_player_progress.csv`、`input_trial1.csv`、`events_trial1.csv`、`log_metadata.json` が出ること、metadataのビルド識別子が配布元と一致することを確認します。

手動Exportの旧互換名 `snapshot.csv` / `stream_trialN.csv` は残しています。**自動保存されたフォルダ**で版を判定してください。今回の作業では配布ファイルを更新していません。この移行手順はREADMEからも参照できます。
