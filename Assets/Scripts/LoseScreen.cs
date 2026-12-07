using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Full-screen "out of ducks" screen, the sibling of WinScreen: a cool blue backdrop with slow rising bath
// bubbles, a drooping letter-by-letter title, the sad duck swaying with a tear, a progress bar that fills
// to how much was smashed, the tip line, and one big CONTINUE (+ducks) button with retry / map under it.
// Built only from the project's own UI kit sprites and generated textures.
public class LoseScreen
{
    public Action onContinue, onRetry, onMap;
    public bool Visible => root != null && root.gameObject.activeSelf;

    RectTransform root, titleRow, heroRt, barRt, fillRt, btnRow, bubbleRoot, stage, stageBack;
    const float StageTitleY = 800;   // title centre on the stage; the pill sits 140 below, the duck tops out at ~500
    Image pill, fillImg; RawImage hero, tear, glow; Text pillTxt, barTxt, tipTxt, contTxt;
    CanvasGroup barCg, tipCg, btnCg; Button cont, retry, map;
    readonly List<Text> letters = new List<Text>(); readonly List<float> letterX = new List<float>();
    float t, pct; int left; bool canContinue;
    class Bub { public RectTransform rt; public Image img; public float x, y, vy, sway, phase, size; }
    readonly List<Bub> bubbles = new List<Bub>();

    public void Build(Transform parent, Texture tearTex)
    {
        root = UIKit.Stretch(UIKit.Rect("LoseScreen", parent));
        var catcher = root.gameObject.AddComponent<Image>(); catcher.color = new Color(0, 0, 0, 0.01f);
        var bk = root.gameObject.AddComponent<Button>(); bk.transition = Selectable.Transition.None; bk.onClick.AddListener(() => { if (t < 1.9f) t = 1.9f; });
        var grad = UIKit.Stretch(UIKit.Rect("Gradient", root)).gameObject.AddComponent<RawImage>(); grad.texture = GradientTex(); grad.raycastTarget = false;
        stageBack = UIKit.Place(UIKit.Rect("StageBack", root), 0.5f, 0.5f, 0, 0, 1080, 1920);
        glow = UIKit.Rect("Glow", stageBack).gameObject.AddComponent<RawImage>(); glow.texture = WinScreen.GlowTex(); glow.raycastTarget = false;
        glow.color = new Color(0.6f, 0.8f, 1f, 0.28f); UIKit.Place(glow.rectTransform, 0.5f, 0.5f, 0, 260, 880, 880);

        bubbleRoot = UIKit.Stretch(UIKit.Rect("Bubbles", root));
        for (int i = 0; i < 18; i++)
        {
            var im = UIKit.Dot(bubbleRoot, new Color(0.75f, 0.9f, 1f, 0.18f), "B" + i); im.raycastTarget = false;
            var o = im.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.85f, 0.95f, 1f, 0.35f); o.effectDistance = new Vector2(2, -2);
            var b = new Bub { rt = im.rectTransform, img = im }; b.rt.anchorMin = b.rt.anchorMax = new Vector2(0.5f, 0); ResetBub(b, true); bubbles.Add(b);
        }

        // title → tip on one centre-laid stage that SafeArea.FitStage fits between the safe top and the buttons
        stage = UIKit.Place(UIKit.Rect("Stage", root), 0.5f, 0.5f, 0, 0, 1080, 1920);
        titleRow = UIKit.Rect("Title", stage); UIKit.Place(titleRow, 0.5f, 0.5f, 0, StageTitleY, 1000, 170);
        pill = UIKit.SkinPanel(stage, "pill_purple", "LevelPill"); var prt = UIKit.Place(pill.rectTransform, 0.5f, 0.5f, 0, StageTitleY - 140, 440, 84); pill.raycastTarget = false;
        pillTxt = UIKit.Outlined(UIKit.Label(prt, "", 38, Color.white), new Color(0.08f, 0.1f, 0.3f, 0.8f), 2); pillTxt.rectTransform.offsetMin = new Vector2(0, 4);

