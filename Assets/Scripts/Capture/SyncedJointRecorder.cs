using UnityEngine;
using System.IO;
using System.Text;
using System.Collections.Generic;

/// <summary>
/// FrameCapturer の動画フレームと同一フレーム内で GT 関節座標を記録するクラス。
///
/// 旧実装は Update() で FrameCapturer のフレーム数をポーリングしていたため、
/// 画像とGTの間に1〜3フレームのずれが生じていた。
/// 新実装では FrameCapturer.FrameCaptured イベント（LateUpdate 内・同一コールスタック）で
/// 記録するため、動画フレーム番号と frame_id が 1:1 で同期する。
///
/// 出力:
///   {outputRoot}/{outputFolderName}/gt_joints.csv          … このカメラ位置の GT
///   {outputRoot}/synced_joint_positions.csv                … 全カメラ共通マスター（旧形式互換・追記）
/// </summary>
public class SyncedJointRecorder : MonoBehaviour
{
    [Header("Recording Settings")]
    [Tooltip("記録対象のキャラクターのAnimator")]
    public Animator targetAnimator;

    [Tooltip("出力ルート。空欄=プロジェクト直下の Output。FrameCapturer と揃えること")]
    public string outputRootPath = "";

    [Tooltip("出力ルート直下のサブフォルダ名（動画と同じフォルダ）")]
    public string outputFolderName = "CapturedFrames";

    [Tooltip("カメラ別 GT の CSVファイル名")]
    public string csvFileName = "gt_joints.csv";

    [Tooltip("全カメラ共通マスターCSV（出力ルート直下、旧形式互換）。空欄で無効")]
    public string masterCsvFileName = "synced_joint_positions.csv";

    [Header("Status")]
    [SerializeField]
    private bool isRecording = false;

    [SerializeField]
    private int recordedFrameCount = 0;

    // 記録データ
    private List<string> csvLines = new List<string>();
    private HumanBodyBones[] bones;
    private string outputPath;

    // FrameCapturerとの同期用
    private FrameCapturer frameCapturer;

    private void Awake()
    {
        // 記録対象のボーン一覧を取得
        bones = (HumanBodyBones[])System.Enum.GetValues(typeof(HumanBodyBones));

        frameCapturer = FindFirstObjectByType<FrameCapturer>();
        if (frameCapturer == null)
        {
            Debug.LogError("[SyncedJointRecorder] FrameCapturer が見つかりません！", this);
        }
    }

    /// <summary>
    /// 記録を開始（FrameCaptured イベントの購読を開始）
    /// </summary>
    public void StartRecording()
    {
        if (isRecording)
        {
            Debug.LogWarning("[SyncedJointRecorder] 既に記録中です。", this);
            return;
        }

        if (targetAnimator == null)
        {
            Debug.LogError("[SyncedJointRecorder] Target Animator が設定されていません！", this);
            return;
        }

        if (frameCapturer == null)
        {
            Debug.LogError("[SyncedJointRecorder] FrameCapturer が設定されていません！", this);
            return;
        }

        string root = CapturePathUtility.ResolveOutputRoot(outputRootPath);
        outputPath = Path.Combine(root, outputFolderName, csvFileName);

        // データをクリア
        csvLines.Clear();
        recordedFrameCount = 0;

        // CSVヘッダーを作成
        CreateCSVHeader();

        // 動画フレームと同一フレーム内で記録するためイベント購読
        frameCapturer.FrameCaptured += OnFrameCaptured;

        isRecording = true;
        Debug.Log("[SyncedJointRecorder] 同期関節座標の記録を開始しました。", this);
    }

    /// <summary>
    /// 記録を停止してCSVを保存
    /// </summary>
    public void StopRecording()
    {
        if (!isRecording) return;

        isRecording = false;

        if (frameCapturer != null)
        {
            frameCapturer.FrameCaptured -= OnFrameCaptured;
        }

        // CSVファイルを保存
        SaveCSV();

        Debug.Log($"[SyncedJointRecorder] 記録を終了しました。総フレーム数: {recordedFrameCount}", this);
        Debug.Log($"[SyncedJointRecorder] 保存先: {outputPath}", this);
    }

    /// <summary>
    /// FrameCapturer の LateUpdate から同一フレーム内で呼ばれる
    /// </summary>
    private void OnFrameCaptured(int frameId, float timeSec)
    {
        if (!isRecording) return;
        if (targetAnimator == null) return;

        RecordFrame(frameId, timeSec);
    }

