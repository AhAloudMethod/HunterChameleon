using System.Collections.Generic;
using UnityEngine;

public static class TargetEventTracker
{
    sealed class Life { public string id, reason; public bool removed; }
    static readonly Dictionary<int, Life> lives = new Dictionary<int, Life>();
    static int nextId;
    public static void Reset() { lives.Clear(); nextId = 0; }

    public static string Id(GameObject target)
    {
        return lives.TryGetValue(target.GetInstanceID(), out var life) ? life.id : target.GetInstanceID().ToString();
    }

    public static void Spawned(GameObject target)
    {
        if (!ResearchLog.Active) return;
        var life = new Life { id = (++nextId).ToString() };
        lives[target.GetInstanceID()] = life;
        ResearchLog.Write("target_spawned", targetId: life.id, targetType: target.name.Replace("(Clone)", "").Trim(), position: target.transform.position);
    }

    public static void MarkRemoval(GameObject target, string reason)
    {
        if (lives.TryGetValue(target.GetInstanceID(), out var life)) life.reason = reason;
    }

    public static void Disabled(GameObject target)
    {
        if (!lives.TryGetValue(target.GetInstanceID(), out var life) || life.removed) return;
        life.removed = true;
        ResearchLog.Write(life.reason == null ? "target_escaped" : "target_removed", targetId: life.id,
            targetType: target.name.Replace("(Clone)", "").Trim(), position: target.transform.position, reason: life.reason ?? "offscreen_or_lifetime");
    }
}
