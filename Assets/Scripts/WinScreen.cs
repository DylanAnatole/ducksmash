using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Full-screen level-complete screen (replaces the old win card for campaign levels):
// a deep backdrop with a turning sunburst and falling confetti, a bouncing letter-by-letter title,
// three big stars in an arc over a hopping hero duck, the result line, a coin board that counts up,
// and one big CONTINUE button with retry / map under it. Tap anywhere early to skip the intro.
// Built only from the project's own UI kit sprites and generated textures.
public class WinScreen
{
    public Action onNext, onRetry, onMap;
    public bool Visible => root != null && root.gameObject.activeSelf;

    RectTransform root, titleRow, heroRt, burstRt, sparkRoot, confRoot, stage, stageBack;
    Image backdrop, pill; RawImage hero, burst, glow; Text pillTxt, infoTxt, extraTxt, rewardTxt;
    RectTransform boardRt, btnRow; Button next, retry, map; CanvasGroup infoCg, boardCg, btnCg;
    readonly List<Text> letters = new List<Text>(); readonly List<float> letterX = new List<float>();
    readonly Image[] stars = new Image[3]; int starCount, reward; float t; readonly bool[] starFx = new bool[3];
    int lastCoinTick = -1;
    class Spark { public RectTransform rt; public Image img; public Vector2 v; public float life, max, spin; }
    readonly List<Spark> sparks = new List<Spark>();
    class Conf { public RectTransform rt; public Image img; public float x, y, vy, sway, phase, spin; }
    readonly List<Conf> confetti = new List<Conf>();

    static readonly Vector2[] StarPos = { new Vector2(-260, 490), new Vector2(0, 560), new Vector2(260, 490) };   // clear of the duck below, even mid-hop
    const float StageTitleY = 900;   // title centre on the stage; the level pill sits 140 below (bottom 718), stars top out at ~685 (~720 mid-slam)
    static readonly float[] StarSize = { 200, 250, 200 };
    static readonly float[] StarRot = { 16, 0, -16 };
    static readonly Color[] ConfCols = {
        new Color(1f, 0.82f, 0.25f), new Color(0.35f, 0.85f, 0.45f), new Color(0.35f, 0.7f, 1f),
        new Color(1f, 0.45f, 0.55f), new Color(0.75f, 0.5f, 1f), new Color(1f, 0.6f, 0.25f) };

