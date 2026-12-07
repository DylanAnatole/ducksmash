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
        var rows = ArtRows(id);
        d.blocks.AddRange(PixelArt(rows, 270, top + rows.Length * cell / 2f, cell)); d.art = id;
        return top + rows.Length * cell;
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
    // duck chest (+2 ducks when smashed) in place of whatever sits at (x, y)
    static void Treasure(LevelDef d, float x, float y) { d.blocks.RemoveAll(b => Mathf.Abs(b.x - x) < 1 && Mathf.Abs(b.y - y) < 1); d.blocks.Add(B("chest", x, y)); }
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
                d.hint = "Phá nhiều 1 phát → FRENZY";
                Pic(d, "duck", 16, 210);
                Mix(d, 70, 70, 240, 400, "soap", "glass"); Mix(d, 470, 470, 240, 400, "glass", "soap");
                d.blocks.Add(B("bathbomb", 118, 330)); d.blocks.Add(B("bathbomb", 422, 330));
                Fill(d, "soap", 110, 430, 470, 470);
                Mix(d, 110, 430, 515, 515, "glass", "glass", "vase");
                return Ducks(d, "normal", "normal", "normal");
            case 7:   // EASY: shelves - snap both legs and everything on it crashes
                d.hint = "Gãy chân kệ, kệ đổ";
                Pic(d, "star", 15, 205);
                d.blocks.AddRange(Shelf(270, 420, 280, "glass", "vase", "soap", "vase", "glass"));   // narrow: open lanes on both sides lead up to the picture
                Fill(d, "soap", 150, 390, 520, 520);
                return Ducks(d, "normal", "normal", "normal");
            case 8:   // MEDIUM: a domino snake runs between the rows; a bath bomb waits at its tail
                d.hint = "Đổ 1 domino, đổ cả dây";
                Mix(d, 110, 430, 240, 280, "vase", "glass", "soap");
                Snake(d, 1, new Vector2(60, 340), new Vector2(480, 340), new Vector2(480, 450), new Vector2(110, 450));
                d.blocks.Add(B("bathbomb", 72, 450));
                Mix(d, 110, 430, 395, 395, "glass", "soap", "vase");
                Mix(d, 110, 430, 530, 570, "soap", "vase", "glass");
                return Ducks(d, "normal", "normal", "normal");
            case 9:   // EASY: lasers - hit one and its whole row is wiped
                d.hint = "Laser xoá cả hàng";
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
                d.hint = "Húc phao cho trượt";
                Pic(d, "straw", 15, 205);
                Fill(d, "glass", 150, 150, 400, 520); Fill(d, "glass", 390, 390, 400, 520);
                Mix(d, 230, 310, 400, 520, "soap", "vase");
                Ring(d, 150, 590); Ring(d, 390, 590);
                Fill(d, "soap", 70, 70, 400, 520); Fill(d, "soap", 470, 470, 400, 520);
                return Ducks(d, "normal", "normal", "normal");
            case 12:   // MEDIUM: VỊT BOM unlock - a thick field with tough plates: one bomb blast makes a hole
                d.hint = "Dùng Vịt Bom phá đĩa";
                Mix(d, 70, 470, 240, 440, "glass", "soap", "plates", "glass", "vase");
                d.blocks.Add(B("bathbomb", 150, 490)); d.blocks.Add(B("bathbomb", 390, 490));
                Fill(d, "soap", 190, 350, 490, 490);
                return Ducks(d, "normal", "normal", "normal");
            case 13:   // MEDIUM: rubber pads - a stone wall hides the pile, bank off the side pads to get in
                d.hint = "Nảy đệm cao su vào";
                Pic(d, "fish", 15, 205);
                Mix(d, 150, 390, 360, 480, "vase", "glass", "soap");
                StoneRow(d, 190, 350, 540);   // corners open: a straight shot still does something, a pad bank does more
                Mix(d, 70, 70, 360, 480, "glass", "soap"); Mix(d, 470, 470, 360, 480, "soap", "glass");
                Pad(d, 40, 420, 14, 150); Pad(d, 500, 420, 14, 150);
                Fill(d, "soap", 150, 390, 610, 610);
                return Ducks(d, "normal", "normal", "normal");
            case 14:   // EASY: VỊT SÉT unlock - a rack of bait ducks: break it and bump three ducks in one shot
                d.hint = "Húc tung đàn vịt";
                Pic(d, "flower", 14, 205);
                Fill(d, "soap", 150, 390, 410, 410);
                Bait(d, 270, 580, 248, 542, 292, 542, 226, 504, 270, 504, 314, 504);
                Mix(d, 70, 110, 450, 650, "glass", "soap"); Mix(d, 430, 470, 450, 650, "soap", "glass");
                return Ducks(d, "normal", "normal", "normal");
            case 15:   // HARD milestone: two fortresses, doors facing the launcher (side doors left the bot 0/7 - nothing could reach the back rows)
                d.hint = "Bắn vào cửa pháo đài";
                Fort(d, 130, 460, "down", "plates"); Fort(d, 410, 460, "down", "plates");
                d.blocks.Add(B("bathbomb", 270, 300)); d.blocks.Add(B("soap", 230, 290)); d.blocks.Add(B("glass", 310, 290));   // top: a bath-bomb cluster right over the corridor (a full row up there was out of reach behind the forts)
                Mix(d, 110, 430, 680, 680, "soap", "vase", "glass");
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
                d.hint = "Châm cả dây bom";
                Pic(d, "apple", 14, 205);
                for (int i = 0; i < 6; i++) d.blocks.Add(B("bathbomb", 70 + i * 80, 420));
                Fill(d, "soap", 70, 470, 380, 380); Mix(d, 110, 430, 460, 460, "glass", "soap");
                for (int i = 0; i < 7; i++) d.blocks.Add(B("plates", 90 + i * 60, 540));
                d.blocks.Add(B("stone", 230, 600)); d.blocks.Add(B("stone", 310, 600));
                Mix(d, 110, 430, 660, 700, "glass", "vase", "soap");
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
                Duck(d, 230, 490, "heavy"); Duck(d, 310, 490); Duck(d, 270, 570, "bomb");
                return d;

            // ---------------- 21-25 ----------------
            case 21:   // MEDIUM: whirlpool - shots that pass by it curl round; the pile hides behind a stone shield
                d.hint = "Bắn lệch, xoáy cuốn vào";
                Pic(d, "cat", 14, 205);
                Mix(d, 150, 390, 380, 480, "glass", "vase", "soap");
                StoneRow(d, 190, 350, 540);
                Mix(d, 70, 70, 380, 520, "soap", "glass"); Mix(d, 470, 470, 380, 520, "glass", "soap");
                Whirl(d, 270, 650, 60);
                return Ducks(d, "normal", "normal", "normal");
            case 22:   // HARD: ice lanes (2 hits) guard the middle; float rings above, a pipe straight up through
                d.hint = "Phá băng, đẩy phao lên";
                Mix(d, 110, 430, 250, 250, "glass", "vase", "soap", "glass");   // thinned for the 10-duck cap
                Ring(d, 190, 330); Ring(d, 350, 330);
                Fill(d, "ice", 150, 390, 410, 410);
                Mix(d, 150, 390, 480, 520, "glass", "vase", "soap", "glass");
                Pipe(d, 270, 700, 270, 330);
                Duck(d, 70, 520); Duck(d, 470, 520); Duck(d, 270, 790, "heavy");
                return d;
            case 23:   // MEDIUM: a sliding pad guards the fort door; the ducks are up top and shoot down
                d.hint = "Canh đệm trượt";
                Fort(d, 270, 600, "up");
                MovingPad(d, 270, 390, 110, 14, 150, 1.2f);
                Mix(d, 70, 150, 420, 780, "glass", "vase", "soap"); Mix(d, 390, 470, 420, 780, "soap", "glass", "vase");
                Fill(d, "soap", 190, 350, 790, 790);
                Duck(d, 150, 260); Duck(d, 270, 240, "heavy"); Duck(d, 390, 260);
                return d;
            case 24:   // HARD: three narrow shelves; ducks on both side walls level with the legs
                d.hint = "Bắn ngang gãy chân kệ";
                Mix(d, 150, 390, 250, 290, "vase", "glass", "soap");
                d.blocks.AddRange(Shelf(270, 400, 300, "vase", "glass", "vase", "glass", "vase"));
                d.blocks.AddRange(Shelf(270, 510, 300, "glass", "plates", "glass", "plates", "glass"));
                d.blocks.AddRange(Shelf(270, 620, 300, "soap", "vase", "soap", "vase", "soap"));
                Fill(d, "soap", 150, 390, 760, 760);
                Duck(d, 62, 455, "heavy"); Duck(d, 478, 455); Duck(d, 62, 570); Duck(d, 478, 570);
                return d;
            case 25:   // EXTREME milestone: the fort's door faces a whirlpool; ducks come from the side walls and from below
                d.hint = "Xoáy cuốn vào cửa";
                Fort(d, 270, 420, "down", "vase"); Treasure(d, 270, 420);   // treasure in the fort; vase shell (was 3-hit plates) for the 10-duck cap
                Mix(d, 70, 150, 380, 500, "vase", "glass"); Mix(d, 390, 470, 380, 500, "glass", "vase");   // shorter side piles for the 10-duck cap
                Whirl(d, 270, 610, 62);
                Ring(d, 130, 720); Ring(d, 410, 720);
                Duck(d, 62, 630, "heavy"); Duck(d, 478, 630); Duck(d, 270, 800, "bomb");
                return d;

            // ---------------- 26-30 ----------------
            case 26:   // MEDIUM: ducks in the middle, a bath-bomb chain on each side - shoot sideways to light them
                d.hint = "Bắn ngang châm dây bom";
                Pic(d, "rainbow", 14, 205);
                foreach (var p in new[] { new Vector2(80, 650), new Vector2(150, 575), new Vector2(80, 500), new Vector2(150, 425) }) d.blocks.Add(B("bathbomb", p.x, p.y));
                foreach (var p in new[] { new Vector2(460, 650), new Vector2(390, 575), new Vector2(460, 500), new Vector2(390, 425) }) d.blocks.Add(B("bathbomb", p.x, p.y));
                Mix(d, 80, 150, 720, 760, "glass", "vase"); Mix(d, 390, 460, 720, 760, "vase", "glass");
                Mix(d, 70, 470, 380, 380, "glass", "soap", "vase");
                Mix(d, 230, 310, 760, 800, "plates", "glass", "soap");
                Duck(d, 270, 440); Duck(d, 270, 530, "bomb"); Duck(d, 270, 620);
                return d;
            case 27:   // HARD: a duck inside a laser grid; two more on the side walls; a pipe pops out at the grid corner
                d.hint = "Laser xoá cả hàng";
                Fill(d, "soap", 110, 430, 420, 580);
                d.blocks.RemoveAll(b => b.type == "soap" && b.x >= 229 && b.x <= 311 && b.y >= 459 && b.y <= 541);
                foreach (var b in d.blocks.ToArray())
                {
                    if (b.type != "soap") continue;
                    bool hz = b.x == 110 && (b.y == 460 || b.y == 540), vt = (b.y == 420 && (b.x == 190 || b.x == 350)) || (b.y == 580 && b.x == 270);
                    if (hz) { b.type = "laser"; b.dir = "h"; } else if (vt) { b.type = "laser"; b.dir = "v"; }
                }
                Mix(d, 110, 430, 260, 300, "vase", "plates", "glass");
                Mix(d, 110, 430, 700, 700, "glass", "vase", "glass");
                Pipe(d, 70, 810, 470, 340);
                Duck(d, 270, 500, "heavy"); Duck(d, 60, 500); Duck(d, 480, 500);
                return d;
            case 28:   // MEDIUM breather: ducks on both side walls, a tall pile in the middle, a sliding pad for bank shots
                d.hint = "Nảy đệm trượt";
                Mix(d, 190, 350, 260, 740, "vase", "glass", "soap", "glass", "plates");
                d.blocks.Add(B("stone", 270, 420)); d.blocks.Add(B("stone", 270, 620));
                d.blocks.Add(B("bathbomb", 190, 520)); d.blocks.Add(B("bathbomb", 350, 520));
                MovingPad(d, 270, 820, 150, 14, 110, 1.4f);
                Duck(d, 70, 440); Duck(d, 70, 660, "heavy"); Duck(d, 470, 440, "heavy"); Duck(d, 470, 660);
                return d;
            case 29:   // HARD: domino -> laser -> fort; two ducks stand in the alley between the pile and the fort
                d.hint = "Domino → laser → bom";
                Snake(d, 2, new Vector2(70, 640), new Vector2(250, 640));
                d.blocks.Add(LZ(272, 640, "v"));
                Fort(d, 400, 480, "left");
                Mix(d, 70, 190, 300, 560, "glass", "vase", "soap");
                Mix(d, 230, 470, 240, 240, "plates", "glass", "vase");
                Whirl(d, 430, 650, 52);
                Pipe(d, 110, 790, 460, 330);
                Duck(d, 255, 430); Duck(d, 255, 530, "bomb"); Duck(d, 270, 800, "heavy");
                return d;
            default:   // 30 - EXTREME finale: the ducks are locked in a stone cage; the only ways out are the two pipes
                d.hint = "Chui cống để thoát";
                StoneRow(d, 150, 390, 690); StoneCol(d, 150, 730, 850); StoneCol(d, 390, 730, 850);
                Pipe(d, 195, 735, 70, 215); Pipe(d, 345, 735, 470, 215);
                Duck(d, 235, 800, "heavy"); Duck(d, 305, 800, "bomb"); Duck(d, 270, 845);
                Fort(d, 270, 460, "up", "vase"); Treasure(d, 270, 460);
                Mix(d, 150, 390, 240, 240, "glass", "soap", "vase", "plates");
                Mix(d, 70, 70, 340, 580, "plates", "vase", "glass");
                Mix(d, 470, 470, 340, 580, "vase", "plates", "glass");
                d.blocks.Add(B("bathbomb", 70, 290)); d.blocks.Add(B("bathbomb", 470, 290));
                foreach (var b in d.blocks) if ((b.x == 70 || b.x == 470) && b.y == 460) { b.type = "laser"; b.dir = "h"; b.r = 16; }
                return d;
        }
    }
}
