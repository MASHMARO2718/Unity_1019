using UnityEngine;
using System;
using System.IO;

#if UNITY_EDITOR
using UnityEditor.Recorder;
using UnityEditor.Recorder.Encoder;
using UnityEditor.Recorder.Input;
#endif

/// <summary>
/// カメラ映像を Unity Recorder で MP4 動画（video.mp4）として録画するクラス。
///
/// GT（関節座標）との同期のため、録画中は毎フレーム LateUpdate で
/// FrameCaptured(frameId, timeSec) イベントを発火する。
/// Recorder はフレーム末尾（LateUpdate 後）にバックバッファを取得するため、
/// イベント購読側が同一コールスタック内で記録した骨格座標は
/// 動画の同じフレーム番号と 1:1 で対応する。
///
/// 注意: Unity Recorder はエディタ専用（UnityEditor.Recorder）。
/// スタンドアロンビルドでは録画できない（エラーを出して何もしない）。
/// </summary>
public class FrameCapturer : MonoBehaviour
{
    [Header("Capture Settings")]
    [Tooltip("撮影するカメラ")]
    public Camera targetCamera;

    [Tooltip("動画の幅")]
    public int captureWidth = 1280;

    [Tooltip("動画の高さ")]
    public int captureHeight = 720;

    [Tooltip("動画フレームレート")]
    public int targetFrameRate = 30;

    [Tooltip("固定フレームレート録画（Recorder の Constant FPS。処理落ちしてもフレームを取りこぼさない）")]
    public bool useFixedFrameRate = true;

    [Tooltip("出力映像が上下反転する場合にオンにする（グラフィックスAPI依存）")]
    public bool flipVideo = false;

    [Header("Output Settings")]
    [Tooltip("出力ルート。空欄=プロジェクト直下の Output。相対=プロジェクトルート基準。絶対パス可")]
    public string outputRootPath = "";

    [Tooltip("出力ルート直下のサブフォルダ名（実行ごとに CaptureSystemManager 等で上書き可）")]
    public string outputFolderName = "CapturedFrames";

    [Tooltip("動画ファイル名（拡張子 .mp4 は自動付与）")]
    public string videoFileName = "video";

    [Header("Status")]
    [SerializeField]
    private bool isCapturing = false;

    [SerializeField]
    private int capturedFrameCount = 0;

    /// <summary>
    /// 録画フレームごとに (frameId, timeSec) で発火。
    /// GT 記録はこのイベント内（同一フレームの LateUpdate）で行うこと。
    /// </summary>
    public event Action<int, float> FrameCaptured;

    private string outputPath;
    private RenderTexture renderTexture;

#if UNITY_EDITOR
    private RecorderController recorderController;
#endif