    public void Build(Transform parent, Texture sunTex)
    {
        root = UIKit.Stretch(UIKit.Rect("WinScreen", parent));
        backdrop = root.gameObject.AddComponent<Image>(); backdrop.color = Color.white;
        var grad = UIKit.Stretch(UIKit.Rect("Gradient", root)).gameObject.AddComponent<RawImage>(); grad.texture = GradientTex(); grad.raycastTarget = false;
        backdrop.color = new Color(0, 0, 0, 0.01f);   // the gradient does the colour; this only catches taps
        var bk = root.gameObject.AddComponent<Button>(); bk.transition = Selectable.Transition.None; bk.onClick.AddListener(() => { if (t < 2.6f) t = 2.6f; });

        // light: a slow sunburst and a soft glow behind the hero (on a back stage that fits like the front one)
        stageBack = UIKit.Place(UIKit.Rect("StageBack", root), 0.5f, 0.5f, 0, 0, 1080, 1920);
        burst = UIKit.Rect("Sunburst", stageBack).gameObject.AddComponent<RawImage>(); burst.texture = sunTex; burst.raycastTarget = false;
        burst.color = new Color(1f, 0.86f, 0.4f, 0.34f); burstRt = UIKit.Place(burst.rectTransform, 0.5f, 0.5f, 0, 300, 1500, 1500);
        glow = UIKit.Rect("Glow", stageBack).gameObject.AddComponent<RawImage>(); glow.texture = GlowTex(); glow.raycastTarget = false;
        glow.color = new Color(1f, 0.9f, 0.55f, 0.55f); UIKit.Place(glow.rectTransform, 0.5f, 0.5f, 0, 280, 820, 820);

        confRoot = UIKit.Stretch(UIKit.Rect("Confetti", root));
        for (int i = 0; i < 46; i++)
        {
            var im = UIKit.Panel(confRoot, ConfCols[i % ConfCols.Length], "C" + i, i % 3 == 0); im.raycastTarget = false;
            var c = new Conf { rt = im.rectTransform, img = im }; c.rt.anchorMin = c.rt.anchorMax = new Vector2(0.5f, 1); c.rt.sizeDelta = i % 3 == 0 ? new Vector2(22, 22) : new Vector2(16, 30);
            ResetConf(c, true); confetti.Add(c);
        }

        // everything between the top and the buttons lives on one stage, laid out around its centre, that
        // SafeArea.FitStage shrinks/centres per screen: the title can no longer slide down onto the stars
        stage = UIKit.Place(UIKit.Rect("Stage", root), 0.5f, 0.5f, 0, 0, 1080, 1920);
        // title: one Text per letter so each can bounce in and then ride a wave
        titleRow = UIKit.Rect("Title", stage); UIKit.Place(titleRow, 0.5f, 0.5f, 0, StageTitleY, 1000, 170);
        pill = UIKit.SkinPanel(stage, "pill_purple", "LevelPill"); var prt = UIKit.Place(pill.rectTransform, 0.5f, 0.5f, 0, StageTitleY - 140, 440, 84); pill.raycastTarget = false;
        pillTxt = UIKit.Outlined(UIKit.Label(prt, "", 38, Color.white), new Color(0.2f, 0.08f, 0.4f, 0.8f), 2); pillTxt.rectTransform.offsetMin = new Vector2(0, 4);

        // hero duck + stars in an arc above it
        hero = UIKit.Rect("Hero", stage).gameObject.AddComponent<RawImage>(); hero.raycastTarget = false;
        heroRt = UIKit.Place(hero.rectTransform, 0.5f, 0.5f, 0, 75, 360, 360);
        var hs = hero.gameObject.AddComponent<Shadow>(); hs.effectColor = new Color(0.05f, 0.02f, 0.2f, 0.35f); hs.effectDistance = new Vector2(0, -14);
        for (int i = 0; i < 3; i++)
        {
            var srt = UIKit.Rect("Star" + i, stage); UIKit.Place(srt, 0.5f, 0.5f, StarPos[i].x, StarPos[i].y, StarSize[i], StarSize[i]);
            stars[i] = srt.gameObject.AddComponent<Image>(); stars[i].sprite = UIKit.Star; stars[i].preserveAspect = true; stars[i].raycastTarget = false;
            srt.localEulerAngles = new Vector3(0, 0, StarRot[i]);
        }
        sparkRoot = UIKit.Stretch(UIKit.Rect("Sparks", stage));

        // result line + extras
        var info = UIKit.Rect("Info", stage); UIKit.Place(info, 0.5f, 0.5f, 0, -205, 980, 150); infoCg = info.gameObject.AddComponent<CanvasGroup>();
        infoTxt = UIKit.Outlined(UIKit.Label(info, "", 50, Color.white), new Color(0.1f, 0.05f, 0.3f, 0.85f), 3); UIKit.Place(infoTxt.rectTransform, 0.5f, 1, 0, -32, 980, 64);
        extraTxt = UIKit.Outlined(UIKit.Label(info, "", 36, new Color(1f, 0.86f, 0.4f)), new Color(0.1f, 0.05f, 0.3f, 0.8f), 2); UIKit.Place(extraTxt.rectTransform, 0.5f, 1, 0, -104, 980, 80);
        extraTxt.horizontalOverflow = HorizontalWrapMode.Wrap;

        // coin board
        var board = UIKit.SkinPanel(stage, "pill_cream", "Reward"); boardRt = UIKit.Place(board.rectTransform, 0.5f, 0.5f, 0, -370, 520, 130); board.raycastTarget = false;
        boardCg = board.gameObject.AddComponent<CanvasGroup>();
        var coin = UIKit.Rect("Coin", boardRt).gameObject.AddComponent<Image>(); coin.sprite = UIKit.Skin("coins_pile") ?? UIKit.Skin("coin"); coin.preserveAspect = true; coin.raycastTarget = false;
        UIKit.Place(coin.rectTransform, 0, 0.5f, 92, 4, 130, 130);
        rewardTxt = UIKit.Label(boardRt, "", 70, new Color(0.78f, 0.45f, 0.02f)); UIKit.Place(rewardTxt.rectTransform, 0.5f, 0.5f, 50, 0, 340, 120);

        // buttons
        btnRow = UIKit.Rect("Buttons", root); UIKit.Place(btnRow, 0.5f, 0, 0, 300, 1000, 420); btnCg = btnRow.gameObject.AddComponent<CanvasGroup>();
        next = UIKit.Btn(btnRow, "TIẾP TỤC", new Color(0.3f, 0.75f, 0.4f), Color.white, 60, () => onNext?.Invoke(), "Next");
        UIKit.Place((RectTransform)next.transform, 0.5f, 1, 0, -90, 720, 170);
        retry = UIKit.Btn(btnRow, "Chơi lại", new Color(1f, 0.78f, 0.2f), new Color(0.3f, 0.18f, 0.05f), 42, () => onRetry?.Invoke(), "Retry");
        UIKit.Place((RectTransform)retry.transform, 0.5f, 0, -185, 90, 340, 124);
        map = UIKit.Btn(btnRow, "Bản đồ", new Color(0.3f, 0.6f, 1f), Color.white, 42, () => onMap?.Invoke(), "Map");
        UIKit.Place((RectTransform)map.transform, 0.5f, 0, 185, 90, 340, 124);
        SafeArea.WrapOnly(root, "Buttons");   // buttons clear the home bar; the title stays put so it keeps its spacing to the stars

        root.gameObject.SetActive(false);
    }

