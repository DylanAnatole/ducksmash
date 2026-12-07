using System.Collections.Generic;
using UnityEngine;

// Nạp model FBX sinh từ Blender (repo ducksmashmesh) thay cho hình ghép khối cầu/hộp trong Art.cs.
//   Assets/Resources/DuckMeshes/Duck_<kind>.fbx    vịt: normal, heavy, bomb, zap, rocket, rainbow
//   Assets/Resources/PropMeshes/Prop_<type>.fbx    khối: cookie, gold, glass, vase, soap, plates, bathbomb, ring, domino,
//                                                  ice, crate, chest, tnt, stone, laser, screw, plank, pixel, boss, bumper
//   Assets/Resources/BoardMeshes/Board.fbx         bồn tắm + vòi + xà phòng + bọt (Tub) và thảm (Rug)
//   Assets/Resources/ExtraMeshes/Extra_<name>.fbx  dock, hammer, balloon, drain, debris, shelf
// Vertex color đã nướng sẵn AO; UV thứ hai "OutlineFlag" cho biết phần nào có viền mực (đọc vào uv3.w).
// Cần bật Read/Write trong Import Settings của các FBX.
// Thiếu file nào thì phần đó tự quay về hình cũ trong Art.cs.
//
// Màu từng phần nằm trong vertex color -> dùng shader Toon với _UseVC = 1 (giống Art.Bake).
// KHÔNG gọi Art.Bake() trên model nạp từ FBX (Bake ghi đè vertex color bằng màu vật liệu): kiểm tra bằng DuckMeshArt.IsMesh().
public static class DuckMeshArt
{
    // Nếu trong Unity vịt quay lưng về hướng bắn, đổi thành 180.
    const float ForwardFixY = 180f;

    static readonly Dictionary<string, Mesh> outlineReady = new Dictionary<string, Mesh>();
    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() { outlineReady.Clear(); mats.Clear(); extraMeshes.Clear(); rainbowDone.Clear(); rugDone.Clear(); }

    // Mọi model nạp từ FBX có một con rỗng tên "__mesh" (đi theo khi GameController clone template),
    // để biết mà bỏ qua Art.Bake
    const string Marker = "__mesh";
    public static bool IsMesh(Transform v) => v != null && v.Find(Marker) != null;
    static void Mark(Transform root) => new GameObject(Marker).transform.SetParent(root, false);

