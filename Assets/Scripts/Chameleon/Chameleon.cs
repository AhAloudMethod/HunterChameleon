using UnityEngine;

public class Chameleon : MonoBehaviour
{
    private void OnTriggerEnter2D(Collider2D collision)
    {
        if (collision.TryGetComponent(out ITarget target))
        {
            if (!target.CanCollide) { return; }

            target.OnHitByChameleon();

            // 減算スコアを取得し、スコアを反映
            float baseScore = target.CollideScore;
            if (GameStatsUpdater.Instance) { GameStatsUpdater.Instance.OnScoreAdded(baseScore); }
            ResearchLog.Write("body_collision", targetId: TargetEventTracker.Id(collision.gameObject), targetType: collision.name,
                position: collision.transform.position, scoreDelta: baseScore);
        }
    }
}