    /// <summary>
    /// CSVヘッダーを作成（frame_id, time_sec, {Bone}_X, {Bone}_Y, {Bone}_Z, ...）
    /// </summary>
    private void CreateCSVHeader()
    {
        StringBuilder header = new StringBuilder();
        header.Append("frame_id,time_sec");

        foreach (HumanBodyBones bone in bones)
        {
            if (bone == HumanBodyBones.LastBone) continue; // LastBoneはスキップ

            string boneName = bone.ToString();
            header.Append($",{boneName}_X,{boneName}_Y,{boneName}_Z");
        }

        csvLines.Add(header.ToString());
    }

    /// <summary>
    /// 指定フレーム番号の関節座標を記録
    /// </summary>
    private void RecordFrame(int frameId, float timeSec)
    {
        StringBuilder line = new StringBuilder();

        // 動画フレーム番号と録画開始からの経過秒数
        line.Append($"{frameId},{timeSec:F3}");

        // 各ボーンの座標を取得
        foreach (HumanBodyBones bone in bones)
        {
            if (bone == HumanBodyBones.LastBone) continue;

            Transform boneTransform = targetAnimator.GetBoneTransform(bone);

            if (boneTransform != null)
            {
                // ワールド座標を記録
                Vector3 position = boneTransform.position;
                line.Append($",{position.x:F6},{position.y:F6},{position.z:F6}");
            }
            else
            {
                // ボーンが存在しない場合は空欄
                line.Append(",,,");
            }
        }

        csvLines.Add(line.ToString());
        recordedFrameCount++;
    }

    /// <summary>
    /// カメラ別 gt_joints.csv を保存し、マスターCSVに追記
    /// </summary>
    private void SaveCSV()
    {
        try
        {
            string directory = Path.GetDirectoryName(outputPath);
            if (!Directory.Exists(directory))
            {
                Directory.CreateDirectory(directory);
            }

            File.WriteAllLines(outputPath, csvLines, Encoding.UTF8);
            Debug.Log($"[SyncedJointRecorder] CSVファイルを保存しました: {outputPath}", this);

            AppendToMasterCSV();
        }
        catch (System.Exception e)
        {
            Debug.LogError($"[SyncedJointRecorder] CSVファイルの保存に失敗しました: {e.Message}", this);
        }
    }

    /// <summary>
    /// 全カメラ共通のマスターCSV（旧形式互換ヘッダー Frame,Time,...）にデータ行を追記
    /// </summary>
    private void AppendToMasterCSV()
    {
        if (string.IsNullOrWhiteSpace(masterCsvFileName)) return;
        if (csvLines.Count <= 1) return;

        string root = CapturePathUtility.ResolveOutputRoot(outputRootPath);
        string masterPath = Path.Combine(root, masterCsvFileName);

        var lines = new List<string>();
        if (!File.Exists(masterPath))
        {
            // 旧形式（Frame,Time,...）と互換のヘッダー
            lines.Add(csvLines[0].Replace("frame_id", "Frame").Replace("time_sec", "Time"));
        }
        lines.AddRange(csvLines.GetRange(1, csvLines.Count - 1));

        File.AppendAllLines(masterPath, lines, Encoding.UTF8);
        Debug.Log($"[SyncedJointRecorder] マスターCSVに追記しました: {masterPath}", this);
    }

    /// <summary>
    /// 記録中かどうか
    /// </summary>
    public bool IsRecording()
    {
        return isRecording;
    }

    /// <summary>
    /// 記録フレーム数を取得
    /// </summary>
    public int GetRecordedFrameCount()
    {
        return recordedFrameCount;
    }

    /// <summary>
    /// 動画フレーム数と記録フレーム数の一致を確認
    /// </summary>
    public void ValidateSync()
    {
        if (frameCapturer == null) return;

        int capturedFrames = frameCapturer.GetCapturedFrameCount();
        int recordedFrames = GetRecordedFrameCount();

        Debug.Log($"[SyncedJointRecorder] 同期確認 - 動画フレーム数: {capturedFrames}, 記録フレーム数: {recordedFrames}");

        if (capturedFrames == recordedFrames)
        {
            Debug.Log("[SyncedJointRecorder] ✅ 完全同期しています！", this);
        }
        else
        {
            Debug.LogWarning($"[SyncedJointRecorder] ⚠️ 同期にずれがあります。差: {Mathf.Abs(capturedFrames - recordedFrames)}", this);
        }
    }

    private void OnDestroy()
    {
        // 記録中なら保存
        if (isRecording)
        {
            StopRecording();
        }
    }
}
