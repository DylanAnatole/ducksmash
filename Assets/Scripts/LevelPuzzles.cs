using System.Collections.Generic;
using UnityEngine;

// Hand-designed campaign levels 6-30. Each one is built around ONE idea the player has to read and exploit
// (a fortress gap, a domino snake, a bomb chain, a laser grid, a whirlpool curve...), instead of the
// random module stacks used before. Coordinates are sim pixels: tub x 28..512, y 150..870, ducks at y ~800.
public static partial class LevelLibrary
{
    // ---------- building blocks for designs ----------
    // pixel picture at the top of the tub (keeps the album going); leaves the far-wall lane free for a drifting gold
    static float Pic(LevelDef d, string id, float cell = 17f, float top = 215f)
    {
        // 2026-12-09 feedback "no pictures - arrange the blocks so levels differ": the pixel picture became a block formation
        // in the same band (same height, so every level keeps its layout). Pattern from the old picture's name.
        var rows = ArtRows(id); float bottom = top + rows.Length * cell;
        int n = Mathf.Max(2, Mathf.FloorToInt(rows.Length * cell / 40f)), pat = Mathf.Abs(id.GetHashCode()) % 3;
        for (int r = 0; r < n; r++)
            for (int c = 0; c < 9; c++)
            {
                float x = 110 + c * 40, y = top + 20 + r * 40; string t;
                // a few 2-hit vases as accents only (a whole tough frame made level 11 lose with 19 left)
                if (pat == 0) t = r == n / 2 && c % 2 == 0 ? "vase" : r % 2 == 0 ? "soap" : "glass";          // stripes, a dotted tough middle row
                else if (pat == 1) t = r == 0 && (c == 0 || c == 4 || c == 8) ? "vase" : (r + c) % 2 == 0 ? "glass" : "soap";   // soft block, three tough studs on top
                else t = (r == 0 || r == n - 1) && (c == 0 || c == 8) ? "vase" : (r + c) % 2 == 0 ? "soap" : "glass";   // checker, tough corners
                d.blocks.Add(B(t, x, y));
            }
        return bottom;
    }
    // stone ring (5x5 cells, step 40) around a 3x3 core with a bath bomb in the middle; one cell of the ring is open
    static void Fort(LevelDef d, float cx, float cy, string gap, string shell = "vase")
    {
        for (int r = -2; r <= 2; r++)
            for (int c = -2; c <= 2; c++)
            {
                float x = cx + c * 40, y = cy + r * 40;
                bool ring = Mathf.Abs(r) == 2 || Mathf.Abs(c) == 2;
                if (ring)
                {
                    bool open = (gap == "down" && r == 2 && (c == 0 || c == 1)) || (gap == "up" && r == -2 && (c == 0 || c == 1))
                             || (gap == "left" && c == -2 && (r == 0 || r == 1)) || (gap == "right" && c == 2 && (r == 0 || r == 1));
                    if (!open) d.blocks.Add(B("stone", x, y));
                }
                else d.blocks.Add(B(r == 0 && c == 0 ? "bathbomb" : ((r + c) % 2 == 0 ? shell : "glass"), x, y));
            }
    }
    // stone vault (hard levels): one goal piece in a U of stone that opens towards the top wall. Reachable with a
    // bank off the wall - the skill shot - but it is the classic "1 left" spot, and Búa / Bom nước clear it in one tap.
    static void Vault(LevelDef d, float x, float y, string piece = "vase")
    {
        var cells = new[] { new Vector2(x - 40, y), new Vector2(x + 40, y), new Vector2(x - 40, y + 40), new Vector2(x, y + 40), new Vector2(x + 40, y + 40) };
        d.blocks.RemoveAll(b => Mathf.Abs(b.x - x) < 1 && Mathf.Abs(b.y - y) < 1);
        foreach (var c in cells) { d.blocks.RemoveAll(b => Mathf.Abs(b.x - c.x) < 1 && Mathf.Abs(b.y - c.y) < 1); d.blocks.Add(B("stone", c.x, c.y)); }
        d.blocks.Add(B(piece, x, y));
    }
    // duck chest (+2 ducks when smashed) in place of whatever sits at (x, y)
    static void Treasure(LevelDef d, float x, float y) { d.blocks.RemoveAll(b => Mathf.Abs(b.x - x) < 1 && Mathf.Abs(b.y - y) < 1); d.blocks.Add(B("chest", x, y)); }
    static void Gate(LevelDef d, float x, float y, float w, string set) => d.blocks.Add(new BlockDef { type = "gate", x = x, y = y, w = w, h = 18, rect = true, dir = set });
    static void StoneRow(LevelDef d, float x0, float x1, float y) { for (float x = x0; x <= x1 + 1; x += 40) d.blocks.Add(B("stone", x, y)); }
    static void StoneCol(LevelDef d, float x, float y0, float y1) { for (float y = y0; y <= y1 + 1; y += 40) d.blocks.Add(B("stone", x, y)); }
    static void Fill(LevelDef d, string t, float x0, float x1, float y0, float y1, float s = 40)
    { for (float y = y0; y <= y1 + 1; y += s) for (float x = x0; x <= x1 + 1; x += s) d.blocks.Add(B(t, x, y)); }
    static void Mix(LevelDef d, float x0, float x1, float y0, float y1, params string[] kinds)
    { int i = 0; for (float y = y0; y <= y1 + 1; y += 40) for (float x = x0; x <= x1 + 1; x += 40) d.blocks.Add(B(kinds[i++ % kinds.Length], x, y)); }
    static void Snake(LevelDef d, int chain, params Vector2[] pts)
    {   // dominoes every 22 px along a polyline: one knock anywhere topples the whole line
        for (int i = 0; i + 1 < pts.Length; i++)
        {
            var a = pts[i]; var b = pts[i + 1]; float len = Vector2.Distance(a, b); int n = Mathf.Max(1, Mathf.RoundToInt(len / 22f));
            bool vert = Mathf.Abs(b.x - a.x) > Mathf.Abs(b.y - a.y);   // tiles stand across the direction of travel
            for (int k = (i == 0 ? 0 : 1); k <= n; k++) { var p = Vector2.Lerp(a, b, k / (float)n); d.blocks.Add(Dom(p.x, p.y, vert, chain)); }
        }
    }
    // swap whatever piece sits at (x, y) for another type (e.g. hide a bath bomb inside a pile)
    static void Swap(LevelDef d, float x, float y, string t)
    {
        if (d.blocks.RemoveAll(b => Mathf.Abs(b.x - x) < 1 && Mathf.Abs(b.y - y) < 1) == 0) Debug.LogWarning($"LevelPuzzles.Swap: nothing at ({x}, {y}) - off the grid? the {t} lands on top of whatever is near");
        d.blocks.Add(B(t, x, y));
    }
    static void Duck(LevelDef d, float x, float y, string k = "normal") => d.ducks.Add(new DuckDef(x, y, k));
    // rubber pad (bouncy bumper) given by its centre and size
    static void Pad(LevelDef d, float cx, float cy, float w, float h) => d.bumpers.Add(new BumperDef { x = cx - w / 2, y = cy - h / 2, w = w, h = h });
    // sliding rubber pad: moves +-amp px along x (or y) at `speed` rad/s
    static void MovingPad(LevelDef d, float cx, float cy, float w, float h, float amp, float speed = 1.6f, bool vertical = false)
        => d.bumpers.Add(new BumperDef { x = cx - w / 2, y = cy - h / 2, w = w, h = h, amp = amp, speed = speed, vertical = vertical });
    static void Ring(LevelDef d, float x, float y) => d.blocks.Add(B("ring", x, y));
    // "bait" ducks parked out on the water: shoot a duck into them and they fly off and smash too (billiards)
    static void Bait(LevelDef d, params float[] xy) { for (int i = 0; i + 1 < xy.Length; i += 2) d.ducks.Add(new DuckDef(xy[i], xy[i + 1], "normal", true)); }
    static void Whirl(LevelDef d, float x, float y, float r) => d.whirls.Add(new Vector3(x, y, r));
    // water current given by its centre + size; dir "left" / "right" / "up" / "down"
    static void Flow(LevelDef d, float cx, float cy, float w, float h, string dir)
    {
        float dx = dir == "left" ? -1 : dir == "right" ? 1 : 0, dy = dir == "up" ? -1 : dir == "down" ? 1 : 0;
        d.flows.Add(new FlowDef { x = cx - w / 2, y = cy - h / 2, w = w, h = h, dx = dx, dy = dy });
    }
    static void Pipe(LevelDef d, float ax, float ay, float bx, float by) => d.portals.Add(new Vector4(ax, ay, bx, by));
    static LevelDef Ducks(LevelDef d, params string[] kinds)
    {
        var spots = kinds.Length <= 3 ? new[] { (150f, 805f), (270f, 805f), (390f, 805f) }
                                      : new[] { (120f, 805f), (220f, 805f), (320f, 805f), (420f, 805f) };
        for (int i = 0; i < kinds.Length; i++) d.ducks.Add(new DuckDef(spots[i].Item1, spots[i].Item2, kinds[i]));
        return d;
    }