        hero = UIKit.Rect("SadDuck", stage).gameObject.AddComponent<RawImage>(); hero.raycastTarget = false;
        heroRt = UIKit.Place(hero.rectTransform, 0.5f, 0.5f, 0, 260, 460, 460);
        var hs = hero.gameObject.AddComponent<Shadow>(); hs.effectColor = new Color(0.02f, 0.05f, 0.2f, 0.35f); hs.effectDistance = new Vector2(0, -14);
        tear = UIKit.Rect("Tear", heroRt).gameObject.AddComponent<RawImage>(); tear.texture = tearTex; tear.raycastTarget = false;
        UIKit.Place(tear.rectTransform, 0.5f, 0.5f, 72, 140, 48, 72);

        // progress: how much of the tub was smashed
        barRt = UIKit.SkinPanel(stage, "bar_track", "Progress", 1.3f).rectTransform; UIKit.Place(barRt, 0.5f, 0.5f, 0, -60, 760, 92);
        barCg = barRt.gameObject.AddComponent<CanvasGroup>();
        fillImg = UIKit.Panel(UIKit.TrackInner(barRt, 1.3f), new Color(1f, 0.6f, 0.3f), "Fill"); fillRt = fillImg.rectTransform;
        fillRt.anchorMin = Vector2.zero; fillRt.anchorMax = new Vector2(0, 1); fillRt.offsetMin = fillRt.offsetMax = Vector2.zero;
        barTxt = UIKit.Outlined(UIKit.Label(barRt, "", 38, Color.white), new Color(0.08f, 0.1f, 0.3f), 2);

        var tip = UIKit.Rect("Tip", stage); UIKit.Place(tip, 0.5f, 0.5f, 0, -210, 940, 170); tipCg = tip.gameObject.AddComponent<CanvasGroup>();
        tipTxt = UIKit.Outlined(UIKit.Label(tip, "", 40, new Color(0.9f, 0.95f, 1f)), new Color(0.05f, 0.08f, 0.25f, 0.8f), 2);
        tipTxt.horizontalOverflow = HorizontalWrapMode.Wrap; tipTxt.lineSpacing = 1.05f; UIKit.Stretch(tipTxt.rectTransform);

