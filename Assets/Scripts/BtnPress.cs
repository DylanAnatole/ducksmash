using UnityEngine;
using UnityEngine.EventSystems;

// Tactile button: squashes a little on press and springs back with a small overshoot on release.
// Unscaled time, so it also works in the paused settings popup. Idle buttons are left untouched,
// so other code that scales a button (the booster nudge) keeps working.
public class BtnPress : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
{
    Vector3 rest; bool held, animating; float k = 1f, vel;

    public void OnPointerDown(PointerEventData e)
    {
        if (!animating) rest = transform.localScale;
        held = true; animating = true;
        Sfx.Buzz(8);   // a faint tick under the finger on phones (respects the Rung setting)
    }
    public void OnPointerUp(PointerEventData e) { held = false; }
    public void OnPointerExit(PointerEventData e) { held = false; }
    void OnDisable() { if (animating) transform.localScale = rest; animating = held = false; k = 1f; vel = 0f; }

    void LateUpdate()
    {
        if (!animating) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        float target = held ? 0.9f : 1f;
        // critically-under-damped spring: quick squash, bouncy release
        vel += ((target - k) * 420f - vel * 22f) * dt;
        k += vel * dt;
        transform.localScale = rest * k;
        if (!held && Mathf.Abs(k - 1f) < 0.002f && Mathf.Abs(vel) < 0.02f) { k = 1f; vel = 0f; transform.localScale = rest; animating = false; }
    }
}