    // 2026-12-08 skill pass: a stone CUP around two pieces, open on one side only ("up" / "down" / "left" / "right").
    // Up/down cups lie flat (x, x+40); left/right cups stand (y, y+40). The open side faces a wall or open water,
    // so the way in is a bank shot - one precise shot per cup.
    static void Cup(LevelDef d, float x, float y, string open, string a = "soap", string b = "glass", int n = 2)   // 1-hit pieces only: a vase (2 hits) at the back of a cup can never be reached twice
    {
        bool flat = open == "up" || open == "down" || open == "none";   // "none" / "vnone" = sealed vault, flat / standing
        var ins = new List<Vector2>(); for (int k = 0; k < n; k++) ins.Add(flat ? new Vector2(x + 40 * k, y) : new Vector2(x, y + 40 * k));
        float x0 = x - 40, x1 = flat ? x + 40 * n : x + 40, y0 = y - 40, y1 = flat ? y + 40 : y + 40 * n;
        for (float yy = y0; yy <= y1 + 1; yy += 40)
            for (float xx = x0; xx <= x1 + 1; xx += 40)
            {
                bool inner = false; foreach (var c in ins) if (Mathf.Abs(c.x - xx) < 1 && Mathf.Abs(c.y - yy) < 1) inner = true;
                if (inner) continue;
                bool gap = (open == "up" && yy < y0 + 1 && xx > x0 + 1 && xx < x1 - 1) || (open == "down" && yy > y1 - 1 && xx > x0 + 1 && xx < x1 - 1)
                        || (open == "left" && xx < x0 + 1 && yy > y0 + 1 && yy < y1 - 1) || (open == "right" && xx > x1 - 1 && yy > y0 + 1 && yy < y1 - 1);
                if (!gap) d.blocks.Add(B("stone", xx, yy));
            }
        for (int k = 0; k < ins.Count; k++) d.blocks.Add(B(k % 2 == 0 ? a : b, ins[k].x, ins[k].y));
    }

