using UnityEngine;
using UnityEngine.UI;

// Persistent overlay survives a result-scene transition. No input interception.
public sealed class ResearchSyncMarker : MonoBehaviour
{
    static ResearchSyncMarker instance;
    Image square;
    int throughFrame;

    public static void Pulse(bool enabled)
    {
        if (!enabled) return;
        if (instance == null)
        {
            var host = new GameObject("ResearchSyncMarker");
            DontDestroyOnLoad(host);
            instance = host.AddComponent<ResearchSyncMarker>();
            var canvas = host.AddComponent<Canvas>();
            canvas.renderMode = RenderMode.ScreenSpaceOverlay;
            canvas.sortingOrder = short.MaxValue;
            var box = new GameObject("SyncSquare");
            box.transform.SetParent(host.transform, false);
            instance.square = box.AddComponent<Image>();
            instance.square.color = Color.white;
            instance.square.raycastTarget = false;
            var rect = instance.square.rectTransform;
            rect.anchorMin = rect.anchorMax = rect.pivot = Vector2.one;
            rect.anchoredPosition = new Vector2(-8, -8);
            rect.sizeDelta = new Vector2(24, 24);
        }
        instance.throughFrame = Time.frameCount + 2;
        instance.square.enabled = true;
    }

    void LateUpdate() { square.enabled = Time.frameCount <= throughFrame; }
    void OnDestroy() { if (instance == this) instance = null; }
}