    /// <summary>
    /// 録画を開始
    /// </summary>
    public void StartCapture()
    {
        if (isCapturing)
        {
            Debug.LogWarning("[FrameCapturer] 既に録画中です。", this);
            return;
        }

        if (targetCamera == null)
        {
            Debug.LogError("[FrameCapturer] Target Camera が設定されていません！", this);
            return;
        }

#if UNITY_EDITOR
        string root = CapturePathUtility.ResolveOutputRoot(outputRootPath);
        outputPath = Path.Combine(root, outputFolderName);

        try
        {
            Directory.CreateDirectory(outputPath);
        }
        catch (Exception e)
        {
            Debug.LogError($"[FrameCapturer] 出力フォルダの作成に失敗しました: {e.Message}", this);
            return;
        }

        // GT と動画 fps を一致させるための設定（Recorder の Constant FPS が主、以下は保険）
        Time.timeScale = 1f;
        Application.targetFrameRate = targetFrameRate;
        QualitySettings.vSyncCount = 0;

        // カメラを RenderTexture に描画させ、それを Recorder の入力にする
        renderTexture = new RenderTexture(captureWidth, captureHeight, 24);
        renderTexture.Create();
        targetCamera.targetTexture = renderTexture;

        var controllerSettings = ScriptableObject.CreateInstance<RecorderControllerSettings>();

        var movieSettings = ScriptableObject.CreateInstance<MovieRecorderSettings>();
        movieSettings.name = "FrameCapturer MP4";
        movieSettings.Enabled = true;
        movieSettings.EncoderSettings = new CoreEncoderSettings
        {
            Codec = CoreEncoderSettings.OutputCodec.MP4,
            EncodingQuality = CoreEncoderSettings.VideoEncodingQuality.High,
        };
        movieSettings.CaptureAudio = false;
        movieSettings.ImageInputSettings = new RenderTextureInputSettings
        {
            OutputWidth = captureWidth,
            OutputHeight = captureHeight,
            RenderTexture = renderTexture,
            FlipFinalOutput = flipVideo,
        };
        // OutputFile は拡張子なしで指定する（Recorder が .mp4 を付与）
        movieSettings.OutputFile = Path.Combine(outputPath, videoFileName).Replace('\\', '/');

        controllerSettings.AddRecorderSettings(movieSettings);
        controllerSettings.SetRecordModeToManual();
        controllerSettings.FrameRate = targetFrameRate;
        controllerSettings.FrameRatePlayback = useFixedFrameRate
            ? FrameRatePlayback.Constant
            : FrameRatePlayback.Variable;
        controllerSettings.CapFrameRate = useFixedFrameRate;

        recorderController = new RecorderController(controllerSettings);
        recorderController.PrepareRecording();

        if (!recorderController.StartRecording())
        {
            Debug.LogError("[FrameCapturer] Recorder の開始に失敗しました。", this);
            CleanupRecorder();
            return;
        }

        isCapturing = true;
        capturedFrameCount = 0;

        Debug.Log($"[FrameCapturer] 録画を開始しました: {movieSettings.OutputFile}.mp4 " +
                  $"({captureWidth}x{captureHeight}, {targetFrameRate}fps)", this);
#else
        Debug.LogError("[FrameCapturer] Unity Recorder はエディタ専用です。ビルドでは録画できません。", this);
#endif
    }

    private void LateUpdate()
    {
        if (!isCapturing) return;

        // このフレームの姿勢が動画フレーム capturedFrameCount として書き出される。
        // Recorder のキャプチャ（フレーム末尾）より前の同一フレーム内で GT を確定させる。
        float timeSec = capturedFrameCount / (float)targetFrameRate;
        FrameCaptured?.Invoke(capturedFrameCount, timeSec);
        capturedFrameCount++;
    }

    /// <summary>
    /// 録画を停止
    /// </summary>
    public void StopCapture()
    {
        if (!isCapturing) return;

        isCapturing = false;

#if UNITY_EDITOR
        CleanupRecorder();
        Debug.Log($"[FrameCapturer] 録画を終了しました。総フレーム数: {capturedFrameCount}", this);
        Debug.Log($"[FrameCapturer] 保存先: {outputPath}", this);
#endif
    }

#if UNITY_EDITOR
    private void CleanupRecorder()
    {
        if (recorderController != null)
        {
            if (recorderController.IsRecording())
            {
                recorderController.StopRecording();
            }
            recorderController = null;
        }

        if (targetCamera != null)
        {
            targetCamera.targetTexture = null;
        }

        if (renderTexture != null)
        {
            renderTexture.Release();
            Destroy(renderTexture);
            renderTexture = null;
        }
    }
#endif

    /// <summary>
    /// 録画中かどうか
    /// </summary>
    public bool IsCapturing()
    {
        return isCapturing;
    }

    /// <summary>
    /// 録画済みフレーム数を取得
    /// </summary>
    public int GetCapturedFrameCount()
    {
        return capturedFrameCount;
    }

    private void OnDestroy()
    {
        isCapturing = false;
#if UNITY_EDITOR
        CleanupRecorder();
#endif
    }
}