    // ======== CAMPAIGN: levels 6-30 ========
    // Each block of five levels brings in one or two new pieces. A new piece first shows up ALONE on an easy level
    // (so the player reads it), then gets mixed with older pieces, and the block ends on a milestone that needs
    // everything learned so far. Levels also grow: more pieces, more shots needed, less spare in the budget.
    //   6-10  picture · shelf · domino · laser       -> 10 milestone (all four)
    //   11-15 float ring · VỊT BOM · rubber pad · VỊT SÉT -> 15 fortress milestone
    //   16-20 VỊT TÊN LỬA · current · VỊT CẦU VỒNG · pipe -> 20 ring current
    //   21-25 whirlpool · ice · sliding pad · side docks -> 25 fort + whirlpool
    //   26-30 mixes of everything                     -> 30 the cage
    static LevelDef Puzzle(int n)
    {
        var d = new LevelDef();
        switch (n)
        {
            // ---------------- 6-10 ----------------
            case 6:   // EASY: a picture to smash (album) - lots of soft pieces, big shots fill FRENZY
                d.hint = "Phá nhiều 1 phát → FRENZY"; d.key = "bathbomb";
                Pic(d, "duck", 16, 210);
                Mix(d, 70, 70, 240, 400, "soap", "glass"); Mix(d, 470, 470, 240, 400, "glass", "soap");
                d.blocks.Add(B("bathbomb", 118, 330)); d.blocks.Add(B("bathbomb", 422, 330));
                Fill(d, "soap", 110, 430, 470, 470);
                Mix(d, 110, 430, 515, 515, "glass", "glass", "vase");
                return Ducks(d, "normal", "normal", "normal");
            case 7:   // EASY: shelves - snap both legs and the shelf crashes; it carries two bath bombs that blow up the picture above
                // 2026-12-08 hook pass: was 6-7 shots for an easy level (picture far from the shelf, a soap row in front) -> the crash now pays off
                d.hint = "Gãy chân kệ, kệ đổ"; d.key = "screw";
                Pic(d, "star", 14, 282);
                d.blocks.AddRange(Shelf(270, 452, 300, "glass", "bathbomb", "vase", "bathbomb", "glass"));   // legs at x 136 / 404: open lanes straight up from the side docks
                return Ducks(d, "normal", "normal", "normal");
            case 8:   // EASY: a domino snake across the front; its last tile lights a row of bath bombs that go off one after another
                // 2026-12-08 hook pass: was 6-7 shots (the snake's tail bomb cleared little) -> one knock now sets off the whole back half
                d.hint = "Đổ 1 domino, đổ cả dây"; d.key = "domino";
                Mix(d, 110, 430, 250, 250, "vase", "glass", "soap");
                for (int i = 0; i < 6; i++) d.blocks.Add(B("bathbomb", 70 + i * 80, 300));   // 80 apart: each blast (85) reaches the next
                Mix(d, 110, 430, 350, 350, "glass", "soap", "vase");
                Snake(d, 1, new Vector2(480, 600), new Vector2(60, 600), new Vector2(60, 340));   // tail stops next to the first bomb
                Mix(d, 150, 390, 520, 520, "soap", "glass");
                return Ducks(d, "normal", "normal", "normal");
            case 9:   // EASY: lasers - hit one and its whole row is wiped
                d.hint = "Laser xoá cả hàng"; d.key = "laser";
                Pic(d, "heart", 16, 205);
                for (int r = 0; r < 3; r++)
                {
                    float y = 420 + r * 55; int lz = r % 2 == 0 ? 0 : 10;
                    for (int i = 0; i < 11; i++) d.blocks.Add(i == lz ? LZ(70 + i * 40, y, "h") : B(i % 3 == 1 ? "glass" : "soap", 70 + i * 40, y));
                }
                return Ducks(d, "normal", "normal", "normal");
            case 10:   // HARD milestone: shelf + laser row behind stone posts + domino + plates
                d.hint = "Chọn thứ tự cho khéo";
                d.blocks.AddRange(Shelf(270, 265, 360, "glass", "vase", "glass", "vase", "glass", "vase", "glass"));   // narrower: the right screw sat against the wall, out of reach
                for (int i = 0; i < 11; i++) d.blocks.Add(i == 0 ? LZ(70, 350, "h") : i == 3 || i == 7 ? B("stone", 70 + i * 40, 350) : B("soap", 70 + i * 40, 350));
                Snake(d, 3, new Vector2(60, 430), new Vector2(460, 430));
                d.blocks.Add(B("bathbomb", 488, 430));
                for (int i = 0; i < 7; i++) d.blocks.Add(B(i % 2 == 0 ? "vase" : "glass", 150 + i * 40, 510));   // thinned for the 10-duck cap (was 9 with plates)
                return Ducks(d, "normal", "heavy", "normal");

            // ---------------- 11-15 ----------------
            case 11:   // EASY: float rings - knock one and it skates on, ploughing through the column behind it
                d.hint = "Húc phao cho trượt"; d.key = "ring";
                Pic(d, "straw", 15, 205);
                Fill(d, "glass", 150, 150, 400, 520); Fill(d, "glass", 390, 390, 400, 520);
                Mix(d, 230, 310, 400, 520, "soap", "vase");
                Ring(d, 150, 590); Ring(d, 390, 590);
                Fill(d, "soap", 70, 70, 400, 520); Fill(d, "soap", 470, 470, 400, 520);
                return Ducks(d, "normal", "normal", "normal");
            case 12:   // EASY: VỊT BOM unlock - a tight block of tough plates around two hidden bath bombs: the bomb duck blasts it open
                // 2026-12-08 hook pass: the 11 x 6 field took 6 shots and the first one cleared ~25% -> a compact block the bomb duck can gut
                d.hint = "Dùng Vịt Bom phá đĩa";
                Mix(d, 150, 390, 300, 420, "plates", "glass", "soap", "glass");
                Swap(d, 230, 340, "bathbomb"); Swap(d, 310, 380, "bathbomb");
                Fill(d, "soap", 150, 390, 480, 480);
                return Ducks(d, "normal", "normal", "normal");
            case 13:   // EASY: rubber pads - a stone wall hides a line of bath bombs; bank off a side pad (or slip past the wall's end) to light it
                // 2026-12-08 hook pass: the first shot only cleared 7% (a soap row in front ate it) -> the bombs behind the wall are the payoff
                d.hint = "Nảy đệm cao su vào"; d.key = "bumper";
                Pic(d, "fish", 15, 205);
                Mix(d, 150, 390, 380, 460, "vase", "glass", "soap");
                foreach (var x in new[] { 150f, 230f, 310f, 390f }) d.blocks.Add(B("bathbomb", x, 505));   // 80 apart: one goes, all go
                StoneRow(d, 190, 350, 555);
                Mix(d, 70, 70, 380, 500, "glass", "soap"); Mix(d, 470, 470, 380, 500, "soap", "glass");
                Pad(d, 40, 440, 14, 160); Pad(d, 500, 440, 14, 160);
                return Ducks(d, "normal", "normal", "normal");
            case 14:   // EASY: VỊT SÉT unlock - a rack of bait ducks: break it and bump three ducks in one shot
                d.hint = "Húc tung đàn vịt";
                Pic(d, "flower", 14, 205);
                Fill(d, "soap", 150, 390, 410, 410);
                Bait(d, 270, 580, 248, 542, 292, 542, 226, 504, 270, 504, 314, 504);
                Mix(d, 70, 110, 450, 650, "glass", "soap"); Mix(d, 430, 470, 450, 650, "soap", "glass");
                return Ducks(d, "normal", "normal", "normal");
            case 15:   // HARD milestone: two fortresses, doors facing the launcher (side doors left the bot 0/7 - nothing could reach the back rows)
                d.hint = "Mở cửa pháo đài, bắn gãy kệ treo"; d.key = "screw";
                Fort(d, 130, 460, "down", "plates"); Fort(d, 410, 460, "down", "plates");
                d.blocks.Add(B("bathbomb", 270, 300)); d.blocks.Add(B("soap", 230, 290)); d.blocks.Add(B("glass", 310, 290));   // top: a bath-bomb cluster right over the corridor (a full row up there was out of reach behind the forts)
                // 2026-12-08 curve pass: an extra top row (any width) pushed the bot to 7-10 shots and lost 2/4 -> layout kept; the budget makes it Khó (MovesTable 15)
                Mix(d, 110, 430, 680, 680, "soap", "vase", "glass");
                Swap(d, 270, 680, "bathbomb");   // the front row went last and stalled the bot (lost with 9 left at 7) -> one straight shot clears it
                // 2026-12-08 variety pass: the corner vault (same on every Khó level) became a hanging shelf over the corridor:
                // its legs sit at the top corners, reachable only by banking out of the corridor -> snap both and it lands on the bombs
                d.blocks.AddRange(Shelf(270, 235, 300, "vase", "bathbomb", "glass", "bathbomb", "vase"));   // legs at x 136 / 404: an angled shot out of the corridor (380 wide = legs in the corners, bot 9-25 shots)
                Duck(d, 270, 420); Duck(d, 270, 520, "heavy"); Duck(d, 270, 805);
                return d;

            // ---------------- 16-20 ----------------
            case 16:   // MEDIUM: VỊT TÊN LỬA unlock - tall columns, the rocket flies straight through them
                d.hint = "Bắn thẳng vào cột";
                Pic(d, "mush", 13, 205);
                Fill(d, "glass", 110, 110, 380, 620); Fill(d, "soap", 190, 190, 380, 620); Mix(d, 270, 270, 380, 620, "vase", "glass");
                Fill(d, "soap", 350, 350, 380, 620); Fill(d, "glass", 430, 430, 380, 620);
                d.blocks.Add(B("bathbomb", 190, 665)); d.blocks.Add(B("bathbomb", 350, 665));
                return Ducks(d, "normal", "normal", "normal");
            case 17:   // EASY: water currents - drop a duck in the river and it is carried into the pile
                d.hint = "Để nước cuốn vịt";
                Pic(d, "sun", 15, 205);
                Flow(d, 250, 520, 400, 70, "right");
                Mix(d, 430, 470, 400, 640, "glass", "soap", "vase");
                Mix(d, 70, 150, 400, 440, "soap", "glass", "vase");
                Fill(d, "soap", 150, 350, 640, 640);
                return Ducks(d, "normal", "normal", "normal");
            case 18:   // HARD: VỊT CẦU VỒNG unlock - a full bath-bomb fuse: light it right and 25+ go at once
                d.hint = "Châm cả dây bom"; d.key = "bathbomb";
                Pic(d, "apple", 14, 205);
                for (int i = 0; i < 6; i++) d.blocks.Add(B("bathbomb", 70 + i * 80, 420));
                Fill(d, "soap", 70, 470, 380, 380); Mix(d, 110, 430, 460, 460, "glass", "soap");
                // 2026-12-08 pass 3: an Easy unlock took 4-6 shots (3-hit plates + two front rows soaked up the first shots) -> glass row, one front row
                for (int i = 0; i < 7; i++) d.blocks.Add(B(i % 2 == 0 ? "glass" : "plates", 90 + i * 60, 540));
                d.blocks.Add(B("stone", 230, 600)); d.blocks.Add(B("stone", 310, 600));
                Mix(d, 110, 430, 700, 700, "glass", "vase", "soap");
                Mix(d, 70, 70, 500, 640, "vase", "plates"); Mix(d, 470, 470, 500, 640, "plates", "vase");
                return Ducks(d, "normal", "heavy", "normal");
            case 19:   // MEDIUM: pipes - the ducks stand behind a wall; the pipe under them comes out above the pile
                d.hint = "Chui cống, ra cống kia";
                Pic(d, "boat", 13, 205);
                StoneCol(d, 210, 400, 640);
                Mix(d, 290, 470, 400, 640, "soap", "glass", "vase", "glass", "plates");
                Pipe(d, 110, 760, 380, 340);
                Duck(d, 110, 440); Duck(d, 110, 530, "heavy"); Duck(d, 110, 620);
                return d;
            case 20:   // EXTREME milestone: the ducks sit inside a ring current; the mess is all round the edges
                d.hint = "Thả vào dòng nước vòng";
                Flow(d, 270, 360, 300, 56, "right"); Flow(d, 420, 505, 56, 234, "down");
                Flow(d, 270, 650, 300, 56, "left"); Flow(d, 120, 505, 56, 234, "up");
                Mix(d, 70, 470, 250, 250, "vase", "plates", "soap", "vase");   // thinned for the 10-duck cap: one row top and bottom, shorter sides
                Mix(d, 70, 470, 760, 760, "plates", "soap", "vase", "glass");
                Mix(d, 70, 70, 400, 600, "vase", "soap", "glass"); Mix(d, 470, 470, 400, 600, "soap", "vase", "glass");
                d.blocks.Add(B("stone", 170, 300)); d.blocks.Add(B("stone", 370, 700));
                d.blocks.Add(B("bathbomb", 370, 300)); d.blocks.Add(B("bathbomb", 170, 700));
                Treasure(d, 170, 300);   // the top-left stone is now a duck chest: worth a bank shot
                d.key = "chest";
                Duck(d, 230, 490, "heavy"); Duck(d, 310, 490); Duck(d, 270, 570, "bomb");
                return d;

            // ---------------- 21-25 ----------------
            case 21:   // EASY: whirlpool - it curls passing shots round the stone shield into a row of bath bombs
                // 2026-12-08 hook pass: the first shot cleared 15% -> the bombs behind the wall turn a curled shot into half the board
                d.hint = "Bắn lệch, xoáy cuốn vào"; d.key = "whirl";
                Pic(d, "cat", 14, 205);
                Mix(d, 150, 390, 390, 450, "glass", "vase", "soap");
                foreach (var x in new[] { 150f, 230f, 310f, 390f }) d.blocks.Add(B("bathbomb", x, 495));
                StoneRow(d, 190, 350, 545);
                Mix(d, 70, 70, 390, 490, "soap", "glass"); Mix(d, 470, 470, 390, 490, "glass", "soap");
                Whirl(d, 270, 640, 95);   // 2026-12-08 whirl pass: bigger + a pull, so a shot past it really curls round the shield
                return Ducks(d, "normal", "normal", "normal");
            case 22:   // HARD: ice lanes (2 hits) guard the middle; float rings above, a pipe straight up through
                d.hint = "Phá băng, đẩy phao lên"; d.key = "ice";
                Mix(d, 110, 430, 250, 250, "glass", "vase", "soap", "glass");   // thinned for the 10-duck cap
                Ring(d, 190, 330); Ring(d, 350, 330);
                Fill(d, "ice", 150, 390, 410, 410);
                Mix(d, 150, 390, 480, 520, "glass", "vase", "soap", "glass");
                Pipe(d, 270, 700, 270, 330);
                Duck(d, 70, 520); Duck(d, 470, 520); Duck(d, 270, 790, "heavy");
                return d;
            case 23:   // MEDIUM: a sliding pad guards the fort door; the ducks are up top and shoot down
                // 2026-12-08 hook pass: 60 side pieces made it 4-5 shots with a 27% first shot -> slimmer sides, a bath bomb on top of each
                d.hint = "Canh đệm trượt"; d.key = "bumper";
                Fort(d, 270, 600, "up");
                MovingPad(d, 270, 390, 110, 14, 150, 1.2f);
                Mix(d, 70, 110, 500, 740, "glass", "vase", "soap"); Mix(d, 430, 470, 500, 740, "soap", "glass", "vase");
                d.blocks.Add(B("bathbomb", 90, 465)); d.blocks.Add(B("bathbomb", 450, 465));
                foreach (var y in new[] { 540f, 620f, 700f }) { Swap(d, 110, y, "bathbomb"); Swap(d, 430, y, "bathbomb"); }   // a fuse down each inner column: one bank shot clears a whole side
                Fill(d, "soap", 190, 350, 790, 790);
                Duck(d, 150, 260); Duck(d, 270, 240, "heavy"); Duck(d, 390, 260);
                return d;
            case 24:   // MEDIUM: three narrow shelves; ducks on both side walls level with the legs
                // (2026-12-08: shelves 80 apart with bombs on the middle one were tried - the bot lost 3/4 with 6 pieces stuck -> original layout kept)
                d.hint = "Bắn chéo gãy 2 chân kệ"; d.key = "screw";   // was "Bắn ngang…": flat shots from these pads miss every shelf
                Mix(d, 150, 390, 250, 290, "vase", "glass", "soap");
                d.blocks.AddRange(Shelf(270, 400, 300, "vase", "glass", "vase", "glass", "vase"));
                d.blocks.AddRange(Shelf(270, 510, 300, "glass", "plates", "glass", "plates", "glass"));
                d.blocks.AddRange(Shelf(270, 620, 300, "soap", "vase", "soap", "vase", "soap"));
                Fill(d, "soap", 150, 390, 760, 760);
                // pads sit between the shelves on purpose: the leg shots are angled (pads level with the screws were tried - a flat shot snaps one leg only, bot 6-10)
                Duck(d, 62, 455, "heavy"); Duck(d, 478, 455); Duck(d, 62, 570); Duck(d, 478, 570);
                return d;
            case 25:   // EXTREME milestone: the fort's door faces a whirlpool; ducks come from the side walls and from below
                d.hint = "Xoáy cuốn vào cửa · dòng nước trên đỉnh";
                Fort(d, 270, 420, "down", "vase"); Treasure(d, 270, 420);   // treasure in the fort; vase shell (was 3-hit plates) for the 10-duck cap
                Swap(d, 270, 380, "bathbomb");   // 2026-12-08 whirl pass: one duck through the door pops the whole inside (the whirl makes getting in the hard part)
                Mix(d, 70, 150, 380, 500, "vase", "plates"); Mix(d, 390, 470, 380, 500, "plates", "vase");
                // 2026-12-08 whirl pass: with the stronger whirlpool the stones made it 0/3 at 9 ducks -> a bath bomb opens each pile instead
                Swap(d, 110, 500, "bathbomb"); Swap(d, 430, 500, "bathbomb");   // playtest "not hard enough": tougher side piles, a stone guards each   // shorter side piles for the 10-duck cap
                Whirl(d, 200, 620, 85);   // 2026-12-08 whirl pass: off-centre below the door (centred it blocked the door: bot 0/6) - it bends side shots up into the door
                Ring(d, 130, 720); Ring(d, 410, 720);
                // 2026-12-08 variety pass: the corner vault became a river along the top: a duck that reaches it is swept
                // right into a bath-bomb pile in the far corner (the fort and the whirlpool decide whether it gets there)
                Flow(d, 240, 250, 380, 56, "right");
                Mix(d, 470, 470, 210, 330, "vase", "glass", "bathbomb", "glass"); d.blocks.Add(B("plates", 430, 210));
                Duck(d, 62, 630, "heavy"); Duck(d, 478, 630); Duck(d, 270, 800, "bomb");
                return d;

            // ---------------- 26-30 ----------------
            case 26:   // MEDIUM: ducks in the middle, a bath-bomb chain on each side - shoot sideways to light them
                d.hint = "Laser dọc xuyên nắp đá"; d.key = "laser";
                Pic(d, "rainbow", 14, 205);
                foreach (var p in new[] { new Vector2(80, 650), new Vector2(150, 575), new Vector2(80, 500), new Vector2(150, 425) }) d.blocks.Add(B("bathbomb", p.x, p.y));
                foreach (var p in new[] { new Vector2(460, 650), new Vector2(390, 575) }) d.blocks.Add(B("bathbomb", p.x, p.y));
                d.blocks.Add(B("plates", 460, 500)); d.blocks.Add(B("plates", 390, 425));   // playtest "not hard": the right fuse is half as long (bot cleared 95 pieces in 3)
                Mix(d, 80, 150, 720, 760, "glass", "vase"); Mix(d, 390, 460, 720, 760, "vase", "glass");
                Mix(d, 70, 470, 380, 380, "glass", "soap", "vase");
                StoneRow(d, 190, 350, 335);   // 2026-12-08 curve pass: the second Khó peak took 4 shots -> the picture now needs angled shots round a stone lid
                Mix(d, 230, 310, 760, 800, "plates", "glass", "soap");
                // 2026-12-08 variety pass: no corner vault - an upright laser right under the stone lid: hit one and it
                // wipes its whole column through the lid's picture (the lid stops straight shots, the lasers are the way in)
                d.blocks.RemoveAll(b => b.x == 230 && b.y == 380); d.blocks.Add(LZ(230, 380, "v"));   // one laser (two made it a 3-shot Khó)
                // "still not hard" (playtest 2026-12-08): stones in front of the laser - a straight shot from the docks can't touch it,
                // it takes a bank off a side wall; the rest of the front row turns to tough plates
                d.blocks.Add(B("stone", 230, 425)); d.blocks.Add(B("stone", 190, 425));
                foreach (var b in d.blocks) if (b.y == 380 && b.type != "laser" && (b.x == 70 || b.x == 150 || b.x == 310 || b.x == 390 || b.x == 470)) b.type = "plates";
                Duck(d, 270, 440); Duck(d, 270, 530, "heavy"); Duck(d, 270, 620);   // no free bomb duck: it tore through the picture
                return d;
            case 27:   // MEDIUM: a duck inside a laser grid; two more on the side walls; a pipe pops out at the grid corner
                d.hint = "Laser xoá cả hàng"; d.key = "laser";
                Fill(d, "soap", 110, 430, 420, 580);
                d.blocks.RemoveAll(b => b.type == "soap" && b.x >= 229 && b.x <= 311 && b.y >= 459 && b.y <= 541);
                foreach (var b in d.blocks.ToArray())
                {
                    if (b.type != "soap") continue;
                    bool hz = b.x == 110 && (b.y == 460 || b.y == 540), vt = (b.y == 420 && (b.x == 190 || b.x == 350)) || (b.y == 580 && b.x == 270);
                    if (hz) { b.type = "laser"; b.dir = "h"; } else if (vt) { b.type = "laser"; b.dir = "v"; }
                }
                Mix(d, 110, 430, 280, 280, "vase", "glass", "soap");   // 2026-12-08 curve pass: 7-8 shots for a Vừa level (as long as the Khó ones) -> one light row up top, the front row gone
                Pipe(d, 70, 810, 470, 340);
                Duck(d, 270, 500, "heavy"); Duck(d, 60, 500); Duck(d, 480, 500);
                return d;
            case 28:   // MEDIUM breather: ducks on both side walls, a tall pile in the middle, a sliding pad for bank shots
                d.hint = "Nảy đệm trượt"; d.key = "bumper";
                Mix(d, 190, 350, 260, 740, "vase", "glass", "soap", "glass", "plates");
                d.blocks.Add(B("stone", 270, 420)); d.blocks.Add(B("stone", 270, 620));
                d.blocks.Add(B("bathbomb", 190, 520)); d.blocks.Add(B("bathbomb", 350, 520));
                // 2026-12-08 hook pass 2: first shot 19-55% -> a bomb fuse through the pile's middle that the side bombs feed into
                Swap(d, 230, 460, "bathbomb"); Swap(d, 230, 620, "bathbomb");   // two separate fuses (upper / lower): a full-height fuse made it a 97%, 2-shot level
                Mix(d, 110, 430, 200, 200, "plates", "glass", "vase");   // a tough top row out of the fuses' reach: the hook clears the pile, this is the follow-up work (84% / 2 shots was too light for Vừa)
                Swap(d, 190, 420, "bathbomb"); Swap(d, 310, 620, "bathbomb"); Swap(d, 350, 660, "bathbomb");
                Swap(d, 190, 660, "bathbomb"); Swap(d, 350, 420, "bathbomb"); Swap(d, 310, 460, "bathbomb");   // every pad's flat line now meets a bomb first (the aim hint and the bot rate a vase/plate first-contact as a bounce and never saw the fuse)   // fuse ends sit on the side ducks' lines (left pad y 440 -> the 420 cell, right pad y 660); the grid runs 260 + 40k, so 440 was off-grid and only stacked a bomb on top of a piece
                MovingPad(d, 270, 820, 150, 14, 110, 1.4f);
                Duck(d, 70, 440); Duck(d, 70, 660, "heavy"); Duck(d, 470, 440, "heavy"); Duck(d, 470, 660);
                return d;
            case 29:   // HARD: domino -> laser -> fort; two ducks stand in the alley between the pile and the fort
                d.hint = "Domino → laser → bom · húc đàn vịt"; d.key = "domino";
                Snake(d, 2, new Vector2(70, 640), new Vector2(250, 640));
                d.blocks.Add(LZ(272, 640, "v"));
                Fort(d, 400, 480, "left");
                Mix(d, 70, 190, 300, 560, "plates", "vase", "soap");   // playtest "not hard enough": glass -> 3-hit plates
                Mix(d, 230, 470, 240, 240, "plates", "glass", "vase");
                Whirl(d, 360, 690, 90);   // was tucked in the bottom-right corner where no shot went: now on the launcher line, it bends shots towards the fort door
                Pipe(d, 110, 790, 460, 330);
                // 2026-12-08 variety pass: the corner vault became a rack of parked ducks above the pile: break the rack
                // and they scatter like billiard balls into the plates row and the fort's roof
                Bait(d, 110, 255, 150, 255, 130, 220, 170, 220);
                Duck(d, 255, 430); Duck(d, 255, 530, "bomb"); Duck(d, 270, 800, "heavy");
                return d;
            // ---------------- 2026-12-08 skill pass: bank-shot lessons and the hard levels built on them ----------------
            case 31:   // MEDIUM lesson: TOP-WALL BANK. Two cups open to the top wall: a straight shot hits stone,
                       // aim at the wall above the cup and it drops in
                d.hint = "Cốc mở phía trên: bắn dội tường trên cho rơi vào";
                Cup(d, 110, 340, "up", "soap", "glass"); Cup(d, 390, 340, "up", "glass", "soap");
                Mix(d, 230, 310, 600, 600, "soap", "glass", "vase");   // narrow + low: off the cross-court bank lanes
                Duck(d, 90, 805); Duck(d, 270, 805); Duck(d, 450, 805);   // wide docks: the cross-court bank is the easy lane (docks at 150-390: perfect-aim bot lost with 3 left)
                return d;
            case 32:   // HARD: two cups open to the top wall behind a field of stone pegs - find the lane between the pegs,
                       // bank off the top wall, drop in; plates in the middle wait for the heavy duck (2nd in line)
                d.hint = "Dội tường trên vào 2 cốc · vịt sắt phá đĩa";
                Cup(d, 110, 340, "up", "soap", "glass"); Cup(d, 390, 340, "up", "glass", "soap");   // y 340 + wide docks: the lanes the lesson (9) teaches
                Mix(d, 250, 290, 560, 560, "plates", "glass");   // low middle, between the two cross-court lanes (was between the cups (two plate stacks + noisy aim: lost at 13 with 2 left): 3 hits each, or one from the heavy duck
                Mix(d, 70, 70, 520, 600, "glass", "soap"); Mix(d, 470, 470, 520, 600, "soap", "glass");   // wall columns: off the bank lanes (2 columns of vases ate the budget: bot lost at 13 with 4 left)
                // (stone pegs in the middle were tried: they sat on every bank lane - no cup could be reached)
                Duck(d, 90, 805); Duck(d, 270, 805, "heavy"); Duck(d, 450, 805);
                return d;
            case 33:   // MEDIUM lesson: SIDE-WALL BANK. Two standing cups low on the board, open towards the side walls:
                       // bounce off the wall into the mouth (a cup high up is out of reach - the bounce is too steep)
                d.hint = "Cốc mở bên hông: dội tường bên cho lọt vào";
                Cup(d, 150, 600, "left", "soap", "glass"); Cup(d, 390, 600, "right", "glass", "soap");
                Mix(d, 150, 390, 300, 300, "soap", "glass", "vase");
                return Ducks(d, "normal", "normal", "normal");
            case 34:   // HARD: four cups - two open to the top wall, two low ones open to the side walls; plates up the walls for the heavy duck
                d.hint = "4 cốc: dội tường trên và 2 tường bên";
                Cup(d, 70, 340, "up"); Cup(d, 430, 340, "up", "glass", "soap");   // flush on the walls; at y 300 the top-left cup was a <1.6 deg window (noisy bot lost 14 ducks with it left)
                Cup(d, 150, 640, "left", "glass", "soap"); Cup(d, 390, 640, "right");
                // plates moved off the walls into the middle pile: with the top cups at y 340 the wall stacks sat behind the low cups' rims (bot lost 14 with them left)
                Mix(d, 230, 310, 440, 480, "plates", "glass", "soap");
                Duck(d, 90, 805); Duck(d, 270, 805); Duck(d, 450, 805, "heavy");   // wide docks: cross-court banks into the top cups
                return d;
            case 35:   // HARD puzzle: KEY LASERS. Two stone vaults on the side walls are sealed on every side - no shot can touch them.
                       // The keys: an upright laser in each top cup, straight above its vault. The cups open to the top wall,
                       // so each key is a top-wall bank shot - easiest from the dock on the far side (cross-court bank).
                       // (tries: a flat laser on the vault's row put the vault on both bank lanes; cups at y 300 with docks
                       // at 150-390 left a <1.6 deg window; 3-wide cups pushed the stone rim into the lane)
                d.hint = "Phá cột rồi bắn laser trong cốc: phá cả hàng";
                Cup(d, 70, 340, "down", "soap", "glass"); d.blocks.RemoveAll(b => b.x == 70 && b.y == 340); d.blocks.Add(LZ(70, 340, "v"));
                Cup(d, 430, 340, "down", "glass", "soap"); d.blocks.RemoveAll(b => b.x == 470 && b.y == 340); d.blocks.Add(LZ(470, 340, "v"));
                Mix(d, 70, 70, 460, 540, "vase", "glass"); Mix(d, 470, 470, 460, 540, "glass", "vase");   // tough side columns under the keys: grind them shot by shot, or fire the key laser once   // 2026-12-09: vaults with a slot to the middle (sealed ones were near-unsolvable without hatched specials): thread the slot OR fire the key laser
                Mix(d, 190, 350, 660, 700, "glass", "soap", "vase");   // low band in the middle: the side lanes up to the key cups stay open
                Mix(d, 230, 310, 480, 480, "glass", "soap", "vase");
                Duck(d, 90, 805); Duck(d, 270, 805, "bomb"); Duck(d, 450, 805);   // 2026-12-09: no hatched specials any more -> one bomb in the fixed line (pick its moment)
                return d;
            case 36:   // MEDIUM lesson: KEY LASER. One sealed stone vault on the left wall; its key is an upright laser in the cup
                       // above it (open to the top wall). Bank in from the far dock -> the laser fires down through the vault.
                       // Teaches the idea before the Khó vault level (28) and the finale (30).
                d.hint = "Két đá kín: bắn laser trong cốc phía trên";
                Cup(d, 70, 340, "up", "soap", "glass"); d.blocks.RemoveAll(b => b.x == 70 && b.y == 340); d.blocks.Add(LZ(70, 340, "v"));
                Cup(d, 70, 480, "vnone", "vase", "glass");
                Mix(d, 390, 470, 260, 300, "soap", "glass", "vase");   // top right: straight up from the right dock, off the bank lane
                Mix(d, 190, 230, 620, 660, "glass", "soap");
                Duck(d, 90, 805); Duck(d, 270, 805); Duck(d, 450, 805);
                return d;
            // ---------------- 2026-12-10 puzzle pass: SWITCH GATES - the ORDER of the shots matters ----------------
            case 37:   // EASY lesson: two rooms under the top wall. The orange gate (right) starts down, the blue one (left) up.
                       // Clear the open room, THEN hit the switch: the gates swap and the other room opens.
                       // Hitting the switch too early shuts pieces in - hit it again (one more duck) to get back.
                d.hint = "Dọn phòng đang mở trước, rồi bắn công tắc"; d.key = "lever";
                StoneCol(d, 270, 190, 430);
                Gate(d, 140, 430, 224, "a"); Gate(d, 400, 430, 224, "b");
                Mix(d, 70, 230, 250, 290, "soap", "glass"); Mix(d, 310, 470, 250, 290, "glass", "soap");   // 2 rows a room: with 3 even the planning bot lost the lesson
                d.blocks.Add(new BlockDef { type = "lever", x = 270, y = 600, r = 18 });
                Mix(d, 110, 190, 560, 560, "glass", "soap"); Mix(d, 350, 430, 560, 560, "soap", "glass");
                Duck(d, 90, 805); Duck(d, 270, 805); Duck(d, 450, 805);
                return d;
            case 38:   // MEDIUM puzzle: the same two rooms, but full of 2-hit vases (each room takes a few visits) and the switch
                       // sits in the middle of the loose pile - a careless shot at the pile flips the gates and shuts the
                       // half-cleared room. Plan: finish one room, flip once, finish the other; the pile last (or with care).
                d.hint = "Cẩn thận công tắc giữa đống: dọn xong 1 phòng rồi mới đổi cổng"; d.key = "lever";
                StoneCol(d, 270, 190, 430);
                Gate(d, 140, 430, 224, "a"); Gate(d, 400, 430, 224, "b");
                Mix(d, 70, 230, 250, 330, "vase", "glass", "soap"); Mix(d, 310, 470, 250, 330, "soap", "vase", "glass");
                Mix(d, 190, 350, 560, 640, "glass", "soap", "vase");
                d.blocks.RemoveAll(b => Mathf.Abs(b.x - 270) < 1 && Mathf.Abs(b.y - 600) < 1);
                d.blocks.Add(new BlockDef { type = "lever", x = 270, y = 600, r = 18 });
                Duck(d, 90, 805); Duck(d, 270, 805); Duck(d, 450, 805);
                return d;
            default:   // 30 - EXTREME finale: the ducks are locked in a stone cage; the only ways out are the two pipes
                d.hint = "Chui cống để thoát";
                StoneRow(d, 150, 390, 690); StoneCol(d, 150, 730, 850); StoneCol(d, 390, 730, 850);
                Pipe(d, 195, 735, 70, 215); Pipe(d, 345, 735, 470, 215);
                Duck(d, 235, 800, "heavy"); Duck(d, 305, 800, "bomb"); Duck(d, 270, 845);
                Fort(d, 270, 460, "up", "vase"); Treasure(d, 270, 460);
                Mix(d, 150, 390, 240, 240, "glass", "soap", "vase", "plates");
                Mix(d, 70, 70, 340, 460, "plates", "vase", "glass");   // columns end level with the fort: the bottom cells were out of reach from the pipes
                Mix(d, 470, 470, 340, 460, "vase", "plates", "glass");
                d.blocks.Add(B("bathbomb", 70, 290)); d.blocks.Add(B("bathbomb", 470, 290));
                // 2026-12-08 pass 2: the bot lost 2/3 with 1-2 left -> the LEFT pipe exit pays off: bomb -> bomb -> bomb -> the side laser fires across the fort
                // (fuses on both sides made the finale a 2-shot level)
                // 2026-12-08 overhaul: no free fuse into the laser (noisy bot cleared the finale in 3 of 6; with no laser at all it
                // was still stuck at 18 shots) - one KEY laser on the left wall, level with the fort: hit it yourself and it fires across
                foreach (var b in d.blocks) if (b.x == 70 && b.y == 460) { b.type = "laser"; b.dir = "h"; b.r = 16; }
                d.blocks.Add(LZ(470, 500, "h"));   // second key, right wall, level with the fort's bottom row (its corners were out of reach: the bot stalled 16 shots on one)
                d.hint = "2 laser chìa khoá: chui cống bắn trúng cả hai";
                return d;
        }
    }
}
