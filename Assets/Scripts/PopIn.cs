using UnityEngine;

// Pops a popup card in each time it is shown: quick scale-up with a little overshoot (back-out), plus a fade
// when a CanvasGroup is present. Unscaled time: the settings popup pauses the game.
public class PopIn : MonoBehaviour
{
    public float duration = 0.28f;
    float t;
    CanvasGroup cg;

    void OnEnable() { t = 0f; cg = GetComponent<CanvasGroup>(); Apply(); }
    void Update() { if (t < duration) { t += Mathf.Min(Time.unscaledDeltaTime, 0.05f); Apply(); } }

    void Apply()
    {
        float k = Mathf.Clamp01(t / duration);
        const float s = 1.70158f;   // back-out
        float b = 1f + (s + 1f) * Mathf.Pow(k - 1f, 3) + s * Mathf.Pow(k - 1f, 2);
        transform.localScale = Vector3.one * Mathf.LerpUnclamped(0.7f, 1f, b);
        if (cg != null) cg.alpha = Mathf.Clamp01(k * 2.5f);
    }
}
