using UnityEngine;
using UnityEngine.UI;

// Soft screen transition: a cream veil on its own top canvas that snaps in and eases out whenever the
// screen changes (map <-> level), hiding the one-frame rebuild. Never blocks input; unscaled time.
public class ScreenFade : MonoBehaviour
{
    static ScreenFade inst;
    Image veil; float t = 1f;
    const float Dur = 0.32f;

    public static void Init(Transform parent)
    {
        var go = new GameObject("ScreenFade", typeof(Canvas));
        go.transform.SetParent(parent);
        var c = go.GetComponent<Canvas>(); c.renderMode = RenderMode.ScreenSpaceOverlay; c.sortingOrder = 500;
        inst = go.AddComponent<ScreenFade>();
        var v = new GameObject("Veil", typeof(RectTransform), typeof(Image));
        v.transform.SetParent(go.transform, false);
        var rt = (RectTransform)v.transform; rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero;
        inst.veil = v.GetComponent<Image>(); inst.veil.raycastTarget = false;
        inst.veil.color = new Color(1f, 0.97f, 0.9f, 0f);
        v.SetActive(false);
    }

    public static void Kick() { if (inst == null) return; inst.t = 0f; inst.veil.gameObject.SetActive(true); inst.Apply(); }

    void Update() { if (t < 1f) { t += Mathf.Min(Time.unscaledDeltaTime, 0.05f) / Dur; Apply(); } }

    void Apply()
    {
        float k = Mathf.Clamp01(t);
        var col = veil.color; col.a = (1f - k) * (1f - k) * 0.92f;   // ease-out: quick reveal, soft tail
        veil.color = col;
        if (k >= 1f) veil.gameObject.SetActive(false);
    }
}