    // ------------------------------------------------------------------ vịt
    // true nếu dùng FBX; false nếu quay về Art.Duck (khi đó vẫn cần Art.Bake như cũ)
    public static bool TryDuck(Transform parent, string kind, float outline, out Transform root, out Transform ring)
    {
        var prefab = Resources.Load<GameObject>("DuckMeshes/Duck_" + kind);
        if (prefab == null) { root = Art.Duck(parent, kind, out ring); return false; }

        var go = Object.Instantiate(prefab, parent, false);
        go.name = "Duck_" + kind;
        root = go.transform;
        root.localPosition = Vector3.zero; root.localScale = Vector3.one;
        root.localRotation = Quaternion.Euler(0, ForwardFixY, 0);

        // FBX không có tầng "Body" (tránh lỗi đổi trục khi lồng empty) -> tạo ở đây, vì GameController nhún/nghiêng d.body
        var body = new GameObject("Body").transform; body.SetParent(root, false);
        var parts = new List<Transform>(); foreach (Transform c in root) if (c != body) parts.Add(c);
        foreach (var c in parts) c.SetParent(body, true);

        float gloss = kind == "heavy" ? 0.95f : 0.85f;
        foreach (var t in root.GetComponentsInChildren<Transform>(true))
            if (t.name.StartsWith("Eye")) t.name = "Eye";             // GameController tìm đúng tên "Eye" để chớp mắt
        Dress(root, "duck_" + kind, gloss, outline, kind == "heavy" ? new Color(0.9f, 1f, 1.14f) : Color.white,   // heavy: cool steel-blue sheen instead of flat grey
            kind == "rainbow" ? Color.white : new Color(1f, 0.83f, 0.3f));

        ring = Art.Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.02f, 0), new Vector3(1.45f, 0.01f, 1.45f),
                        Art.RingShared(new Color(0.37f, 0.9f, 0.37f, 0.75f)));
        ring.name = "Ring";
        Mark(root);
        go.AddComponent<DuckIdle>();   // vỗ cánh (xem DuckIdle.cs)
        if (kind == "rainbow") RainbowPaint(root);   // the model's lavender body -> real rainbow bands
        if (kind != "normal" && kind != "heavy") go.AddComponent<DuckKindFx>().Kind = kind;   // fuse / flame / arcs / sparkle
        return true;
    }

    // Rainbow duck: every lavender vertex (body + wings) gets a hue from its height, waterline = red ... top = violet,
    // keeping the baked AO brightness. Beak, cheeks, eyes and the existing wing stripes keep their colours.
    static readonly HashSet<Mesh> rainbowDone = new HashSet<Mesh>();
    static void RainbowPaint(Transform root)
    {
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (mf.name != "BodyMesh" && !mf.name.StartsWith("Wing")) continue;
            var m = mf.sharedMesh; if (m == null || rainbowDone.Contains(m)) continue;
            var cols = m.colors; var verts = m.vertices; if (cols.Length != verts.Length) continue;
            bool wing = mf.name.StartsWith("Wing");
            for (int i = 0; i < cols.Length; i++)
            {
                Color.RGBToHSV(cols[i], out float h, out float sat, out float v);
                if (h < 0.62f || h > 0.92f || sat > 0.6f || v < 0.3f) continue;   // only the lavender coat
                var p = verts[i];
                float k = wing ? Mathf.InverseLerp(-0.58f, 0.07f, p.z) : Mathf.InverseLerp(0.3f, 1.2f, p.y) * 0.55f + Mathf.InverseLerp(-0.7f, 0.6f, p.z) * 0.5f;   // diagonal bands: red at the tail and waterline, violet on the head - reads from the side and from above
                if (!wing) k = Mathf.InverseLerp(0.22f, 0.86f, k);   // stretch so the body shows the whole spectrum, not mostly green
                var c = Color.HSVToRGB(Mathf.Clamp(k, 0f, 1f) * 0.8f, 0.7f, Mathf.Clamp01(v * 1.03f)); c.a = cols[i].a;
                cols[i] = c;
            }
            m.colors = cols; rainbowDone.Add(m);
        }
    }

    // ------------------------------------------------------------------ khối
    // Kích thước chuẩn lúc dựng trong Blender (đơn vị Unity) — phải khớp REF trong Blender/build_props.py
    static readonly Dictionary<string, float> RoundRef = new Dictionary<string, float>
    {
        { "cookie", 0.64f }, { "gold", 0.64f }, { "glass", 0.64f }, { "soap", 0.64f }, { "ice", 0.64f }, { "laser", 0.64f },
        { "vase", 0.68f }, { "plates", 0.68f }, { "bathbomb", 0.68f }, { "tnt", 0.68f },
        { "ring", 0.80f }, { "screw", 0.48f }, { "boss", 2.32f },
    };
    static readonly Dictionary<string, Vector2> RectRef = new Dictionary<string, Vector2>
    {
        { "crate", new Vector2(0.72f, 0.72f) }, { "stone", new Vector2(0.72f, 0.72f) }, { "chest", new Vector2(1.0f, 0.8f) },
        { "domino", new Vector2(0.2f, 0.64f) }, { "plank", new Vector2(2.0f, 0.68f) }, { "pixel", new Vector2(0.5f, 0.5f) },
    };

    // d = đường kính (khối tròn), w/h = kích thước (khối chữ nhật), đều theo đơn vị thế giới như Art.cs nhận
    public static bool TryBlock(string type, float d, float w, float h, string dir, Color color, Transform parent, out Transform v, int variant = 0)
    {
        v = null;
        // look variants (Blender/build_variants.py): same rules, another shape; missing file -> the base shape
        string file = variant > 0 ? type + "_v" + variant : type;
        var prefab = Resources.Load<GameObject>("PropMeshes/Prop_" + file);
        if (prefab == null) { file = type; prefab = Resources.Load<GameObject>("PropMeshes/Prop_" + type); }
        if (prefab == null) return false;
        var go = Object.Instantiate(prefab, parent, false);
        go.name = type;
        v = go.transform;
        v.localPosition = Vector3.zero; v.localRotation = Quaternion.identity; v.localScale = Vector3.one;

        // scale các con trực tiếp (gốc giữ scale 1 vì GameController nhân thêm vào view.localScale)
        Vector3 s = Vector3.one; var rot = Quaternion.identity;
        if (RoundRef.TryGetValue(type, out var rd)) s = Vector3.one * (d / rd);
        else if (RectRef.TryGetValue(type, out var rr))
        {
            if (type == "domino" && w > h) { rot = Quaternion.Euler(0, 90, 0); s = new Vector3(h / rr.x, 1, w / rr.y); }
            else s = new Vector3(w / rr.x, 1, h / rr.y);
        }
        foreach (Transform c in v)
        {
            c.localPosition = rot * Vector3.Scale(c.localPosition, s);
            c.localRotation = rot * c.localRotation;
            c.localScale = Vector3.Scale(c.localScale, s);
        }

        float gloss = type == "screw" ? 0.9f : type == "chest" ? 0.7f : 0.4f;
        var tint = type == "pixel" ? Color.Lerp(color, new Color(1f, 0.97f, 0.95f), 0.1f) : Color.white;
        Dress(v, "prop_" + file, gloss, PropOutline, tint, type == "bathbomb" ? Color.white : new Color(1f, 0.83f, 0.3f));
        if (file != type) new GameObject("__var_" + file).transform.SetParent(v, false);   // BlockShatter picks the matching pieces

        var arrow = v.Find("Arrow");
        if (arrow != null && dir != "h") arrow.localRotation = Quaternion.Euler(0, 90, 0) * arrow.localRotation;
        Mark(v);
        { var pi = v.gameObject.AddComponent<PropIdle>(); pi.Kind = type; pi.FracKey = file; }   // chuyển động nhẹ lúc đứng yên (xem PropIdle.cs); cracks use the variant's own pieces
        return true;
    }

    // how many look variants a block type has (Prop_<type>_v1.._vN); the game picks one per block position
    public static int VariantCount(string type) => type == "glass" || type == "soap" || type == "vase" ? 6 : type == "stone" || type == "plates" || type == "domino" || type == "bathbomb" || type == "ring" || type == "cookie" || type == "crate" ? 5 : 0;   // every breakable family has 5 looks (v1..v5) besides the original

    // ------------------------------------------------------------------ bàn chơi
    // Bồn tắm + thảm. Đặt đúng tọa độ thế giới như GameController.BuildTub/BuildDecor (bồn 484 x 720 px, bo góc 46 px).
    public static bool TryBoard(Transform world, float outline)
    {
        var prefab = Resources.Load<GameObject>("BoardMeshes/Board");
        if (prefab == null) return false;
        var go = Object.Instantiate(prefab, world, false);
        go.name = "BoardMesh";
        var t = go.transform; t.localPosition = Vector3.zero; t.localRotation = Quaternion.identity; t.localScale = Vector3.one;
        foreach (var mr in t.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = mr.GetComponent<MeshFilter>();
            bool rug = mr.name == "Rug";
            if (mf != null) mf.sharedMesh = WithOutlineNormals(mf.sharedMesh, "board_" + mr.name);
            if (rug && mf != null) TintRug(mf.sharedMesh);
            mr.sharedMaterial = VcMat(rug ? 0.2f : 0.85f, outline, rug ? new Color(0.72f, 0.8f, 0.98f) : Color.white, false);   // rug dimmed to a soft sky blue: pure white glared on the night floor
            if (rug) { mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; }
            if (App.Mobile) { mr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; mr.receiveShadows = false; }
        }
        Mark(t);
        return true;
    }

    // the rug rim: grey-white -> blue (darker navy-ish outer lip, light sky inner lip), matching the navy + gold UI
    static readonly HashSet<Mesh> rugDone = new HashSet<Mesh>();
    static void TintRug(Mesh m)
    {
        if (m == null || rugDone.Contains(m)) return;
        var cols = m.colors; if (cols.Length == 0) return;
        Color dark = new Color(0.3f, 0.45f, 0.82f), light = new Color(0.86f, 0.92f, 1f);
        for (int i = 0; i < cols.Length; i++) { var c = Color.Lerp(dark, light, Mathf.InverseLerp(0.78f, 0.92f, cols[i].r)); c.a = cols[i].a; cols[i] = c; }
        m.colors = cols; rugDone.Add(m);
    }

    // ------------------------------------------------------------------ mesh phụ (Models/FBX/Extras + Prop_bumper)
    //   Assets/Resources/ExtraMeshes/Extra_<name>.fbx : dock, hammer, balloon, drain, debris, shelf

    // Đệm cao su (thay Art.Bumper). Model dọc theo Z, dài 1, dày 0.3.
    public static bool TryBumper(Transform parent, float w, float h, out Transform v)
    {
        v = null;
        var prefab = Resources.Load<GameObject>("PropMeshes/Prop_bumper");
        if (prefab == null) return false;
        var go = Object.Instantiate(prefab, parent, false); go.name = "Bumper"; v = go.transform;
        float thick = Mathf.Max(Mathf.Min(w, h), 0.3f), len = Mathf.Max(Mathf.Max(w, h), thick);   // giống Art.Bumper
        var s = new Vector3(thick / 0.3f, thick / 0.3f, len);
        var rot = h >= w ? Quaternion.identity : Quaternion.Euler(0, 90, 0);
        foreach (Transform c in v) { c.localPosition = rot * Vector3.Scale(c.localPosition, s); c.localRotation = rot * c.localRotation; c.localScale = Vector3.Scale(c.localScale, s); }
        Dress(v, "prop_bumper", 0.8f, PropOutline, Color.white, Color.white);   // yellow rubber: never mistaken for the pink soap next to it
        Mark(v);
        v.gameObject.AddComponent<PropIdle>().Kind = "bumper";
        return true;
    }

    // Bệ phóng lá sen (BuildDocks): gắn vào root "Dock" thay cho 2 hình trụ.
    public static bool TryDock(Transform dockRoot)
    {
        var prefab = Resources.Load<GameObject>("ExtraMeshes/Extra_dock");
        if (prefab == null) return false;
        var go = Object.Instantiate(prefab, dockRoot, false); go.name = "DockMesh";
        Dress(go.transform, "dock", 0.45f, 0f, Color.white, Color.white);
        foreach (var r in go.GetComponentsInChildren<Renderer>()) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = !App.Mobile; }
        return true;
    }

    // Búa booster: gắn vào root "Hammer" (cán theo +X, đầu búa ở x = 1.35) thay cho 3 khối.
    public static bool TryHammer(Transform hammerRoot) => Attach(hammerRoot, "hammer", 0.7f);

    // Bóng nước booster: thay mesh của khối cầu (đường kính 1) bằng quả bóng có núm buộc.
    public static void SwapBalloon(Transform sphere)
    {
        var mesh = ExtraMesh("Extra_balloon", "Mesh");
        if (mesh == null) return;
        sphere.GetComponent<MeshFilter>().sharedMesh = mesh;
        sphere.GetComponent<MeshRenderer>().sharedMaterial = VcMat(0.95f, 0f, Color.white, false);
    }

    // Miệng cống (PortalView): vành nổi màu theo cặp + nắp lưới chrome. D = đường kính cổng (đơn vị thế giới).
    public static bool TryDrain(Transform parent, Vector3 pos, float D, Color pairColor)
    {
        var prefab = Resources.Load<GameObject>("ExtraMeshes/Extra_drain");
        if (prefab == null) return false;
        var go = Object.Instantiate(prefab, parent, false); go.name = "Drain";
        var t = go.transform; t.position = pos; t.localScale = Vector3.one * D * 1.1f;
        foreach (var mr in t.GetComponentsInChildren<MeshRenderer>(true))
        {
            mr.sharedMaterial = VcMat(0.9f, 0f, mr.name == "Mesh" ? pairColor : Color.white, true);
            NoShadow(mr);
        }
        return true;
    }

    // Mảnh vỡ (SpawnBit): Cube -> mảnh góc cạnh, Sphere -> mẩu tròn méo, Cylinder -> mảnh đĩa. Màu vẫn do Art.Mat(c) quyết định.
    public static void SwapDebris(Transform bit, PrimitiveType type)
    {
        string part = type == PrimitiveType.Cube ? "Shard" : type == PrimitiveType.Sphere ? "Crumb" : type == PrimitiveType.Cylinder ? "PlateShard" : null;
        var mesh = part == null ? null : ExtraMesh("Extra_debris", part);
        if (mesh != null) bit.GetComponent<MeshFilter>().sharedMesh = mesh;
    }

    // Kệ trang trí sau vòi nước (tùy chọn, BuildDecor). Đặt sẵn ở tọa độ thế giới.
    public static bool TryShelf(Transform decorRoot) => Attach(decorRoot, "shelf", 0.5f);

    static bool Attach(Transform parent, string name, float gloss)
    {
        var prefab = Resources.Load<GameObject>("ExtraMeshes/Extra_" + name);
        if (prefab == null) return false;
        var go = Object.Instantiate(prefab, parent, false); go.name = "Extra_" + name;
        go.transform.localPosition = Vector3.zero; go.transform.localRotation = Quaternion.identity; go.transform.localScale = Vector3.one;
        Dress(go.transform, "extra_" + name, gloss, PropOutline, Color.white, Color.white);
        Mark(go.transform);
        return true;
    }

    static readonly Dictionary<string, Mesh> extraMeshes = new Dictionary<string, Mesh>();
    static Mesh ExtraMesh(string file, string part)
    {
        string key = file + "/" + part;
        if (extraMeshes.TryGetValue(key, out var m)) return m;
        var prefab = Resources.Load<GameObject>("ExtraMeshes/" + file);
        if (prefab != null)
            foreach (var mf in prefab.GetComponentsInChildren<MeshFilter>(true))
                if (mf.name == part) { m = mf.sharedMesh; break; }
        extraMeshes[key] = m;
        return m;
    }

    // Mảnh vỡ của BlockShatter: cùng vật liệu toon + vertex color như khối, không viền mực (mảnh bay nhanh, mép cắt hở).
    public static void DressFragments(Transform root, string type)
    {
        float gloss = type == "chest" ? 0.7f : 0.4f;
        Dress(root, "frag_" + type, gloss, 0f, Color.white, Color.white);
    }

    // ------------------------------------------------------------------ one basic colour per family
    // Every look variant of a family wears the SAME plain colour, and no two families share one, so a piece is never
    // mistaken for another while aiming: soap red-pink, glass green, vase orange, plates blue, bath bomb purple, ring yellow,
    // domino black-and-white.
    // White / dark parts (labels, eyes, plate bodies) stay as they are; only the coloured parts are moved onto the family hue,
    // with saturation and brightness kept in a calm band (no neon, no glare).
    const float PlatesHue = 0.6f;
    static float FamilyHue(string key)
    {
        int us = key.IndexOf('_'); if (us < 0) return -1f;
        string t = key.Substring(us + 1); int v = t.IndexOf("_v"); if (v >= 0) t = t.Substring(0, v);
        switch (t)
        {
            case "soap": return 0.965f;
            case "glass": return 0.37f;
            case "vase": return 0.07f;
            case "plates": return PlatesHue;   // plates stay white with a blue rim
            case "bathbomb": return 0.76f;
            case "ring": return 0.135f;
            case "bumper": return 0.13f;
            case "stone": return 3f;    // special: all grey - the unbreakable wall never looks like a coloured breakable
            case "domino": return 2f;
            case "laser": return 2.2f;   // plum-navy gadget (2.2): softer than the domino charcoal, still dark    // charcoal gadget with white parts: never the purple of a bath bomb   // special: classic black-and-white domino (no hue at all)
            default: return -1f;
        }
    }
    static readonly Dictionary<Mesh, Mesh> recolored = new Dictionary<Mesh, Mesh>();
    static Mesh Recolor(Mesh src, float hue)
    {
        if (recolored.TryGetValue(src, out var done) && done != null) return done;
        var cs = src.colors; if (cs == null || cs.Length == 0) { recolored[src] = src; return src; }
        var m = Object.Instantiate(src); m.name = src.name + "_fam";
        for (int i = 0; i < cs.Length; i++)
        {
            Color.RGBToHSV(cs[i], out var h, out var sat, out var val);
            if (hue > 2.5f && sat < 0.22f && val >= 0.6f) { var gr = new Color(0.66f, 0.67f, 0.73f) * Mathf.Lerp(0.95f, 1.08f, val); gr.a = cs[i].a; cs[i] = gr; continue; }   // stone: white parts go light grey
            if (hue > 1f && hue < 2.5f && sat < 0.22f && val >= 0.6f) { var w = new Color(0.96f, 0.95f, 0.92f) * Mathf.Lerp(0.92f, 1f, val); w.a = cs[i].a; cs[i] = w; continue; }   // domino body: one plain white
            if (hue < 1f && hue != PlatesHue && sat < 0.22f && val > 0.75f)
            {   // white body parts take a pale wash of the family colour, so a white soap bar or bottle never reads as a plate / domino
                var w = Color.HSVToRGB(hue, 0.16f, Mathf.Min(val, 0.97f)); w.a = cs[i].a; cs[i] = w; continue;
            }
            if (sat < 0.22f || val < 0.3f) continue;   // whites, greys and dark details keep their look
            var c = hue > 2.5f ? new Color(0.55f, 0.57f, 0.63f) * Mathf.Lerp(0.85f, 1.15f, val) : hue > 2.1f ? new Color(0.33f, 0.29f, 0.5f) * Mathf.Lerp(0.9f, 1.25f, val) : hue > 1f ? new Color(0.2f, 0.2f, 0.25f) * Mathf.Lerp(0.9f, 1.25f, val) : Color.HSVToRGB(hue, Mathf.Clamp(sat, 0.45f, 0.78f), Mathf.Clamp(val, 0.58f, 0.93f));
            c.a = cs[i].a; cs[i] = c;
        }
        m.colors = cs;
        recolored[src] = m; recolored[m] = m;
        return m;
    }

    // ------------------------------------------------------------------ chung
    // thinner prop outline (was 0.0017): dense boards read cleaner, items still separate from each other
    const float PropOutline = 0.0012f;
    static void Dress(Transform root, string key, float gloss, float outline, Color tint, Color sparkCol)
    {
        foreach (var mr in root.GetComponentsInChildren<MeshRenderer>(true))
        {
            var mf = mr.GetComponent<MeshFilter>();
            switch (mr.name)
            {
                case "Spark":
                    mr.sharedMaterial = Art.Mat(sparkCol, 0.5f, 0, 2.5f, 0f); NoShadow(mr); continue;
                case "Glow":
                    mr.sharedMaterial = Art.Mat(new Color(0.545f, 0.36f, 1f), 1f, 0, 1.2f); NoShadow(mr); continue;
                case "Arrow":
                    mr.sharedMaterial = Art.Mat(Color.white, 0.6f, 0, 1f); NoShadow(mr); continue;
                case "IceShell":
                    mr.sharedMaterial = Art.FadeShared(new Color(0.8f, 0.95f, 1f, 0.62f)); NoShadow(mr); continue;
            }
            bool main = mr.name == "BodyMesh" || mr.name == "Mesh" || mr.name.StartsWith("Plate") || mr.name.StartsWith("Wing");
            if (main && mf != null) mf.sharedMesh = WithOutlineNormals(mf.sharedMesh, key + "_" + mr.name);
            if (mf != null && mf.sharedMesh != null) { float fh = FamilyHue(key); if (fh >= 0f) mf.sharedMesh = Recolor(mf.sharedMesh, fh); }
            mr.sharedMaterial = VcMat(gloss, main ? outline : 0f, tint, true);
            if (!main || App.Mobile) NoShadow(mr);
        }
    }
    static void NoShadow(Renderer r) { r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false; }

    // Toon + vertex color, cùng thông số với Art.BakedMat. tint nhân vào vertex color (dùng cho ô pixel).
    static Material VcMat(float gloss, float outline, Color tint, bool ground)
    {
        string key = gloss + "|" + outline + "|" + ColorUtility.ToHtmlStringRGBA(tint) + "|" + ground;
        if (mats.TryGetValue(key, out var m) && m != null) return m;
        var holder = Resources.Load<Material>(outline > 0f ? "ToonMat" : "ToonFlatMat");
        var sh = holder != null ? holder.shader : Shader.Find(outline > 0f ? "DuckSmash/Toon" : "DuckSmash/ToonFlat");
        m = new Material(sh) { color = tint, enableInstancing = true };
        m.SetFloat("_UseVC", 1); m.SetFloat("_Gloss", gloss); m.SetFloat("_Outline", outline); m.SetFloat("_Ground", ground ? 1 : 0);
        var ink = new Color(0.4f, 0.32f, 0.52f);   // softer plum ink (the old near-black made a busy board look heavy)
        // tinted (pixel-picture) cells: outline in a deeper shade of the cell's own colour, so a picture reads as one solid
        // shape instead of a grid of ink-boxed cubes
        if (tint != Color.white) { var deep = tint * 0.62f; deep.a = 1f; ink = Color.Lerp(deep, ink, 0.3f); }
        m.SetColor("_OutlineColor", ink); m.SetColor("_ShadowTint", new Color(0.74f, 0.72f, 0.88f));
        if (outline <= 0f) m.EnableKeyword("NO_OUTLINE");
        mats[key] = m;
        return m;
    }

    // Shader Toon đọc pháp tuyến đã làm mượt cho viền ở uv3.xyz và cờ bật viền ở uv3.w (xem Art.SmoothOutlineNormals)
    static Mesh WithOutlineNormals(Mesh src, string key)
    {
        if (outlineReady.TryGetValue(key, out var cached) && cached != null) return cached;
        var mesh = Object.Instantiate(src); mesh.name = src.name + "_outline";
        var verts = mesh.vertices; var norms = mesh.normals;
        // cờ viền theo từng phần (UV thứ hai "OutlineFlag", u = 1/0), giống Art.Bake: chi tiết nhỏ không có viền mực
        var flags = new List<Vector2>(); mesh.GetUVs(1, flags);
        bool hasFlags = flags.Count == verts.Length;
        var sum = new Dictionary<Vector3Int, Vector3>();
        Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 2000f), Mathf.RoundToInt(p.y * 2000f), Mathf.RoundToInt(p.z * 2000f));
        for (int i = 0; i < verts.Length; i++) { var k = Key(verts[i]); sum.TryGetValue(k, out var s); sum[k] = s + norms[i]; }
        var uv = new List<Vector4>(verts.Length);
        for (int i = 0; i < verts.Length; i++)
        {
            var n = sum[Key(verts[i])]; n = n.sqrMagnitude > 1e-6f ? n.normalized : norms[i];
            uv.Add(new Vector4(n.x, n.y, n.z, hasFlags ? flags[i].x : 1f));
        }
        mesh.SetUVs(3, uv);
        outlineReady[key] = mesh;
        return mesh;
    }
}
