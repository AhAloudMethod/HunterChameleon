using System;
using System.Diagnostics;
using System.IO;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;

// Sidecar copied to each build; runtime includes it verbatim in every run's metadata.
public sealed class PlayLogBuildStamp : IPostprocessBuildWithReport
{
    public int callbackOrder => 1000;
    [Serializable] class Stamp { public string built_utc, git_commit, git_status, unity_version; }
    static string Git(string arguments)
    {
        var info = new ProcessStartInfo("git", arguments) { WorkingDirectory = Directory.GetParent(Application.dataPath).FullName,
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using (var p = Process.Start(info)) { string text = p.StandardOutput.ReadToEnd(); p.WaitForExit(); return p.ExitCode == 0 ? text.Trim() : "unavailable"; }
    }
    public void OnPostprocessBuild(BuildReport report)
    {
        var stamp = new Stamp { built_utc = DateTime.UtcNow.ToString("O"), unity_version = Application.unityVersion };
        try { stamp.git_commit = Git("rev-parse HEAD"); stamp.git_status = Git("status --porcelain"); }
        catch (Exception e) { stamp.git_commit = "unavailable: " + e.Message; }
        string output = report.summary.outputPath;
        string folder = Directory.Exists(output) ? output : Path.GetDirectoryName(output);
        File.WriteAllText(Path.Combine(folder, "playlog_build.json"), JsonUtility.ToJson(stamp, true));
    }
}
