using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using UnityEngine;

// Additive research journal. All calls run on Unity's main thread.
public static class ResearchLog
{
    public const string SchemaVersion = "2.0.0";
    public const string Header = "time,frame,unix_ms,event_type,sequence,target_id,target_type,position_x,position_y,position_z,from_x,from_y,from_z,speed_before,speed_after,score_delta,combo,shot_id,outcome,reason,distance,details";
    static StreamWriter writer;
    static Func<double> clock;
    static int sequence;
    static double countdownRealtime;
    static long countdownUtc;
    static int countdownFrame;
    static double lastFlush;
    public static bool Active => writer != null;
    public static long UtcNow => DateTimeOffset.UtcNow.ToUnixTimeMilliseconds();
    public static string SettingsPath => Path.Combine(Application.isEditor ? Application.persistentDataPath : Path.GetDirectoryName(Application.dataPath), "experiment_logging.json");

    [Serializable] public class Settings { public bool sync_markers = false; }
    [Serializable] public class Metadata
    {
        public string log_schema_version = SchemaVersion;
        public string game = Application.productName;
        public string application_version = Application.version;
        public string build_guid = Application.buildGUID;
        public string assembly_mvid = typeof(ResearchLog).Assembly.ManifestModule.ModuleVersionId.ToString();
        public string build_info;
        public long trial_start_unix_ms;
        public bool sync_markers;
        public string time_basis = "existing gameplay clock; countdown is negative realtime offset; frame is Unity Time.frameCount";
    }

    public static bool SyncMarkersEnabled()
    {
        try
        {
            return Array.IndexOf(Environment.GetCommandLineArgs(), "--experiment-sync-markers") >= 0
                || (File.Exists(SettingsPath) && JsonUtility.FromJson<Settings>(File.ReadAllText(SettingsPath)).sync_markers);
        }
        catch (Exception e) { Debug.LogWarning("[ResearchLog] Invalid experiment settings: " + e.Message); return false; }
    }

    public static void Countdown()
    {
        countdownRealtime = Time.realtimeSinceStartupAsDouble;
        countdownUtc = UtcNow;
        countdownFrame = Time.frameCount;
        ResearchSyncMarker.Pulse(SyncMarkersEnabled());
    }

    public static void Begin(string directory, Func<double> gameplayClock)
    {
        Close();
        clock = gameplayClock;
        sequence = 0;
        try
        {
            Directory.CreateDirectory(directory);
            writer = new StreamWriter(new FileStream(Path.Combine(directory, "events_trial1.csv"), FileMode.Create, FileAccess.Write, FileShare.Read), new UTF8Encoding(true));
            writer.WriteLine(Header);
            string buildPath = Path.Combine(Application.isEditor ? Application.persistentDataPath : Path.GetDirectoryName(Application.dataPath), "playlog_build.json");
            var metadata = new Metadata { trial_start_unix_ms = UtcNow, sync_markers = SyncMarkersEnabled(), build_info = File.Exists(buildPath) ? File.ReadAllText(buildPath) : "editor/unpackaged; identify compiled code by assembly_mvid" };
            File.WriteAllText(Path.Combine(directory, "log_metadata.json"), JsonUtility.ToJson(metadata, true), new UTF8Encoding(false));
            if (countdownUtc != 0)
                Write("countdown_start", time: -(Time.realtimeSinceStartupAsDouble - countdownRealtime), frame: countdownFrame, utc: countdownUtc);
            countdownUtc = 0;
            Write("trial_start");
            Write("gameplay_start");
            writer.Flush();
            lastFlush = Time.realtimeSinceStartupAsDouble;
            ResearchSyncMarker.Pulse(metadata.sync_markers);
        }
        catch (Exception e) { Debug.LogError("[ResearchLog] Could not open journal: " + e); Close(); }
    }

    public static void Write(string eventType, string targetId = null, string targetType = null,
        Vector3? position = null, Vector3? from = null, float? speedBefore = null, float? speedAfter = null,
        float? scoreDelta = null, int? combo = null, int? shotId = null, string outcome = null,
        string reason = null, float? distance = null, string details = null,
        double? time = null, int? frame = null, long? utc = null)
    {
        if (writer == null) return;
        try
        {
            object[] cells = { time ?? clock(), frame ?? Time.frameCount, utc ?? UtcNow, eventType, sequence++, targetId, targetType,
                position?.x, position?.y, position?.z, from?.x, from?.y, from?.z, speedBefore, speedAfter, scoreDelta, combo, shotId, outcome, reason, distance, details };
            var row = new string[cells.Length];
            for (int i = 0; i < cells.Length; i++) row[i] = Cell(cells[i]);
            writer.WriteLine(string.Join(",", row));
            if (Time.realtimeSinceStartupAsDouble - lastFlush >= 0.5)
            { writer.Flush(); lastFlush = Time.realtimeSinceStartupAsDouble; }
        }
        catch (Exception e) { Debug.LogError("[ResearchLog] Write failed: " + e); Close(); }
    }

    public static string Cell(object value)
    {
        string s = value is IFormattable f ? f.ToString(null, CultureInfo.InvariantCulture) : value?.ToString() ?? "";
        return s.IndexOfAny(new[] { ',', '"', '\r', '\n' }) >= 0 ? "\"" + s.Replace("\"", "\"\"") + "\"" : s;
    }

    public static void End(string reason = "completed")
    {
        if (!Active) return;
        Write("trial_end", reason: reason);
        ResearchSyncMarker.Pulse(SyncMarkersEnabled());
        Close();
    }

    public static void Close()
    {
        try { writer?.Dispose(); }
        catch (Exception e) { Debug.LogError("[ResearchLog] Close failed: " + e.Message); }
        writer = null;
        clock = null;
    }
}