    public void Show(string title, string levelLine, Color levelCol, int starsWon, string info, string extra, int coins, string nextLabel, Texture heroTex)
    {
        root.gameObject.SetActive(true); root.SetAsLastSibling(); t = 0; lastCoinTick = -1;
        starCount = starsWon; reward = coins; for (int i = 0; i < 3; i++) starFx[i] = false;
        BuildLetters(titleRow, title, new Color(1f, 0.93f, 0.45f), new Color(0.55f, 0.2f, 0.02f, 0.95f), letters, letterX);
        pillTxt.text = levelLine;
        var ps = UIKit.Skin(PillFor(levelCol)); if (ps != null) { pill.sprite = ps; pill.color = Color.white; } else pill.color = levelCol;   // pill in the level's difficulty colour
        hero.texture = heroTex;
        for (int i = 0; i < 3; i++) UIKit.SetStar(stars[i], i < starsWon, new Color(1f, 0.85f, 0.2f), new Color(0.5f, 0.5f, 0.65f), 0.55f);
        // 2026-12-09 feedback: no stars anywhere - a level is passed or not (no star row, no star bursts / star sounds)
        starCount = 0; for (int i = 0; i < 3; i++) stars[i].gameObject.SetActive(false);
        infoTxt.text = info; extraTxt.text = extra;
        rewardTxt.text = "+0"; UIKit.BtnText(next).text = nextLabel;
        bool toMap = nextLabel.StartsWith("VỀ BẢN ĐỒ");   // last level: the big button already goes to the map
        map.gameObject.SetActive(!toMap);
        ((RectTransform)retry.transform).anchoredPosition = new Vector2(toMap ? 0 : -185, 90);
        foreach (var s in sparks) UnityEngine.Object.Destroy(s.rt.gameObject);
        sparks.Clear();
        foreach (var c in confetti) ResetConf(c, true);
        Tick(0);
    }

    public void Hide() { if (root != null) root.gameObject.SetActive(false); }

