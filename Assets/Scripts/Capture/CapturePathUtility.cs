using System.IO;
using UnityEngine;

/// <summary>
/// 撮影出力・入力ファイルのパス解決。空欄時は従来どおり プロジェクトルート/Output を使用。
/// </summary>
public static class CapturePathUtility
{
    public static string ProjectRoot => Directory.GetParent(Application.dataPath).FullName;

    /// <summary>
    /// 出力のルートディレクトリ。空欄 → プロジェクト直下の Output。相対パスはプロジェクトルート基準。絶対パス可。
    /// </summary>
    public static string ResolveOutputRoot(string configuredRoot)
    {
        if (string.IsNullOrWhiteSpace(configuredRoot))
            return Path.Combine(ProjectRoot, "Output");

        string t = configuredRoot.Trim();
        if (Path.IsPathRooted(t))
            return Path.GetFullPath(t);

        return Path.GetFullPath(Path.Combine(ProjectRoot, t));
    }

    /// <summary>
    /// baseRoot 直下に連番フォルダ（例: output01, output02, ...）を新規作成してそのパスを返す。
    /// 既存の「prefix+数字」フォルダの最大番号 +1 を採番する。
    /// </summary>
    public static string CreateNumberedSessionRoot(string baseRoot, string prefix = "output")
    {
        Directory.CreateDirectory(baseRoot);

        int max = 0;
        foreach (string dir in Directory.GetDirectories(baseRoot))
        {
            string name = Path.GetFileName(dir);
            if (name.StartsWith(prefix, System.StringComparison.OrdinalIgnoreCase) &&
                int.TryParse(name.Substring(prefix.Length), out int n) && n > max)
            {
                max = n;
            }
        }

        string sessionRoot = Path.Combine(baseRoot, $"{prefix}{max + 1:D2}");
        Directory.CreateDirectory(sessionRoot);
        return sessionRoot;
    }

    /// <summary>
    /// ファイルパス。相対はプロジェクトルート基準。絶対パス可。空欄は null。
    /// </summary>
    public static string ResolveFilePath(string configuredPath)
    {
        if (string.IsNullOrWhiteSpace(configuredPath))
            return null;

        string t = configuredPath.Trim();
        if (Path.IsPathRooted(t))
            return Path.GetFullPath(t);

        return Path.GetFullPath(Path.Combine(ProjectRoot, t));
    }
}
