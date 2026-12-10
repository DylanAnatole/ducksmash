using System.Collections.Generic;
using System.Linq;
using UnityEngine;

public class BlockDef
{
    public string type; public float x, y, w, h, r; public bool rect;
    public string dir; public int pid = -1; public Color color = Color.white;
    public int hp = -1; public float mvAmp, mvSpeed;
    public bool shelf;   // plank drawn as a shelf: things it covers stand ON it and crash down when its legs go
}
public class DuckDef { public float x, y; public string kind; public bool bait; public DuckDef(float x, float y, string kind = "normal", bool bait = false) { this.x = x; this.y = y; this.kind = kind; this.bait = bait; } }
public class BumperDef { public float x, y, w, h, amp, speed; public bool vertical; }   // amp > 0: the pad slides back and forth
public class LevelDef
{
    public int moves; public string hint = ""; public bool boss;
    public int par3, par2;   // shots for 3 / 2 stars: stars reward solving it smartly, the move budget only stops endless play
    public string art;   // pixel picture smashed in this level (goes into the album on a win)
    public bool hard;
    public string key;   // the level's hook: block type (or bumper / whirl / pipe / flow) the design is built around - tagged + pulsed at the start, celebrated when the player finds it
    public List<DuckDef> ducks = new List<DuckDef>();
    public List<BlockDef> blocks = new List<BlockDef>();
    public List<BumperDef> bumpers = new List<BumperDef>();
    public List<Vector3> whirls = new List<Vector3>();   // whirlpools: x, y, radius (sim px) - bend passing ducks
    public List<Vector4> portals = new List<Vector4>();
    public List<FlowDef> flows = new List<FlowDef>();   // water currents: rectangles that push moving ducks one way  // drain pipes: (ax, ay, bx, by) - a duck that swims into one end pops out of the other
}

// 25 levels: 1-5 onboarding (one new idea each), 6-25 gameplay (boss at 10/15/20/25).
// Coordinates are "sim pixels" on a 540x960 board; the tub spans x 28..512, y 150..870.
public class FlowDef { public float x, y, w, h, dx, dy; }   // x,y = top-left (sim px); (dx,dy) = unit direction

public static partial class LevelLibrary
{
    public const int Count = 30, Onboarding = 5;
    public const int TestLevel = 99;   // sandbox level for trying new mechanics (not on the 25-level path, saves nothing)
    public const int SmashLevel = 101, SmashCount = 3;   // "phá đồ" destruction test levels 101..103
    public static bool IsSandbox(int n) => n >= TestLevel;
    public static string Title(int n) => n == TestLevel ? "Sân chơi" : n >= SmashLevel ? "Phá đồ " + (n - SmashLevel + 1)
        : n <= Onboarding ? "Hướng dẫn " + n : "Màn " + n + " · " + TierName(Tier(n));

    // Difficulty tiers: 0 = Dễ, 1 = Vừa (trung bình), 2 = Khó, 3 = Cực khó.
    // A saw-tooth that climbs: each block of five ends on a spike, with an easy breather right after it.
    // The tier is enforced by the move budget (see MovesTable): easy = generous, extreme = almost no spare shot.
    // 2026-12-08: a level that brings a new mechanic is always Dễ, so the hand-built designs were re-ordered
    // (Order below) to put a non-intro Vừa/Khó level after every one to three intro levels - never a long flat run.
    static readonly int[] TierOf = { 0,
        0, 0, 0, 0, 0,      //  1- 5 onboarding
        0, 0, 0, 1, 2,      //  6-10  frenzy · KỆ · domino · Vừa · Khó
        0, 0, 1, 0, 2,      // 11-15  laser · Vịt Bom · Vừa · phao · Khó
        0, 0, 1, 0, 0,      // 16-20  đệm · cống · Vừa · Vịt Sét · xoáy
        2, 0, 0, 0, 3,      // 21-25  Khó · Vịt Tên lửa · dòng nước · rương · CỰC KHÓ
        0, 0, 2, 1, 3 };   // 2026-12-10: 27 = switch-gate lesson (Dễ), 29 = switch-gate puzzle (Vừa)    // 26-30 (28 now the key-laser puzzle: Khó)  Vịt Cầu vồng · đệm trượt · Vừa · băng · CỰC KHÓ
    // map slot -> hand-built design id (the case number in LevelPuzzles.Puzzle; also keys MovesTable / ParTable,
    // which were measured per design). Dependencies kept: every design only uses pieces/ducks introduced earlier.
    static readonly int[] Order = { 0, 1, 2, 3, 4, 5,
        6, 7, 8, 31, 32,   // 2026-12-08 skill pass: 9 = top-wall bank lesson, 10 = four-cup bank level (were d24, d15)
        9, 12, 33, 11, 34,   // 2026-12-08 skill pass: 13 = side-wall bank lesson, 15 = five-cup level (were d10, d26)
        13, 19, 36, 14, 21,   // 2026-12-08: 18 = key-laser lesson (was d27)
        29, 16, 17, 20, 25,
        18, 37, 35, 38, 30 };   // 2026-12-10 puzzle pass: 27 d23 (sliding pad) -> d37 gate lesson, 29 d22 (ice) -> d38 gate puzzle   // 2026-12-08: 28 = key-laser vault puzzle (was d28, a breather)
    public static int Design(int n) => n >= 1 && n <= Count ? Order[n] : n;
    // Rule: a level that brings in a new mechanic (first block/obstacle of a kind, or a new special duck) is
    // always Dễ, so the player learns the new thing without also fighting a tight move budget.
    public static int Tier(int n) => n >= 1 && n < TierOf.Length ? (IntroducesMechanic(n) ? 0 : TierOf[n]) : 1;
    static bool[] mechIntro; static bool mechScanning;
    public static bool IntroducesMechanic(int n)
    {
        if (n <= Onboarding || n > Count) return false;
        if (mechIntro == null)
        {
            if (mechScanning) return false;   // Get() below asks Tier() for move budgets: answer with the raw tier meanwhile
            mechScanning = true;
            try
            {
                var r = new bool[Count + 1]; var seen = new HashSet<string>();
                for (int k = 1; k <= Count; k++)
                {
                    bool fresh = NewSpecialAt(k) != null;
                    foreach (var key in GameController.FeatureKeysIn(Get(k))) if (seen.Add(key)) fresh = true;
                    r[k] = fresh && k > Onboarding;
                }
                mechIntro = r;
            }
            finally { mechScanning = false; }
        }
        return mechIntro[n];
    }
    public static int SpareFor(int t) => t == 0 ? 3 : t == 1 ? 2 : t == 2 ? 1 : 0;
    static void Densify(LevelDef d, int tier)
    {
        float chance = tier >= 3 ? 0.7f : 0.55f; int added = 0;
        for (float y = 230; y <= 590; y += 40)
            for (float x = 70; x <= 470; x += 40)
            {
                if (d.blocks.Any(b => b.rect || b.w > 0 ? Mathf.Abs(b.x - x) < Mathf.Max(b.w, 36) * 0.5f + 20 && Mathf.Abs(b.y - y) < Mathf.Max(b.h, 36) * 0.5f + 20
                                                     : new Vector2(b.x - x, b.y - y).magnitude < b.r + 22)) continue;
                if (d.ducks.Any(u => Mathf.Abs(u.x - x) < (u.bait ? 40 : 75) && Mathf.Abs(u.y - y) < (u.bait ? 40 : 75))) continue;
                if (d.whirls.Any(w => new Vector2(w.x - x, w.y - y).magnitude < w.z + 25)) continue;
                if (d.portals.Any(p => new Vector2(p.x - x, p.y - y).magnitude < 50 || new Vector2(p.z - x, p.w - y).magnitude < 50)) continue;
                if (d.flows.Any(f => x > f.x - 20 && x < f.x + f.w + 20 && y > f.y - 20 && y < f.y + f.h + 20)) continue;
                if (d.bumpers.Any(m => x > m.x - 30 - m.amp && x < m.x + m.w + 30 + m.amp && y > m.y - 30 - m.amp && y < m.y + m.h + 30 + m.amp)) continue;
                if (R() > chance) continue;
                added++;
                d.blocks.Add(B(added % 9 == 0 ? "bathbomb" : added % 3 == 0 ? "vase" : added % 2 == 0 ? "glass" : "soap", x, y));
            }
    }
    static void LimitSpecials(LevelDef d, int tier)
    {
        int keep = tier >= 3 ? 0 : 1;
        foreach (var u in d.ducks) { if (u.bait || u.kind == "normal") continue; if (keep > 0) { keep--; continue; } u.kind = "normal"; }
    }
    static void ToughenPieces(LevelDef d, int tier)
    {
        var stones = d.blocks.FindAll(b => b.type == "stone");
        int k = 0, v = 0, every = tier >= 3 ? 2 : 3;
        foreach (var b in d.blocks)
        {
            if (b.type != "soap" && b.type != "glass" && b.type != "vase") continue;
            if (stones.Exists(s => Mathf.Abs(s.x - b.x) < 45 && Mathf.Abs(s.y - b.y) < 45)) continue;
            if (b.type == "vase") { if (tier >= 3 && (v++ % 2) == 0) b.type = "plates"; continue; }
            if ((k++ % every) == 0) { b.type = "vase"; b.r = 17; }
        }
    }
    public static string TierName(int t) => t == 0 ? "Dễ" : t == 1 ? "Vừa" : t == 2 ? "Khó" : "Cực khó";
    public static string TierHex(int t) => t == 0 ? "#2e9e52" : t == 1 ? "#2f6fd0" : t == 2 ? "#d63031" : "#8a3ad6";
    public static Color TierColor(int t) => t == 0 ? new Color(0.3f, 0.75f, 0.4f) : t == 1 ? new Color(0.27f, 0.56f, 0.93f) : t == 2 ? new Color(0.9f, 0.25f, 0.27f) : new Color(0.55f, 0.25f, 0.88f);

