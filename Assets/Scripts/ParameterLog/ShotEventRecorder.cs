using System;
using System.Collections.Generic;
using UnityEngine;

// One shot and one result per extension; each caught target also gets its own row.
public static class ShotEventRecorder
{
    static int nextId;
    static int? activeId;
    static float score;
    static int rewards, penalties;
    static readonly List<string> targets = new List<string>();
    static Vector2 aim;
    static bool outsideFlight;
    static long outsideUtc;
    static int outsideFrame;
    [Serializable] class Origin { public long fired_unix_ms; public int fired_frame; }

    public static void Reset()
    {
        nextId = 0;
        activeId = null;
        score = 0;
        rewards = penalties = 0;
        targets.Clear();
        TargetEventTracker.Reset();
        // A tongue launched during countdown may resolve after gameplay starts.
        // Preserve legacy shot_count (launches during play), but retain these catches.
        if (outsideFlight)
        {
            activeId = 0;
            ResearchLog.Write("shot_carryover", shotId: 0, position: (Vector3)aim,
                outcome: "pending", reason: "started_before_trial",
                details: JsonUtility.ToJson(new Origin { fired_unix_ms = outsideUtc, fired_frame = outsideFrame }));
        }
        outsideFlight = false;
    }

    public static void Begin(Vector2 target)
    {
        if (!ResearchLog.Active)
        {
            outsideFlight = true;
            outsideUtc = ResearchLog.UtcNow;
            outsideFrame = Time.frameCount;
            aim = target;
            return;
        }
        Finish("interrupted");
        activeId = ++nextId;
        score = 0;
        rewards = penalties = 0;
        targets.Clear();
        aim = target;
        ResearchLog.Write("shot", shotId: activeId, position: (Vector3)aim, combo: Combo(), outcome: "pending");
    }

    public static void Caught(string id, string type, float awarded, bool reward, Vector3 position)
    {
        if (!activeId.HasValue || !ResearchLog.Active) return;
        score += awarded;
        if (reward) rewards++; else penalties++;
        targets.Add(type);
        ResearchLog.Write("target_caught", targetId: id, targetType: type, shotId: activeId,
            position: position, scoreDelta: awarded, combo: Combo(), outcome: reward ? "reward" : "penalty");
    }

    public static void Finish(string reason)
    {
        if (!ResearchLog.Active) { outsideFlight = false; activeId = null; return; }
        if (!activeId.HasValue) return;
        ResearchLog.Write("shot_result", shotId: activeId, position: (Vector3)aim, scoreDelta: score,
            combo: Combo(), outcome: reason != "resolved" ? "interrupted" : targets.Count == 0 ? "miss" : penalties > 0 ? "penalty_hit" : "hit",
            reason: reason, details: string.Join("|", targets));
        activeId = null;
    }

    static int Combo() => ComboCounter.Instance != null ? ComboCounter.Instance.comboCount : 0;
}
