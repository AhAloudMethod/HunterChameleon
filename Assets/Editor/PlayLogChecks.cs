using System;
using System.IO;
using System.Linq;
using System.Reflection;
using UnityEngine;

public static class PlayLogChecks
{
    static string directory;
    static void Check(bool condition, string message) { if (!condition) throw new Exception("Play log regression: " + message); }
    static void Set(object obj, string name, object value) { obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).SetValue(obj, value); }
    static object Get(object obj, string name) => obj.GetType().GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(obj);
    static object Call(object obj, string name, params object[] args) => obj.GetType().GetMethod(name, BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic).Invoke(obj, args);

    public static void Run()
    {
        directory = Environment.GetEnvironmentVariable("OVGL_PLAYLOG_CHECK_DIR") ?? Path.Combine(Path.GetTempPath(), "OVGLPlayLogChecks");
        Directory.CreateDirectory(directory);
        double elapsed = 0;
        ResearchLog.Begin(Path.Combine(directory, "journal"), () => elapsed);
        elapsed = 1.25;
        ResearchLog.Write("test_detail", targetType: "fish,\"gold\"", position: new Vector3(1, 2, 3), speedBefore: 2f, speedAfter: 4f);
        ResearchLog.End();
        ResearchLog.End();
        var lines = File.ReadAllLines(Path.Combine(directory, "journal/events_trial1.csv"));
        Check(lines[0] == ResearchLog.Header, "event columns changed");
        Check(lines.Count(s => s.Contains(",trial_start,")) == 1 && lines.Count(s => s.Contains(",trial_end,")) == 1, "duplicate boundaries");
        Check(lines.Any(s => s.StartsWith("1.25,") && s.Contains("\"fish,\"\"gold\"\"\"")), "invariant numbers/CSV escaping");
        Check(File.ReadAllText(Path.Combine(directory, "journal/log_metadata.json")).Contains("2.0.0"), "schema metadata missing");
        RunGameChecks();
        InputRecordingChecks.Run();
        Debug.Log("PLAYLOG_CHECKS_SUCCEEDED " + directory);
    }


    static void CollectGeneratedRun(string source, string label)
    {
        Check(Path.GetFileName(source).StartsWith("run_"), "unexpected test directory");
        string target = Path.Combine(directory, label + "_" + Guid.NewGuid().ToString("N"));
        Check(!Directory.Exists(target), "test output already exists: " + target);
        Directory.CreateDirectory(target);
        foreach (string file in Directory.GetFiles(source))
        {
            string name = Path.GetFileName(file);
            Check(name == "input_trial1.csv" || name == "events_trial1.csv" || name == "log_metadata.json"
                || System.Text.RegularExpressions.Regex.IsMatch(name, @"^\d{8}_\d{6}_\d{3}(?:_\d+)?(?:\.csv|_events\.csv|_player_progress\.csv|_stage\.json|_stage\.csv)$"), "unexpected generated file");
            File.Copy(file, Path.Combine(target, name));
            File.Delete(file);
        }
        Directory.Delete(source); // deliberately non-recursive
    }

    static void RunGameChecks()
    {
        double elapsed = 0;
        ResearchLog.Begin(Path.Combine(directory, "chameleon_shots"), () => elapsed);
        ShotEventRecorder.Reset();
        var first = new GameObject("GoldApple(Clone)");
        var second = new GameObject("Fly(Clone)");
        TargetEventTracker.Spawned(first);
        string firstId = TargetEventTracker.Id(first);
        TargetEventTracker.Spawned(second);
        ShotEventRecorder.Begin(new Vector2(3, 4));
        elapsed = 0.2;
        TargetEventTracker.MarkRemoval(first, "caught");
        TargetEventTracker.Disabled(first);
        ShotEventRecorder.Caught(firstId, "GoldApple", 10, true, Vector3.zero);
        ShotEventRecorder.Caught(TargetEventTracker.Id(second), "Fly", 5, true, Vector3.one);
        ShotEventRecorder.Finish("resolved");
        ShotEventRecorder.Begin(Vector2.zero);
        ShotEventRecorder.Finish("resolved");
        TargetEventTracker.Spawned(first); // pooled object has a new life ID
        Check(firstId != TargetEventTracker.Id(first), "pooled spawn ID reused");
        TargetEventTracker.Disabled(first);
        TargetEventTracker.Disabled(first);
        ResearchLog.End();
        var rows = File.ReadAllLines(Path.Combine(directory, "chameleon_shots/events_trial1.csv"));
        Check(rows.Count(s => s.Contains(",shot,")) == 2, "shot count");
        Check(rows.Count(s => s.Contains(",shot_result,")) == 2, "missing shot result");
        Check(rows.Count(s => s.Contains(",target_caught,")) == 2, "multi-catch lost");
        Check(rows.Count(s => s.Contains(",target_escaped,")) == 1, "escape duplicated or caught counted as escape");
        Check(rows.Any(s => s.Contains("GoldApple|Fly")), "shot target list lost");
        ShotEventRecorder.Begin(Vector2.one); // actual launch before trial start
        ResearchLog.Begin(Path.Combine(directory, "carryover"), () => elapsed);
        ShotEventRecorder.Reset();
        ShotEventRecorder.Caught("carry", "Fly", 5, true, Vector3.one);
        ShotEventRecorder.Finish("resolved"); ResearchLog.End();
        var carry = File.ReadAllLines(Path.Combine(directory, "carryover/events_trial1.csv"));
        Check(carry.Count(r => r.Contains(",shot_carryover,")) == 1 && carry.Count(r => r.Contains(",target_caught,")) == 1, "boundary shot lost");
        Check(carry.Count(r => r.Contains(",shot,")) == 0, "legacy shot count changed for countdown launch");
        var statsHost = new GameObject("TestStats");
        var stats = statsHost.AddComponent<GameStatsUpdater>();
        stats.ResetStats();
        stats.SetRecording(true);
        stats.OnTongueShot(); stats.OnTongueHitTarget(); stats.OnTongueHitTarget(); stats.OnScoreAdded(15);
        Check(stats.ShotCount == 1 && stats.HitCount == 2 && stats.Score == 15, "shot vs target aggregate semantics");
        Check(typeof(GameStatsUpdater).GetProperty("StreamScore", BindingFlags.Instance | BindingFlags.NonPublic).IsDefined(typeof(StreamParamAttribute)), "score stream missing");
        var registry = new ParamRegistry();
        registry.Refresh();
        var cache = new LogItemCache();
        var stream = new StreamLogger(registry, cache);
        stream.ResetForNewTrial(); stream.StartStream(); stream.TickStream(1, 1);
        Check(cache.Header.SequenceEqual(new[] { "time", "frame", "score", "combo" }), "stream prefix/order changed");
        Check(Convert.ToSingle(cache.Rows[0][2]) == 15, "stream score not sampled");
        File.WriteAllBytes(Path.Combine(directory, "chameleon_progress.csv"), LogCsvGenerator.CreateCSVContent(cache.Header, cache.Rows));
        // Exercise the actual physics hit processor with two prey, one with two colliders.
        GameStatsUpdater.Instance = stats;
        stats.ResetStats(); stats.SetRecording(true);
        first.transform.position = new Vector3(10000, 10000, 0);
        second.transform.position = first.transform.position + Vector3.right * 0.2f;
        var a = first.AddComponent<PlayLogCheckTarget>(); a.points = 10;
        var b = second.AddComponent<PlayLogCheckTarget>(); b.points = 5;
        first.AddComponent<BoxCollider2D>(); first.AddComponent<CircleCollider2D>(); second.AddComponent<BoxCollider2D>();
        Physics2D.SyncTransforms();
        var tip = new GameObject("TestTongueTip");
        var processor = tip.AddComponent<TongueTipTargetProcessor>();
        ResearchLog.Begin(Path.Combine(directory, "actual_multihit"), () => elapsed);
        ShotEventRecorder.Reset();
        TargetEventTracker.Spawned(first); TargetEventTracker.Spawned(second);
        stats.OnTongueShot(); ShotEventRecorder.Begin((Vector2)first.transform.position);
        Check(processor.TryProcess(first.transform.position, 1), "actual targets not detected");
        ShotEventRecorder.Finish("resolved"); ResearchLog.End();
        Check(stats.ShotCount == 1 && stats.HitCount == 2 && stats.Score == 15, "actual multi-catch duplicated/lost target");
        var logHost = new GameObject("TestParamLogger");
        var logger = logHost.AddComponent<ParamLogger>();
        typeof(ParamLogger).GetProperty("Instance").SetValue(null, logger);
        var paramRegistry = (ParamRegistry)Get(logger, "registry");
        var streamLogger = new StreamLogger(paramRegistry, (LogItemCache)Get(logger, "streamCache"));
        var snapshotLogger = new SnapshotLogger(paramRegistry, (LogItemCache)Get(logger, "snapshotCache"));
        streamLogger.Subscribe(paramRegistry); snapshotLogger.Subscribe(paramRegistry);
        Set(logger, "streamLogger", streamLogger); Set(logger, "snapshotLogger", snapshotLogger);
        stats.ResetStats(); stats.SetRecording(true);
        first.SetActive(true); second.SetActive(true);
        Physics2D.SyncTransforms();
        var prefab = UnityEditor.AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabs/ParamLogger.prefab");
        UnityEditor.EditorUtility.CopySerialized(prefab.GetComponent<ParamLogger>(), logger);
        logger.StartTrial();
        string runPath = Path.Combine(Application.persistentDataPath, "PlayLogs", "run_" + (string)Get(logger, "runId"));
        TargetEventTracker.Spawned(first); TargetEventTracker.Spawned(second);
        stats.OnTongueShot(); ShotEventRecorder.Begin(first.transform.position);
        Check(processor.TryProcess(first.transform.position, 1), "full trial multi-catch");
        ShotEventRecorder.Finish("resolved");
        logger.StartStream(); Call(logger, "LateUpdate");
        logger.CaptureSnapshot(); logger.EndTrial();
        CollectGeneratedRun(runPath, "completed_run");
        Call(logger, "OnDestroy");
        UnityEngine.Object.DestroyImmediate(logHost);
        UnityEngine.Object.DestroyImmediate(tip);
        UnityEngine.Object.DestroyImmediate(statsHost);
        UnityEngine.Object.DestroyImmediate(first);
        UnityEngine.Object.DestroyImmediate(second);
    }

}

public sealed class PlayLogCheckTarget : MonoBehaviour, ITarget
{
    public float points;
    public bool IsReward => true;
    public bool CanCollide => false;
    public float BaseScore => points;
    public float CollideScore => 0;
    public void OnHitByTongue()
    {
        GameStatsUpdater.Instance.OnTongueHitTarget();
        TargetEventTracker.MarkRemoval(gameObject, "caught");
        TargetEventTracker.Disabled(gameObject);
        gameObject.SetActive(false);
    }
    public void OnHitByChameleon() { }
    public void DisableSelf() { }
}
