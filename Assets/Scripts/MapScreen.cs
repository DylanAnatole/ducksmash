using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Level map: 25 nodes on a winding path (1-5 onboarding, 6-25 gameplay, bosses at 10/15/20/25).
public class MapScreen : MonoBehaviour
{
    RectTransform root, content; ScrollRect scroll;
    Text coinsTxt, starsTxt, boostTxt;
    readonly List<(Image img, Text num, Text stars, Text tag, int n)> nodes = new List<(Image, Text, Text, Text, int)>();
    const float NodeGap = 230, Bottom = 260;
    readonly Dictionary<int, Image[]> nodeStars = new Dictionary<int, Image[]>();

    static readonly Color Bg = new Color(0.88f, 0.93f, 0.98f), Purple = new Color(0.27f, 0.56f, 0.93f), PurpleDark = new Color(0.2f, 0.42f, 0.78f),
        Ink = new Color(0.15f, 0.2f, 0.32f), Yellow = new Color(1f, 0.8f, 0.2f), Teal = new Color(0.25f, 0.78f, 0.75f),
        Red = new Color(1f, 0.38f, 0.3f), Green = new Color(0.37f, 0.83f, 0.37f), Locked = new Color(0.8f, 0.84f, 0.9f);

    public void Build(Transform canvas)
    {
        root = UIKit.Stretch(UIKit.Rect("MapScreen", canvas));
        var bg = root.gameObject.AddComponent<RawImage>();
        bg.texture = Art.TileTex(new Color(0.13f, 0.16f, 0.3f), new Color(0.08f, 0.1f, 0.2f)); bg.uvRect = new Rect(0, 0, 2, 3.6f);   // night navy tiles (same as the game floor)
        var bgArt = Resources.Load<Texture2D>("Art/map_bg");
        if (bgArt != null)
        {   // drawn bathroom backdrop (Gemini), cropped to fill any screen shape
            var ba = UIKit.Rect("BgArt", root).gameObject.AddComponent<RawImage>(); ba.texture = bgArt; ba.raycastTarget = false;
            ba.color = new Color(0.36f, 0.43f, 0.68f);   // 2026-12-08 brighter (was 0.24,0.29,0.5: murky); still dimmed to a night bathroom: the level nodes and the path pop on it
            ba.rectTransform.anchorMin = ba.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
            var fit = ba.gameObject.AddComponent<AspectRatioFitter>(); fit.aspectMode = AspectRatioFitter.AspectMode.EnvelopeParent; fit.aspectRatio = (float)bgArt.width / bgArt.height;
        }

        // soap bubbles drifting up behind the path
        var bub = UIKit.Stretch(UIKit.Rect("Bubbles", root)); bub.gameObject.AddComponent<Canvas>();
        for (int i = 0; i < 6; i++)
        {
            var b = UIKit.Dot(bub, new Color(1f, 1f, 1f, 0.32f), "Bubble"); b.raycastTarget = false;
            var o = b.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.75f, 0.9f, 1f, 0.6f); o.effectDistance = new Vector2(2, -2);
            var rt = b.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0); float sz = Random.Range(18f, 58f); rt.sizeDelta = new Vector2(sz, sz);
            rt.anchoredPosition = new Vector2(Random.Range(-520f, 520f), Random.Range(0f, 1900f));
            bubbles.Add((rt, Random.Range(30f, 75f), Random.Range(0f, 6.28f)));
        }
        // scroll view
        var view = UIKit.Stretch(UIKit.Rect("Scroll", root), 0, 230, 0, 250);
        scroll = view.gameObject.AddComponent<ScrollRect>();
        view.gameObject.AddComponent<RectMask2D>();
        var hit = view.gameObject.AddComponent<Image>(); hit.color = new Color(0, 0, 0, 0);
        content = UIKit.Rect("Content", view);
        content.anchorMin = new Vector2(0, 0); content.anchorMax = new Vector2(1, 0); content.pivot = new Vector2(0.5f, 0);
        float height = NodePos(LevelLibrary.Count).y + 470;   // just past the finish banner: no empty sky above the last level
        content.sizeDelta = new Vector2(0, height); content.anchoredPosition = Vector2.zero;
        scroll.content = content; scroll.horizontal = false; scroll.vertical = true; scroll.movementType = ScrollRect.MovementType.Clamped;
        scroll.viewport = view; scroll.scrollSensitivity = 40;

        // path segments
        for (int n = 1; n < LevelLibrary.Count; n++)
        {
            Vector2 a = NodePos(n), b = NodePos(n + 1);
            // a trail of round stepping dots (gold once the level is cleared, white ahead)
            var dots = new List<Image>();
            float len = Vector2.Distance(a, b); int cnt = Mathf.Max(2, Mathf.RoundToInt(len / 46f));
            for (int k = 1; k < cnt; k++)
            {
                var d = UIKit.Dot(content, Color.white, "PathDot"); d.raycastTarget = false;
                var rt = d.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0); rt.pivot = new Vector2(0.5f, 0.5f);
                rt.anchoredPosition = Vector2.Lerp(a, b, k / (float)cnt); rt.sizeDelta = new Vector2(32, 32);
                var pdSh = d.gameObject.AddComponent<Shadow>(); pdSh.effectColor = new Color(0.2f, 0.25f, 0.5f, 0.22f); pdSh.effectDistance = new Vector2(0, -4);
                dots.Add(d);
            }
            pathDots[n] = dots;
        }
        // section banners
        Banner("HƯỚNG DẪN  ·  MÀN 1–5", 220, NodePos(1).y - 20, Teal);
        Banner("THỬ THÁCH  ·  MÀN 6–" + LevelLibrary.Count, -230, NodePos(6).y - 90, PurpleDark);
        endBanner = Banner("ĐÍCH: MÀN " + LevelLibrary.Count + " · CỰC KHÓ", 0, NodePos(LevelLibrary.Count).y + 340, new Color(1f, 0.55f, 0.3f));   // end of the road

        for (int n = 1; n <= LevelLibrary.Count; n++)
        {
            int lvl = n, tier = LevelLibrary.Tier(n); bool boss = tier >= 2;
            float size = tier == 3 ? 200 : tier == 2 ? 175 : 150;   // harder = bigger node
            var img = UIKit.Dot(content, Color.white, "Node" + n); img.preserveAspect = true;
            var rt = img.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0); rt.sizeDelta = new Vector2(size, size); rt.anchoredPosition = NodePos(n);
            var sh = img.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.1f, 0.2f, 0.4f, 0.22f); sh.effectDistance = new Vector2(0, -8);
            var btn = img.gameObject.AddComponent<Button>(); img.gameObject.AddComponent<BtnPress>(); btn.onClick.AddListener(() => { if (lvl <= SaveData.MaxLevel) { Sfx.Play("click"); App.StartLevel(lvl); } else LockedTap(lvl, rt); });
            var inner = UIKit.Dot(img.transform, Color.white, "Inner"); UIKit.Stretch(inner.rectTransform, 12, 12, 12, 12); inner.raycastTarget = false; inner.preserveAspect = true;
            if (UIKit.Skin("node_grey") != null) { img.color = new Color(1, 1, 1, 0); UIKit.Stretch(inner.rectTransform, 0, 0, 0, 0); }   // the kit node art has its own rim
            if (UIKit.Skin("node_grey") == null)
            {   // glossy cap: the node reads as a shiny round candy instead of a flat disc
                var gl = UIKit.Dot(inner.transform, new Color(1f, 1f, 1f, 0.18f), "Gloss"); gl.raycastTarget = false;
                var grt = gl.rectTransform; grt.anchorMin = new Vector2(0.17f, 0.52f); grt.anchorMax = new Vector2(0.83f, 0.92f); grt.offsetMin = grt.offsetMax = Vector2.zero;
                var sp = UIKit.Dot(inner.transform, new Color(1f, 1f, 1f, 0.55f), "Shine"); sp.raycastTarget = false;
                var srt = sp.rectTransform; srt.anchorMin = srt.anchorMax = new Vector2(0.3f, 0.76f); srt.sizeDelta = new Vector2(size * 0.13f, size * 0.09f); srt.localEulerAngles = new Vector3(0, 0, 35);
            }
            var num = UIKit.Outlined(UIKit.Label(img.transform, n.ToString(), boss ? 64 : 58, Color.white), Ink, 3);
            var lockTex = Resources.Load<Texture2D>("Art/icon_lock");
            if (lockTex != null)
            {   // small padlock sticker on the node's lower left (the album sticker sits on the right) while the level is locked (Refresh toggles it)
                var lk = UIKit.Rect("Lock", img.transform).gameObject.AddComponent<RawImage>(); lk.texture = lockTex; lk.raycastTarget = false;
                lk.rectTransform.anchorMin = lk.rectTransform.anchorMax = new Vector2(0.14f, 0.24f); lk.rectTransform.sizeDelta = new Vector2(58, 58);
                nodeLocks[n] = lk.gameObject;
            }
            // every level after the tutorial shows its difficulty tier; tutorial levels show what they teach
            var tag = UIKit.Label(img.transform, n > LevelLibrary.Onboarding ? LevelLibrary.TierName(tier).ToUpper() : LevelLibrary.NewSpecialAt(n) != null ? "VỊT MỚI" : "HƯỚNG DẪN", 32, Color.white); tag.fontSize = 32; tag.rectTransform.offsetMin = new Vector2(0, -size * 0.62f); tag.rectTransform.offsetMax = new Vector2(0, -size * 0.38f);   // pill sits on the node rim (no clash with the next node)
            if (tag.text.Length > 0)
            {   // pill behind the tag text
                var pill = UIKit.Panel(img.transform, n > LevelLibrary.Onboarding ? LevelLibrary.TierColor(tier) : Ink, "TagPill"); pill.raycastTarget = false;
                string ps = n <= LevelLibrary.Onboarding ? "pill_green" : tier == 0 ? "pill_green" : tier == 1 ? "pill_blue" : tier == 2 ? "pill_red" : "pill_purple";
                if (UIKit.Skin(ps) != null) { pill.sprite = UIKit.Skin(ps); pill.type = Image.Type.Sliced; pill.color = Color.white; pill.pixelsPerUnitMultiplier = 2.2f; }
                UIKit.Outlined(tag, new Color(0.1f, 0.1f, 0.3f, 0.6f), 2);
                var prt = pill.rectTransform; prt.anchorMin = prt.anchorMax = new Vector2(0.5f, 0.5f); prt.sizeDelta = new Vector2(tag.text.Length * 18 + 48, 50); prt.anchoredPosition = new Vector2(0, -size * 0.5f);
                tag.transform.SetAsLastSibling();
            }
            var st = UIKit.Outlined(UIKit.Label(img.transform, "", 44, Yellow), Ink, 2); st.rectTransform.offsetMin = new Vector2(0, size * 0.62f); st.rectTransform.offsetMax = new Vector2(0, size * 0.62f);
            nodes.Add((inner, num, st, tag, n));
            // picture levels show their pixel picture as a badge (silhouette until collected)
            var art = LevelLibrary.Get(n).art;
            if (!string.IsNullOrEmpty(art))
            {
                var bdg = UIKit.Dot(img.transform, Color.white, "BadgeBg"); bdg.raycastTarget = false;
                var bgrt = bdg.rectTransform; bgrt.anchorMin = bgrt.anchorMax = new Vector2(0.5f, 0.5f); bgrt.sizeDelta = new Vector2(86, 86);
                bgrt.anchoredPosition = new Vector2(size * 0.52f, size * 0.02f);
                var badge = UIKit.Rect("ArtBadge", img.transform).gameObject.AddComponent<RawImage>(); badge.raycastTarget = false;
                var brt = badge.rectTransform; brt.anchorMin = brt.anchorMax = new Vector2(0.5f, 0.5f); brt.sizeDelta = new Vector2(60, 60);
                brt.anchoredPosition = bgrt.anchoredPosition;
                artBadges[n] = (badge, art);
            }
            nodeStars[n] = UIKit.StarRow(st.transform, 3, 44, 2);
        }

        // the player's duck stands on the current level node
        duckMark = UIKit.Rect("YouAreHere", content).gameObject.AddComponent<RawImage>(); duckMark.raycastTarget = false;
        duckMark.texture = Resources.Load<Texture2D>("Art/duck_normal") ?? LevelLibrary.ArtTexture("duck", false);
        var dm = duckMark.rectTransform; dm.anchorMin = dm.anchorMax = new Vector2(0.5f, 0); dm.sizeDelta = new Vector2(108, 108);
        var shadowDot = UIKit.Dot(dm, new Color(0.23f, 0.18f, 0.42f, 0.25f), "Shadow"); shadowDot.raycastTarget = false;
        shadowDot.rectTransform.anchorMin = shadowDot.rectTransform.anchorMax = new Vector2(0.5f, 0); shadowDot.rectTransform.sizeDelta = new Vector2(70, 16);
        shadowDot.rectTransform.anchoredPosition = new Vector2(0, -6); shadowDot.transform.SetAsFirstSibling();
        // header: title on the left, coin + star pills, round settings button
        var head = UIKit.Panel(root, new Color(0, 0, 0, 0), "Header").rectTransform; UIKit.Place(head, 0.5f, 1, 0, -128, 1040, 220); head.GetComponent<Image>().raycastTarget = false;
        var headIn = UIKit.Panel(head, new Color(0, 0, 0, 0), "Inner").rectTransform; UIKit.Stretch(headIn, 0, 8, 0, 0); headIn.GetComponent<Image>().raycastTarget = false;
        // game name on the kit's purple cat-ear plate (studio style: floating header pieces, no slab)
        var logoTex = Resources.Load<Texture2D>("Art/logo");
        if (logoTex != null)
        {   // drawn logo (Gemini) instead of the text plate
            var logo = UIKit.Rect("Logo", headIn).gameObject.AddComponent<RawImage>(); logo.texture = logoTex; logo.raycastTarget = false;
            UIKit.Place(logo.rectTransform, 0, 0.5f, 225, 30, 370, 149);
            CheatMenu.HookTaps(logo);   // 5 taps: demo menu
        }
        else
        {
            var plate = UIKit.SkinPanel(headIn, UIKit.Skin("plate_banner") != null ? "plate_banner" : "plate_title", "TitlePlate", 0.9f); UIKit.Place(plate.rectTransform, 0, 0.5f, 300, 38, 560, 140); plate.raycastTarget = false;
            var title = UIKit.Outlined(UIKit.Label(plate.transform, "Duck Smash", 58, Color.white), new Color(0.25f, 0.05f, 0.45f, 0.7f), 3); title.rectTransform.offsetMin = new Vector2(0, -6);
        }
        var sub = UIKit.Label(headIn, "", 1, Color.clear); sub.gameObject.SetActive(false);
        coinsTxt = Pill(headIn, -50, -86, Yellow, out var coinIcon); if (UIKit.Skin("coin") != null) { coinIcon.sprite = UIKit.Skin("coin"); coinIcon.color = Color.white; }
        {   // hearts: count in a pill next to the logo, the countdown under it; tap for the hearts card
            livesTxt = Pill(headIn, 350, 34, Yellow, out var heartIcon); heartIcon.sprite = UIKit.Skin("heart") ?? UIKit.Star; heartIcon.color = Color.white;
            var lp = (RectTransform)livesTxt.transform.parent; var lb = lp.gameObject.AddComponent<Button>(); lp.gameObject.AddComponent<BtnPress>();
            lb.onClick.AddListener(() => { Sfx.Play("click"); App.LivesPop?.Open(); });
            livesClock = UIKit.Outlined(UIKit.Label(lp, "", 26, new Color(1f, 0.85f, 0.88f)), new Color(0.3f, 0.05f, 0.15f), 2); livesClock.raycastTarget = false;
            UIKit.Place(livesClock.rectTransform, 0.5f, 0, 20, -14, 200, 34);
        }
        starsTxt = Pill(headIn, 200, -86, Yellow, out var starIcon); starIcon.sprite = UIKit.Star; starIcon.color = Color.white; starIcon.preserveAspect = true;
        {   // star chest meter: the next chest and how many stars it still needs
            var cp = UIKit.SkinPanel(headIn, UIKit.Skin("pill_purple") != null ? "pill_purple" : "currency", "StarChest", 1.2f).rectTransform;
            UIKit.Place(cp, 0, 0.5f, 668, -86, 200, 62);
            var ci = UIKit.Dot(cp, Yellow, "Icon"); ci.sprite = UIKit.Skin("coins_pile") ?? UIKit.Star; ci.color = Color.white; ci.preserveAspect = true; ci.raycastTarget = false;
            UIKit.Place(ci.rectTransform, 0, 0.5f, 14, 4, 64, 64);
            chestTxt = UIKit.Outlined(UIKit.Label(cp, "", 28, Color.white), new Color(0.2f, 0.05f, 0.35f, 0.8f), 2); chestTxt.raycastTarget = false;
            UIKit.Place(chestTxt.rectTransform, 0.5f, 0.5f, 22, 2, 150, 60);
            chestToast = UIKit.SkinPanel(root, UIKit.Skin("plate_purple") != null ? "plate_purple" : "panel", "ChestToast", 1f).rectTransform;
            UIKit.Place(chestToast, 0.5f, 1f, 0, -420, 900, 170); chestToast.GetComponent<Image>().raycastTarget = false;
            chestToastTxt = UIKit.Outlined(UIKit.Label(chestToast, "", 40, Color.white), new Color(0.2f, 0.05f, 0.35f, 0.8f), 3); UIKit.Stretch(chestToastTxt.rectTransform);
            chestToast.gameObject.SetActive(false);
        }
        boostTxt = UIKit.Label(headIn, "", 1, Color.clear); boostTxt.gameObject.SetActive(false);   // booster counts live in-game now
        var gear = UIKit.Btn(headIn, "", Color.white, Ink, 30, () => App.OpenSettings(false), "Settings");
        UIKit.Place((RectTransform)gear.transform, 1, 0.5f, -78, 0, 116, 116);
        if (UIKit.Skin("gear") != null) { var gi = gear.GetComponent<Image>(); gi.sprite = UIKit.Skin("gear"); gi.type = Image.Type.Simple; gi.color = Color.white; gi.preserveAspect = true; }
        else for (int i = 0; i < 3; i++)
        {   // "menu" icon: three bars
            var bar = UIKit.Panel(gear.transform, Ink, "Bar"); bar.raycastTarget = false; UIKit.Place(bar.rectTransform, 0.5f, 0.5f, 0, 22 - i * 22, 52, 11);
        }

        // bottom dock: album · PLAY · smash levels · sandbox
        var dock = UIKit.SkinPanel(root, "panel", "Dock", 1.4f).rectTransform; UIKit.Place(dock, 0.5f, 0, 0, 105, 1040, 190);
        dock.GetComponent<Image>().color = new Color(0.2f, 0.25f, 0.46f);   // night tray: the bright buttons pop instead of a pale slab glaring under them
        var drim = dock.gameObject.AddComponent<Outline>(); drim.effectColor = new Color(0.62f, 0.8f, 1f, 0.75f); drim.effectDistance = new Vector2(3, -3);
        var dsh = dock.gameObject.AddComponent<Shadow>(); dsh.effectColor = new Color(0.01f, 0.02f, 0.08f, 0.6f); dsh.effectDistance = new Vector2(0, -10);
        var album = UIKit.Btn(dock, "BỘ\nẢNH", Teal, Color.white, 34, OpenAlbum, "Album");
        UIKit.Place((RectTransform)album.transform, 0.5f, 0.5f, -390, 4, 170, 130);
        // "back to my level" pill: appears only when the player has scrolled the current level out of view
        jumpBtn = UIKit.Btn(root, "", new Color(1f, 0.72f, 0.2f), Color.white, 34, () =>
        {
            Sfx.Play("click"); scroll.velocity = Vector2.zero;
            scrollFrom = scroll.verticalNormalizedPosition; scrollTo = CurNorm(); scrollT = 0.15f;
        }, "JumpToCurrent");
        UIKit.Place((RectTransform)jumpBtn.transform, 1f, 0f, -150, 290, 240, 96);
        jumpCg = jumpBtn.gameObject.AddComponent<CanvasGroup>(); jumpCg.alpha = 0f; jumpCg.blocksRaycasts = false;
        {   // collection counter sticker on the album button's corner
            var pill = UIKit.Panel(album.transform, new Color(1f, 0.42f, 0.35f), "Count"); pill.raycastTarget = false;
            UIKit.Place(pill.rectTransform, 1f, 1f, -18, -2, 96, 46);
            var po = pill.gameObject.AddComponent<Outline>(); po.effectColor = Color.white; po.effectDistance = new Vector2(3, -3);
            albumCount = UIKit.Label(pill.transform, "", 28, Color.white); albumCount.raycastTarget = false; UIKit.Stretch(albumCount.rectTransform);
        }
        // the sandbox is a dev tool: only in the editor and development builds; release players get a 3-button dock
        bool sandbox = Application.isEditor || Debug.isDebugBuild;
        playBtn = UIKit.Btn(dock, "", new Color(0.3f, 0.75f, 0.4f), Color.white, 46, () => { Sfx.Play("click"); App.StartLevel(PlayTarget()); }, "Play");
        UIKit.Place((RectTransform)playBtn.transform, 0.5f, 0.5f, sandbox ? -230 : -110, 4, sandbox ? 500 : 640, 140);   // 2026-12-09: no album button (no pictures) -> PLAY takes its room
        var smash = UIKit.Btn(dock, "PHÁ\nĐỒ", new Color(0.55f, 0.4f, 0.95f), Color.white, 34, () => { Sfx.Play("click"); App.StartLevel(LevelLibrary.SmashLevel); }, "SmashLevels");
        UIKit.Place((RectTransform)smash.transform, 0.5f, 0.5f, sandbox ? 180 : 330, 4, 200, 130);
        var dockBtns = new System.Collections.Generic.List<Button> { album, smash };
        if (sandbox)
        {
            var test = UIKit.Btn(dock, "SÂN\nCHƠI", Red, Color.white, 34, () => { Sfx.Play("click"); App.StartLevel(LevelLibrary.TestLevel); }, "TestLevel");
            UIKit.Place((RectTransform)test.transform, 0.5f, 0.5f, 390, 4, 170, 130);
            dockBtns.Add(test);
        }
        album.gameObject.SetActive(false);
        foreach (var b in dockBtns) { var bt = UIKit.BtnText(b); bt.lineSpacing = 0.85f; bt.fontSize = 32; }   // two short lines: never spills past the button
        SafeArea.Wrap(root, "Scroll");   // header, dock and the path clear the notch and the home bar; the backdrop stays full-bleed

        BuildAlbum();
    }


    readonly Dictionary<int, (RawImage img, string id)> artBadges = new Dictionary<int, (RawImage, string)>();
    static readonly Dictionary<string, Texture2D> badgeTex = new Dictionary<string, Texture2D>();
    static Texture2D BadgeTex(string id, bool locked)
    {
        string k = id + (locked ? "_l" : "");
        if (!badgeTex.TryGetValue(k, out var t) || t == null) badgeTex[k] = t = AlbumTex(id, locked);
        return t;
    }
    // drawn album picture (Gemini) with a flat silhouette while locked; pixel art as fallback
    public static Texture2D AlbumTex(string id, bool locked) => Resources.Load<Texture2D>("Art/art_" + id + (locked ? "_locked" : "")) ?? LevelLibrary.ArtTexture(id, locked);
    Button playBtn;
    // white pill with an icon on the left and a number
    Text Pill(RectTransform parent, float x, float y, Color iconCol, out Image icon)
    {
        var p = UIKit.SkinPanel(parent, "currency", "Pill", 1.2f).rectTransform; UIKit.Place(p, 0, 0.5f, x + 210, y, 230, 68);
        icon = UIKit.Dot(p, iconCol, "Icon"); UIKit.Place(icon.rectTransform, 0, 0.5f, 18, 2, 70, 70); icon.raycastTarget = false; icon.preserveAspect = true;   // icon overlaps the left cap, like the studio games
        var t = UIKit.Outlined(UIKit.Label(p, "", 36, Color.white), new Color(0.1f, 0.25f, 0.5f, 0.9f), 2); UIKit.Place(t.rectTransform, 0.5f, 0.5f, 20, 2, 170, 64);
        return t;
    }
    RawImage duckMark; readonly List<(RectTransform rt, float speed, float phase)> bubbles = new List<(RectTransform, float, float)>();
    RectTransform albumRoot; readonly List<RawImage> albumImgs = new List<RawImage>(); readonly List<Text> albumNames = new List<Text>();
    Text albumTitle;


    void BuildAlbum()
    {
        albumRoot = UIKit.Stretch(UIKit.Rect("AlbumPopup", root));
        var dim = albumRoot.gameObject.AddComponent<Image>(); dim.color = UIKit.DimColor;
        var card = UIKit.SkinPanel(albumRoot, "panel", "Card").rectTransform; UIKit.Place(card, 0.5f, 0.5f, 0, 0, 980, 1590); card.gameObject.AddComponent<PopIn>();   // room for the close button below the grid; pops in
        var ahead = UIKit.SkinPanel(card, "ribbon_purple", "Header"); UIKit.Place(ahead.rectTransform, 0.5f, 1, 0, -40, 1080, 250);
        albumTitle = UIKit.Outlined(UIKit.Label(ahead.transform, "", 64, Color.white), new Color(0, 0, 0, 0.18f), 3);
        var ids = LevelLibrary.ArtIds;
        for (int i = 0; i < ids.Length; i++)
        {
            int col = i % 3, row = i / 3;   // 3 x 4 grid (12 pictures)
            var cell = (UIKit.Skin("row_light") != null ? UIKit.SkinPanel(card, "row_light", "Art" + i, 1.4f) : UIKit.Panel(card, new Color(0.94f, 0.95f, 0.98f), "Art" + i)).rectTransform; UIKit.Place(cell, 0.5f, 1, (col - 1) * 305, -330 - row * 285, 285, 270);
            var img = UIKit.Rect("Pic", cell).gameObject.AddComponent<RawImage>(); UIKit.Place(img.rectTransform, 0.5f, 0.5f, 0, 24, 196, 196);
            albumImgs.Add(img);
            var nm = UIKit.Label(cell, "", 32, Ink); nm.fontStyle = FontStyle.Bold; UIKit.Place(nm.rectTransform, 0.5f, 0, 0, 24, 280, 44); albumNames.Add(nm);
            var nw = UIKit.Panel(cell, new Color(1f, 0.42f, 0.35f), "New"); nw.raycastTarget = false;   // "MỚI" sticker for a freshly won picture
            UIKit.Place(nw.rectTransform, 1f, 1f, -46, -26, 96, 44); nw.rectTransform.localEulerAngles = new Vector3(0, 0, -12);
            var nwt = UIKit.Label(nw.transform, "MỚI", 28, Color.white); nwt.raycastTarget = false; UIKit.Stretch(nwt.rectTransform);
            albumNew.Add(nw.gameObject);
            int idx = i; var cb = cell.gameObject.AddComponent<Button>(); cell.gameObject.AddComponent<BtnPress>();
            cb.onClick.AddListener(() => ZoomArt(idx));   // tap an owned picture to see it big
        }
        var xb = UIKit.Btn(card, "", Color.white, Ink, 40, () => { Sfx.Play("click"); CloseAlbum(); }, "CloseX"); UIKit.Place((RectTransform)xb.transform, 1, 1, -40, -50, 110, 110);
        if (UIKit.Skin("close") != null) { var xi = xb.GetComponent<Image>(); xi.sprite = UIKit.Skin("close"); xi.type = Image.Type.Simple; xi.color = Color.white; xi.pixelsPerUnitMultiplier = 1; }
        else UIKit.BtnText(xb).text = "X";
        var close = UIKit.Btn(card, "ĐÓNG", new Color(0.3f, 0.75f, 0.4f), Color.white, 44, () => { Sfx.Play("click"); albumRoot.gameObject.SetActive(false); }, "Close");
        UIKit.Place((RectTransform)close.transform, 0.5f, 0, 0, 112, 400, 116);
        // zoom overlay: a big copy of the tapped picture with its name; tap anywhere to close
        zoomRoot = UIKit.Stretch(UIKit.Rect("ArtZoom", albumRoot));
        var zdim = zoomRoot.gameObject.AddComponent<Image>(); zdim.color = new Color(0.06f, 0.08f, 0.18f, 0.7f);
        var zb = zoomRoot.gameObject.AddComponent<Button>(); zb.onClick.AddListener(() => { Sfx.Play("click"); zoomRoot.gameObject.SetActive(false); });
        var zc = UIKit.Panel(zoomRoot, new Color(1f, 0.98f, 0.94f), "Card").rectTransform; UIKit.Place(zc, 0.5f, 0.5f, 0, 40, 820, 900); zc.gameObject.AddComponent<PopIn>();
        zoomImg = UIKit.Rect("Pic", zc).gameObject.AddComponent<RawImage>(); zoomImg.raycastTarget = false; UIKit.Place(zoomImg.rectTransform, 0.5f, 0.5f, 0, 50, 680, 680);
        zoomName = UIKit.Label(zc, "", 56, Ink); zoomName.raycastTarget = false; UIKit.Place(zoomName.rectTransform, 0.5f, 0, 0, 70, 760, 90);
        zoomRoot.gameObject.SetActive(false);
        albumRoot.gameObject.SetActive(false);
    }

    public bool AlbumOpen => albumRoot != null && albumRoot.gameObject.activeSelf;
    RectTransform zoomRoot; RawImage zoomImg; Text zoomName;
    void ZoomArt(int i)
    {
        var id = LevelLibrary.ArtIds[i];
        if (!SaveData.HasArt(id)) { Sfx.Play("squeak", 0.4f, 0.7f); return; }   // still a silhouette: nothing to show yet
        Sfx.Play("pop", 0.6f, 1.1f);
        zoomImg.texture = AlbumTex(id, false); zoomName.text = LevelLibrary.ArtName(id);
        zoomRoot.gameObject.SetActive(true); zoomRoot.SetAsLastSibling();
    }

    public void CloseAlbum() { if (zoomRoot != null && zoomRoot.gameObject.activeSelf) { zoomRoot.gameObject.SetActive(false); return; } if (albumRoot != null) albumRoot.gameObject.SetActive(false); }
    void OpenAlbum()
    {
        Sfx.Play("click");
        var ids = LevelLibrary.ArtIds; int have = 0;
        for (int i = 0; i < ids.Length; i++)
        {
            bool got = SaveData.HasArt(ids[i]); if (got) have++;
            albumImgs[i].texture = AlbumTex(ids[i], !got);
            albumNames[i].text = got ? LevelLibrary.ArtName(ids[i]) : "???";
            albumNew[i].SetActive(got && !SaveData.ArtSeen(ids[i]));
            if (got) SaveData.SetArtSeen(ids[i]);
        }
        albumTitle.text = "ALBUM TRANH  " + have + "/" + ids.Length;
        albumRoot.gameObject.SetActive(true); albumRoot.SetAsLastSibling();
        PlayerPrefs.Save(); albumUnseen = false;
    }

    Text endBanner;   // the finish-line banner turns into a "campaign cleared" one
    Text Banner(string text, float x, float y, Color c)
    {
        var bi = UIKit.Skin("plate_banner") != null ? UIKit.SkinPanel(content, "plate_banner", "Banner", 1.1f) : UIKit.Panel(content, c, "Banner");
        var b = bi.rectTransform; bi.raycastTarget = false;
        b.anchorMin = b.anchorMax = new Vector2(0.5f, 0); b.sizeDelta = new Vector2(540, 108); b.anchoredPosition = new Vector2(x, y);
        var bl = UIKit.Outlined(UIKit.Label(b, text, 32, Color.white), new Color(0.25f, 0.05f, 0.45f, 0.7f), 2); bl.rectTransform.offsetMin = new Vector2(0, -4);
        return bl;
    }

    // zig-zag: 4 columns going up
    static Vector2 NodePos(int n)
    {
        int i = n - 1; float[] xs = { -270, -90, 90, 270 };   // kept clear of the side buttons
        int row = i / 4, col = i % 4; if (row % 2 == 1) col = 3 - col;
        float y = Bottom + i * NodeGap * 0.62f + row * 130;   // extra room at each turn: stacked nodes never overlap
        return new Vector2(xs[col], y);
    }

    int lastShownMax = -1; float unlockT;
    public void Show()
    {
        // a level unlocked since the map was last shown pops in
        if (lastShownMax > 0 && SaveData.MaxLevel > lastShownMax) { unlockT = 0.01f; Sfx.Play("star", 0.8f, 1.2f); }
        // saves from the 25-level version: a cleared last level unlocks the new ones
        if (SaveData.MaxLevel < LevelLibrary.Count && SaveData.GetStars(SaveData.MaxLevel) > 0) SaveData.MaxLevel = SaveData.MaxLevel + 1;
        lastShownMax = SaveData.MaxLevel;
        root.gameObject.SetActive(true);
        Refresh();
        Canvas.ForceUpdateCanvases();
        // scroll so the current level is visible
        float y = NodePos(Mathf.Min(SaveData.MaxLevel, LevelLibrary.Count)).y;
        float viewH = ((RectTransform)scroll.viewport).rect.height, total = content.sizeDelta.y;
        float to = Mathf.Clamp01((y - viewH * 0.4f) / Mathf.Max(1, total - viewH));
        if (unlockT > 0 && SaveData.MaxLevel > 1)
        {   // just unlocked a level: start on the one we came from and glide up to the new one
            float from = Mathf.Clamp01((NodePos(SaveData.MaxLevel - 1).y - viewH * 0.4f) / Mathf.Max(1, total - viewH));
            scroll.verticalNormalizedPosition = from; scrollFrom = from; scrollTo = to; scrollT = 0f;
        }
        else { scroll.verticalNormalizedPosition = to; scrollT = -1f; }
    }
    float scrollFrom, scrollTo, scrollT = -1f;
    Button jumpBtn; CanvasGroup jumpCg;
    float CurNorm()
    {
        float y = NodePos(Mathf.Min(SaveData.MaxLevel, LevelLibrary.Count)).y;
        float viewH = ((RectTransform)scroll.viewport).rect.height, total = content.sizeDelta.y;
        return Mathf.Clamp01((y - viewH * 0.4f) / Mathf.Max(1, total - viewH));
    }
    void UpdateJump()
    {
        if (jumpBtn == null) return;
        float viewH = ((RectTransform)scroll.viewport).rect.height, total = content.sizeDelta.y;
        float off = (scroll.verticalNormalizedPosition - CurNorm()) * Mathf.Max(1, total - viewH);   // + = scrolled above the current level
        bool show = scrollT < 0 && Mathf.Abs(off) > viewH * 0.55f;
        jumpCg.alpha = Mathf.MoveTowards(jumpCg.alpha, show ? 1f : 0f, Time.unscaledDeltaTime * 5f);
        jumpCg.blocksRaycasts = jumpCg.alpha > 0.5f;
        if (show) UIKit.BtnText(jumpBtn).text = (off > 0 ? "▼ " : "▲ ") + "MÀN " + Mathf.Min(SaveData.MaxLevel, LevelLibrary.Count);
    }
    readonly Dictionary<int, GameObject> nodeLocks = new Dictionary<int, GameObject>();
    readonly Dictionary<int, List<Image>> pathDots = new Dictionary<int, List<Image>>();
    void GlideScroll()
    {
        if (scrollT < 0) return;
        scrollT += Time.unscaledDeltaTime;
        float k = Mathf.Clamp01((scrollT - 0.15f) / 0.7f); k = k * k * (3 - 2 * k);   // short beat, then ease in-out
        scroll.verticalNormalizedPosition = Mathf.Lerp(scrollFrom, scrollTo, k);
        if (k >= 1f || Input.GetMouseButton(0)) scrollT = -1f;   // the player grabbed the map: hand it over
    }

    public void Hide() => root.gameObject.SetActive(false);

    // after the last level is cleared, PLAY goes star-hunting: the first campaign level still short of 3 stars
    static bool CampaignDone() => SaveData.GetStars(LevelLibrary.Count) > 0;
    static int PlayTarget()
    {
        int nx = Mathf.Min(SaveData.MaxLevel, LevelLibrary.Count);
        if (!CampaignDone()) return nx;
        for (int n = LevelLibrary.Onboarding + 1; n <= LevelLibrary.Count; n++) if (SaveData.GetStars(n) < 3) return n;
        return nx;
    }
    const int ALBUM_COINS = 500;
    void AlbumReward()
    {   // the whole picture album collected: a one-time prize
        if (PlayerPrefs.GetInt("ds_album_done", 0) == 1 || !chestToast) return;
        foreach (var id in LevelLibrary.ArtIds) if (!SaveData.HasArt(id)) return;
        PlayerPrefs.SetInt("ds_album_done", 1); SaveData.Coins += ALBUM_COINS;
        chestToastTxt.text = "Đủ bộ Album " + LevelLibrary.ArtIds.Length + " tranh!\n<size=30>+" + ALBUM_COINS + " xu thưởng sưu tầm</size>";
        chestToast.gameObject.SetActive(true); chestToastT = 2.8f; Sfx.Play("coin"); Sfx.Play("star", 0.8f, 1.2f);
    }
    Text chestTxt, chestToastTxt; RectTransform chestToast; float chestToastT;
    const int CHEST_STARS = 15, CHESTS = 6;
    void StarChests(int totalStars)
    {   // open every chest the stars have reached: coins + one of each booster
        int opened = 0;
        while (SaveData.StarChests < CHESTS && totalStars >= (SaveData.StarChests + 1) * CHEST_STARS)
        {
            SaveData.StarChests = SaveData.StarChests + 1; opened++;
            SaveData.Coins += 100;
            foreach (var k in new[] { "hammer", "bomb", "moves" }) SaveData.SetBoost(k, SaveData.GetBoost(k) + 1);
        }
        if (opened > 0 && chestToast)
        {
            chestToastTxt.text = (opened > 1 ? "Mở " + opened + " rương sao!" : "Rương " + SaveData.StarChests * CHEST_STARS + " sao!") + "\n<size=30>+" + 100 * opened + " xu · +" + opened + " mỗi trợ giúp</size>";
            chestToast.gameObject.SetActive(true); chestToastT = 2.8f; Sfx.Play("coin"); Sfx.Play("star", 0.8f, 1.1f);
        }
        if (chestTxt) chestTxt.text = SaveData.StarChests >= CHESTS ? "Đủ rương" : totalStars + "/" + (SaveData.StarChests + 1) * CHEST_STARS + " sao";
    }
    Text livesTxt, livesClock; float livesTick;
    void UpdateLives()
    {
        if (livesTxt == null || (livesTick -= Time.unscaledDeltaTime) > 0) return;
        livesTick = 0.5f; int n = Lives.Count;
        livesTxt.text = n + "/" + Lives.Max;
        livesClock.text = n >= Lives.Max ? "ĐẦY" : Lives.Clock(Lives.SecondsToNext);
    }
    public void Refresh()
    {
        livesTick = 0; UpdateLives();
        if (endBanner) endBanner.text = CampaignDone() ? "ĐÃ PHÁ ĐẢO " + LevelLibrary.Count + " MÀN!" : "ĐÍCH: MÀN " + LevelLibrary.Count + " · CỰC KHÓ";
        if (albumCount != null) { int got = 0; foreach (var id in LevelLibrary.ArtIds) if (SaveData.HasArt(id)) got++; albumCount.text = got + "/" + LevelLibrary.ArtIds.Length; albumUnseen = false; foreach (var id in LevelLibrary.ArtIds) if (SaveData.HasArt(id) && !SaveData.ArtSeen(id)) albumUnseen = true; }
        foreach (var kv in artBadges) kv.Value.img.texture = BadgeTex(kv.Value.id, !SaveData.HasArt(kv.Value.id));
        AlbumReward();
        int max = SaveData.MaxLevel, totalStars = 0;
        foreach (var nd in nodes)
        {
            int n = nd.n, s = SaveData.GetStars(n); totalStars += s;
            int tier = LevelLibrary.Tier(n); bool open = n <= max;
            // open nodes: hard = orange, extreme = red; otherwise done = green, current = yellow, tutorial = teal. Locked = pale tint of that colour.
            Color c = tier == 3 ? new Color(0.9f, 0.25f, 0.25f) : tier == 2 ? new Color(1f, 0.55f, 0.15f) : n <= LevelLibrary.Onboarding ? Teal : s > 0 ? Green : Yellow;
            nd.img.color = open ? c : Color.Lerp(tier >= 2 ? c : Locked, Color.white, tier >= 2 ? 0.55f : 0f);
            if (nodeLocks.TryGetValue(n, out var lk) && lk) lk.SetActive(!open);
            if (pathDots.TryGetValue(n, out var pd))
                foreach (var d in pd) d.color = n < max ? new Color(1f, 0.8f, 0.25f) : new Color(0.74f, 0.76f, 0.93f);
            if (UIKit.Skin("node_grey") != null)
            {   // kit art: yellow = current, green = easy, blue = medium, red = hard, purple = extreme, grey = locked
                string sk = n == max ? "node_yellow" : n <= LevelLibrary.Onboarding ? "node_green" : tier == 3 ? "node_purple" : tier == 2 ? "node_red" : tier == 1 ? "node_blue" : "node_green";   // one plain colour per tier: green easy, blue medium, red hard, purple extreme
                nd.img.sprite = UIKit.Skin(sk); nd.img.color = !open ? new Color(1f, 1f, 1f, 0.42f) : Color.white;   // locked = a see-through pastel of its tier colour (was a column of dark grey stones)
            }
            nd.num.text = n.ToString();
            nd.num.color = open ? Color.white : new Color(1f, 1f, 1f, 0.9f);
            nd.stars.text = "";
            for (int i = 0; i < 3; i++) { nodeStars[n][i].gameObject.SetActive(false);   // 2026-12-09: no stars, pass / fail only
                 UIKit.SetStar(nodeStars[n][i], i < s, Yellow, new Color(1, 1, 1, 0.55f), 0.85f); }
            nd.img.transform.parent.localScale = Vector3.one * (n == max ? 1.12f : 1f);
        }
        // StarChests(totalStars);   // 2026-12-09: no stars -> no star chests
        starsTxt.transform.parent.gameObject.SetActive(false); if (chestTxt) chestTxt.transform.parent.gameObject.SetActive(false);
        coinsTxt.text = SaveData.Coins >= 100000 ? (SaveData.Coins / 1000) + "k" : SaveData.Coins.ToString();
        starsTxt.text = totalStars + "/" + LevelLibrary.Count * 3;
        if (playBtn)
        {   // the play button also says how hard the next level is (same words as the node tags)
            int nx = PlayTarget();
            string sub = nx <= LevelLibrary.Onboarding ? "HƯỚNG DẪN" : LevelLibrary.TierName(LevelLibrary.Tier(nx)).ToUpper();
            bool hunt = false;   // 2026-12-09: no stars -> no star hunt
            UIKit.BtnText(playBtn).text = (hunt ? "<size=40>SĂN SAO · MÀN " + nx + "</size>" : "CHƠI MÀN " + nx) + "\n" + "<size=26><color=#fff7c2>" + (hunt ? SaveData.GetStars(nx) + "/3 SAO · " + sub : sub) + "</color></size>";
        }
        boostTxt.text = "Búa " + SaveData.GetBoost("hammer") + " · Bom " + SaveData.GetBoost("bomb") + " · +3 lượt " + SaveData.GetBoost("moves");
    }

    // tapping a locked level: the node wiggles "no" and a hint floats up naming the level to beat first
    RectTransform shakeRt; float shakeT = 1f, toastT = 9f; Text toast; RectTransform toastRt; CanvasGroup toastCg;
    void LockedTap(int lvl, RectTransform rt)
    {
        Sfx.Play("squeak", 0.45f, 0.7f); Sfx.Buzz(15);
        if (shakeRt != null && shakeRt != rt) shakeRt.localEulerAngles = Vector3.zero;
        shakeRt = rt; shakeT = 0f;
        if (toast == null)
        {   // a dark pill so the hint reads over nodes, stars and the bath-tile background alike
            var bg = UIKit.Panel(content, new Color(0.16f, 0.1f, 0.36f, 0.9f), "LockToast"); bg.raycastTarget = false;
            toastRt = bg.rectTransform; toastRt.anchorMin = toastRt.anchorMax = new Vector2(0.5f, 0); toastRt.sizeDelta = new Vector2(560, 96);
            toastCg = bg.gameObject.AddComponent<CanvasGroup>(); toastCg.blocksRaycasts = false;
            toast = UIKit.Label(bg.transform, "", 42, Color.white); toast.raycastTarget = false; UIKit.Stretch(toast.rectTransform);
        }
        toast.text = "Qua màn " + Mathf.Min(SaveData.MaxLevel, LevelLibrary.Count) + " trước nhé!";
        toastRt.anchoredPosition = new Vector2(Mathf.Clamp(rt.anchoredPosition.x, -170f, 170f), rt.anchoredPosition.y - rt.sizeDelta.y * 0.5f - 90f);   // below the node: the duck and stars live above it
        toastRt.SetAsLastSibling(); toastT = 0f;
    }

    void UpdateLockedTap()
    {
        if (shakeRt != null && shakeT < 0.45f)
        {
            shakeT += Time.deltaTime; float k = Mathf.Clamp01(shakeT / 0.45f);
            shakeRt.localEulerAngles = new Vector3(0, 0, k >= 1f ? 0f : Mathf.Sin(shakeT * 48f) * 12f * (1f - k));
        }
        if (toast != null && toastT < 1.8f)
        {
            toastT += Time.deltaTime; float k = toastT / 1.8f;
            toastCg.alpha = toastT < 0.15f ? toastT / 0.15f : Mathf.Clamp01((1f - k) * 3f);
            toastRt.localScale = Vector3.one * (toastT < 0.15f ? 0.8f + toastT / 0.15f * 0.2f : 1f);
        }
    }

    // soft warm halo pulsing behind the current level's node
    RawImage halo; int haloAt = -1;
    static Texture2D haloTex;
    static Texture2D HaloTex()
    {
        if (haloTex != null) return haloTex;
        int N = 128; var t = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[N * N];
        for (int y = 0; y < N; y++) for (int x = 0; x < N; x++)
        {
            float dx = (x + 0.5f) / N * 2f - 1f, dy = (y + 0.5f) / N * 2f - 1f, r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1f - r); a = a * a * (3f - 2f * a);
            px[y * N + x] = new Color32(255, 255, 255, (byte)(255 * a));
        }
        t.SetPixels32(px); t.Apply(); return haloTex = t;
    }
    void UpdateHalo()
    {
        int cur = Mathf.Min(SaveData.MaxLevel, LevelLibrary.Count);
        if (halo == null)
        {
            halo = UIKit.Rect("CurrentHalo", content).gameObject.AddComponent<RawImage>(); halo.texture = HaloTex(); halo.raycastTarget = false;
            halo.rectTransform.anchorMin = halo.rectTransform.anchorMax = new Vector2(0.5f, 0);
        }
        if (haloAt != cur)
        {   // tuck the halo right behind that node
            haloAt = cur;
            foreach (var nd in nodes) if (nd.n == cur) { var nrt = nd.img.transform.parent; halo.transform.SetSiblingIndex(nrt.GetSiblingIndex()); }
        }
        int tier = LevelLibrary.Tier(cur); float size = (tier == 3 ? 200 : tier == 2 ? 175 : 150) * 2.1f;
        float p = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.6f);
        halo.rectTransform.anchoredPosition = NodePos(cur);
        halo.rectTransform.sizeDelta = Vector2.one * size * (0.92f + 0.12f * p);
        halo.color = new Color(1f, 0.86f, 0.35f, 0.35f + 0.25f * p);
    }

    Text albumCount; bool albumUnseen; readonly List<GameObject> albumNew = new List<GameObject>();
    int duckCur = -1; Vector2 duckFrom, duckBase; float duckTravel = 1f;

    void Update()
    {
        if (!root.gameObject.activeSelf) return;
        Sfx.MusicMood(1f);
        if (chestToastT > 0)
        {   // star chest toast: pops in, holds, slides away
            chestToastT -= Time.unscaledDeltaTime; float a = Mathf.Clamp01(chestToastT / 0.4f), pin = Mathf.Clamp01((2.8f - chestToastT) / 0.2f);
            chestToast.localScale = Vector3.one * (0.8f + 0.2f * pin); chestToast.anchoredPosition = new Vector2(0, -420 + (1 - a) * 60);
            if (chestToastT <= 0) chestToast.gameObject.SetActive(false);
        }
        GlideScroll();
        UpdateLockedTap();
        UpdateJump();
        UpdateHalo();
        UpdateLives();
        if (albumCount != null) albumCount.transform.parent.localScale = Vector3.one * (albumUnseen ? 1f + 0.12f * Mathf.Abs(Mathf.Sin(Time.unscaledTime * 4f)) : 1f);   // a new picture waits in the album
        // duck hops on the current node
        if (duckMark != null)
        {
            int cur = Mathf.Min(SaveData.MaxLevel, LevelLibrary.Count); var np = NodePos(cur);
            float hop = Mathf.Abs(Mathf.Sin(Time.time * 3.2f)) * 26f;
            // stand on the node's rim; lift above the star row only when that row is showing
            int ct = LevelLibrary.Tier(cur); float half = (ct == 3 ? 200 : ct == 2 ? 175 : 150) * 0.56f;
            bool starsUp = nodeStars.TryGetValue(cur, out var sr) && sr.Length > 0 && sr[0].gameObject.activeSelf;
            var basePos = np + new Vector2(-6, starsUp ? 212 : half + 34);
            // a newly unlocked level: the duck leaps along an arc from its old node instead of teleporting
            if (duckCur != cur) { if (duckCur > 0 && cur > duckCur && root.gameObject.activeInHierarchy) { duckFrom = duckBase; duckTravel = -0.35f; } duckCur = cur; }
            duckBase = basePos;
            if (duckTravel < 1f)
            {
                duckTravel += Mathf.Min(Time.deltaTime, 0.05f) / 0.7f;
                float k = Mathf.Clamp01(duckTravel), e = k * k * (3f - 2f * k);
                float arc = Mathf.Sin(k * Mathf.PI) * (80f + Vector2.Distance(duckFrom, basePos) * 0.2f);
                duckMark.rectTransform.anchoredPosition = Vector2.Lerp(duckFrom, basePos, e) + new Vector2(0, arc);
                float st = k < 0.12f ? 1f - (0.12f - k) * 1.2f : 1f + Mathf.Sin(k * Mathf.PI) * 0.12f;   // crouch, then stretch in flight
                duckMark.rectTransform.localScale = new Vector3(2f - st, st, 1f);
                if (duckTravel >= 1f) Sfx.Play("squeak", 0.5f, 1.3f);
            }
            else
            {
                duckMark.rectTransform.anchoredPosition = basePos + new Vector2(0, hop);
                duckMark.rectTransform.localScale = new Vector3(1f + (hop < 3f ? 0.12f : 0f), 1f - (hop < 3f ? 0.1f : 0f), 1f);   // squash on landing
            }
        }
        // bubbles rise and sway, then wrap to the bottom
        for (int i = 0; i < bubbles.Count; i++)
        {
            var (rt, sp, ph) = bubbles[i];
            var p = rt.anchoredPosition; p.y += sp * Time.deltaTime; p.x += Mathf.Sin(Time.time * 1.3f + ph) * 12f * Time.deltaTime;
            if (p.y > 2000f) p = new Vector2(Random.Range(-520f, 520f), -60f);
            rt.anchoredPosition = p;
        }
        // bob the current node
        foreach (var nd in nodes)
            if (nd.n == SaveData.MaxLevel)
            {
                float pop = 1f;
                if (unlockT > 0)
                {   // back-out pop for the freshly unlocked node
                    unlockT += Time.deltaTime; float x = Mathf.Clamp01((unlockT - 0.25f) / 0.45f), m = x - 1f;
                    pop = x <= 0 ? 0.01f : 1f + 3.2f * m * m * m + 2.2f * m * m;
                    if (unlockT > 0.75f) unlockT = 0;
                }
                nd.img.transform.parent.localScale = Vector3.one * (1.12f + Mathf.Sin(Time.time * 4) * 0.04f) * pop;
            }
    }
}