    // ---------- pixel-art album ----------
    public static readonly string[] ArtIds = { "star", "duck", "heart", "straw", "fish", "flower", "mush", "sun", "apple", "boat", "cat", "rainbow" };
    static readonly Dictionary<string, string> ArtNames = new Dictionary<string, string>
    {
        { "star", "Ngôi sao" }, { "duck", "Vịt vàng" }, { "heart", "Trái tim" }, { "straw", "Dâu tây" }, { "fish", "Cá xanh" }, { "flower", "Bông hoa" },
        { "mush", "Cây nấm" }, { "sun", "Mặt trời" }, { "apple", "Quả táo" }, { "boat", "Thuyền buồm" }, { "cat", "Mèo cam" }, { "rainbow", "Cầu vồng" },
    };
    public static string ArtName(string id) => ArtNames.TryGetValue(id, out var nm) ? nm : id;
    static string[] ArtRows(string id)
    {
        switch (id)
        {
            case "star": return ART_STAR; case "duck": return ART_DUCK; case "heart": return ART_HEART; case "straw": return ART_STRAW;
            case "fish": return ART_FISH; case "flower": return ART_FLOWER; case "mush": return ART_MUSH; case "sun": return ART_SUN;
            case "apple": return ART_APPLE; case "boat": return ART_BOAT; case "cat": return ART_CAT; default: return ART_RAINBOW;
        }
    }
    public static Texture2D ArtTexture(string id, bool locked)
    {
        var rows = ArtRows(id); int h = rows.Length, w = 0; foreach (var r in rows) w = Mathf.Max(w, r.Length);
        var src = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                Color c = new Color(0, 0, 0, 0);
                if (x < rows[y].Length && PAL.TryGetValue(rows[y][x], out var pc)) c = locked ? new Color(0.62f, 0.58f, 0.72f, 0.55f) : pc;
                src[(h - 1 - y) * w + x] = c;
            }
        return UIKit.SmoothPixels(src, w, h, w > 24 ? 5 : 8);   // smooth, rounded picture instead of blocky pixels
    }

    // Combo special ducks are introduced one at a time, after the player has learned the basics.
    // On its unlock level the player gets a card explaining how to earn + use it, and one free copy to try.
    public class SpecialInfo { public string kind, name, how, use; public int level; }
    public static readonly SpecialInfo[] Specials =
    {
        new SpecialInfo { kind = "bomb",    level = 12, name = "VỊT BOM",      how = "Phá 10 món / 1 phát", use = "Nổ khi chạm" },
        new SpecialInfo { kind = "zap",     level = 19, name = "VỊT SÉT",      how = "Húc 3 vịt / 1 phát", use = "Chạm là phóng sét" },
        new SpecialInfo { kind = "rocket",  level = 22, name = "VỊT TÊN LỬA",  how = "Phá 16 món / 1 phát", use = "Bay thẳng, xuyên khối" },
        new SpecialInfo { kind = "rainbow", level = 26, name = "VỊT CẦU VỒNG", how = "Phá 25 món / 1 phát", use = "Sét đánh 16 món" },
    };
    public static bool Unlocked(string kind, int n)
    {
        if (IsSandbox(n)) return true;
        foreach (var s in Specials) if (s.kind == kind) return n >= s.level;
        return true;
    }
    public static SpecialInfo NewSpecialAt(int n) { foreach (var s in Specials) if (s.level == n) return s; return null; }
    // no bosses: milestones 10/15/20/25 are "hard levels" (denser layout, tight moves, bigger reward)
    public const int MaxMovesHard = 17, MaxMoves = 15;
    // 2026-12-09 pass 2 (tough pieces in, bot +-0.6 deg, no undo/boosters): 10 won 2/3 on its last duck, 15 2/3 with 3 spare,
    // 25 1/3, 28 2/3, 30 1/3 -> one or two ducks fewer; players still have 3 x Bắn lại + 3 boosters on top
    // 2026-12-10 dense hard levels, measured with unlimited ducks (shots to clear, 2 runs each; chests add +2 on the way):
    //   d32 planner 5-7 / greedy 10-13 · d34 5-6 / 13-14 · d29 10-12 / 26-30 · d25 8 / 13-14 · d35 5-7 / 6-8 · d30 11-13 / 9-10
    // budget = what the planning bot needs: a player who reads the board clears it, a "biggest smash now" player runs dry
    static readonly Dictionary<int, int> HardBudget = new Dictionary<int, int> { { 32, 7 }, { 34, 7 }, { 29, 13 }, { 25, 6 }, { 35, 7 }, { 30, 7 } };   // real-budget check: 35 at 6 planner 1/3 (L1), 30 at 8 greedy 2/3 -> 7 / 7
    static readonly Dictionary<int, int> HardTrim = new Dictionary<int, int> { { 32, 3 }, { 34, 6 }, { 25, 8 }, { 35, 6 }, { 30, 2 } };   // rerun: 15 still 3/4 with 2-7 spare, 30 3/4 -> 15 -2, 30 -1
    // 2026-12-09 feedback "the shooting spots should sit in different places, not all on one row": the launch docks are
    // staggered per level - V (outer docks up), A (middle up), or a stair either way. A raised dock only moves where the water
    // is clear (no block within 62 px); otherwise it tries half the lift, then stays on the bottom row.
    static void SpreadDocks(LevelDef d, int n)
    {
        var dk = d.ducks.Where(u => !u.bait && u.y >= 780).OrderBy(u => u.x).ToList();
        if (dk.Count < 2) return;
        int pat = n % 4;
        for (int i = 0; i < dk.Count; i++)
        {
            float f = dk.Count == 1 ? 0 : i / (float)(dk.Count - 1);   // 0 left .. 1 right
            float lift = pat == 0 ? (f < 0.01f || f > 0.99f ? 120 : 0)
                       : pat == 1 ? (f > 0.01f && f < 0.99f ? 140 : 0)
                       : pat == 2 ? (1 - f) * 160
                       : f * 160;
            if (dk.Count == 2) lift = (pat % 2 == 0 ? i == 0 : i == 1) ? 130 : 0;
            foreach (var tryLift in new[] { lift, lift * 0.5f })
            {
                if (tryLift < 20) break;
                float ny = dk[i].y - tryLift;
                if (d.blocks.Any(b => Mathf.Abs(b.x - dk[i].x) < 62 && Mathf.Abs(b.y - ny) < 62)) continue;
                if (d.ducks.Any(u => u != dk[i] && Mathf.Abs(u.x - dk[i].x) < 60 && Mathf.Abs(u.y - ny) < 60)) continue;
                dk[i].y = ny; break;
            }
        }
    }
    static readonly Dictionary<int, int> ChipBump = new Dictionary<int, int> { { 7, 2 }, { 31, 2 }, { 33, 2 }, { 11, 2 }, { 19, 2 }, { 36, 2 }, { 21, 2 }, { 29, 2 }, { 16, 2 }, { 17, 2 }, { 18, 2 }, { 23, 3 } };   // 2026-12-08 feedback "hard = many hard shots, not few shots": hard cap 10 -> 14
    public static bool IsHard(int n) => n > Onboarding && n < TierOf.Length && TierOf[n] >= 2;   // milestones: the Khó / Cực khó slots
    public static bool IsSuperHard(int n) => n == 30;
    public static bool IsBoss(int n) => false;

    static System.Random rng; static int pidCounter;
    static float R() => (float)rng.NextDouble();
    static int RI(int a, int b) => rng.Next(a, b + 1);

    // ---------- builders ----------
    static BlockDef B(string t, float x, float y)
    {
        var b = new BlockDef { type = t, x = x, y = y };
        if (t == "crate" || t == "chest" || t == "stone") { b.rect = true; b.w = t == "chest" ? 50 : 36; b.h = t == "chest" ? 40 : 36; }
        else b.r = t == "ring" ? 20 : t == "tnt" || t == "bathbomb" || t == "vase" || t == "plates" ? 17 : 16;
        return b;
    }
    static IEnumerable<BlockDef> Row(string t, float x0, float y, int n, float dx) { for (int i = 0; i < n; i++) yield return B(t, x0 + i * dx, y); }
    static IEnumerable<BlockDef> Col(string t, float x, float y0, int n, float dy) { for (int i = 0; i < n; i++) yield return B(t, x, y0 + i * dy); }
    // a straight line of one-touch pieces pointing at the dock (270, 810): deg = tilt from straight up (+ = right), d0 = distance of the first piece
    static IEnumerable<BlockDef> Ray(float deg, float d0, int n) { float a = deg * Mathf.Deg2Rad; for (int i = 0; i < n; i++) { float r = d0 + i * 38; yield return B(i % 2 == 0 ? "soap" : "glass", 270 + Mathf.Sin(a) * r, 810 - Mathf.Cos(a) * r); } }
    // a thick three-wide lane of ONE kind of piece pointing at the dock: the duck down its middle touches all three columns
    static IEnumerable<BlockDef> Lane(string t, float deg, float d0, int n, float along = 40, float across = 31)
    {
        float a = deg * Mathf.Deg2Rad; var dir = new Vector2(Mathf.Sin(a), -Mathf.Cos(a)); var side = new Vector2(-dir.y, dir.x);
        // 2026-12-09: 2 columns, not 3 - one straight shot clears the whole lane (no hidden chip damage any more)
        var ts = t.Split('|');   // "soap|glass" = candy stripes, one colour per row (feedback: a one-colour tutorial column looked dull)
        for (int i = 0; i < n; i++) for (int k = 0; k < 2; k++) { var p = new Vector2(270, 810) + dir * (d0 + i * along) + side * (across * (k - 0.5f)); yield return B(ts[(i / 2) % ts.Length], p.x, p.y); }   // 40 x 31: props no longer pile into each other
    }
    static IEnumerable<BlockDef> Pile(int cols, int rows, float y0) { for (int c = 0; c < cols; c++) for (int r = 0; r < rows; r++) yield return B((c + r) % 2 == 0 ? "soap" : "glass", 270 + (c - (cols - 1) / 2f) * 36, y0 + r * 36); }
    static IEnumerable<BlockDef> Cluster(string t, float cx, float cy, int rows, int cols, float s)
    { for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) yield return B(t, cx + (c - (cols - 1) / 2f) * s, cy + (r - (rows - 1) / 2f) * s); }
    // tutorial pieces
    static IEnumerable<BlockDef> Onb1()
    {   // front row: bombs and glass from x 190 to 350, two soap rows behind (all inside one bomb's reach)
        foreach (var x in new[] { 190f, 270f, 350f }) yield return B("bathbomb", x, 520);
        foreach (var x in new[] { 230f, 310f }) yield return B("glass", x, 520);
        foreach (var y in new[] { 485f, 450f }) for (int i = 0; i < 5; i++) yield return B("soap", 190 + i * 40, y);
    }
    static IEnumerable<BlockDef> Pile(float x, float y)
    {   // one bath bomb at the front with five props hugging it: any hit clears the pile
        yield return B("bathbomb", x, y + 10);
        yield return B("glass", x - 40, y + 10); yield return B("glass", x + 40, y + 10);
        yield return B("soap", x - 20, y - 28); yield return B("soap", x + 20, y - 28); yield return B("soap", x, y - 62);
    }
    static BlockDef LZ(float x, float y, string dir) => new BlockDef { type = "laser", x = x, y = y, r = 16, dir = dir };
    static IEnumerable<BlockDef> Plank(float x, float y, float w, float h = 34)
    {
        int pid = pidCounter++;
        yield return new BlockDef { type = "plank", x = x, y = y, rect = true, w = w, h = h, pid = pid };
        yield return new BlockDef { type = "screw", x = x - w / 2 + 16, y = y, r = 12, pid = pid };
        yield return new BlockDef { type = "screw", x = x + w / 2 - 16, y = y, r = 12, pid = pid };
    }
    static BlockDef Boss(float x, float y, int hp, float amp, float speed) => new BlockDef { type = "boss", x = x, y = y, r = 58, hp = hp, mvAmp = amp, mvSpeed = speed };

    static readonly Dictionary<char, Color> PAL = new Dictionary<char, Color>
    {
        // plain basic colours, calm (no neon); blue is a deep navy so it never melts into the blue water
        { 'Y', Hex("f7cf3c") }, { 'O', Hex("f28a24") }, { 'K', Hex("2e2e3a") }, { 'W', Hex("f7f5f0") }, { 'R', Hex("e23c3c") },
        { 'P', Hex("f49ac1") }, { 'G', Hex("43b04a") }, { 'B', Hex("1d3a8f") }, { 'D', Hex("b8312f") }, { 'N', Hex("8c5a2e") },
    };
    static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }

    static IEnumerable<BlockDef> PixelArt(string[] rows, float cx, float cy, float cell)
    {
        int h = rows.Length, w = 0; foreach (var r in rows) w = Mathf.Max(w, r.Length);
        for (int y = 0; y < h; y++)
            for (int x = 0; x < rows[y].Length; x++)
                if (PAL.TryGetValue(rows[y][x], out var c))
                    yield return new BlockDef { type = "pixel", rect = true, w = cell - 2, h = cell - 2, color = c, x = cx + (x - (w - 1) / 2f) * cell, y = cy + (y - (h - 1) / 2f) * cell };
    }

    // tray icon: the pixel duck re-coloured per kind, smoothed like the other icons
    public static Texture2D DuckIcon(Color body)
    {
        var rows = ART_DUCK; int h = rows.Length, w = 0; foreach (var r in rows) w = Mathf.Max(w, r.Length);
        var src = new Color[w * h];
        for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
            {
                char ch = x < rows[y].Length ? rows[y][x] : '.';
                Color c = ch == 'Y' ? body : PAL.TryGetValue(ch, out var pc) ? pc : new Color(0, 0, 0, 0);
                src[(h - 1 - y) * w + x] = c;
            }
        return UIKit.SmoothPixels(src, w, h, 8);
    }

    static readonly string[] ART_DUCK = {
        ".....YYYY.....", "....YYYYYY....", "...YYYYWKYY...", "...YYYYKKYYOO.", "...YYYYYYYOOOO", "....YYYYYY.OO.",
        "..Y..YYYY.....", ".YYYYYYYYYYY..", "YYYYYYYYYYYYY.", "YYYYYYYYYYYYY.", ".YYYYYYYYYYY..", "..YYYYYYYYY..." };
    static readonly string[] ART_HEART = { ".DD...DD.", "DRRD.DRRD", "DRWRDRRRD", "DWRRRRRRD", "DRRRRRRRD", ".DRRRRRD.", "..DRRRD..", "...DRD...", "....D...." };
    static readonly string[] ART_STRAW = { "...GGGG...", "..GGGGGG..", ".RRRRRRRR.", "RRWRRRRWRR", "RRRRRWRRRR", "RWRRRRRRWR", ".RRRWRRRR.", "..RRRRRR..", "...RRRR..." };
    // original simple pixel pictures (album collection)
    static readonly string[] ART_STAR = { "....Y....", "...YYY...", "...YOY...", "YYYYYYYYY", ".YYYYYYY.", "..YYYYY..", ".YYYYYYY.", ".YY...YY.", "YY.....YY" };
    static readonly string[] ART_FLOWER = { "..PP.PP..", ".PPPPPPP.", "PPPYYYPPP", ".PPYOYPP.", "PPPYYYPPP", ".PPPPPPP.", "..PP.PP..", "....G....", "..GGG....", "....GGG..", "....G...." };
    static readonly string[] ART_MUSH = { "...RRRR...", ".RRWRRWRR.", "RRRRRRRRRR", "RWRRRRRRWR", "RRRRRRRRRR", "..WWWWWW..", "...WKWK...", "...WWWW...", "...WWWW..." };
    static readonly string[] ART_SUN = { "Y...Y...Y", ".Y.OOO.Y.", "..OOOOO..", ".OOYYYOO.", "YOOYYYOOY", ".OOYYYOO.", "..OOOOO..", ".Y.OOO.Y.", "Y...Y...Y" };
    static readonly string[] ART_APPLE = { "....N....", "....NGG..", "..RR.RR..", ".RRRRRRR.", "RRWRRRRRR", "RWRRRRRRR", "RRRRRRRRR", ".RRRRRRR.", "..RR.RR.." };
    static readonly string[] ART_BOAT = { ".....W.....", ".....WW....", ".....WWW...", ".....WWWW..", ".....N.....", "NNNNNNNNNNN", ".NNNNNNNNN.", "..BBBBBBB..", "BBB.BBB.BBB" };
    static readonly string[] ART_CAT = { "K.........K", "KK.......KK", "KOK.....KOK", "KOOOOOOOOOK", "KOGKOOOGKOK", "KOOOOOOOOOK", "KOOOOPOOOOK", ".KOOOOOOOK.", "..KKKKKKK.." };
    static readonly string[] ART_RAINBOW = { "...RRRRRR...", ".RROOOOOORR.", "ROOYYYYYYOOR", "ROYGGGGGGYOR", "OYGBBBBBBGYO", "YGB......BGY", "GB........BG" };
    static readonly string[] ART_FISH = { "....BBB.....", "..BBBBBBB..B", ".BBWKBBBBBBB", "BBBKKBBBBBB.", ".BBBBBBBBBBB", "..BBBBBBB..B", "....BBB....." };

    static BumperDef BumperL(float y, float h = 140) => new BumperDef { x = 32, y = y, w = 12, h = h };
    static BumperDef BumperR(float y, float h = 140) => new BumperDef { x = 496, y = y, w = 12, h = h };

    // Move budgets from smart-bot runs (dock + kind choice, unlimited moves, 5 runs/level), set by TIER and with
    // no refunds in play any more (bumps, coins, chests and combos no longer give moves):
    //   Dễ = worst bot run + 2 · Vừa = median + 2 · Khó = median + 1 · Cực khó = median + 0-1 (every shot must count)
    // 2026-12-07: cap Khó/Cực khó at 10 ducks, others at 12; 10, 20, 22, 25 thinned, chests (+2 ducks) inside 20/25/30;
    // real-budget bot runs after that: 10 wins in 5-7 (one bad 0/1), 20 in 5-8, 22 in 4-6, 30 in 6-10 -> budgets / pars below
    static readonly Dictionary<int, int> MovesTable = new Dictionary<int, int>
    {
        { 1, 3 }, { 2, 3 }, { 3, 4 }, { 4, 5 }, { 5, 5 },
        // 6-30 measured (best-play bot, 4-5 runs each); spare shots shrink as the game goes on
        // 2026-12-04 re-run: 12, 23, 28 (Medium) were as tight as Hard levels -> median bot run + 2;
        // 22, 29 (Hard) left no spare shot at all -> +1; 20, 25 (Extreme) the bot lost 3/3 -> +1, and on 2026-12-06 still 0/3 with 6-12 items left -> +2 more (a wall here loses players); 24 (Hard) 1/3 with 6 left -> +1; 15 redesigned (doors face the launcher, bot 4/4 in 8-9 shots) -> 10; unlimited-duck runs: 20 needs 13-16, 30 needs 9-14 -> 12 / 11; same runs: 22 needs 11-13 -> 12, 25 needs 11 -> 11, and the 3-star pars of 22/24/25/29 sat below the best bot run (3 stars impossible) -> best run / median; full sweep later lost 24 with 6 left at 8 shots, unlimited runs 4-15 -> 9; 8 cleared in 4 shots 5/5 -> 7 ducks, pars (4,5); 13 always 3 shots, 19 2-3, 21 always 2 -> 3-star pars were free: 13 (3,4) 7 ducks, 19 (3,4), 21 (2,3) 5 ducks; second pass: 16 always 3 and 18 always 4-5 (3-star par below best run) -> (3,4) / (4,5) + 6 ducks for 18; 11 mostly 2 -> (3,4)
        // 2026-12-08 hook pass (7, 8, 12, 13, 21, 23 rebuilt round a chain payoff; 27 lightened; 15/26 kept, budget tightened): bot medians 4, 3, 2, 2, 3, 3, 4 / 5, 4
        // 2026-12-08 full sweep: 18 (d27) lost 2/3 with 3 left at 6 -> 7; 29 (d22, Easy) lost 1/3 with 1 left at 9 -> 10
        // 2026-12-08 pass 2: 30 got a left-pipe bomb fuse into the fort laser (bot 8/8 in 2-7, median 4-5, was 1/3) -> 6 ducks so the finale stays tight; 9 (d24) lost 1/4 at 9 -> 10
        // 2026-12-08 pass 3: 28's fuse fixed (a bomb sat off-grid); a flat side shot now clears 70-76% (the bot's angled search misses it and still needs 3) -> 6 ducks; 26 (d18) lighter front: 84% first shot, 3-4 -> par (3,4), 7 ducks
        // 2026-12-08 pass 5: 21 (d29, Hard) lost 1/3 with 1 left at 8 -> 9
        // 2026-12-08 booster pass: hard levels got a stone vault (the "1 left" spot) - bot lost 3/4 on 10 and 15, 2/4 on 21, nearly always with 1 piece left -> +1 duck each (15, 26, 29; 26 +3 after 1/6 and 2/6 reruns) so it is ~half wins, half near-misses
        // 2026-12-08 sweep 5: 18 (d27, Medium) lost 1/3 with 3 left at 7 -> 8; 27 (d23, Easy) used all 6 -> 7
        // 2026-12-08 variety pass: the corner vault on every Khó level is gone - each hard level now has its own twist
        // (d15 hanging shelf over the forts, d26 a laser under the stone lid, d29 a rack of bait ducks, d25 a river along the top);
        // unlimited-duck bot runs: d15 8-19 (it stalls on the two front vases - a straight shot for a player), d26 3-5, d29 4-6, d25 7-8 -> 26: 7, 29: 8; real-budget sweep then lost the first Khó (d15) 3/3 with 1-9 left -> front-row bath bomb + 8 ducks, par (6, 7)
                // 2026-12-08 "hard levels still not hard" pass: tougher layouts (d26 laser behind stones, no free bomb duck, half right fuse;
        // d29 plates pile; d25 plates side piles + stone guards), unlimited bot runs d26 3-7, d29 6-10, d25 5-10 -> budgets at about the median
        // 2026-12-08 sweep 6 (all 30 at real budget, all won but 30): 13 (d10, Vừa) won in 3-5 of 9-10 every run -> 6 ducks, par (3, 4) (was 5, 7) so a Vừa level has tension; 7 (d7) varies 4-12, kept
        // 2026-12-08 whirl pass: d25's centred whirl blocked the fort door (bot 0/6 at 9) -> whirl off-centre, bath bombs replace the side stones and sit inside the fort, 10 ducks
        { 6, 7 }, { 7, 10 }, { 8, 6 }, { 9, 5 }, { 10, 6 }, { 11, 10 }, { 12, 6 }, { 13, 9 }, { 14, 6 }, { 15, 8 },
        { 16, 5 }, { 17, 8 }, { 18, 10 }, { 19, 10 }, { 20, 9 }, { 21, 7 }, { 22, 10 }, { 23, 7 }, { 24, 10 }, { 25, 10 },
        { 26, 6 }, { 27, 8 }, { 28, 5 }, { 29, 14 }, { 30, 6 },   // 29 (slot 21): noisy bot 1/3 at 10 (lost with 5-7 in the fort) -> 11
        // 2026-12-08 skill pass (bot with +-1.5 deg aim noise, unlimited ducks): d31 4-5, d32 13-14 (perfect aim 12), d33 3, d34 14+ (perfect aim 5)
        { 31, 8 }, { 32, 9 }, { 33, 8 }, { 34, 14 }, { 35, 12 }, { 36, 7 }, { 37, 9 }, { 38, 8 },   // 2026-12-10: planning bot lost the gate lesson with 1-5 left at 9 ducks   // real budget, +-1 deg aim noise: 13 lost with 2 left, 11 lost with 4 left -> 14 each
    };
    // (3-star par, 2-star par) in shots: ~best bot run / median bot run (clamped to the budget)
    static readonly Dictionary<int, (int, int)> ParTable = new Dictionary<int, (int, int)>
    {
        { 1, (1, 2) }, { 2, (1, 2) }, { 3, (2, 3) }, { 4, (3, 4) }, { 5, (3, 4) },
        { 6, (2, 3) }, { 7, (4, 5) }, { 8, (2, 3) }, { 9, (2, 3) }, { 10, (3, 4) }, { 11, (3, 4) }, { 12, (2, 3) }, { 13, (2, 3) },
        { 14, (2, 3) }, { 15, (6, 7) }, { 16, (3, 4) }, { 17, (4, 5) }, { 18, (3, 4) }, { 19, (3, 4) }, { 20, (5, 6) }, { 21, (3, 4) },
        { 22, (4, 6) }, { 23, (3, 3) }, { 24, (5, 7) }, { 25, (7, 9) }, { 26, (4, 5) }, { 27, (4, 5) }, { 28, (2, 3) }, { 29, (7, 9) }, { 30, (3, 5) },
        { 31, (4, 6) }, { 32, (5, 8) }, { 33, (4, 6) }, { 34, (8, 12) }, { 35, (7, 11) }, { 36, (3, 5) }, { 37, (3, 4) }, { 38, (5, 7) },
    };

    static LevelDef L(int moves, string hint, params (float x, float y, string k)[] ducks)
    {
        var d = new LevelDef { moves = moves, hint = hint };
        foreach (var t in ducks) d.ducks.Add(new DuckDef(t.x, t.y, t.k ?? "normal"));
        return d;
    }

    static string RandKind() { float p = R(); return p < 0.55f ? "normal" : p < 0.7f ? "heavy" : p < 0.85f ? "bomb" : "zap"; }

    public static LevelDef Get(int n)
    {
        if (mechIntro == null && !mechScanning) IntroducesMechanic(Onboarding + 1);   // scan first: it builds every level and would clobber rng mid-build
        int dn = Design(n);   // the layout to build; n stays the map slot (tier, unlocks, saves)
        rng = new System.Random(dn * 7919 + 3); pidCounter = 0;
        if (n == TestLevel) return Test();
        if (n >= SmashLevel) return Smash(n - SmashLevel + 1);
        LevelDef d;
        switch (n)
        {
            // ======== ONBOARDING: one new kind of breakable per level ========
            // Tutorial: NO skill, but a curve. Each light band on the water is ONE lane of pieces and ONE shot
            // (the assist bends the shot down the lane nearest to the aim). 1 lane -> slanted lane -> 2 -> 3 lanes -> bath-bomb piles.
            case 1:   // 1 shot: straight up
                d = L(3, "Kéo ra sau, thả để bắn", (270, 810, null));
                d.blocks.AddRange(Lane("soap|glass", 0, 200, 10));
                break;
            case 2:   // 1 shot: the lane leans, so the aim has to turn
                d = L(3, "Ngắm theo dải sáng nghiêng", (270, 810, null));
                d.blocks.AddRange(Lane("glass|soap", -14, 190, 11));
                break;
            case 3:   // 2 shots: two lanes, two colours
                d = L(4, "Hai dải sáng: mỗi phát ăn một dải", (270, 810, null));
                d.blocks.AddRange(Lane("soap|glass", -22, 200, 8));
                d.blocks.AddRange(Lane("glass|soap", 22, 200, 8));
                break;
            case 4:   // 3 shots: a fan of three lanes
                d = L(5, "Ba dải, ba phát: dọn từng dải", (270, 810, null));
                d.blocks.AddRange(Lane("glass|soap", -30, 210, 6));
                d.blocks.AddRange(Lane("soap|glass", 0, 210, 7));
                d.blocks.AddRange(Lane("glass|soap", 30, 210, 6));
                break;
            case 5:   // 3 shots: the first special piece - a bath bomb blows up its whole pile
                d = L(5, "Bom tắm nổ tung cả cụm!", (270, 810, null));
                d.blocks.AddRange(Pile(105f, 480f)); d.blocks.AddRange(Pile(435f, 480f));
                d.blocks.AddRange(Lane("soap|glass", 0, 230, 6));
                break;
            default:
                if (n > Onboarding && n <= Count) { d = Puzzle(dn); break; }   // hand-designed campaign levels (LevelPuzzles.cs)
                d = IsHard(n) ? HardLevel(n) : Procedural(n);
                break;
        }
        if (n <= Onboarding) d.bumpers.Clear();   // tutorial: no bumpers
        // drifting gold coin removed (playtest: the moving gold block was a distraction)
        d.boss = false; d.hard = IsHard(n);
        // unlock levels gift one special by transforming a plain duck: make sure there is one
        if (NewSpecialAt(n) != null && !d.ducks.Exists(x => x.kind == "normal") && d.ducks.Count > 0) d.ducks[d.ducks.Count - 1].kind = "normal";
        if (n > Onboarding && !IsSandbox(n)) d.moves += 1;   // playtest feedback: too hard -> one more move everywhere after the tutorial
        // final move budgets, tuned with bot runs (random aim vs. hint-search aim): normal levels leave ~2 spare
        // moves over a random player, hard ones about none - you have to find the key shot
        if (MovesTable.TryGetValue(dn, out var mv)) d.moves = mv;
        // campaign 6-30: the tier IS the spare-shot count over the median bot run, so every tier feels different:
        // Dễ +3 · Vừa +2 · Khó +1 · Cực khó +0 (every shot must count)
        if (n > Onboarding && n <= Count && ParTable.TryGetValue(dn, out var pt)) d.moves = Mathf.Max(d.moves, pt.Item2 + SpareFor(Tier(n)));   // never tighter than the measured budget
        d.moves = Mathf.Max(3, d.moves);
        // hard cap (design rule, 2026-12-07): Khó / Cực khó never more than 10 ducks, every other level at most 12;
        // the layouts were thinned so the measured bot runs fit inside it
        // 2026-12-09: no specials hatch mid-level and no streak gifts any more (fixed duck line) - the budgets were measured with them
        if (n > Onboarding && n <= Count) d.moves += 2;
        // 2026-12-09: the hidden row-clear chip damage is gone (blocks only break when touched) - these designs were measured with it
        if (n > Onboarding && n <= Count && ChipBump.TryGetValue(dn, out var cb)) d.moves += cb;
        // 2026-12-09 "hard levels are not really hard": the Khó levels the bot cleared with ducks to spare lose them
        if (n > Onboarding && n <= Count && HardTrim.TryGetValue(dn, out var ht)) d.moves -= ht;
        if (n > Onboarding && n <= Count) SpreadDocks(d, n);
        // 2026-12-09 feedback "hard levels = skill, not walls" (Duckies-Pop style: after its first levels almost no unbreakable
        // walls, difficulty comes from tough breakables and trick shots): in Khó / Cực khó levels the stone rims become a
        // checker of 2-hit crates - every gap is a narrow entry or a bank lane, nothing is a dead wall
        // 2026-12-09 second "hard levels still not hard" pass: tougher breakables, not walls. In Khó every third open
        // 1-hit piece (soap/glass) becomes a 2-hit vase, in Cực khó every second one, and half the Cực khó vases become
        // 3-hit plates. Pieces next to stone (cup / vault / fort cells) stay 1-hit: a 2-hit piece at the back of a cup
        // can't be hit twice.
        // 2026-12-10 "hard levels to a new level - more skill, more to interact with, fewer special ducks": every empty cell
        // of the play field gets a piece (55% Khó / 70% Cực khó; every 9th a bath bomb that blows its neighbours = a skill
        // target), and the duck line keeps at most one special in Khó, none in Cực khó
        if (n > Onboarding && n <= Count && Tier(n) >= 2) { Densify(d, Tier(n)); LimitSpecials(d, Tier(n)); }
        if (n > Onboarding && n <= Count && Tier(n) >= 2) ToughenPieces(d, Tier(n));
        if (n > Onboarding && n <= Count && Tier(n) >= 2)
            for (int i = d.blocks.Count - 1; i >= 0; i--)
            {
                var b = d.blocks[i]; if (b.type != "stone") continue;
                int gx = Mathf.RoundToInt(b.x / 40f), gy = Mathf.RoundToInt(b.y / 40f);
                if (((gx + gy) & 1) == 0) b.type = "crate"; else d.blocks.RemoveAt(i);
            }
        if (n > Onboarding && n <= Count) d.moves = Mathf.Min(d.moves, Tier(n) >= 2 ? MaxMovesHard : MaxMoves);
        if (n > Onboarding && n <= Count && Tier(n) >= 2 && HardBudget.TryGetValue(dn, out var hb)) d.moves = hb;
        if (ParTable.TryGetValue(dn, out var par)) { d.par3 = par.Item1; d.par2 = par.Item2; }
        else { d.par3 = Mathf.CeilToInt(d.moves * 0.65f); d.par2 = Mathf.CeilToInt(d.moves * 0.85f); }   // hard levels + sandboxes
        if (n > Onboarding && n <= Count && Tier(n) == 0) { d.par3++; d.par2++; }   // easy levels hand out stars a bit more freely
        d.par3 = Mathf.Min(d.par3, d.moves); d.par2 = Mathf.Clamp(d.par2, d.par3, d.moves);
        return d;
    }

    // Test level: a dense cookie field so big combos (10 / 16 / 25) are easy to reach,
    // plus one rocket and one rainbow duck to try right away.
    static LevelDef Test()
    {
        var d = L(12, "Thử vịt đặc biệt: phá 10/16/25 món!",
            (150, 800, null), (270, 820, "rocket"), (390, 800, null), (200, 700, null), (340, 700, "rainbow"));
        d.blocks.AddRange(Cluster("cookie", 270, 250, 4, 11, 38));
        d.blocks.Add(B("tnt", 110, 345)); d.blocks.Add(B("tnt", 430, 345));
        d.blocks.AddRange(Row("cookie", 148, 345, 7, 40));
        d.blocks.Add(LZ(70, 395, "h")); d.blocks.AddRange(Row("crate", 110, 395, 10, 40));
        d.blocks.AddRange(Cluster("cookie", 270, 470, 2, 9, 38));
        d.blocks.Add(B("stone", 130, 560)); d.blocks.Add(B("stone", 410, 560)); d.blocks.Add(B("chest", 270, 560));
        d.bumpers.Add(BumperL(600)); d.bumpers.Add(BumperR(600));
        return d;
    }

    // ================= "PHÁ ĐỒ" destruction levels =================
    // breakables: glass (shatters), vase (2 hits), soap (bubbles), plates (stack, 3 hits), bathbomb (fizz blast),
    // domino (topples its whole chain), shelf (break both legs -> everything on it crashes down)
    static BlockDef Dom(float x, float y, bool vertical, int chain) =>
        new BlockDef { type = "domino", x = x, y = y, rect = true, w = vertical ? 10 : 32, h = vertical ? 32 : 10, pid = 1000 + chain };
    static IEnumerable<BlockDef> Shelf(float x, float y, float w, params string[] items)
    {
        int pid = pidCounter++;
        yield return new BlockDef { type = "plank", x = x, y = y, rect = true, w = w, h = 40, pid = pid, shelf = true };
        yield return new BlockDef { type = "screw", x = x - w / 2 + 16, y = y, r = 12, pid = pid };
        yield return new BlockDef { type = "screw", x = x + w / 2 - 16, y = y, r = 12, pid = pid };
        float x0 = x - w / 2 + 60, step = (w - 120) / Mathf.Max(1, items.Length - 1);
        for (int i = 0; i < items.Length; i++) yield return B(items[i], x0 + i * step, y);
    }

    static LevelDef Smash(int k)
    {
        LevelDef d;
        switch (k)
        {
            case 1:
                d = L(10, "Gãy 2 chân kệ → cả kệ đổ!", (150, 810, null), (270, 810, null), (390, 810, null));
                d.blocks.AddRange(Shelf(270, 230, 420, "glass", "vase", "glass", "vase", "glass", "vase", "glass", "vase"));
                d.blocks.AddRange(Row("soap", 70, 320, 11, 40)); d.blocks.AddRange(Row("soap", 70, 360, 11, 40));
                foreach (var x in new[] { 110, 190, 270, 350, 430 }) d.blocks.Add(B("plates", x, 440));
                d.blocks.Add(B("bathbomb", 150, 520)); d.blocks.Add(B("bathbomb", 390, 520));
                d.blocks.AddRange(Row("glass", 190, 520, 4, 54));
                d.bumpers.Add(BumperL(600)); d.bumpers.Add(BumperR(600));
                break;
            case 2:
                d = L(8, "Đổ 1 domino, đổ cả dây!", (150, 810, null), (270, 810, null), (390, 810, null));
                d.blocks.AddRange(Cluster("glass", 270, 215, 2, 10, 40));
                for (int i = 0; i < 20; i++) d.blocks.Add(Dom(60 + i * 22, 300, true, 0));
                for (int i = 1; i <= 5; i++) d.blocks.Add(Dom(482, 300 + i * 22, false, 0));
                for (int i = 0; i < 19; i++) d.blocks.Add(Dom(460 - i * 22, 430, true, 0));
                d.blocks.AddRange(Row("vase", 70, 365, 10, 40));
                d.blocks.Add(B("bathbomb", 62, 478));
                d.blocks.AddRange(Row("soap", 110, 500, 10, 40)); d.blocks.AddRange(Row("soap", 110, 540, 10, 40));
                break;
            default:
                d = L(11, "Tổng vệ sinh: phá sạch!", (130, 815, null), (230, 815, "heavy"), (330, 815, null), (430, 815, null));
                d.blocks.AddRange(Shelf(270, 210, 440, "vase", "glass", "glass", "vase", "glass", "glass", "vase", "glass"));
                for (int i = 0; i < 7; i++) d.blocks.Add(B("plates", 90 + i * 60, 295));
                for (int i = 0; i < 20; i++) d.blocks.Add(Dom(60 + i * 22, 355, true, 1));
                d.blocks.AddRange(Cluster("soap", 270, 450, 3, 11, 40));
                foreach (var x in new[] { 110, 270, 430 }) d.blocks.Add(B("bathbomb", x, 545));
                d.blocks.AddRange(Row("glass", 150, 545, 2, 60)); d.blocks.AddRange(Row("glass", 330, 545, 2, 60));
                d.blocks.AddRange(Row("glass", 110, 600, 9, 40));
                d.bumpers.Add(BumperL(640)); d.bumpers.Add(BumperR(640));
                break;
        }
        return d;
    }

    // ---------- destruction "modules" stacked top-to-bottom for levels 14-25 ----------
    static string PropKind() { float p = R(); return p < 0.42f ? "glass" : p < 0.75f ? "soap" : "vase"; }
    static string[] ShelfItems(int w) { int k = Mathf.Min(RI(6, 8), (w - 120) / 36 + 1); var a = new string[k]; for (int i = 0; i < k; i++) a[i] = R() < 0.6f ? "glass" : "vase"; return a; }

    static float AddModule(LevelDef d, float y, bool allowArt)
    {
        float p = R();
        if (p < 0.28f)
        {   // 1-2 full rows of mixed props (line clears!)
            int rows = RI(1, 2);
            for (int r = 0; r < rows; r++, y += 40) { string k = PropKind(); for (int i = 0; i < 11; i++) d.blocks.Add(B(R() < 0.75f ? k : PropKind(), 70 + i * 40, y)); }
            return y + 6;
        }
        if (p < 0.46f) { int w = RI(10, 14) * 30; d.blocks.AddRange(Shelf(270, y + 8, w, ShelfItems(w))); return y + 72; }
        if (p < 0.62f && !d.blocks.Exists(x => x.type == "domino"))   // at most one domino run per level (more = everything chain-clears)
        {   // domino run ending in a bath bomb
            int ch = RI(1, 999); bool rev = R() < 0.5f;
            for (int i = 0; i < 19; i++) d.blocks.Add(Dom(rev ? 478 - i * 22 : 60 + i * 22, y + 6, true, ch));
            d.blocks.Add(B("bathbomb", rev ? 52 : 488, y + 6));
            return y + 56;
        }
        if (p < 0.76f) { for (int i = 0; i < 7; i++) d.blocks.Add(B("plates", 90 + i * 60, y)); return y + 48; }
        if (p < 0.86f && allowArt && d.art == null && y < 400)
        {   // small pixel picture (album)
            bool heart = R() < 0.5f;
            d.blocks.AddRange(PixelArt(heart ? ART_HEART : ART_STRAW, 270, y + 96, 22)); d.art = heart ? "heart" : "straw";
            return y + 214;
        }
        // hazard row: glass with stones, bath bombs, a laser
        for (int i = 0; i < 11; i++)
        {
            float q = R(), x = 70 + i * 40;
            d.blocks.Add(q < 0.12f ? B("stone", x, y) : q < 0.26f ? B("bathbomb", x, y) : q < 0.31f ? LZ(x, y, R() < 0.5f ? "h" : "v") : B("glass", x, y));
        }
        return y + 44;
    }

    // ---------- shape layouts: each level gets a recognisable silhouette on an 11-column grid ----------
    // outer layer = tougher props (vases), core = bath bomb payoff, fortress = stone walls with one gap
    static readonly string[] SHAPES = { "diamond", "columns", "ring", "checker", "arrow", "xcross", "fortress" };
    static void ShapeLayout(LevelDef d, string shape, float y0, int rows)
    {
        float cr = (rows - 1) / 2f;
        for (int r = 0; r < rows; r++)
            for (int c = 0; c < 11; c++)
            {
                float dx = Mathf.Abs(c - 5) / 5f, dy = rows > 1 ? Mathf.Abs(r - cr) / Mathf.Max(0.5f, cr) : 0;
                bool on; string t;
                switch (shape)
                {
                    case "diamond": on = dx + dy <= 1.05f; t = dx + dy > 0.72f ? "vase" : dx + dy < 0.22f ? "bathbomb" : PropKind(); break;
                    case "ring": { float e = dx * dx + dy * dy; on = e <= 1.08f && e >= 0.28f; t = e > 0.72f ? "vase" : PropKind(); break; }
                    case "checker": on = (c + r) % 2 == 0; t = r % 2 == 0 ? "soap" : "glass"; break;
                    case "columns": on = c % 3 != 1; t = r == rows - 1 ? "plates" : c % 3 == 0 ? "glass" : "soap"; break;
                    case "arrow": on = dx <= 1.02f - r / (float)Mathf.Max(1, rows - 1) * 0.92f; t = r == 0 ? "vase" : r == rows - 1 ? "bathbomb" : PropKind(); break;
                    case "xcross":
                    {
                        float k = Mathf.Abs(Mathf.Abs(c - 5) - Mathf.Abs(r - cr) * 5f / Mathf.Max(1f, cr));
                        on = k <= 0.8f; t = Mathf.Abs(c - 5) < 0.5f && Mathf.Abs(r - cr) < 0.6f ? "bathbomb" : "glass"; break;
                    }
                    default:   // fortress
                    {
                        bool edge = c >= 1 && c <= 9 && (r == 0 || r == rows - 1 || c == 1 || c == 9);
                        bool inside = c > 1 && c < 9 && r > 0 && r < rows - 1;
                        bool gap = r == rows - 1 && c >= 4 && c <= 6;
                        on = (edge && !gap) || inside;
                        t = edge ? "stone" : (c == 5 && Mathf.Abs(r - cr) < 0.6f ? "bathbomb" : PropKind());
                        break;
                    }
                }
                if (on) d.blocks.Add(B(t, 70 + c * 40, y0 + r * 40));
            }
    }

    // a golden cookie (+1 move) gliding left-right across an empty lane: a timing shot worth taking
    static void AddDriftingGold(LevelDef d, int n)
    {
        for (float y = 172; y <= 186; y += 2)   // along the far wall, behind the pile: reachable through gaps or off a bank
        {
            bool clear = true;
            foreach (var b in d.blocks) { float ext = b.rect ? b.h * 0.5f : b.r; if (Mathf.Abs(b.y - y) < ext + 26) { clear = false; break; } }
            if (!clear) continue;
            var g = B("gold", 270, y); g.mvAmp = 200; g.mvSpeed = 0.8f + (n % 3) * 0.15f;
            d.blocks.Add(g); return;
        }
    }

    // put a whirlpool in the most open stretch of water between the pile and the ducks
    static void PlaceWhirl(LevelDef d, float r)
    {
        Vector2 best = Vector2.zero; float bestGap = 0;
        for (float y = 520; y <= 690; y += 15)
            for (float x = 120; x <= 420; x += 15)
            {
                float gap = 9999;
                foreach (var b in d.blocks) { float ext = b.rect ? Mathf.Max(b.w, b.h) * 0.6f : b.r; gap = Mathf.Min(gap, Vector2.Distance(new Vector2(x, y), new Vector2(b.x, b.y)) - ext); }
                foreach (var k in d.ducks) gap = Mathf.Min(gap, Vector2.Distance(new Vector2(x, y), new Vector2(k.x, k.y)) - 40);
                gap += -Mathf.Abs(x - 270) * 0.05f;   // slight preference for the middle lane
                if (gap > bestGap) { bestGap = gap; best = new Vector2(x, y); }
            }
        if (bestGap >= 50) d.whirls.Add(new Vector3(best.x, best.y, Mathf.Min(r, bestGap - 4)));   // never overlaps a block or a duck
    }

    static LevelDef Procedural(int n)
    {
        var d = new LevelDef { moves = 5 + n / 10 };   // bot tests: random aim cleared 14-24 in 3-6 shots, 9 moves made 3 stars free
        float y = 205; int guard = 0;
        string pic = n == 14 ? "flower" : n == 16 ? "mush" : n == 17 ? "sun" : n == 18 ? "apple" : n == 19 ? "boat"
                   : n == 21 ? "cat" : n == 22 ? "rainbow" : n == 23 ? "heart" : n == 24 ? "duck"
                   : n == 26 ? "star" : n == 27 ? "mush" : n == 28 ? "fish" : n == 29 ? "apple" : null;
        if (pic != null)
        {   // picture on top (looks great + goes into the album), destruction modules underneath
            var rows = ArtRows(pic); int w = 0; foreach (var r in rows) w = Mathf.Max(w, r.Length);
            float cell = Mathf.Min(28f, Mathf.Min(250f / rows.Length, 430f / w));
            d.blocks.AddRange(PixelArt(rows, 270, y + rows.Length * cell / 2f, cell)); d.art = pic;
            y += rows.Length * cell + 24;
        }
        {
            int rows = Mathf.Clamp((int)((640f - y) / 40f), 3, 9);
            ShapeLayout(d, SHAPES[n % SHAPES.Length], y + 18, rows); y += rows * 40 + 24;
        }
        while (y < 560 && guard++ < 10) y = AddModule(d, y, false);
        // difficulty ramp: later levels turn a growing share of one-hit props into 2-3 hit ones (fewer free chain clears)
        float tough = Mathf.Clamp((n - 12) * 0.025f, 0f, 0.35f);
        foreach (var b in d.blocks)
            if ((b.type == "glass" || b.type == "soap") && R() < tough) { bool pl = R() < 0.35f; b.type = pl ? "plates" : "vase"; b.r = 17; }
        // from level 23: some props are frozen in ice (first hit cracks the shell, second smashes)
        if (n >= 23)
        {
            float ice = n >= 27 ? 0.45f : 0.3f;
            foreach (var b in d.blocks) if ((b.type == "glass" || b.type == "soap") && R() < ice) { b.type = "ice"; b.r = 16; }
            int have = d.blocks.Count(b => b.type == "ice");
            foreach (var b in d.blocks)   // at least 4 per level so the mechanic always shows up
            {
                if (have >= 4) break;
                if (b.type == "vase" || b.type == "plates" || b.type == "glass" || b.type == "soap") { b.type = "ice"; b.r = 16; have++; }
            }
        }
        foreach (var b in d.blocks) if (b.type == "plank") d.moves++;   // each shelf needs extra shots for its legs
        if (R() < 0.6f) d.blocks.Add(B("chest", RI(130, 410), Mathf.Min(y + 30, 660)));
        if (n >= 17)
        {   // float rings in open water: knock one into the pile and it bulldozes through
            d.blocks.Add(B("ring", 110, Mathf.Min(y + 90, 690)));
            if (n >= 21) d.blocks.Add(B("ring", 430, Mathf.Min(y + 90, 690)));
            if (n == 17) d.hint = "Phao: bắn trúng thì trượt, húc vỡ đồ!";
        }
        if (R() < 0.5f) { d.bumpers.Add(BumperL(680)); d.bumpers.Add(BumperR(680)); }
        int nd = RI(3, 4);
        var spots = new[] { (150f, 800f), (270f, 800f), (390f, 800f), (270f, 710f) };
        for (int i = 0; i < nd; i++) d.ducks.Add(new DuckDef(spots[i].Item1, spots[i].Item2, RandKind()));
        return d;
    }

    // finale: the Cookie King drifts across the top of the tub (24 hp, max 4 damage per hit) behind a guarded pile
    static LevelDef BossLevel()
    {
        var d = new LevelDef { moves = 12, hint = "TRÙM CUỐI: hạ Vua Bánh Quy và phá sạch bồn!" };
        d.blocks.Add(Boss(270, 285, 24, 150, 0.7f));
        float y = 420; int guard = 0;
        while (y < 590 && guard++ < 10) y = AddModule(d, y, false);
        for (int i = 0; i < 11; i++) { float q = R(); d.blocks.Add(B(q < 0.22f ? "stone" : q < 0.4f ? "bathbomb" : PropKind(), 70 + i * 40, Mathf.Max(y + 10, 620))); }
        d.blocks.Add(B("ring", 110, 700)); d.blocks.Add(B("ring", 430, 700));
        d.ducks.Add(new DuckDef(150, 810, "heavy")); d.ducks.Add(new DuckDef(270, 810, "bomb")); d.ducks.Add(new DuckDef(390, 810, "normal"));
        return d;
    }

    // hard level: the whole tub packed with modules + a stone-studded hazard row, only 3 ducks, tight moves
    static LevelDef HardLevel(int n)
    {
        bool super = IsSuperHard(n);
        var d = new LevelDef { moves = (super ? 7 : 6) + n / 10, hint = super ? "SIÊU KHÓ! Mỗi phát đều phải tính!" : "MÀN KHÓ! Ngắm kỹ, tận dụng nổ dây chuyền!" };
        float y = 200; int guard = 0;
        string hs = n == 15 || n == 30 ? "fortress" : n == 20 ? "ring" : n == 10 ? "diamond" : "xcross";
        ShapeLayout(d, hs, y + 6, 7); y += 7 * 40 + 20;
        if (hs == "fortress" && n < 30) d.moves += 3;   // the walls only open at one gap: players need a few probing shots
        while (y < 560 && guard++ < 10) y = AddModule(d, y, false);
        for (int i = 0; i < 11; i++) { float q = R(); d.blocks.Add(B(q < 0.25f ? "stone" : q < 0.4f ? "bathbomb" : PropKind(), 70 + i * 40, Mathf.Max(y + 10, 600))); }
        foreach (var b in d.blocks)
        {   // toughen: fragile props become 2-3 hit ones, half the bath bombs become stones (fewer free chain reactions)
            if ((b.type == "glass" || b.type == "soap") && R() < 0.35f) { bool pl = R() < 0.4f; b.type = pl ? "plates" : "vase"; b.r = 17; }
            else if (b.type == "bathbomb" && R() < 0.5f) { b.type = "stone"; b.rect = true; b.w = b.h = 36; }
            if (b.type == "plank") d.moves++;
        }
        if (n >= 20) d.blocks.Add(B("ring", 270, 700));   // hard levels late on: one ring to bulldoze the hazard row
        var spots = new[] { (150f, 810f), (270f, 810f), (390f, 810f) };
        foreach (var sp in spots) d.ducks.Add(new DuckDef(sp.Item1, sp.Item2, RandKind()));
        return d;
    }
}
