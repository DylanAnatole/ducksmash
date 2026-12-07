using UnityEngine;

// iPhone notch / Dynamic Island / home bar and Android punch-hole cameras: screen bars (top HUD, map header,
// bottom tray, buttons) live in a "Safe" child that is fitted to Screen.safeArea, while full-bleed art
// (backgrounds, gradients, flashes, curtains) stays on the whole screen.
// PlayerPrefs "ds_fakeNotch" = 1 fakes an iPhone 15 inset (top 59pt, bottom 34pt) to check layouts in the editor.
public class SafeArea : MonoBehaviour
{
    RectTransform rt; Rect last; Vector2Int lastScreen;
    public static int Version;   // bumps whenever the fitted area changes (the game camera re-fits its framing)

    public static Rect Area
    {
        get
        {
            var sa = Screen.safeArea;
            if (PlayerPrefs.GetInt("ds_fakeNotch", 0) == 1)
            {
                float k = Screen.height / 852f;   // iPhone 15: 852pt tall, 59pt top inset, 34pt bottom
                sa = new Rect(0, 34f * k, Screen.width, Screen.height - (59f + 34f) * k);
            }
            if (sa.width <= 0 || sa.height <= 0) sa = new Rect(0, 0, Screen.width, Screen.height);
            return sa;
        }
    }

    // Moves every direct child of `root` that is pinned to the top or bottom edge (plus `extra` names) into a
    // safe-area container placed where the first of them was. Draw order among the moved children is kept.
    public static RectTransform Wrap(RectTransform root, params string[] extra) => Wrap(root, true, extra);

    // only the named children (screens whose top content is laid out around the centre, e.g. win/lose)
    public static RectTransform WrapOnly(RectTransform root, params string[] names) => Wrap(root, false, names);

    static RectTransform Wrap(RectTransform root, bool edges, string[] extra)
    {
        var moved = new System.Collections.Generic.List<Transform>();
        foreach (Transform c in root)
        {
            var r = c as RectTransform; if (r == null) continue;
            bool edge = edges && Mathf.Approximately(r.anchorMin.y, r.anchorMax.y) && (r.anchorMin.y < 0.01f || r.anchorMin.y > 0.99f);
            if (edge || System.Array.IndexOf(extra, c.name) >= 0) moved.Add(c);
        }
        var safe = UIKit.Stretch(UIKit.Rect("Safe", root));
        safe.gameObject.AddComponent<SafeArea>();
        if (moved.Count > 0) safe.SetSiblingIndex(moved[0].GetSiblingIndex());
        foreach (var c in moved) c.SetParent(safe, false);
        return safe;
    }

    // Result screens: everything above the buttons sits in one centre-anchored "stage" laid out in fixed units
    // (content spans contentBottom..contentTop around the stage centre). Each frame the stage is shrunk only as
    // much as needed to fit between the safe top and the button block (which ends btnTop units above the safe
    // bottom), then centred in that gap — so short 16:9 phones and tablets never get stars over the title.
    public static void FitStage(RectTransform root, RectTransform stage, float contentTop, float contentBottom, float btnTop, float margin = 40f)
    {
        float h = root.rect.height; if (h <= 0 || Screen.height <= 0) return;
        float perPx = h / Screen.height;   // canvas units per screen pixel
        var sa = Area;
        float top = h / 2 - (Screen.height - sa.yMax) * perPx - margin;          // safe top, centre coords
        float bottom = -h / 2 + sa.yMin * perPx + btnTop + margin;               // top of the button block
        float span = contentTop - contentBottom, avail = Mathf.Max(1f, top - bottom);
        float s = Mathf.Min(1f, avail / span);
        stage.localScale = new Vector3(s, s, 1);
        float mid = (contentTop + contentBottom) / 2 * s;
        stage.anchoredPosition = new Vector2(0, (top + bottom) / 2 - mid);
    }

    void Awake() { rt = (RectTransform)transform; Apply(); }
    void Update() { Apply(); }

    void Apply()
    {
        var sa = Area; var scr = new Vector2Int(Screen.width, Screen.height);
        if (sa == last && scr == lastScreen) return;
        last = sa; lastScreen = scr; Version++;
        if (scr.x <= 0 || scr.y <= 0) return;
        rt.anchorMin = new Vector2(sa.xMin / scr.x, sa.yMin / scr.y);
        rt.anchorMax = new Vector2(sa.xMax / scr.x, sa.yMax / scr.y);
        rt.offsetMin = rt.offsetMax = Vector2.zero;
    }
}
