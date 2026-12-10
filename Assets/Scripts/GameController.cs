using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Duck Smash gameplay: top-down tub, slingshot a duck, billiard pushes, smash blocks.
// Simulation runs in "sim pixels" (540x960 board, y down) and is mirrored to 3D views.
public class GameController : MonoBehaviour
{
    // ---------- constants ----------
    public const float K = 0.02f;           // sim px -> world units
    const float CY = 510f;                  // sim y of world z=0
    const float TX = 28, TY = 150, TW = 484, TH = 720, TR = 46;
    const float MAX_PULL = 150, MAX_SPEED = 1300, DRAG = 0.48f, FRICTION = 16, ROCKET_SPEED = 1450, ROCKET_TIME = 0.75f;
    const int CONTINUE_PRICE = 60;
    static readonly Dictionary<string, int> PRICE = new Dictionary<string, int> { { "hammer", 80 }, { "bomb", 100 }, { "moves", 120 } };
    static readonly Dictionary<string, string> BNAME = new Dictionary<string, string> { { "hammer", "Búa" }, { "bomb", "Bom nước" }, { "moves", "+3 Lượt" } };

    public static Vector3 W(float x, float y, float h = 0) => new Vector3((x - 270) * K, h, (CY - y) * K);
    public static Vector3 W(Vector2 p, float h = 0) => W(p.x, p.y, h);

    // ---------- model ----------
    class Duck
    {
        public Vector2 p, v; public float r; public string kind; public bool hot, charged = true, frenzy, clone;
        public float dizzy; public bool introDrop;
        public bool passive; public bool keep;   // keep: chest ducks stay in the tub after their burst   // already fired (or parked bait): floats in the tub, can be bumped, can't be aimed
        public float squash, zapCd, face = Mathf.PI / 2; public Transform view, ring, body;
        public bool boost;   // bumped by another duck this shot: hits harder
        public float cheer;
        public Transform[] eyes; public float blink = 2f;
        public int Dmg => (kind == "heavy" ? 3 : 1) + (boost ? 1 : 0) + bankPow + (perk == "power" && !powerUsed ? 1 : 0);
        public string perk = ""; public int bankPow; public bool powerUsed;   // 2026-12-09 dock perks: MẠNH dock = first hit x2, DỘI dock = every wall bounce +1 damage
        // special (combo-reward) ducks are one-use: after their power fires they turn back into a normal duck
        public RectTransform tag; public string tagKind;
        public bool inWhirl;
        public bool special, spent, rainbowReady; public float rocketT, spawnT, stretch, pullVis, bankCd, portalCd; public TrailRenderer trail; public Color ringCol = Color.clear;
    }
    // combo tiers: smashing this many in ONE shot hatches a special duck
    static readonly (int need, string kind, string name, Color col)[] TIERS =
    {
        (25, "rainbow", "VỊT CẦU VỒNG", new Color(1f, 0.55f, 0.85f)),
        (16, "rocket",  "VỊT TÊN LỬA",  new Color(1f, 0.55f, 0.2f)),
        (10, "bomb",    "VỊT BOM",      new Color(1f, 0.4f, 0.35f)),
    };
    // 2026-12-10: FRENZY fires at 70 on Khó / Cực khó (was 50, other levels stay at 40)
    float FeverMax => hardLevel && level > LevelLibrary.Onboarding && level <= LevelLibrary.Count ? 70f : 40f;
    const int ZAP_PUSHES = 3;   // 3+ billiard knocks in one shot -> lightning duck
    static readonly System.Random blinkRng = new System.Random();
    class Block
    {
        public Renderer[] faces; public bool scared, blinking, shiver; public float ouch; public float blinkT = 1f + (float)blinkRng.NextDouble() * 6f;   // System.Random: safe inside static/field initialisers
        public string type; public Vector2 p; public float w, h, r; public bool rect; public int hp, max; public bool alive = true;
        public float hit, falling; public Block under, plankRef; public List<Block> screws; public string dir; public Color color;
        public float mvCx, mvAmp, mvSp; public int pid; public Transform view; public Vector3 baseScale = Vector3.one;
        public Renderer[] rends; public bool flashing, scaled; public Transform pips; public RectTransform tag; public RectTransform hpTag; public int hpShown = -1; public float appear = 1, delay; public Vector2 hitDir;
        public bool shelf, open; public Vector2 vel; public float mvPhase, wob;   // open: a lowered gate - ducks pass over it   // vel: float rings skate across the tub after a knock
        public bool Prop => type == "glass" || type == "vase" || type == "soap" || type == "plates";
        public bool Goal => !Hard;   // single objective: smash EVERYTHING breakable in the tub (only stone + shelf boards stay)
        public bool Hard => type == "stone" || type == "plank" || type == "gate" || type == "lever";
    }
    class Bumper { public float x, y, w, h, pulse, x0, y0, amp, speed; public bool vertical; public Transform view; }
    float padClock;   // sim time that drives sliding pads (advances only in Step, so the sim stays deterministic)
    class Timer { public float t; public Action fn; }
    class Bit { public PrimitiveType type; public Transform t; public Vector3 v, spin, scale0; public float life, max; public bool grav; }
    class Ring { public Transform t; public Material m; public float life, max, r0, r1; public Color c; }
    class Pop { public Text t; public Vector3 world; public float life, max, rise; public bool big; }
    class Zap { public LineRenderer lr; public Vector2 a, b; public float life; }

    // ---------- state ----------
    Camera cam; Transform world, fx;
    readonly List<Duck> ducks = new List<Duck>();
    readonly List<Block> blocks = new List<Block>();
    readonly List<Bumper> bumpers = new List<Bumper>();
    class Whirl { public Vector2 p; public float r; public Transform view; public float spin; }
    readonly List<Whirl> whirls = new List<Whirl>();
    class Portal { public Vector2 a, b; public Transform sa, sb; public Color c; }
    readonly List<Portal> portals = new List<Portal>();
    const float PORTAL_R = 24f;
    const float OUTLINE_W = 0.0017f;
    const float DUCK_VIS = 1.22f;
    const float PULL_GAIN = 1.6f;   // finger travel x this = pull (full power after ~95 units of travel)
    const float CANCEL_PULL = 44f;   // pull less than this and let go = cancelled shot   // ducks drawn a bit larger than their hit circle   // shared silhouette width (baked toys use smoothed normals, so boxes don't crack)
    class Flow { public Rect r; public Vector2 dir; public Material m; public Mesh mesh; public float tu, tv; readonly Vector2[] uv = new Vector2[8]; public readonly float[] xs = { 0f, 0.15f, 0.85f, 1f };
        // the shared material ignores tiling/offset, so the chevrons are tiled + scrolled through the strip's own UVs
        public void Scroll(float off) { if (!mesh) return; for (int i = 0; i < 4; i++) { uv[i] = new Vector2(off + xs[i] * tu, 0); uv[4 + i] = new Vector2(off + xs[i] * tu, tv); } mesh.uv = uv; }
        // a 3-segment strip whose end columns fade to clear (vertex alpha), so chevrons slide in and out instead of being cut in half at the edge
        public Mesh Build(float along)
        {
            float f = Mathf.Clamp(40f / Mathf.Max(1f, along), 0.05f, 0.3f); xs[1] = f; xs[2] = 1f - f;
            var vs = new Vector3[8]; var cs = new Color[8];
            for (int i = 0; i < 4; i++) { vs[i] = new Vector3(xs[i] - 0.5f, -0.5f, 0); vs[4 + i] = new Vector3(xs[i] - 0.5f, 0.5f, 0); cs[i] = cs[4 + i] = new Color(1, 1, 1, i == 0 || i == 3 ? 0f : 1f); }
            var tris = new int[18]; for (int c = 0; c < 3; c++) { int k = c * 6; tris[k] = c; tris[k + 1] = 5 + c; tris[k + 2] = c + 1; tris[k + 3] = 5 + c; tris[k + 4] = c; tris[k + 5] = 4 + c; }
            mesh = new Mesh { vertices = vs, colors = cs, triangles = tris }; mesh.RecalculateNormals(); mesh.RecalculateBounds(); return mesh;
        } }
    readonly List<Flow> flows = new List<Flow>();
    const float FLOW_ACC = 1500f;   // px/s^2 along the current
    Vector2 FlowAt(Vector2 p)
    {
        for (int i = 0; i < flows.Count; i++) if (flows[i].r.Contains(p)) return flows[i].dir;
        return Vector2.zero;
    }
    bool portalTaught;
    const float WHIRL_TURN = 15f;   // rad/s at the centre (was 11: a pass bent only ~25-30 deg - players found the whirlpool did nothing)
    const float WHIRL_PULL = 2600f;   // px/s^2 at the rim towards the centre: passing ducks are sucked in and slung round, a real curve shot
    // how fast (rad/s) the water turns a moving duck at this point; 0 outside every whirlpool
    float WhirlTurn(Vector2 p, out float depth)
    {
        float w = 0; depth = 0;
        for (int i = 0; i < whirls.Count; i++)
        {
            var wh = whirls[i]; float dist = Vector2.Distance(wh.p, p);
            if (dist >= wh.r) continue;
            float k = 1 - dist / wh.r; w += WHIRL_TURN * k; depth = Mathf.Max(depth, k);
        }
        return w;
    }
    // pull towards each whirlpool's centre (strongest near the rim, fading to 0 in the eye so nobody sticks)
    Vector2 WhirlPull(Vector2 p)
    {
        Vector2 a = Vector2.zero;
        for (int i = 0; i < whirls.Count; i++)
        {
            var wh = whirls[i]; var to = wh.p - p; float dist = to.magnitude;
            if (dist >= wh.r || dist < 1f) continue;
            float k = dist / wh.r; a += to / dist * WHIRL_PULL * Mathf.Sin(k * Mathf.PI);
        }
        return a;
    }
    static Vector2 Rot(Vector2 v, float a) { float c = Mathf.Cos(a), s = Mathf.Sin(a); return new Vector2(v.x * c - v.y * s, v.x * s + v.y * c); }
    readonly List<Timer> timers = new List<Timer>();
    readonly List<Bit> bits = new List<Bit>(); readonly Stack<Transform> bitPool = new Stack<Transform>();
    readonly Dictionary<PrimitiveType, Stack<Transform>> bitPools = new Dictionary<PrimitiveType, Stack<Transform>>();
    readonly List<Ring> rings = new List<Ring>();
    readonly List<Pop> pops = new List<Pop>();
    readonly List<Zap> zaps = new List<Zap>();
    public bool Active { get; private set; }
    public bool InPlay => state == "play";
    public RectTransform LevelPlateRt => levelPlate != null ? levelPlate.rectTransform : null;
    int level, moves, startMoves, shotSmash, streak, pushes, score, stars, reward;
    static float fever; static bool frenzyReady;
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { fever = 0; frenzyReady = false; trailMat = null; pipMat = null; pipTrayMat = null; contactMat = null; stickerMat = null; rugLitMat = null; bandMat = null; bandTex = null; laneTex = null; ambMat = null; bubTex = null; portalHole = null; flowTex = null; tagDuckIcon = null; templates.Clear(); tplRoot = null; }

    // Building a block from primitives + baking it costs ~0.5 ms; cloning a cached template is ~20x cheaper.
    // Every block/duck kind is built ONCE (under an inactive root) and Instantiate()d afterwards.
    static readonly Dictionary<string, GameObject> templates = new Dictionary<string, GameObject>();
    static Transform tplRoot;
    static Transform TplRoot { get { if (tplRoot == null) { var go = new GameObject("Templates"); go.SetActive(false); tplRoot = go.transform; } return tplRoot; } }
    static Transform Spawn(string key, Func<Transform, Transform> build, Transform parent)
    {
        if (!templates.TryGetValue(key, out var tpl) || tpl == null) { tpl = build(TplRoot).gameObject; templates[key] = tpl; }
        return Instantiate(tpl, parent).transform;
    }
    bool moving, frenzyShot, bossKilled, rewarded, hardLevel;
    string state = "play", target, hint;
    float freeze, shake, comboPulse, t, lastW, lastH;
    Duck drag; bool dragAny; Vector2 dragPt, dragSm, dragGrab; int powerStep, shotBanks; bool lastWarned;
    Image curtain; float curtainA;
    WinScreen winScr; LoseScreen loseScr;
    Transform popCard; float loseAnim; int leftAtWin; int projShown = -1, starLostIdx = -1, shownMovesMax; float starLossT; RawImage sunburst;
    static Texture2D tearTex;
    static Texture2D TearTex()
    {   // a small teardrop: round bottom, pointed top, soft edge
        if (tearTex != null) return tearTex;
        int W = 32, H = 48; var t = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color32[W * H];
        for (int y = 0; y < H; y++) for (int x = 0; x < W; x++)
        {
            float cx = x + 0.5f - W / 2f, cy = y + 0.5f, r = 13f, by = 15f;
            float d = cy <= by ? Mathf.Sqrt(cx * cx + (cy - by) * (cy - by)) - r            // round bottom
                               : Mathf.Abs(cx) - r * Mathf.Pow(1f - (cy - by) / (H - by - 1f), 1.3f);   // tapering top
            byte a = (byte)(255 * Mathf.Clamp01(0.5f - d));
            px[y * W + x] = new Color32(255, 255, 255, a);
        }
        t.SetPixels32(px); t.Apply(); return tearTex = t;
    }

    static Texture2D SunburstTex()
    {
        const int S = 256; var tex = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
                float ang = Mathf.Atan2(dy, dx);
                float ray = Mathf.SmoothStep(0.15f, 0.55f, 0.5f + 0.5f * Mathf.Cos(ang * 12f));   // 12 soft rays
                float fade = Mathf.Clamp01(1f - r) * Mathf.Clamp01(r * 4f);
                px[y * S + x] = new Color(1, 1, 1, ray * fade);
            }
        tex.SetPixels(px); tex.Apply(); return tex;
    }
    RectTransform feverBar, feverGhost; Text feverHint, feverPop; float feverShown, feverPopT; int feverShownInt = -1, feverMode;
    Text powerTxt; int shownPower = -1; bool halfShown; RawImage popArt; GameObject popArtBg;
    bool aimVisible = true; RectTransform dynLayer, objFill; int goalTotal, shownLeft = -1; float objTarget; float goalPulse; int shownMoves = -1, shownScore = -1, shownStreak = -1;
    float swoop, flashA, hudTick; Image flashImg; int comboShown = -1; Block bossBlock;
    int dominoFalls, shotClears; string levelArt; bool newArt; int prevBest;   // stars this level had before this win (0 = first clear)
    const int CHEST_DUCKS = 2;
    bool HasNext => level < LevelLibrary.Count || (level >= LevelLibrary.SmashLevel && level < LevelLibrary.SmashLevel + LevelLibrary.SmashCount - 1);
    class Line { public List<Block> m; public bool hz, done; public float c, a, b; }
    readonly List<Line> lines = new List<Line>();
    readonly Dictionary<Block, List<Line>> lineOf = new Dictionary<Block, List<Line>>();

    // rows (7+) and columns (6+) of contiguous breakable blocks become "lines" that clear with a bang
    void BuildLines()
    {
        lines.Clear(); lineOf.Clear();
        var cand = blocks.Where(b => !b.Hard && b.type != "screw" && b.type != "boss" && b.type != "chest" && b.under == null && b.mvAmp <= 0).ToList();
        foreach (bool hz in new[] { true, false })
        {
            var sorted = cand.OrderBy(b => hz ? b.p.y : b.p.x).ToList();
            var cur = new List<Block>(); float c0 = 0;
            foreach (var b in sorted)
            {
                float v = hz ? b.p.y : b.p.x;
                if (cur.Count > 0 && Mathf.Abs(v - c0) > 6) { SplitLine(cur, hz); cur = new List<Block>(); }
                if (cur.Count == 0) c0 = v;
                cur.Add(b);
            }
            SplitLine(cur, hz);
        }
    }

    void SplitLine(List<Block> g, bool hz)
    {
        g = g.OrderBy(b => hz ? b.p.x : b.p.y).ToList();
        var run = new List<Block>();
        for (int i = 0; i <= g.Count; i++)
        {
            bool brk = i == g.Count || (run.Count > 0 && (hz ? g[i].p.x - run[run.Count - 1].p.x : g[i].p.y - run[run.Count - 1].p.y) > 50);
            if (brk)
            {
                if (run.Count >= (hz ? 7 : 6))
                {
                    var ln = new Line { m = run, hz = hz, c = run.Average(b => hz ? b.p.y : b.p.x), a = hz ? run[0].p.x : run[0].p.y, b = hz ? run[run.Count - 1].p.x : run[run.Count - 1].p.y };
                    lines.Add(ln);
                    foreach (var b in run) { if (!lineOf.TryGetValue(b, out var l)) lineOf[b] = l = new List<Line>(); l.Add(ln); }
                }
                run = new List<Block>();
            }
            if (i < g.Count) run.Add(g[i]);
        }
    }

    void LineClear(Line ln)
    {
        shotClears++;
        var mid = ln.hz ? new Vector2((ln.a + ln.b) / 2, ln.c) : new Vector2(ln.c, (ln.a + ln.b) / 2);
        var gold = new Color(1f, 0.85f, 0.35f);
        ClearPop(mid + new Vector2(0, -30), gold, 64 + Mathf.Min(shotClears, 5) * 8);
        int bonus = 150 * shotClears; score += bonus; comboPulse = 0.3f;
        Sfx.Play("laser", 0.7f, 1.3f + shotClears * 0.05f); Sfx.Play("combo", 0.6f, 1f + shotClears * 0.1f);
        Flash(0.15f + Mathf.Min(shotClears, 4) * 0.05f); Shake(0.25f); HitStop(0.04f);
        // golden sweep along the cleared line
        var beam = Art.Prim(PrimitiveType.Cube, fx, Vector3.zero, Vector3.one, Art.Fade(new Color(1f, 0.9f, 0.5f, 0.9f), 1.5f));
        float len = (ln.b - ln.a + 40) * K;
        beam.position = W(mid, 0.4f);
        beam.localScale = ln.hz ? new Vector3(len, 0.12f, 0.45f) : new Vector3(0.45f, 0.12f, len);
        rings.Add(new Ring { t = beam, m = beam.GetComponent<Renderer>().sharedMaterial, life = 0.45f, max = 0.45f, r0 = -1, c = new Color(1f, 0.9f, 0.5f, 0.9f) });
        for (int i = 0; i <= 10; i++) { float f = i / 10f; var q = ln.hz ? new Vector2(Mathf.Lerp(ln.a, ln.b, f), ln.c) : new Vector2(ln.c, Mathf.Lerp(ln.a, ln.b, f)); FxKit.Sparkle(W(q, 0.3f), gold, 2); }
        // shockwave chips the rows right next to it (can chain into more clears)
        Later(0.06f, () =>
        {
            foreach (var o in blocks.ToArray())
            {
                if (!o.alive || Covered(o)) continue;
                bool near = ln.hz ? Mathf.Abs(o.p.y - ln.c) < 46 && o.p.x > ln.a - 24 && o.p.x < ln.b + 24
                                  : Mathf.Abs(o.p.x - ln.c) < 46 && o.p.y > ln.a - 24 && o.p.y < ln.b + 24;
                if (near && false) Damage(o, 1);   // 2026-12-09 "blocks only break when touched or by a visible mechanic": no more chip damage on the neighbour rows
            }
        });
    }
    void Flash(float a) => flashA = Mathf.Max(flashA, a * 0.12f);   // calm: a hint of a flash, never a white-out
    Transform aimTarget, aimGrab; readonly List<Transform> pushDots = new List<Transform>(), frenzyDots = new List<Transform>(); LineRenderer band2;
    MaterialPropertyBlock mpb; static Material trailMat;
    Vector3 camBase; Material waterMat;
    readonly HashSet<Block> aimHits = new HashSet<Block>();
    Text aimCount; Image[] starPreview; float movesPulse;
    // "show" extras: slow-mo, camera punch, Duck Rush, intro card, tutorial hand, coin flights
    float introMax = 1.8f, introFit = 1f; bool introPlaced; MechCard mechCard;
    float beaconT;
    float slowTimer, camZoom, introTimer, rushTimer, popAnim, displayScore, scorePulse, bubbleTimer;
    int rushLeft, rushCoins, movesAtClear = -1;
    class Dying { public Transform t; public float life, max = 0.12f; public Vector3 s0, p0, dir, axis; public Quaternion r0; public bool topple; }
    readonly List<Dying> dying = new List<Dying>();
    class Coin { public RectTransform rt; public Vector2 from; public float life; }
    readonly List<Coin> coins = new List<Coin>();
    RectTransform introRoot, handRt; Text introTitle, introBody;
    Graphic[] introGraphics;

    // ---------- UI ----------
    RectTransform hud, feverFill, bossFill, bossBar, hintPanel, popupRoot;
    bool frenzyTut; RawImage introIcon; Image levelPlate, introPlate; Text starCap, comboRowTxt; RectTransform comboRow; RawImage comboIcon; string comboRowKey = "";
    Text movesTxt, goalsTxt, levelTxt, scoreTxt, feverTxt, streakTxt, hintTxt, comboTxt, bigTxt, bossTxt, popTitle, popBody, popStars, popReward;
    Button popA, popB, popC; float bigLife; Image[] popStarImgs; Image popHeader; Text popLevel, popProgTxt; RawImage popSad, popTear; RectTransform popStat, popProg, popProgFill;
    readonly Dictionary<string, Text> boostTxt = new Dictionary<string, Text>();
    readonly Dictionary<string, Image> boostImg = new Dictionary<string, Image>(); readonly Dictionary<string, bool> boostSkin = new Dictionary<string, bool> { { "hammer", false }, { "bomb", false }, { "moves", false } };
    readonly Dictionary<string, Text> boostBadge = new Dictionary<string, Text>(); readonly Dictionary<string, Image> boostBadgeImg = new Dictionary<string, Image>();
    readonly Dictionary<string, Image> boostDisc = new Dictionary<string, Image>(), boostGlow = new Dictionary<string, Image>(), boostPrice = new Dictionary<string, Image>();
    readonly Dictionary<string, Text> boostPriceTxt = new Dictionary<string, Text>(); readonly Dictionary<string, RawImage> boostIcon = new Dictionary<string, RawImage>();
    RectTransform boostTip, boostTipArrow; Text boostTipTxt;
    Transform aimRoot; readonly List<Transform> aimDots = new List<Transform>(); Transform aimX; LineRenderer band;

    // =====================================================================
    public void Init(Camera c, Transform canvas)
    {
        cam = c;
        BuildHud(canvas);
        hud.gameObject.SetActive(false);
    }

    // a heart is at stake from the first shot of a campaign level until it is won; leaving it any other
    // way (retry, map, a new level) spends the heart. A continue keeps playing the same attempt.
    bool lifeAtStake;
    void SettleLife() { if (lifeAtStake) { lifeAtStake = false; Lives.Lose(); } }

    public void StartLevel(int n)
    {
        SettleLife();
        if (Lives.Costs(n) && Lives.Count <= 0 && App.LivesPop != null) { App.LivesPop.Open(() => App.StartLevel(n)); return; }
        Active = true; hud.gameObject.SetActive(true);
        Build(n);
    }

    Transform tubRoot, bitRoot;
    public void Close()
    {
        SettleLife();
        Active = false; winScr?.Hide(); loseScr?.Hide(); mechCard?.Hide();
        if (hud != null) hud.gameObject.SetActive(false);
        if (tubRoot != null) tubRoot.gameObject.SetActive(false);
        ClearTags();
        if (cam != null) cam.cullingMask = 0;   // map screen: don't keep rendering the 3D bath behind the UI
        if (world != null) Destroy(world.gameObject);
        if (fx != null) Destroy(fx.gameObject);
        world = fx = null;
    }

    public void Restart() => StartLevel(level);

    // =====================================================================
    // LEVEL BUILD
    // =====================================================================
    void Build(int n)
    {
        Close(); Active = true; hud.gameObject.SetActive(true);
        level = n;
        var L = LevelLibrary.Get(n);
        Sfx.SetTrack(LevelLibrary.IsHard(n) || ((n - 1) / 10) % 2 == 1 ? 1 : 0);
        levelTip = L.hint ?? ""; levelKey = L.key ?? "";   // levels 11-20 + hard levels get the bouncier loop
        world = new GameObject("World").transform; fx = new GameObject("FX").transform;
        foreach (var bt in bits) if (bt.t) { bt.t.gameObject.SetActive(false); bitPools[bt.type].Push(bt.t); }   // debris pool persists across levels
        foreach (var w in whirls) if (w.view) Destroy(w.view.gameObject);
        foreach (var dv in dockViews) if (dv) Destroy(dv.gameObject); dockViews.Clear();
        whirls.Clear(); portals.Clear(); portalTaught = false;
        foreach (var fl in flows) { if (fl.m) Destroy(fl.m); if (fl.mesh) Destroy(fl.mesh); }
        flows.Clear();
        if (!restoring) { undoSnap = null; undoLeft = UNDO_PER_LEVEL; }
        padClock = 0; shotsTaken = 0; freeContUsed = false; rescueK = null; if (shopRoot != null) shopRoot.gameObject.SetActive(false);
        ducks.Clear(); blocks.Clear(); bumpers.Clear(); timers.Clear(); bits.Clear(); bitPool.Clear(); rings.Clear(); zaps.Clear(); dying.Clear();
        foreach (var c in coins) RecycleCoin(c.rt);
        coins.Clear(); slowTimer = camZoom = rushTimer = 0; rushLeft = rushCoins = 0; movesAtClear = -1; displayScore = 0;
        foreach (var p in pops) RecyclePop(p.t);
        pops.Clear();
        projShown = -1; starLossT = 0;
        fever = 0; frenzyReady = false; feverShown = 0; feverShownInt = -1; feverMode = 0;   // frenzy starts empty in every level: no banking it for the next one
        par3 = L.par3; par2 = L.par2;
        // soft help: every loss on a campaign level gives the next try one extra shot (max +2), cleared on a win
        helpMoves = level > LevelLibrary.Onboarding && level <= LevelLibrary.Count && fails.TryGetValue(level, out var failCnt) ? Mathf.Min(failCnt, 2) : 0;
        moves = startMoves = L.moves + helpMoves; state = "play"; moving = false; shotSmash = streak = pushes = score = 0;
        if (level > LevelLibrary.Onboarding && !LevelLibrary.IsSandbox(level) && PlayerPrefs.GetInt("ds_frenzy_tut", 0) == 0) { PlayerPrefs.SetInt("ds_frenzy_tut", 1); frenzyTut = true; }
        frenzyShot = bossKilled = rewarded = false; hardLevel = L.hard || (level >= 1 && level <= LevelLibrary.Count && LevelLibrary.Tier(level) >= 2); target = null; hint = level <= LevelLibrary.Onboarding || LevelLibrary.IsSandbox(level) ? L.hint : ""; freeze = shake = 0; drag = null;
        foreach (var kv in boostImg) if (kv.Value) kv.Value.gameObject.SetActive(level > LevelLibrary.Onboarding);
        if (starPreviewRoot != null) starPreviewRoot.gameObject.SetActive(STARS_ON && !LevelLibrary.IsSandbox(level));   // smash / sandbox levels keep no stars
        if (starCapBg != null) starCapBg.gameObject.SetActive(STARS_ON && !LevelLibrary.IsSandbox(level));   // tutorial: no boosters, just ducks and breakables

        FxKit.Clear(); ClearTags();
        cam.cullingMask = ~0;
        EnsureTub();
        tubRoot.gameObject.SetActive(true);
        // DUCK TRAY: the level's duck spots become launch DOCKS, their kinds go into the tray; every duck in the tray is one shot.
        // Parked "bait" ducks are dropped into the tub as passive billiard balls.
        docks.Clear(); traySpecials.Clear(); loaded = null; dock = 0; ClearRug();
        { int di = 0; foreach (var d in L.ducks)
            {
                var pos = new Vector2(d.x, d.y);
                if (d.bait) { var nd = NewDuck(pos, d.kind); nd.passive = true; nd.spawnT = 0.55f + di++ * 0.09f; nd.introDrop = true; continue; }
                if (!docks.Any(x => (x - pos).sqrMagnitude < 75 * 75)) docks.Add(pos);
                if (d.kind != "normal") traySpecials.Add(d.kind);
            } }
        if (docks.Count == 0) docks.Add(new Vector2(270, 810));
        SetupDockPerks();
        { float by = -1; for (int i = 0; i < docks.Count; i++) if (docks[i].y > by) { by = docks[i].y; dock = i; } }   // start at the dock nearest the player
        moves = startMoves = Mathf.Max(moves, traySpecials.Count + 1);
        BuildSeq(); BuildDocks(); LoadDuck(true);
        foreach (var d in L.blocks)
        {
            var b = new Block
            {
                type = d.type, p = new Vector2(d.x, d.y), w = d.w, h = d.h, r = d.r, rect = d.rect || d.type == "plank" || d.type == "pixel",
                dir = d.dir, color = d.color, pid = d.pid, mvCx = d.x, mvAmp = d.mvAmp, mvSp = d.mvSpeed, shelf = d.shelf,
            };
            b.hp = b.max = d.hp > 0 ? d.hp : HP(d.type);
            blocks.Add(b);
        }
        gatesFlip = false; leverCd = 0; ApplyGates();
        // planks: link screws, mark blocks under them, drop blocks overlapping screws
        var screws = blocks.Where(b => b.type == "screw").ToList();
        blocks.RemoveAll(b => b.type != "screw" && b.type != "plank" && screws.Any(s => Vector2.Distance(s.p, b.p) < s.r + 14));
        foreach (var pl in blocks.Where(b => b.type == "plank").ToList())
        {
            pl.screws = screws.Where(s => s.pid == pl.pid).ToList();
            foreach (var s in pl.screws) s.plankRef = pl;
            foreach (var b in blocks)
                if (b.type != "screw" && b.type != "plank" && Mathf.Abs(b.p.x - pl.p.x) < pl.w / 2 + 4 && Mathf.Abs(b.p.y - pl.p.y) < pl.h / 2 + 4) b.under = pl;
        }
        blocks.Sort((a, b) => (a.type == "screw" ? 0 : 1).CompareTo(b.type == "screw" ? 0 : 1));
        // one golden coin piece per level (gives coins): a reason to aim at a specific spot - not in the tutorial
        if (n > LevelLibrary.Onboarding)
        {
            var rng = new System.Random(n * 31 + 7);
            var pool = blocks.Where(b => (b.type == "cookie" || b.type == "soap" || b.type == "glass") && b.under == null).ToList();
            int golds = blocks.Any(b => b.type == "gold") ? 0 : Mathf.Min(pool.Count / 12, 1);   // one gold per level (a drifting one counts)
            for (int i = 0; i < golds; i++) { var g = pool[rng.Next(pool.Count)]; pool.Remove(g); g.type = "gold"; }
        }
        // build-in animation: blocks drop onto the water row by row
        foreach (var b in blocks) { b.appear = 0; b.delay = 0.15f + (b.p.y - TY) / TH * 0.7f + UnityEngine.Random.value * 0.08f; }
        foreach (var b in blocks) MakeView(b);
        foreach (var cb in blocks) if (cb.type == "chest" && cb.view != null) cb.tag = MakeTag("+" + CHEST_DUCKS + " VỊT", new Color(1f, 0.7f, 0.2f), true);
        if (level <= 19) foreach (var cb in blocks) if (cb.type == "ring" && cb.view != null) cb.tag = MakeTag("ĐẨY TRƯỢT", new Color(0.92f, 0.66f, 0.1f), false);
        foreach (var cb in blocks) if (cb.view != null && cb.tag == null && IsVault(cb)) cb.tag = MakeTag("KÉT ĐÁ", new Color(0.44f, 0.28f, 0.91f), false);   // the "1 left" spot reads as a target from the first frame
        // 2026-12-09 feedback "show how many hits a block takes": every multi-hit piece wears its hits-left number
        foreach (var cb in blocks) if (cb.view != null && !cb.Hard && cb.max > 1 && cb.max < 20 && cb.type != "chest") { cb.hpTag = MakeTag(cb.hp.ToString(), HpCol(cb.hp), false); cb.hpTag.localScale = Vector3.one * 0.72f; cb.hpShown = cb.hp; }
        if (level <= 16) foreach (var cb in blocks) if (cb.type == "gold" && cb.mvAmp > 0 && cb.view != null) cb.tag = MakeTag("+XU", new Color(0.95f, 0.65f, 0.1f), false);   // coins only (no more free moves)
        // water colour by chapter, always in the blue family so every block colour stands out on it (no pink / lavender water
        // that swallowed pink soap and purple bath bombs): blue -> teal -> deep blue -> turquoise; hard = deeper
        if (waterMat != null)
            waterMat.SetColor("_Shift", LevelLibrary.IsSandbox(level) || level <= 12 ? new Color(1, 1, 1, 0)
                : hardLevel ? new Color(0.25f, 0.35f, 0.8f, 0.45f)
                : level <= 18 ? new Color(0.2f, 0.66f, 0.7f, 0.5f) : level <= 25 ? new Color(0.3f, 0.5f, 0.95f, 0.35f) : new Color(0.2f, 0.72f, 0.85f, 0.35f));
        if (floorMat != null)
        {   // the bathroom tiles follow the chapter too (subtle tint, so the screen doesn't look the same for 30 levels)
            var fc = LevelLibrary.IsSandbox(level) || level <= 12 ? Color.white : hardLevel ? new Color(0.9f, 0.92f, 1f)
                   : level <= 18 ? new Color(0.9f, 1f, 0.95f) : level <= 25 ? new Color(0.92f, 0.95f, 1f) : new Color(0.93f, 0.98f, 1f);
            floorMat.color = fc; if (floorMat.HasProperty("_Color")) floorMat.SetColor("_Color", fc);
        }
        boosterBusy = false; if (boosterCo != null) { StopCoroutine(boosterCo); boosterCo = null; }
        swoop = 1f; flashA = 0; curtainA = 1f; goalTotal = GoalsLeft(); shownLeft = -1; halfShown = false; idleT = 0; hintReady = false; hintSearch = -1; bumpMoves = 0; tutKind = tutDock = false; HideHint(); shownMoves = shownScore = shownStreak = -1; levelArt = L.art; hudTick = 0; comboShown = -1; prevBest = 0;
        bossBlock = blocks.FirstOrDefault(b => b.type == "boss");
        RefreshComboLabels(); comboShownFill = comboShownGhost = -1; if (guideRoot && guideRoot.gameObject.activeSelf) { guideRoot.gameObject.SetActive(false); Time.timeScale = 1f; }
        BuildLines();
        foreach (var g in laneGuides) if (g) Destroy(g.gameObject); laneGuides.Clear();
        BuildLaneGuides(); BuildAmbient();
        foreach (var bd in L.bumpers)
        {
            var bu = new Bumper { x = bd.x, y = bd.y, w = bd.w, h = bd.h, x0 = bd.x, y0 = bd.y, amp = bd.amp, speed = bd.speed, vertical = bd.vertical };
            if (!DuckMeshArt.TryBumper(world, bd.w * K, bd.h * K, out bu.view)) bu.view = Art.Bumper(world, bd.w * K, bd.h * K); bu.view.position = W(bd.x + bd.w / 2, bd.y + bd.h / 2);
            if (bd.amp > 0)
            {   // faint rail: shows how far the sliding pad travels
                float rl = (bd.vertical ? bd.h : bd.w) + bd.amp * 2, rw = Mathf.Max(6f, Mathf.Min(bd.w, bd.h) * 0.45f);
                var rail = Art.Prim(PrimitiveType.Quad, world, W(bd.x + bd.w / 2, bd.y + bd.h / 2, 0.022f),
                    bd.vertical ? new Vector3(rw * K, rl * K, 1f) : new Vector3(rl * K, rw * K, 1f), Art.FadeShared(new Color(1f, 0.6f, 0.75f, 0.45f)), new Vector3(90, 0, 0));
                var rr = rail.GetComponent<Renderer>(); rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rr.receiveShadows = false;
            }
            bumpers.Add(bu);
        }
        foreach (var wd in L.whirls)
        {
            var w = new Whirl { p = new Vector2(wd.x, wd.y), r = wd.z };
            w.view = Art.Prim(PrimitiveType.Quad, world, W(w.p, 0.025f), new Vector3(w.r * 2 * K, w.r * 2 * K, 1f), Art.SwirlMat(), new Vector3(90, 0, 0));
            var sh = w.view.GetComponent<Renderer>(); sh.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; sh.receiveShadows = false;
            whirls.Add(w);
        }
        foreach (var fd in L.flows)
        {
            var fl = new Flow { r = new Rect(fd.x, fd.y, fd.w, fd.h), dir = new Vector2(fd.dx, fd.dy) };
            bool horiz = Mathf.Abs(fd.dx) > 0.5f;
            float along = horiz ? fd.w : fd.h, across = horiz ? fd.h : fd.w;
            fl.m = Art.Fade(new Color(1f, 1f, 1f, 0.5f)); fl.m.mainTexture = FlowTex();   // calmer current arrows fl.m.renderQueue = 2980;
            fl.tu = along / 44f; fl.tv = Mathf.Max(1, Mathf.Round(across / 44f));
            // the quad's local +x is the flow direction; texture chevrons point along +u
            float yaw = horiz ? (fd.dx > 0 ? 0 : 180) : (fd.dy > 0 ? 90 : -90);
            var q = Art.Prim(PrimitiveType.Quad, world, W(fd.x + fd.w / 2, fd.y + fd.h / 2, 0.026f), new Vector3(along * K, across * K, 1f), fl.m, new Vector3(90, yaw, 0));
            var qr = q.GetComponent<Renderer>(); qr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; qr.receiveShadows = false;
            q.GetComponent<MeshFilter>().sharedMesh = fl.Build(along); fl.Scroll(0);
            var bq = Art.Prim(PrimitiveType.Quad, world, W(fd.x + fd.w / 2, fd.y + fd.h / 2, 0.024f), new Vector3(along * K * 1.06f, across * K * 1.25f, 1f), BandMat(), new Vector3(90, yaw, 0));
            var bqr = bq.GetComponent<Renderer>(); bqr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; bqr.receiveShadows = false; bq.name = "FlowBand";
            flows.Add(fl);
        }
        int pIdx = 0;
        foreach (var pd in L.portals)
        {
            var pt = new Portal { a = new Vector2(pd.x, pd.y), b = new Vector2(pd.z, pd.w), c = pIdx++ % 2 == 0 ? new Color(1f, 0.62f, 0.3f) : new Color(0.35f, 0.82f, 1f) };
            pt.sa = PortalView(pt.a, pt.c); pt.sb = PortalView(pt.b, pt.c);
            portals.Add(pt);
        }
        if (aimRoot == null) BuildAim(); else aimVisible = true;
        MarkKeys();
        bumpTeach = level > LevelLibrary.Onboarding && ducks.Count >= 3 && PlayerPrefs.GetInt("ds_bump_tut", 0) == 0;
        if (level > LevelLibrary.Onboarding && keyName != "" && !LevelLibrary.IsSandbox(level)) hint = levelTip;
        ShowIntro(L);
        popupRoot.gameObject.SetActive(false); winScr?.Hide(); loseScr?.Hide();
        bossBar.gameObject.SetActive(L.boss);
        FitCamera(true);
        RefreshHud();
    }

    static int HP(string t)
    {
        switch (t)
        {
            case "crate": case "ice": case "vase": case "ring": return 2;
            case "plates": return 3;
            case "chest": return 3;
            case "stone": case "plank": case "gate": case "lever": return 999999;
            case "boss": return 30;
            default: return 1;
        }
    }

    Material floorMat;
    void BuildTub()
    {
        // floor outside
        var ground = Art.NewPrim(PrimitiveType.Quad);
        ground.transform.SetParent(world, false); ground.transform.position = new Vector3(0, -0.35f, 0); ground.transform.eulerAngles = new Vector3(90, 0, 0); ground.transform.localScale = new Vector3(90, 90, 1);
        // dark navy tiles: the white tub, the HUD and the bright toys stand out (the pale pink floor washed everything out)
        var gm = Art.Toon(Color.white, Art.TileTex(new Color(0.12f, 0.15f, 0.29f), new Color(0.095f, 0.115f, 0.23f)), new Vector2(22.5f, 22.5f), 0f);   // faint grout: a calm floor, not a busy grid
        ground.GetComponent<Renderer>().sharedMaterial = gm; floorMat = gm;
        // pool of cool light on the night floor: bright round the tub, falling off to dark at the screen edges
        var pool = Art.NewPrim(PrimitiveType.Quad); pool.transform.SetParent(world, false);
        pool.transform.position = new Vector3(0, -0.345f, -0.3f); pool.transform.eulerAngles = new Vector3(90, 0, 0);
        pool.transform.localScale = new Vector3(TW * K * 2.1f, TH * K * 1.9f, 1);
        var pm = Art.Fade(new Color(0.42f, 0.6f, 1f, 0.3f)); pm.mainTexture = Art.GlowTex(); pm.renderQueue = 2990;
        var pr = pool.GetComponent<Renderer>(); pr.sharedMaterial = pm; pr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; pr.receiveShadows = false;
        // soft shadow under the tub so it sits on the floor instead of floating on it
        var tubShadow = Art.NewPrim(PrimitiveType.Quad); tubShadow.transform.SetParent(world, false);
        tubShadow.transform.position = new Vector3(0.25f, -0.33f, -0.35f); tubShadow.transform.eulerAngles = new Vector3(90, 0, 0);
        tubShadow.transform.localScale = new Vector3(TW * K + 2.4f, TH * K + 2.4f, 1);
        var tsm = Art.Fade(new Color(0.01f, 0.02f, 0.06f, 0.9f)); tsm.mainTexture = Art.SoftShadowTex((TW * K + 2.4f) / (TH * K + 2.4f));
        var tsr = tubShadow.GetComponent<Renderer>(); tsr.sharedMaterial = tsm; tsr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; tsr.receiveShadows = false;
        // tub base (white porcelain)
        bool meshBoard = DuckMeshArt.TryBoard(world, OUTLINE_W);   // FBX tub + rug; water, floor and shadow stay
        var porcelain = Art.Mat(new Color(0.96f, 0.97f, 1f), 0.85f, 0, 0, 0.0025f);
        var porcelainFlat = Art.Mat(new Color(0.96f, 0.97f, 1f), 0.85f, 0, 0, 0f);
        float w = TW * K, h = TH * K, rim = 0.36f;
        if (!meshBoard) Art.Prim(PrimitiveType.Cube, world, new Vector3(0, -0.2f, 0), new Vector3(w + rim * 2, 0.3f, h + rim * 2), porcelain);
        // water
        var water = Art.NewPrim(PrimitiveType.Quad);
        water.transform.SetParent(world, false); water.transform.position = new Vector3(0, -0.04f, 0); water.transform.eulerAngles = new Vector3(90, 0, 0);
        water.transform.localScale = new Vector3(w, h, 1);
        var wm = Art.Water(Art.WaterTex(), new Vector2(TW / 260f, TH / 260f));   // animated on the GPU
        waterMat = wm;
        water.GetComponent<Renderer>().sharedMaterial = wm;
        // rim walls
        if (!meshBoard) {
        float rh = 0.5f;
        // rounded porcelain lips (capsules) along each edge
        Art.Prim(PrimitiveType.Capsule, world, new Vector3(0, rh / 2, h / 2 + rim / 2), new Vector3(rh, (w + rim * 2) / 2, rim * 1.3f), porcelain, new Vector3(0, 0, 90));
        Art.Prim(PrimitiveType.Capsule, world, new Vector3(0, rh / 2, -h / 2 - rim / 2), new Vector3(rh, (w + rim * 2) / 2, rim * 1.3f), porcelain, new Vector3(0, 0, 90));
        Art.Prim(PrimitiveType.Capsule, world, new Vector3(w / 2 + rim / 2, rh / 2, 0), new Vector3(rim * 1.3f, (h + rim * 2) / 2, rh), porcelain, new Vector3(90, 0, 0));
        Art.Prim(PrimitiveType.Capsule, world, new Vector3(-w / 2 - rim / 2, rh / 2, 0), new Vector3(rim * 1.3f, (h + rim * 2) / 2, rh), porcelain, new Vector3(90, 0, 0));
        // pastel trim along the top of the rim: gives the tub a crisp edge even without outlines (phones)
        var trim = Art.Mat(new Color(0.49f, 0.78f, 0.96f), 0.7f);
        float tl = TR * K;
        Art.Prim(PrimitiveType.Cube, world, new Vector3(0, rh + 0.005f, h / 2 + rim / 2), new Vector3(w - 2 * tl, 0.03f, 0.1f), trim);
        Art.Prim(PrimitiveType.Cube, world, new Vector3(0, rh + 0.005f, -h / 2 - rim / 2), new Vector3(w - 2 * tl, 0.03f, 0.1f), trim);
        Art.Prim(PrimitiveType.Cube, world, new Vector3(w / 2 + rim / 2, rh + 0.005f, 0), new Vector3(0.1f, 0.03f, h - 2 * tl), trim);
        Art.Prim(PrimitiveType.Cube, world, new Vector3(-w / 2 - rim / 2, rh + 0.005f, 0), new Vector3(0.1f, 0.03f, h - 2 * tl), trim);
        // rounded corner fillers (visual only)
        float cr = TR * K;
        foreach (var s in new[] { new Vector2(-1, 1), new Vector2(1, 1), new Vector2(-1, -1), new Vector2(1, -1) })
        {
            var c = new Vector3(s.x * (w / 2 - cr), 0, s.y * (h / 2 - cr));
            for (int i = 0; i <= 6; i++)
            {
                float a = i / 6f * Mathf.PI / 2;
                var dir = new Vector3(s.x * Mathf.Cos(a), 0, s.y * Mathf.Sin(a));
                // fill the corner outside the arc with porcelain blocks
                var pos = c + dir * (cr + 0.12f);
                Art.Prim(PrimitiveType.Cylinder, world, pos + Vector3.up * 0.2f, new Vector3(0.36f, 0.25f, 0.36f), porcelainFlat);
            }
            Art.Prim(PrimitiveType.Cube, world, new Vector3(s.x * (w / 2 - cr * 0.3f), 0.2f, s.y * (h / 2 - cr * 0.3f)), new Vector3(cr * 0.6f, 0.5f, cr * 0.6f), porcelainFlat);
            // soap foam clusters in the corners
            var foam = Art.Mat(new Color(1f, 1f, 1f), 0.9f);
            var fc = new Vector3(s.x * (w / 2 - 0.35f), 0.02f, s.y * (h / 2 - 0.35f));
            for (int i = 0; i < 6; i++)
            {
                var o = new Vector3(UnityEngine.Random.Range(-0.3f, 0.3f), 0, UnityEngine.Random.Range(-0.3f, 0.3f));
                float sz = UnityEngine.Random.Range(0.12f, 0.26f);
                Art.Prim(PrimitiveType.Sphere, world, fc + o, new Vector3(sz, sz * 0.6f, sz), foam);
            }
        }
        // chrome faucet on the top rim
        var chrome = Art.Mat(new Color(0.86f, 0.9f, 0.96f), 1f, 1, 0, 0.003f);
        float zt = h / 2 + rim / 2;
        Art.Prim(PrimitiveType.Cylinder, world, new Vector3(0, 0.6f, zt), new Vector3(0.28f, 0.2f, 0.28f), chrome);
        Art.Prim(PrimitiveType.Capsule, world, new Vector3(0, 0.82f, zt - 0.3f), new Vector3(0.16f, 0.36f, 0.16f), chrome, new Vector3(90, 0, 0));
        Art.Prim(PrimitiveType.Cylinder, world, new Vector3(0, 0.72f, zt - 0.62f), new Vector3(0.14f, 0.08f, 0.14f), chrome);
        foreach (int sx in new[] { -1, 1 })
        {
            Art.Prim(PrimitiveType.Cylinder, world, new Vector3(sx * 0.55f, 0.62f, zt), new Vector3(0.16f, 0.12f, 0.16f), chrome);
            Art.Prim(PrimitiveType.Sphere, world, new Vector3(sx * 0.55f, 0.78f, zt), new Vector3(0.24f, 0.12f, 0.24f), Art.Mat(sx < 0 ? new Color(1f, 0.45f, 0.45f) : new Color(0.45f, 0.7f, 1f), 0.9f, 0, 0, 0.003f));
        }
        // soap bar on the right rim
        Art.Prim(PrimitiveType.Capsule, world, new Vector3(w / 2 + rim / 2, 0.62f, h * 0.18f), new Vector3(0.3f, 0.22f, 0.22f), Art.Mat(new Color(1f, 0.72f, 0.82f), 0.9f, 0, 0, 0.003f), new Vector3(90, 0, 90));
        }
        // deeper-looking water toward the walls
        if (!App.Mobile) {
        var depth = Art.NewPrim(PrimitiveType.Quad);
        depth.transform.SetParent(world, false); depth.transform.position = new Vector3(0, -0.03f, 0); depth.transform.eulerAngles = new Vector3(90, 0, 0);
        depth.transform.localScale = new Vector3(w, h, 1);
        var dm = Art.Fade(Color.white); dm.mainTexture = Art.EdgeShadeTex(w / h); depth.GetComponent<Renderer>().sharedMaterial = dm;
        depth.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        }
        BuildDecor(w, h, rim);
    }

    // bathroom props around the tub (baked into one mesh -> 1 draw call)
    static Texture2D rugDots;
    static Texture2D RugDotsTex()
    {   // stadium-shaped field of small dots in offset rows; transparent elsewhere
        if (rugDots != null) return rugDots;
        const int W = 620, H = 164; float R = H / 2f;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[W * H];
        const float step = 34f, dotR = 5.5f, margin = 18f;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float cx = Mathf.Clamp(x, R, W - R), dx = x - cx, dy = y - R;
                bool inside = dx * dx + dy * dy < (R - margin) * (R - margin);
                float a = 0f;
                if (inside)
                {
                    int row = Mathf.RoundToInt(y / step); float ox = (row % 2) * step * 0.5f;
                    float gx = Mathf.Round((x - ox) / step) * step + ox, gy = row * step;
                    float d = Mathf.Sqrt((x - gx) * (x - gx) + (y - gy) * (y - gy));
                    a = Mathf.Clamp01(dotR + 0.8f - d);
                }
                px[y * W + x] = new Color(1, 1, 1, a);
            }
        tex.SetPixels(px); tex.Apply();
        return rugDots = tex;
    }

    void BuildDecor(float w, float h, float rim)
    {
        var root = Art.Root("Decor", world);
        float top = h / 2 + rim + 1.0f, bottom = -h / 2 - rim - 1.3f;
        if (DuckMeshArt.IsMesh(world.Find("BoardMesh")))
        {   // Board.fbx's rug is only a rim: fill it with a lavender mat so the waiting ducks pop (shelf left out: the FRENZY bar covers it)
            var fill = Art.Mat(new Color(0.7f, 0.88f, 1f), 0.25f);   // soft sky blue: same family as the water + navy HUD, yellow ducks pop on it
            Art.Prim(PrimitiveType.Cube, root, new Vector3(0, -0.29f, bottom), new Vector3(5.7f, 0.06f, 2.06f), fill);
            foreach (float x in new[] { -2.85f, 2.85f }) Art.Prim(PrimitiveType.Cylinder, root, new Vector3(x, -0.29f, bottom), new Vector3(2.06f, 0.03f, 2.06f), fill);
            Art.Bake(root, "rugfill", 0.25f, 0f);
            foreach (var r in root.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
                // toon light + contact darkening left the mat a dull blue-grey: a little self-light keeps it a clean sky blue
                if (rugLitMat == null) { rugLitMat = new Material(r.sharedMaterial); rugLitMat.SetColor("_Emission", new Color(0.1f, 0.13f, 0.16f)); if (rugLitMat.HasProperty("_Ground")) rugLitMat.SetFloat("_Ground", 0); }
                r.sharedMaterial = rugLitMat; }   // the pool rim's shadow turned the mat grey
            // soft white polka dots on the mat (alpha texture shaped like the rug, so the round ends get dots too)
            var dots = Art.NewPrim(PrimitiveType.Quad); dots.name = "RugDots"; dots.transform.SetParent(root, false);
            dots.transform.position = new Vector3(0, -0.255f, bottom); dots.transform.eulerAngles = new Vector3(90, 0, 0); dots.transform.localScale = new Vector3(7.76f, 2.06f, 1f);
            var dm = Art.Fade(new Color(0.5f, 0.74f, 1f, 0.55f)); dm.mainTexture = RugDotsTex();   // soft sky-blue dots: white ones vanished on the light mat dm.renderQueue = 2990;
            var dr = dots.GetComponent<Renderer>(); dr.sharedMaterial = dm; dr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; dr.receiveShadows = false;
            rugZ = bottom; return;
        }
        // calm bath rug: one soft neutral colour, rounded ends, no pattern (it is the stage for the waiting ducks)
        var mat = Art.Mat(new Color(0.93f, 0.9f, 0.86f), 0.2f);
        var edge = Art.Mat(new Color(0.84f, 0.8f, 0.76f), 0.2f);
        // narrower than the tub so its round ends never get cut off on tall phones
        Art.Prim(PrimitiveType.Cube, root, new Vector3(0, -0.32f, bottom), new Vector3(5.4f, 0.1f, 2.2f), edge);
        foreach (float x in new[] { -2.7f, 2.7f }) Art.Prim(PrimitiveType.Cylinder, root, new Vector3(x, -0.32f, bottom), new Vector3(2.2f, 0.05f, 2.2f), edge);
        Art.Prim(PrimitiveType.Cube, root, new Vector3(0, -0.28f, bottom), new Vector3(5.2f, 0.12f, 2.0f), mat);
        foreach (float x in new[] { -2.6f, 2.6f }) Art.Prim(PrimitiveType.Cylinder, root, new Vector3(x, -0.28f, bottom), new Vector3(2.0f, 0.065f, 2.0f), mat);
        // plain shelf behind the faucet
        rugZ = bottom;
        Art.Bake(root, "decor", 0.5f, OUTLINE_W);
    }

    // Build the templates of the common block + duck kinds one per frame right after boot,
    // so entering a level never has to build them mid-transition.
    void EnsureTub()
    {
        if (tubRoot == null)
        {
            var saved = world; world = tubRoot = new GameObject("Tub").transform; BuildTub(); world = saved;
            // pre-create debris chunks once so the first big smash doesn't instantiate them mid-explosion
            bitRoot = Art.Root("Debris", tubRoot);
            foreach (var (pt, cnt) in new[] { (PrimitiveType.Cube, App.Mobile ? 40 : 100), (PrimitiveType.Sphere, 12), (PrimitiveType.Cylinder, 16) })
            {
                if (!bitPools.TryGetValue(pt, out var pool)) bitPools[pt] = pool = new Stack<Transform>();
                for (int i = 0; i < cnt; i++)
                {
                    var tr = Art.Prim(pt, bitRoot, Vector3.zero, Vector3.one * 0.1f, Art.Mat(Color.white, 0.4f));
                    DuckMeshArt.SwapDebris(tr, pt);
                    var rr = tr.GetComponent<Renderer>(); rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rr.receiveShadows = false;
                    tr.gameObject.SetActive(false); pool.Push(tr);
                }
            }
        }
    }

    public System.Collections.IEnumerator Prewarm()
    {
        yield return null;
        if (tubRoot == null) { EnsureTub(); if (!Active) tubRoot.gameObject.SetActive(false); }
        var specs = new List<Block>
        {
            new Block { type = "glass", r = 16 }, new Block { type = "soap", r = 16 }, new Block { type = "vase", r = 17 },
            new Block { type = "plates", r = 17 }, new Block { type = "bathbomb", r = 17 }, new Block { type = "gold", r = 16 },
            new Block { type = "tnt", r = 17 }, new Block { type = "screw", r = 12 }, new Block { type = "ring", r = 20 }, new Block { type = "ice", r = 16 },
            new Block { type = "stone", rect = true, w = 36, h = 36 }, new Block { type = "chest", rect = true, w = 50, h = 40 },
            new Block { type = "domino", rect = true, w = 10, h = 32 }, new Block { type = "domino", rect = true, w = 32, h = 10 },
            new Block { type = "laser", r = 16, dir = "h" }, new Block { type = "laser", r = 16, dir = "v" },
        };
        foreach (var b in specs)
        {
            yield return null;
            var saved = world; world = TplRoot; MakeView(b); if (b.view) Destroy(b.view.gameObject); world = saved;
        }
        foreach (var k in new[] { "normal", "heavy", "bomb", "zap" })
        {
            yield return null;
            var saved = world; world = TplRoot; var d = new Duck { kind = k }; BuildDuckView(d); if (d.view) Destroy(d.view.gameObject); world = saved;
        }
    }

    // stable per position: the same level always shows the same mix of sponges / bottles / cups
    static int LookVariant(Block b)
    {
        int n = Art.IsToy(b.type) ? 0 : DuckMeshArt.VariantCount(b.type); if (n == 0) return 0;
        unchecked
        {   // integer hash of the grid position, mixed so neighbours on a regular grid still spread over all shapes
            uint h = (uint)Mathf.RoundToInt(b.p.x) * 374761393u + (uint)Mathf.RoundToInt(b.p.y) * 668265263u;
            h = (h ^ (h >> 13)) * 1274126177u; h ^= h >> 16;
            return (int)(h % (uint)(n + 1));   // 0 = the original shape
        }
    }
    // pixel-art bricks: three faint brightness steps by position, so a picture of one colour reads as bricks, not a flat sheet
    // (only 3 steps: a few extra shared materials, batching stays intact)
    static int PixelShade(Block b)
    {
        unchecked { uint h = (uint)Mathf.RoundToInt(b.p.x) * 2246822519u + (uint)Mathf.RoundToInt(b.p.y) * 3266489917u; h ^= h >> 15; h *= 668265263u; h ^= h >> 13; return (int)(h % 3u); }
    }
    static Color PixelTint(Block b)
    {
        float k = PixelShade(b) == 0 ? 0.95f : PixelShade(b) == 1 ? 1f : 1.05f;
        var c = b.color; return new Color(Mathf.Clamp01(c.r * k), Mathf.Clamp01(c.g * k), Mathf.Clamp01(c.b * k), c.a);
    }
    Transform BuildBlockArt(Block b, Transform parent)
    {
        float d = b.r * 2 * K; Transform v = null;
        if (Art.IsToy(b.type)) return Art.Toy(parent, b.type, d, b.w * K, b.h * K);   // 2026-12-08: one plain shaded toy style for every breakable
        if (DuckMeshArt.TryBlock(b.type, d, b.w * K, b.h * K, b.dir, b.type == "pixel" ? PixelTint(b) : b.color, parent, out v, LookVariant(b))) return v;   // FBX prop
        switch (b.type)
        {
            case "cookie": v = Art.Cookie(parent, d); break;
            case "gold": v = Art.GoldCookie(parent, d); break;
            case "glass": v = Art.Glass(parent, d); break;
            case "vase": v = Art.Vase(parent, d); break;
            case "soap": v = Art.Soap(parent, d); break;
            case "plates": v = Art.Plates(parent, d); break;
            case "bathbomb": v = Art.BathBomb(parent, d); break;
            case "ring": v = Art.FloatRing(parent, d); break;
            case "domino": v = Art.Domino(parent, b.w * K, b.h * K); break;
            case "ice": v = Art.Ice(parent, d); break;
            case "crate": v = Art.Crate(parent, b.w * K, b.h * K); break;
            case "chest": v = Art.Chest(parent, b.w * K, b.h * K); break;
            case "tnt": v = Art.Tnt(parent, d); break;
            case "stone": v = Art.Stone(parent, b.w * K, b.h * K); break;
            case "gate": v = Art.Gate(parent, b.w * K, b.h * K, b.dir == "b"); break;
            case "lever": v = Art.Lever(parent, d); break;
            case "laser": v = Art.Laser(parent, d, b.dir == "h"); break;
            case "screw": v = Art.Screw(parent, d); break;
            case "plank": v = Art.Plank(parent, b.w * K, b.h * K); break;
            case "pixel": v = Art.Pixel(parent, b.w * K, b.color); break;
            default: v = Art.Boss(parent, d); break;
        }
        return v;
    }

    void MakeView(Block b)
    {
        MakeViewInner(b); if (!b.view) return;
        var fs = b.view.GetComponentsInChildren<Renderer>(true).Where(r => r.name == "Face").ToArray();
        if (b.type == "boss") b.faces = fs; else { foreach (var f in fs) f.enabled = false; b.faces = null; }   // calm board: only the boss has a face
    }
    void MakeViewInner(Block b)
    {
        // one shared mesh per block kind (instanced), one template per kind (cloned)
        string key = b.type + "_" + Mathf.RoundToInt(b.r * 2) + "_" + Mathf.RoundToInt(b.w) + "x" + Mathf.RoundToInt(b.h) + "_v" + LookVariant(b)
                     + (b.type == "pixel" ? ColorUtility.ToHtmlStringRGB(b.color) + "s" + PixelShade(b) : "") + (b.type == "laser" || b.type == "gate" ? b.dir : "");
        b.view = Spawn(key, parent =>
        {
            var v = BuildBlockArt(b, parent);
            float outline = OUTLINE_W;   // one ink width for every toy, PC and phone alike   // thin silhouette: blocks read apart in a crowd (desktop; phones skip outlines)
            float gloss = b.type == "screw" ? 0.9f : b.type == "chest" ? 0.7f : 0.4f;
            if (!DuckMeshArt.IsMesh(v))   // FBX props carry their own vertex colours: no Bake
            {
                Art.Bake(v, key, gloss, outline, "Spark", "IceShell", "Arrow", "Glow", "Plate1", "Plate2", "Plate3", "Body");
                if (b.type == "plates")   // each plate: one baked, instanced mesh
                    for (int i = 1; i <= 3; i++) { var pc = v.Find("Plate" + i); if (pc) Art.Bake(pc, "plate_" + Mathf.RoundToInt(b.r * 2), 0.9f, OUTLINE_W); }
            }
            if (App.Mobile) foreach (var r in v.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
            if (b.type != "pixel" && b.type != "plank" && b.type != "screw" && (b.type != "domino" || App.Mobile))   // phones have no realtime shadows: dominoes get the blob too
            {   // soft contact shadow on the water: blocks sit IN the bath instead of hovering, and read apart from the caustics
                if (contactMat == null) { contactMat = Art.Fade(new Color(0.06f, 0.1f, 0.3f, 0.34f)); contactMat.mainTexture = BlobTex(); }
                float sx = (b.rect ? b.w : b.r * 2) * K * 1.45f, sz = (b.rect ? b.h : b.r * 2) * K * 1.45f;
                var sh = Art.Prim(PrimitiveType.Quad, v, new Vector3(0.04f, 0.015f, -0.04f), new Vector3(sx, sz, 1f), contactMat, new Vector3(90, 0, 0));
                sh.name = "Contact"; var sr = sh.GetComponent<Renderer>(); sr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; sr.receiveShadows = false;
            }
            if (b.type == "pixel")
            {   // sticker backing: a white disc a bit wider than the cell; the discs of a picture merge into one smooth,
                // rounded outline, so the picture reads as a sticker instead of a stair-stepped ("răng cưa") cut-out
                if (stickerMat == null) { stickerMat = Art.Fade(new Color(1f, 0.99f, 0.95f, 0.95f)); stickerMat.mainTexture = DiscTex(); stickerMat.renderQueue = 2980; }
                float sd = Mathf.Max(b.w, b.h) * K * 2.3f;
                var st = Art.Prim(PrimitiveType.Quad, v, new Vector3(0, 0.01f, 0), new Vector3(sd, sd, 1f), stickerMat, new Vector3(90, 0, 0));
                st.name = "Sticker"; var str = st.GetComponent<Renderer>(); str.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; str.receiveShadows = false;
            }
            return v;
        }, world);
        b.view.position = W(b.p);
        // toys read bigger than their hit circles: the board is the heart of the game
        float vis = b.type == "pixel" ? 1.06f : b.type == "stone" ? 1.08f : b.type == "plank" || b.type == "screw" || b.type == "domino" || b.type == "boss" ? 1f : 1.1f;   // was 1.16: a hair smaller so dense boards get a little gap between props
        b.view.localScale *= vis;
        b.baseScale = b.view.localScale;
        b.rends = b.view.GetComponentsInChildren<Renderer>().Where(r => r.sharedMaterial != null && r.sharedMaterial.HasProperty("_Emission")).ToArray();
        AddPips(b);
    }

    // ---------- hit-count pips: one dark dot per hit still needed, floating above multi-hit blocks ----------
    static Material pipMat, pipTrayMat, contactMat, stickerMat, rugLitMat;
    // crisp anti-aliased disc (alpha), for the pixel-picture sticker backing
    static Texture2D discTex;
    // AMBIENT: a few soap bubbles drift on the water, swell and pop (pure decoration: no collision, ~7 quads)
    class AmbBub { public Transform t; public Vector2 p, v; public float age, life, size; }
    readonly List<AmbBub> ambBubs = new List<AmbBub>();
    static Material ambMat; static Texture2D bubTex;
    static Texture2D BubbleTex()
    {
        if (bubTex != null) return bubTex;
        const int n = 64; bubTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            var q = new Vector2(x + 0.5f - n / 2f, y + 0.5f - n / 2f) / (n / 2f); float d = q.magnitude;
            float body = Mathf.Clamp01((0.96f - d) * 20f);                       // soft disc edge
            float rim = Mathf.Clamp01(1f - Mathf.Abs(d - 0.84f) * 9f);            // bright thin rim
            float hi = Mathf.Clamp01(1f - (q - new Vector2(-0.36f, 0.36f)).magnitude * 5f);   // glint, top-left
            px[y * n + x] = new Color(1, 1, 1, body * Mathf.Clamp01(0.2f + rim * 0.8f + hi * 0.95f));
        }
        bubTex.SetPixels(px); bubTex.Apply(); return bubTex;
    }
    void SpawnBub(AmbBub b, bool anyAge)
    {
        for (int tries = 0; tries < 14; tries++)
        {   // open water only: never on top of a prop
            b.p = new Vector2(UnityEngine.Random.Range(TX + 40, TX + TW - 40), UnityEngine.Random.Range(TY + 40, TY + TH - 60));
            if (!NearProp(b.p, 46f)) break;
        }
        float a = UnityEngine.Random.Range(0f, Mathf.PI * 2); b.v = new Vector2(Mathf.Cos(a), Mathf.Sin(a)) * UnityEngine.Random.Range(4f, 10f);
        b.life = UnityEngine.Random.Range(5f, 9f); b.age = anyAge ? UnityEngine.Random.Range(0f, b.life) : 0f; b.size = UnityEngine.Random.Range(0.26f, 0.42f);
    }
    bool NearProp(Vector2 p, float d)
    {
        for (int i = 0; i < blocks.Count; i++)
        {
            var bl = blocks[i]; if (!bl.alive) continue;
            float rr = d + (bl.rect ? Mathf.Max(bl.w, bl.h) * 0.5f : bl.r);
            if ((bl.p - p).sqrMagnitude < rr * rr) return true;
        }
        return false;
    }
    void BuildAmbient()
    {
        foreach (var b in ambBubs) if (b.t) Destroy(b.t.gameObject); ambBubs.Clear();
        if (ambMat == null) { ambMat = Art.Fade(new Color(1f, 1f, 1f, 0.8f)); ambMat.mainTexture = BubbleTex(); ambMat.renderQueue = 2970; }
        for (int i = 0; i < 7; i++)
        {
            var q = Art.NewPrim(PrimitiveType.Quad); q.name = "AmbBubble"; q.transform.SetParent(world, false);
            q.transform.eulerAngles = new Vector3(90, 0, 0);
            var r = q.GetComponent<Renderer>(); r.sharedMaterial = ambMat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
            var b = new AmbBub { t = q.transform }; SpawnBub(b, true); ambBubs.Add(b);
        }
    }
    void UpdateAmbient(float dt)
    {
        for (int i = 0; i < ambBubs.Count; i++)
        {
            var b = ambBubs[i]; if (!b.t) continue;
            b.age += dt; if (b.age >= b.life) SpawnBub(b, false);
            if (b.age < b.life * 0.92f && (i + Time.frameCount) % 8 == 0 && NearProp(b.p, 34f)) b.age = b.life * 0.92f;   // drifted into a prop (or one slid over it): pop
            if (b.age < b.life * 0.92f && moving) for (int dk = 0; dk < ducks.Count; dk++) if ((ducks[dk].p - b.p).sqrMagnitude < 32f * 32f) { b.age = b.life * 0.92f; FxKit.PopFlash(W(b.p, 0.05f), 0.3f); Sfx.Play("pop", 0.25f, 1.6f); break; }   // a duck swims through it: pop
            b.p += b.v * dt; if (b.p.x < TX + 30 || b.p.x > TX + TW - 30) b.v.x = -b.v.x; if (b.p.y < TY + 30 || b.p.y > TY + TH - 40) b.v.y = -b.v.y;
            float k = b.age / b.life;   // swell in, hold, quick pop out
            float s = k < 0.2f ? Mathf.SmoothStep(0, 1, k / 0.2f) : k > 0.92f ? Mathf.Lerp(1.15f, 0f, (k - 0.92f) / 0.08f) : 1f + 0.04f * Mathf.Sin(b.age * 3f + i);
            b.t.position = W(b.p, 0.02f); b.t.localScale = Vector3.one * (b.size * s);
        }
    }
    static Texture2D DiscTex()
    {
        if (discTex != null) return discTex;
        const int n = 64; discTex = new Texture2D(n, n, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[n * n];
        for (int y = 0; y < n; y++) for (int x = 0; x < n; x++)
        {
            float d = new Vector2(x + 0.5f - n / 2f, y + 0.5f - n / 2f).magnitude / (n / 2f);
            px[y * n + x] = new Color(1, 1, 1, Mathf.Clamp01((0.98f - d) * 24f));
        }
        discTex.SetPixels(px); discTex.Apply(); return discTex;
    }
    float lastBreakRing = -9f;
    // round soft blob (radial falloff) for contact shadows
    static Texture2D BlobTex()
    {
        const int S = 64; var t = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[S * S];
        for (int y = 0; y < S; y++) for (int x = 0; x < S; x++)
        {
            float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
            float a = Mathf.Clamp01(1 - r); px[y * S + x] = new Color(1, 1, 1, a * a * (3 - 2 * a));
        }
        t.SetPixels(px); t.Apply(); return t;
    }
    void AddPips(Block b)
    {
        if (b.Hard || b.type == "boss" || b.max <= 1 || b.max > 6) return;
        // HP bar: white bars on a dark navy tray - reads on every block colour (the old coral bars vanished on orange vases
        // and looked like a pink bow); a lost hit leaves an empty dark slot, like a health bar
        if (pipMat == null) pipMat = Art.Mat(new Color(1f, 0.72f, 0.12f), 0.8f, 0, 0.3f, 0f);   // gold bars on navy = the UI's own HP-meter colours (white bars on white plates read as teeth)
        if (pipTrayMat == null) pipTrayMat = Art.Mat(new Color(1f, 0.98f, 0.93f), 0.4f, 0, 0.5f, 0f);   // cream pill, no ink: a dark tray + gold bars read as sunglasses on every prop
        float top = b.type == "plates" ? 0.5f : b.type == "chest" ? 1.15f : b.type == "crate" ? 1.0f : 1.02f;
        // rounded pill tray (a hard cube read as a black-edged brick); bars stay flat - round pips read as eyes/sunglasses
        float zOff = 0f;
        var tray = Art.Prim(PrimitiveType.Capsule, b.view, new Vector3(0, top - 0.012f, zOff), new Vector3(0.04f, (b.max * 0.19f + 0.12f) / 2f, 0.12f), pipTrayMat, new Vector3(0, 0, 90));
        tray.name = "PipTray"; { var tr = tray.GetComponent<Renderer>(); tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; tr.receiveShadows = false; }
        var root = Art.Root("Pips", b.view); root.localPosition = new Vector3(0, top + 0.006f, zOff);
        for (int i = 0; i < b.max; i++)
        {
            // HP shown as a short row of flat bars (round white dots read as "eyes" on every block)
            var pip = Art.Prim(PrimitiveType.Cube, root, new Vector3((i - (b.max - 1) / 2f) * 0.19f, 0, 0), new Vector3(0.15f, 0.05f, 0.06f), pipMat);
            pip.name = "Pip" + i; var r = pip.GetComponent<Renderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
        }
        b.pips = root;
    }
    static void UpdatePips(Block b)
    {
        if (b.pips == null) return;
        for (int i = 0; i < b.pips.childCount; i++) b.pips.GetChild(i).gameObject.SetActive(i < b.hp);
    }

    Duck NewDuck(Vector2 p, string kind)
    {
        var d = new Duck { p = p, kind = kind, special = kind == "rocket" || kind == "rainbow" };
        BuildDuckView(d);
        ducks.Add(d);
        return d;
    }

    void BuildDuckView(Duck d)
    {
        if (d.view) Destroy(d.view.gameObject);
        d.eyes = null;
        d.r = d.kind == "heavy" ? 20 : 17;
        string kind = d.kind;
        d.view = Spawn("duck_" + kind, parent =>
        {
            if (!DuckMeshArt.TryDuck(parent, kind, OUTLINE_W, out var v, out _))   // FBX duck (ducksmashmesh); falls back to the primitive duck
                Art.Bake(v.Find("Body"), "duck_" + kind, kind == "heavy" ? 0.95f : 0.85f, OUTLINE_W, App.Mobile ? new[] { "Spark" } : new[] { "Spark", "Eye" });   // thin, soft ink: glossy toy look
            if (App.Mobile)
            {   // no realtime shadows on phones: a soft dark disc under the duck instead
                foreach (var r in v.GetComponentsInChildren<Renderer>(true)) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
                Art.Prim(PrimitiveType.Cylinder, v, new Vector3(0.08f, 0.012f, -0.06f), new Vector3(1.05f, 0.004f, 1.05f), Art.FadeShared(new Color(0.12f, 0.2f, 0.4f, 0.28f))).name = "Blob";
            }
            return v;
        }, world);
        d.body = d.view.Find("Body"); d.ring = d.view.Find("Ring"); d.ringCol = Color.clear;
        d.view.localScale = Vector3.one * d.r * 2 * K * DUCK_VIS;
        d.view.position = W(d.p);
        // water streak behind a fast duck
        if (trailMat == null) trailMat = new Material(Shader.Find("Sprites/Default"));
        var tg = new GameObject("Trail"); tg.transform.SetParent(d.view, false); tg.transform.localPosition = new Vector3(0, 0.15f, -0.2f);
        var tr = tg.AddComponent<TrailRenderer>(); tr.sharedMaterial = trailMat; tr.time = 0.28f; tr.minVertexDistance = 0.08f;
        tr.widthCurve = new AnimationCurve(new Keyframe(0, 0.42f), new Keyframe(1, 0f)); tr.numCapVertices = 2;
        tr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; tr.receiveShadows = false;
        var top = d.kind == "rocket" ? new Color(1f, 0.7f, 0.25f, 0.85f) : d.kind == "rainbow" ? new Color(1f, 0.6f, 0.9f, 0.8f) : new Color(1f, 1f, 1f, 0.6f);
        var g = new Gradient(); g.SetKeys(new[] { new GradientColorKey(top, 0), new GradientColorKey(Color.white, 1) }, new[] { new GradientAlphaKey(top.a, 0), new GradientAlphaKey(0, 1) });
        tr.colorGradient = g; tr.emitting = false; d.trail = tr;
    }

    // turn a duck into another kind with a little "poof" (special hatch / special used up)
    void SetKind(Duck d, string kind, bool special)
    {
        d.kind = kind; d.special = special; d.spent = false; d.charged = true;
        BuildDuckView(d);
        d.squash = 0.25f; FxKit.Smoke(W(d.p), 0.6f, 6); FxKit.Sparkle(W(d.p), Color.white, 8);
    }

    // =====================================================================
    // UPDATE
    // =====================================================================
    void Update()
    {
        if (!Active) return;
        FitCamera(false);
        float rdt = Mathf.Min(Time.unscaledDeltaTime, 0.033f) * (Time.timeScale > 0 ? 1 : 0);
        UpdateShow(rdt);
        HandleInput();
        slowTimer = Mathf.Max(0, slowTimer - rdt);
        Tick(Mathf.Min(Time.deltaTime, 0.033f) * (slowTimer > 0 ? 0.3f : 1f));
    }

    // ---------- debug hooks (used for automated testing via MCP) ----------
    public void DebugShoot(int duckIndex, float vx, float vy) { mechCard?.Hide(); introTimer = 0; introRoot.gameObject.SetActive(false); if (state == "play" && !moving && loaded != null) Launch(loaded, new Vector2(vx, vy)); }
    public int DebugDockCount => docks.Count;
    public int DebugKindCount => 1;   // fixed duck line: nothing to choose
    public void DebugChoose(int dockIdx, int kindIdx)
    {
        if (state != "play" || moving) return;
        var ks = TrayKinds(); if (ks.Count > 0) ChooseKind(ks[Mathf.Clamp(kindIdx, 0, ks.Count - 1)]);
        MoveToDock(Mathf.Clamp(dockIdx, 0, docks.Count - 1)); if (loaded != null) loaded.spawnT = 0;
    }
    public void DebugRun(float seconds) { for (float s = 0; s < seconds; s += 1 / 60f) Tick(1 / 60f); }
    public string DebugInfo() => $"lvl {level} state {state} moves {moves} moving {moving} goals {GoalsLeft()} smash {shotSmash} ducks {ducks.Count} fever {fever:0} streak {streak}";
    public int DebugDuckCount => ducks.Count;
    public Vector2 DebugDuckPos(int i) => loaded != null ? loaded.p : ducks[Mathf.Min(i, ducks.Count - 1)].p;
    public Vector2 DebugRandomTarget() { var a = blocks.Where(b => b.alive && !Covered(b) && !b.Hard).ToList(); return a.Count == 0 ? new Vector2(270, 300) : a[UnityEngine.Random.Range(0, a.Count)].p; }
    public bool DebugMoving => moving;
    public float DebugMaxSpeed => MAX_SPEED; public float DebugLastScore;
    // "smart" test bot: the same search the in-game hint uses, over a finer fan of angles
    public static float DebugSeeFar;   // bot only: lets the shot search follow long bank shots (the player's aim line is unchanged)
    public Vector3 DebugBestShot(int angles = 48)
    {
        float best = -1; int bd = 0; Vector2 bdir = Vector2.up;
        for (int i = 0; i < ducks.Count; i++)
        {
            if (ducks[i].clone || ducks[i] != loaded) continue;
            for (int k = 0; k < angles; k++)
            {
                float a = (k * 360f / angles - 180f) * Mathf.Deg2Rad; var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                float sc = PredictShot(ducks[i], dir, null) + UnityEngine.Random.value * 0.5f;
                if (sc > best) { best = sc; bd = i; bdir = dir; }
            }
        }
        DebugLastScore = best; return new Vector3(bd, bdir.x, bdir.y);
    }
    public string DebugState => state;
    // planning bot: the N best directions from the loaded duck (distinct by >= 6 deg), and a free "try it and take it back"
    public List<Vector2> DebugTopShots(int angles, int k)
    {
        var res = new List<Vector2>(); if (loaded == null) return res;
        var all = new List<(float s, Vector2 dir)>();
        for (int i = 0; i < angles; i++) { float a = (i * 360f / angles - 180f) * Mathf.Deg2Rad; var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a)); all.Add((PredictShot(loaded, dir, null), dir)); }
        all.Sort((x, y) => y.s.CompareTo(x.s));
        foreach (var c in all) { if (res.Count >= k) break; if (res.Exists(r => Vector2.Angle(r, c.dir) < 6f)) continue; res.Add(c.dir); }
        return res;
    }
    public bool DebugUndo() { if (undoSnap == null || state != "play" || moving) return false; int keep = undoLeft; undoLeft = 99; UndoShot(); undoLeft = keep; return true; }
    public int DebugGoals => GoalsLeft();
    public int DebugMoves => moves;

    // ---------- switch gates (2026-12-10 puzzle pass: shot ORDER matters) ----------
    // "a" gates start up (solid), "b" gates start down (ducks swim over them). Any touch on a lever swaps every gate.
    bool gatesFlip, leverUsed; float leverCd;
    void ApplyGates() { foreach (var b in blocks) if (b.type == "gate") b.open = gatesFlip ? b.dir != "b" : b.dir == "b"; }
    void FlipGates(Block lever)
    {
        gatesFlip = !gatesFlip; ApplyGates();
        Sfx.Play("click", 0.9f, 0.7f); Sfx.Play("boing", 0.5f, 0.6f); Shake(0.12f);
        PopText("ĐỔI CỔNG!", lever.p + new Vector2(0, -44), new Color(1f, 0.85f, 0.3f), 44);
        if (!keySolved && keyType == "lever" && state == "play") { keySolved = true; keyPts.Clear(); hint = ""; }
    }
    void GateViews(float dt)
    {
        foreach (var b in blocks)
        {
            if (b.type != "gate" || b.view == null) continue;
            var body = b.view.Find("Body"); if (body == null) continue;
            var sc = body.localScale; float k = Mathf.MoveTowards(sc.z, b.open ? 0.22f : 1f, dt * 6f); body.localScale = new Vector3(1f, k, k);   // top-down camera: a lowered gate reads as a thin line in its slot
        }
    }

    void Tick(float dt)
    {
        t += dt;
        if (leverCd > 0) leverCd -= dt;
        GateViews(dt);
        if (freeze > 0) freeze -= dt;
        else
        {
            for (int i = timers.Count - 1; i >= 0; i--) { var tm = timers[i]; tm.t -= dt; if (tm.t <= 0) { timers.RemoveAt(i); tm.fn(); } }
            foreach (var b in blocks)
            {
                if (b.falling > 0) b.falling += dt;
                if (b.mvAmp > 0 && b.alive) { b.mvPhase += dt * b.mvSp; b.p.x = b.mvCx + Mathf.Sin(b.mvPhase) * b.mvAmp; }   // phase accumulates: speed can change without a jump
            }
            foreach (var d in ducks) { d.zapCd = Mathf.Max(0, d.zapCd - dt); d.bankCd = Mathf.Max(0, d.bankCd - dt); }
            if (moves > 1) lastWarned = false;
            if (state == "play" && !moving && moves == 1 && timers.Count == 0 && !lastWarned && GoalsLeft() > 0)
            {   // make the final shot feel tense
                lastWarned = true; BigText("LƯỢT CUỐI!", new Color(1f, 0.4f, 0.35f)); Sfx.Play("squeak", 0.7f, 0.7f); movesPulse = 0.5f;
            }
            if (state == "play" || state == "rush" || moving) for (int i = 0; i < 6; i++) Step(dt / 6f);
            if (moving)
            {   // pacing: once every duck is just drifting, brake harder so the turn ends without a dull wait
                float mx = 0; for (int i = 0; i < ducks.Count; i++) mx = Mathf.Max(mx, ducks[i].v.sqrMagnitude);
                if (mx < 70 * 70) { float k = Mathf.Exp(-6f * dt); for (int i = 0; i < ducks.Count; i++) ducks[i].v *= k; }
                shotClock += dt;
                if (shotClock > 6f)
                {   // safety net: currents / pads must never keep a turn going forever (brakes harder the longer it runs)
                    float k = Mathf.Exp(-(1.5f + 4f * (shotClock - 6f)) * dt);
                    for (int i = 0; i < ducks.Count; i++) ducks[i].v *= k;
                    for (int i = 0; i < blocks.Count; i++) if (blocks[i].alive) blocks[i].vel *= k;
                }
                if (state == "play" && GoalsLeft() == 0)
                {   // board already clear: settle fast so the win card comes at once instead of watching the duck drift around
                    float k = Mathf.Exp(-5f * dt); for (int i = 0; i < ducks.Count; i++) ducks[i].v *= k;
                }
            }
            if (moving && timers.Count == 0 && AllStill()) { foreach (var d in ducks) d.v = Vector2.zero; EndShot(); }
            if (state == "play" && !moving && timers.Count == 0)
            {
                if (GoalsLeft() == 0) StartRush();
                else if (moves <= 0 && target == null && !boosterBusy) Lose();   // a booster armed from the lose screen gets its tap first
            }
            if (state == "rush") RushTick(dt);
        }
        camZoom = Mathf.Max(0, camZoom - dt * 1.4f);
        swoop = Mathf.Max(0, swoop - dt / 1.3f);
        float sw = swoop * swoop * (3 - 2 * swoop);   // smoothstep ease: camera glides in at level start
        // pulling the band tightens the view a touch (tension); releasing kicks the camera along the shot
        float tension = drag != null && !moving ? drag.pullVis : 0f;
        camTension = Mathf.Lerp(camTension, tension, 1 - Mathf.Exp(-10f * Time.unscaledDeltaTime));
        cam.fieldOfView = 36f * (1 - camZoom * 0.1f + sw * 0.18f - camTension * 0.035f);
        camKick = Vector3.Lerp(camKick, Vector3.zero, 1 - Mathf.Exp(-7f * dt));
        bubbleTimer -= dt;
        if (bubbleTimer <= 0) { bubbleTimer = App.Mobile ? 0.7f : 0.25f; FxKit.Bubble(W(UnityEngine.Random.Range(TX + 20, TX + TW - 20), UnityEngine.Random.Range(TY + 20, TY + TH - 20))); }
        shake = Mathf.Max(0, shake - dt); comboPulse = Mathf.Max(0, comboPulse - dt);

        UpdateViews(dt);
        UpdateFx(dt);
        UpdateAim();
        RefreshHud();
        cam.transform.position = camBase + camKick + (shake > 0 ? UnityEngine.Random.insideUnitSphere * shake * 0.3f : Vector3.zero);
    }

    bool AllStill()
    {
        for (int i = 0; i < ducks.Count; i++) if (ducks[i].v.sqrMagnitude >= 14 * 14) return false;
        for (int i = 0; i < blocks.Count; i++) if (blocks[i].alive && blocks[i].vel.sqrMagnitude >= 1) return false;
        return true;
    }
    int GoalsLeft() { int c = 0; for (int i = 0; i < blocks.Count; i++) { var b = blocks[i]; if (b.alive && b.Goal) c++; } return c; }
    void Later(float t, Action fn) => timers.Add(new Timer { t = t, fn = fn });
    static bool Covered(Block b) => b.under != null && b.under.alive;
    // Feedback: "too much shaking / stutter on combos". Shake is much smaller and capped, off when the
    // Vibration setting is off; hitstops are short and at most one every 0.3 s (chains used to stack them).
    void Shake(float a) { if (!SaveData.Vibration) return; shake = Mathf.Max(shake, Mathf.Min(0.08f, a * 0.2f)); }
    float lastStop = -9f;
    void HitStop(float a) { if (t - lastStop < 0.3f) return; lastStop = t; freeze = Mathf.Max(freeze, Mathf.Min(a, 0.035f)); }

    // ---------- physics ----------
    struct Hit { public Vector2 n; public float pen; }

    static bool CircleRect(Vector2 p, float r, Block b, out Hit hit)
    {
        hit = default;
        float hx = b.w / 2, hy = b.h / 2;
        float cx = Mathf.Clamp(p.x, b.p.x - hx, b.p.x + hx), cy = Mathf.Clamp(p.y, b.p.y - hy, b.p.y + hy);
        var d = new Vector2(p.x - cx, p.y - cy); float dist = d.magnitude;
        if (dist >= r) return false;
        if (dist == 0)
        {
            float ox = hx - Mathf.Abs(p.x - b.p.x), oy = hy - Mathf.Abs(p.y - b.p.y);
            if (ox < oy) hit = new Hit { n = new Vector2(Mathf.Sign(p.x - b.p.x), 0), pen = ox + r };
            else hit = new Hit { n = new Vector2(0, Mathf.Sign(p.y - b.p.y)), pen = oy + r };
            return true;
        }
        hit = new Hit { n = d / dist, pen = r - dist };
        return true;
    }
    static readonly Block bumperTmp = new Block();
    static bool CircleRect(Vector2 p, float r, Bumper b, out Hit hit)
    {
        var tmp = bumperTmp; tmp.p = new Vector2(b.x + b.w / 2, b.y + b.h / 2); tmp.w = b.w; tmp.h = b.h;   // reused: this ran 36x per frame and allocated each time
        return CircleRect(p, r, tmp, out hit);
    }
    static bool CircleCircle(Vector2 p, float r, Vector2 c, float rc, out Hit hit)
    {
        hit = default; var d = p - c; float dist = d.magnitude;
        if (dist >= r + rc || dist == 0) return false;
        hit = new Hit { n = d / dist, pen = r + rc - dist }; return true;
    }
    static bool Collide(Vector2 p, float r, Block b, out Hit hit) => b.rect ? CircleRect(p, r, b, out hit) : CircleCircle(p, r, b.p, b.r, out hit);
    static void Reflect(ref Vector2 v, Vector2 n, float rest) { float vn = Vector2.Dot(v, n); if (vn < 0) v -= (1 + rest) * vn * n; }

    // rounded-rect tub walls
    static readonly Vector2[] Corners = { new Vector2(TX + TR, TY + TR), new Vector2(TX + TW - TR, TY + TR), new Vector2(TX + TR, TY + TH - TR), new Vector2(TX + TW - TR, TY + TH - TR) };
    static bool TubWalls(ref Vector2 p, ref Vector2 v, float r, float rest = 0.94f)
    {
        float L = TX + r, R = TX + TW - r, T = TY + r, B = TY + TH - r, cr = TR; bool hit = false;
        var corners = Corners;
        foreach (var c in corners)
        {
            bool inX = c.x < 270 ? p.x < c.x : p.x > c.x, inY = c.y < 510 ? p.y < c.y : p.y > c.y;
            if (inX && inY)
            {
                var d = p - c; float dist = d.magnitude, lim = cr - r;
                if (dist > lim) { var n = -d / dist; p = c - n * lim; Reflect(ref v, n, rest); hit = true; }
                return hit;
            }
        }
        if (p.x < L) { p.x = L; v.x = Mathf.Abs(v.x) * rest; hit = true; }
        if (p.x > R) { p.x = R; v.x = -Mathf.Abs(v.x) * rest; hit = true; }
        if (p.y < T) { p.y = T; v.y = Mathf.Abs(v.y) * rest; hit = true; }
        if (p.y > B) { p.y = B; v.y = -Mathf.Abs(v.y) * rest; hit = true; }
        return hit;
    }

    void SlideRings(float dt)
    {
        for (int bi = 0; bi < blocks.Count; bi++)
        {
            var b = blocks[bi];
            if (!b.alive || b.vel.sqrMagnitude < 1) continue;
            b.p += b.vel * dt;
            var v = b.vel; if (TubWalls(ref b.p, ref v, b.r, 0.8f)) Sfx.Play("push", 0.4f, 1.3f); b.vel = v;
            b.vel *= Mathf.Exp(-1.4f * dt);
            if (whirls.Count > 0) { float om = WhirlTurn(b.p, out var dep); if (om > 0) b.vel = Rot(b.vel, om * dt) * Mathf.Exp(-1.6f * dep * dt); }   // rings swirl too
            if (flows.Count > 0) { var fdir = FlowAt(b.p); if (fdir != Vector2.zero) b.vel += fdir * FLOW_ACC * 0.8f * dt; }   // ...and ride the currents
            if (b.vel.sqrMagnitude < 30 * 30) { b.vel = Vector2.zero; continue; }
            if (b.tag) { tags.Remove(b.tag); Destroy(b.tag.gameObject); b.tag = null; }   // it's been shown what it does
            if (b.vel.sqrMagnitude > 200 * 200 && UnityEngine.Random.value < dt * 30f) FxKit.Wake(W(b.p));
            for (int i = 0; i < blocks.Count; i++)
            {
                var o = blocks[i]; if (o == b || !o.alive || o.falling > 0 || Covered(o)) continue;
                if (!Collide(b.p, b.r, o, out var h)) continue;
                o.hitDir = b.vel;
                if (Damage(o, 1)) { b.vel *= 0.92f; continue; }
                b.p += h.n * h.pen; var vv = b.vel; Reflect(ref vv, h.n, 0.6f); b.vel = vv;
            }
            foreach (var dk in ducks)
            {   // a skating ring nudges ducks it bumps into
                var dl = dk.p - b.p; float dist = dl.magnitude, min = dk.r + b.r;
                if (dist >= min || dist < 0.01f) continue;
                var n = dl / dist; dk.p += n * (min - dist); dk.v += n * Mathf.Max(0, Vector2.Dot(b.vel, n)) * 0.8f; b.vel *= 0.6f;
            }
        }
    }

    void Step(float dt)
    {
        padClock += dt;
        foreach (var m in bumpers)
            if (m.amp > 0)
            {
                float o = Mathf.Sin(padClock * m.speed) * m.amp;
                if (m.vertical) m.y = m.y0 + o; else m.x = m.x0 + o;
            }
        SlideRings(dt);
        if (whirls.Count > 0)
            for (int di = 0; di < ducks.Count; di++)
            {
                var d = ducks[di]; if (d.v.sqrMagnitude < 40 * 40 || d.rocketT > 0) continue;   // resting ducks stay put; rockets fly straight
                float om = WhirlTurn(d.p, out var dep);
                if (om <= 0) { d.inWhirl = false; continue; }
                if (!d.inWhirl) { d.inWhirl = true; Sfx.Play("splash", 0.6f, 0.7f); FxKit.Ripple(W(d.p), 0.9f); FxKit.Splash(W(d.p), 4, 0.7f); }
                float sp0 = d.v.magnitude;
                d.v = Rot(d.v + WhirlPull(d.p) * dt, om * dt);
                d.v = d.v.normalized * sp0 * Mathf.Exp(-0.5f * dep * dt);   // the pull bends, it doesn't speed up; light drag so nobody circles forever
            }
        if (flows.Count > 0 && (!moving || shotClock < 3.5f))   // after a few seconds the current lets go, so a turn never drags on
            for (int di = 0; di < ducks.Count; di++)
            {   // currents carry moving ducks along (resting ducks stay put so aiming is fair)
                var d = ducks[di]; if (d.v.sqrMagnitude < 30 * 30 || d.rocketT > 0) continue;
                var fdir = FlowAt(d.p); if (fdir == Vector2.zero) continue;
                d.v += fdir * FLOW_ACC * dt;
                float sp = d.v.magnitude; if (sp > MAX_SPEED) d.v *= MAX_SPEED / sp;
                if (UnityEngine.Random.value < dt * 10f) FxKit.Wake(W(d.p));
            }
        for (int di = 0; di < ducks.Count; di++)
        {
            var bd = ducks[di];
            if (bd.boost && bd.v.sqrMagnitude > 100 * 100 && UnityEngine.Random.value < dt * 14f) FxKit.Sparkle(W(bd.p, 0.4f), new Color(1f, 0.85f, 0.3f), 2);
        }
        if (portals.Count > 0)
            for (int di = 0; di < ducks.Count; di++)
            {
                var d = ducks[di]; d.portalCd = Mathf.Max(0, d.portalCd - dt);
                if (d.portalCd > 0 || d.v.sqrMagnitude < 60 * 60) continue;
                foreach (var pt in portals)
                {
                    bool inA = (d.p - pt.a).sqrMagnitude < PORTAL_R * PORTAL_R, inB = !inA && (d.p - pt.b).sqrMagnitude < PORTAL_R * PORTAL_R;
                    if (!inA && !inB) continue;
                    Vector2 from = inA ? pt.a : pt.b, to = inA ? pt.b : pt.a;
                    d.p = to + d.v.normalized * 4f; d.portalCd = 0.6f; d.squash = 0.25f;
                    if (d.trail) d.trail.Clear();
                    TeleportFx(from, to, pt.c);
                    if (!portalTaught) { portalTaught = true; PopText("CHUI CỐNG!", to + new Vector2(0, -50), pt.c, 52); }
                    break;
                }
            }
        for (int di = 0; di < ducks.Count; di++)
        {
            var d = ducks[di];
            d.p += d.v * dt;
            float sp = d.v.magnitude;
            if (d.rocketT > 0) { d.rocketT -= dt; if (sp > 1) d.v *= ROCKET_SPEED / sp; }   // rocket: full thrust, no friction
            else if (sp > 0) { float ns = Mathf.Max(0, sp * Mathf.Exp(-DRAG * dt) - (sp < 150 ? 108 : FRICTION) * dt); d.v *= ns / sp; }
            if (TubWalls(ref d.p, ref d.v, d.r) && sp > 200)
            {
                d.squash = 0.15f; if (sp > 1050) { d.squash = 0.26f; d.dizzy = 1.1f; } Splash(d.p, 5); Sfx.Play("splash", Mathf.Clamp01(sp / 1200f) * 0.6f, UnityEngine.Random.Range(0.9f, 1.15f));
                // bank shot: the shot duck gets a kick off the wall and the rest of the shot scores more
                if (moving && d.hot && !d.clone && sp > 380 && d.bankCd <= 0 && shotBanks < 3)
                {
                    d.bankCd = 0.12f; shotBanks++;
                    d.v *= Mathf.Min(1.1f, MAX_SPEED * 1.1f / Mathf.Max(1, sp));
                    if (d.perk == "bank") { d.bankPow = Mathf.Min(2, d.bankPow + 1); d.v *= Mathf.Min(1.08f, MAX_SPEED * 1.1f / Mathf.Max(1, d.v.magnitude)); }
                    PopText(d.perk == "bank" ? "DỘI +" + d.bankPow + "!" : "NẢY!", d.p, new Color(0.55f, 0.9f, 1f), 44 + shotBanks * 6);
                    Sfx.Play("squeak", 0.5f, 1.2f + shotBanks * 0.15f); FxKit.Sparkle(W(d.p, 0.3f), new Color(0.6f, 0.9f, 1f), 6);
                }
            }
            foreach (var m in bumpers)
                if (CircleRect(d.p, d.r, m, out var bh))
                {
                    d.p += bh.n * bh.pen; Reflect(ref d.v, bh.n, 1f);
                    float s = d.v.magnitude; if (s > 0) d.v *= Mathf.Max(s, 650) / s;
                    if (m.pulse <= 0.05f) { Sfx.Play("boing", 0.75f, UnityEngine.Random.Range(0.95f, 1.1f)); FxKit.Sparkle(W(d.p, 0.3f), new Color(1f, 0.6f, 0.75f), 4); }
                    m.pulse = 0.2f;
                }
            bool fast = d.v.magnitude > 70;
            foreach (var b in blocks)
            {
                if (!b.alive || b.falling > 0 || Covered(b) || b.open) continue;
                if (!Collide(d.p, d.r, b, out var hit)) continue;
                b.hitDir = d.v.sqrMagnitude > 1 ? d.v : -hit.n;
                if (b.type == "plank" && fast) foreach (var s in b.screws) if (s.alive && Vector2.Distance(s.p, d.p) < d.r + s.r + 16) Damage(s, 99);
                if (fast && d.kind == "bomb" && d.charged) { d.charged = false; d.spent = true; Explode(d.p, d.special ? 120 : 100, 3); PopText("BÙM!", d.p, new Color(1f, 0.35f, 0.2f), 70); }
                if (fast && d.kind == "zap" && d.zapCd <= 0 && !b.Hard) { d.zapCd = 0.15f; d.spent = true; ZapFrom(b); }
                if (fast && d.rainbowReady) { d.rainbowReady = false; d.spent = true; RainbowBurst(d); }
                if (d.rocketT > 0 && !b.Hard && b.type != "boss")
                {   // rocket drills straight through everything breakable
                    Damage(b, 3); FxKit.Flame(W(b.p)); continue;
                }
                if (b.type == "ring" && fast && b.hp > 1 && d.rocketT <= 0 && !d.frenzy)
                {   // float ring: the first knock sends it skating across the water, smashing whatever it meets
                    b.hp--; b.hit = 0.15f; UpdatePips(b); b.vel = d.v * 0.9f; b.hitDir = d.v;
                    if (b.tag) { tags.Remove(b.tag); Destroy(b.tag.gameObject); b.tag = null; }
                    d.p += hit.n * hit.pen; Reflect(ref d.v, hit.n, 0.4f); d.v *= 0.6f; d.squash = 0.12f;
                    Sfx.Play("squeak", 0.8f, 0.75f); Splash(b.p, 6); PopText("TRƯỢT!", b.p, new Color(1f, 0.5f, 0.45f), 44);
                    continue;
                }
                if (d.frenzy && !d.clone && !b.Hard && b.type != "boss") { if (Damage(b, 1)) { d.v *= 0.98f; continue; } }
                int dmgNow = d.Dmg; bool broke = fast && Damage(b, dmgNow);
                if (fast && (d.bankPow > 0 || (d.perk == "power" && !d.powerUsed))) { if (dmgNow > 1 && !b.Hard) PopText("x" + dmgNow, b.p + new Vector2(0, -30), new Color(1f, 0.6f, 0.2f), 40); d.bankPow = 0; d.powerUsed = true; }
                if (broke && b.type != "chest") { d.v *= level <= LevelLibrary.Onboarding ? 0.995f : b.type == "pixel" ? 0.975f : 0.95f; continue; }
                if (b.Hard && fast && t - lastClank > 0.08f)
                {   // unbreakable: a bright clank so it reads as "solid", not as a missed smash
                    lastClank = t; var cp = d.p - hit.n * d.r;
                    Sfx.Play("clank", Mathf.Clamp01(d.v.magnitude / 1100f) * 0.8f, UnityEngine.Random.Range(0.9f, 1.15f));
                    FxKit.Sparkle(W(cp, 0.35f), new Color(1f, 0.92f, 0.6f), 5); b.hit = 0.1f;
                }
                d.p += hit.n * hit.pen; Reflect(ref d.v, hit.n, b.Hard ? 0.9f : 0.7f);
                if (fast) d.squash = 0.12f;
            }
        }
        // duck vs duck: billiard push
        for (int i = 0; i < ducks.Count; i++)
            for (int j = i + 1; j < ducks.Count; j++)
            {
                var a = ducks[i]; var b = ducks[j];
                if (a.clone || b.clone) continue;
                var dlt = b.p - a.p; float dist = dlt.magnitude, min = a.r + b.r;
                if (dist >= min || dist == 0) continue;
                var n = dlt / dist; float pen = min - dist;
                a.p -= n * pen / 2; b.p += n * pen / 2;
                float vn = Vector2.Dot(b.v - a.v, n);
                if (vn < 0)
                {
                    float j2 = -(1 + 1f) * vn / 2; a.v -= j2 * n; b.v += j2 * n;
                    if (-vn > 220)
                    {   // billiards feel: a bit of extra energy and a small random spread, so a pack of ducks bursts apart
                        float cap = MAX_SPEED * 1.1f;
                        a.v *= 1.08f; b.v *= 1.08f;   // no random spread: the same shot always plays out the same way
                        if (a.v.sqrMagnitude > cap * cap) a.v = a.v.normalized * cap; if (b.v.sqrMagnitude > cap * cap) b.v = b.v.normalized * cap;
                        a.hot = b.hot = true; a.squash = b.squash = 0.2f; var mid = (a.p + b.p) / 2;
                        bool newBoost = !a.boost || !b.boost; a.boost = b.boost = true;
                        if (bumpTeach) { bumpTeach = false; PlayerPrefs.SetInt("ds_bump_tut", 1); PlayerPrefs.Save(); }
                        if (!keySolved && keyName == "HÚC VỊT" && state == "play") { keySolved = true; keyPts.Clear(); hint = ""; Sfx.Play("star", 0.8f, 1.5f); }   // both ducks are powered up: they now break 2 hits per touch
                        if (newBoost) { FxKit.Shockwave(W(mid), 2.6f, new Color(1f, 0.85f, 0.3f, 0.9f), 0.35f); FxKit.StarBurst(W(mid, 0.4f), 8); }
                        Splash(mid, 8); FxKit.Sparkle(W(mid), Color.white, 8); AddRing(mid, 38 + Mathf.Min(pushes, 6) * 6, new Color(0.55f, 0.95f, 1f, 0.75f)); Shake(0.15f); HitStop(0.03f); pushes++; shotSmash++; comboPulse = 0.18f;
                        PopText(LevelLibrary.Unlocked("zap", level) && pushes == ZAP_PUSHES ? "ĐỦ 3 CỐC → VỊT SÉT!" : pushes == 1 ? "PHÁ x2!" : LevelLibrary.Unlocked("zap", level) && pushes < ZAP_PUSHES ? "CỐC! " + pushes + "/" + ZAP_PUSHES : "CỐC x" + pushes + "!", mid, pushes == 1 ? new Color(1f, 0.85f, 0.3f) : Color.white, 46 + Mathf.Min(20, pushes * 4));
                        // (no move refund for bumping ducks any more: the move budget is the puzzle)
                        Sfx.Play(pushes % 2 == 1 ? "quack" : "squeak", 0.9f, 1f + pushes * 0.08f); Sfx.Play("thud", 0.5f, 1.35f);   // the "clack" has weight
                    }
                }
            }
    }

    // ---------- damage ----------
    bool Damage(Block b, int dmg)
    {
        if (!b.alive || Covered(b)) return false;
        if (b.type == "lever" && !leverUsed) { leverUsed = true; FlipGates(b); }   // one flip per duck: a straight shot ping-ponging off the switch must not flip it back
        if (b.Hard) { b.hit = 0.12f; if (b.view && b.view.TryGetComponent<PropIdle>(out var ph)) ph.Hit(b.hitDir, 1f, true); return false; }
        if (b.type == "boss" && b.hp > b.max / 2 && b.hp - Mathf.Min(dmg, 4) <= b.max / 2)
        {   // half health: the king gets angry and moves faster
            b.mvSp *= 1.7f; BigText("VUA NỔI GIẬN!", new Color(1f, 0.3f, 0.25f)); Flash(0.4f); Shake(0.4f);
            Sfx.Play("boom", 0.6f, 0.7f); FxKit.Smoke(W(b.p, 1.2f), 0.8f, 10); b.hit = 0.4f;
        }
        if (b.type == "boss") { dmg = Mathf.Min(dmg, 4); PopText("-" + dmg, b.p + new Vector2(UnityEngine.Random.Range(-40, 40), -60), new Color(1f, 0.35f, 0.2f), 56); Shake(0.2f); Sfx.Play("push", 1, 0.7f); }
        b.hp -= dmg; b.hit = 0.15f; UpdatePips(b);
        if (b.hp > 0) Ouch(b, 0.5f);
        if (b.hp > 0 && b.view && b.view.TryGetComponent<PropIdle>(out var pi)) pi.Hit(b.hitDir, (float)b.hp / Mathf.Max(1, b.max));
        if (b.hp <= 0) { DestroyBlock(b); return true; }
        if (b.type == "ice")
        {
            var shell = b.view.Find("IceShell"); if (shell) { Debris(b.p, new Color(0.85f, 0.95f, 1f), 10, 0.5f); FxKit.Sparkle(W(b.p, 0.5f), new Color(0.85f, 0.97f, 1f), 8); Destroy(shell.gameObject); }
            PopText("RẮC!", b.p, new Color(0.75f, 0.92f, 1f), 40); Sfx.Play("ice");
            return false;
        }
        if (b.type == "crate") { b.view.localEulerAngles = new Vector3(0, UnityEngine.Random.Range(-12f, 12f), 0); Debris(b.p, new Color(0.69f, 0.48f, 0.27f), 4, 0.5f); }
        if (b.type == "plates")
        {   // top plate flies off and smashes
            var top = b.view.Find("Plate" + (b.hp + 1));
            if (top) { SpawnBit(top.position, Color.white, 0.3f, 5f, 0.7f, PrimitiveType.Cylinder); Destroy(top.gameObject); }
            Debris(b.p, Color.white, 8, 0.9f); PopText("XOẢNG!", b.p, new Color(0.7f, 0.85f, 1f), 40);
            Sfx.Play("glass", 0.6f, 1.25f); Sfx.Play("thud", 0.4f, 1.2f);
            FxKit.Shockwave(W(b.p), 1.1f, new Color(0.85f, 0.93f, 1f, 0.6f), 0.22f);
        }
        if (b.type == "vase")
        {   // cracks and wobbles
            b.view.localEulerAngles = new Vector3(UnityEngine.Random.Range(-10f, 10f), 0, UnityEngine.Random.Range(-10f, 10f));
            Debris(b.p, new Color(1f, 0.68f, 0.45f), 5, 0.5f); PopText("RẮC!", b.p, new Color(0.6f, 0.95f, 0.85f), 40); Sfx.Play("crunch", 0.5f, 1.3f); Sfx.Play("thud", 0.45f, 1.1f);
            FxKit.Shockwave(W(b.p), 1.1f, new Color(1f, 0.85f, 0.7f, 0.6f), 0.22f);
        }
        return false;
    }

    void DestroyBlock(Block b)
    {
        b.alive = false; shotSmash++; Sfx.Buzz(10);
        if (shotSmash == 1 && state == "play") HitStop(0.035f);
        if (!keySolved && keyType != "" && b.type == keyType && state == "play")
        {   // the player found the trick: say so, so the puzzle idea sticks
            keySolved = true; keyPts.Clear(); hint = "";
            Sfx.Play("star", 0.8f, 1.5f);
            if (level > LevelLibrary.Onboarding)
            {   // the hook moment: a beat of slow motion and a shout, so the level's idea lands
                PopText("ĐÚNG CHIÊU!", new Vector2(270, 345), new Color(1f, 0.85f, 0.3f), 70);   // up top, not the centre banner: line-clear / 50% labels land mid-board on the same beat; below the "ĐỦ n" milestone toast (y 265)
                slowTimer = Mathf.Max(slowTimer, 0.45f); camZoom = Mathf.Max(camZoom, 0.6f);
                FxKit.StarBurst(W(b.p, 0.4f), 14); Sfx.Play("combo", 0.8f, 1.2f);
            }
        }
        if (b.tag) { tags.Remove(b.tag); Destroy(b.tag.gameObject); b.tag = null; }
        if (b.type == "chest" && state == "play")
        {   // duck chest: the one refund left in the game - a reward target tucked inside forts / behind stones
            moves += CHEST_DUCKS; movesPulse = 0.35f; trayDirty = true; trayPulse = 1f;
            PopText("+" + CHEST_DUCKS + " VỊT!", b.p, new Color(1f, 0.85f, 0.3f), 64); Sfx.Play("star", 1f, 1.2f); Sfx.Play("coin", 0.8f, 1.1f);
            FxKit.StarBurst(W(b.p), 16); FxKit.Shockwave(W(b.p), 1.6f, new Color(1f, 0.9f, 0.5f, 0.7f), 0.3f); slowTimer = Mathf.Max(slowTimer, 0.25f);
        }
        if (state == "play")
            foreach (var tr in TIERS)
                if (shotSmash == tr.need && LevelLibrary.Unlocked(tr.kind, level))
                { TierPop("ĐỦ " + tr.need + " → " + Cap(tr.name) + "!", tr.col); Sfx.Play("star", 0.9f, 1.4f);
                  slowTimer = Mathf.Max(slowTimer, tr.need >= 25 ? 0.7f : 0.3f); camZoom = Mathf.Max(camZoom, tr.need >= 25 ? 0.9f : 0.5f); }   // milestone moment: brief slow-mo + push-in
        // Block-Blast style: emptying a whole row / column fires a line clear
        if (lineOf.TryGetValue(b, out var myLines))
            foreach (var ln in myLines)
                if (!ln.done && ln.m.All(x => !x.alive)) { ln.done = true; var L2 = ln; Later(0.04f, () => LineClear(L2)); }
        int pts = 10 * (1 + streak) * (1 + shotBanks); score += pts; comboPulse = 0.18f;   // bank shots multiply score
        if (shotSmash <= 3) PopText("+" + pts, b.p, Color.white, 40);
        Shake(b.type == "pixel" ? 0.06f : 0.12f);
        float pitch = PopPitch(shotSmash);
        if (b.type == "crate" || b.type == "screw" || b.type == "domino") Sfx.Play("wood", 0.7f, pitch);
        else if (b.type == "glass" || b.type == "plates" || b.type == "vase") Sfx.Play("glass", 0.8f, 0.85f + pitch * 0.18f);
        else Sfx.Play("crunch", 0.7f, pitch);
        if (b.type != "pixel" && b.type != "domino") Sfx.Play("thud", 0.55f, 0.9f + Mathf.Min(shotSmash, 12) * 0.02f);
        Sfx.Play("pop", 0.35f, pitch);
        Debris(b.p, BlockColor(b), b.type == "pixel" ? 4 : b.type == "boss" ? 40 : 9, b.type == "boss" ? 1.6f : 1f);
        FxKit.PopFlash(W(b.p, 0.45f), b.type == "pixel" ? 0.45f : 0.75f);
        for (int i = 0; i < blocks.Count; i++)
        {   // neighbours shudder as the shock passes through the water
            var o = blocks[i]; if (!o.alive || o == b || o.Hard) continue;
            float dd = (o.p - b.p).sqrMagnitude; if (dd < 75 * 75) o.wob = Mathf.Max(o.wob, 0.22f * (1 - Mathf.Sqrt(dd) / 75f));
        }
        if (b.type != "pixel") { var bc = Color.Lerp(BlockColor(b), Color.white, 0.35f); bc.a = 0.75f; FxKit.Shockwave(W(b.p), 1.35f, bc, 0.28f); }   // a soft ring in the block's own colour
        // material read: soap fizzes into bubbles, glass and china throw bright glints
        if (b.type == "soap") { int nb = App.Mobile ? 2 : 4; for (int i = 0; i < nb; i++) FxKit.Bubble(W(b.p + UnityEngine.Random.insideUnitCircle * 14f, 0.2f)); }
        else if (b.type == "glass" || b.type == "vase" || b.type == "plates") FxKit.Sparkle(W(b.p, 0.45f), new Color(0.9f, 0.97f, 1f), App.Mobile ? 3 : 5);
        if (b.faces != null) foreach (var f in b.faces) if (f) f.sharedMaterial = Art.FaceScared();   // "aaah!" on the way down
        if (b.view && DuckMeshArt.IsMesh(b.view) && BlockShatter.Play(b.type, b.view, b.hitDir))
            dying.Add(new Dying { t = b.view, life = 0.02f, s0 = b.view.localScale });   // pre-fractured pieces take its place
        else if (b.view)
        {
            bool tall = b.Prop || b.type == "domino" || b.type == "bathbomb" || b.type == "tnt" || b.type == "pixel" || b.type == "gold" || b.type == "chest";   // tip over + sink
            if (tall)
            {   // knocked over in the direction it was hit, then sinks into the bath
                var hd = b.hitDir.sqrMagnitude > 0.01f ? b.hitDir.normalized : UnityEngine.Random.insideUnitCircle.normalized;
                var wd = new Vector3(hd.x, 0, -hd.y);
                dying.Add(new Dying { t = b.view, life = 0.32f, max = 0.32f, s0 = b.view.localScale, p0 = b.view.position, dir = wd, axis = Vector3.Cross(Vector3.up, wd), r0 = b.view.rotation, topple = true });
            }
            else dying.Add(new Dying { t = b.view, life = 0.12f, s0 = b.view.localScale });
        }
        if (state == "rush") { rushCoins += 2; SpawnCoin(b.p); }
        else if (shotSmash % 4 == 0 || b.type == "chest" || b.type == "boss") SpawnCoin(b.p);
        if (b.Goal && state == "play" && GoalsLeft() == 0)
        {   // last target: slow-motion + camera punch
            slowTimer = 0.75f; camZoom = 1f; BigText("SẠCH BÓNG!", new Color(0.55f, 0.95f, 0.6f)); for (int k = 0; k < 7; k++) FxKit.Sparkle(W(UnityEngine.Random.Range(TX + 40, TX + TW - 40), UnityEngine.Random.Range(TY + 60, TY + TH - 120), 0.3f), new Color(0.85f, 1f, 0.9f), 6); Sfx.Play("combo", 1f, 1.3f);
        }
        switch (b.type)
        {
            case "tnt": Explode(b.p, 95, 3); break;
            case "glass":   // shatters into a spray of shards
                for (int i = 0; i < 5; i++) SpawnBit(W(b.p, 0.5f), new Color(0.56f, 0.86f, 0.69f), UnityEngine.Random.Range(0.06f, 0.14f), 6f, 0.7f, PrimitiveType.Cube);
                FxKit.Sparkle(W(b.p, 0.4f), new Color(0.8f, 0.95f, 1f), 8); FxKit.Splash(W(b.p), 6, 1.2f);
                if (UnityEngine.Random.value < 0.3f) PopText("XOẢNG!", b.p, new Color(0.7f, 0.9f, 1f), 44);
                break;
            case "vase":
                for (int i = 0; i < 4; i++) SpawnBit(W(b.p, 0.4f), new Color(1f, 0.68f, 0.45f), UnityEngine.Random.Range(0.14f, 0.24f), 5f, 0.8f, PrimitiveType.Sphere);
                if (UnityEngine.Random.value < 0.35f) { SpawnCoin(b.p); PopText("+xu", b.p, new Color(1f, 0.85f, 0.3f), 40); }
                break;
            case "soap":    // pops into a cloud of bubbles
                for (int i = 0; i < 10; i++) FxKit.Bubble(W(b.p + UnityEngine.Random.insideUnitCircle * 20));
                FxKit.Splash(W(b.p), 8, 1.1f); Sfx.Play("pop", 0.6f, 1.4f);
                break;
            case "plates":
                for (int i = 0; i < 4; i++) SpawnBit(W(b.p, 0.3f), Color.white, UnityEngine.Random.Range(0.12f, 0.2f), 6f, 0.7f, PrimitiveType.Cylinder);
                PopText("XOẢNG!", b.p, new Color(0.7f, 0.85f, 1f), 50);
                break;
            case "bathbomb":   // fizzy blast + bubble cloud
                Explode(b.p, 85, 2); PopText("XÌ XÈO!", b.p, new Color(0.85f, 0.7f, 1f), 64); Sfx.Play("fizz", 0.7f, UnityEngine.Random.Range(0.95f, 1.1f));
                for (int i = 0; i < 18; i++) FxKit.Bubble(W(b.p + UnityEngine.Random.insideUnitCircle * 70));
                FxKit.Sparkle(W(b.p), new Color(1f, 0.6f, 0.85f), 10);
                break;
            case "domino":     // knock the neighbours over -> the whole chain falls
            {
                dominoFalls++;
                var next = blocks.Where(o => o.alive && o.type == "domino" && o.pid == b.pid && Vector2.Distance(o.p, b.p) < 34).ToList();
                foreach (var o in next) { var nb = o; Later(0.07f, () => { if (nb.alive) { Damage(nb, 99); Sfx.Play("wood", 0.5f, 1f + Mathf.Min(dominoFalls, 30) * 0.03f); } }); }
                if (next.Count == 0 && dominoFalls > 1)
                {   // end of the line: the last tile slams into whatever is there
                    var at = b.p; Shake(0.3f); AddRing(at, 55, new Color(1f, 0.95f, 0.8f, 0.7f)); PopText("ĐỔ!", at, Color.white, 60);
                    Later(0.05f, () => { foreach (var o in blocks.ToArray()) if (o.alive && o.type != "domino" && Vector2.Distance(o.p, at) < 55) Damage(o, 2); });
                }
                break;
            }
            case "gold":
                if (state == "play")
                {
                    SpawnCoin(b.p); SpawnCoin(b.p + Vector2.one * 12); SpawnCoin(b.p - Vector2.one * 12); rushCoins += 10;   // coins only, no extra move
                    FxKit.StarBurst(W(b.p, 0.4f), 16); Sfx.Play("coin", 0.9f, 1.2f); Sfx.Play("star", 0.6f, 1.4f);
                }
                break;
            case "laser": FireLaser(b); break;
            case "screw":
                Splash(b.p, 10);
                var pl = b.plankRef;
                if (pl != null && pl.falling <= 0 && pl.screws.All(s => !s.alive)) { pl.falling = 0.0001f; PopText("RƠI XUỐNG!", pl.p, new Color(1f, 0.88f, 0.3f), 56); Later(0.35f, () => Crash(pl)); }
                break;
            case "chest":
                HitStop(0.06f); Shake(0.3f); PopText("Bung 2 vịt!", b.p, new Color(1f, 0.88f, 0.3f), 50); Sfx.Play("coin"); FxKit.StarBurst(W(b.p, 0.5f));
                for (int i = 0; i < 2; i++)
                {
                    // they burst out fast and powered up (break 2 hits per touch), then STAY in the tub as billiard balls
                    var nd = NewDuck(b.p + new Vector2(i == 0 ? -14 : 14, 0), "normal"); nd.passive = true; nd.hot = true; nd.keep = true; nd.boost = true;
                    var aim = b.hitDir.sqrMagnitude > 1 ? b.hitDir.normalized : Vector2.down;
                    nd.v = Rot(aim, i == 0 ? -0.55f : 0.55f) * 950f; nd.stretch = 0.2f;
                }
                break;
            case "boss":
                HitStop(0.15f); Shake(0.9f); slowTimer = 1f; Flash(0.7f); camZoom = 1f; BigText("HẠ VUA BÁNH QUY!", new Color(1f, 0.88f, 0.3f)); FxKit.Confetti(W(b.p, 1f), 3f, 80); bossKilled = true; Sfx.Play("boom"); Sfx.Vibrate();
                for (int i = 0; i < 6; i++) { int k = i; Later(k * 0.08f, () => { var q = b.p + UnityEngine.Random.insideUnitCircle * 60; AddRing(q, 70, new Color(1f, 0.7f, 0.3f, 0.7f)); Debris(q, new Color(0.94f, 0.63f, 0.29f), 18, 1.4f); Sfx.Play("boom", 0.5f, 1.2f); }); }
                break;
        }
    }

    static readonly int[] PENTA = { 0, 2, 4, 7, 9, 12, 14, 16, 19, 21, 24 };
    static float PopPitch(int n)
    {
        n = Mathf.Max(0, n - 1);
        // climb the scale, then keep bouncing between the top three notes (no jarring drop, no shrill top)
        int semis = n < 8 ? PENTA[n] : PENTA[6 + (n - 8) % 3];
        return Mathf.Pow(2f, semis / 12f) * 0.85f;
    }

    // easing: overshoot then settle (the "pop" in pop-ups)
    static float BackOut(float x) { x = Mathf.Clamp01(x); const float c1 = 2.2f, c3 = c1 + 1f; float m = x - 1f; return 1f + c3 * m * m * m + c1 * m * m; }

    static Color BlockColor(Block b)
    {
        switch (b.type)
        {
            case "ring": return new Color(1f, 0.54f, 0f);
            case "cookie": case "ice": case "boss": return new Color(0.94f, 0.63f, 0.29f);
            case "crate": return new Color(0.69f, 0.48f, 0.27f);
            case "chest": case "gold": return new Color(1f, 0.8f, 0.25f);
            case "glass": return new Color(0.12f, 0.72f, 0.23f);
            case "vase": return new Color(0.17f, 0.42f, 0.94f);
            case "soap": return new Color(0.91f, 0.13f, 0.16f);
            case "plates": return new Color(0.92f, 0.93f, 0.96f);
            case "bathbomb": return new Color(0.54f, 0.36f, 0.94f);
            case "domino": return new Color(1f, 0.97f, 0.9f);
            case "tnt": return new Color(0.91f, 0.28f, 0.23f);
            case "laser": return new Color(0.3f, 0.3f, 0.38f);
            case "screw": return new Color(0.82f, 0.85f, 0.9f);
            case "pixel": return b.color;
            default: return Color.gray;
        }
    }

    float lastBoomT = -9f, shotClock; int boomChain, shotsTaken;
    void Explode(Vector2 p, float R, int dmg)
    {
        HitStop(0.05f); Shake(0.45f); Flash(0.28f);
        boomChain = t - lastBoomT < 0.5f ? boomChain + 1 : 1; lastBoomT = t;
        foreach (var nb in blocks) if (nb.alive && (nb.p - p).sqrMagnitude < (R + 110) * (R + 110)) Ouch(nb, 0.6f);
        if (state == "play" && (boomChain == 3 || boomChain == 6 || boomChain == 10))
        {   // chain reaction: give it a moment of slow motion so the player can enjoy it
            BigText(boomChain >= 10 ? "SIÊU NỔ x" + boomChain + "!" : boomChain >= 6 ? "NỔ LIÊN HOÀN x" + boomChain + "!" : "NỔ DÂY CHUYỀN!", new Color(1f, 0.6f, 0.3f));
            slowTimer = Mathf.Max(slowTimer, 0.35f + boomChain * 0.03f); camZoom = Mathf.Max(camZoom, 0.55f);
            Sfx.Play("combo", 0.9f, 0.9f + boomChain * 0.04f);
        }
        AddRing(p, R * 1.3f, new Color(1f, 0.75f, 0.35f, 0.5f));
        FxKit.Explosion(W(p), R * K * 0.6f);
        Debris(p, new Color(1f, 0.7f, 0.28f), 16, 1.5f); Debris(p, new Color(1f, 0.35f, 0.2f), 10, 1.2f);
        Sfx.Play("boom", 0.8f, UnityEngine.Random.Range(0.9f, 1.1f)); Sfx.Vibrate();
        FxKit.Shockwave(W(p), R * K * 2.9f, new Color(1f, 0.78f, 0.42f, 0.7f), 0.38f);
        FxKit.Splash(W(p), App.Mobile ? 8 : 16, 1.5f);
        FxKit.Embers(W(p, 0.3f), R * K, App.Mobile ? 6 : 16);
        camZoom = Mathf.Max(camZoom, 0.3f);
        Later(0.09f, () => { if (world != null) { FxKit.Shockwave(W(p), R * K * 2.1f, new Color(1f, 0.95f, 0.85f, 0.45f), 0.3f); FxKit.PopFlash(W(p, 0.6f), R * K * 1.2f); } });
        Later(0.07f, () =>
        {
            foreach (var b in blocks.ToArray()) if (b.alive && Vector2.Distance(b.p, p) < R + 20) { b.hitDir = b.p - p; Damage(b, dmg); }
            PushDucks(p, R + 60, 700);
            foreach (var b in blocks)
                if (b.alive && b.type == "ring")
                {   // blast wave shoves surviving float rings away: explosions can launch a ring into the pile
                    var dl = b.p - p; float dist = Mathf.Max(1, dl.magnitude);
                    if (dist < R + 60) b.vel += dl / dist * (1 - dist / (R + 60)) * 900;
                }
        });
    }

    void PushDucks(Vector2 p, float R, float force)
    {
        foreach (var d in ducks)
        {
            var dl = d.p - p; float dist = Mathf.Max(1, dl.magnitude);
            if (dist < R) { d.v += dl / dist * (1 - dist / R) * force; d.hot = true; }
        }
    }

    void FireLaser(Block b)
    {
        Shake(0.35f); HitStop(0.04f);
        PopText(b.dir == "h" ? "XOÁ HÀNG!" : "XOÁ CỘT!", b.p, new Color(0.88f, 0.8f, 1f), 56);
        Sfx.Play("laser");
        for (int i = 0; i <= 12; i++) { var q = hzLine(b, i / 12f); FxKit.Sparkle(W(q), new Color(0.8f, 0.7f, 1f), 2); }
        // beam visual
        var beam = Art.Prim(PrimitiveType.Cube, fx, Vector3.zero, Vector3.one, Art.Fade(new Color(0.85f, 0.75f, 1f, 0.9f), 1.5f));
        bool hz = b.dir == "h";
        beam.position = hz ? new Vector3(0, 0.4f, W(b.p).z) : new Vector3(W(b.p).x, 0.4f, 0);
        beam.localScale = hz ? new Vector3(TW * K, 0.15f, 0.35f) : new Vector3(0.35f, 0.15f, TH * K);
        rings.Add(new Ring { t = beam, m = beam.GetComponent<Renderer>().sharedMaterial, life = 0.4f, max = 0.4f, r0 = -1, c = new Color(0.85f, 0.75f, 1f, 0.9f) });
        Later(0.06f, () =>
        {
            bool vault = false;
            foreach (var o in blocks.ToArray())
                if (o.alive && (hz ? Mathf.Abs(o.p.y - b.p.y) < 22 : Mathf.Abs(o.p.x - b.p.x) < 22))
                {
                    if (!o.Hard && Sealed(o)) vault = true;
                    Damage(o, 99);
                }
            if (vault) { BigText("MỞ KÉT!", new Color(1f, 0.85f, 0.3f)); Sfx.Play("combo", 0.8f, 1.2f); }   // the key-laser puzzle (level 28/30) pays off out loud
        });
    }

    // a piece walled in by stone on all four sides (a sealed vault cell): only a laser or a blast can reach it
    bool Sealed(Block o)
    {
        int walls = 0;
        foreach (var d in new[] { new Vector2(40, 0), new Vector2(-40, 0), new Vector2(0, 40), new Vector2(0, -40) })
        {
            var q = o.p + d; bool hit = false;
            foreach (var s in blocks) if (s.alive && s.type == "stone" && (s.p - q).sqrMagnitude < 100) { hit = true; break; }
            if (!hit) foreach (var s in blocks) if (s.alive && s != o && !s.Hard && (s.p - q).sqrMagnitude < 100 && Sealed1(s, o)) { hit = true; break; }
            if (hit) walls++;
        }
        return walls == 4;
    }
    // a neighbour inside the same vault counts as wall (2-cell vaults): it must itself touch stone on its other three sides
    bool Sealed1(Block s, Block from)
    {
        int w = 0;
        foreach (var d in new[] { new Vector2(40, 0), new Vector2(-40, 0), new Vector2(0, 40), new Vector2(0, -40) })
        {
            var q = s.p + d; if ((from.p - q).sqrMagnitude < 100) continue;
            foreach (var t in blocks) if (t.alive && t.type == "stone" && (t.p - q).sqrMagnitude < 100) { w++; break; }
        }
        return w == 3;
    }

    static Vector2 hzLine(Block b, float f) => b.dir == "h" ? new Vector2(Mathf.Lerp(TX, TX + TW, f), b.p.y) : new Vector2(b.p.x, Mathf.Lerp(TY, TY + TH, f));

    void Crash(Block pl)
    {
        pl.alive = false; pl.falling = 0; Shake(0.6f); Flash(0.3f); HitStop(0.07f);
        if (pl.view) Destroy(pl.view.gameObject);
        AddRing(pl.p, pl.w * 0.55f, new Color(0.85f, 0.65f, 0.4f, 0.7f));
        for (int i = 0; i < 6; i++) Debris(pl.p + new Vector2(UnityEngine.Random.Range(-pl.w / 2, pl.w / 2), 0), new Color(0.72f, 0.51f, 0.29f), 4, 1.2f);
        int k = 0;
        foreach (var o in blocks.ToArray().OrderBy(o => Mathf.Abs(o.p.x - pl.p.x)))
            if (o.alive && Mathf.Abs(o.p.x - pl.p.x) < pl.w / 2 + 26 && Mathf.Abs(o.p.y - pl.p.y) < pl.h / 2 + 30)
            {
                if (o.under == pl) o.under = null;
                if (pl.shelf) { var it = o; Later(0.03f * k++, () => { if (it.alive) { Damage(it, 99); Splash(it.p, 4); } }); }   // shelf: things tumble off one after another
                else Damage(o, 99);
            }
        if (pl.shelf) { BigText("ĐỔ KỆ!", new Color(1f, 0.75f, 0.4f)); Sfx.Play("crash", 1f, 0.8f); }
        PushDucks(pl.p, pl.w * 0.6f, 600);
        BigText("RẦM!", new Color(1f, 0.7f, 0.3f)); Sfx.Play("crash"); Sfx.Vibrate();
        FxKit.Smoke(W(pl.p), pl.w * K * 0.45f, 16); FxKit.Splash(W(pl.p), 20, 1.6f);
    }

    void ZapFrom(Block from)
    {
        var near = blocks.Where(o => o.alive && o != from && !Covered(o) && !o.Hard && Vector2.Distance(o.p, from.p) < 150)
            .OrderBy(o => Vector2.Distance(o.p, from.p)).Take(3).ToList();
        foreach (var o in near)
        {
            Bolt(from.p, o.p, new Color(0.75f, 0.95f, 1f), 0.08f);
            var target = o; Later(0.05f, () => Damage(target, 1));
        }
        if (near.Count > 0) Sfx.Play("zap", 0.7f);
    }

    void Bolt(Vector2 a, Vector2 b, Color c, float width)
    {
        var go = new GameObject("Zap"); go.transform.SetParent(fx, false);
        var lr = go.AddComponent<LineRenderer>();
        lr.sharedMaterial = LineMat; lr.startColor = lr.endColor = c;
        lr.widthMultiplier = width; lr.positionCount = 7; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        zaps.Add(new Zap { lr = lr, a = a, b = b, life = 0.25f });
    }

    static Material LineMat { get { if (trailMat == null) trailMat = new Material(Shader.Find("Sprites/Default")); return trailMat; } }

    // ---------- special ducks ----------
    void RainbowBurst(Duck d)
    {
        var targets = blocks.Where(b => b.alive && !Covered(b) && !b.Hard && b.falling <= 0)
            .OrderBy(b => b.Goal ? 0 : 1).ThenBy(_ => UnityEngine.Random.value).Take(16).ToList();
        BigText("CẦU VỒNG!", new Color(1f, 0.55f, 0.85f)); Sfx.Play("frenzy", 0.9f, 1.3f); Shake(0.4f); Flash(0.45f); HitStop(0.06f);
        FxKit.StarBurst(W(d.p, 0.6f), 24); AddRing(d.p, 120, new Color(1f, 0.7f, 0.95f, 0.6f));
        var from = d.p;
        for (int i = 0; i < targets.Count; i++)
        {
            var b = targets[i]; var col = Color.HSVToRGB(i / (float)targets.Count, 0.55f, 1f);
            Later(0.04f * i + 0.05f, () =>
            {
                if (!b.alive) return;
                Bolt(from, b.p, col, 0.1f); FxKit.Sparkle(W(b.p), col, 4);
                Damage(b, 2); Sfx.Play("zap", 0.4f, 1f + UnityEngine.Random.value * 0.4f);
            });
        }
    }

    // ---------- floating UI tags (who is special, what a chest gives) ----------
    readonly List<RectTransform> tags = new List<RectTransform>();
    static Texture2D tagDuckIcon;
    RectTransform MakeTag(string text, Color bg, bool duckIcon)
    {
        var p = UIKit.Panel(dynLayer, bg, "Tag"); p.raycastTarget = false;
        var o = p.gameObject.AddComponent<Outline>(); o.effectColor = new Color(1, 1, 1, 0.9f); o.effectDistance = new Vector2(2, -2);
        var rt = p.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(duckIcon ? 160 : 28 + text.Length * 19, 50);
        var l = UIKit.Label(rt, text, 30, Color.white); l.raycastTarget = false; l.fontStyle = FontStyle.Bold;
        if (duckIcon)
        {
            if (tagDuckIcon == null) tagDuckIcon = Resources.Load<Texture2D>("Art/duck_normal") ?? LevelLibrary.ArtTexture("duck", false);
            var ic = UIKit.Rect("Icon", rt).gameObject.AddComponent<RawImage>(); ic.texture = tagDuckIcon; ic.raycastTarget = false;
            UIKit.Place(ic.rectTransform, 0, 0.5f, 30, 2, 40, 34);
            l.rectTransform.offsetMin = new Vector2(44, 0);
        }
        tags.Add(rt); return rt;
    }
    // 2026-12-09 "the shooting spots should play differently": outer docks = DỘI (each wall bounce +1 damage, keeps speed),
    // the inner dock = MẠNH (its first hit deals +1). Tutorial levels and single-dock levels have none.
    readonly List<string> dockPerks = new List<string>(); readonly List<RectTransform> dockTags = new List<RectTransform>();
    void SetupDockPerks()
    {
        dockPerks.Clear(); foreach (var t in dockTags) if (t) { tags.Remove(t); Destroy(t.gameObject); } dockTags.Clear();
        bool on = level > LevelLibrary.Onboarding && level <= LevelLibrary.Count && docks.Count >= 2;
        float minX = 1e9f, maxX = -1e9f; foreach (var p in docks) { minX = Mathf.Min(minX, p.x); maxX = Mathf.Max(maxX, p.x); }
        for (int i = 0; i < docks.Count; i++)
        {
            string k = !on ? "" : maxX - minX < 60 ? (i == 0 ? "power" : "") : docks[i].x <= minX + 1 || docks[i].x >= maxX - 1 ? "bank" : "power";
            if (on && docks.Count == 2 && k == "bank" && docks[i].x >= maxX - 1) k = "power";   // two docks: one of each
            dockPerks.Add(k);
            RectTransform tg = null;
            if (k == "bank") tg = MakeTag("DỘI +1", new Color(0.15f, 0.6f, 0.85f), false);
            else if (k == "power") tg = MakeTag("MẠNH", new Color(0.92f, 0.45f, 0.12f), false);
            if (tg != null) tg.localScale = Vector3.one * 0.7f;
            dockTags.Add(tg);
        }
    }
    void UpdateDockTags()
    {
        bool vis = introTimer <= 0 && state == "play";
        for (int i = 0; i < dockTags.Count && i < docks.Count; i++)
        {
            var t = dockTags[i]; if (!t) continue;
            if (t.gameObject.activeSelf != vis) t.gameObject.SetActive(vis);
            t.anchoredPosition = WorldToHud(W(docks[i] + new Vector2(0, 48), 0.1f));
        }
    }
    static Color HpCol(int hp) => hp >= 3 ? new Color(0.85f, 0.2f, 0.25f) : hp == 2 ? new Color(0.95f, 0.5f, 0.1f) : new Color(0.25f, 0.6f, 0.3f);   // 3 red, 2 orange, 1 green
    void UpdateHpTags()
    {   // the number sits on the piece and counts down as it is hit; gone with the piece
        foreach (var b in blocks)
        {
            if (b.hpTag == null) continue;
            if (!b.alive || b.view == null) { tags.Remove(b.hpTag); Destroy(b.hpTag.gameObject); b.hpTag = null; continue; }
            if (b.hp != b.hpShown)
            {
                b.hpShown = b.hp; var l = b.hpTag.GetComponentInChildren<Text>(); if (l) l.text = b.hp.ToString();
                b.hpTag.GetComponent<Image>().color = HpCol(b.hp); b.hpTag.localScale = Vector3.one * 1.0f;   // pops on a hit, settles back below
            }
            b.hpTag.localScale = Vector3.Lerp(b.hpTag.localScale, Vector3.one * 0.72f, Time.unscaledDeltaTime * 8f);
            b.hpTag.anchoredPosition = WorldToHud(W(b.p, 0.75f));
            bool vis = introTimer <= 0 && state == "play"; if (b.hpTag.gameObject.activeSelf != vis) b.hpTag.gameObject.SetActive(vis);
        }
    }
    void ClearTags() { foreach (var tg in tags) if (tg) Destroy(tg.gameObject); tags.Clear(); }
    // 2026-12-08 feedback "improve the special ducks": when one reaches the dock the hint bar names it and its power
    string SpecialLine()
    {
        if (shotsTaken == 0 || loaded == null || loaded.kind == "normal" || KindTag(loaded.kind) == null) return null;   // the first shot keeps the level's own hint (the lesson)
        string use = loaded.kind == "bomb" ? "nổ tung cả vùng quanh chỗ va" : loaded.kind == "zap" ? "phóng sét sang các món gần đó"
                   : loaded.kind == "rocket" ? "bay xuyên thẳng qua cả hàng" : loaded.kind == "rainbow" ? "sét đánh 16 món cùng lúc" : "nặng: phá chồng đĩa chỉ 1 phát";
        return "<color=#" + ColorUtility.ToHtmlStringRGB(KindColor(loaded.kind)) + "><b>VỊT " + KindTag(loaded.kind) + "</b></color> trên ụ: " + use;
    }
    static string KindTag(string kind) => kind == "bomb" ? "BOM" : kind == "zap" ? "SÉT" : kind == "rocket" ? "TÊN LỬA" : kind == "rainbow" ? "CẦU VỒNG" : kind == "heavy" ? "SẮT" : null;
    static Color KindColor(string kind) => kind == "bomb" ? new Color(1f, 0.38f, 0.32f) : kind == "zap" ? new Color(0.25f, 0.62f, 1f)
        : kind == "rocket" ? new Color(1f, 0.55f, 0.2f) : kind == "rainbow" ? new Color(0.85f, 0.4f, 0.9f) : new Color(0.45f, 0.5f, 0.62f);

    readonly List<(RectTransform rt, Vector2 from, Duck d, float t)> hatchFliers = new List<(RectTransform, Vector2, Duck, float)>();
    void UpdateHatchFliers(float rdt)
    {
        for (int i = hatchFliers.Count - 1; i >= 0; i--)
        {
            var f = hatchFliers[i]; f.t += rdt / 0.55f; hatchFliers[i] = f;
            if (f.rt == null || f.d == null || f.d.view == null || f.t >= 1f)
            {
                if (f.rt) Destroy(f.rt.gameObject);
                if (f.d != null && f.d.view != null) { FxKit.StarBurst(W(f.d.p, 0.8f), 10); Sfx.Play("star", 0.7f, 1.6f); }
                hatchFliers.RemoveAt(i); continue;
            }
            var to = WorldToHud(W(f.d.p, 0.6f));
            var mid = (f.from + to) / 2 + new Vector2(160, 120);
            float e = f.t * f.t * (3 - 2 * f.t);
            f.rt.anchoredPosition = Vector2.Lerp(Vector2.Lerp(f.from, mid, e), Vector2.Lerp(mid, to, e), e);
            f.rt.localScale = Vector3.one * (1f + Mathf.Sin(f.t * Mathf.PI) * 0.6f);
            f.rt.localEulerAngles = new Vector3(0, 0, f.t * 540f);
        }
    }

    // 2026-12-09 puzzle pass: the duck line is set by the level only - no specials hatched mid-level, no streak gifts,
    // so the player can plan the whole line from the first shot
    const bool HATCH_ON = false;
    void HatchSpecial(string kind, string name, Color col)
    {
        // a special never adds a shot: it upgrades ONE plain duck waiting in the tray (no plain duck left -> no reward)
        if (!HATCH_ON || TrayNormals() <= 0) return;
        SeqAddSpecial(kind, loaded == null || loaded.kind == "normal"); trayPulse = 1f;   // straight onto the dock: the reward is ready to fire
        var d = loaded; if (d == null) return;
        d.spawnT = 0.45f;
        var star = UIKit.Dot(dynLayer, new Color(1f, 0.85f, 0.25f), "HatchStar"); star.raycastTarget = false;
        var so = star.gameObject.AddComponent<Outline>(); so.effectColor = Color.white; so.effectDistance = new Vector2(3, -3);
        star.rectTransform.anchorMin = star.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); star.rectTransform.sizeDelta = new Vector2(46, 46);
        var from = WorldToHudFromRect(comboBar != null && comboBar.gameObject.activeInHierarchy ? comboBar : scoreTxt.rectTransform);
        hatchFliers.Add((star.rectTransform, from, d, 0f));   // little hop + splash so the player sees which duck changed
        BigText(name + "!", col); Sfx.Play("star", 1f, 1.3f); Sfx.Play("quack", 0.8f, 1.3f);
        FxKit.StarBurst(W(d.p, 0.8f), 18);
    }

    // next locked-in-reach tier for the live combo text; maxed = best unlocked tier already reached
    (string kind, string name, int need, bool maxed) NextTier(int n)
    {
        bool any = false; string best = null;
        for (int i = TIERS.Length - 1; i >= 0; i--)
        {
            if (!LevelLibrary.Unlocked(TIERS[i].kind, level)) continue;
            any = true;
            if (n < TIERS[i].need) return (TIERS[i].kind, TIERS[i].name, TIERS[i].need, false);
            best = TIERS[i].name;
        }
        return any ? (null, best, 0, true) : (null, null, 0, false);
    }

    // =====================================================================
    // DUCK TRAY + DOCKS: pick WHICH duck (tray) and WHERE it launches from (dock), then aim
    // =====================================================================
    readonly List<Vector2> docks = new List<Vector2>(); readonly List<string> traySpecials = new List<string>();
    readonly List<Transform> dockViews = new List<Transform>();
    Duck loaded; int dock; string loadKind = "normal"; bool trayDirty = true; float trayPulse;
    RectTransform trayRoot;
    readonly List<(RectTransform rt, Image bg, Text count, string kind)> trayChips = new List<(RectTransform, Image, Text, string)>();
    static readonly Dictionary<string, Texture2D> duckIcons = new Dictionary<string, Texture2D>();
    static Material dockMat, dockRimMat;

    int TrayNormals() => Mathf.Max(0, moves - traySpecials.Count);
    // 2026-12-08 feedback "no picking ducks: a fixed line, one after another, so the player knows what comes next":
    // seq is the whole line in firing order, seq[0] = the duck on the dock. Its length always equals `moves`
    // (extra ducks join at the back as plain ones); traySpecials is rebuilt from it.
    readonly List<string> seq = new List<string>();
    void SyncSeq()
    {
        if (seq.Count == moves && traySpecials.Count == SeqSpecials()) return;
        while (seq.Count < moves) seq.Add("normal");
        while (seq.Count > Mathf.Max(0, moves)) { int i = seq.LastIndexOf("normal"); seq.RemoveAt(i > 0 ? i : seq.Count - 1); }
        traySpecials.Clear(); foreach (var k in seq) if (k != "normal") traySpecials.Add(k);
        trayDirty = true;
    }
    int SeqSpecials() { int n = 0; for (int i = 0; i < seq.Count; i++) if (seq[i] != "normal") n++; return n; }
    // a special joins the line: it upgrades the duck on the dock when that one is plain, else the next plain one
    void SeqAddSpecial(string kind, bool onDock)
    {
        SyncSeq();
        int at = onDock && seq.Count > 0 && seq[0] == "normal" ? 0 : seq.FindIndex(1, x => x == "normal");
        if (at < 0) { seq.Insert(Mathf.Min(1, seq.Count), kind); moves = seq.Count; } else seq[at] = kind;
        traySpecials.Clear(); foreach (var k in seq) if (k != "normal") traySpecials.Add(k);
        if (at == 0) { loadKind = kind; LoadDuck(false); }
        trayDirty = true;
    }
    // level start: the level's own specials sit in fixed slots (2nd, 4th, 6th ...) - the first shot is always a plain duck
    void BuildSeq()
    {
        var sp = new List<string>(traySpecials); seq.Clear();
        for (int i = 0; i < moves; i++) seq.Add("normal");
        for (int j = 0; j < sp.Count; j++) { int at = Mathf.Min(seq.Count - 1, 1 + j * 2); while (at < seq.Count - 1 && seq[at] != "normal") at++; seq[at] = sp[j]; }
        traySpecials.Clear(); foreach (var k in seq) if (k != "normal") traySpecials.Add(k);
    }
    List<string> TrayKinds()
    {
        var ks = new List<string>(); if (TrayNormals() > 0) ks.Add("normal");
        foreach (var k in traySpecials) if (!ks.Contains(k)) ks.Add(k);
        return ks;
    }
    int TrayCount(string k)
    {   // plain loop: called every frame by the tray HUD, so no LINQ / closure garbage
        if (k == "normal") return TrayNormals();
        int n = 0; for (int i = 0; i < traySpecials.Count; i++) if (traySpecials[i] == k) n++;
        return n;
    }
    static readonly string[] xStr = Enumerable.Range(0, 100).Select(i => "x" + i).ToArray();
    static string XStr(int n) => n >= 0 && n < 100 ? xStr[n] : "x" + n;   // cached "x7" labels: no per-frame string building

    // put a duck of the chosen kind on the current dock (or re-skin the one already there)
    void LoadDuck(bool intro)
    {
        if (moves <= 0 || (state != "play" && !intro)) return;
        SyncSeq(); loadKind = seq.Count > 0 ? seq[0] : "normal";   // the line decides which duck comes next
        var at = docks[Mathf.Clamp(dock, 0, docks.Count - 1)];
        if (loaded == null)
        {
            ClearDock(at);
            loaded = NewDuck(at, loadKind); loaded.special = loadKind == "rocket" || loadKind == "rainbow";
            loaded.spawnT = intro ? 0.7f : 0.45f; loaded.introDrop = true;
        }
        else if (loaded.kind != loadKind) SetKind(loaded, loadKind, loadKind == "rocket" || loadKind == "rainbow");
        trayDirty = true;
    }
    void ChooseKind(string k)
    {
        return;   // 2026-12-08: no picking - ducks come in their fixed line
#pragma warning disable CS0162
        if (moving || state != "play" || TrayCount(k) <= 0) return;
        bool changed = loaded == null || loaded.kind != k;
        loadKind = k; LoadDuck(false);
        if (changed && loaded != null)
        {   // the picked duck "jumps" from the rug onto the dock: sparkle on the rug, then it plops in from above
            foreach (var r in rugDucks) if (r.kind == k && r.view) { FxKit.Sparkle(r.view.position + Vector3.up * 0.5f, KindColor(k), App.Mobile ? 5 : 9); r.view.localScale *= 1.25f; }
            loaded.spawnT = 0.32f; loaded.introDrop = true; idleT = 0;
            FxKit.StarBurst(W(loaded.p, 0.4f), App.Mobile ? 6 : 10);
        } if (k == "heavy") { if (level == 4 && !tutKind) hint = ""; tutKind = true; }
        if (loaded != null) { PopText(k == "normal" ? "Vịt thường" : Cap(KindTag(k) ?? k), loaded.p + new Vector2(0, -60), KindColor(k), 40); Sfx.Play("quack", 0.5f, k == "heavy" ? 0.8f : 1.2f); }
#pragma warning restore CS0162
    }
    void MoveToDock(int i)
    {
        if (loaded == null || moving || i == dock) { dock = i; return; }
        dock = i; var at = docks[i]; ClearDock(at);
        FxKit.Ripple(W(loaded.p), 0.9f); Splash(loaded.p, 5);
        loaded.p = at; loaded.v = Vector2.zero; loaded.spawnT = 0.3f; loaded.introDrop = true;
        Sfx.Play("squeak", 0.4f, 1.5f); hintReady = false; hintSearch = -1; idleT = 0; if (hintShown) HideHint();
    }
    // nudge parked ducks off a dock so the new duck doesn't spawn inside one
    void ClearDock(Vector2 at)
    {
        foreach (var o in ducks)
        {
            if (o == loaded) continue; var dl = o.p - at; float need = o.r * 2 + 4;
            if (dl.sqrMagnitude < need * need) o.p = at + (dl.sqrMagnitude > 1 ? dl.normalized : Vector2.right) * need;
        }
    }

    void BuildDocks()
    {
        if (dockMat == null) { dockMat = Art.Mat(new Color(0.55f, 0.87f, 0.55f), 0.45f); dockRimMat = Art.Mat(new Color(0.3f, 0.62f, 0.42f), 0.35f); }
        foreach (var dv in dockViews) if (dv) Destroy(dv.gameObject); dockViews.Clear();
        foreach (var at in docks)
        {   // lily pad launch dock: green pad with a pale rim and a notch
            // lily pad launch dock, lifted clear of the water (no z-fighting flicker), darker green rim instead of white
            var root = Art.Root("Dock", world); root.position = W(at, 0.07f);
            if (!DuckMeshArt.TryDock(root))
            {
                Art.Prim(PrimitiveType.Cylinder, root, Vector3.zero, new Vector3(1.04f, 0.03f, 1.04f), dockRimMat);
                Art.Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.022f, 0), new Vector3(0.9f, 0.03f, 0.9f), dockMat);
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = !App.Mobile; }
            dockViews.Add(root);
        }
    }
    void UpdateDocks(float dt)
    {
        for (int i = 0; i < dockViews.Count; i++)
        {
            var v = dockViews[i]; if (!v) continue;
            bool act = i == dock;   // still and calm: no spinning or pulsing (it read as jitter under the duck)
            bool suggest = hintShown && hintReady && i == hintBestDock && i != dock;   // the hint's better dock breathes gently
            float s = act ? 1.06f : suggest ? 1.0f + Mathf.Sin(Time.unscaledTime * 5f) * 0.08f : 0.88f;
            v.localScale = Vector3.Lerp(v.localScale, Vector3.one * s, 1 - Mathf.Exp(-10f * dt));
        }
    }

    // ---------- the waiting ducks stand on the bath rug: tap one to put that kind on the dock ----------
    float rugZ = float.NaN;
    readonly List<(string kind, Transform view, RectTransform tag)> rugDucks = new List<(string, Transform, RectTransform)>();
    string rugSig = "";
    void ClearRug() { foreach (var r in rugDucks) { if (r.view) Destroy(r.view.gameObject); if (r.tag) { tags.Remove(r.tag); Destroy(r.tag.gameObject); } } rugDucks.Clear(); rugSig = ""; }
    void UpdateRug(float dt)
    {
        bool show = state == "play" && !float.IsNaN(rugZ);
        var ks = new List<string>();
        if (show) for (int i = 1; i < seq.Count && ks.Count < 3; i++) ks.Add(seq[i]);   // 2026-12-09 "simpler": only the next three   // the next ducks in firing order (seq[0] is on the dock)
        string sig = string.Join(",", ks);
        if (sig != rugSig)
        {
            ClearRug(); rugSig = sig;
            float gap = 1.6f, x0 = -gap;   // fixed slots from the left: the next duck is always first
            for (int i = 0; i < ks.Count; i++)
            {
                var tmp = new Duck { kind = ks[i] }; BuildDuckView(tmp);
                var v = tmp.view; v.position = new Vector3(x0 + i * gap, -0.22f, rugZ + 0.05f);
                v.localScale = Vector3.one * 17 * 2 * K * DUCK_VIS * 1.05f;
                v.rotation = Quaternion.Euler(0, 180f + (i - (ks.Count - 1) / 2f) * -12f, 0);   // facing the player, fanned a little
                var ring = v.Find("Ring"); if (ring) ring.gameObject.SetActive(false);
                if (tmp.trail) tmp.trail.emitting = false;
                // no counters: the line itself is the info; a special duck gets its name under its feet
                RectTransform tag = ks[i] != "normal" ? MakeTag(Cap(KindTag(ks[i]) ?? ks[i]), KindColor(ks[i]), false) : null;
                rugDucks.Add((ks[i], v, tag));
            }
        }
        for (int i = 0; i < rugDucks.Count; i++)
        {
            var r = rugDucks[i]; if (!r.view) continue;
            bool sel = i == 0;   // the next one in line bobs; the rest wait smaller
            float hop = sel ? Mathf.Abs(Mathf.Sin(Time.unscaledTime * 3f)) * 0.12f : Mathf.Sin(Time.unscaledTime * 2f + i) * 0.02f;
            var basePos = new Vector3(r.view.position.x, -0.22f + hop, rugZ + 0.05f); r.view.position = basePos;
            float s = 17 * 2 * K * DUCK_VIS * (sel ? 1.15f : 0.95f - i * 0.05f);
            r.view.localScale = Vector3.Lerp(r.view.localScale, Vector3.one * s, 1 - Mathf.Exp(-12f * dt));
            if (r.tag)
            {
                r.tag.anchoredPosition = WorldToHud(new Vector3(basePos.x, -0.2f, rugZ - 0.46f));   // under its feet: the duck stays visible
                r.tag.localScale = Vector3.one * (sel ? 1.0f : 0.85f);
                bool tv = introTimer <= 0; if (r.tag.gameObject.activeSelf != tv) r.tag.gameObject.SetActive(tv);   // never on top of the level card
            }
        }
    }
    // screen-space pick of a rug duck (generous radius)
    bool TryPickRugDuck(Vector3 screen)
    {
        float best = Screen.height * 0.055f; string kind = null;
        foreach (var r in rugDucks)
        {
            if (!r.view) continue; var sp = cam.WorldToScreenPoint(r.view.position + Vector3.up * 0.35f);
            float dd = Vector2.Distance(sp, screen); if (dd < best) { best = dd; kind = r.kind; }
        }
        return false;   // the line is fixed: rug ducks are not buttons
    }

    // 2026-12-09 feedback: no stars - a level is passed or not (the HUD star row, the "3 sao" pill, the win-card stars and the map stars are off)
    const bool STARS_ON = false;
    static string StarLeft(int stars, int left) => left > 0 ? stars + " sao: còn " + left + " vịt" : stars + " sao: phát này!";   // the duck in flight is the last one for these stars
    Image starCapBg; RectTransform starPreviewRoot, topBarRt, boosterBarRt; float lastCanvasScale; int lastSafeVer = -1;
    Texture2D DuckIcon(string kind)
    {
        if (duckIcons.TryGetValue(kind, out var t) && t) return t;
        var drawn = Resources.Load<Texture2D>("Art/duck_" + kind);   // hand-drawn sticker icons (Gemini)
        if (drawn != null) return duckIcons[kind] = drawn;
        Color body = kind == "heavy" ? new Color(0.62f, 0.66f, 0.76f) : kind == "bomb" ? new Color(1f, 0.42f, 0.36f) : kind == "zap" ? new Color(0.45f, 0.75f, 1f)
                   : kind == "rocket" ? new Color(1f, 0.62f, 0.25f) : kind == "rainbow" ? new Color(0.85f, 0.55f, 1f) : new Color(1f, 0.85f, 0.29f);
        return duckIcons[kind] = LevelLibrary.DuckIcon(body);
    }
    void BuildTray()
    {
        trayRoot = UIKit.Panel(hud, new Color(1f, 0.98f, 0.94f, 0.96f), "DuckTray").rectTransform;
        UIKit.Place(trayRoot, 0.5f, 0, 0, 192, 1000, 122);
        var sh = trayRoot.gameObject.AddComponent<Shadow>(); sh.effectColor = new Color(0.35f, 0.25f, 0.55f, 0.35f); sh.effectDistance = new Vector2(0, -8);
        UIKit.Gloss(trayRoot, 0.35f);
    }
    void UpdateTray(float dt)
    {
        if (trayRoot == null) return;
        if (trayRoot.gameObject.activeSelf) trayRoot.gameObject.SetActive(false);   // the tray lives on the rug now (3D ducks)
        if (state == "play") SyncSeq();
        UpdateRug(dt);
        bool show = state == "play";
        if (!show) return;
        trayPulse = Mathf.Max(0, trayPulse - dt * 2f);
        var ks = TrayKinds();
        bool changed = ks.Count != trayChips.Count;
        for (int i = 0; !changed && i < ks.Count; i++) if (trayChips[i].kind != ks[i]) changed = true;
        if (trayDirty || changed)
        {
            trayDirty = false;
            foreach (var c in trayChips) if (c.rt) Destroy(c.rt.gameObject); trayChips.Clear();
            float w = Mathf.Min(200f, 960f / Mathf.Max(1, ks.Count)), x0 = -(ks.Count - 1) * w / 2f;
            for (int i = 0; i < ks.Count; i++)
            {
                string k = ks[i];
                var b = UIKit.Btn(trayRoot, "", Color.white, Ink, 30, () => ChooseKind(k), "Chip_" + k);
                var rt = (RectTransform)b.transform; UIKit.Place(rt, 0.5f, 0.5f, x0 + i * w, 0, w - 16, 104);
                var bg = b.GetComponent<Image>();
                var ic = UIKit.Rect("Icon", rt).gameObject.AddComponent<RawImage>(); ic.texture = DuckIcon(k); ic.raycastTarget = false;
                UIKit.Place(ic.rectTransform, 0.5f, 0.5f, -30, 12, 76, 76);
                var cnt = UIKit.Outlined(UIKit.Label(rt, "x" + TrayCount(k), 36, Color.white), Ink, 3); cnt.raycastTarget = false;
                UIKit.Place(cnt.rectTransform, 0.5f, 0.5f, 40, 12, 90, 50);
                var nm = UIKit.Label(rt, k == "normal" ? "Thường" : Cap(KindTag(k) ?? k), 22, Ink); nm.raycastTarget = false;
                UIKit.Place(nm.rectTransform, 0.5f, 0.5f, 0, -32, w - 20, 30);
                trayChips.Add((rt, bg, cnt, k));
            }
        }
        foreach (var c in trayChips)
        {
            if (!c.rt) continue;
            bool sel = loaded != null ? loaded.kind == c.kind : loadKind == c.kind;
            c.bg.color = sel ? new Color(0.7f, 0.92f, 0.6f) : Color.white;   // green: reads against every duck colour
            float s = sel ? 1.05f + Mathf.Sin(Time.unscaledTime * 5f) * 0.02f : 1f;
            c.rt.localScale = Vector3.one * (s + trayPulse * 0.08f);
            string tx = XStr(TrayCount(c.kind)); if (c.count.text != tx) c.count.text = tx;
        }
    }

    // ---------- aim help: forgiving power + a magnet onto the pieces that matter ----------
    // even a short pull sends the duck a fair way (a weak flick used to stop dead and feel random)
    static float EffPull(float z) => Mathf.Lerp(MAX_PULL * 0.4f, MAX_PULL, Mathf.Clamp01(z / MAX_PULL));
    Vector2? assistPt; float lastAssistClick;
    // aiming within a few degrees of a key piece (bath bomb, laser, domino, pipe, chest, a parked duck...) snaps straight onto it
    Vector2 AimAssist(Duck d, Vector2 dir, float pull)
    {
        assistPt = null; if (d == null) return dir;
        float reach = 260 + pull * 4.5f + 120f;
        bool easy = level > LevelLibrary.Onboarding && level <= LevelLibrary.Count && LevelLibrary.Tier(level) == 0;
        float best = 4f; Vector2 res = dir;
        void Try(Vector2 at)
        {
            var to = at - d.p; float dist = to.magnitude; if (dist < 35 || dist > reach) return;
            float a = Mathf.Abs(Vector2.SignedAngle(dir, to));
            if (a < best) { best = a; res = to / dist; assistPt = at; }
        }
        foreach (var b in blocks)
            if (b.alive && !Covered(b) && ((easy && !b.Hard) || b.type == "bathbomb" || b.type == "laser" || b.type == "domino" || b.type == "chest" || b.type == "tnt" || b.type == "ring" || b.type == "gold" || b.type == "screw")) Try(b.p);   // easy levels: every breakable piece pulls the aim
        foreach (var pt in portals) { Try(pt.a); Try(pt.b); }
        foreach (var o in ducks) if (o != d && !o.clone) Try(o.p);
        return res;
    }

    // ---------- shooting ----------
    // tutorial (levels 1-5): no skill needed. Every shot is bent down the lane and fired at full power.
    // tutorial lanes: the pieces left, grouped by direction from the duck (a gap of more than 9 degrees starts a new lane)
    List<(Vector2 c, float ang, float len)> TutLanes(Vector2 from)
    {
        var pts = blocks.Where(b => b.alive).Select(b => (p: b.p, a: Mathf.Atan2(b.p.x - from.x, from.y - b.p.y) * Mathf.Rad2Deg)).OrderBy(t => t.a).ToList();
        var res = new List<(Vector2, float, float)>(); int i = 0;
        while (i < pts.Count)
        {
            int j = i; while (j + 1 < pts.Count && pts[j + 1].a - pts[j].a < 9f) j++;
            Vector2 sum = Vector2.zero; float len = 0; for (int k = i; k <= j; k++) sum += pts[k].p;
            var c = sum / (j - i + 1); var dir = (c - from).normalized;
            for (int k = i; k <= j; k++) len = Mathf.Max(len, Vector2.Dot(pts[k].p - from, dir));
            res.Add((c, Mathf.Atan2(dir.x, -dir.y) * Mathf.Rad2Deg, len)); i = j + 1;
        }
        return res;
    }
    // tutorial (levels 1-5): no skill needed. Every shot is bent down the lane nearest to the aim and fired at full power.
    Vector2 TutorialAssist(Vector2 from, Vector2 v)
    {
        if (v.sqrMagnitude < 1f) return v;
        var lanes = TutLanes(from); if (lanes.Count == 0) return v;
        float va = Mathf.Atan2(v.x, -v.y) * Mathf.Rad2Deg;
        var best = lanes.OrderBy(l => Mathf.Abs(Mathf.DeltaAngle(l.ang, va))).First();
        var aim = (best.c - from).normalized;
        if (aim.y > -0.05f) return v.normalized * MAX_SPEED;   // nothing above the dock: leave the shot alone
        return aim * MAX_SPEED;
    }
    // one soft light band per lane that is left = "each band is one shot"
    readonly List<Transform> laneGuides = new List<Transform>(); Material laneMat;   // own material: its alpha pulses
    void BuildLaneGuides()
    {
        foreach (var g in laneGuides) if (g) Destroy(g.gameObject); laneGuides.Clear();
        if (level < 1 || level > LevelLibrary.Onboarding || ducks.Count == 0 || state != "play") return;
        Vector2 from = ducks[0].p;
        foreach (var l in TutLanes(from))
        {
            var dir = (l.c - from).normalized; float len = l.len + 40f; var mid = from + dir * (len / 2f);
            if (laneMat == null) { laneMat = Art.Fade(new Color(1f, 1f, 0.92f, 1f)); laneMat.mainTexture = LaneTex(); }
            // soft-edged glow strip (a hard translucent box read as a cheap overlay)
            var band = Art.Prim(PrimitiveType.Quad, world, W(mid, 0.03f), new Vector3(len * K, 110f * K, 1f), laneMat, new Vector3(90, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg, 0));
            band.name = "LaneGuide";
            var br = band.GetComponent<Renderer>(); br.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; br.receiveShadows = false;
            laneGuides.Add(band);
        }
    }
    // ---------- 2026-12-09 "Bắn lại": undo the last shot ----------
    // a snapshot is taken just before each player shot; undo rebuilds the level and puts every piece back where it was,
    // so the player can try another angle without replaying the whole level (puzzle feel: try, look, think, retry)
    class BSnap { public Vector2 p, vel; public int hp; public bool alive; public float mvPhase, mvCx, falling; }
    class Snap
    {
        public int moves, shotsTaken, streak, score, dock; public float fever, padClock; public bool frenzyReady, keySolved, gatesFlip;
        public readonly List<BSnap> b = new List<BSnap>(); public readonly List<(Vector2 p, string kind, bool keep)> d = new List<(Vector2, string, bool)>();
        public readonly List<string> seq = new List<string>();
    }
    const int UNDO_PER_LEVEL = 3;
    Snap undoSnap; int undoLeft = UNDO_PER_LEVEL; bool restoring; int undoShown = -1; Button undoBtn; Text undoTxt; CanvasGroup undoCg;
    bool UndoOn => level > LevelLibrary.Onboarding && level <= LevelLibrary.Count;
    void TakeSnap()
    {
        var sn = new Snap { moves = moves, shotsTaken = shotsTaken, streak = streak, score = score, dock = dock, fever = fever, padClock = padClock, frenzyReady = frenzyReady, keySolved = keySolved, gatesFlip = gatesFlip };
        foreach (var b in blocks) sn.b.Add(new BSnap { p = b.p, vel = b.vel, hp = b.hp, alive = b.alive, mvPhase = b.mvPhase, mvCx = b.mvCx, falling = b.falling });
        foreach (var d in ducks) if (d != loaded && !d.clone) sn.d.Add((d.p, d.kind, d.keep));
        sn.seq.AddRange(seq);
        undoSnap = sn;
    }
    void UndoShot()
    {
        if (undoSnap == null || undoLeft <= 0 || moving || state != "play" || boosterBusy || target != null || drag != null) return;
        var sn = undoSnap; undoSnap = null; int left = undoLeft - 1; bool las = lifeAtStake; lifeAtStake = false;   // Build -> Close must not charge a life
        restoring = true; Build(level); restoring = false;
        undoLeft = left; lifeAtStake = las;
        mechCard?.Hide(); introTimer = 0; introRoot.gameObject.SetActive(false); swoop = 0; curtainA = 0;
        if (blocks.Count != sn.b.Count) { Debug.LogWarning("Undo: block count changed, level restarted instead"); return; }
        for (int i = 0; i < blocks.Count; i++)
        {
            var b = blocks[i]; var q = sn.b[i];
            b.p = q.p; b.vel = q.vel; b.hp = q.hp; b.mvPhase = q.mvPhase; b.mvCx = q.mvCx; b.falling = q.falling; b.appear = 1; b.delay = 0;
            if (!q.alive)
            {
                b.alive = false;
                if (b.tag) { tags.Remove(b.tag); Destroy(b.tag.gameObject); b.tag = null; }
                if (b.view) Destroy(b.view.gameObject);
                b.view = null;   // hp badge goes on the next UpdateHpTags
            }
            else { if (b.view) b.view.position = W(b.p); UpdatePips(b); }
        }
        foreach (var ln in lines) ln.done = ln.m.All(x => !x.alive);
        // ducks: the parked / already-fired ones float back where they were
        foreach (var d in ducks.ToList())
        {
            if (d == loaded) continue;
            if (d.tag) { tags.Remove(d.tag); Destroy(d.tag.gameObject); d.tag = null; }
            if (d.view) Destroy(d.view.gameObject);
            ducks.Remove(d);
        }
        foreach (var q in sn.d) { var nd = NewDuck(q.p, q.kind); nd.passive = true; nd.keep = q.keep; nd.spawnT = 0; }
        moves = sn.moves; seq.Clear(); seq.AddRange(sn.seq); traySpecials.Clear(); foreach (var k in seq) if (k != "normal") traySpecials.Add(k);
        if (loaded != null) { if (loaded.view) Destroy(loaded.view.gameObject); ducks.Remove(loaded); loaded = null; }
        dock = Mathf.Clamp(sn.dock, 0, docks.Count - 1); LoadDuck(true); if (loaded != null) loaded.spawnT = 0.25f;
        fever = sn.fever; frenzyReady = sn.frenzyReady; shotsTaken = sn.shotsTaken; streak = sn.streak; score = sn.score; displayScore = score; padClock = sn.padClock;
        if (sn.keySolved) { keySolved = true; keyPts.Clear(); hint = ""; }
        gatesFlip = sn.gatesFlip; ApplyGates(); GateViews(99f);
        if (shotsTaken > 0) foreach (var k in keyTags) if (k) { tags.Remove(k); Destroy(k.gameObject); }
        foreach (var g in laneGuides) if (g) g.gameObject.SetActive(false);
        lastWarned = false; idleT = 0; trayDirty = true; RefreshHud();
        PopText("BẮN LẠI!", new Vector2(270, 520), new Color(1f, 0.75f, 0.35f), 64); Sfx.Play("squeak", 0.6f, 1.3f); Sfx.Play("pop", 0.5f, 0.9f);
    }
    void UpdateUndoBtn()
    {
        if (undoBtn == null) return;
        bool show = UndoOn && (state == "play" || state == "lose");
        if (undoBtn.gameObject.activeSelf != show) undoBtn.gameObject.SetActive(show);
        if (!show) return;
        bool ok = undoSnap != null && undoLeft > 0 && !moving && state == "play" && !boosterBusy && target == null;
        undoBtn.interactable = ok; undoCg.alpha = ok ? 1f : 0.5f;
        if (undoShown != undoLeft) { undoShown = undoLeft; undoTxt.text = "Bắn lại" + (char)10 + "<size=24>còn " + undoLeft + "</size>"; }
    }

    void Launch(Duck d, Vector2 v)
    {
        if (d == loaded && state == "play" && UndoOn) TakeSnap();
        if (d == loaded) leverUsed = false;
        foreach (var g in laneGuides) if (g) g.gameObject.SetActive(false);   // the guides have done their job once the shot is on its way
        // 2026-12-08 feedback "onboarding forces the shot": no more snapping the aim onto a lane - the player's own shot flies (the lanes stay as soft suggestions)
        if (d == loaded) { if (seq.Count > 0) seq.RemoveAt(0); if (d.kind != "normal") traySpecials.Remove(d.kind); loaded = null; d.passive = true; trayDirty = true; }
        d.v = v; d.hot = true; moves--; SyncSeq(); moving = true; shotClock = 0; shotsTaken++; if (Lives.Costs(level)) lifeAtStake = true; if (shotsTaken == 1) foreach (var k in keyTags) if (k) { tags.Remove(k); Destroy(k.gameObject); } shotSmash = 0; hint = level > LevelLibrary.Onboarding && !keySolved && keyName != "" ? levelTip : ""; pushes = 0; frenzyShot = false; shotBanks = 0; shotClears = 0; dominoFalls = 0;
        foreach (var k in ducks) k.charged = true;
        d.stretch = 0.22f; d.pullVis = 0;
        Sfx.Play("shoot"); Sfx.Play("squeak", 0.5f, 1.3f); Sfx.Buzz(18);
        FxKit.Shockwave(W(d.p), 1.5f, new Color(0.85f, 0.97f, 1f, 0.7f), 0.25f);   // launch ring on the water
        { var vn = v.normalized; camKick = new Vector3(vn.x, 0, -vn.y) * Mathf.Clamp01(v.magnitude / MAX_SPEED) * 0.16f; } FxKit.Splash(W(d.p), 6); FxKit.Ripple(W(d.p), 1.1f);
        if (d.special) d.spent = true;
        { int di = -1; float best = 1e9f; for (int i = 0; i < docks.Count; i++) { float dd = (docks[i] - d.p).sqrMagnitude; if (dd < best) { best = dd; di = i; } }
          d.perk = di >= 0 && di < dockPerks.Count ? dockPerks[di] : ""; d.bankPow = 0; d.powerUsed = false; }
        int saveAt = level > LevelLibrary.Onboarding && level <= LevelLibrary.Count ? (LevelLibrary.Tier(level) == 0 ? 10 : LevelLibrary.Tier(level) == 1 ? 8 : 6) : 6;   // easier tiers forgive more
        if (moves == 0 && !d.frenzy && state == "play" && GoalsLeft() <= saveAt)
        {   // last shot and so close: the duck drills through everything (frustration saver, feels great)
            d.frenzy = true; BigText("CƠ HỘI CUỐI!", new Color(1f, 0.85f, 0.3f)); Sfx.Play("frenzy", 0.8f, 1.2f); FxKit.StarBurst(W(d.p, 0.5f), 14);
        }
        if (d.kind == "rocket")
        {
            d.rocketT = ROCKET_TIME; d.v = v.normalized * ROCKET_SPEED;
            BigText("PHÓNG!", new Color(1f, 0.55f, 0.2f)); Sfx.Play("boom", 0.6f, 1.4f); Shake(0.25f);
        }
        if (d.kind == "rainbow") d.rainbowReady = true;
        if (frenzyReady)
        {
            frenzyReady = false; fever = 0; frenzyShot = true; d.frenzy = true; BigText("DUCK FRENZY! x3 VỊT", new Color(1f, 0.5f, 0.75f)); Shake(0.3f); Sfx.Play("frenzy"); FxKit.StarBurst(W(d.p, 0.5f), 20);
            float baseA = Mathf.Atan2(v.y, v.x), sp = v.magnitude;
            foreach (float off in new[] { -0.18f, 0.18f })
            {
                var c = NewDuck(d.p, "normal"); c.clone = true; c.frenzy = true; c.hot = true;
                c.v = new Vector2(Mathf.Cos(baseA + off), Mathf.Sin(baseA + off)) * sp;
            }
        }
    }

    void EndShot()
    {
        // Duckies-Pop style clean-up: the duck that was fired, and any parked duck it knocked into, pop and vanish -
        // the tub never fills up with spent ducks. Untouched parked ducks stay for later shots.
        foreach (var gd in ducks.Where(x => x.passive && x.hot && !x.clone && !x.keep).ToList())
        {
            Splash(gd.p, 8); FxKit.Sparkle(W(gd.p, 0.5f), new Color(1f, 0.95f, 0.6f), App.Mobile ? 4 : 8); FxKit.Ripple(W(gd.p), 1f);
            if (gd.tag) { tags.Remove(gd.tag); Destroy(gd.tag.gameObject); gd.tag = null; }
            if (gd.trail) gd.trail.emitting = false;
            dying.Add(new Dying { t = gd.view, life = 0.3f, max = 0.3f, s0 = gd.view.localScale });   // puff up, then gone
            ducks.Remove(gd);
        }
        Sfx.Play("squeak", 0.35f, 1.7f);
        foreach (var d in ducks) { d.hot = false; d.frenzy = false; d.rocketT = 0; d.rainbowReady = false; d.boost = false; }
        foreach (var c in ducks.Where(d => d.clone).ToList()) { Splash(c.p, 10); Destroy(c.view.gameObject); ducks.Remove(c); }
        // one-use special ducks that fired turn back into plain ducks
        foreach (var d in ducks.Where(x => x.special && x.spent).ToList()) SetKind(d, "normal", false);
        foreach (var d in ducks) d.spent = false;
        moving = false;
        if (state == "play" && moves > 0) LoadDuck(false);
        BuildLaneGuides();   // tutorial: bands for the lanes still left
        int n = shotSmash; lastShotWeak = n < 3;
        if (pushes >= 3 && state == "play")
        {   // a good carom gets its own little celebration
            PopText((pushes >= 5 ? "BI-A THẦN SẦU! x" : "BI-A ĐẸP! x") + pushes, new Vector2(270, 470), new Color(0.45f, 0.9f, 1f), 66 + Mathf.Min(pushes, 8) * 3);
            Sfx.Play("combo", 0.9f, 1.15f); FxKit.StarBurst(W(270, 470, 0.5f), 10 + pushes * 2);
        }
        if (n >= 25) BigText("THẢM HOẠ VỊT!", new Color(1f, 0.35f, 0.2f));
        else if (n >= 15) BigText("SIÊU PHÁ!", new Color(1f, 0.88f, 0.3f));
        else if (n >= 8) BigText("PHÁ TAN!", Color.white);
        // combo reward: hatch a special duck
        if (state == "play" && GoalsLeft() > 0)
        {
            bool given = false;
            foreach (var tr in TIERS) if (n >= tr.need && LevelLibrary.Unlocked(tr.kind, level)) { HatchSpecial(tr.kind, tr.name, tr.col); given = true; break; }
            if (!given && pushes >= ZAP_PUSHES && LevelLibrary.Unlocked("zap", level)) HatchSpecial("zap", "VỊT SÉT", new Color(0.45f, 0.85f, 1f));
        }
        int bonus = 0;   // no move refunds anywhere: the move budget is the puzzle
        if (bonus > 0 && state == "play" && GoalsLeft() > 0)
        {
            moves += bonus; movesPulse = 0.35f;
            PopText("+" + bonus + " LƯỢT!", new Vector2(130, 175), new Color(0.45f, 0.95f, 0.5f), 72);
            Sfx.Play("star", 1f, 1.2f); FxKit.StarBurst(W(270, 200, 0.5f), 16);
        }
        if (n >= 10 && state == "play") foreach (var dk in ducks) { dk.cheer = 0.9f + UnityEngine.Random.value * 0.2f; }   // the whole gang celebrates
        if (n >= 6) { streak++; Sfx.Play("combo", 0.8f, 1f + streak * 0.06f); if (streak >= 1 && level > LevelLibrary.Onboarding) PopText("Chuỗi " + (streak + 1) + " phát!", new Vector2(270, 620), new Color(1f, 0.7f, 0.28f), 64); }   // no score is shown anywhere: no "x points"
        else if (streak > 0) { if (level > LevelLibrary.Onboarding) PopText("Mất chuỗi…", new Vector2(270, 620), new Color(0.8f, 0.84f, 0.9f), 44); streak = 0; }
        if (FRENZY_ON && !frenzyShot && !frenzyReady && (level > LevelLibrary.Onboarding || LevelLibrary.IsSandbox(level)))   // no hidden FRENZY in the tutorial
        {
            float before = fever; fever = Mathf.Min(FeverMax, fever + n);
            int gain = Mathf.RoundToInt(fever - before);
            if (gain > 0 && level > LevelLibrary.Onboarding) { feverPop.text = "+" + gain + " FRENZY"; feverPopT = 1.1f; feverPop.gameObject.SetActive(true); }   // the tutorial has no FRENZY bar
            if (fever >= FeverMax)
            {
                frenzyReady = true; BigText("FRENZY SẴN SÀNG!", new Color(1f, 0.5f, 0.75f));
                if (PlayerPrefs.GetInt("ds_frenzy_tut", 0) == 0 && state == "play")
                {   // explain it once, the first time it happens
                    PlayerPrefs.SetInt("ds_frenzy_tut", 1); PlayerPrefs.Save();
                    introTitle.text = "DUCK FRENZY!"; introTitle.color = Color.white;
                    introBody.text = "<b>FRENZY!</b>\n<size=34>Phát sau bắn 3 vịt</size>";
                    introPlaced = false; introMax = introTimer = 3f; introRoot.gameObject.SetActive(true); introRoot.SetAsLastSibling();
                }
            }
        }
    }

    // ---------- win / lose ----------
    void Win()
    {
        state = "win"; fails.Remove(level); lifeAtStake = false;
        if (level > LevelLibrary.Onboarding && level <= LevelLibrary.Count && !LevelLibrary.IsSandbox(level)) WinStreak = WinStreak + 1;
        int left = movesAtClear >= 0 ? movesAtClear : moves; leftAtWin = left;
        stars = shotsTaken <= par3 ? 3 : shotsTaken <= par2 ? 2 : 1;
        score += left * 150;
        if (!rewarded && LevelLibrary.IsSandbox(level)) { rewarded = true; reward = 0; }   // test levels: no progress saved
        newArt = false;
        if (!LevelLibrary.IsSandbox(level) && state == "win")
        {
            if (!string.IsNullOrEmpty(levelArt) && !SaveData.HasArt(levelArt)) { SaveData.SetArt(levelArt); newArt = true; }
        }
        if (!rewarded)
        {
            rewarded = true;
            prevBest = SaveData.GetStars(level); bool first = prevBest == 0;
            reward = 20 + stars * 10 + left * 5 + rushCoins + (hardLevel ? 80 : 0) + (first ? 20 : 0);
            SaveData.Coins += reward; SaveData.SetStars(level, stars);
            SaveData.MaxLevel = Mathf.Min(LevelLibrary.Count, Mathf.Max(SaveData.MaxLevel, level + 1));
            if (hardLevel && first) foreach (var k in PRICE.Keys) SaveData.SetBoost(k, SaveData.GetBoost(k) + 1);   // hard level chest
        }
        Sfx.Play("win");
        FxKit.Confetti(new Vector3(0, 0, 0), TW * K, 160);
        if (STARS_ON) for (int i = 0; i < stars; i++) { int k = i; Later(0.35f + k * 0.25f, () => { Sfx.Play("star", 0.8f, 1f + k * 0.15f); Sfx.Buzz(12 + k * 8); }); }
        ShowPopup(true);
    }

    // ---------- demo cheats (CheatMenu) ----------
    public void CheatWin()
    {   // smash every goal piece: the normal "tub cleared" path then runs (rush, stars, rewards)
        if (state != "play") return;
        target = null; foreach (var b in blocks.ToList()) if (b.alive && b.Goal) DestroyBlock(b);
    }
    public void CheatLose() { if (state != "play" || moving) return; target = null; moves = 0; Lose(); }
    public int CurrentLevel => level;
    public void CheatMoves(int n) { if (state != "play") return; moves += n; trayDirty = true; trayPulse = 1f; if (loaded == null && !moving) LoadDuck(false); PopText("+" + n + " VỊT!", new Vector2(120, 200), new Color(0.4f, 0.9f, 0.4f), 56); }

    // ---------- Duck Rush: leftover moves become free smashing shots ----------
    void StartRush()
    {
        movesAtClear = moves;
        Win();
    }

    void RushTick(float dt)
    {
        if (moving || timers.Count > 0) return;
        rushTimer -= dt; if (rushTimer > 0) return;
        var targets = blocks.Where(b => b.alive && !Covered(b) && !b.Hard).ToList();
        if (rushLeft <= 0 || ducks.Count == 0) { Win(); return; }
        rushLeft--; moves--;
        var d = ducks[UnityEngine.Random.Range(0, ducks.Count)];
        Vector2 dir;
        if (targets.Count > 0) dir = (targets[UnityEngine.Random.Range(0, targets.Count)].p - d.p).normalized;
        else
        {   // board already clean: fireworks shot, each leftover move pays out directly
            float ang = UnityEngine.Random.Range(0f, Mathf.PI * 2); dir = new Vector2(Mathf.Cos(ang), Mathf.Sin(ang));
            rushCoins += 5; SpawnCoin(d.p); SpawnCoin(d.p + Vector2.one * 10); FxKit.StarBurst(W(d.p, 0.5f), 10); Sfx.Play("coin", 0.6f, 1.1f);
        }
        d.v = dir * 1300; d.hot = true; d.frenzy = true; d.charged = true;
        moving = true; shotClock = 0; shotSmash = 0; pushes = 0;
        Sfx.Play("shoot"); Sfx.Play("squeak", 0.5f, 1.4f); FxKit.Splash(W(d.p), 6);
        PopText("+" + (moves + 1), d.p, new Color(1f, 0.85f, 0.3f), 50);
        rushTimer = 0.12f;
    }

    // ---------- intro card / tutorial hand / coin flights / win anim (real-time) ----------
    void ShowIntro(LevelDef L)
    {
        var g = new List<string> { "<b>PHÁ SẠCH BỒN</b>", "<size=40>đập vỡ hết " + GoalsLeft() + " món</size>" };
        introTitle.text = LevelLibrary.Title(level);
        introTitle.color = Color.white; if (introPlate != null && UIKit.Skin(PlateFor(level)) != null) introPlate.sprite = UIKit.Skin(PlateFor(level));
        // reminder of the combo ducks the player has already unlocked
        var known = LevelLibrary.Specials.Where(s => LevelLibrary.Unlocked(s.kind, level) && LevelLibrary.NewSpecialAt(level) != s).ToList();
        string combos = "";   // no combo recipe reminder on every level (players found it patronising); the COMBO ? guide has it
        // ONE layout for every level: a bold main line + one small line (+ at most one extra line), same timing,
        // placed once (it used to re-place itself every frame and hop around while the camera settled)
        bool sandbox = LevelLibrary.IsSandbox(level);
        string main = level == 1 ? "Kéo ra sau · thả để bắn" : !string.IsNullOrEmpty(L.hint) ? L.hint : "Phá sạch bồn";
        string sub = sandbox ? "" : level <= LevelLibrary.Onboarding && par3 <= 1 ? "<color=#2e9e52>1 phát là thắng!</color>" : "<color=#c98a00>Phá hết là qua màn</color>";   // 2026-12-09: no stars
        if (level == 1) introTitle.text = "CÁCH CHƠI";
        string extra = "";
        {   // first time the map reaches a harder tier: a short heads-up in that tier's colour
            int tr = LevelLibrary.Tier(level); bool first = level > LevelLibrary.Onboarding && tr >= 2 && !sandbox;
            for (int k = LevelLibrary.Onboarding + 1; first && k < level; k++) if (LevelLibrary.Tier(k) == tr) first = false;
            if (first) extra = "<color=" + LevelLibrary.TierHex(tr) + ">Màn " + LevelLibrary.TierName(tr).ToUpper() + " đầu tiên!</color>";
        }
        if (HasVault()) extra = "<color=#7048e8>Két đá: dội tường trên hoặc dùng Búa</color>";
        if (helpMoves > 0) extra = "<color=#2e9e52>Tặng thêm " + helpMoves + " vịt!</color>";
        introMax = introTimer = level == 1 ? 5f : 3f;
        // unlock level: teach how to earn the new duck and how it works, and give one free copy to try
        var nw = LevelLibrary.NewSpecialAt(level);
        if (nw != null)
        {
            if (moves < traySpecials.Count + 2) moves = startMoves = traySpecials.Count + 2;
            SeqAddSpecial(nw.kind, true); startMoves = moves;
            hint = "Thử " + Cap(nw.name) + "!";
        }
        var gift = HATCH_ON && nw == null && level > LevelLibrary.Onboarding && level <= LevelLibrary.Count && !LevelLibrary.IsSandbox(level) ? StreakGift(level, WinStreak) : null;
        if (gift != null)
        {   // streak reward: one waiting plain duck becomes a special (no extra shot, so par and stars stay fair)
            if (moves < traySpecials.Count + 2) moves = startMoves = traySpecials.Count + 2;
            SeqAddSpecial(gift, true); startMoves = moves;
            extra = "<color=#d9480f>Thưởng chuỗi thắng: " + (gift == "rocket" ? "Vịt Tên lửa" : "Vịt Bom") + "!</color>";
        }
        introBody.text = "<b>" + main + "</b>" + (sub != "" ? "\n<size=34>" + sub + "</size>" : "") + (extra != "" ? "\n<size=30><b>" + extra + "</b></size>" : "");
        introPlaced = false;
        if (introIcon != null) { introIcon.gameObject.SetActive(false); UIKit.Place(introBody.rectTransform, 0.5f, 0.5f, 0, -30, 920, 160); }
        introBody.verticalOverflow = VerticalWrapMode.Overflow; introBody.horizontalOverflow = HorizontalWrapMode.Wrap;
        introRoot.gameObject.SetActive(true); introRoot.SetAsLastSibling();   // above the duck name tags / rug counts
        // first level with a new duck / obstacle: spotlight it first, then the goal card
        var tut = TutorialsFor(level, nw);
        if (tut.Count > 0)
        {
            float keep = Mathf.Min(introMax, 2.4f);
            introRoot.gameObject.SetActive(false); introTimer = 0;
            mechCard.onDone = () => { if (state != "play") return; introPlaced = false; introMax = introTimer = keep; introRoot.gameObject.SetActive(true); introRoot.SetAsLastSibling(); };
            mechCard.Show(tut);
        }
    }

    bool Tutoring => mechCard != null && mechCard.Visible;

    // ---------- "new thing!" spotlights: one per duck/obstacle, shown on the first level that has it, once ----------
    class Feature { public string key, title, line; public Func<LevelDef, bool> has; public Func<GameController, Vector3?> at; public float r = 120f; }
    // the spotlight-worthy things a level contains (LevelLibrary uses it: a level that shows one for the first time is Dễ)
    public static IEnumerable<string> FeatureKeysIn(LevelDef d) { foreach (var f in Features) if (f.has(d)) yield return f.key; }
    static readonly Feature[] Features =
    {
        new Feature { key = "plank",  title = "KỆ GỖ",       line = "Gãy 2 chân → cả kệ đổ!",       has = d => d.blocks.Exists(b => b.type == "plank"),    at = g => g.BlockAt("plank"), r = 250 },
        new Feature { key = "domino", title = "DOMINO",      line = "Đổ 1 con → đổ cả dây!",        has = d => d.blocks.Exists(b => b.type == "domino"),   at = g => g.BlockAt("domino") },
        new Feature { key = "laser",  title = "LASER",       line = "Trúng là xoá cả hàng!",        has = d => d.blocks.Exists(b => b.type == "laser"),    at = g => g.BlockAt("laser") },
        new Feature { key = "ring",   title = "PHAO BƠI",    line = "2 phát mới vỡ · húc vào thì phao trượt phá đồ!", has = d => d.blocks.Exists(b => b.type == "ring"),     at = g => g.BlockAt("ring") },
        new Feature { key = "pad",    title = "ĐỆM CAO SU",  line = "Bắn vào → vịt nảy bật ra!",    has = d => d.bumpers.Exists(b => b.amp <= 0),          at = g => g.PadAt(false), r = 140 },
        new Feature { key = "slide",  title = "ĐỆM TRƯỢT",   line = "Đệm chạy qua lại · canh rồi bắn!", has = d => d.bumpers.Exists(b => b.amp > 0),       at = g => g.PadAt(true), r = 140 },
        new Feature { key = "flow",   title = "DÒNG NƯỚC",   line = "Thả vịt vào → nước cuốn đi!",  has = d => d.flows.Count > 0,                          at = g => g.flows.Count > 0 ? W(g.flows[0].r.center, 0.2f) : (Vector3?)null, r = 150 },
        new Feature { key = "pipe",   title = "ỐNG CỐNG",    line = "Chui vào → ra ở cống kia!",    has = d => d.portals.Count > 0,                        at = g => g.portals.Count > 0 ? W(g.portals[0].a, 0.2f) : (Vector3?)null, r = 100 },
        new Feature { key = "whirl",  title = "XOÁY NƯỚC",   line = "Bắn lướt qua → bị cuốn vào!",  has = d => d.whirls.Count > 0,                         at = g => g.whirls.Count > 0 ? W(g.whirls[0].p, 0.2f) : (Vector3?)null, r = 150 },
        new Feature { key = "gate",   title = "CÔNG TẮC CỔNG", line = "Bắn công tắc → cổng xanh và cổng cam đổi chỗ!", has = d => d.blocks.Exists(b => b.type == "lever"), at = g => g.BlockAt("lever"), r = 120 },
        new Feature { key = "ice",    title = "BĂNG",        line = "Bắn 2 lần mới vỡ!",            has = d => d.blocks.Exists(b => b.type == "ice"),      at = g => g.BlockAt("ice") },
        new Feature { key = "chest",  title = "RƯƠNG VỊT",   line = "Phá ra → thêm 2 vịt!",         has = d => d.blocks.Exists(b => b.type == "chest"),    at = g => g.BlockAt("chest") },
        new Feature { key = "tnt",    title = "THÙNG NỔ",    line = "Trúng là nổ tung xung quanh!", has = d => d.blocks.Exists(b => b.type == "tnt"),      at = g => g.BlockAt("tnt") },
        new Feature { key = "boss",   title = "VUA BÁNH QUY", line = "Hạ vua rồi phá sạch bồn!",    has = d => d.boss || d.blocks.Exists(b => b.type == "boss"), at = g => g.BlockAt("boss"), r = 170 },
    };
    static Dictionary<string, int> featureFirst;
    static int FirstLevelWith(Feature f)
    {
        if (featureFirst == null)
        {
            featureFirst = new Dictionary<string, int>();
            for (int n = 1; n <= LevelLibrary.Count; n++)
            {
                var d = LevelLibrary.Get(n);
                foreach (var ft in Features) if (!featureFirst.ContainsKey(ft.key) && ft.has(d)) featureFirst[ft.key] = n;
            }
        }
        return featureFirst.TryGetValue(f.key, out var lv) ? lv : -1;
    }
    Vector3? BlockAt(string type)
    {   // the alive one nearest the middle of the tub, where it is actually drawn (props stand on shelves)
        Block best = null; float bd = float.MaxValue;
        foreach (var b in blocks) if (b.alive && b.type == type) { float d = (b.p - new Vector2(270, 480)).sqrMagnitude; if (d < bd) { bd = d; best = b; } }
        if (best == null) return null;
        return best.view ? best.view.position + Vector3.up * 0.35f : W(best.p, 0.35f);
    }
    Vector3? PadAt(bool sliding)
    {
        foreach (var b in bumpers) if ((b.amp > 0) == sliding) return b.view ? b.view.position + Vector3.up * 0.2f : W(new Vector2(b.x, b.y), 0.2f);
        return null;
    }
    List<MechCard.Entry> TutorialsFor(int lv, LevelLibrary.SpecialInfo nw)
    {
        var list = new List<MechCard.Entry>();
        if (lv <= LevelLibrary.Onboarding || lv > LevelLibrary.Count || LevelLibrary.IsSandbox(lv)) return list;
        if (nw != null && !SaveData.TutSeen("duck_" + nw.kind))
        {   // the new duck sits on the launcher: point at it and show it big on the card
            SaveData.MarkTut("duck_" + nw.kind);
            list.Add(new MechCard.Entry { title = Cap(nw.name).ToUpper(), line = nw.use + "!\n<size=34><color=#c98a00><b>Tạo thêm: " + nw.how.Replace(" / 1 phát", " trong 1 phát") + "</b></color></size>", icon = DuckIcon(nw.kind), radius = 110,
                focus = () => loaded != null ? WorldToHud(loaded.view ? loaded.view.position + Vector3.up * 0.3f : W(loaded.p, 0.3f)) : Vector2.zero });
        }
        foreach (var f in Features)
        {
            if (list.Count >= 2) break;   // never more than two cards before a level
            if (FirstLevelWith(f) != lv || SaveData.TutSeen(f.key)) continue;
            var ft = f; var p0 = ft.at(this); if (p0 == null) continue;
            SaveData.MarkTut(ft.key);
            Vector3 last = p0.Value;
            list.Add(new MechCard.Entry { title = ft.title, line = ft.line, radius = ft.r,
                focus = () => { var q = ft.at(this); if (q != null) last = q.Value; return WorldToHud(last); } });
        }
        return list;
    }

    // "VỊT TÊN LỬA" -> "Vịt Tên Lửa" (culture-free so it is safe on WebGL)
    static string Cap(string s)
    {
        var c = s.ToLowerInvariant().ToCharArray();
        for (int i = 0; i < c.Length; i++) if (i == 0 || c[i - 1] == ' ') c[i] = char.ToUpperInvariant(c[i]);
        return new string(c);
    }

    // The goal card floats in the open water between the lowest block and the launch dock, never over the
    // duck rug under the tub (it used to sit there: the rug's "x8" count tags poked through the card text).
    // Returns the scale that makes it fit; if the gap is too tight it sits over the middle of the tub instead.
    // Tries card positions down the tub and keeps the one that hides the fewest blocks (launch docks count
    // heavily: the duck you are about to fire must stay visible), preferring full size and the lower half.
    readonly List<Vector3> introPts = new List<Vector3>();   // x, y in hud units; z = weight
    float PlaceIntro()
    {
        if (cam == null || hud == null) return 1f;
        introPts.Clear();
        foreach (var b in blocks) if (b.alive) { var h = WorldToHud(W(b.p, 0.5f)); introPts.Add(new Vector3(h.x, h.y, 1f)); }
        foreach (var d in docks) { var h = WorldToHud(W(d, 0.5f)); introPts.Add(new Vector3(h.x, h.y, 6f)); }
        float tTop = WorldToHud(W(270, TY, 0.5f)).y, tBot = WorldToHud(W(270, TY + TH, 0.5f)).y;
        float bestY = (tTop + tBot) / 2, bestS = 1f, best = float.MaxValue;
        foreach (float s in new[] { 1f, 0.85f })
        {
            float hw = 500f * s + 10f, hh = 136f * s + 34f;   // + roughly one block radius so edges are not clipped
            for (float y = tBot + hh - 30f; y <= tTop - hh + 30f; y += 16f)
            {
                float cost = 0;
                foreach (var p in introPts) if (Mathf.Abs(p.x) < hw && Mathf.Abs(p.y - y) < hh + (p.z > 1f ? 110f : 0f)) cost += p.z;   // docks: the duck + its name tag stand well above the pad
                float score = cost * 100f + (s < 1f ? 60f : 0f) + (y - tBot) * 0.02f;
                if (score < best) { best = score; bestY = y; bestS = s; }
            }
        }
        introRoot.anchorMin = introRoot.anchorMax = introRoot.pivot = new Vector2(0.5f, 0.5f);
        introRoot.anchoredPosition = new Vector2(0, bestY - (0.5f - hud.pivot.y) * hud.rect.height);
        return bestS;
    }

    void UpdateShow(float rdt)
    {
        // intro card: pops in, then fades out (tap to skip)
        if (introTimer > 0)
        {
            introTimer -= rdt;
            float a = Mathf.Clamp01(introTimer / 0.3f), inS = Mathf.Clamp01((introMax - introTimer) / 0.25f);
            if (!introPlaced) { introFit = PlaceIntro(); introPlaced = true; }   // placed once per showing: no hopping
            float fit = introFit;
            introRoot.localScale = Vector3.one * fit * Mathf.Lerp(0.6f, 1f, Mathf.Sin(inS * Mathf.PI * 0.5f));
            if (introGraphics == null) introGraphics = introRoot.GetComponentsInChildren<Graphic>(true);   // cached: no per-frame allocation
            foreach (var gr in introGraphics) { if (!gr) continue; var c = gr.color; c.a = a; gr.color = c; }   // fully opaque card: at 0.96 the dock tray ghosted through it
            if (introTimer <= 0) introRoot.gameObject.SetActive(false);
        }
        // tutorial hand on the first levels: shows the pull-back gesture
        UpdateHint(rdt); UpdateHpTags(); UpdateUndoBtn(); UpdateDockTags(); UpdateHatchFliers(rdt); UpdateAmbient(rdt);
        if (laneGuides.Count > 0 && laneGuides[0] && laneGuides[0].gameObject.activeSelf)
        {   // tutorial bands breathe softly so the eye finds them (shared material: one colour write per frame)
            var gm = laneGuides[0].GetComponent<Renderer>().sharedMaterial;
            if (gm) { var c = gm.color; c.a = 0.24f + 0.1f * (0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3f)); gm.color = c; }
        }
        bool showHand = level >= 1 && level <= LevelLibrary.Onboarding && state == "play" && !moving && drag == null && introTimer <= 0 && !Tutoring && (moves == startMoves || idleT > 1.5f) && ducks.Count > 0 && !hintShown;
        // onboarding taps: level 4 teaches the tray (pick the iron duck), level 5 teaches docks (tap another lily pad)
        Vector2? tapAt = null;
        if (state == "play" && !moving && drag == null && introTimer <= 0)
        {
            if (false && level == 4 && !tutKind) { foreach (var r in rugDucks) if (r.kind == "heavy" && r.view) tapAt = WorldToHud(r.view.position + Vector3.up * 0.3f); if (tapAt.HasValue) hint = "Chạm VỊT SẮT trên thảm: phá đĩa 1 phát!"; }
            else if (level == 5 && !tutDock && docks.Count > 1) { tapAt = WorldToHud(W(docks[(dock + 1) % docks.Count], 0.2f)); hint = "Chạm vòng lá khác để đổi chỗ bắn!"; }
        }
        if (tapAt.HasValue) { showHand = false; if (hintShown) HideHint(); }
        handRt.gameObject.SetActive(showHand || hintShown || tapAt.HasValue);
        { var hlb = handRt.Find("HandLabel"); if (hlb && hlb.gameObject.activeSelf == tapAt.HasValue) hlb.gameObject.SetActive(!tapAt.HasValue); }   // "KÉO" only for the drag demo
        if (tapAt.HasValue)
        {   // tap tap: the finger presses on the spot
            float k = Mathf.Repeat(Time.unscaledTime, 1f);
            handRt.anchoredPosition = tapAt.Value + new Vector2(10, -18 - (k < 0.3f ? (0.3f - k) * 60f : 0));
            handRt.localScale = Vector3.one * (k < 0.15f ? 0.85f : 1f);
            handRt.GetComponent<CanvasGroup>().alpha = 0.95f;
        }
        if (hintShown && !showHand && !tapAt.HasValue)
        {   // hint hand: drag the suggested duck back, opposite to the suggested direction
            var d = ducks[Mathf.Clamp(hintBestDuck, 0, ducks.Count - 1)];
            float k = Mathf.Repeat(Time.unscaledTime, 1.6f) / 1.2f;
            var a = WorldToHud(W(d.p, 0.4f)); var b = WorldToHud(W(d.p - hintBestDir * 120f, 0.4f));
            handRt.anchoredPosition = Vector2.Lerp(a, b, Mathf.SmoothStep(0, 1, Mathf.Clamp01(k)));
            handRt.localScale = Vector3.one * (k < 0.1f ? 0.85f : 1f);
            handRt.GetComponent<CanvasGroup>().alpha = k > 1 ? 0 : 0.95f;
        }
        if (showHand)
        {
            var d = ducks[ducks.Count - 1];
            float k = Mathf.Repeat(Time.unscaledTime, 1.6f) / 1.2f;
            // pull straight away from the lane (the middle of what is left), so the demo is exactly the move that wins
            var lns = TutLanes(d.p);
            var aim = lns.Count > 0 ? (lns[0].c - d.p).normalized : Vector2.down; if (aim.y > -0.2f) aim = Vector2.down;
            var a = WorldToHud(W(d.p, 0.4f)); var b = WorldToHud(W(d.p - aim * 140f, 0.4f));
            handRt.anchoredPosition = Vector2.Lerp(a, b, Mathf.SmoothStep(0, 1, Mathf.Clamp01(k)));
            handRt.localScale = Vector3.one * (k < 0.1f ? 0.85f : 1f);
            handRt.GetComponent<CanvasGroup>().alpha = k > 1 ? 0 : 0.95f;
        }
        // coins flying to the score
        var target = WorldToHudFromRect(scoreTxt.rectTransform);
        for (int i = coins.Count - 1; i >= 0; i--)
        {
            var c = coins[i]; c.life += rdt; float f = Mathf.Clamp01(c.life / 0.6f);
            var mid = (c.from + target) / 2 + new Vector2(-180, 120);
            var p1 = Vector2.Lerp(c.from, mid, f); var p2 = Vector2.Lerp(mid, target, f);
            c.rt.anchoredPosition = Vector2.Lerp(p1, p2, f);
            c.rt.localScale = Vector3.one * (f < 0.15f ? f / 0.15f * 1.3f : Mathf.Lerp(1.3f, 0.7f, f));
            if (f >= 1) { RecycleCoin(c.rt); coins.RemoveAt(i); scorePulse = 0.2f; Sfx.Play("coin", 0.25f, 1.2f + UnityEngine.Random.value * 0.2f); }
        }
        scorePulse = Mathf.Max(0, scorePulse - rdt);
        displayScore = Mathf.MoveTowards(displayScore, score, Mathf.Max(30, Mathf.Abs(score - displayScore) * 6) * rdt);
        winScr?.Tick(rdt); loseScr?.Tick(rdt); mechCard?.Tick(rdt);   // full-screen result screens + new-thing spotlight
        // win popup: stars pop one by one, coins count up
        if (popupRoot.gameObject.activeSelf)
        {
            if (popCard == null) popCard = popupRoot.Find("Card");
            if (popCard) popCard.localScale = Vector3.one * BackOut((state == "win" ? popAnim : loseAnim) / 0.35f);
            if (state != "win") loseAnim += rdt;
            if (popSad != null && popSad.gameObject.activeSelf)
            {   // lose: the duck sways and droops; sandbox clear: it hops for joy
                var srt = popSad.rectTransform;
                if (state == "win") { float tt = popAnim; srt.anchoredPosition = new Vector2(0, -345 + Mathf.Abs(Mathf.Sin(tt * 5f)) * 22f); srt.localEulerAngles = Vector3.zero; }
                else { float tt = loseAnim; srt.anchoredPosition = new Vector2(0, -345 - 6f * Mathf.Clamp01(tt * 2f) + Mathf.Sin(tt * 1.6f) * 3f); srt.localEulerAngles = new Vector3(0, 0, Mathf.Sin(tt * 2.1f) * 9f * Mathf.Clamp01(tt * 1.5f)); }
                if (popTear != null)
                {   // lose: a tear wells up at the eye, rolls down the cheek and fades, every couple of seconds
                    bool cry = state != "win" && loseAnim > 0.5f;
                    if (popTear.gameObject.activeSelf != cry) popTear.gameObject.SetActive(cry);
                    if (cry)
                    {
                        float c = (loseAnim - 0.5f) % 2.2f, grow = Mathf.Clamp01(c / 0.35f), fall = Mathf.Clamp01((c - 0.35f) / 0.9f);
                        popTear.rectTransform.anchoredPosition = new Vector2(26 + fall * 6f, 30 - fall * fall * 70f);
                        popTear.rectTransform.localScale = Vector3.one * (0.4f + 0.6f * grow);
                        popTear.color = new Color(0.55f, 0.82f, 1f, (1f - fall) * 0.95f);
                    }
                }
            }
            // once the card has landed, the main button breathes so the next step is obvious
            float since = state == "win" ? popAnim - 1.3f : loseAnim - 0.6f;
            if (popA != null && since > 0 && !Input.GetMouseButton(0))
                popA.transform.localScale = Vector3.one * (1f + 0.045f * Mathf.Sin(since * 4.2f) * Mathf.Clamp01(since * 2f));
        }
        if (sunburst != null)
        {
            bool sb = popupRoot.gameObject.activeSelf && state == "win";
            if (sunburst.gameObject.activeSelf != sb) sunburst.gameObject.SetActive(sb);
            if (sb) { sunburst.rectTransform.localEulerAngles = new Vector3(0, 0, -Time.unscaledTime * 18f); sunburst.rectTransform.localScale = Vector3.one * BackOut(popAnim / 0.5f); }
        }
        if (popupRoot.gameObject.activeSelf && state == "win")
        {
            popAnim += rdt;
            for (int i = 0; i < 3; i++)
            {
                float st = popAnim - 0.35f - i * 0.25f;
                float sc = st <= 0 ? 0 : st < 0.18f ? Mathf.Lerp(0, 1.45f, st / 0.18f) : Mathf.Lerp(1.45f, 1f, Mathf.Clamp01((st - 0.18f) / 0.15f));
                popStarImgs[i].rectTransform.localScale = Vector3.one * sc * (i == 1 ? 1.2f : 1f);
                popStarImgs[i].rectTransform.localEulerAngles = new Vector3(0, 0, st > 0 && st < 0.33f ? (1 - st / 0.33f) * 40 : 0);
            }
            popReward.text = "+" + Mathf.RoundToInt(Mathf.Lerp(0, reward, Mathf.Clamp01((popAnim - 0.4f) / 0.9f))) + " xu";
        }
    }

    void SpawnCoin(Vector2 simPos)
    {
        if (coins.Count > 25) return;
        RectTransform rt = null;
        while (coinPool.Count > 0 && rt == null) rt = coinPool.Pop();
        if (rt != null) { rt.gameObject.SetActive(true); rt.SetAsLastSibling(); }
        else
        {
            var img = UIKit.Dot(dynLayer, new Color(1f, 0.82f, 0.25f), "Coin");
            var o = img.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.75f, 0.45f, 0.05f); o.effectDistance = new Vector2(4, -4);
            img.raycastTarget = false; rt = img.rectTransform;
        } rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(56, 56);
        var from = WorldToHud(W(simPos, 0.5f)); rt.anchoredPosition = from;
        coins.Add(new Coin { rt = rt, from = from });
    }

    Camera UiCam => App.Canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : cam;

    // keep a floating label fully on screen (16 units from each side)
    Vector2 ClampTag(RectTransform tag, Vector2 p)
    {
        float half = hud.rect.width * 0.5f - tag.sizeDelta.x * 0.5f * tag.localScale.x - 16f;
        if (half > 0) p.x = Mathf.Clamp(p.x, -half, half);
        return p;
    }
    Vector2 WorldToHud(Vector3 world)
    {
        RectTransformUtility.ScreenPointToLocalPointInRectangle(hud, cam.WorldToScreenPoint(world), UiCam, out var lp);
        return lp;
    }

    Vector2 WorldToHudFromRect(RectTransform rt)
    {
        var sp = RectTransformUtility.WorldToScreenPoint(UiCam, rt.position);
        RectTransformUtility.ScreenPointToLocalPointInRectangle(hud, sp, UiCam, out var lp);
        return lp;
    }

    static readonly Dictionary<int, int> fails = new Dictionary<int, int>(); int helpMoves;
    // win streak (hook): 3 campaign wins in a row -> the next level starts with a free special duck; a loss resets it
    static int WinStreak { get => PlayerPrefs.GetInt("ds_streak", 0); set => PlayerPrefs.SetInt("ds_streak", value); }
    const int STREAK_GIFT = 3; int lostStreak; bool freeContUsed;
    // near-miss rescue: once per level, losing with ~80% cleared offers a free +3 ducks (and keeps the win streak)
    bool FreeContinue => !freeContUsed && level > LevelLibrary.Onboarding && !LevelLibrary.IsSandbox(level) && goalTotal > 0 && GoalsLeft() <= Mathf.Max(2, goalTotal / 5);
    // near-miss booster rescue: on the lose screen, offer the ONE booster that finishes the level from here -
    // Búa for a single piece, Bom nước when every piece left sits inside one blast. Hard levels lead with it.
    string rescueK;
    // a stone vault (LevelPuzzles.Vault): a goal piece with stone left, right and below it
    bool IsVault(Block b)
    {
        if (!b.alive || !b.Goal) return false;
        int n = 0;
        foreach (var o in blocks)
            if (o.alive && o.type == "stone" && ((o.p - (b.p + new Vector2(-40, 0))).sqrMagnitude < 4 || (o.p - (b.p + new Vector2(40, 0))).sqrMagnitude < 4 || (o.p - (b.p + new Vector2(0, 40))).sqrMagnitude < 4)) n++;
        return n == 3;
    }
    bool HasVault() { foreach (var b in blocks) if (IsVault(b)) return true; return false; }
    string RescueBooster()
    {
        if (level <= LevelLibrary.Onboarding || LevelLibrary.IsSandbox(level) || bossBlock != null && bossBlock.alive) return null;
        var left = new List<Vector2>(); foreach (var b in blocks) if (b.alive && b.Goal) left.Add(b.p);
        if (left.Count == 0) return null;
        if (left.Count == 1) return "hammer";
        if (left.Count > 6) return null;
        Vector2 c = Vector2.zero; foreach (var p in left) c += p; c /= left.Count;
        foreach (var p in left) if ((p - c).sqrMagnitude > 100f * 100f) return null;   // water bomb: Explode(p, 120) - keep a margin
        return "bomb";
    }
    static string StreakGift(int lvl, int streak) => streak < STREAK_GIFT ? null : streak >= 5 && LevelLibrary.Unlocked("rocket", lvl) ? "rocket" : LevelLibrary.Unlocked("bomb", lvl) ? "bomb" : null;
    void Lose()
    {
        state = "lose"; Sfx.Play("lose"); lostStreak = WinStreak; WinStreak = 0;
        fails.TryGetValue(level, out var nf); fails[level] = nf + 1;
        foreach (var b in blocks)   // the leftovers grin at you: try again!
            if (b.alive && b.faces != null && b.faces.Length > 0) { b.scared = false; b.blinking = true; b.blinkT = 999f; foreach (var f in b.faces) if (f) f.sharedMaterial = Art.FaceBlink(); }
        ShowPopup(false);
    }

    // ---------- boosters ----------
    void UseBooster(string k)
    {
        if (moving || state != "play") return;
        if (target == k) { target = null; Sfx.Play("squeak", 0.4f, 0.8f); return; }
        if (!SaveData.TutSeen("boost_intro") && level > LevelLibrary.Onboarding) SaveData.MarkTut("boost_intro");   // tried a booster: the intro bubble is done
        if (SaveData.GetBoost(k) <= 0)
        {   // out of stock: the shop card explains it and sells a single or a cheaper 3-pack (no silent coin spend)
            if (shopRoot != null) { OpenShop(k); return; }
            if (SaveData.Coins >= PRICE[k]) { SaveData.Coins -= PRICE[k]; SaveData.SetBoost(k, 1); PopText("Mua " + BNAME[k] + "!", new Vector2(270, 840), new Color(1f, 0.88f, 0.3f), 44); Sfx.Play("coin"); }
            else { PopText("Không đủ xu!", new Vector2(270, 840), new Color(1f, 0.35f, 0.2f), 44); Sfx.Play("squeak", 0.5f, 0.7f); Sfx.Buzz(20); return; }
        }
        ArmBooster(k);
    }

    // the hammer intro shows on the first campaign level, from the first shot until any booster is tried
    bool BoostIntro => state == "play" && !moving && target == null && level == LevelLibrary.Onboarding + 1 && shotsTaken >= 1
        && SaveData.GetBoost("hammer") > 0 && !SaveData.TutSeen("boost_intro");

    void ArmBooster(string k)
    {
        if (k == "moves") { undoSnap = null; SaveData.SetBoost(k, SaveData.GetBoost(k) - 1); moves += 3; trayDirty = true; trayPulse = 1f; PopText("+3 VỊT!", new Vector2(120, 200), new Color(0.4f, 0.9f, 0.4f), 56); if (loaded == null) LoadDuck(false); return; }
        target = k; hudTick = 0; Sfx.Play("star", 0.5f, 1.5f); Sfx.Buzz(12);   // arm: chime + the bar refreshes this frame
    }

    // ---------- booster shop card ----------
    // Catdom-style buy flow, our own art: big dish with the icon bobbing in a halo, one line on what it does,
    // a single and a 3-pack (the pack is the better deal, tagged), your coin balance underneath.
    // Buying arms the booster straight away, so it is one tap from "out" to "in use".
    static readonly Dictionary<string, string> BDESC = new Dictionary<string, string> {
        { "hammer", "Đập tan 1 món bất kỳ, kể cả món trong két đá!" },
        { "bomb", "Thả bom nước: nổ tung cả cụm món quanh chỗ chạm." },
        { "moves", "Thêm 3 vịt để bắn tiếp, khi màn còn dang dở." } };
    static int PackPrice(string k) => Mathf.RoundToInt(PRICE[k] * 2.5f / 10f) * 10;   // 3 for the price of 2.5
    RectTransform shopRoot, shopDish; Image shopGlow; RawImage shopIcon; Text shopTitle, shopDesc, shopCoins, shop1Price, shop3Price, shop3Save;
    Button shop1, shop3; string shopK;

    void BuildBoosterShop()
    {
        shopRoot = UIKit.Stretch(UIKit.Rect("BoosterShop", hud));
        var dim = shopRoot.gameObject.AddComponent<Image>(); dim.color = UIKit.DimColor;
        var dimBtn = shopRoot.gameObject.AddComponent<Button>(); dimBtn.transition = Selectable.Transition.None; dimBtn.onClick.AddListener(CloseShop);   // tap outside closes
        var card = UIKit.SkinPanel(shopRoot, "panel", "Card").rectTransform; UIKit.Place(card, 0.5f, 0.5f, 0, -20, 860, 1000); card.gameObject.AddComponent<PopIn>();
        card.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;   // swallow taps on the card itself
        var csh = card.gameObject.AddComponent<Shadow>(); csh.effectColor = new Color(0.05f, 0.1f, 0.2f, 0.35f); csh.effectDistance = new Vector2(0, -16);
        var head = UIKit.SkinPanel(card, "ribbon_purple", "Header"); UIKit.Place(head.rectTransform, 0.5f, 1, 0, -30, 1000, 240);
        shopTitle = UIKit.Outlined(UIKit.Label(head.transform, "", 60, Color.white), new Color(0.15f, 0.05f, 0.3f, 0.5f), 3); shopTitle.rectTransform.offsetMin = new Vector2(0, 40);
        var close = UIKit.Btn(card, "", Color.white, Ink, 40, CloseShop, "CloseX"); UIKit.Place((RectTransform)close.transform, 1, 1, -40, -40, 110, 110);
        if (UIKit.Skin("close") != null) { var ci = close.GetComponent<Image>(); ci.sprite = UIKit.Skin("close"); ci.type = Image.Type.Simple; ci.color = Color.white; ci.pixelsPerUnitMultiplier = 1; }
        // hero: halo + dish + big icon
        shopGlow = UIKit.Rect("Glow", card).gameObject.AddComponent<Image>(); shopGlow.sprite = UIKit.Skin("glow_soft"); shopGlow.raycastTarget = false;
        shopGlow.color = new Color(1f, 0.72f, 0.25f, 1f); UIKit.Place(shopGlow.rectTransform, 0.5f, 1, 0, -335, 600, 600);
        shopDish = UIKit.Rect("Dish", card); UIKit.Place(shopDish, 0.5f, 1, 0, -335, 270, 270);
        var dish = shopDish.gameObject.AddComponent<Image>(); dish.sprite = UIKit.Skin("boost_disc"); dish.raycastTarget = false;
        shopIcon = UIKit.Rect("Icon", shopDish).gameObject.AddComponent<RawImage>(); shopIcon.raycastTarget = false; UIKit.Place(shopIcon.rectTransform, 0.5f, 0.5f, 0, 18, 240, 240);
        var ish2 = shopIcon.gameObject.AddComponent<Shadow>(); ish2.effectColor = new Color(0.2f, 0.08f, 0.15f, 0.35f); ish2.effectDistance = new Vector2(0, -8);
        shopDesc = UIKit.Label(card, "", 36, Ink); UIKit.Place(shopDesc.rectTransform, 0.5f, 1, 0, -540, 720, 100); shopDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
        // two packs
        shop1 = ShopPack(card, -190, 1, out shop1Price); shop3 = ShopPack(card, 190, 3, out shop3Price);
        var tag = UIKit.SkinPanel(shop3.transform, "pill_red", "Save"); UIKit.Place(tag.rectTransform, 1, 1, -36, 4, 150, 56); tag.raycastTarget = false;
        if (tag.sprite == null) tag.color = new Color(0.92f, 0.3f, 0.3f);
        tag.rectTransform.localEulerAngles = new Vector3(0, 0, -8);
        shop3Save = UIKit.Outlined(UIKit.Label(tag.transform, "", 28, Color.white), new Color(0.45f, 0.05f, 0.1f), 2);
        shopCoins = UIKit.Label(card, "", 32, Ink); UIKit.Place(shopCoins.rectTransform, 0.5f, 0, 0, 160, 760, 50);
        shopRoot.gameObject.SetActive(false);
    }

    Button ShopPack(RectTransform card, float x, int n, out Text priceTxt)
    {
        var b = UIKit.Btn(card, "", new Color(0.3f, 0.75f, 0.4f), Color.white, 40, () => BuyPack(n), "Pack" + n);
        UIKit.Place((RectTransform)b.transform, 0.5f, 0, x, 290, 340, 190);
        var mini = UIKit.Rect("Mini", b.transform).gameObject.AddComponent<RawImage>(); mini.raycastTarget = false; UIKit.Place(mini.rectTransform, 0.5f, 1, -40, -60, 86, 86);
        var cnt = UIKit.Outlined(UIKit.Label(b.transform, "x" + n, 52, Color.white), new Color(0.05f, 0.3f, 0.1f), 3); UIKit.Place(cnt.rectTransform, 0.5f, 1, 52, -60, 110, 70);
        var row = UIKit.SkinPanel(b.transform, "pill_cream", "PriceRow"); UIKit.Place(row.rectTransform, 0.5f, 0, 0, 52, 250, 64); row.raycastTarget = false;
        if (row.sprite == null) row.color = new Color(1f, 0.97f, 0.9f);
        var coin = UIKit.Rect("Coin", row.transform).gameObject.AddComponent<Image>(); coin.sprite = UIKit.Skin("coin"); coin.preserveAspect = true; coin.raycastTarget = false;
        UIKit.Place(coin.rectTransform, 0, 0.5f, 42, 0, 48, 48);
        priceTxt = UIKit.Label(row.transform, "", 38, Ink); UIKit.Place(priceTxt.rectTransform, 0.5f, 0.5f, 20, 0, 150, 56);
        b.name = "Pack" + n; mini.name = "Mini";
        return b;
    }

    void OpenShop(string k)
    {
        shopK = k; Sfx.Play("pop", 0.6f, 1.1f);
        shopTitle.text = BNAME[k].ToUpper(); shopDesc.text = BDESC[k]; shopIcon.texture = BoosterIcon(k);
        foreach (var pb in new[] { shop1, shop3 }) { var m = pb.transform.Find("Mini"); if (m) m.GetComponent<RawImage>().texture = BoosterIcon(k); }
        int p1 = PRICE[k], p3 = PackPrice(k);
        shop1Price.text = p1.ToString(); shop3Price.text = p3.ToString();
        shop3Save.text = "-" + Mathf.RoundToInt(100f * (1f - p3 / (3f * p1))) + "%";
        int c = SaveData.Coins;
        // a pack you cannot afford greys out instead of vanishing, so the player still sees what coins buy
        UIKit.SkinButton(shop1.GetComponent<Image>(), c >= p1 ? new Color(0.3f, 0.75f, 0.4f) : new Color(0.75f, 0.76f, 0.82f));
        UIKit.SkinButton(shop3.GetComponent<Image>(), c >= p3 ? new Color(0.3f, 0.75f, 0.4f) : new Color(0.75f, 0.76f, 0.82f));
        shopCoins.color = Ink; shopCoins.text = c >= p1 ? "Bạn có " + c + " xu" : "Bạn có " + c + " xu · qua màn để kiếm thêm xu nhé!";
        shopRoot.SetAsLastSibling(); shopRoot.gameObject.SetActive(true);
    }

    void CloseShop() { if (shopRoot != null && shopRoot.gameObject.activeSelf) { shopRoot.gameObject.SetActive(false); Sfx.Play("click"); } }
    public bool ShopOpen => shopRoot != null && shopRoot.gameObject.activeSelf;

    void BuyPack(int n)
    {
        string k = shopK; if (k == null) return;
        int cost = n == 3 ? PackPrice(k) : PRICE[k];
        if (SaveData.Coins < cost)
        {
            Sfx.Play("squeak", 0.5f, 0.7f); Sfx.Buzz(20);
            var btn = (n == 3 ? shop3 : shop1).transform; StartCoroutine(ShakeUI(btn));
            shopCoins.text = "Chưa đủ xu! Cần " + cost + ", bạn có " + SaveData.Coins + "."; shopCoins.color = new Color(0.85f, 0.25f, 0.25f);
            return;
        }
        SaveData.Coins -= cost; SaveData.SetBoost(k, SaveData.GetBoost(k) + n);
        Sfx.Play("coin"); Sfx.Play("star", 0.6f, 1.3f);
        shopRoot.gameObject.SetActive(false);
        PopText("+" + n + " " + BNAME[k] + "!", new Vector2(270, 840), new Color(1f, 0.88f, 0.3f), 50);
        hudTick = 0;
        if (state == "play" && !moving) ArmBooster(k);   // straight into use
    }

    System.Collections.IEnumerator ShakeUI(Transform t)
    {
        var rt = (RectTransform)t; var p0 = rt.anchoredPosition;
        for (float e = 0; e < 0.3f; e += Time.unscaledDeltaTime) { rt.anchoredPosition = p0 + new Vector2(Mathf.Sin(e * 60f) * 12f * (1 - e / 0.3f), 0); yield return null; }
        rt.anchoredPosition = p0;
    }

    // boosters land with an animation first: the hammer swings down, the water bomb drops from the sky
    Block hammerPick;
    bool boosterBusy; Coroutine boosterCo; float lastClank = -9f; Vector3 camKick; float camTension;
    static Material hamHandle, hamHead, balloonMat;
    void ApplyTarget(Vector2 p)
    {
        if (boosterBusy) return;
        if (target == "hammer")
        {   // pick the piece FIRST, then swing at that piece: the hammer lands exactly where the smash happens
            var hb = HammerPick(p);
            if (hb == null) { PopText("Chạm trúng 1 món nhé!", p, Color.white, 40); Sfx.Play("squeak", 0.4f, 0.8f); return; }   // stays armed, nothing spent
            p = HammerSpot(hb, p); hammerPick = hb;
        }
        string k = target; target = null; undoSnap = null; SaveData.SetBoost(k, SaveData.GetBoost(k) - 1); shotSmash = 0;
        boosterCo = StartCoroutine(BoosterAnim(k, p));
    }

    System.Collections.IEnumerator BoosterAnim(string k, Vector2 p)
    {
        boosterBusy = true;
        if (k == "bomb")
        {
            if (balloonMat == null) balloonMat = Art.Mat(new Color(0.3f, 0.65f, 1f), 0.95f);
            var b = Art.Prim(PrimitiveType.Sphere, fx, W(p, 7f), Vector3.one * 0.7f, balloonMat);
            DuckMeshArt.SwapBalloon(b);
            Sfx.Play("squeak", 0.5f, 1.6f);
            Vector3 from = W(p, 7f), to = W(p, 0.35f);
            for (float t0 = 0; t0 < 0.3f; t0 += Time.deltaTime)
            {
                float e = t0 / 0.3f; b.position = Vector3.Lerp(from, to, e * e);
                b.localScale = new Vector3(0.7f - e * 0.08f, 0.7f + e * 0.25f, 0.7f - e * 0.08f);   // stretches as it falls
                yield return null;
            }
            Destroy(b.gameObject);
            ApplyBooster(k, p);
        }
        else
        {
            if (hamHandle == null) { hamHandle = Art.Mat(new Color(0.62f, 0.42f, 0.25f), 0.4f); hamHead = Art.Mat(new Color(0.9f, 0.32f, 0.3f), 0.7f); }
            var root = new GameObject("Hammer").transform; root.SetParent(fx, false); root.position = W(p, 0.45f) + new Vector3(-1.35f * 1.25f, 0, 0.15f); root.localScale = Vector3.one * 1.25f;
            if (DuckMeshArt.TryHammer(root))
            {   // the mesh is modelled head toward -x: turn it so the head sits at +1.4 like the fallback, right over the target
                foreach (Transform c in root) c.localRotation = Quaternion.Euler(0, 180f, 0) * c.localRotation;
            }
            else
            {
                Art.Prim(PrimitiveType.Cylinder, root, new Vector3(0.65f, 0, 0), new Vector3(0.13f, 0.65f, 0.13f), hamHandle, new Vector3(0, 0, 90));
                Art.Prim(PrimitiveType.Cube, root, new Vector3(1.35f, 0, 0), new Vector3(0.42f, 0.7f, 0.46f), hamHead);
                Art.Prim(PrimitiveType.Cube, root, new Vector3(1.35f, -0.3f, 0), new Vector3(0.46f, 0.1f, 0.5f), hamHandle);   // striking face
            }
            foreach (var r in root.GetComponentsInChildren<Renderer>()) r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            // wind-up, then a fast accelerating swing down
            for (float t0 = 0; t0 < 0.14f; t0 += Time.deltaTime) { root.localEulerAngles = new Vector3(0, 0, Mathf.Lerp(40f, 80f, t0 / 0.14f)); yield return null; }
            Sfx.Play("squeak", 0.4f, 0.6f);
            for (float t0 = 0; t0 < 0.12f; t0 += Time.deltaTime) { float e = t0 / 0.12f; root.localEulerAngles = new Vector3(0, 0, Mathf.Lerp(80f, -4f, e * e)); yield return null; }
            root.localEulerAngles = new Vector3(0, 0, -4f);
            ApplyBooster(k, p);
            yield return new WaitForSeconds(0.14f);
            for (float t0 = 0; t0 < 0.22f; t0 += Time.deltaTime)
            {
                float e = t0 / 0.22f; root.localEulerAngles = new Vector3(0, 0, Mathf.Lerp(-4f, 50f, e)); root.localScale = Vector3.one * 1.25f * (1 - e * e);
                yield return null;
            }
            Destroy(root.gameObject);
        }
        boosterBusy = false;
    }

    // the piece a hammer tap means: the nearest uncovered piece within a finger's width of the tap
    Block HammerPick(Vector2 p)
    {
        // real distance to each shape (a long shelf used to count as "w/2 closer" and stole taps meant for the screw beside it);
        // ties inside a shape go to the smaller piece, so a screw on a shelf wins over the shelf
        Block best = null; float bd = 1e9f;
        foreach (var b in blocks)
        {
            if (!b.alive || Covered(b)) continue;
            float dd = HammerDist(b, p) + (b.rect ? Mathf.Max(b.w, b.h) : b.r * 2f) * 0.01f;
            if (dd < bd) { bd = dd; best = b; }
        }
        return best != null && bd <= 30 ? best : null;
    }
    static float HammerDist(Block b, Vector2 p)
    {
        if (!b.rect) return Mathf.Max(0, Vector2.Distance(b.p, p) - b.r);
        float dx = Mathf.Max(0, Mathf.Abs(p.x - b.p.x) - b.w / 2), dy = Mathf.Max(0, Mathf.Abs(p.y - b.p.y) - b.h / 2);
        return Mathf.Sqrt(dx * dx + dy * dy);
    }
    // where the hammer head comes down: the piece's centre, or for a long piece the tapped spot on it
    static Vector2 HammerSpot(Block b, Vector2 p) => !b.rect ? b.p
        : new Vector2(Mathf.Clamp(p.x, b.p.x - b.w / 2 + 20, b.p.x + b.w / 2 - 20), b.p.y);

    void ApplyBooster(string k, Vector2 p)
    {
        if (k == "bomb") { Explode(p, 120, 3); PopText("ẦM!", p, new Color(0.3f, 0.75f, 1f), 70); Splash(p, 30); return; }
        var best = hammerPick != null && hammerPick.alive ? hammerPick : HammerPick(p); hammerPick = null;   // the piece chosen at the tap
        if (best == null) { SaveData.SetBoost(k, SaveData.GetBoost(k) + 1); PopText("Trượt!", p, Color.white, 40); return; }
        HitStop(0.08f); Shake(0.5f); PopText("BỐP!", best.p, new Color(1f, 0.88f, 0.3f), 70); Sfx.Play("crash", 0.7f, 1.4f);
        if (best.type == "plank") { best.falling = 0.0001f; var pl = best; Later(0.2f, () => Crash(pl)); }
        else if (best.type == "stone") { best.alive = false; Debris(best.p, Color.gray, 10, 1); Destroy(best.view.gameObject); }
        else Damage(best, 99);
    }

    // =====================================================================
    // INPUT
    // =====================================================================
    bool ScreenToSim(Vector3 screen, out Vector2 sim)
    {
        var ray = cam.ScreenPointToRay(screen);
        var plane = new Plane(Vector3.up, new Vector3(0, 0.25f, 0));
        sim = default;
        if (!plane.Raycast(ray, out float dist)) return false;
        var w = ray.GetPoint(dist);
        sim = new Vector2(w.x / K + 270, CY - w.z / K);
        return true;
    }

    // pointer source: the real mouse/touch, or a scripted pointer for automated tests (same code path)
    bool simInput, simDown, simHeld, simUp; Vector3 simPos;
    bool PDown() => simInput ? simDown : Input.GetMouseButtonDown(0);
    bool PHeld() => simInput ? simHeld : Input.GetMouseButton(0);
    bool PUp() => simInput ? simUp : Input.GetMouseButtonUp(0);
    Vector3 PPos() => simInput ? simPos : Input.mousePosition;
    static bool SimOverUI(Vector3 pos)
    {
        if (EventSystem.current == null) return false;
        var ped = new PointerEventData(EventSystem.current) { position = pos }; var hits = new List<RaycastResult>();
        EventSystem.current.RaycastAll(ped, hits); return hits.Count > 0;
    }
    // test: press where the duck is DRAWN, pull `pull` screen px in screen direction `dir`, release. Returns "launched" or why not.
    // hold a pull without releasing (for screenshots of the aiming UI); DebugAimRelease lets go
    public void DebugAimHold(Vector2 dir, float pull)
    {
        if (loaded == null || loaded.view == null) return;
        var sp = (Vector2)cam.WorldToScreenPoint(loaded.view.position + Vector3.up * 0.45f);
        simInput = true; simPos = sp; simDown = true; simHeld = true; simUp = false; HandleInput(); simDown = false;
        for (int i = 1; i <= 10; i++) { simPos = sp + dir.normalized * pull * i / 10f; HandleInput(); }
    }
    public void DebugAimRelease() { simHeld = false; simUp = true; HandleInput(); simUp = false; simInput = false; }
    public string DebugTouchShot(Vector2 dir, float pull)
    {
        if (loaded == null || loaded.view == null) return "no duck";
        var sp = (Vector2)cam.WorldToScreenPoint(loaded.view.position + Vector3.up * 0.45f);
        int before = shotsTaken; simInput = true;
        simPos = sp; simDown = true; simHeld = true; simUp = false; HandleInput(); simDown = false;
        bool grabbed = drag != null;
        for (int i = 1; i <= 10; i++) { simPos = sp + dir.normalized * pull * i / 10f; HandleInput(); }
        simHeld = false; simUp = true; HandleInput(); simUp = false; simInput = false;
        return (grabbed ? "grabbed" : "NOT grabbed") + " at " + sp + (shotsTaken > before || moving ? " launched" : " no shot") + " overUI " + SimOverUI(sp);
    }

    void HandleInput()
    {
        // the intro card never eats a touch: the first press hides it AND grabs the duck / picks a dock right away
        // (it used to only dismiss the card for ~5 s - with the duck far from the card, e.g. top docks in level 10, taps "didn't register")
        if (Tutoring) return;   // the new-thing spotlight owns every tap until it is closed
        if (introTimer > 0) { if (PDown()) { introTimer = 0; introRoot.gameObject.SetActive(false); } else return; }
        if (state != "play") return;
        bool overUI = simInput ? SimOverUI(simPos) : EventSystem.current != null && EventSystem.current.IsPointerOverGameObject() ||
                      (Input.touchCount > 0 && EventSystem.current != null && EventSystem.current.IsPointerOverGameObject(Input.GetTouch(0).fingerId));
        if (PDown() && !overUI && !moving && target == null && TryPickRugDuck(PPos())) return;
        if (PDown() && !overUI && !moving && ScreenToSim(PPos(), out var p))
        {
            if (target != null) { if (p.y > TY && p.y < TY + TH) ApplyTarget(p); return; }
            Duck best = null;
            // generous grab radius: fingers are fat. Only the duck on the dock can be aimed
            if (loaded != null && loaded.spawnT <= 0 && Vector2.Distance(loaded.p, p) < loaded.r + 60) best = loaded;
            if (best == null)
            {   // tapped a different dock: hop the duck over there
                int di = -1; float dbest = 62f;
                for (int i = 0; i < docks.Count; i++) { float dd = Vector2.Distance(docks[i], p); if (dd < dbest) { dbest = dd; di = i; } }
                if (di >= 0 && di != dock) { MoveToDock(di); if (level == 5 && !tutDock) hint = ""; tutDock = true; return; }
            }
            // drag anywhere: a press away from the duck (and from the other docks) still grabs the duck on the launcher -
            // the pull is measured from the press point, so a duck parked at the screen edge is aimed from open water
            dragAny = best == null && loaded != null && loaded.spawnT <= 0;
            if (dragAny) best = loaded;
            drag = best; dragPt = dragSm = dragGrab = p;
            if (best != null) { best.squash = 0.12f; Sfx.Play("squeak", 0.35f, 1.5f); }
        }
        if (drag != null && PHeld() && ScreenToSim(PPos(), out var q)) dragPt = q;
        if (drag != null && PUp())
        {
            var pv = Pull(); var d = drag; drag = null; d.pullVis = 0;
            if (pv.z >= CANCEL_PULL) Launch(d, AimAssist(d, new Vector2(pv.x, pv.y), MAX_PULL) * MAX_SPEED);   // same full power every shot: only the direction is yours
            else
            {   // released inside the cancel ring: no shot (no accidental fire)
                if (pv.z > 8 || !dragAny) { d.squash = 0.2f; Sfx.Play("quack", 0.5f, UnityEngine.Random.Range(1.1f, 1.3f)); }
                if (pv.z > 8 || !dragAny) PopText(pv.z > 8 ? "Đã huỷ" : "Quạc!", d.p + new Vector2(0, -46), Color.white, 34);   // a stray tap on open water stays quiet
            }
        }
    }

    // (dirX, dirY, power)
    Vector3 Pull() => PullFrom(dragPt);
    Vector3 PullFrom(Vector2 pt)
    {
        // pull is measured from where the finger first pressed (not from the duck), with extra gain:
        // a duck parked against the screen edge can still be aimed any way without the finger leaving the screen
        var dl = (dragGrab - pt) * PULL_GAIN; float l = dl.magnitude;
        if (l < 1) return Vector3.zero;
        return new Vector3(dl.x / l, dl.y / l, Mathf.Min(l, MAX_PULL));
    }

    static Color PowerColor(float pw) => pw < 0.5f ? Color.Lerp(Color.white, new Color(1f, 0.9f, 0.3f), pw / 0.5f)
                                                   : Color.Lerp(new Color(1f, 0.9f, 0.3f), new Color(1f, 0.38f, 0.25f), (pw - 0.5f) / 0.5f);

    // ===================== idle hint: after a few idle seconds, suggest the shot that smashes the most =====================
    readonly List<Transform> hintDots = new List<Transform>();
    readonly List<Vector2> hintPath = new List<Vector2>();
    readonly HashSet<Block> simHits = new HashSet<Block>();
    float idleT; int hintSearch = -1, hintBestDuck = -1; float hintBestScore; Vector2 hintBestDir; bool hintReady, hintShown;
    int hintN = 48;
    const int HINT_ANGLES = 240;   // 1.5 deg: bank shots into cups / onto key lasers have ~2 deg windows (24 = 15 deg steps never found them)
    int predJump = -1;

    // cheap straight-line prediction (same rules as the aim preview); weights chain-reaction blocks higher
    int predBounces;
    readonly Stack<Block> chainStack = new Stack<Block>();
    // how many MORE pieces a broken piece takes with it (bath bomb / TNT blasts, laser rows, domino lines, chained),
    // mirroring the real rules so the hint picks the shot that really clears the most
    float ChainValue(Block first)
    {
        float extra = 0; chainStack.Clear(); chainStack.Push(first);
        while (chainStack.Count > 0)
        {
            var c = chainStack.Pop();
            bool blast = c.type == "bathbomb" || c.type == "tnt", laser = c.type == "laser", dom = c.type == "domino";
            if (c.type == "screw")
            {   // shelf legs: snap both and the whole shelf crashes, taking everything standing on it
                bool other = blocks.Any(o => o != c && o.type == "screw" && o.pid == c.pid && o.alive && !simHits.Contains(o));
                float w = other ? 0.5f : 1f;
                foreach (var o in blocks) if (o.alive && !o.Hard && o.under != null && o.under.pid == c.pid && !simHits.Contains(o)) { extra += w; if (!other) simHits.Add(o); }
                continue;
            }
            if (!blast && !laser && !dom) continue;
            float R = c.type == "tnt" ? 95f : 85f; int pow = c.type == "tnt" ? 3 : 2;
            foreach (var o in blocks)
            {
                if (!o.alive || o.Hard || o.falling > 0 || simHits.Contains(o)) continue;
                bool takes = blast ? (o.p - c.p).sqrMagnitude < R * R && o.hp <= pow
                           : laser ? (c.dir == "h" ? Mathf.Abs(o.p.y - c.p.y) < 24f : Mathf.Abs(o.p.x - c.p.x) < 24f) && o.hp <= 2
                           : o.type == "domino" && o.pid == c.pid;
                if (!takes) continue;
                simHits.Add(o); extra += 1f;
                if (o.type == "bathbomb" || o.type == "tnt" || o.type == "laser" || o.type == "domino") chainStack.Push(o);
            }
            if (dom && c == first) extra += 1.5f;   // the last tile slams into what's at the end of the line (once per line)
        }
        return extra;
    }

    float PredictShot(Duck d, Vector2 dir, List<Vector2> path)
    {
        Vector2 gp = d.p, gv = dir; float len = 260 + MAX_PULL * 4.5f + (path == null ? Mathf.Max(DebugSeeFar, hintN > 48 ? 600f : 0f) : path == hintPath && hintN > 48 ? 600f : 0), score = 0;   // the hint search/path see long bank shots (cups, key lasers); the player's own aim line stays short simHits.Clear();
        path?.Clear(); path?.Add(gp);
        int dmg = d.kind == "rocket" ? 3 : d.Dmg; float r2 = 0; bool jumped = false; if (path != null) predJump = -1; predBounces = 0;
        for (float st = 0; st < len; st += 6)
        {
            gp += gv * 6;
            if (whirls.Count > 0 && d.kind != "rocket") { float om = WhirlTurn(gp, out _); if (om > 0) gv = Rot((gv + WhirlPull(gp) * (6f / MAX_SPEED) / MAX_SPEED).normalized, om * 6f / MAX_SPEED * 1.1f); }
            if (flows.Count > 0 && d.kind != "rocket") { var fdir = FlowAt(gp); if (fdir != Vector2.zero) gv = (gv * MAX_SPEED + fdir * FLOW_ACC * 6f / MAX_SPEED).normalized; }
            if (TubWalls(ref gp, ref gv, d.r, 1f)) path?.Add(gp);
            foreach (var m in bumpers) if (CircleRect(gp, d.r, m, out var bh)) { gp += bh.n * bh.pen; Reflect(ref gv, bh.n, 1f); path?.Add(gp); }
            gv.Normalize();
            if (!jumped && st > 10)
                foreach (var pt in portals)
                {
                    bool inA = (gp - pt.a).sqrMagnitude < PORTAL_R * PORTAL_R, inB = !inA && (gp - pt.b).sqrMagnitude < PORTAL_R * PORTAL_R;
                    if (!inA && !inB) continue;
                    path?.Add(gp); gp = (inA ? pt.b : pt.a) + gv * 4f; jumped = true; score += 1.5f;   // small nudge only: what the duck smashes AFTER the pipe is what counts
                    if (path != null) { predJump = path.Count; path.Add(gp); }   // the hop itself is not drawn
                    break;
                }
            bool stop = false;
            for (int i = 0; i < ducks.Count; i++) { var o = ducks[i]; if (o == d) continue; r2 = o.r + d.r; if ((o.p - gp).sqrMagnitude < r2 * r2) { stop = true; score += 3f; break; } }   // billiards: the bumped duck flies off powered up
            if (!stop)
                for (int i = 0; i < blocks.Count; i++)
                {
                    var b = blocks[i];
                    if (!b.alive || Covered(b) || b.falling > 0 || simHits.Contains(b) || b.open) continue;
                    bool hitIt; Hit hh;
                    if (b.mvAmp > 0)
                    {   // moving target: where it will be when the duck gets there (same rule as the aim preview)
                        var saved = b.p; b.p.x = b.mvCx + Mathf.Sin(b.mvPhase + st / (MAX_SPEED * 0.85f) * b.mvSp) * b.mvAmp;
                        hitIt = Collide(gp, d.r, b, out hh); b.p = saved;
                    }
                    else hitIt = Collide(gp, d.r, b, out hh);
                    if (!hitIt) continue;
                    if (!b.Hard && b.hp <= dmg)
                    {   // breaks: count it AND everything its chain reaction takes with it
                        simHits.Add(b); len -= 10;
                        score += (b.type == "gold" ? 6f : b.type == "chest" ? 3f : 1f) + ChainValue(b);
                    }
                    else if (b.type == "ring" && b.hp > 1) { score += 4f; stop = true; break; }   // knocking a ring sends it skating
                    else if (b.type == "boss") { score += 3f; stop = true; break; }
                    else
                    {   // won't break (stone, shelf, multi-hit): a dent is worth a little, then the duck bounces on like the real one
                        if (!b.Hard) score += 0.35f * Mathf.Min(dmg, b.hp);
                        if (++predBounces > 3) { stop = true; break; }
                        gp += hh.n * (hh.pen + 1f); Reflect(ref gv, hh.n, 1f); gv.Normalize(); path?.Add(gp);
                        len = st + (len - st) * 0.55f;   // loses pace on every bounce
                        break;
                    }
                }
            if (stop) break;
        }
        path?.Add(gp);
        return score;
    }

    void HideHint() { hintShown = false; foreach (var h in hintDots) if (h.gameObject.activeSelf) h.gameObject.SetActive(false); }

    int par3 = 5, par2 = 7;   // stars come from how FEW ducks you needed (puzzle), not from leftover moves
    bool bumpTeach; int bumpMoves; bool tutKind, tutDock; int hintBestDock; bool lastShotWeak; Vector2? lastAssist;
    void UpdateHint(float rdt)
    {
        UpdateKeys(rdt);
        if (bumpTeach && state == "play" && !moving && drag == null && introTimer <= 0 && !Tutoring && shotsTaken == 0 && !PHeld() && ducks.Count >= 2)
        {   // one-time lesson: show a shot from one duck straight into another (why there are several ducks)
            int ia = -1, ib = -1; float best = 1e9f;
            for (int i = 0; i < ducks.Count; i++) for (int j = 0; j < ducks.Count; j++)
                {
                    if (i == j || ducks[i] != loaded) continue; var dl = ducks[j].p - ducks[i].p; float dd = dl.sqrMagnitude;
                    if (dl.y < -20 && dd > 60 * 60 && dd < best) { best = dd; ia = i; ib = j; }   // the other duck sits in front (towards the blocks)
                }
            if (ia >= 0)
            {
                hintBestDuck = ia; hintBestDir = (ducks[ib].p - ducks[ia].p).normalized; PredictShot(ducks[ia], hintBestDir, hintPath);
                hintReady = true; hintSearch = -1; idleT = Mathf.Max(idleT, 20f);
                hint = "Bắn vịt húc vịt: phá x2!";
            }
        }
        bool can = state == "play" && !moving && drag == null && introTimer <= 0 && !Tutoring && target == null && ducks.Count > 0
                   && !popupRoot.gameObject.activeSelf && !(winScr != null && winScr.Visible) && !(loseScr != null && loseScr.Visible) && (guideRoot == null || !guideRoot.gameObject.activeSelf) && Time.timeScale > 0;
        if (!can || PHeld()) { idleT = 0; hintReady = false; hintSearch = -1; if (hintShown) HideHint(); return; }
        idleT += rdt;
        // help arrives early: before the first shot and right after a weak one (so a stuck player always learns where to aim)
        // hint timing follows the tier: easy levels help sooner, hard ones leave more time to think first
        int ht = level >= 1 && level <= LevelLibrary.Count ? LevelLibrary.Tier(level) : 1;
        // Dễ/Vừa: a quick nudge. Khó/Cực khó: the puzzle IS the level, so let the player think before giving it away
        float hintAt = ht >= 2
            ? (shotsTaken == 0 ? (ht >= 3 ? 15f : 12f) : lastShotWeak ? 8f : ht >= 3 ? 12f : 10f)
            : shotsTaken == 0 || lastShotWeak ? (ht == 1 ? 3.5f : 2.5f) : ht == 0 ? 4f : 6f;
        // 2026-12-09 puzzle pass: after the tutorial the game no longer solves the level for you after a few seconds -
        // think first; the best-shot line only comes after a long pause (stuck players still get unstuck)
        if (level > LevelLibrary.Onboarding && level <= LevelLibrary.Count) hintAt = ht >= 2 ? 30f : 20f;
        if (idleT > hintAt && hintSearch < 0 && !hintReady && loaded != null && loaded.spawnT <= 0) { hintSearch = 0; hintBestScore = 0; hintBestDuck = -1; hintBestDock = dock; hintN = blocks.Count(b => b.alive && !b.Hard) <= 30 ? HINT_ANGLES : 48; }   // fine sweep only in the end-game (few pieces = cheap sims; that is when bank shots matter)
        if (hintSearch >= 0 && loaded != null)
        {   // a few candidates per frame so the search never causes a hitch; tries every dock
            int total = docks.Count * hintN; var home = loaded.p; float t0 = Time.realtimeSinceStartup;
            for (int k = 0; hintSearch < total && (k < 1 || Time.realtimeSinceStartup - t0 < 0.003f); k++, hintSearch++)   // time-boxed: ~3 ms a frame (a dense level cost 10-50 ms a frame at a fixed 6)
            {
                int di = hintSearch / hintN;
                float a = (level <= LevelLibrary.Onboarding ? Mathf.Lerp(-165f, -15f, (hintSearch % hintN) / (hintN - 1f))   // upward fan (sim y points down)
                                                             : (hintSearch % hintN) * (360f / hintN) - 180f) * Mathf.Deg2Rad;        // ducks can sit anywhere now: all round
                var dir = new Vector2(Mathf.Cos(a), Mathf.Sin(a));
                loaded.p = docks[di];
                float sc = PredictShot(loaded, dir, null) + (di == dock ? 0.5f : 0f);   // a tie stays on the current dock
                loaded.p = home;
                if (sc > hintBestScore) { hintBestScore = sc; hintBestDir = dir; hintBestDock = di; hintBestDuck = ducks.IndexOf(loaded); }
            }
            if (hintSearch >= total)
            {
                hintSearch = -1; hintReady = hintBestDuck >= 0;
                if (hintReady)
                {
                    hintBestDuck = ducks.IndexOf(loaded); var home2 = loaded.p;
                    loaded.p = docks[hintBestDock]; PredictShot(loaded, hintBestDir, hintPath); loaded.p = home2;   // path drawn from the suggested dock
                    if (hintBestDock != dock) PopText("Chạm bến này!", docks[hintBestDock] + new Vector2(0, -62), new Color(0.6f, 1f, 0.6f), 40);
                }
            }
        }
        if (hintReady && idleT > hintAt + 1.5f && hintBestDuck >= 0 && hintBestDuck < ducks.Count)
        {
            hintShown = true;
            // marching soft dots along the suggested path
            float total = 0; for (int i = 1; i < hintPath.Count; i++) if (i != predJump) total += Vector2.Distance(hintPath[i - 1], hintPath[i]);
            const float gap = 26f; float at = 30 + Mathf.Repeat(Time.unscaledTime * 60f, gap), walked = 0; int used = 0;
            for (int i = 1; i < hintPath.Count && used < hintDots.Count; i++)
            {
                if (i == predJump) continue;
                Vector2 a = hintPath[i - 1], b = hintPath[i]; float seg = Vector2.Distance(a, b);
                while (at <= walked + seg && used < hintDots.Count)
                {
                    var q = Vector2.Lerp(a, b, seg > 0 ? (at - walked) / seg : 0);
                    var dot = hintDots[used++]; if (!dot.gameObject.activeSelf) dot.gameObject.SetActive(true);
                    dot.position = W(q, 0.3f); dot.localScale = Vector3.one * (0.16f + 0.04f * Mathf.Sin(Time.unscaledTime * 6 + at * 0.05f));
                    at += gap;
                }
                walked += seg;
            }
            for (int i = used; i < hintDots.Count; i++) if (hintDots[i].gameObject.activeSelf) hintDots[i].gameObject.SetActive(false);
        }
    }

    void BuildAim()
    {
        aimRoot = Art.Root("Aim", tubRoot); aimDots.Clear(); pushDots.Clear(); aimVisible = true;
        hintDots.Clear();
        var hm = Art.Mat(new Color(1f, 0.55f, 0.15f), 0.5f, 0, 0.6f);   // warm orange: reads clearly on the bright water
        for (int i = 0; i < 30; i++)
        {
            var hd = Art.Prim(PrimitiveType.Sphere, aimRoot, Vector3.zero, Vector3.one * 0.12f, hm);
            hd.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            hd.gameObject.SetActive(false); hintDots.Add(hd);
        }
        if (mpb == null) mpb = new MaterialPropertyBlock();
        var m = Art.Mat(Color.white, 0.5f, 0, 0.6f, 0.0035f);   // outlined so the dots pop on the bright water
        for (int i = 0; i < 48; i++)
        {
            var dt = Art.Prim(PrimitiveType.Sphere, aimRoot, Vector3.zero, Vector3.one * 0.14f, m);
            dt.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dt.gameObject.SetActive(false); aimDots.Add(dt);
        }
        for (int i = 0; i < 14; i++)
        {
            var dt = Art.Prim(PrimitiveType.Sphere, aimRoot, Vector3.zero, Vector3.one * 0.1f, Art.Mat(new Color(0.55f, 0.9f, 1f), 0.5f, 0, 0.8f));
            dt.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            dt.gameObject.SetActive(false); pushDots.Add(dt);
        }
        frenzyDots.Clear();
        var fm = Art.Mat(new Color(1f, 0.5f, 0.78f), 0.5f, 0, 0.9f);
        for (int i = 0; i < 4 * 7; i++)
        {
            var fd = Art.Prim(PrimitiveType.Sphere, aimRoot, Vector3.zero, Vector3.one * 0.1f, fm);
            fd.GetComponent<Renderer>().shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            fd.gameObject.SetActive(false); frenzyDots.Add(fd);
        }
        aimX = Art.Prim(PrimitiveType.Cube, aimRoot, Vector3.zero, new Vector3(0.3f, 0.05f, 0.08f), Art.Mat(new Color(1f, 0.78f, 0.15f), 0.5f, 0, 1f), new Vector3(0, 45, 0));
        Art.Prim(PrimitiveType.Cube, aimX, Vector3.zero, new Vector3(1, 1, 1), aimX.GetComponent<Renderer>().sharedMaterial, new Vector3(0, 90, 0)).localScale = new Vector3(1, 1, 1);
        aimX.gameObject.SetActive(false);
        band = MakeLine("BandL", 2); band2 = MakeLine("BandR", 2);
        // landing ring: crisp circle where the duck will stop / hit
        aimTarget = Art.Root("Target", aimRoot);
        var ring = aimTarget.gameObject.AddComponent<LineRenderer>(); ring.sharedMaterial = LineMat; ring.useWorldSpace = false; ring.loop = true;
        ring.positionCount = 28; ring.widthMultiplier = 0.09f; ring.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        for (int i = 0; i < 28; i++) { float a = i / 28f * Mathf.PI * 2; ring.SetPosition(i, new Vector3(Mathf.Cos(a), 0, Mathf.Sin(a))); }
        aimTarget.gameObject.SetActive(false);
        // finger knob at the end of the slingshot band
        aimGrab = Art.Prim(PrimitiveType.Sphere, aimRoot, Vector3.zero, new Vector3(0.32f, 0.12f, 0.32f), Art.Mat(Color.white, 0.8f, 0, 0.3f, 0.004f));
        aimGrab.gameObject.SetActive(false);
    }

    LineRenderer MakeLine(string name, int n)
    {
        var go = new GameObject(name); go.transform.SetParent(aimRoot, false);
        var lr = go.AddComponent<LineRenderer>(); lr.sharedMaterial = LineMat; lr.positionCount = n; lr.enabled = false;
        lr.numCapVertices = 4; lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        return lr;
    }

    readonly List<Vector2> aimPath = new List<Vector2>();
    Vector2 dragDir;

    void UpdateAim()
    {
        if (target != null && state == "play" && !moving && ScreenToSim(Input.mousePosition, out var tp))
        {
            float rad = target == "bomb" ? 120f : 34f;
            aimTarget.gameObject.SetActive(true); aimTarget.position = W(tp, 0.1f);
            aimTarget.localScale = Vector3.one * rad * K * (1f + Mathf.Sin(Time.unscaledTime * 8f) * 0.04f);
            var tlr = aimTarget.GetComponent<LineRenderer>(); var tc = target == "bomb" ? new Color(0.35f, 0.75f, 1f, 0.95f) : new Color(1f, 0.85f, 0.3f, 0.95f);
            tlr.startColor = tlr.endColor = tc; aimVisible = true; return;
        }
        if ((drag == null || moving) && !aimVisible) { powerStep = 0; return; }
        aimVisible = drag != null && !moving;
        foreach (var d in aimDots) d.gameObject.SetActive(false);
        foreach (var d in pushDots) d.gameObject.SetActive(false);
        foreach (var d in frenzyDots) d.gameObject.SetActive(false);
        aimX.gameObject.SetActive(false); aimTarget.gameObject.SetActive(false); aimGrab.gameObject.SetActive(false);
        band.enabled = band2.enabled = false; aimCount.gameObject.SetActive(false); powerTxt.gameObject.SetActive(false);
        if (drag == null || moving)
        {
            powerStep = 0;
            foreach (var b in blocks) if (b.scared && b.faces != null && b.ouch <= 0) { b.scared = false; foreach (var f in b.faces) if (f) f.sharedMaterial = Art.FaceNormal(); }
            return;
        }
        // smoothed finger: the band and the dotted line glide instead of jittering
        float udt = Mathf.Min(Time.unscaledDeltaTime, 0.05f);
        dragSm = Vector2.Lerp(dragSm, dragPt, 1 - Mathf.Exp(-26f * udt));
        var pv = PullFrom(dragSm);
        float pw = pv.z / MAX_PULL;
        drag.pullVis = Mathf.Lerp(drag.pullVis, pv.z < 12 ? 0 : pw, 1 - Mathf.Exp(-20f * udt));
        if (pv.z < 12) { powerStep = 0; return; }
        var dir = AimAssist(drag, new Vector2(pv.x, pv.y), MAX_PULL); dragDir = dir; drag.face = Mathf.Atan2(dir.y, dir.x);
        if (pv.z < CANCEL_PULL)
        {   // inside the cancel ring: slack band, no aim line, clear "let go = cancel"
            var g0 = drag.p - dir * (pv.z + 6); var sd = new Vector2(-dir.y, dir.x) * drag.r * 0.85f;
            SetBand(band, drag.p + sd - dir * 4, g0, new Color(0.75f, 0.75f, 0.85f), 0.07f); SetBand(band2, drag.p - sd - dir * 4, g0, new Color(0.75f, 0.75f, 0.85f), 0.07f);
            aimGrab.gameObject.SetActive(true); aimGrab.position = W(g0, 0.32f);
            aimTarget.gameObject.SetActive(true); aimTarget.position = W(drag.p, 0.08f);
            aimTarget.localScale = Vector3.one * CANCEL_PULL * K; var cl = aimTarget.GetComponent<LineRenderer>(); cl.startColor = cl.endColor = new Color(1f, 1f, 1f, 0.6f);
            powerTxt.gameObject.SetActive(true); powerTxt.text = "Thả = huỷ · kéo xa để bắn"; powerTxt.color = new Color(0.85f, 0.88f, 1f); shownPower = -1;
            powerTxt.rectTransform.anchoredPosition = WorldToHud(W(drag.p, 0.4f)) + new Vector2(0, -150);
            powerStep = 0; aimHits.Clear(); return;
        }
        if (assistPt.HasValue)
        {   // locked on: a gold cross on the piece the shot is aimed at
            aimX.gameObject.SetActive(true); aimX.position = W(assistPt.Value, 0.5f);
            aimX.localScale = new Vector3(0.3f, 0.05f, 0.08f) * (1.6f + Mathf.Sin(Time.unscaledTime * 10f) * 0.2f);
            if (lastAssist != assistPt && Time.unscaledTime - lastAssistClick > 0.15f) { Sfx.Play("click", 0.3f, 1.6f); lastAssistClick = Time.unscaledTime; }   // no click spam while sweeping across a full board
        }
        lastAssist = assistPt;
        pw = 1f;   // fixed power: the pull only aims
        int step = Mathf.Min(4, Mathf.FloorToInt(pw * 4.999f));
        if (step != powerStep) { Sfx.Play("click", 0.22f, 0.8f + step * 0.14f); if (step > powerStep) Sfx.Buzz(6 + step * 2); powerStep = step; }
        Color pc = PowerColor(pw);

        // slingshot: two rubber strands from the duck's sides to the finger knob
        var grab = drag.p - dir * (pv.z + 6);
        var side = new Vector2(-dir.y, dir.x) * drag.r * 0.85f;
        float bw = Mathf.Lerp(0.1f, 0.045f, pw);   // stretched band gets thinner
        var bc = Color.Lerp(new Color(1f, 0.55f, 0.6f), new Color(1f, 0.3f, 0.3f), pw);
        SetBand(band, drag.p + side - dir * 4, grab, bc, bw); SetBand(band2, drag.p - side - dir * 4, grab, bc, bw);
        aimGrab.gameObject.SetActive(true); aimGrab.position = W(grab, 0.32f);
        int pct = Mathf.RoundToInt(pw * 100f);
        powerTxt.gameObject.SetActive(level <= LevelLibrary.Onboarding);
        powerTxt.rectTransform.anchoredPosition = WorldToHud(W(drag.p, 0.4f)) + new Vector2(drag.p.x > 380 ? -150 : 150, 20);   // beside the duck, clear of the band + boosters
        if (pct != shownPower) { shownPower = pct; powerTxt.text = "Thả để bắn!"; powerTxt.color = new Color(1f, 0.85f, 0.3f); }
        aimGrab.localScale = new Vector3(0.32f, 0.12f, 0.32f) * (1 + Mathf.Sin(Time.unscaledTime * 12) * 0.06f * pw);

        // trajectory: bounce off the walls, carve through what it will break, stop at the first thing it won't
        // 2026-12-09 puzzle pass: the preview is 1.4x longer - long enough to plan a two-wall bank
        aimPath.Clear(); aimPath.Add(drag.p);
        float aimSpeed = MAX_SPEED;
        Vector2 gp = drag.p, gv = dir; float len = (260 + MAX_PULL * 4.5f) * (level <= 5 ? 1.45f : 1.4f), stepL = 5; int ghostIdx = -1; Vector2? stopPt = null; Duck hitDuck = null; Vector2? firstContact = null; Block hitRing = null;
        // (2026-12-08: the tutorial no longer bends the aim preview onto a lane)   // tutorial: show the bent shot (straight down the lane), not the raw pull
        aimHits.Clear(); int dmg = drag.kind == "rocket" ? 3 : drag.Dmg; bool pierce = frenzyReady; int jumpIdx = -1;
        // the preview knows the dock perk too (DỘI: +1 per wall bounce, MẠNH: first hit +1) - the count must match the shot
        string pPerk = ""; { int di = -1; float bd2 = 1e9f; for (int i = 0; i < docks.Count; i++) { float q = (docks[i] - drag.p).sqrMagnitude; if (q < bd2) { bd2 = q; di = i; } } if (di >= 0 && di < dockPerks.Count && bd2 < 30 * 30) pPerk = dockPerks[di]; }
        int pBank = 0; bool pPowerUsed = false;
        // 2026-12-10 puzzle pass ("Peggle lesson": the shot is a puzzle only while the player has to reason about it): on Khó /
        // Cực khó levels the dotted line stops a short way after the FIRST bounce - the player plans the rest of the bank
        bool shortAim = hardLevel && level > LevelLibrary.Onboarding; int pBounces = 0;
        bool rocketAim = drag.kind == "rocket" && !drag.spent;
        if (rocketAim) { len = ROCKET_SPEED * ROCKET_TIME * 0.85f; pc = new Color(1f, 0.55f, 0.2f); }   // rocket flies full thrust whatever the pull
        for (float s = 0; s < len; s += stepL)
        {
            gp += gv * stepL;
            if (whirls.Count > 0 && drag.kind != "rocket") { float om = WhirlTurn(gp, out _); if (om > 0) gv = Rot((gv + WhirlPull(gp) * (stepL / aimSpeed) / aimSpeed).normalized, om * stepL / aimSpeed * 1.1f); }
            if (flows.Count > 0 && drag.kind != "rocket") { var fdir = FlowAt(gp); if (fdir != Vector2.zero) gv = (gv * aimSpeed + fdir * FLOW_ACC * stepL / aimSpeed).normalized; }
            if (TubWalls(ref gp, ref gv, drag.r, 1f)) { aimPath.Add(gp); if (pPerk == "bank") pBank = Mathf.Min(2, pBank + 1); if (shortAim && ++pBounces == 1) len = Mathf.Min(len, s + 70f); }
            foreach (var m in bumpers)
                if (CircleRect(gp, drag.r, m, out var bh)) { gp += bh.n * bh.pen; Reflect(ref gv, bh.n, 1f); aimPath.Add(gp); if (shortAim && ++pBounces == 1) len = Mathf.Min(len, s + 70f); }
            gv.Normalize();
            if (jumpIdx < 0 && s > 10)
                foreach (var pt in portals)
                {
                    bool inA = (gp - pt.a).sqrMagnitude < PORTAL_R * PORTAL_R, inB = !inA && (gp - pt.b).sqrMagnitude < PORTAL_R * PORTAL_R;
                    if (!inA && !inB) continue;
                    aimPath.Add(gp); gp = (inA ? pt.b : pt.a) + gv * 4f; jumpIdx = aimPath.Count; aimPath.Add(gp);
                    break;
                }
            foreach (var o in ducks) if (o != drag && Vector2.Distance(o.p, gp) < o.r + drag.r) { hitDuck = o; break; }
            bool stop = hitDuck != null;
            if (!stop)
                foreach (var b in blocks)
                {
                    if (!b.alive || Covered(b) || b.falling > 0 || aimHits.Contains(b) || b.open) continue;
                    bool hitIt;
                    if (b.mvAmp > 0)
                    {   // moving target: test where it WILL be when the duck gets this far (honest preview = timing shot)
                        var saved = b.p; float tAhead = s / Mathf.Max(200f, aimSpeed * 0.85f);
                        b.p.x = b.mvCx + Mathf.Sin(b.mvPhase + tAhead * b.mvSp) * b.mvAmp;
                        hitIt = Collide(gp, drag.r, b, out _); b.p = saved;
                    }
                    else hitIt = Collide(gp, drag.r, b, out _);
                    if (!hitIt) continue;
                    int eff = dmg + pBank + (pPerk == "power" && !pPowerUsed ? 1 : 0); pBank = 0; pPowerUsed = true;
                    bool breaks = !b.Hard && b.type != "boss" && (b.type != "chest" || eff >= 3) && (pierce ? b.hp <= 2 : b.hp <= eff);
                    if (firstContact == null) firstContact = gp;
                    if (b.type == "ring" && b.hp > 1 && drag.kind != "rocket" && !pierce) { hitRing = b; stop = true; break; }
                    if (breaks) { if (ghostIdx < 0) aimHits.Add(b); if (drag.kind != "rocket") len -= 10; }
                    else if (ghostIdx < 0 && b.type != "boss")
                    {   // won't break it: show where the duck goes NEXT (one faded bounce) so the rest of the shot isn't a mystery
                        Collide(gp, drag.r, b, out var gh); gp += gh.n * gh.pen; Reflect(ref gv, gh.n, 1f); gv.Normalize();
                        stopPt = gp; aimPath.Add(gp); ghostIdx = aimPath.Count; len = s + Mathf.Min(220f, (len - s) * 0.6f);
                        break;
                    }
                    else { stop = true; break; }
                }
            if (stop) break;
        }
        aimPath.Add(gp);

        // marching dots along the path (they flow toward the target)
        float total = 0; for (int i = 1; i < aimPath.Count; i++) if (i != jumpIdx) total += Vector2.Distance(aimPath[i - 1], aimPath[i]);
        const float gap = 22f; float at = drag.r + 8 + Mathf.Repeat(Time.unscaledTime * 80f, gap), walked = 0; int used = 0;
        for (int i = 1; i < aimPath.Count && used < aimDots.Count; i++)
        {
            if (i == jumpIdx) continue;   // the hop through the pipe is not drawn
            Vector2 a = aimPath[i - 1], b = aimPath[i]; float seg = Vector2.Distance(a, b);
            while (at <= walked + seg && used < aimDots.Count)
            {
                var q = Vector2.Lerp(a, b, seg > 0 ? (at - walked) / seg : 0);
                var dot = aimDots[used++]; dot.gameObject.SetActive(true); dot.position = W(q, 0.32f);
                float f = at / Mathf.Max(1, total);
                bool ghost = ghostIdx > 0 && i >= ghostIdx;
                dot.localScale = new Vector3(1, 0.6f, 1) * Mathf.Lerp(0.22f, 0.12f, f) * (ghost ? 0.7f : 1f);
                var c = ghost ? new Color(0.85f, 0.9f, 1f) : Color.Lerp(pc, Color.white, f * 0.5f);
                mpb.SetColor("_Color", c); mpb.SetColor("_Emission", c * 0.45f); dot.GetComponent<Renderer>().SetPropertyBlock(mpb);
                at += gap;
            }
            walked += seg;
        }

        // landing / impact ring
        aimTarget.gameObject.SetActive(true); aimTarget.position = W(stopPt ?? gp, 0.08f);
        aimTarget.localScale = Vector3.one * drag.r * K * (1.05f + Mathf.Sin(Time.unscaledTime * 9) * 0.06f);
        if (drag.kind == "bomb" && drag.charged && firstContact != null)
        {   // bomb duck: show the blast radius where it first touches something
            aimTarget.position = W(firstContact.Value, 0.08f);
            aimTarget.localScale = Vector3.one * (drag.special ? 120f : 100f) * K * (1f + Mathf.Sin(Time.unscaledTime * 9) * 0.03f);
        }
        var tl = aimTarget.GetComponent<LineRenderer>(); tl.startColor = tl.endColor = new Color(pc.r, pc.g, pc.b, 0.9f);
        // float ring preview: it skates off along the shot direction
        if (hitDuck == null && hitRing != null)
        {
            for (int i = 0; i < pushDots.Count; i++)
            {
                var q = hitRing.p + gv * (hitRing.r + 16 + i * 24);
                pushDots[i].gameObject.SetActive(true); pushDots[i].position = W(q, 0.32f);
                pushDots[i].localScale = Vector3.one * Mathf.Lerp(0.13f, 0.06f, i / (float)pushDots.Count);
            }
        }
        // FRENZY ready: show the fan of 4 extra ducks this shot will release (same angles as Launch)
        if (frenzyReady)
        {
            float baseA = Mathf.Atan2(dir.y, dir.x); int fi = 0;
            foreach (float off in new[] { -0.18f, 0.18f })
                for (int k = 0; k < 7; k++)
                {
                    var q = drag.p + new Vector2(Mathf.Cos(baseA + off), Mathf.Sin(baseA + off)) * (drag.r + 30 + k * 40 + Mathf.Repeat(Time.unscaledTime * 70f, 40f));
                    if (q.x < TX + 10 || q.x > TX + TW - 10 || q.y < TY + 10) { fi++; continue; }
                    var fd = frenzyDots[fi++]; fd.gameObject.SetActive(true); fd.position = W(q, 0.32f);
                    fd.localScale = Vector3.one * Mathf.Lerp(0.24f, 0.12f, k / 6f);
                }
        }
        // billiard preview: where the knocked duck will go
        if (hitDuck != null)
        {   // carom preview: where the knocked duck travels (walls included) and what it will break on the way
            Vector2 cp = hitDuck.p, cvv = (hitDuck.p - gp).normalized; float clen = 140 + pv.z * 2.4f; int used2 = 0;
            for (float s2 = 0; s2 < clen; s2 += 5)
            {
                cp += cvv * 5; TubWalls(ref cp, ref cvv, hitDuck.r, 1f); cvv.Normalize();
                bool stop2 = false;
                foreach (var b in blocks)
                {
                    if (!b.alive || Covered(b) || b.falling > 0 || aimHits.Contains(b) || !Collide(cp, hitDuck.r, b, out _)) continue;
                    if (!b.Hard && b.type != "boss" && b.type != "ring" && b.hp <= hitDuck.Dmg) { aimHits.Add(b); clen -= 8; }
                    else { stop2 = true; break; }
                }
                if (((int)s2) % 20 == 0 && used2 < pushDots.Count)
                {
                    var pd = pushDots[used2++]; pd.gameObject.SetActive(true); pd.position = W(cp, 0.32f);
                    pd.localScale = Vector3.one * Mathf.Lerp(0.14f, 0.07f, used2 / (float)pushDots.Count);
                }
                if (stop2) break;
            }
        }
        // the toys in the line of fire look worried
        foreach (var b in blocks)
        {
            bool sc = b.alive && (aimHits.Contains(b) || b.ouch > 0);
            if (sc != b.scared && b.faces != null) { b.scared = sc; b.blinking = false; foreach (var f in b.faces) if (f) f.sharedMaterial = sc ? Art.FaceScared() : Art.FaceNormal(); }
        }
        bool rbAim = drag.kind == "rainbow" && !drag.spent;
        if (hitDuck != null && aimHits.Count == 0 && !rbAim)
        {
            aimCount.gameObject.SetActive(true);
            aimCount.text = "<size=42>HÚC VỊT = PHÁ x2</size>";
            aimCount.rectTransform.anchoredPosition = WorldToHud(W(hitDuck.p, 0.6f)) + new Vector2(0, 90);
            aimCount.color = new Color(1f, 0.88f, 0.35f);
        }
        else aimCount.gameObject.SetActive(aimHits.Count > 0 || rbAim);
        if (aimHits.Count > 0 || rbAim)
        {
            // the combo payoff right on the aim: "x12 -> Vịt Bom" when this shot alone would hatch a special
            string tierName = null;
            if (state == "play" && level > LevelLibrary.Onboarding)
                if (HATCH_ON) foreach (var tr in TIERS) if (aimHits.Count >= tr.need && LevelLibrary.Unlocked(tr.kind, level)) { tierName = Cap(tr.name); break; }   // no hatched specials any more: no promise of one
            aimCount.text = "x" + aimHits.Count + (drag.kind == "rainbow" && !drag.spent ? " +16" : "") + (tierName != null ? "\n<size=36>→ " + tierName + "</size>" : "");
            aimCount.rectTransform.anchoredPosition = WorldToHud(W(gp, 0.6f)) + new Vector2(0, 70);
            aimCount.color = aimHits.Count >= 10 ? new Color(0.45f, 0.95f, 0.5f) : Color.white;
        }
    }

    static void SetBand(LineRenderer lr, Vector2 a, Vector2 b, Color c, float w)
    {
        lr.enabled = true; lr.SetPosition(0, W(a, 0.34f)); lr.SetPosition(1, W(b, 0.34f));
        lr.startColor = lr.endColor = c; lr.widthMultiplier = w;
    }

    // =====================================================================
    // VIEWS + FX
    // =====================================================================
    Duck shotDuckView;
    void UpdateViews(float dt)
    {
        UpdateDocks(dt); UpdateTray(dt);
        if (moving) { float best = 300 * 300; Duck fd = null; foreach (var d in ducks) { float s2 = d.v.sqrMagnitude; if (s2 > best) { best = s2; fd = d; } } if (fd != null) shotDuckView = fd; }
        else shotDuckView = null;
        bool selectable = state == "play" && !moving && target == null;
        foreach (var d in ducks)
        {
            d.squash = Mathf.Max(0, d.squash - dt); d.stretch = Mathf.Max(0, d.stretch - dt);
            float spd = d.v.magnitude;
            if (spd > 30) d.face = Mathf.LerpAngle(d.face * Mathf.Rad2Deg, Mathf.Atan2(d.v.y, d.v.x) * Mathf.Rad2Deg, 1 - Mathf.Exp(-25 * dt)) * Mathf.Deg2Rad;
            else if (drag != null && d != drag && !moving)
            {   // bystanders turn to watch the duck being aimed (cute, and it reads "everyone's waiting on this shot")
                var lk = drag.p - d.p;
                if (lk.sqrMagnitude > 1) d.face = Mathf.LerpAngle(d.face * Mathf.Rad2Deg, Mathf.Atan2(lk.y, lk.x) * Mathf.Rad2Deg, 1 - Mathf.Exp(-6 * dt)) * Mathf.Deg2Rad;
            }
            else if (moving && shotDuckView != null && shotDuckView != d)
            {   // everyone watches the duck that's flying
                var lk = shotDuckView.p - d.p;
                if (lk.sqrMagnitude > 400) d.face = Mathf.LerpAngle(d.face * Mathf.Rad2Deg, Mathf.Atan2(lk.y, lk.x) * Mathf.Rad2Deg, 1 - Mathf.Exp(-8 * dt)) * Mathf.Deg2Rad;
            }
            else if (drag == null && !moving && state == "play")
            {   // resting ducks turn to face the player (3/4 view): you see their faces, not their tails
                float tgt = 90f - Mathf.Clamp((d.p.x - 270f) * 0.12f, -28f, 28f);
                d.face = Mathf.LerpAngle(d.face * Mathf.Rad2Deg, tgt, 1 - Mathf.Exp(-3f * dt)) * Mathf.Deg2Rad;
            }
            bool dragged = d == drag && !moving;
            float pw = dragged ? d.pullVis : 0;
            // hatching special duck drops in from above with a bounce
            float drop = 0;
            if (d.spawnT > 0)
            {
                d.spawnT -= dt; float f = Mathf.Clamp01(d.spawnT / 0.6f); drop = d.spawnT > 0.6f ? 40f : f * f * 6f;   // waits off-screen, then falls
                if (d.spawnT <= 0 && d.introDrop) { d.introDrop = false; d.squash = 0.3f; Splash(d.p, App.Mobile ? 5 : 8); FxKit.Ripple(W(d.p), 1.1f); Sfx.Play("splash", 0.35f, UnityEngine.Random.Range(1.2f, 1.45f)); }
                else if (d.spawnT <= 0) { d.squash = 0.3f; Splash(d.p, 14); FxKit.Ripple(W(d.p), 1.3f); Sfx.Play("splash", 0.8f, 1.2f); Shake(0.15f); }
            }
            // while aiming the duck leans back toward the finger and trembles at full power
            var lean = dragged ? -dragDir * pw * 10f : Vector2.zero;
            var jit = dragged && pw > 0.95f ? UnityEngine.Random.insideUnitCircle * 1.2f : Vector2.zero;
            // victory: every duck hops and spins
            float hop = 0;
            if (state == "win") { hop = Mathf.Abs(Mathf.Sin(t * 7f + d.p.x * 0.05f)) * 0.55f; d.face += dt * 4f; }
            else if (d.cheer > 0)
            {   // happy double hop + a little spin
                d.cheer -= dt; float ck = 1f - d.cheer;
                hop = Mathf.Abs(Mathf.Sin(ck * Mathf.PI * 2.2f)) * 0.42f * Mathf.Clamp01(d.cheer * 2f);
                if (d.cheer > 0.85f && UnityEngine.Random.value < 0.05f) PopText("Quạc!", d.p + new Vector2(0, -44), Color.white, 32);
            }
            else if (state == "lose") hop = -0.07f;
            else if (moves == 1 && state == "play" && !moving) hop = -0.04f + Mathf.Sin(t * 2f + d.p.x) * 0.02f;   // last move: the ducks sink a little, nervous
            d.view.position = W(d.p + lean + jit) + Vector3.up * (Mathf.Sin(t * 3 + d.p.x) * 0.02f + drop + hop);
            if (d.view.TryGetComponent<DuckIdle>(out var wing)) wing.Feed(d.squash, d.cheer, d.dizzy, state);
            // sim y is down, world z is up: direction (cos, -sin)
            d.view.rotation = Quaternion.Euler(0, Mathf.Atan2(Mathf.Cos(d.face), -Mathf.Sin(d.face)) * Mathf.Rad2Deg, 0);
            if (d.eyes == null) d.eyes = d.view.GetComponentsInChildren<Transform>(true).Where(x => x.name == "Eye").ToArray();
            if (d.eyes.Length > 0)
            {   // blink every few seconds: the toys feel alive
                d.blink -= dt; float sy = 1f;
                if (d.blink < 0) { float bt = -d.blink; sy = bt < 0.07f ? 1f - bt / 0.07f * 0.88f : 0.12f + (bt - 0.07f) / 0.07f * 0.88f; if (bt > 0.14f) { d.blink = UnityEngine.Random.Range(2f, 5f); sy = 1f; } }
                if (state == "lose" || d.cheer > 0.15f || state == "win") sy = Mathf.Min(sy, state == "lose" ? 0.45f : 0.3f);   // sad droop / happy squint
                else if (d == drag && !moving) sy = Mathf.Min(sy, 0.55f);                       // aiming: narrowed, focused eyes
                else if (d.v.sqrMagnitude > 500 * 500) sy = Mathf.Max(sy, 1.18f);          // flying: wide eyes
                foreach (var e in d.eyes) if (e) e.localScale = new Vector3(1f, sy, 1f);
            }
            float s = d.squash * 1.6f, st = d.stretch * 1.8f;
            d.body.localRotation = dragged ? Quaternion.Euler(-pw * 14f, 0, 0)
                : spd < 20 ? Quaternion.Euler(Mathf.Sin(t * 2.3f + d.p.y) * 4, Mathf.Sin(t * 1.7f + d.p.x) * 12, 0) : Quaternion.Euler(Mathf.Min(10, spd / 90f), 0, 0);
            // squash on hits, stretch along the shot on launch, squish down + elongate while being pulled
            d.body.localScale = new Vector3((1 + s) * (1 - st * 0.35f) * (1 - pw * 0.12f), (1 - s) * (1 - pw * 0.1f), (1 + s) * (1 + st) * (1 + pw * 0.22f));
            d.ring.gameObject.SetActive((selectable && d == loaded) || d.frenzy || d.boost || (frenzyReady && !moving && d == loaded));
            if (d.ring.gameObject.activeSelf)
            {
                float pulse = 1.8f + (dragged ? 0.25f + pw * 0.25f + Mathf.Sin(t * 5) * 0.05f : 0);   // steady while waiting, only breathes while aiming
                d.ring.localScale = new Vector3(pulse, 0.01f, pulse);
                Color rc = d.boost ? new Color(1f, 0.78f, 0.2f, 0.85f)   // powered up by a bump: gold ring
                         : frenzyReady || d.frenzy ? new Color(1f, 0.5f, 0.75f, 0.6f)
                         : dragged ? (Color)(Color32)Color.Lerp(new Color(1, 1, 1, 0.7f), new Color(1f, 0.45f, 0.3f, 0.75f), powerStep / 4f)
                         : d.special ? new Color(1f, 0.8f, 0.3f, 0.6f) : new Color(0.45f, 0.9f, 0.55f, 0.42f);
                if (d.ringCol != rc) { d.ringCol = rc; d.ring.GetComponent<Renderer>().sharedMaterial = Art.RingShared(rc); }   // only when the colour changes (the cache key is a string)
            }
            if (d.dizzy > 0)
            {   // smacked the tub wall hard: little stars circle its head
                d.dizzy -= dt;
                if (UnityEngine.Random.value < dt * (App.Mobile ? 10f : 18f)) { float a = t * 9f + UnityEngine.Random.value; FxKit.Sparkle(W(d.p + new Vector2(Mathf.Cos(a), Mathf.Sin(a) * 0.6f) * 16f, 1.35f), new Color(1f, 0.9f, 0.35f), 1); }
            }
            var spark = d.body.Find("Spark"); if (spark) spark.gameObject.SetActive((d.charged || d.special) && Mathf.Sin(t * 14) > -0.3f);
            if (spd > 120 && UnityEngine.Random.value < 0.5f) FxKit.Wake(W(d.p - d.v.normalized * d.r));
            if (d.trail) d.trail.emitting = spd > 260 && d.spawnT <= 0;
            string want = d.clone ? null : KindTag(d.kind);
            if (want != d.tagKind) { if (d.tag) { tags.Remove(d.tag); Destroy(d.tag.gameObject); } d.tag = want != null ? MakeTag(want, KindColor(d.kind), false) : null; d.tagKind = want; }
            if (d.tag) d.tag.anchoredPosition = ClampTag(d.tag, WorldToHud(W(d.p, 0.9f)) + new Vector2(0, 52));
            if (spd < 20 && d.spawnT <= 0 && UnityEngine.Random.value < dt * 0.5f) FxKit.Ripple(W(d.p), 0.75f);   // lazy idle ripples
            if (spd < 20 && !moving && drag == null && state == "play" && d.spawnT <= 0 && !d.clone && UnityEngine.Random.value < dt * 0.05f)
            {   // idle charm: now and then a duck gives a little quack and bounce
                d.squash = 0.18f; PopText("Quạc!", d.p + new Vector2(0, -44), Color.white, 30); Sfx.Play("quack", 0.25f, UnityEngine.Random.Range(1.05f, 1.35f));
            }
            if (d.rocketT > 0) { FxKit.Flame(W(d.p - d.v.normalized * d.r * 1.2f, 0.3f)); if (UnityEngine.Random.value < 0.3f) FxKit.Smoke(W(d.p - d.v.normalized * d.r * 1.6f), 0.3f, 1); }
            if (d.special && !moving && UnityEngine.Random.value < dt * 4) FxKit.Sparkle(W(d.p, 0.5f), d.kind == "rainbow" ? Color.HSVToRGB(UnityEngine.Random.value, 0.5f, 1f) : new Color(1f, 0.85f, 0.4f), 1);
        }
        bool fewLeft = state == "play" && !moving && GoalsLeft() <= 3;
        foreach (var b in blocks)
        {
            if (!b.alive || b.view == null) continue;
            b.hit = Mathf.Max(0, b.hit - dt);
            float k = 1 + b.hit * (b.type == "boss" ? 0.4f : 1.2f);
            if (b.hit > 0 || b.scaled) { b.view.localScale = b.baseScale * k; b.scaled = b.hit > 0; }
            if (b.wob > 0 && b.under == null && b.type != "boss")
            {
                b.wob = Mathf.Max(0, b.wob - dt * 1.6f);
                b.view.localEulerAngles = new Vector3(Mathf.Sin(t * 37f + b.p.x) * b.wob * 40f, 0, Mathf.Sin(t * 43f + b.p.y) * b.wob * 40f);
            }
            if (b.scared && b.wob <= 0 && b.under == null && b.type != "boss" && b.type != "screw" && b.type != "ring" && b.appear >= 1)
            {   // shivering with fear while the shot is lined up on it
                b.view.localEulerAngles = new Vector3(0, 0, Mathf.Sin(Time.unscaledTime * 46f + b.p.x) * 2.6f); b.shiver = true;
            }
            else if (b.shiver) { b.shiver = false; if (b.wob <= 0 && b.under == null && b.type != "boss") b.view.localEulerAngles = Vector3.zero; }
            if (b.type == "boss") b.view.localEulerAngles = new Vector3(0, 0, b.hit > 0 ? Mathf.Sin(t * 60f) * b.hit * 60f : 0);   // the king wobbles when struck
            // floating goodies bob gently on the bath water
            // everything afloat bobs gently on the bath water (slow, small: calm motion, not visual noise)
            bool floats = b.type == "cookie" || b.type == "gold" || b.type == "ice" || b.type == "chest" || b.type == "tnt" || b.type == "laser" || b.type == "boss"
                       || b.Prop || b.type == "bathbomb" || (!App.Mobile && b.type == "pixel");
            float lift = 0;
            if (b.appear < 1)
            {   // level build-in: drop from above with a little overshoot squash
                if (b.delay > 0) { b.delay -= dt; b.view.localScale = Vector3.zero; b.scaled = true; continue; }
                b.appear = Mathf.Min(1, b.appear + dt / 0.28f);
                float e = b.appear; lift = (1 - e) * (1 - e) * 5f;
                b.view.localScale = b.baseScale * (e < 1 ? Mathf.Lerp(0.5f, 1f, e) : 1f); b.scaled = true;
                if (b.appear >= 1) { b.hit = 0.08f; if (UnityEngine.Random.value < 0.25f) FxKit.Ripple(W(b.p), 0.7f); }
            }
            if (b.under != null && b.under.shelf && b.under.view != null)
            {   // standing on a shelf (sinks with it while it collapses)
                float fall = b.under.falling > 0 ? Mathf.Min(1, b.under.falling / 0.35f) : 0;
                lift += 0.84f * (1 - fall); floats = false;
                if (fall > 0) b.view.localEulerAngles = new Vector3(fall * 40f, 0, fall * 25f);
            }
            if (b.type == "ring") { if (b.vel.sqrMagnitude > 1) b.view.Rotate(0, b.vel.magnitude * dt * 0.6f, 0); floats = !App.Mobile; }
            if (b.mvAmp > 0 || floats || lift > 0 || b.appear < 1 || b.type == "ring") b.view.position = W(b.p, lift + (floats ? Mathf.Sin(t * 2.2f + b.p.x * 0.031f + b.p.y * 0.017f) * 0.035f : 0));
            // white flash on hit (property block keeps the shared baked material untouched)
            // last few targets glow softly so the player can find them
            bool aimed = drag != null && !moving && aimHits.Contains(b);   // will break on this shot: light it up while aiming
            if (aimed && b.hit <= 0 && b.appear >= 1) { b.view.localScale = b.baseScale * (1f + 0.05f * Mathf.Sin(Time.unscaledTime * 7f + b.p.x * 0.05f)); b.scaled = true; }   // targeted props breathe: "these will go"
            bool enraged = b.type == "boss" && b.hp <= b.max / 2;
            bool glow = (fewLeft && b.Goal && !Covered(b)) || b.type == "gold" || aimed || enraged;
            if (b.type == "bathbomb" && UnityEngine.Random.value < dt * (App.Mobile ? 0.25f : 0.5f)) FxKit.Bubble(W(b.p + UnityEngine.Random.insideUnitCircle * 10f, 0.3f));   // fizzing: "I go boom"
            if (b.type == "chest" && UnityEngine.Random.value < dt * 0.6f) FxKit.Sparkle(W(b.p + new Vector2(UnityEngine.Random.Range(-18f, 18f), 0), 0.9f), new Color(1f, 0.92f, 0.55f), 1);
            if (b.type == "gold" && b.mvAmp > 0 && UnityEngine.Random.value < dt * 6f) FxKit.Sparkle(W(b.p, 0.5f), new Color(1f, 0.9f, 0.4f), 1);   // drifting gold leaves glints
            if (b.hit > 0 || b.flashing || glow)
            {
                b.flashing = b.hit > 0 || glow;
                var e = b.hit > 0 ? Color.white * Mathf.Min(1f, b.hit * 6f) * 0.55f
                      : aimed ? new Color(1f, 1f, 0.85f) * (0.26f + 0.07f * Mathf.Sin(Time.unscaledTime * 6f))
                      : enraged ? new Color(1f, 0.2f, 0.15f) * (0.25f + 0.2f * Mathf.Sin(t * 10f))
                      : glow ? new Color(1f, 0.85f, 0.35f) * (0.16f + 0.1f * Mathf.Sin(t * 3f)) : Color.clear;
                mpb.Clear(); mpb.SetColor("_Emission", e);
                foreach (var r in b.rends) if (r) r.SetPropertyBlock(b.flashing ? mpb : null);
            }
            if (b.type == "plank" && b.falling > 0) { float f = Mathf.Min(1, b.falling / 0.35f); b.view.position = W(b.p, -f * 0.6f); }
            if (b.type == "laser") b.view.Find("Arrow").localScale = Vector3.one * (1 + Mathf.Sin(t * 8) * 0.08f);
            if (b.ouch > 0)
            {
                b.ouch -= dt;
                if (b.ouch <= 0 && b.scared && (drag == null || !aimHits.Contains(b))) { b.scared = false; foreach (var f in b.faces) if (f) f.sharedMaterial = Art.FaceNormal(); }
            }
            if (b.faces != null && b.faces.Length > 0 && !b.scared)
            {   // the props blink now and then
                b.blinkT -= dt;
                if (!b.blinking && b.blinkT < 0) { b.blinking = true; foreach (var f in b.faces) if (f) f.sharedMaterial = Art.FaceBlink(); }
                else if (b.blinking && b.blinkT < -0.13f) { b.blinking = false; b.blinkT = UnityEngine.Random.Range(3f, 8f); foreach (var f in b.faces) if (f) f.sharedMaterial = Art.FaceNormal(); }
            }
            if (b.tag) b.tag.anchoredPosition = ClampTag(b.tag, WorldToHud(W(b.p, 1.2f)) + new Vector2(0, (b.type == "gold" ? -70 : 58) + Mathf.Sin(t * 3f + b.p.x) * 6f));   // gold sits under the HUD: label goes below it
            if (b.type == "screw") b.view.localEulerAngles = new Vector3(0, t * 30 + b.p.x, 0);
        }
        for (int i = dying.Count - 1; i >= 0; i--)
        {
            var dd = dying[i]; dd.life -= dt;
            if (dd.t == null || dd.life <= 0) { if (dd.t) Destroy(dd.t.gameObject); dying.RemoveAt(i); continue; }
            float f = 1 - dd.life / dd.max;
            if (dd.topple)
            {
                float e = 1 - (1 - f) * (1 - f);
                dd.t.rotation = Quaternion.AngleAxis(e * 95f, dd.axis) * dd.r0;
                dd.t.position = dd.p0 + dd.dir * e * 0.35f + Vector3.down * f * f * 0.6f;
                dd.t.localScale = dd.s0 * (f < 0.65f ? 1f : Mathf.Lerp(1f, 0f, (f - 0.65f) / 0.35f));
            }
            else dd.t.localScale = dd.s0 * (f < 0.4f ? Mathf.Lerp(1f, 1.35f, f / 0.4f) : Mathf.Lerp(1.35f, 0f, (f - 0.4f) / 0.6f));   // quick puff-up then vanish
        }
        foreach (var fl in flows) fl.Scroll(-Mathf.Repeat(t * 1.6f, 1000f));
        foreach (var pt in portals)
        {
            if (pt.sa) pt.sa.Rotate(0, 200f * dt, 0, Space.World);
            if (pt.sb) pt.sb.Rotate(0, 200f * dt, 0, Space.World);
            if (UnityEngine.Random.value < dt * (App.Mobile ? 0.8f : 1.8f)) FxKit.Bubble(W((UnityEngine.Random.value < 0.5f ? pt.a : pt.b) + UnityEngine.Random.insideUnitCircle * 10f));   // the pipes gurgle
        }
        foreach (var w in whirls)
            if (w.view)
            {
                w.view.Rotate(0, 140f * dt, 0, Space.World);   // clockwise on screen, same way it turns the ducks
                if (UnityEngine.Random.value < dt * 1.2f) FxKit.Ripple(W(w.p + UnityEngine.Random.insideUnitCircle * w.r * 0.5f), 0.5f);
                if (UnityEngine.Random.value < dt * (App.Mobile ? 0.8f : 2f)) FxKit.Bubble(W(w.p + UnityEngine.Random.insideUnitCircle * 8f));   // bubbles well up from the eye
            }
        foreach (var m in bumpers)
        {
            m.pulse = Mathf.Max(0, m.pulse - dt); m.view.localScale = m.h >= m.w ? new Vector3(1 + m.pulse * 2, 1, 1) : new Vector3(1, 1, 1 + m.pulse * 2);   // swell across the pad, not along it
            if (m.amp > 0) m.view.position = W(m.x + m.w / 2, m.y + m.h / 2);
        }
    }

    // a drain-pipe mouth on the water: dark swirling hole + a coloured glow ring (each pair shares a colour)
    Transform PortalView(Vector2 p, Color c)
    {   // dark hole + spinning foam swirl + solid coloured rim (each pair shares a colour) + soft glow
        float D = PORTAL_R * 2f * K;
        var hole = Art.Prim(PrimitiveType.Quad, world, W(p, 0.028f), new Vector3(D * 1.05f, D * 1.05f, 1f), PortalHoleMat(), new Vector3(90, 0, 0));
        var swirl = Art.Prim(PrimitiveType.Quad, world, W(p, 0.031f), new Vector3(D, D, 1f), Art.SwirlMat(), new Vector3(90, 0, 0));
        var rim = Art.Prim(PrimitiveType.Quad, world, W(p, 0.034f), new Vector3(D * 1.3f, D * 1.3f, 1f), Art.RingShared(new Color(c.r, c.g, c.b, 1f)), new Vector3(90, 0, 0));
        var glow = Art.Prim(PrimitiveType.Quad, world, W(p, 0.036f), new Vector3(D * 1.75f, D * 1.75f, 1f), Art.Glow(new Color(c.r, c.g, c.b, 0.55f)), new Vector3(90, 0, 0));
        DuckMeshArt.TryDrain(world, W(p, 0.03f), D, c);
        foreach (var t in new[] { hole, swirl, rim, glow }) { var r = t.GetComponent<Renderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }
        return swirl;
    }
    static Texture2D flowTex;
    static Texture2D FlowTex()
    {   // soft white chevrons ">" on a faint aqua band; tiles along u
        if (flowTex != null) return flowTex;
        const int S = 64; flowTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat };
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                float chev = (0.62f - Mathf.Abs(v - 0.5f) * 0.6f) - u;                       // ">" shape: tip at the +u side
                float line = Mathf.Clamp01(1f - Mathf.Abs(chev) / 0.07f) * Mathf.Clamp01((0.42f - Mathf.Abs(v - 0.5f)) / 0.08f);
                float band = 0f;   // the band itself is a separate soft-edged quad (BandTex), so no hard rectangle shows
                px[y * S + x] = Color.Lerp(new Color(0.55f, 0.95f, 1f, band), new Color(1f, 1f, 1f, 0.95f), line);
            }
        flowTex.SetPixels(px); flowTex.Apply();
        return flowTex;
    }
    static Texture2D laneTex;
    static Texture2D LaneTex()
    {   // tutorial lane: bright core, edges and ends fading to clear
        if (laneTex != null) return laneTex;
        const int S = 64; laneTex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                float e = Mathf.Min(Mathf.Min(u, 1 - u) / 0.07f, Mathf.Min(v, 1 - v) / 0.28f);
                e = Mathf.Clamp01(e); e = e * e * (3 - 2 * e);
                px[y * S + x] = new Color(1f, 1f, 1f, e);   // strength comes from the material alpha (it pulses)
            }
        laneTex.SetPixels(px); laneTex.Apply();
        return laneTex;
    }
    static Texture2D bandTex; static Material bandMat;
    static Material BandMat()
    {   // faint aqua strip that fades out towards every edge (a current zone without a hard box outline)
        if (bandMat != null) return bandMat;
        const int S = 64; bandTex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S, v = (y + 0.5f) / S;
                float e = Mathf.Min(Mathf.Min(u, 1 - u) / 0.12f, Mathf.Min(v, 1 - v) / 0.3f);
                e = Mathf.Clamp01(e); e = e * e * (3 - 2 * e);
                px[y * S + x] = new Color(1f, 1f, 1f, 0.2f * e);
            }
        bandTex.SetPixels(px); bandTex.Apply();
        bandMat = Art.Fade(new Color(0.6f, 0.95f, 1f, 1f)); bandMat.mainTexture = bandTex;
        return bandMat;
    }
    static Material portalHole;
    static Material PortalHoleMat()
    {
        if (portalHole == null) { portalHole = Art.Fade(new Color(0.04f, 0.07f, 0.2f, 0.9f)); portalHole.mainTexture = BlobTex(); portalHole.renderQueue = 2985; }
        return portalHole;
    }

    void TeleportFx(Vector2 from, Vector2 to, Color c)
    {
        FxKit.Splash(W(from), 5, 0.8f); FxKit.Splash(W(to), 7, 1.1f);
        var cc = c; cc.a = 0.85f; FxKit.Shockwave(W(from), 1.6f, cc, 0.25f); FxKit.Shockwave(W(to), 2.2f, cc, 0.3f);
        FxKit.Sparkle(W(to, 0.3f), c, 6);
        Sfx.Play("pop", 0.7f, 0.6f); Sfx.Play("splash", 0.6f, 1.4f);
    }

    // ---------- puzzle clarity: point at the piece the level is built around ----------
    readonly List<Vector2> keyPts = new List<Vector2>();
    readonly List<RectTransform> keyTags = new List<RectTransform>();
    string keyName = "", keyType = ""; bool keySolved;
    float keyPulse;
    void ClearKeys() { foreach (var k in keyTags) if (k) { tags.Remove(k); Destroy(k.gameObject); } keyTags.Clear(); keyPts.Clear(); }
    void MarkKeys()
    {
        ClearKeys(); keyName = ""; keyType = ""; keySolved = false; keyPulse = 0;
        if (level <= 1 || LevelLibrary.IsSandbox(level)) return;
        Vector2 dc = Vector2.zero; foreach (var d in ducks) dc += d.p; if (ducks.Count > 0) dc /= ducks.Count;
        // the closest few of one kind of block, labelled once
        void Pick(string type, int n, string label, Color col)
        {
            var list = blocks.Where(b => b.alive && b.type == type && !Covered(b)).OrderBy(b => (b.p - dc).sqrMagnitude).Take(n).ToList();
            if (list.Count == 0) return;
            if (keyName == "") { keyName = label; keyType = type; }
            for (int i = 0; i < list.Count; i++)
            {
                keyPts.Add(list[i].p);
                if (i == 0 && list[i].tag == null) { list[i].tag = MakeTag(label, col, false); keyTags.Add(list[i].tag); }
            }
        }
        // the design names its hook: mark that first (the type order below is only a fallback)
        switch (levelKey)
        {
            case "laser": Pick("laser", 2, "LASER", new Color(0.3f, 0.3f, 0.4f)); break;
            case "bathbomb": Pick("bathbomb", 2, "BOM", new Color(0.65f, 0.42f, 1f)); break;
            case "screw": Pick("screw", 2, "CHÂN KỆ", new Color(1f, 0.6f, 0.25f)); break;
            case "domino": Pick("domino", 1, "DOMINO", new Color(0.28f, 0.28f, 0.34f)); break;
            case "ring": Pick("ring", 2, "PHAO", new Color(0.92f, 0.66f, 0.1f)); break;
            case "ice": Pick("ice", 1, "BĂNG", new Color(0.45f, 0.75f, 1f)); break;
            case "lever": Pick("lever", 1, "CÔNG TẮC", new Color(1f, 0.8f, 0.3f)); break;
            case "chest": Pick("chest", 1, "RƯƠNG VỊT", new Color(0.85f, 0.55f, 0.2f)); break;
            case "bumper": if (bumpers.Count > 0) { keyName = "ĐỆM CAO SU"; foreach (var m in bumpers) keyPts.Add(new Vector2(m.x + m.w / 2, m.y + m.h / 2)); } break;
            case "whirl": if (whirls.Count > 0) { keyName = "XOÁY NƯỚC"; foreach (var w in whirls) keyPts.Add(w.p); } break;
        }
        if (keyPts.Count == 0 && portals.Count > 0) { keyName = "CỐNG NƯỚC"; foreach (var pt in portals) { keyPts.Add(pt.a); keyPts.Add(pt.b); } }
        else if (keyPts.Count == 0 && flows.Count > 0) { keyName = "DÒNG CHẢY"; foreach (var f in flows) keyPts.Add(f.r.center); }
        if (keyPts.Count == 0) Pick("laser", 2, "LASER", new Color(0.3f, 0.3f, 0.4f));   // same charcoal as the laser block
        if (keyPts.Count == 0) Pick("bathbomb", 2, "BOM", new Color(0.65f, 0.42f, 1f));
        if (keyPts.Count == 0) Pick("screw", 2, "CHÂN KỆ", new Color(1f, 0.6f, 0.25f));
        if (keyPts.Count == 0) Pick("domino", 1, "DOMINO", new Color(0.28f, 0.28f, 0.34f));
        if (keyPts.Count == 0) Pick("ring", 2, "PHAO", new Color(0.92f, 0.66f, 0.1f));
        if (keyPts.Count == 0 && bumpers.Count > 0) { keyName = "ĐỆM CAO SU"; foreach (var m in bumpers) keyPts.Add(new Vector2(m.x + m.w / 2, m.y + m.h / 2)); }
        if (keyPts.Count == 0) Pick("ice", 1, "BĂNG", new Color(0.45f, 0.75f, 1f));
        if (keyPts.Count == 0 && ducks.Count >= 5)
        {   // billiards level: the rack of ducks IS the puzzle
            keyName = "HÚC VỊT"; float maxY = ducks.Max(x => x.p.y);
            foreach (var dk in ducks) if (dk.p.y < maxY - 1) keyPts.Add(dk.p);
        }
        if (keyPts.Count > 6) keyPts.RemoveRange(6, keyPts.Count - 6);
    }
    // pulse rings on the key pieces until the first shot (and again while the player is stuck)
    void UpdateKeys(float rdt)
    {
        if (keyPts.Count == 0 || state != "play" || moving || drag != null) return;
        if (shotsTaken > 0 && idleT < 6f) return;
        keyPulse -= rdt; if (keyPulse > 0) return;
        keyPulse = 0.9f;
        foreach (var p in keyPts) FxKit.Shockwave(W(p, 0.05f), 2.4f, new Color(1f, 0.92f, 0.45f, 0.85f), 0.6f);
    }

    void Ouch(Block b, float time)
    {
        if (b.faces == null || b.faces.Length == 0) return;
        b.ouch = Mathf.Max(b.ouch, time); b.blinking = false;
        if (!b.scared) { b.scared = true; foreach (var f in b.faces) if (f) f.sharedMaterial = Art.FaceScared(); }
    }

    void Splash(Vector2 p, int n) => FxKit.Splash(W(p), Mathf.Max(3, n), n > 12 ? 1.4f : 1f);
    void Debris(Vector2 p, Color c, int n, float power)
    {
        int chunks = Mathf.Clamp(n / 3, 1, App.Mobile ? 2 : 4);   // a few solid 3D chunks + many cheap particles
        for (int i = 0; i < chunks; i++) SpawnBit(W(p, 0.3f), c, UnityEngine.Random.Range(0.1f, 0.22f), 4.5f * power, UnityEngine.Random.Range(0.6f, 1f), PrimitiveType.Cube);
        FxKit.Crumbs(W(p), c, Mathf.RoundToInt(n * (App.Mobile ? 0.6f : 1.1f)));
        FxKit.Sparkle(W(p), c, Mathf.Clamp(n / 3, 2, App.Mobile ? 3 : 6));
    }

    void SpawnBit(Vector3 pos, Color c, float size, float speed, float life, PrimitiveType type)
    {
        if (bits.Count > (App.Mobile ? 40 : 140)) return;
        // reuse pooled chunks: creating + destroying GameObjects per debris piece was the main hitch on big smashes
        Transform tr;
        if (!bitPools.TryGetValue(type, out var pool)) bitPools[type] = pool = new Stack<Transform>();
        if (pool.Count > 0 && pool.Peek() != null) { tr = pool.Pop(); tr.gameObject.SetActive(true); tr.position = pos; tr.localScale = Vector3.one * size; tr.rotation = Quaternion.identity; }
        else
        {
            if (pool.Count > 0) pool.Clear();
            tr = Art.Prim(type, bitRoot, pos, Vector3.one * size, Art.Mat(c, 0.4f));
            DuckMeshArt.SwapDebris(tr, type);
            var rr = tr.GetComponent<Renderer>(); rr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rr.receiveShadows = false;
        }
        tr.GetComponent<Renderer>().sharedMaterial = Art.Mat(c, 0.4f);
        var dir = UnityEngine.Random.insideUnitCircle.normalized;
        bits.Add(new Bit { type = type, t = tr, v = new Vector3(dir.x, UnityEngine.Random.Range(0.6f, 1.6f), dir.y) * speed * UnityEngine.Random.Range(0.4f, 1f), spin = UnityEngine.Random.insideUnitSphere * 720, scale0 = tr.localScale, life = life, max = life, grav = true });
    }

    void AddRing(Vector2 p, float radius, Color c)
    {
        // pooled additive particle instead of a new cylinder + material per ring (chain explosions spawned dozens on phones)
        FxKit.Shockwave(W(p, 0.06f), radius * 2 * K * 1.15f, c, 0.35f);
    }

    void UpdateFx(float dt)
    {
        for (int i = bits.Count - 1; i >= 0; i--)
        {
            var b = bits[i]; b.life -= dt;
            if (b.life <= 0) { if (b.t) { b.t.gameObject.SetActive(false); bitPools[b.type].Push(b.t); } bits.RemoveAt(i); continue; }
            b.v.y -= 14 * dt; b.t.position += b.v * dt;
            if (b.t.position.y < 0) { b.t.position = new Vector3(b.t.position.x, 0, b.t.position.z); b.v *= 0.5f; b.v.y = Mathf.Abs(b.v.y) * 0.3f; }
            b.t.Rotate(b.spin * dt); b.t.localScale = b.scale0 * Mathf.Clamp01(b.life / b.max * 1.5f);
        }
        for (int i = rings.Count - 1; i >= 0; i--)
        {
            var r = rings[i]; r.life -= dt; float f = 1 - r.life / r.max;
            if (r.life <= 0) { Destroy(r.t.gameObject); if (r.m) Destroy(r.m); rings.RemoveAt(i); continue; }
            if (r.r0 >= 0) { float s = Mathf.Lerp(r.r0, r.r1, Mathf.Sqrt(f)); r.t.localScale = new Vector3(s, 0.05f + (1 - f) * 0.3f, s); }
            var c = r.c; c.a *= 1 - f; Art.SetGlow(r.m, c);
        }
        for (int i = zaps.Count - 1; i >= 0; i--)
        {
            var z = zaps[i]; z.life -= dt;
            if (z.life <= 0) { Destroy(z.lr.gameObject); zaps.RemoveAt(i); continue; }
            for (int k = 0; k < 7; k++)
            {
                var q = Vector2.Lerp(z.a, z.b, k / 6f) + (k > 0 && k < 6 ? UnityEngine.Random.insideUnitCircle * 14 : Vector2.zero);
                z.lr.SetPosition(k, W(q, 0.5f));
            }
        }
        // floating texts
        for (int i = pops.Count - 1; i >= 0; i--)
        {
            var p = pops[i]; p.life -= dt;
            if (p.life <= 0) { RecyclePop(p.t); pops.RemoveAt(i); continue; }
            float age = p.max - p.life;
            p.rise += dt * (age < 0.18f ? 25f : 95f);
            var sp = cam.WorldToScreenPoint(p.world);
            RectTransformUtility.ScreenPointToLocalPointInRectangle(hud, sp, null, out var lp);
            var rt = p.t.rectTransform; rt.anchoredPosition = lp + new Vector2(0, p.rise);
            rt.localScale = Vector3.one * BackOut(age / 0.22f);
            rt.localEulerAngles = new Vector3(0, 0, (1f - Mathf.Clamp01(age / 0.3f)) * ((p.t.GetInstanceID() & 1) == 0 ? 8f : -8f));
            var c = p.t.color; c.a = Mathf.Clamp01(p.life / p.max * 2.5f); p.t.color = c;
        }
        // big center text
        if (bigLife > 0)
        {
            bigLife -= dt;
            float s = BackOut((1.4f - bigLife) / 0.28f) * (1f + Mathf.Sin(Mathf.Clamp01((1.4f - bigLife) / 0.28f) * Mathf.PI) * 0.12f);
            bigTxt.rectTransform.localScale = Vector3.one * s;
            var c = bigTxt.color; c.a = Mathf.Clamp01(bigLife * 2.5f); bigTxt.color = c;
        }
    }

    static readonly HashSet<string> NoiseWords = new HashSet<string> { "RẮC!", "XOẢNG!", "BÙM!", "ĐỔ!", "NẢY!", "Quạc!", "+xu", "XÌ XÈO!", "BỐP!", "ẦM!", "TRƯỢT!", "Trượt!", "RƠI XUỐNG!", "CHUI CỐNG!", "Mất chuỗi…" };
    void PopText(string s, Vector2 simPos, Color c, int size)
    {
        if (NoiseWords.Contains(s) || (s.Length > 1 && (s[0] == '+' || s[0] == '-') && char.IsDigit(s[1]) && s.IndexOf(' ') < 0) || s.StartsWith("Chuỗi ") || s.StartsWith("BI-A")) return;   // calm: no onomatopoeia / score spam
        size = Mathf.RoundToInt(size * 0.82f);
        // too many floating labels at once is unreadable and each one is an outlined UI mesh: drop the oldest
        if (pops.Count >= 3) { RecyclePop(pops[0].t); pops.RemoveAt(0); }
        var wp = W(simPos, 0.6f);
        foreach (var o in pops)
            if (o.t && o.t.text == s && o.max - o.life < 0.6f && (o.world - wp).sqrMagnitude < 9f)
            { o.life = o.max - 0.02f; o.world = Vector3.Lerp(o.world, wp, 0.5f); return; }
        Text tx = null;
        while (popPool.Count > 0 && tx == null) tx = popPool.Pop();   // reuse a label: no new UI objects (and no GC hitch) on every smash
        if (tx != null) { tx.gameObject.SetActive(true); tx.text = s; tx.fontSize = size; tx.color = c; tx.rectTransform.SetAsLastSibling(); }
        else tx = UIKit.Outlined(UIKit.Label(dynLayer, s, size, c), new Color(0.23f, 0.18f, 0.42f), 4);
        var rt = tx.rectTransform; rt.anchorMin = rt.anchorMax = new Vector2(0.5f, 0.5f); rt.sizeDelta = new Vector2(600, 120); rt.localScale = Vector3.zero;
        pops.Add(new Pop { t = tx, world = W(simPos, 0.6f), life = 0.9f, max = 0.9f });
        if (pops.Count > 30) { RecyclePop(pops[0].t); pops.RemoveAt(0); }
    }
    // one big shot can pass two milestones (16 then 25) within a few frames: the second replaces the first instead of stacking on it
    void TierPop(string s, Color c)
    {
        foreach (var o in pops)
            if (o.t && o.t.text.StartsWith("ĐỦ ") && o.life > 0.15f)
            {
                o.t.text = s; o.t.color = c; o.t.rectTransform.SetAsLastSibling();
                o.life = o.max; o.rise = 0; o.t.rectTransform.localScale = Vector3.zero;
                return;
            }
        PopText(s, new Vector2(270, 265), c, 58);
    }
    // several line clears in one shot: ONE label that counts up (SẠCH! → SẠCH x2! → x3…) instead of a stack of popups
    void ClearPop(Vector2 simPos, Color c, int size)
    {
        string s = shotClears >= 2 ? "SẠCH x" + shotClears + "!" : "SẠCH!";
        foreach (var o in pops)
            if (o.t && o.t.text.StartsWith("SẠCH") && o.life > 0.15f)
            {
                o.t.text = s; o.t.fontSize = Mathf.RoundToInt(size * 0.82f); o.t.color = c; o.t.rectTransform.SetAsLastSibling();
                o.life = o.max; o.rise = 0; o.t.rectTransform.localScale = Vector3.zero;   // re-pop so the new count reads as a beat
                o.world = Vector3.Lerp(o.world, W(simPos, 0.6f), 0.35f);
                return;
            }
        PopText(s, simPos, c, size);
    }
    readonly Stack<Text> popPool = new Stack<Text>();
    readonly Stack<RectTransform> coinPool = new Stack<RectTransform>();
    void RecycleCoin(RectTransform rt) { if (rt == null) return; rt.gameObject.SetActive(false); if (coinPool.Count < 30) coinPool.Push(rt); else Destroy(rt.gameObject); }
    void RecyclePop(Text t) { if (t == null) return; t.gameObject.SetActive(false); if (popPool.Count < 24) popPool.Push(t); else Destroy(t.gameObject); }

    static readonly HashSet<string> BigNoise = new HashSet<string> { "PHÁ TAN!", "SIÊU PHÁ!", "THẢM HOẠ VỊT!", "RẦM!", "PHÓNG!", "ĐỔ KỆ!", "CẦU VỒNG!" };
    void BigText(string s, Color c)
    {
        if (BigNoise.Contains(s) || s.StartsWith("NỔ ") || s.StartsWith("SIÊU NỔ")) return;   // calm: big banners only for things that change the plan
        bigTxt.text = s; bigTxt.color = c; bigLife = 1.2f;
    }

    // =====================================================================
    // CAMERA
    // =====================================================================
    void FitCamera(bool force)
    {
        float cs = App.Canvas != null ? App.Canvas.scaleFactor : 1f;
        if (!force && Screen.width == lastW && Screen.height == lastH && Mathf.Approximately(cs, lastCanvasScale) && SafeArea.Version == lastSafeVer) return;
        lastW = Screen.width; lastH = Screen.height; lastCanvasScale = cs; lastSafeVer = SafeArea.Version;
        cam.fieldOfView = 34;
        // tall phones are width-limited: tip the camera more top-down so the tub stands taller and fills the screen
        float tallT = Mathf.Clamp01((1080f * Screen.height / Mathf.Max(1, Screen.width) - 1920f) / 420f);
        var rot = Quaternion.Euler(Mathf.Lerp(74f, 80f, tallT), 0, 0); cam.transform.rotation = rot;   // 2026-12-08 feedback "tilt too skewed": near top-down like the reference (was 55-66)
        var focus = new Vector3(0, 0, -0.25f);
        float refH = 1080f * Screen.height / Mathf.Max(1, Screen.width);   // canvas height in reference units (fit-width scaler)
        float botFrac = 224f / refH, topFrac = 1f - 256f / refH;          // fallback before the HUD exists
        if (topBarRt != null && boosterBarRt != null && Screen.height > 0)
        {   // measured: the rug sits above the hint pill / boosters, the tub below the top bar / FRENZY bar
            Canvas.ForceUpdateCanvases();
            var cr = new Vector3[4]; float bot = 0, topY = Screen.height;
            foreach (var r in new[] { boosterBarRt, hintPanel }) if (r) { r.GetWorldCorners(cr); bot = Mathf.Max(bot, cr[1].y); }
            foreach (var r in new[] { topBarRt, feverBar }) if (r && r.gameObject.activeSelf) { r.GetWorldCorners(cr); topY = Mathf.Min(topY, cr[0].y); }
            float pad = Screen.height * 0.008f;
            if (topY - bot > Screen.height * 0.3f) { botFrac = (bot + pad) / Screen.height; topFrac = (topY - pad) / Screen.height; }
        }
        float w = TW * K / 2 - 0.1f, h = TH * K / 2 + 0.05f;              // rims may crop a touch at the sides: bigger toys
        float zb = float.IsNaN(rugZ) ? -h : rugZ - 0.75f;
        Vector3[] corners = { new Vector3(-w, 0.5f, h), new Vector3(w, 0.5f, h), new Vector3(-w * 0.85f, 0, zb), new Vector3(w * 0.85f, 0, zb) };
        for (int pass = 0; pass < 4; pass++)
        {
            float dist = 12;
            for (; dist < 80; dist += 0.25f)
            {
                cam.transform.position = focus - rot * Vector3.forward * dist;
                bool ok = true;
                foreach (var c in corners)
                {
                    var v = cam.WorldToViewportPoint(c);
                    if (v.x < 0.02f || v.x > 0.98f || v.y < botFrac || v.y > topFrac) { ok = false; break; }
                }
                if (ok) break;
            }
            // centre the tub in the space between the HUD and the tray, then fit again (zooms in when the gap was lopsided)
            float vTop = cam.WorldToViewportPoint(corners[0]).y, vBot = cam.WorldToViewportPoint(corners[2]).y;
            float off = (vTop + vBot) * 0.5f - (topFrac + botFrac) * 0.5f;
            if (Mathf.Abs(off) < 0.004f) break;
            float worldH = 2f * dist * Mathf.Tan(cam.fieldOfView * 0.5f * Mathf.Deg2Rad) / Mathf.Sin(rot.eulerAngles.x * Mathf.Deg2Rad);
            focus.z += off * worldH;
        }
        camBase = cam.transform.position;
        QualitySettings.shadowDistance = (camBase - focus).magnitude + 14f;   // just enough to cover the whole tub
    }

    // =====================================================================
    // HUD
    // =====================================================================
    // clean theme: one basic blue for chrome, yellow for actions, dark navy ink (was a busy purple/lilac mix)
    static readonly Color Purple = new Color(0.27f, 0.56f, 0.93f), PurpleDark = new Color(0.2f, 0.42f, 0.78f), Ink = new Color(0.15f, 0.2f, 0.32f), Yellow = new Color(1f, 0.8f, 0.2f);

    // light rim around navy tiles: on the dark night floor they would otherwise sink into the background
    static void RimLight(Graphic g)
    {
        if (g == null) return;
        var o = g.gameObject.AddComponent<Outline>(); o.effectColor = new Color(0.62f, 0.8f, 1f, 0.95f); o.effectDistance = new Vector2(4, -4);
        var o2 = g.gameObject.AddComponent<Outline>(); o2.effectColor = new Color(0.62f, 0.8f, 1f, 0.95f); o2.effectDistance = new Vector2(-4, 4);
    }

    // 2026-12-08 feedback "too much UI/UX - keep the core": FRENZY meter off, progress is just a % pill
    static readonly bool FRENZY_ON = true;   // 2026-12-09: back, but tamer - 40 pieces to fill (110 never filled - levels have 30-60 pieces), 2 extra ducks (was 4), the lead duck pierces for 1 (was 2), extras bounce normally
    void BuildHud(Transform canvas)
    {
        hud = UIKit.Stretch(UIKit.Rect("GameHUD", canvas));
        // soft purple vignette: frames the tub and pulls the eye to the middle
        var vig = UIKit.Stretch(UIKit.Rect("Vignette", hud)).gameObject.AddComponent<RawImage>();
        vig.texture = VignetteTex(); vig.raycastTarget = false; vig.color = new Color(0.35f, 0.2f, 0.45f, 0.55f);
        vig.gameObject.SetActive(false);   // calm: no tinted vignette   // full-screen alpha overlay = pure overdraw on phones
        flashImg = UIKit.Stretch(UIKit.Rect("Flash", hud)).gameObject.AddComponent<Image>();
        flashImg.color = new Color(1f, 0.97f, 0.9f, 0); flashImg.raycastTarget = false; flashImg.canvasRenderer.cullTransparentMesh = true;
        // top bar
        // slim top bar: the board gets the screen (players said "UI huge, game tiny")
        var top = UIKit.Rect("TopBar", hud); UIKit.Place(top, 0.5f, 1, 0, -96, 1060, 172); topBarRt = top;
        var topIn = UIKit.Rect("Inner", top); UIKit.Stretch(topIn);
        // moves: purple kit tile with a gold rim (the "how many ducks left" number is the most important thing)
        var mb = UIKit.SkinPanel(topIn, "booster", "Moves", 1.8f).rectTransform; UIKit.Place(mb, 0, 0.5f, 90, 0, 150, 136);
        RimLight(mb.GetComponent<Image>());
        movesTxt = UIKit.Outlined(UIKit.Label(mb, "10", 66, Color.white), new Color(0.2f, 0.05f, 0.4f, 0.45f), 2); movesTxt.rectTransform.offsetMin = new Vector2(0, 30);
        var ml = UIKit.Label(mb, "VỊT", 30, new Color(1f, 0.88f, 0.4f)); ml.rectTransform.offsetMax = new Vector2(0, -86);
        // level name on a plate whose art follows the tier (blue / red cat plate / purple cat plate)
        levelPlate = UIKit.SkinPanel(topIn, "bar_blue", "LevelPlate", 0.8f); UIKit.Place(levelPlate.rectTransform, 0, 0.5f, 283, 38, 216, 66);
        levelTxt = UIKit.Outlined(UIKit.Label(levelPlate.transform, "", 30, Color.white), new Color(0.08f, 0.1f, 0.3f, 0.85f), 3); levelTxt.rectTransform.offsetMin = new Vector2(0, 4);
        CheatMenu.HookTaps(levelPlate);   // 5 taps: demo menu
        // goal bar: kit track + green fill, the count sits on the bar
        var ob = UIKit.SkinPanel(topIn, "bar_track", "ObjBar", 0.9f).rectTransform; UIKit.Place(ob, 0, 0.5f, 283, -42, 216, 62); RimLight(ob.GetComponent<Image>());   // long progress bar: how much of the tub is cleared
        var obIn = UIKit.TrackInner(ob, 0.9f);
        var ofi = UIKit.Panel(obIn, Color.white, "Fill"); UIKit.SetCapsule(ofi, "green", 62f - 26f / 0.9f, 0.9f); objFill = ofi.rectTransform;
        objFill.anchorMin = Vector2.zero; objFill.anchorMax = new Vector2(0, 1); objFill.offsetMin = objFill.offsetMax = Vector2.zero; objFill.pivot = new Vector2(0, 0.5f);
        goalsTxt = UIKit.Outlined(UIKit.Label(ob, "", 36, Color.white), new Color(0.1f, 0.12f, 0.3f, 0.9f), 2);
        goalsTxt.horizontalOverflow = HorizontalWrapMode.Overflow; goalsTxt.verticalOverflow = VerticalWrapMode.Overflow; goalsTxt.rectTransform.offsetMin = new Vector2(0, 5); goalsTxt.rectTransform.offsetMax = new Vector2(0, 5);   // glyphs sat low on the bar
        // stars matter: big, with a caption saying how many shots are left for them
        var sp = UIKit.Rect("StarPreview", topIn); UIKit.Place(sp, 0, 0.5f, 560, 34, 290, 90); starPreviewRoot = sp;   // stars front and centre
        starPreview = UIKit.StarRow(sp, 3, 86, 6);
        starCapBg = UIKit.SkinPanel(topIn, "pill_cream", "StarCapBg", 1.6f); starCapBg.raycastTarget = false; UIKit.Place(starCapBg.rectTransform, 0, 0.5f, 828, 38, 236, 50);   // same cream pill as the hint
        starCap = UIKit.Label(topIn, "", 28, Ink); starCap.fontStyle = FontStyle.Bold; starCap.horizontalOverflow = HorizontalWrapMode.Overflow; UIKit.Place(starCap.rectTransform, 0, 0.5f, 828, 39, 236, 44);
        aimCount = UIKit.Outlined(UIKit.Label(hud, "", 64, Color.white), Ink, 4); aimCount.verticalOverflow = VerticalWrapMode.Overflow; aimCount.horizontalOverflow = HorizontalWrapMode.Overflow; aimCount.lineSpacing = 0.85f;
        aimCount.rectTransform.anchorMin = aimCount.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); aimCount.rectTransform.sizeDelta = new Vector2(300, 100);
        aimCount.gameObject.SetActive(false);
        scoreTxt = UIKit.Label(topIn, "", 30, Yellow, TextAnchor.MiddleRight); UIKit.Place(scoreTxt.rectTransform, 1, 0.5f, -230, -20, 240, 44); scoreTxt.enabled = false;
        // pause = the kit's gear
        var gear = UIKit.Btn(topIn, "", Color.white, Ink, 36, () => App.OpenSettings(true), "Settings");
        UIKit.Place((RectTransform)gear.transform, 1, 0.5f, -62, 6, 112, 120);
        if (UIKit.Skin("gear") != null) { var gi = gear.GetComponent<Image>(); gi.sprite = UIKit.Skin("gear"); gi.type = Image.Type.Simple; gi.color = Color.white; gi.preserveAspect = true; }
        // fever bar
        // FRENZY meter: how much is banked, what a full bar gives, and what this shot will add
        // FRENZY meter: labelled, with an icon and the count; tap = how it works
        var fbg = UIKit.SkinPanel(hud, "bar_track", "FrenzyRow", 1.3f); feverBar = fbg.rectTransform; fbg.raycastTarget = false; RimLight(fbg);
        UIKit.Place(feverBar, 0.5f, 1, 27, -222, 676, 50);   // same width and centre as the progress bar above it (starts clear of the moves tile)
        var ftrack = UIKit.TrackInner(feverBar, 1.3f); ftrack.name = "Track";
        feverGhost = UIKit.Panel(ftrack, new Color(1f, 1f, 1f, 0.35f), "Ghost").rectTransform;
        var ff = UIKit.Panel(ftrack, new Color(1f, 0.42f, 0.68f), "Fill"); feverFill = ff.rectTransform;
        UIKit.SetCapsule(ff, "white", 50f - 26f / 1.3f, 1.3f); ff.color = new Color(1f, 0.42f, 0.68f);
        foreach (var r in new[] { feverGhost, feverFill }) { r.anchorMin = Vector2.zero; r.anchorMax = new Vector2(0, 1); r.offsetMin = r.offsetMax = Vector2.zero; r.pivot = new Vector2(0, 0.5f); }
        var fIcon = UIKit.Dot(feverBar, new Color(1f, 0.42f, 0.68f), "FrenzyIcon"); UIKit.Place(fIcon.rectTransform, 0, 0.5f, -10, 0, 64, 64); fIcon.raycastTarget = false;
        var fo = fIcon.gameObject.AddComponent<Outline>(); fo.effectColor = Color.white; fo.effectDistance = new Vector2(3, -3);
        var fDuck = UIKit.Rect("Duck", fIcon.transform).gameObject.AddComponent<RawImage>(); fDuck.raycastTarget = false; UIKit.Place(fDuck.rectTransform, 0.5f, 0.5f, 0, 2, 44, 44); fDuck.texture = DuckIcon("normal");
        
        feverTxt = UIKit.Outlined(UIKit.Label(feverBar, "FRENZY 0/70", 32, Color.white), new Color(0.3f, 0.05f, 0.2f, 0.55f), 2); feverTxt.rectTransform.offsetMin = new Vector2(24, 0);
        var fl = UIKit.Label(feverBar, "", 1, Color.clear); fl.gameObject.SetActive(false);
        feverHint = UIKit.Label(feverBar, "", 1, Color.clear); feverHint.enabled = false;
        comboRow = null;   // no persistent combo explainer: each special duck is introduced on its unlock level
        feverPop = UIKit.Outlined(UIKit.Label(hud, "", 40, new Color(1f, 0.55f, 0.8f)), Color.white, 3); UIKit.Place(feverPop.rectTransform, 0.5f, 1, 300, -268, 400, 60);
        feverPop.raycastTarget = false; feverPop.gameObject.SetActive(false);
        streakTxt = UIKit.Outlined(UIKit.Label(hud, "", 26, new Color(1f, 0.85f, 0.4f), TextAnchor.MiddleRight), new Color(0.25f, 0.2f, 0.45f), 2); UIKit.Place(streakTxt.rectTransform, 1, 1, -170, -210, 300, 36); streakTxt.enabled = false;
        // boss bar
        bossBar = UIKit.Panel(hud, new Color(0.23f, 0.18f, 0.42f, 0.7f), "BossBar").rectTransform; UIKit.Place(bossBar, 0.5f, 1, 0, -360, 700, 40);
        var bf = UIKit.Panel(bossBar, new Color(1f, 0.35f, 0.2f), "Fill"); bossFill = bf.rectTransform;
        bossFill.anchorMin = Vector2.zero; bossFill.anchorMax = Vector2.one; bossFill.offsetMin = new Vector2(4, 4); bossFill.offsetMax = new Vector2(-4, -4);
        bossTxt = UIKit.Label(bossBar, "BOSS", 26, Color.white);
        BuildComboBar();
        BuildComboGuide();
        // combo + big text
        comboTxt = UIKit.Outlined(UIKit.Label(hud, "", 64, Yellow), Ink, 4); UIKit.Place(comboTxt.rectTransform, 0.5f, 0, 0, 610, 1000, 220); comboTxt.lineSpacing = 0.85f; comboTxt.verticalOverflow = VerticalWrapMode.Overflow;
        bigTxt = UIKit.Outlined(UIKit.Label(hud, "", 84, Color.white), Ink, 5); UIKit.Place(bigTxt.rectTransform, 0.5f, 0.5f, 0, 120, 1000, 200);
        bigTxt.color = new Color(1, 1, 1, 0);
        // hint
        hintPanel = UIKit.SkinPanel(hud, "pill_cream", "Hint", 1.6f).rectTransform; UIKit.Place(hintPanel, 0.5f, 0, 0, 212, 940, 62);
        { var hi = hintPanel.GetComponent<Image>(); hi.color = new Color(0.2f, 0.27f, 0.5f); RimLight(hi); }   // navy pill on the night floor (the cream one glared)
        hintTxt = UIKit.Label(hintPanel, "", 32, new Color(1f, 0.93f, 0.62f)); hintTxt.fontStyle = FontStyle.Bold; hintTxt.horizontalOverflow = HorizontalWrapMode.Wrap;
        BuildTray();
        // booster bar
        var bar = UIKit.Rect("Boosters", hud); UIKit.Place(bar, 0.5f, 0, 0, 80, 1060, 136); boosterBarRt = bar;
        var mapBtn = UIKit.Btn(bar, "BẢN\nĐỒ", Purple, Color.white, 32, App.ShowMap, "Map");
        UIKit.Place((RectTransform)mapBtn.transform, 0, 0.5f, 100, 4, 150, 128); UIKit.BtnText(mapBtn).lineSpacing = 0.85f;
        RimLight(mapBtn.GetComponent<Image>());
        var mapIcon = Resources.Load<Texture2D>("Art/icon_map");
        if (mapIcon != null)
        {   // icon + name along the bottom, the same layout as the booster tiles beside it
            var mapLbl = UIKit.BtnText(mapBtn); mapLbl.text = "Bản đồ"; mapLbl.fontSize = 28; mapLbl.alignment = TextAnchor.LowerCenter;
            mapLbl.rectTransform.offsetMin = new Vector2(0, 10); mapLbl.rectTransform.offsetMax = new Vector2(0, -88);
            var mi = UIKit.Rect("Icon", mapBtn.transform).gameObject.AddComponent<RawImage>(); mi.texture = mapIcon; mi.raycastTarget = false;
            UIKit.Place(mi.rectTransform, 0.5f, 0.5f, 0, 16, 84, 84);
        }
        undoBtn = UIKit.Btn(bar, "Bắn lại", new Color(1f, 0.55f, 0.25f), Color.white, 32, UndoShot, "Undo");
        UIKit.Place((RectTransform)undoBtn.transform, 0, 0.5f, 960, 4, 150, 128); RimLight(undoBtn.GetComponent<Image>());
        undoTxt = UIKit.BtnText(undoBtn); undoTxt.lineSpacing = 0.85f; undoCg = undoBtn.gameObject.AddComponent<CanvasGroup>();
        string[] keys = { "hammer", "bomb", "moves" };
        for (int i = 0; i < 3; i++)
        {
            string k = keys[i];
            // round dish per booster (Catdom-style layout, our own art): the icon pops out over the rim, a red count
            // ball sits on the shoulder, and when the stock is gone a green coin-price pill replaces the name
            var b = UIKit.Btn(bar, "", Color.white, Color.white, 24, () => UseBooster(k), "Boost_" + k);
            UIKit.Place((RectTransform)b.transform, 0, 0.5f, 350 + i * 190, 10, 150, 150);
            var bimg = b.GetComponent<Image>(); bimg.color = Color.white; bimg.type = Image.Type.Simple;
            var glow = UIKit.Rect("Glow", b.transform).gameObject.AddComponent<Image>(); glow.sprite = UIKit.Skin("glow_soft"); glow.raycastTarget = false;
            UIKit.Place(glow.rectTransform, 0.5f, 0.5f, 0, 4, 250, 250); glow.transform.SetAsFirstSibling(); glow.enabled = false;
            var disc = UIKit.Rect("Disc", b.transform).gameObject.AddComponent<Image>(); disc.raycastTarget = false;
            UIKit.Stretch(disc.rectTransform); disc.sprite = UIKit.Skin("boost_disc");
            if (disc.sprite != null) bimg.color = new Color(1, 1, 1, 0);   // the button keeps a clear hit area; the dish draws the plate
            else if (UIKit.Skin("booster") != null) { bimg.sprite = UIKit.Skin("booster"); bimg.type = Image.Type.Sliced; bimg.color = Color.white; bimg.pixelsPerUnitMultiplier = 1.8f; }
            var bIcon = UIKit.Rect("Icon", b.transform).gameObject.AddComponent<RawImage>(); bIcon.raycastTarget = false;
            UIKit.Place(bIcon.rectTransform, 0.5f, 0.5f, 0, 16, 120, 120); bIcon.texture = BoosterIcon(k);
            var iconSh = bIcon.gameObject.AddComponent<Shadow>(); iconSh.effectColor = new Color(0.2f, 0.08f, 0.15f, 0.35f); iconSh.effectDistance = new Vector2(0, -5);
            var lbl = UIKit.BtnText(b); lbl.transform.SetAsLastSibling(); lbl.fontSize = 26; lbl.color = Color.white; lbl.alignment = TextAnchor.MiddleCenter;
            UIKit.Place(lbl.rectTransform, 0.5f, 0, 0, 4, 190, 40); UIKit.Outlined(lbl, new Color(0.3f, 0.13f, 0.08f), 3);
            var price = UIKit.Rect("Price", b.transform).gameObject.AddComponent<Image>(); price.raycastTarget = false;
            price.sprite = UIKit.Skin("boost_price"); price.type = Image.Type.Sliced; UIKit.Place(price.rectTransform, 0.5f, 0, 0, 2, 132, 50);
            var coin = UIKit.Rect("Coin", price.transform).gameObject.AddComponent<Image>(); coin.sprite = UIKit.Skin("coin"); coin.preserveAspect = true; coin.raycastTarget = false;
            UIKit.Place(coin.rectTransform, 0, 0.5f, 26, 1, 40, 40);
            var ptxt = UIKit.Outlined(UIKit.Label(price.transform, "", 28, Color.white), new Color(0.06f, 0.28f, 0.08f), 2);
            UIKit.Place(ptxt.rectTransform, 0.5f, 0.5f, 16, 1, 90, 44);
            var badge = UIKit.Dot(b.transform, Color.white, "Badge"); UIKit.Place(badge.rectTransform, 1, 1, -12, -14, 54, 54); badge.raycastTarget = false;
            badge.sprite = UIKit.Skin("boost_count") ?? UIKit.Skin("badge_yellow"); if (badge.sprite == null) badge.color = Yellow;
            var bt = UIKit.Outlined(UIKit.Label(badge.transform, "", 28, Color.white), new Color(0.35f, 0.05f, 0.1f), 2); boostBadge[k] = bt; boostBadgeImg[k] = badge;
            boostTxt[k] = lbl; boostImg[k] = bimg; boostDisc[k] = disc; boostGlow[k] = glow; boostPrice[k] = price; boostPriceTxt[k] = ptxt; boostIcon[k] = bIcon;
        }
        // armed tip: a cream bubble over the bar with a tail pointing down at the chosen booster
        boostTip = UIKit.Rect("BoostTip", bar); UIKit.Place(boostTip, 0, 0.5f, 540, 146, 720, 70);
        var tipBg = boostTip.gameObject.AddComponent<Image>(); tipBg.sprite = UIKit.Skin("tip_pill"); tipBg.type = Image.Type.Sliced; tipBg.raycastTarget = false;
        if (tipBg.sprite == null) tipBg.color = new Color(1f, 0.96f, 0.88f);
        boostTipArrow = UIKit.Rect("Tail", boostTip); var ta = boostTipArrow.gameObject.AddComponent<Image>(); ta.sprite = UIKit.Skin("tip_arrow"); ta.raycastTarget = false;
        UIKit.Place(boostTipArrow, 0.5f, 0, 0, -12, 46, 30);
        boostTipTxt = UIKit.Label(boostTip, "", 28, new Color(0.2f, 0.24f, 0.45f)); boostTipTxt.fontStyle = FontStyle.Bold;
        UIKit.Stretch(boostTipTxt.rectTransform);
        boostTip.gameObject.SetActive(false);
        BuildBoosterShop();
        // result popup: coloured ribbon header, stars / sad duck, one stat row, a big primary button and
        // a row of two secondary buttons (retry + map) so the map is always one tap away
        popupRoot = UIKit.Stretch(UIKit.Rect("Popup", hud));
        var dim = popupRoot.gameObject.AddComponent<Image>(); dim.color = UIKit.DimColor;
        var card = UIKit.SkinPanel(popupRoot, "panel", "Card").rectTransform; UIKit.Place(card, 0.5f, 0.5f, 0, -20, 900, 1050);   // snug: no dead band between the stat row and the buttons
        var csh = card.gameObject.AddComponent<Shadow>(); csh.effectColor = new Color(0.05f, 0.1f, 0.2f, 0.35f); csh.effectDistance = new Vector2(0, -16);
        popHeader = UIKit.SkinPanel(card, "ribbon_orange", "Header"); UIKit.Place(popHeader.rectTransform, 0.5f, 1, 0, -40, 1040, 250);
        var hdrLow = UIKit.Panel(popHeader.transform, new Color(0, 0, 0, 0f), "HeaderLip"); var hl2 = hdrLow.rectTransform; hl2.anchorMin = new Vector2(0, 0); hl2.anchorMax = new Vector2(1, 0); hl2.sizeDelta = new Vector2(0, 14); hl2.anchoredPosition = new Vector2(0, 7);
        popLevel = UIKit.Label(card, "", 36, new Color(0.35f, 0.38f, 0.55f)); popLevel.fontStyle = FontStyle.Bold; UIKit.Place(popLevel.rectTransform, 0.5f, 1, 0, -205, 860, 44);
        popTitle = UIKit.Outlined(UIKit.Label(popHeader.transform, "", 68, Color.white), new Color(0.45f, 0.16f, 0.04f, 0.8f), 3); UIKit.Place(popTitle.rectTransform, 0.5f, 1, 0, -105, 860, 100);
        popStars = UIKit.Label(card, "", 130, Yellow); UIKit.Place(popStars.rectTransform, 0.5f, 1, 0, -345, 860, 170);
        sunburst = UIKit.Rect("Sunburst", popStars.transform).gameObject.AddComponent<RawImage>(); sunburst.raycastTarget = false;
        sunburst.texture = SunburstTex(); sunburst.color = new Color(1f, 0.85f, 0.3f, 0.22f);   // a faint warm glow behind the stars
        UIKit.Place(sunburst.rectTransform, 0.5f, 0.5f, 0, 0, 520, 520);
        var starTray = UIKit.Panel(popStars.transform, new Color(1f, 1f, 1f, 0.55f), "StarTray"); UIKit.Place(starTray.rectTransform, 0.5f, 0.5f, 0, -6, 560, 150); starTray.raycastTarget = false;
        popStarImgs = UIKit.StarRow(popStars.transform, 3, 140, 26);
        popSad = UIKit.Rect("SadDuck", card).gameObject.AddComponent<RawImage>(); popSad.raycastTarget = false; UIKit.Place(popSad.rectTransform, 0.5f, 1, 0, -345, 170, 170);
        popTear = UIKit.Rect("Tear", popSad.transform).gameObject.AddComponent<RawImage>(); popTear.raycastTarget = false; popTear.texture = TearTex();
        UIKit.Place(popTear.rectTransform, 0.5f, 0.5f, 26, 30, 20, 30);
        popBody = UIKit.Label(card, "", 40, Ink); UIKit.Place(popBody.rectTransform, 0.5f, 1, 0, -500, 820, 110);
        popBody.horizontalOverflow = HorizontalWrapMode.Wrap; popBody.lineSpacing = 1.05f;
        // stat row: coins earned (win) or how much is broken (lose)
        popStat = UIKit.Panel(card, new Color(1f, 0.96f, 0.82f), "Stat").rectTransform; UIKit.Place(popStat, 0.5f, 1, 0, -620, 520, 92);
        var coinDot = UIKit.Dot(popStat, Color.white, "Coin"); UIKit.Place(coinDot.rectTransform, 0, 0.5f, 62, 0, 70, 70);
        if (UIKit.Skin("coin") != null) coinDot.sprite = UIKit.Skin("coin"); else coinDot.color = Yellow;
        popReward = UIKit.Label(popStat, "", 50, new Color(0.75f, 0.45f, 0f)); UIKit.Place(popReward.rectTransform, 0.5f, 0.5f, 26, 0, 420, 90);
        popProg = UIKit.SkinPanel(card, "bar_track", "Prog", 1.3f).rectTransform; UIKit.Place(popProg, 0.5f, 1, 0, -620, 660, 64);   // thin rim, readable text
        { var pf = UIKit.Panel(UIKit.TrackInner(popProg, 1.3f), new Color(1f, 0.55f, 0.35f), "Fill"); UIKit.SetCapsule(pf, "orange", 44f, 1.3f); popProgFill = pf.rectTransform; }
        popProgFill.anchorMin = Vector2.zero; popProgFill.anchorMax = new Vector2(0.5f, 1); popProgFill.offsetMin = popProgFill.offsetMax = Vector2.zero;
        popProgTxt = UIKit.Outlined(UIKit.Label(popProg, "", 32, Color.white), new Color(0.1f, 0.12f, 0.3f), 2);
        var paBg = UIKit.Dot(card, new Color(0.92f, 0.94f, 0.98f), "ArtBg"); UIKit.Place(paBg.rectTransform, 0.5f, 1, 360, -250, 130, 130); paBg.raycastTarget = false;
        popArt = UIKit.Rect("Art", paBg.transform).gameObject.AddComponent<RawImage>(); UIKit.Place(popArt.rectTransform, 0.5f, 0.5f, 0, 0, 96, 96); popArt.raycastTarget = false;
        popArtBg = paBg.gameObject; popArtBg.SetActive(false);
        popA = UIKit.Btn(card, "", new Color(0.3f, 0.75f, 0.4f), Color.white, 50, OnPopA, "A"); UIKit.Place((RectTransform)popA.transform, 0.5f, 0, 0, 250, 680, 140);
        popB = UIKit.Btn(card, "", Yellow, Ink, 38, OnPopB, "B"); UIKit.Place((RectTransform)popB.transform, 0.5f, 0, -178, 95, 324, 112);
        popC = UIKit.Btn(card, "Bản đồ", Purple, Color.white, 38, () => App.ShowMap(), "C"); UIKit.Place((RectTransform)popC.transform, 0.5f, 0, 178, 95, 324, 112);
        // campaign wins get their own full-screen screen (WinScreen.cs); the card above stays for losses and sandbox clears
        winScr = new WinScreen(); winScr.Build(hud, SunburstTex());
        winScr.onNext = OnPopA; winScr.onRetry = OnPopB; winScr.onMap = () => App.ShowMap();
        loseScr = new LoseScreen(); loseScr.Build(hud, TearTex());   // and losses get the matching full-screen screen (LoseScreen.cs)
        loseScr.onContinue = OnPopA; loseScr.onRetry = OnPopB; loseScr.onMap = () => App.ShowMap();
        mechCard = new MechCard(); mechCard.Build(hud);   // "new thing!" spotlight tutorial (MechCard.cs)
        // level intro card
        introRoot = UIKit.Rect("Intro", hud); UIKit.Place(introRoot, 0.5f, 0, 0, 356, 1000, 272);
        var ic = UIKit.SkinPanel(introRoot, "board", "IntroCard", 1.8f); UIKit.Stretch(ic.rectTransform);
        var ish = ic.gameObject.AddComponent<Shadow>(); ish.effectColor = new Color(0.3f, 0.2f, 0.5f, 0.3f); ish.effectDistance = new Vector2(0, -12);
        introPlate = UIKit.SkinPanel(introRoot, "bar_blue", "IntroPlate", 0.8f); UIKit.Place(introPlate.rectTransform, 0.5f, 1, 0, -8, 520, 88);
        introTitle = UIKit.Outlined(UIKit.Label(introPlate.transform, "", 40, Color.white), new Color(0.08f, 0.1f, 0.3f, 0.9f), 3); introTitle.rectTransform.offsetMin = new Vector2(0, 4);
        introBody = UIKit.Label(introRoot, "", 42, Ink); introBody.lineSpacing = 1.05f; UIKit.Place(introBody.rectTransform, 0.5f, 0.5f, 0, -30, 920, 160);
        introIcon = UIKit.Rect("NewDuck", introRoot).gameObject.AddComponent<RawImage>(); introIcon.raycastTarget = false; UIKit.Place(introIcon.rectTransform, 0, 0.5f, 110, -30, 130, 130); introIcon.gameObject.SetActive(false);
        introRoot.gameObject.SetActive(false);
        // tutorial hand (white fingertip)
        var hand = UIKit.Dot(hud, Color.white, "Hand"); hand.raycastTarget = false; handRt = hand.rectTransform;
        var hcg = hand.gameObject.AddComponent<CanvasGroup>(); hcg.blocksRaycasts = false; hcg.interactable = false;
        handRt.anchorMin = handRt.anchorMax = new Vector2(0.5f, 0.5f); handRt.sizeDelta = new Vector2(90, 90);
        var ho = hand.gameObject.AddComponent<Outline>(); ho.effectColor = new Color(0.23f, 0.18f, 0.42f, 0.9f); ho.effectDistance = new Vector2(5, -5);
        hand.color = new Color(1f, 1f, 1f, 0.55f); handRt.sizeDelta = new Vector2(70, 70);
        // pixel pointing hand: the fingertip sits on the touch dot
        var hpx = UIKit.Rect("Finger", hand.transform).gameObject.AddComponent<RawImage>(); hpx.raycastTarget = false;
        hpx.texture = UIKit.PixelIcon(new[] {
            "....oo.......", "...owwo......", "...owwo......", "...owwo......", "...owwooo....", "...owwowwoo..",
            ".ooowwowwowo.", "owwowwwwwwwwo", "owwwwwwwwwwwo", ".owwwwwwwwwwo", ".owwwwwwwwwo.", "..owwwwwwwwo.",
            "..owwwwwwwo..", "...owwwwwwo..", "...owwwwwwo..", "...oooooooo.." },
            new Dictionary<char, Color> { { 'o', new Color(0.23f, 0.18f, 0.42f) }, { 'w', new Color(1f, 0.93f, 0.85f) } });
        hpx.rectTransform.anchorMin = hpx.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        hpx.rectTransform.sizeDelta = new Vector2(91, 112); hpx.rectTransform.anchoredPosition = new Vector2(14, -50);
        if (UIKit.Skin("hand") != null)
        {   // glove art: fingertip sits at ~(20%, 85%) of the picture -> put that point on the touch dot
            hpx.texture = UIKit.Skin("hand").texture; hpx.rectTransform.sizeDelta = new Vector2(140, 140);
            hpx.rectTransform.anchoredPosition = new Vector2(70 - 0.2f * 140, -(0.85f * 140 - 70));
        }
        var hl = UIKit.Outlined(UIKit.Label(hand.transform, "KÉO", 32, Ink), Color.white, 3); hl.name = "HandLabel"; hl.horizontalOverflow = HorizontalWrapMode.Overflow; hl.rectTransform.offsetMin = new Vector2(150, -10); hl.rectTransform.offsetMax = new Vector2(150, -10);   // beside the hand, not on the rug duck
        handRt.gameObject.SetActive(false);
        // animated UI lives in a nested canvas: moving labels no longer force a rebuild of the whole HUD
        dynLayer = UIKit.Stretch(UIKit.Rect("DynamicUI", hud));
        dynLayer.gameObject.AddComponent<Canvas>();
        foreach (var g in new Graphic[] { comboTxt, bigTxt, aimCount }) g.transform.SetParent(dynLayer, false);
        powerTxt = UIKit.Outlined(UIKit.Label(dynLayer, "", 40, Color.white), Ink, 3);
        powerTxt.rectTransform.anchorMin = powerTxt.rectTransform.anchorMax = new Vector2(0.5f, 0.5f); powerTxt.rectTransform.sizeDelta = new Vector2(300, 60);
        powerTxt.raycastTarget = false; powerTxt.gameObject.SetActive(false);
        handRt.SetParent(dynLayer, false);
        introRoot.SetAsLastSibling(); popupRoot.SetAsLastSibling();
        // level-start curtain: fades out over ~0.3 s so entering a level is a transition, not a cut
        curtain = UIKit.Stretch(UIKit.Rect("Curtain", hud)).gameObject.AddComponent<Image>();
        curtain.color = new Color(0.9f, 0.93f, 0.97f, 0); curtain.raycastTarget = false; curtain.canvasRenderer.cullTransparentMesh = true;
        curtain.transform.SetAsLastSibling();
        popupRoot.gameObject.SetActive(false);
        SafeArea.Wrap(hud);   // top bar, tray and boosters clear the notch / Dynamic Island and the home bar
    }

    static Texture2D VignetteTex()
    {
        const int S = 64; var tex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1;
                float d = Mathf.Sqrt(dx * dx * 0.9f + dy * dy * 0.75f);
                px[y * S + x] = new Color(1, 1, 1, Mathf.SmoothStep(0, 1, Mathf.Clamp01((d - 0.75f) / 0.6f)));
            }
        tex.SetPixels(px); tex.Apply(); return tex;
    }

    // pixel icons for the booster buttons (same chunky style as the album pictures)
    static readonly Dictionary<char, Color> ICON_PAL = new Dictionary<char, Color>
    {
        { 'K', new Color(0.16f, 0.12f, 0.3f) }, { 'S', new Color(0.8f, 0.84f, 0.9f) }, { 'D', new Color(0.55f, 0.6f, 0.7f) },
        { 'N', new Color(0.62f, 0.4f, 0.2f) }, { 'B', new Color(0.23f, 0.6f, 1f) }, { 'L', new Color(0.75f, 0.9f, 1f) },
        { 'G', new Color(0.3f, 0.78f, 0.3f) }, { 'W', Color.white },
    };
    static Texture2D BoosterIcon(string k)
    {
        var drawn = Resources.Load<Texture2D>("Art/boost_" + k);
        if (drawn != null) return drawn;
        string[] rows = k == "hammer" ? new[] {
            ".DDDDDDDD.", "DSSSSSSSSD", "DSSSSSSSSD", ".DDDNNDDD.", "....NN....", "....NN....", "....NN....", "....NN....", "....NN....", "...KNNK...", }
        : k == "bomb" ? new[] {
            "....KK....", "...KWWK...", "..KBBBBK..", ".KBLBBBBK.", ".KLLBBBBK.", ".KBBBBBBK.", ".KBBBBBBK.", "..KBBBBK..", "...KKKK...", }
        : new[] {
            "..KKKKKK..", ".KGGGGGGK.", "KGGGWWGGGK", "KGGGWWGGGK", "KGWWWWWWGK", "KGWWWWWWGK", "KGGGWWGGGK", "KGGGWWGGGK", ".KGGGGGGK.", "..KKKKKK..", };
        return UIKit.PixelIcon(rows, ICON_PAL);
    }

    // ===================== combo bar: how many smashes this shot, and which duck each milestone gives =====================
    RectTransform comboBar, comboFill, comboGhost; Text comboCount; readonly List<(int need, string kind, Image dot, Text label, RectTransform rt)> comboMarks = new List<(int, string, Image, Text, RectTransform)>();
    RectTransform guideRoot; Text guideBody, guideFever; readonly List<RawImage> guideIcons = new List<RawImage>(); readonly List<Text> guideNames = new List<Text>(), guideHows = new List<Text>(); readonly List<GameObject> guideLocks = new List<GameObject>(); const float COMBO_MAX = 25f; float comboShownFill = -1, comboShownGhost = -1;

    // kit plate per tier: blue bar = easy/medium, red cat plate = hard, purple cat plate = extreme, green = tutorial
    static string PlateFor(int lvl)
    {
        if (lvl < 1 || lvl > LevelLibrary.Count) return "bar_blue";
        if (lvl <= LevelLibrary.Onboarding) return "pill_green";
        int t = LevelLibrary.Tier(lvl); return t == 3 ? "pill_purple" : t == 2 ? "pill_red" : t == 1 ? "pill_blue" : "pill_green";   // rounded pills: the cat-ear plates squashed into lumps at HUD size   // same colours as the map: green easy, blue medium
    }

    void BuildComboBar()
    {
        comboBar = UIKit.Panel(hud, new Color(0.47f, 0.42f, 0.74f, 0.85f), "ComboBar").rectTransform; UIKit.Place(comboBar, 0.5f, 1, -70, -384, 820, 52);
        var track = UIKit.Rect("Track", comboBar); UIKit.Stretch(track, 96, 6, 12, 6);
        comboGhost = UIKit.Panel(track, new Color(1f, 1f, 1f, 0.35f), "Ghost").rectTransform;
        comboFill = UIKit.Panel(track, new Color(1f, 0.82f, 0.3f), "Fill").rectTransform;
        foreach (var r in new[] { comboGhost, comboFill }) { r.anchorMin = Vector2.zero; r.anchorMax = new Vector2(0, 1); r.offsetMin = r.offsetMax = Vector2.zero; r.pivot = new Vector2(0, 0.5f); }
        comboCount = UIKit.Label(comboBar, "0", 34, Color.white, TextAnchor.MiddleLeft); UIKit.Place(comboCount.rectTransform, 0, 0.5f, 52, 0, 90, 50);
        // milestone markers, smallest first
        for (int i = TIERS.Length - 1; i >= 0; i--)
        {
            var tr = TIERS[i];
            var mk = UIKit.Rect("Mark" + tr.need, track); mk.anchorMin = mk.anchorMax = new Vector2(tr.need / COMBO_MAX, 0.5f); mk.sizeDelta = new Vector2(10, 64);
            var dot = UIKit.Dot(mk, tr.col, "Dot"); dot.rectTransform.sizeDelta = new Vector2(34, 34); dot.raycastTarget = false;
            var num = UIKit.Label(dot.transform, tr.need.ToString(), 20, Color.white); num.raycastTarget = false;
            var lbl = UIKit.Outlined(UIKit.Label(mk, "", 24, Ink), Color.white, 2); lbl.rectTransform.anchoredPosition = new Vector2(0, -46); lbl.rectTransform.sizeDelta = new Vector2(200, 30); lbl.raycastTarget = false;
            comboMarks.Add((tr.need, tr.kind, dot, lbl, mk));
        }
        var help = UIKit.Btn(hud, "COMBO ?", Yellow, Ink, 28, OpenComboGuide, "ComboHelp"); comboHelp = help.gameObject;
        UIKit.Place((RectTransform)help.transform, 1, 1, -78, -164, 130, 40); UIKit.BtnText(help).fontSize = 22;
    }

    GameObject comboHelp;
    void UpdateComboBar()
    {
        bool show = false;   // minimal HUD: the milestone bar is gone (the tray shows what you earn)
        if (comboBar.gameObject.activeSelf != show) comboBar.gameObject.SetActive(show);
        // first lessons: no combo help, no FRENZY bar (one idea at a time)
        bool help = false;   // calm HUD: the combo guide lives in the level intro, not a floating button
        if (comboHelp != null && comboHelp.activeSelf != help) comboHelp.SetActive(help);
        bool fev = FRENZY_ON && (level > LevelLibrary.Onboarding || LevelLibrary.IsSandbox(level));   // 2026-12-08 "too much UI": the FRENZY meter is gone
        if (feverBar.gameObject.activeSelf != fev) feverBar.gameObject.SetActive(fev);
        if (!show) return;
        int now = moving ? shotSmash : 0, ghost = !moving && drag != null && aimVisible ? aimHits.Count : 0;
        float f = Mathf.Clamp01(now / COMBO_MAX), g = Mathf.Clamp01(ghost / COMBO_MAX);
        if (f != comboShownFill) { comboShownFill = f; comboFill.anchorMax = new Vector2(f, 1); comboCount.text = (moving ? now : ghost).ToString(); }
        if (g != comboShownGhost) { comboShownGhost = g; comboGhost.anchorMax = new Vector2(g, 1); if (!moving) comboCount.text = ghost.ToString(); }
        foreach (var m in comboMarks)
        {
            bool unlocked = LevelLibrary.Unlocked(m.kind, level), hit = now >= m.need;
            m.rt.localScale = Vector3.one * (unlocked && hit ? 1.25f + Mathf.Sin(t * 12) * 0.08f : 1f);
        }
    }

    void RefreshComboLabels()
    {
        foreach (var m in comboMarks)
        {
            var info = LevelLibrary.Specials.FirstOrDefault(x => x.kind == m.kind);
            bool unlocked = LevelLibrary.Unlocked(m.kind, level);
            string nm = info != null ? Cap(info.name).Replace("Vịt ", "") : m.kind;
            m.label.text = unlocked ? nm : "Màn " + (info != null ? info.level : 0);
            m.dot.color = unlocked ? TIERS.First(x => x.kind == m.kind).col : new Color(0.55f, 0.52f, 0.64f);
        }
    }

    void BuildComboGuide()
    {   // picture-first guide: one Frenzy row, a 2x2 grid of combo ducks (icon + name + how), short tip chips
        guideRoot = UIKit.Stretch(UIKit.Rect("ComboGuide", hud));
        var dim = guideRoot.gameObject.AddComponent<Image>(); dim.color = UIKit.DimColor;
        var card = UIKit.SkinPanel(guideRoot, "panel", "Card").rectTransform; UIKit.Place(card, 0.5f, 0.5f, 0, -10, 940, 1380); card.gameObject.AddComponent<PopIn>();
        var gh = UIKit.SkinPanel(card, "ribbon_purple", "Header"); UIKit.Place(gh.rectTransform, 0.5f, 1, 0, -30, 1080, 250);
        var title = UIKit.Outlined(UIKit.Label(gh.transform, "MẸO CHƠI", 60, Color.white), new Color(0.15f, 0.05f, 0.3f, 0.5f), 3); title.rectTransform.offsetMin = new Vector2(0, 40);
        string rowSkin = UIKit.Skin("row_light") != null ? "row_light" : "row";
        Color pink = new Color(0.84f, 0.2f, 0.52f), blue = new Color(0.18f, 0.44f, 0.82f), soft = new Color(0.36f, 0.4f, 0.55f);
        // Frenzy: 5 ducks fanned out + one line
        var fr = UIKit.SkinPanel(card, rowSkin, "FrenzyRow", 1.4f).rectTransform; UIKit.Place(fr, 0.5f, 1, 0, -320, 840, 190);
        var fdot = UIKit.Dot(fr, new Color(1f, 0.55f, 0.78f), "FeverDot"); fdot.raycastTarget = false; UIKit.Place(fdot.rectTransform, 0, 0.5f, 110, 0, 160, 160);
        for (int i = 0; i < 5; i++)
        {
            var d = UIKit.Rect("D" + i, fdot.transform).gameObject.AddComponent<RawImage>(); d.texture = DuckIcon("normal"); d.raycastTarget = false;
            float a = (i - 2) * 26f; UIKit.Place(d.rectTransform, 0.5f, 0.5f, (i - 2) * 15f, 4 + (2 - Mathf.Abs(i - 2)) * 7f, 66, 66); d.rectTransform.localEulerAngles = new Vector3(0, 0, -a);
        }
        var fx5 = UIKit.Outlined(UIKit.Label(fdot.transform, "×3", 40, Color.white), new Color(0.55f, 0.05f, 0.3f, 1f), 3); UIKit.Place(fx5.rectTransform, 0.5f, 0f, 0, 30, 90, 52);
        var ft = UIKit.Label(fr, "FRENZY", 46, pink, TextAnchor.MiddleLeft); UIKit.Place(ft.rectTransform, 0, 0.5f, 510, 34, 560, 60);
        guideFever = UIKit.Label(fr, "", 32, Ink, TextAnchor.MiddleLeft); UIKit.Place(guideFever.rectTransform, 0, 0.5f, 510, -30, 560, 80);
        guideFever.horizontalOverflow = HorizontalWrapMode.Wrap;
        // combo ducks
        var ct = UIKit.Label(card, "VỊT COMBO", 46, blue); UIKit.Place(ct.rectTransform, 0.5f, 1, 0, -462, 800, 60);
        var cs = UIKit.Label(card, "Phá nhiều món trong 1 phát → nhận vịt xịn!", 30, soft); UIKit.Place(cs.rectTransform, 0.5f, 1, 0, -512, 840, 44);
        for (int i = 0; i < LevelLibrary.Specials.Length; i++)
        {
            int col = i % 2, row = i / 2;
            var tile = UIKit.SkinPanel(card, rowSkin, "Combo" + i, 1.4f).rectTransform; UIKit.Place(tile, 0.5f, 1, (col == 0 ? -1 : 1) * 212, -660 - row * 228, 408, 212);
            var ic = UIKit.Rect("Icon", tile).gameObject.AddComponent<RawImage>(); ic.raycastTarget = false; UIKit.Place(ic.rectTransform, 0, 0.5f, 92, 4, 150, 150);
            var lk = UIKit.Rect("Lock", tile).gameObject.AddComponent<RawImage>(); lk.raycastTarget = false; lk.texture = Resources.Load<Texture2D>("Art/icon_lock"); UIKit.Place(lk.rectTransform, 0, 0.5f, 120, -36, 70, 70);
            if (lk.texture == null) lk.enabled = false;
            var nm = UIKit.Label(tile, "", 34, Ink, TextAnchor.MiddleLeft); UIKit.Place(nm.rectTransform, 0, 0.5f, 286, 30, 220, 54);
            var hw = UIKit.Label(tile, "", 28, soft, TextAnchor.MiddleLeft); UIKit.Place(hw.rectTransform, 0, 0.5f, 286, -28, 220, 70);
            hw.horizontalOverflow = HorizontalWrapMode.Wrap; nm.resizeTextForBestFit = true; nm.resizeTextMinSize = 24; nm.resizeTextMaxSize = 34;
            guideIcons.Add(ic); guideNames.Add(nm); guideHows.Add(hw); guideLocks.Add(lk.gameObject);
        }
        // tips: short chips, one line each
        guideBody = UIKit.Label(card, "", 32, Ink); UIKit.Place(guideBody.rectTransform, 0.5f, 1, 0, -1120, 840, 120);
        guideBody.horizontalOverflow = HorizontalWrapMode.Wrap; guideBody.verticalOverflow = VerticalWrapMode.Overflow; guideBody.lineSpacing = 1.15f;
        var close = UIKit.Btn(card, "ĐÃ HIỂU!", new Color(0.37f, 0.83f, 0.37f), Color.white, 48, CloseComboGuide, "Close");
        UIKit.Place((RectTransform)close.transform, 0.5f, 0, 0, 100, 460, 128);
        guideRoot.gameObject.SetActive(false);
    }

    void OpenComboGuide()
    {
        Sfx.Play("click");
        guideFever.text = "Phá đủ <b>" + (int)FeverMax + "</b> món → bắn <b>3 vịt</b> cùng lúc!";
        for (int i = 0; i < LevelLibrary.Specials.Length; i++)
        {
            var sp = LevelLibrary.Specials[i]; bool ok = LevelLibrary.Unlocked(sp.kind, level);
            guideIcons[i].texture = DuckIcon(sp.kind); guideIcons[i].color = ok ? Color.white : new Color(0.35f, 0.35f, 0.45f, 0.45f);
            guideNames[i].text = Cap(sp.name).Replace("Vịt ", ""); guideNames[i].color = ok ? Ink : new Color(0.55f, 0.55f, 0.65f);
            string need = sp.kind == "bomb" ? "10 món" : sp.kind == "zap" ? "Húc 3 vịt" : sp.kind == "rocket" ? "16 món" : "25 món";
            string use = sp.kind == "bomb" ? "nổ tung" : sp.kind == "zap" ? "phóng sét" : sp.kind == "rocket" ? "bay xuyên" : "sét 16 món";
            guideHows[i].text = ok ? "<b>" + need + "</b>\n→ " + use : "Mở ở màn " + sp.level;
            guideLocks[i].SetActive(!ok);
        }
        var tips = new List<string> { "Húc vịt: phá ×2", "Nảy tường: điểm ×2" };
        if (whirls.Count > 0) tips.Add("Xoáy nước bẻ cong đường bay");
        if (flows.Count > 0) tips.Add("Dòng nước đẩy vịt theo mũi tên");
        if (portals.Count > 0) tips.Add("Cống: vào 1 đầu, ra đầu kia");
        if (blocks.Any(b => b.type == "ice" && b.alive)) tips.Add("Băng: cần 2 cú");
        if (tips.Count > 3) tips.RemoveRange(3, tips.Count - 3);
        guideBody.text = string.Join("   ·   ", tips.GetRange(0, Mathf.Min(2, tips.Count)).ToArray()) + (tips.Count > 2 ? "\n" + tips[2] : "");
        guideRoot.gameObject.SetActive(true); guideRoot.SetAsLastSibling(); Time.timeScale = 0f;
    }

    void CloseComboGuide() { Sfx.Play("click"); guideRoot.gameObject.SetActive(false); Time.timeScale = 1f; }

    void RefreshHud()
    {
        if (!Active) return;
        UpdateComboBar();
        goalPulse = Mathf.Max(0, goalPulse - Time.unscaledDeltaTime);
        goalsTxt.rectTransform.localScale = Vector3.one * (1 + goalPulse * 0.25f);
        flashA = Mathf.Max(0, flashA - Time.unscaledDeltaTime * 2.5f);
        flashImg.color = new Color(1f, 0.97f, 0.9f, flashA);
        if (curtainA > 0) { curtainA = Mathf.Max(0, curtainA - Mathf.Min(Time.unscaledDeltaTime, 0.034f) * 3.2f); curtain.color = new Color(0.36f, 0.27f, 0.6f, curtainA * curtainA); }
        if (shownMoves != moves) { shownMoves = moves; movesTxt.text = moves.ToString(); }
        movesPulse = Mathf.Max(0, movesPulse - Time.unscaledDeltaTime);
        movesTxt.rectTransform.localScale = Vector3.one * (1 + movesPulse * 1.2f);
        movesTxt.color = moves <= 2 && state == "play" ? new Color(1f, 0.55f, 0.45f) : Color.white;
        int nextShot = shotsTaken + (moving || state != "play" ? 0 : 1);   // stars still reachable if the next duck clears the tub
        int proj = nextShot <= par3 ? 3 : nextShot <= par2 ? 2 : 1;
        if (STARS_ON) {
        if (starCap != null)
        {
            string sc = state != "play" || LevelLibrary.IsSandbox(level) || shownLeft == 0 ? "" : proj >= 3 ? StarLeft(3, par3 - shotsTaken) : proj == 2 ? StarLeft(2, par2 - shotsTaken) : "Phá hết là qua";
            if (starCap.text != sc) { starCap.text = sc; if (starCapBg != null) starCapBg.gameObject.SetActive(sc.Length > 0); }
        }
        if (projShown < 0 || state != "play" || moves > shownMovesMax) { projShown = proj; shownMovesMax = moves; }
        if (proj < projShown) { starLossT = 1f; starLostIdx = proj; projShown = proj; Sfx.Play("squeak", 0.45f, 0.6f); PopText("-1 sao", new Vector2(110, 150), new Color(1f, 0.85f, 0.3f), 40); }
        if (proj > projShown) projShown = proj;
        starLossT = Mathf.Max(0, starLossT - Time.unscaledDeltaTime * 1.6f);
        for (int i = 0; i < 3; i++)
        {
            var st = starPreview[i].rectTransform;
            if (i == starLostIdx && starLossT > 0)
            {
                float k = 1 - starLossT;
                st.localScale = Vector3.one * (k < 0.2f ? 1 + k * 1.25f : Mathf.Lerp(1.25f, 1f, (k - 0.2f) / 0.8f));   // small pop: a 1.6x star covered the level plate and the bar text
                st.localEulerAngles = new Vector3(0, 0, k * 360f);
                starPreview[i].color = Color.Lerp(new Color(1f, 0.4f, 0.3f), new Color(1, 1, 1, 0.35f), k);
            }
            else { st.localScale = Vector3.one; st.localEulerAngles = Vector3.zero; UIKit.SetStar(starPreview[i], i < proj, Yellow, new Color(1, 1, 1, 0.35f), 0.7f); }
        }
        }
        // goal counts, boosters and titles only change on smashes: refresh them ~8x/s instead of every frame (GC + text rebuilds)
        {   // progress bar glides to its new value (snaps back down on a new level)
            float cur = objFill.anchorMax.x;
            float nx = objTarget < cur - 0.001f ? objTarget : Mathf.Lerp(cur, objTarget, 1f - Mathf.Exp(-9f * Time.unscaledDeltaTime));
            if (!Mathf.Approximately(nx, cur)) { objFill.anchorMax = new Vector2(nx, 1); objFill.gameObject.SetActive(false); }   // % only: no fill   // a sliver thinner than the caps looks broken
        }
        hudTick -= Time.unscaledDeltaTime;
        bool slow = hudTick <= 0; if (slow) hudTick = 0.12f;
        var boss = bossBlock;
        if (slow) {
        int left = GoalsLeft();
        // last few items: a soft ripple + sparkle on each every ~1 s so the player can find the stragglers
        beaconT -= 0.12f;
        if (left > 0 && left <= 3 && goalTotal >= 6 && state == "play" && beaconT <= 0)
        {
            beaconT = 1.1f;
            foreach (var bb in blocks)
                if (bb.alive && bb.Goal && bb.falling <= 0) { FxKit.Shockwave(W(bb.p, 0.05f), Mathf.Max(Mathf.Max(bb.w, bb.h), bb.r * 2f) * K * 2.2f, new Color(1f, 0.85f, 0.3f), 0.7f); FxKit.Sparkle(W(bb.p, 0.6f), new Color(1f, 0.9f, 0.4f), 5); }
        }
        if (left != shownLeft)
        {
            shownLeft = left;
            int done = goalTotal - left, pctDone = goalTotal > 0 ? Mathf.RoundToInt(100f * done / goalTotal) : 100;
            goalsTxt.text = left == 0 ? "100%" : pctDone + "%";
            objTarget = goalTotal > 0 ? 1f - left / (float)goalTotal : 1f;
            goalPulse = 0.25f;
            if (!halfShown && goalTotal >= 10 && left > 0 && left <= goalTotal / 2 && level > LevelLibrary.Onboarding)   // tutorial boards go in one shot: no "50%" on top of "SẠCH BÓNG!"
            {
                halfShown = true; PopText("ĐÃ PHÁ 50%!", new Vector2(270, 470), new Color(0.45f, 0.95f, 0.5f), 62);
                Sfx.Play("star", 0.7f, 1.2f);
            }
        }
        levelTxt.text = level <= LevelLibrary.Onboarding ? "HỌC " + level + "/" + LevelLibrary.Onboarding : LevelLibrary.IsSandbox(level) ? LevelLibrary.Title(level) : level + " - " + LevelLibrary.TierName(LevelLibrary.Tier(level)).ToUpper();   // tier said in words too, not only by plate colour
        if (levelPlate != null) { var ps = UIKit.Skin(PlateFor(level)); if (ps != null && levelPlate.sprite != ps) levelPlate.sprite = ps; }
        foreach (var k in PRICE.Keys)
        {
            int n = SaveData.GetBoost(k);
            bool armed = target == k, afford = n > 0 || SaveData.Coins >= PRICE[k];
            // stock -> name + red count ball; none left -> green coin-price pill and the kit's "+" (tap to buy)
            boostTxt[k].text = n > 0 ? BNAME[k] : "";
            boostPrice[k].gameObject.SetActive(n <= 0); boostPriceTxt[k].text = PRICE[k].ToString();
            var wantB = n > 0 ? (UIKit.Skin("boost_count") ?? UIKit.Skin("badge_yellow")) : UIKit.Skin("plus");
            if (wantB != null && boostBadgeImg[k].sprite != wantB) boostBadgeImg[k].sprite = wantB;
            boostBadge[k].text = n > 0 ? n.ToString() : "";
            // armed dish turns green and glows; the others grey out so the player sees what is live
            var discSp = UIKit.Skin(armed ? "boost_disc_on" : target != null || !afford ? "boost_disc_off" : "boost_disc");
            if (discSp != null && boostDisc[k].sprite != discSp) boostDisc[k].sprite = discSp;
            if (discSp == null) boostImg[k].color = armed ? new Color(0.7f, 1f, 0.7f) : Color.white;
            boostIcon[k].color = target != null && !armed ? new Color(1, 1, 1, 0.55f) : Color.white;
            boostGlow[k].enabled = armed;
        }
        if (state != "play" && ShopOpen) shopRoot.gameObject.SetActive(false);   // a result popup wins over the shop
        if (boostTip != null)
        {
            // first campaign level: after the first shot the bubble introduces the hammer (once, until it is tried)
            bool intro = BoostIntro;
            boostTip.gameObject.SetActive((target != null || intro) && state == "play");
            if (intro && target == null)
            {
                boostTipTxt.text = "MỚI! Búa đập tan 1 món bất kỳ · thử ngay!";
                boostTipArrow.anchoredPosition = new Vector2(boostImg["hammer"].rectTransform.anchoredPosition.x - boostTip.anchoredPosition.x, -12);
            }
            else if (target != null)
            {
                boostTipTxt.text = target == "hammer" ? "Chạm 1 món để đập tan!  ·  chạm Búa để huỷ" : "Chạm vào cụm món để nổ!  ·  chạm Bom để huỷ";
                boostTipArrow.anchoredPosition = new Vector2(boostImg[target].rectTransform.anchoredPosition.x - boostTip.anchoredPosition.x, -12);
            }
        }
        }
        Sfx.MusicMood(state != "play" ? 1f : frenzyReady || frenzyShot ? 1.07f : moves <= 1 && shownLeft > 0 ? 1.05f : 1f);
        // last move and still a lot left: the useful booster nods at the player (they often forget they own some)
        string nudge = BoostIntro ? "hammer" : state == "play" && !moving && target == null && moves <= 1 && shownLeft > 3 && level > LevelLibrary.Onboarding
            ? (SaveData.GetBoost("moves") > 0 || shownLeft > 12 ? "moves" : "bomb")
            : state == "play" && !moving && target == null && moves <= 1 && shownLeft > 0 && shownLeft <= 3 && level > LevelLibrary.Onboarding ? (shownLeft == 1 ? "hammer" : "bomb") : null;   // nearly there: the finisher nods
        foreach (var kv in boostImg)
        {
            kv.Value.transform.localScale = Vector3.one * (kv.Key == nudge ? 1f + Mathf.Abs(Mathf.Sin(Time.unscaledTime * 5f)) * 0.09f : kv.Key == target ? 1.08f : 1f);
            // armed: the dish lifts and bobs, the halo breathes, the icon wiggles like it is itching to go
            bool on = kv.Key == target; var rt = kv.Value.rectTransform;
            float lift = on ? 9f + Mathf.Sin(Time.unscaledTime * 6f) * 3f : 0f;
            rt.anchoredPosition = new Vector2(rt.anchoredPosition.x, Mathf.Lerp(rt.anchoredPosition.y, 10f + lift, 1f - Mathf.Exp(-18f * Time.unscaledDeltaTime)));
            if (boostGlow.TryGetValue(kv.Key, out var gl) && gl.enabled) { float p = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 5f); gl.color = new Color(0.75f, 1f, 0.45f, 0.55f + 0.35f * p); gl.rectTransform.localScale = Vector3.one * (0.92f + 0.1f * p); }
            if (boostIcon.TryGetValue(kv.Key, out var ic)) ic.rectTransform.localEulerAngles = new Vector3(0, 0, on ? Mathf.Sin(Time.unscaledTime * 9f) * 8f : 0f);
        }
        if (ShopOpen)
        {   // shop hero: the dish floats, the halo breathes
            float tt = Time.unscaledTime;
            shopDish.anchoredPosition = new Vector2(0, -335 + Mathf.Sin(tt * 2.6f) * 8f);
            shopIcon.rectTransform.localEulerAngles = new Vector3(0, 0, Mathf.Sin(tt * 1.9f) * 6f);
            shopGlow.rectTransform.localScale = Vector3.one * (0.94f + 0.08f * Mathf.Sin(tt * 3.1f));
        }
        if (boostTip != null && boostTip.gameObject.activeSelf) boostTip.localScale = Vector3.one * (1f + Mathf.Sin(Time.unscaledTime * 4f) * 0.025f);
        int ds = Mathf.RoundToInt(displayScore); if (ds != shownScore) { shownScore = ds; scoreTxt.text = ds.ToString("N0"); }
        scoreTxt.rectTransform.localScale = Vector3.one * (1 + scorePulse * 1.5f);
        float fdt = Time.unscaledDeltaTime;
        float fTarget = frenzyReady ? FeverMax : fever;
        feverShown = Mathf.MoveTowards(feverShown, fTarget, Mathf.Max(20f, Mathf.Abs(fTarget - feverShown) * 4f) * fdt);   // fills smoothly
        feverFill.anchorMax = new Vector2(Mathf.Clamp01(feverShown / FeverMax), 1);
        int ghost = !moving && drag != null && aimVisible && !frenzyReady ? aimHits.Count : 0;   // what this shot would add
        feverGhost.anchorMax = new Vector2(Mathf.Clamp01((feverShown + ghost) / FeverMax), 1);
        feverFill.GetComponent<Image>().color = frenzyReady ? Color.Lerp(new Color(1f, 0.42f, 0.68f), new Color(1f, 0.74f, 0.22f), 0.5f + 0.5f * Mathf.Sin(t * 6f)) : new Color(1f, 0.42f, 0.68f);   // ready: pulses pink <-> gold (the old rainbow tint went muddy olive)
        int shownF = Mathf.RoundToInt(feverShown);
        if (frenzyReady) { if (feverMode != 2) { feverMode = 2; feverTxt.text = "FRENZY! Phát sau bắn 3 vịt"; } }
        else if (shownF * 100 + ghost != feverShownInt || feverMode != 1)
        {   // the count, plus what the shot being aimed would add (so "1 món = +1" is learnt by watching)
            feverMode = 1; feverShownInt = shownF * 100 + ghost;
            feverTxt.text = "FRENZY " + shownF + "/" + (int)FeverMax + (ghost > 0 ? "  <color=#ffe066>+" + ghost + "</color>" : "");
        }
        if (frenzyTut && state == "play" && !moving && string.IsNullOrEmpty(hint) && feverBar.gameObject.activeSelf) { frenzyTut = false; hint = "FRENZY đầy → bắn 3 vịt"; }
        if (comboRow != null)
        {   // combo row: the next special duck one shot can make, live while the shot runs
            var nt2 = NextTier(moving ? shotSmash : 0);
            bool showCR = state == "play" && level > LevelLibrary.Onboarding && nt2.name != null;
            if (comboRow.gameObject.activeSelf != showCR) comboRow.gameObject.SetActive(showCR);
            if (showCR)
            {
                string key = (moving ? shotSmash : -1) + "|" + nt2.kind + "|" + nt2.maxed;
                if (key != comboRowKey)
                {
                    comboRowKey = key;
                    string nm = Cap(nt2.name);
                    comboRowTxt.text = nt2.maxed ? "Đã đạt " + nm + "!" : moving && shotSmash > 0 ? "Phá " + shotSmash + "/" + nt2.need + " → " + nm : "1 phát " + nt2.need + " món → " + nm;
                    comboIcon.texture = DuckIcon(nt2.kind ?? (nt2.name.Contains("CẦU") ? "rainbow" : nt2.name.Contains("LỬA") ? "rocket" : "bomb"));
                }
            }
        }
        feverBar.localScale = Vector3.one * (frenzyReady ? 1f + Mathf.Sin(Time.unscaledTime * 6f) * 0.025f : 1f);
        if (feverPopT > 0)
        {
            feverPopT -= fdt; float a = 1.1f - feverPopT;
            feverPop.rectTransform.localScale = Vector3.one * BackOut(a / 0.25f);
            var pc = feverPop.color; pc.a = Mathf.Clamp01(feverPopT * 2.5f); feverPop.color = pc;
            if (feverPopT <= 0) feverPop.gameObject.SetActive(false);
        }
        if (shownStreak != streak) { shownStreak = streak; streakTxt.text = streak > 0 ? "Chuỗi: điểm x" + (streak + 1) : ""; }
        if (boss != null && boss.alive && boss.view != null)
        {   // the HP bar rides above the boss (the top of the HUD is already busy)
            bossBar.anchorMin = bossBar.anchorMax = new Vector2(0.5f, 0.5f); bossBar.sizeDelta = new Vector2(330, 40);
            bossBar.anchoredPosition = WorldToHud(W(boss.p, 0.2f)) + new Vector2(0, -95);   // just under the boss
        }
        if (boss != null) { bossFill.anchorMax = new Vector2(Mathf.Clamp01((float)boss.hp / boss.max), 1); bossTxt.text = boss.alive ? "VUA BÁNH QUY " + Mathf.Max(0, boss.hp) + "/" + boss.max : "HẠ GỤC!"; if (!boss.alive && bossBar.gameObject.activeSelf) bossBar.gameObject.SetActive(false); }
        string ht = (target != null || BoostIntro) && boostTip != null ? "" : target == "hammer" ? "Chạm vào một khối để đập vỡ (chạm Búa để huỷ)" : target == "bomb" ? "Chạm chỗ muốn thả bom nước" : moving ? "" : SpecialLine() ?? hint;   // armed: the booster bubble takes the hint's place; a special duck on the dock says what it does
        hintPanel.gameObject.SetActive(!string.IsNullOrEmpty(ht) && state == "play" && !introRoot.gameObject.activeSelf); hintTxt.text = ht;   // the intro card already says it
        bool showCombo = HATCH_ON && moving && shotSmash >= 4;
        comboTxt.gameObject.SetActive(showCombo);
        if (showCombo)
        {   // live progress toward the next special duck
            if (comboShown != shotSmash * 10 + shotBanks) {
            comboShown = shotSmash * 10 + shotBanks;
            var nt = NextTier(shotSmash);
            string sub = nt.kind != null ? "\n<size=44>còn " + (nt.need - shotSmash) + " → " + nt.name + "</size>"
                       : nt.maxed ? "\n<size=44>" + nt.name + "!</size>" : "";
            string nextTier = "";
            if (level > LevelLibrary.Onboarding)
                for (int ti = TIERS.Length - 1; ti >= 0; ti--)   // TIERS run big -> small: find the smallest one not yet reached
                    if (shotSmash < TIERS[ti].need && LevelLibrary.Unlocked(TIERS[ti].kind, level)) { nextTier = "\n<size=40>còn " + (TIERS[ti].need - shotSmash) + " → " + Cap(TIERS[ti].name) + "</size>"; break; }
            comboTxt.text = "PHÁ " + shotSmash + nextTier;   // no score multiplier line: score is not shown anywhere else
            }
            comboTxt.color = shotSmash >= 25 ? Color.HSVToRGB(t * 1.5f % 1f, 0.55f, 1f) : shotSmash >= 16 ? new Color(1f, 0.35f, 0.2f) : shotSmash >= 10 ? new Color(1f, 0.6f, 0.3f) : Yellow;
            comboTxt.rectTransform.localScale = Vector3.one * (1 + comboPulse * 2.5f + Mathf.Min(shotSmash, 30) * 0.006f);
            comboTxt.rectTransform.localEulerAngles = new Vector3(0, 0, Mathf.Sin(t * 30f) * comboPulse * 40f);   // wobble on every smash
        }
    }

    string levelTip = "", levelKey = "";
    void ShowPopup(bool win)
    {
        mechCard?.Hide(); popupRoot.gameObject.SetActive(true); popAnim = 0; loseAnim = 0; if (popA != null) popA.transform.localScale = Vector3.one;
        introTimer = 0; introRoot.gameObject.SetActive(false); popupRoot.SetAsLastSibling();
        popLevel.text = LevelLibrary.Title(level).ToUpper();
        if (UIKit.Skin("ribbon_orange") != null) popHeader.sprite = UIKit.Skin(win ? "ribbon_orange" : "ribbon_purple"); else popHeader.color = win ? new Color(0.3f, 0.75f, 0.4f) : new Color(0.95f, 0.42f, 0.36f);
        bool sandbox = LevelLibrary.IsSandbox(level);
        popStat.gameObject.SetActive(win && !sandbox); popProg.gameObject.SetActive(!win); popSad.gameObject.SetActive(!win || sandbox);
        popStars.gameObject.SetActive(STARS_ON && win && !sandbox);
        popBody.rectTransform.anchoredPosition = new Vector2(0, win ? -500 : -640); popProg.anchoredPosition = new Vector2(0, -515);   // lose: progress first, then the tip
        if (win)
        {
            popTitle.text = level == LevelLibrary.Count ? "PHÁ ĐẢO!" : hardLevel ? "VƯỢT MÀN KHÓ!" : (STARS_ON && stars >= 3 ? "XUẤT SẮC!" : level <= LevelLibrary.Onboarding ? "GIỎI LẮM!" : "HOÀN THÀNH!");
            popStars.text = "";
            popArtBg.SetActive(newArt);
            if (newArt) popArt.texture = MapScreen.AlbumTex(levelArt, false);
            for (int i = 0; i < 3; i++) { popStarImgs[i].gameObject.SetActive(true); UIKit.SetStar(popStarImgs[i], i < stars, Yellow, new Color(0.8f, 0.83f, 0.9f)); popStarImgs[i].rectTransform.localScale = Vector3.one * (i == 1 ? 1.2f : 1f); }
            var keep = new List<string>();
            if (bossKilled) keep.Add("Đã hạ Vua Bánh Quy!");
            if (newArt) keep.Add("Tranh mới vào Album!");
            if (STARS_ON && !sandbox && prevBest > 0 && stars > prevBest) keep.Add("Kỷ lục mới: " + prevBest + " → " + stars + " sao!");   // replayed for a better score
            string starLine = !STARS_ON ? "Qua màn với " + shotsTaken + " vịt!" : stars >= 3 ? "Dùng " + shotsTaken + " vịt · tuyệt vời!" : "Dùng " + shotsTaken + " vịt · <color=#d97a00>" + (stars + 1) + " sao: chỉ " + (stars == 2 ? par3 : par2) + " vịt</color>";
            if (shotsTaken == 1) starLine = "1 phát ăn trọn cả bồn!";
            if (level == LevelLibrary.Onboarding) keep.Add("Xong hướng dẫn · giờ tới màn thật!");
            if (!sandbox && level > LevelLibrary.Onboarding) { int ws = WinStreak; keep.Add(ws >= STREAK_GIFT ? "Chuỗi thắng " + ws + ": màn sau có vịt tặng!" : "Chuỗi thắng " + ws + "/" + STREAK_GIFT); }
            if (sandbox) { popTitle.text = "PHÁ SẠCH!"; starLine = "Dùng " + shotsTaken + " vịt"; popSad.texture = DuckIcon("normal"); popSad.color = Color.white; }
            popBody.text = starLine + (keep.Count > 0 ? "\n<size=32><color=#c0640a>" + string.Join(" · ", keep) + "</color></size>" : "");
            popReward.text = "+0 xu";
            UIKit.BtnText(popA).text = HasNext ? "MÀN TIẾP" : "VỀ BẢN ĐỒ";
            if (HasNext && !sandbox && !LevelLibrary.IsSandbox(level + 1) && LevelLibrary.Tier(level + 1) >= 2)   // heads-up: the next one is a hard level
                UIKit.BtnText(popA).text = "MÀN TIẾP <size=40><color=#fff07a>· " + LevelLibrary.TierName(LevelLibrary.Tier(level + 1)).ToUpper() + "</color></size>";
            UIKit.BtnText(popB).text = "Chơi lại";
            UIKit.SkinButton(popA.GetComponent<Image>(), new Color(0.3f, 0.75f, 0.4f));
            if (!sandbox && winScr != null)
            {   // campaign level: the full-screen win screen replaces the card
                string nextLbl = !HasNext ? "VỀ BẢN ĐỒ" : !LevelLibrary.IsSandbox(level + 1) && LevelLibrary.Tier(level + 1) >= 2 ? "TIẾP TỤC <size=44><color=#fff07a>· " + LevelLibrary.TierName(LevelLibrary.Tier(level + 1)).ToUpper() + "</color></size>" : "TIẾP TỤC";
                Color lc = level > LevelLibrary.Onboarding && level <= LevelLibrary.Count ? LevelLibrary.TierColor(LevelLibrary.Tier(level)) : new Color(0.3f, 0.75f, 0.4f);
                popupRoot.gameObject.SetActive(false);
                winScr.Show(popTitle.text, popLevel.text, lc, stars, starLine, string.Join(" · ", keep), reward, nextLbl, DuckIcon("normal"));
            }
        }
        else
        {
            popTitle.text = "HẾT LƯỢT!";
            popSad.texture = DuckIcon("normal"); popSad.color = new Color(0.85f, 0.87f, 0.92f);
            int lft = GoalsLeft(); int pct = goalTotal > 0 ? Mathf.RoundToInt(100f * (goalTotal - lft) / goalTotal) : 0;
            popProgFill.anchorMax = new Vector2(Mathf.Clamp01(pct / 100f), 1);
            {   // nearly there = green bar, otherwise the warm orange one; the kit bars are already coloured, so no tint (a tint over the orange bar made a muddy olive)
                var pfi = popProgFill.GetComponent<Image>(); var bs = UIKit.Skin("bar_track");
                if (bs != null) UIKit.SetCapsule(pfi, pct >= 80 ? "green" : "orange", 64f - 20f, 1.3f);
                else pfi.color = pct >= 80 ? new Color(0.3f, 0.75f, 0.4f) : pct >= 50 ? new Color(1f, 0.72f, 0.2f) : new Color(1f, 0.5f, 0.38f);
            }
            popProgTxt.text = "Đã phá " + pct + "% · còn " + lft + " món";
            popBody.text = "<size=34>" + (bossBlock != null && bossBlock.alive ? "Vua Bánh Quy còn " + bossBlock.hp + " máu: canh lúc vua trôi tới rồi bắn!" : pct >= 80 ? "Sắp xong rồi! Thêm lượt để phá nốt" : levelTip.Length > 0 ? "Mẹo: " + levelTip.Replace("MÀN KHÓ! ", "").Replace("SIÊU KHÓ! ", "") : "Thử góc khác hoặc dùng trợ giúp nhé") + "</size>"
                + (level > LevelLibrary.Onboarding && level <= LevelLibrary.Count && fails.TryGetValue(level, out var fl) && fl <= 2 ? "\n<size=34><color=#7cf29a><b>Chơi lại: tặng thêm " + Mathf.Min(fl, 2) + " vịt!</b></color></size>" : "");
            if (level <= LevelLibrary.Onboarding && !LevelLibrary.IsSandbox(level)) popBody.text = "<size=34>Mỗi dải sáng là một phát: kéo ngược dải rồi thả!</size>";   // tutorial: repeat the one rule, no stats
            else if (lostStreak >= 2) popBody.text += "\n<size=32><color=#ffb35c><b>Tiếp tục để giữ chuỗi thắng " + lostStreak + " màn</b></color></size>";   // bright tints: the lose screen is dark navy
            popReward.text = "";
            bool canBuy = SaveData.Coins >= CONTINUE_PRICE || FreeContinue;
            UIKit.BtnText(popA).text = FreeContinue ? "+3 vịt · Miễn phí!" : "+5 lượt · " + CONTINUE_PRICE + " xu";
            rescueK = RescueBooster();
            if (rescueK != null && FreeContinue && LevelLibrary.Tier(level) < 2) rescueK = null;   // easy/medium keep the free +3; hard levels lead with the booster
            if (rescueK != null && SaveData.GetBoost(rescueK) <= 0 && SaveData.Coins < PRICE[rescueK]) rescueK = null;   // can't own or buy it: no dead "missing coins" button - the usual continue (free or 60 xu) instead
            if (rescueK == null && !FreeContinue && SaveData.GetBoost("moves") > 0 && lft <= 15 && level > LevelLibrary.Onboarding && !LevelLibrary.IsSandbox(level))
            {   // the player already owns +3 Lượt: use the stock rather than spend 60 xu (never SELL it here - 120 xu for +3 would be a worse deal than the 60 xu continue)
                rescueK = "moves"; canBuy = true;
                UIKit.BtnText(popA).text = "Dùng +3 Lượt <size=40>(còn " + SaveData.GetBoost("moves") + ")</size>";
            }
            else if (rescueK != null)
            {
                int own = SaveData.GetBoost(rescueK);
                canBuy = own > 0 || SaveData.Coins >= PRICE[rescueK];
                UIKit.BtnText(popA).text = BNAME[rescueK] + " · phá nốt " + lft + " món" + (own > 0 ? " <size=40>(còn " + own + ")</size>" : " <size=40>· " + PRICE[rescueK] + " xu</size>");
                popBody.text = "<size=34><color=#fff07a><b>Chỉ còn " + lft + " món!</b></color> " + (rescueK == "hammer" ? "Một nhát Búa là xong" : "Một quả Bom nước là xong") + "</size>";
            }
            UIKit.SkinButton(popA.GetComponent<Image>(), canBuy ? new Color(0.3f, 0.75f, 0.4f) : new Color(0.72f, 0.75f, 0.8f));
            UIKit.BtnText(popB).text = "Chơi lại";
            if (loseScr != null)
            {   // the full-screen lose screen replaces the card
                Color lc = level > LevelLibrary.Onboarding && level <= LevelLibrary.Count ? LevelLibrary.TierColor(LevelLibrary.Tier(level)) : new Color(0.3f, 0.75f, 0.4f);
                popupRoot.gameObject.SetActive(false);
                loseScr.Show(popTitle.text, popLevel.text, lc, pct / 100f, lft, popBody.text + (lifeAtStake ? "\n<size=30><color=#ff9db0>Chơi lại hoặc về bản đồ sẽ mất 1 mạng · còn " + Mathf.Max(0, Lives.Count - 1) + "/" + Lives.Max + "</color></size>" : ""), UIKit.BtnText(popA).text, canBuy, true, DuckIcon("normal"));
            }
        }
    }

    void OnPopA()
    {
        if (state == "win") { if (HasNext) { ScreenFade.Kick(); StartLevel(level + 1); } else App.ShowMap(); }
        else if (state == "lose" && rescueK != null)
        {
            string k = rescueK;
            if (SaveData.GetBoost(k) <= 0)
            {
                if (SaveData.Coins < PRICE[k])
                {
                    Sfx.Play("squeak", 0.5f, 0.7f); Sfx.Buzz(20);
                    UIKit.BtnText(popA).text = "Còn thiếu " + (PRICE[k] - SaveData.Coins) + " xu";
                    if (loseScr != null && loseScr.Visible) { loseScr.SetContinue(UIKit.BtnText(popA).text, false); loseScr.Nudge(); }
                    return;
                }
                SaveData.Coins -= PRICE[k]; SaveData.SetBoost(k, 1);
            }
            if (lostStreak > 0) { WinStreak = lostStreak; lostStreak = 0; }   // like a continue: the win streak lives on
            if (k == "moves")
            {
                SaveData.SetBoost(k, SaveData.GetBoost(k) - 1); rescueK = null; state = "play"; moves += 3; trayDirty = true; trayPulse = 1f;
                LoadDuck(false); foreach (var b in blocks) b.blinkT = 0.05f;
                popupRoot.gameObject.SetActive(false); loseScr?.Hide(); Sfx.Play("coin");
                PopText("+3 VỊT!", new Vector2(120, 200), new Color(0.4f, 0.9f, 0.4f), 56);
                return;
            }
            rescueK = null; state = "play"; target = k; foreach (var b in blocks) b.blinkT = 0.05f;
            popupRoot.gameObject.SetActive(false); loseScr?.Hide(); Sfx.Play("coin");
            PopText(k == "hammer" ? "Chạm món cuối để đập!" : "Chạm giữa các món để thả bom!", new Vector2(270, 700), new Color(1f, 0.88f, 0.3f), 44);
        }
        else if (state == "lose" && (FreeContinue || SaveData.Coins >= CONTINUE_PRICE))
        {
            if (FreeContinue) { freeContUsed = true; moves = 3 + traySpecials.Count; } else { SaveData.Coins -= CONTINUE_PRICE; moves = 5 + traySpecials.Count; }
            if (lostStreak > 0) { WinStreak = lostStreak; lostStreak = 0; }   // continuing keeps the win streak alive
            state = "play"; LoadDuck(false); foreach (var b in blocks) b.blinkT = 0.05f; popupRoot.gameObject.SetActive(false); loseScr?.Hide(); Sfx.Play("coin");
        }
        else if (state == "lose")
        {   // not enough coins: say how many are missing instead of a dead button
            Sfx.Play("squeak", 0.5f, 0.7f); Sfx.Buzz(20);
            UIKit.BtnText(popA).text = "Còn thiếu " + (CONTINUE_PRICE - SaveData.Coins) + " xu";
            if (loseScr != null && loseScr.Visible) { loseScr.SetContinue(UIKit.BtnText(popA).text, false); loseScr.Nudge(); }
        }
    }

    void OnPopB() => Restart();   // B is always "play again"; the map has its own button (C)

}
