# 動画キャプチャ方式（新方式）の使い方 / Video Capture Mode (New)

**日本語** | [English below](#english)

## 変更の概要

データ収集を **「個別フレーム静止画（JPG連番）」→「動画（MP4）」** 方式に変更しました。
目的は **GT（関節座標）と映像フレームの時刻同期を完全一致** させることです。

### 旧方式の問題

- `FrameCapturer` が `WaitForEndOfFrame` で JPG 保存、`SyncedJointRecorder` が `Update()` でフレーム数をポーリング → **GT が 1〜3 フレーム遅れて記録**（実測ラグ -3 フレーム）

### 新方式の同期メカニズム

1. `FrameCapturer` は **Unity Recorder**（`com.unity.recorder` 5.1.6）でカメラ映像を `video.mp4` に録画
2. 録画中、毎フレーム **`LateUpdate` 内で `FrameCaptured(frameId, timeSec)` イベント**を発火
3. `SyncedJointRecorder` は **同一コールスタック内**で骨格座標を記録
4. Recorder のフレーム取得は LateUpdate 後（フレーム末尾）のため、**GT と動画フレームが同一 frame_id で 1:1 対応**

## セットアップ

1. このブランチを開くと Package Manager が **Recorder 5.1.6** を自動インストールします（`Packages/manifest.json` に追加済み）。
2. シーン側の変更は**不要**です（`CaptureSystemManager` / `AutoCaptureManager` / トリガーゾーンは従来どおり）。
3. `FrameCapturer` の新しいインスペクター項目:
   - **`videoFileName`**: 動画ファイル名（既定 `video`、拡張子自動付与）
   - **`flipVideo`**: 出力映像が上下反転する場合にオン

## 出力ファイル構造

Play セッションごとに **連番フォルダ（output01, output02, ...）** が自動作成され、
そのセッションの全カメラ分の出力がまとめて入ります。

```
C:/projects/MOTIONTRACK/output_set/    ← CaptureSystemManager.outputSetPath（変更可）
  output01/                            ← 1回目のPlayセッション
    CapturedFrames_{X}_{Y}_{Z}/
      video.mp4                        ← 1280x720, 30fps
      gt_joints.csv                    ← frame_id,time_sec,Hips_X,... （動画と同期済み）
    CapturedFrames_{X}_{Y}_{Z}/
      ...
    synced_joint_positions.csv         ← このセッションのマスター（旧形式互換ヘッダー Frame,Time,...）
  output02/                            ← 2回目のPlayセッション
    ...
```

- **`outputSetPath`**: 連番フォルダを作る基点（既定 `C:/projects/MOTIONTRACK/output_set`。相対ならプロジェクトルート基準）。**空欄にすると連番なしの従来動作**（`captureOutputRootPath` を直接使用）。
- **`sessionFolderPrefix`**: 連番フォルダ名の接頭辞（既定 `output`）。既存の最大番号 +1 が採番されます。
- 連番フォルダは **最初の撮影開始時** に作成され、同じ Play セッション中は（Auto Capture の全視点を含め）同じフォルダに出力されます。Play を抜けて再開すると次の番号になります。

- `frame_id`: 動画フレーム番号（0始まり）
- `time_sec`: 録画開始からの経過秒数（`frame_id / fps` で決定的に算出）

## 実行手順（従来どおり）

1. Play → **Start capture**（1視点）または **Auto_Capture**（CSV の全視点）
2. 各カメラ位置ごとに 録画開始（撮影開始ゾーン）→ 録画停止（撮影終了ゾーン）→ 全停止ゾーン
3. Console の `[SyncedJointRecorder] 同期確認` で動画フレーム数と GT 行数の一致を確認

## 検証

```bash
# 別リポジトリ（09_calibration_framework）で相互相関ラグが 0 になることを確認
python scripts/plot_angle_timeseries.py --camera CapturedFrames_4.0_1.0_0.0 --joints R_Elbow
# 期待: Best lag (GT vs MP): 0 frames
```

## 注意事項

- **エディタ専用**: Unity Recorder は `UnityEditor.Recorder` のため、**スタンドアロンビルドでは録画不可**（`#if UNITY_EDITOR` ガード済み。ビルドではエラーログのみ）。
- **`Time.timeScale = 1` を維持**（`FrameCapturer` が録画開始時に強制設定）。
- 録画中は `Application.targetFrameRate = 30`、`vSyncCount = 0` を設定。Recorder の **Constant FPS + キャップ**により処理落ちでもフレームは欠落しません（実時間より遅くなるだけ）。
- 開始/終了フレームで動画とGTの総数が最大1フレームずれる場合があります。`ValidateSync` の警告が2以上のときのみ調査してください。
- マスターCSV はセッションフォルダ内に**追記式**で作られます。セッションごとにフォルダが分かれるため、通常は削除不要です。

## MediaPipe 処理（Python 側）

`Tools/VideoToCsv.py` に、`video.mp4` から MediaPipe Pose を実行して
`02_mediapipe_processed/mediapipe_processed_csv/Y={y}/CapturedFrames_{x}_{y}_{z}.csv`
（列: `frame_id,landmark,x,y,z,visibility`）を生成するスクリプトを同梱しています。

```bash
pip install mediapipe opencv-python
python Tools/VideoToCsv.py --input-root C:/projects/MOTIONTRACK/output_set/output01 --output-root 02_mediapipe_processed/mediapipe_processed_csv
```

---

<a id="english"></a>

## English (summary)

Data collection switched from **per-frame JPG sequences to MP4 video** to guarantee
**frame-exact synchronization between GT joint positions and video frames**.

- `FrameCapturer` records the capture camera to `video.mp4` using **Unity Recorder 5.1.6**
  (RenderTexture input, constant 30 fps) and raises a **`FrameCaptured(frameId, timeSec)`
  event in `LateUpdate`** for every recorded frame.
- `SyncedJointRecorder` writes GT rows **inside that event (same frame, same callstack)**,
  eliminating the previous 1–3 frame polling lag.
- Each Play session gets an auto-numbered folder (`output01`, `output02`, ...) under
  **`outputSetPath`** (default `C:/projects/MOTIONTRACK/output_set`); leave it empty
  to fall back to the previous flat behavior.
- Per-camera output inside the session folder: `CapturedFrames_{X}_{Y}_{Z}/video.mp4` +
  `gt_joints.csv` (`frame_id,time_sec,...`); a legacy-compatible master
  `synced_joint_positions.csv` is appended at the session root.
- **Editor-only** (Unity Recorder API); standalone builds log an error instead.
- Scene setup, trigger zones, `CaptureSystemManager`, and `AutoCaptureManager` are unchanged.
- Use `Tools/VideoToCsv.py` to run MediaPipe on the videos and produce
  `frame_id,landmark,x,y,z,visibility` CSVs for the existing Python pipeline.