    public void Tick(float dt)
    {
        if (!Visible) return;
        t += dt;
        SafeArea.FitStage(root, stage, StageTitleY + 85, -440, 510); SafeArea.FitStage(root, stageBack, StageTitleY + 85, -440, 510);
        // backdrop + light
        burstRt.localEulerAngles = new Vector3(0, 0, -t * 14f);
        burstRt.localScale = Vector3.one * BackOut(Mathf.Clamp01(t / 0.6f));
        glow.color = new Color(1f, 0.9f, 0.55f, 0.45f + 0.12f * Mathf.Sin(t * 2.4f));
        // title letters: drop in one by one, then a gentle wave
        for (int i = 0; i < letters.Count; i++)
        {
            float lt = t - 0.1f - i * 0.055f, k = Mathf.Clamp01(lt / 0.32f);
            var rt = letters[i].rectTransform;
            rt.localScale = Vector3.one * (lt <= 0 ? 0 : BackOut(k));
            float wave = lt > 0.32f ? Mathf.Sin(t * 3.2f - i * 0.55f) * 9f : 0;
            rt.anchoredPosition = new Vector2(letterX[i], (1 - k) * 90f + wave);
            rt.localEulerAngles = new Vector3(0, 0, lt > 0.32f ? Mathf.Sin(t * 3.2f - i * 0.55f + 1f) * 3f : (1 - k) * 18f);
        }
        float pk = Mathf.Clamp01((t - 0.55f) / 0.3f);
        pill.rectTransform.localScale = new Vector3(BackOut(pk), BackOut(pk), 1);
        // hero: pops in, then hops with squash & stretch
        float hk = Mathf.Clamp01((t - 0.3f) / 0.4f);
        float hop = t > 0.7f ? Mathf.Abs(Mathf.Sin((t - 0.7f) * 3.4f)) : 0;
        float squash = t > 0.7f ? 1f + 0.06f * Mathf.Cos((t - 0.7f) * 6.8f) : 1f;
        heroRt.anchoredPosition = new Vector2(0, 75 + hop * 40f);
        heroRt.localScale = new Vector3(BackOut(hk) * (2f - squash), BackOut(hk) * squash, 1);
        heroRt.localEulerAngles = new Vector3(0, 0, Mathf.Sin(t * 1.7f) * 4f);
        // stars: slam in one by one with a spark burst (won ones only get the burst)
        for (int i = 0; i < 3; i++)
        {
            float st = t - 0.9f - i * 0.32f;
            float sc = st <= 0 ? 0 : st < 0.16f ? Mathf.Lerp(0, 1.3f, st / 0.16f) : Mathf.Lerp(1.3f, 1f, Mathf.Clamp01((st - 0.16f) / 0.16f));
            var srt = stars[i].rectTransform; srt.localScale = Vector3.one * sc;
            srt.localEulerAngles = new Vector3(0, 0, StarRot[i] + (st > 0 && st < 0.32f ? (1 - st / 0.32f) * 50f : Mathf.Sin(t * 2f + i) * 2f));
            if (st >= 0.12f && !starFx[i])
            {
                starFx[i] = true;
                if (i < starCount) { Burst(StarPos[i], 14, new Color(1f, 0.9f, 0.35f)); Sfx.Play("star", 0.9f, 1f + i * 0.15f); Sfx.Buzz(15); }
                else Sfx.Play("click", 0.4f, 0.8f);
            }
        }
        // text + coins + buttons
        infoCg.alpha = Mathf.Clamp01((t - 1.75f) / 0.3f);
        infoCg.transform.localScale = Vector3.one * (0.9f + 0.1f * infoCg.alpha);
        float bk = Mathf.Clamp01((t - 1.95f) / 0.35f); boardCg.alpha = bk;
        float land = t > 3.0f && reward > 0 ? 0.12f * Mathf.Clamp01(1 - (t - 3.0f) / 0.25f) : 0;   // little thump when the count lands
        boardRt.localScale = Vector3.one * BackOut(bk) * (1 + land);
        int shown = Mathf.RoundToInt(Mathf.Lerp(0, reward, Mathf.Clamp01((t - 2.1f) / 0.9f)));
        rewardTxt.text = "+" + shown;
        int tick = shown / Mathf.Max(1, reward / 8);
        if (t > 2.1f && shown < reward && tick != lastCoinTick) { lastCoinTick = tick; Sfx.Play("coin", 0.25f, 1.1f + 0.3f * shown / Mathf.Max(1f, reward)); }
        float ck = Mathf.Clamp01((t - 2.2f) / 0.4f); btnCg.alpha = ck; btnCg.interactable = btnCg.blocksRaycasts = ck > 0.5f;
        btnRow.anchoredPosition = new Vector2(0, 300 - (1 - BackOut(ck)) * 260f);
        if (t > 2.8f && !Input.GetMouseButton(0)) next.transform.localScale = Vector3.one * (1f + 0.045f * Mathf.Sin((t - 2.8f) * 4.2f));
        // confetti rain + sparks
        foreach (var c in confetti)
        {
            c.y -= c.vy * dt; c.phase += dt * 2.2f;
            c.rt.anchoredPosition = new Vector2(c.x + Mathf.Sin(c.phase) * c.sway, c.y);
            c.rt.localEulerAngles = new Vector3(0, 0, c.phase * c.spin);
            c.rt.localScale = new Vector3(Mathf.Cos(c.phase * 1.7f), 1, 1);   // flutter
            if (c.y < -2600) ResetConf(c, false);
        }
        for (int i = sparks.Count - 1; i >= 0; i--)
        {
            var s = sparks[i]; s.life += dt; float f = s.life / s.max;
            s.v *= 1f - 2.5f * dt; s.rt.anchoredPosition += s.v * dt; s.rt.localEulerAngles += new Vector3(0, 0, s.spin * dt);
            s.rt.localScale = Vector3.one * (1f - f); var col = s.img.color; col.a = 1f - f; s.img.color = col;
            if (f >= 1) { UnityEngine.Object.Destroy(s.rt.gameObject); sparks.RemoveAt(i); }
        }
    }