        btnRow = UIKit.Rect("Buttons", root); UIKit.Place(btnRow, 0.5f, 0, 0, 300, 1000, 420); btnCg = btnRow.gameObject.AddComponent<CanvasGroup>();
        cont = UIKit.Btn(btnRow, "", new Color(0.3f, 0.75f, 0.4f), Color.white, 56, () => onContinue?.Invoke(), "Continue");
        UIKit.Place((RectTransform)cont.transform, 0.5f, 1, 0, -90, 720, 170); contTxt = UIKit.BtnText(cont);
        retry = UIKit.Btn(btnRow, "Chơi lại", new Color(1f, 0.78f, 0.2f), new Color(0.3f, 0.18f, 0.05f), 42, () => onRetry?.Invoke(), "Retry");
        UIKit.Place((RectTransform)retry.transform, 0.5f, 0, -185, 90, 340, 124);
        map = UIKit.Btn(btnRow, "Bản đồ", new Color(0.3f, 0.6f, 1f), Color.white, 42, () => onMap?.Invoke(), "Map");
        UIKit.Place((RectTransform)map.transform, 0.5f, 0, 185, 90, 340, 124);
        SafeArea.WrapOnly(root, "Buttons");   // buttons clear the home bar; the title stays put so it keeps its spacing to the duck
        root.gameObject.SetActive(false);
    }

    public void Show(string title, string levelLine, Color levelCol, float percent, int itemsLeft, string tip, string contLabel, bool canCont, bool showCont, Texture heroTex)
    {
        root.gameObject.SetActive(true); root.SetAsLastSibling(); t = 0;
        WinScreen.BuildLetters(titleRow, title, new Color(0.86f, 0.93f, 1f), new Color(0.1f, 0.14f, 0.4f, 0.95f), letters, letterX);
        pillTxt.text = levelLine;
        var ps = UIKit.Skin(WinScreen.PillFor(levelCol)); if (ps != null) { pill.sprite = ps; pill.color = Color.white; } else pill.color = levelCol;
        hero.texture = heroTex; hero.color = new Color(0.85f, 0.88f, 0.95f);
        pct = Mathf.Clamp01(percent); left = itemsLeft;
        var bs = UIKit.Skin("bar_track");
        if (bs != null) UIKit.SetCapsule(fillImg, pct >= 0.8f ? "green" : "orange", 92f - 20f, 1.3f);
        else fillImg.color = pct >= 0.8f ? new Color(0.3f, 0.75f, 0.4f) : new Color(1f, 0.6f, 0.3f);
        tipTxt.text = tip;
        canContinue = canCont; cont.gameObject.SetActive(showCont); SetContinue(contLabel, canCont);
        ((RectTransform)retry.transform).anchoredPosition = new Vector2(-185, showCont ? 90 : 210);
        ((RectTransform)map.transform).anchoredPosition = new Vector2(185, showCont ? 90 : 210);
        foreach (var b in bubbles) ResetBub(b, true);
        Tick(0);
    }

    // the continue button changes label (e.g. "not enough coins") without rebuilding the screen
    public void SetContinue(string label, bool enabled)
    {
        contTxt.text = label; canContinue = enabled;
        UIKit.SkinButton(cont.GetComponent<Image>(), enabled ? new Color(0.3f, 0.75f, 0.4f) : new Color(0.72f, 0.75f, 0.8f));
    }
    public void Nudge() { t = Mathf.Max(t, 1.9f); shake = 0.35f; }
    float shake;

    public void Hide() { if (root != null) root.gameObject.SetActive(false); }

    public void Tick(float dt)
    {
        if (!Visible) return;
        t += dt; shake = Mathf.Max(0, shake - dt);
        SafeArea.FitStage(root, stage, StageTitleY + 85, -300, 510); SafeArea.FitStage(root, stageBack, StageTitleY + 85, -300, 510);
        glow.color = new Color(0.6f, 0.8f, 1f, 0.22f + 0.06f * Mathf.Sin(t * 1.6f));
        // title: letters drop in, then droop and wobble a little (sad, not bouncy)
        for (int i = 0; i < letters.Count; i++)
        {
            float lt = t - 0.1f - i * 0.06f, k = Mathf.Clamp01(lt / 0.35f);
            var rt = letters[i].rectTransform;
            rt.localScale = Vector3.one * (lt <= 0 ? 0 : WinScreen.BackOut(k));
            float droop = lt > 0.35f ? -6f - Mathf.Abs(Mathf.Sin(t * 1.3f - i * 0.4f)) * 8f : 0;
            rt.anchoredPosition = new Vector2(letterX[i], (1 - k) * 110f + droop);
            rt.localEulerAngles = new Vector3(0, 0, lt > 0.35f ? Mathf.Sin(t * 1.3f - i * 0.7f) * 4f : (1 - k) * -16f);
        }
        float pk = Mathf.Clamp01((t - 0.55f) / 0.3f); pill.rectTransform.localScale = new Vector3(WinScreen.BackOut(pk), WinScreen.BackOut(pk), 1);
        // sad duck: sinks in, sways, a tear rolls down every couple of seconds
        float hk = Mathf.Clamp01((t - 0.3f) / 0.45f);
        heroRt.localScale = Vector3.one * WinScreen.BackOut(hk);
        heroRt.anchoredPosition = new Vector2(0, 260 - 10f * Mathf.Clamp01(t) + Mathf.Sin(t * 1.6f) * 6f);
        heroRt.localEulerAngles = new Vector3(0, 0, Mathf.Sin(t * 2.1f) * 8f * Mathf.Clamp01(t * 1.2f));
        bool cry = t > 0.9f; if (tear.gameObject.activeSelf != cry) tear.gameObject.SetActive(cry);
        if (cry)
        {
            float c = (t - 0.9f) % 2.2f, grow = Mathf.Clamp01(c / 0.35f), fall = Mathf.Clamp01((c - 0.35f) / 0.9f);
            tear.rectTransform.anchoredPosition = new Vector2(72 + fall * 12f, 140 - fall * fall * 150f);
            tear.rectTransform.localScale = Vector3.one * (0.4f + 0.6f * grow);
            tear.color = new Color(0.55f, 0.82f, 1f, (1f - fall) * 0.95f);
        }
        // progress bar fills up to how much was smashed
        float bk = Mathf.Clamp01((t - 0.9f) / 0.3f); barCg.alpha = bk; barRt.localScale = Vector3.one * WinScreen.BackOut(bk);
        float fill = pct * Mathf.SmoothStep(0, 1, Mathf.Clamp01((t - 1.05f) / 0.8f));
        fillRt.anchorMax = new Vector2(Mathf.Max(0.04f, fill), 1);
        barTxt.text = "Đã phá " + Mathf.RoundToInt(fill * 100) + "% · còn " + left + " món";
        tipCg.alpha = Mathf.Clamp01((t - 1.5f) / 0.35f);
        float ck = Mathf.Clamp01((t - 1.7f) / 0.4f); btnCg.alpha = ck; btnCg.interactable = btnCg.blocksRaycasts = ck > 0.5f;
        btnRow.anchoredPosition = new Vector2(Mathf.Sin(shake * 60f) * 18f * shake, 300 - (1 - WinScreen.BackOut(ck)) * 260f);
        if (t > 2.3f && canContinue && !Input.GetMouseButton(0)) cont.transform.localScale = Vector3.one * (1f + 0.05f * Mathf.Sin((t - 2.3f) * 4.2f));
        else cont.transform.localScale = Vector3.one;
        foreach (var b in bubbles)
        {
            b.y += b.vy * dt; b.phase += dt;
            b.rt.anchoredPosition = new Vector2(b.x + Mathf.Sin(b.phase * 1.3f) * b.sway, b.y);
            b.rt.localScale = Vector3.one * (1f + 0.05f * Mathf.Sin(b.phase * 3f));
            if (b.y > 2600) ResetBub(b, false);
        }
    }

    void ResetBub(Bub b, bool anywhere)
    {
        b.size = UnityEngine.Random.Range(30f, 110f); b.rt.sizeDelta = new Vector2(b.size, b.size);
        b.x = UnityEngine.Random.Range(-520f, 520f); b.y = anywhere ? UnityEngine.Random.Range(-100f, 2400f) : -80f;
        b.vy = UnityEngine.Random.Range(40f, 110f); b.sway = UnityEngine.Random.Range(10f, 35f); b.phase = UnityEngine.Random.value * 6.28f;
    }

    static Texture2D gradTex;
    static Texture2D GradientTex()
    {   // dusk blue at the top to deep navy at the bottom: calm, not alarming
        if (gradTex != null) return gradTex;
        gradTex = new Texture2D(1, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var top = new Color(0.27f, 0.38f, 0.66f, 1f); var mid = new Color(0.16f, 0.24f, 0.5f, 1f); var bot = new Color(0.06f, 0.09f, 0.26f, 1f);
        for (int y = 0; y < 128; y++) { float f = y / 127f; gradTex.SetPixel(0, y, f > 0.5f ? Color.Lerp(mid, top, (f - 0.5f) * 2) : Color.Lerp(bot, mid, f * 2)); }
        gradTex.Apply(); return gradTex;
    }
}