    void Burst(Vector2 at, int n, Color c)
    {
        for (int k = 0; k < n; k++)
        {
            var im = UIKit.Rect("Spark", sparkRoot).gameObject.AddComponent<Image>(); im.sprite = UIKit.Circle; im.color = Color.white; im.raycastTarget = false;   // round sparks, no stars
            var rt = UIKit.Place(im.rectTransform, 0.5f, 0.5f, at.x, at.y, 46, 46);
            float a = (k / (float)n) * Mathf.PI * 2 + UnityEngine.Random.value * 0.3f, sp = UnityEngine.Random.Range(500f, 900f);
            sparks.Add(new Spark { rt = rt, img = im, v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * sp, max = UnityEngine.Random.Range(0.45f, 0.7f), spin = UnityEngine.Random.Range(-400f, 400f) });
        }
    }

    void ResetConf(Conf c, bool anywhere)
    {
        c.x = UnityEngine.Random.Range(-540f, 540f); c.y = anywhere ? UnityEngine.Random.Range(-2400f, 0f) - 60f : -40f - UnityEngine.Random.Range(0f, 200f);
        if (!anywhere) c.y = UnityEngine.Random.Range(-10f, 80f);
        c.vy = UnityEngine.Random.Range(220f, 420f); c.sway = UnityEngine.Random.Range(20f, 60f); c.phase = UnityEngine.Random.value * 6.28f; c.spin = UnityEngine.Random.Range(40f, 140f) * (UnityEngine.Random.value < 0.5f ? -1 : 1);
    }

    public static string PillFor(Color c)
    {
        Color.RGBToHSV(c, out float h, out float s, out _); h *= 360f;
        if (h < 18 || h >= 330) return "pill_red";
        if (h < 165) return "pill_green";
        if (h < 245) return "pill_blue";
        return "pill_purple";
    }


    // one Text per letter, centred as a word; shared with LoseScreen
    public static void BuildLetters(RectTransform row, string title, Color fill, Color outline, List<Text> letters, List<float> letterX)
    {
        foreach (var l in letters) UnityEngine.Object.Destroy(l.gameObject);
        letters.Clear(); letterX.Clear();
        var font = UIKit.Font; const int size = 124; font.RequestCharactersInTexture(title, size, FontStyle.Bold);
        float total = 0; var adv = new List<float>();
        foreach (char ch in title) { float a = font.GetCharacterInfo(ch, out var ci, size, FontStyle.Bold) ? ci.advance : size * 0.55f; if (ch == ' ') a = size * 0.3f; adv.Add(a); total += a; }
        float scale = total > 980 ? 980 / total : 1f, x = -total * scale / 2;
        for (int i = 0; i < title.Length; i++)
        {
            float w = adv[i] * scale; float cx = x + w / 2; x += w;
            if (title[i] == ' ') continue;
            var lt = UIKit.Outlined(UIKit.Label(row, title[i].ToString(), Mathf.RoundToInt(size * scale), fill), outline, 5);
            var sh = lt.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.2f, 0.05f, 0.25f, 0.55f); sh.effectDistance = new Vector2(0, -9);
            UIKit.Place(lt.rectTransform, 0.5f, 0.5f, cx, 0, w + 40, 170); lt.horizontalOverflow = HorizontalWrapMode.Overflow;
            letters.Add(lt); letterX.Add(cx);
        }
    }

    public static float BackOut(float x) { if (x <= 0) return 0; if (x >= 1) return 1; const float c1 = 1.70158f, c3 = c1 + 1; return 1 + c3 * Mathf.Pow(x - 1, 3) + c1 * Mathf.Pow(x - 1, 2); }

    static Texture2D gradTex, glowTex;
    static Texture2D GradientTex()
    {   // deep violet at the top to night blue at the bottom
        if (gradTex != null) return gradTex;
        gradTex = new Texture2D(1, 128, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var top = new Color(0.38f, 0.22f, 0.64f, 1f); var mid = new Color(0.22f, 0.17f, 0.48f, 1f); var bot = new Color(0.08f, 0.1f, 0.28f, 1f);
        for (int y = 0; y < 128; y++) { float f = y / 127f; gradTex.SetPixel(0, y, f > 0.5f ? Color.Lerp(mid, top, (f - 0.5f) * 2) : Color.Lerp(bot, mid, f * 2)); }
        gradTex.Apply(); return gradTex;
    }
    public static Texture2D GlowTex()
    {
        if (glowTex != null) return glowTex;
        const int n = 128; glowTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        { float d = Vector2.Distance(new Vector2(x, y), new Vector2(n / 2f, n / 2f)) / (n / 2f); float a = Mathf.Clamp01(1 - d); glowTex.SetPixel(x, y, new Color(1, 1, 1, a * a)); }
        glowTex.Apply(); return glowTex;
    }
}
