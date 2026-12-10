using System.Collections.Generic;
using UnityEngine;

// Original 3D toy-style art built from primitives, rendered with the DuckSmash/Toon shader
// (2-band cartoon light + glossy highlight + dark outline).
// Every builder returns a root Transform sized in world units (1 sim px = GameController.K).
public static class Art
{
    static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
    static Shader std, toon;
    static Shader Std => std != null ? std : (std = Shader.Find("Standard"));
    static Shader ToonShader
    {
        get
        {
            if (toon != null) return toon;
            var holder = Resources.Load<Material>("ToonMat");          // keeps the shader in builds
            toon = holder != null ? holder.shader : Shader.Find("DuckSmash/Toon");
            if (toon == null) toon = Std;
            return toon;
        }
    }

    // outline-free variant: a single pass per object (the Toon shader's outline pass costs a draw even when collapsed)
    static Shader flat;
    static Shader FlatShader
    {
        get
        {
            if (flat != null) return flat;
            var holder = Resources.Load<Material>("ToonFlatMat");
            flat = holder != null ? holder.shader : Shader.Find("DuckSmash/ToonFlat");
            if (flat == null) flat = ToonShader;
            return flat;
        }
    }
    static bool IsToon(Shader sh) => sh == ToonShader || sh == FlatShader;

    public static readonly Color OutlineCol = new Color(0.2f, 0.13f, 0.28f);

    // Play Mode runs without domain reload, so statics survive between sessions while the
    // materials/meshes they point to are destroyed on exit -> clear caches at every start.
    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        mats.Clear(); baked.Clear(); bakedMats.Clear();
        ringTex = null; swirlTex = null; swirlMat = null; std = null; toon = null; flat = null; lowSphere = null; midSphere = null; primMeshes.Clear();
    }

    // Cartoon material. smooth = highlight strength, metal brightens the highlight (for the Iron Duck).
    public static Material Mat(Color c, float smooth = 0.55f, float metal = 0f, float emission = 0f, float outline = 0f)
    {
        if (App.Mobile) outline = 0f;   // phones: no outline passes at all (ducks keep theirs via Bake)
        outline *= 0.55f;
        string key = ColorUtility.ToHtmlStringRGBA(c) + "|" + smooth + "|" + metal + "|" + emission + "|" + outline;
        if (mats.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(outline > 0f ? ToonShader : FlatShader) { color = c };
        m.SetFloat("_Gloss", Mathf.Clamp01(smooth + metal * 0.4f));
        m.SetFloat("_Outline", outline);
        m.SetColor("_OutlineColor", Color.Lerp(c, OutlineCol, 0.72f));   // tinted outline, softer than pure ink
        m.SetColor("_ShadowTint", new Color(0.74f, 0.72f, 0.88f));
        if (emission > 0) m.SetColor("_Emission", c * emission * 0.6f);
        m.enableInstancing = true;                              // many identical cookies/pixels -> few draw calls
        if (outline <= 0f) m.EnableKeyword("NO_OUTLINE");       // outline pass collapses to nothing (see Toon.shader)
        mats[key] = m;
        return m;
    }

    // Bath water: two scrolling caustic layers (DuckSmash/Water); falls back to the plain texture material.
    public static Material Water(Texture tex, Vector2 tiling)
    {
        var holder = Resources.Load<Material>("WaterMat");
        var sh = holder != null ? holder.shader : Shader.Find("DuckSmash/Water");
        if (sh == null) return Toon(Color.white, tex, tiling, 0.3f);
        var m = new Material(sh) { color = new Color(1.06f, 1.06f, 1.06f), mainTexture = tex, mainTextureScale = tiling };
        m.SetFloat("_Speed", 0.7f); m.SetFloat("_Sparkle", 0.22f); m.SetFloat("_Contrast", 0.5f);   // calmer caustics: the pieces on top read first
        if (tex is Texture2D t2 && t2.isReadable)
        {   // average colour of the caustic texture: the calm level the lines are pulled towards
            var px = t2.GetPixels32(); long r = 0, g = 0, bl = 0; int n = 0;
            for (int i = 0; i < px.Length; i += 7) { r += px[i].r; g += px[i].g; bl += px[i].b; n++; }
            m.SetColor("_Avg", new Color(r / (255f * n), g / (255f * n), bl / (255f * n), 1));
        }
        return m;
    }

    // Big textured surfaces (floor, water). On phones they cover most of the screen, so they use an
    // unlit texture shader tinted to match the lit toon look (flat surfaces facing the sun are uniformly lit anyway).
    public static Material Toon(Color c, Texture tex, Vector2 tiling, float gloss = 0.2f)
    {
        if (App.Mobile)
        {
            var holder = Resources.Load<Material>("UnlitTexMat");
            var sh = holder != null ? holder.shader : Shader.Find("DuckSmash/UnlitTex");
            if (sh != null) return new Material(sh) { color = c * 1.07f, mainTexture = tex, mainTextureScale = tiling };
        }
        var m = new Material(FlatShader) { color = c, mainTexture = tex, mainTextureScale = tiling };
        m.SetFloat("_Gloss", gloss); m.SetFloat("_Outline", 0f);
        m.SetColor("_ShadowTint", new Color(0.8f, 0.8f, 0.9f));
        return m;
    }

    // Unshared fading material (alpha animated per instance).
    // additive glow material (shock rings, flashes); falls back to alpha blend if the particle shader is missing
    static Shader addSh;
    public static Material Glow(Color c)
    {
        if (addSh == null) addSh = Shader.Find("Legacy Shaders/Particles/Additive");
        if (addSh == null || !addSh.isSupported) return Fade(c);
        var m = new Material(addSh) { renderQueue = 3000, mainTexture = RingTex() }; SetGlow(m, c); return m;   // hollow shock ring
    }
    public static void SetGlow(Material m, Color c)
    {
        if (m.HasProperty("_TintColor")) m.SetColor("_TintColor", new Color(c.r * 0.45f, c.g * 0.45f, c.b * 0.45f, c.a));
        else m.color = c;
    }

    static Shader fadeSh;
    static Shader FadeShader => fadeSh != null ? fadeSh : (fadeSh = Shader.Find("Sprites/Default"));
    public static Material Fade(Color c, float emission = 0f)
    {
        // unlit alpha blend (Sprites/Default): these are shadows, rings and glow beams, they never needed the
        // lit PBR Standard shader (heavy fragment cost + a variant compile hitch the first time one appears)
        var col = emission > 0 ? new Color(Mathf.Min(1f, c.r * (1 + emission * 0.4f)), Mathf.Min(1f, c.g * (1 + emission * 0.4f)), Mathf.Min(1f, c.b * (1 + emission * 0.4f)), c.a) : c;
        var m = new Material(FadeShader) { color = col };
        m.renderQueue = 3000;
        return m;
    }

    // selection ring: soft-edged circle outline instead of a flat translucent disc
    static Texture2D ringTex;
    public static Material RingShared(Color c)
    {
        string key = "ring" + ColorUtility.ToHtmlStringRGBA(c);
        if (mats.TryGetValue(key, out var m) && m != null) return m;
        m = Fade(c); m.mainTexture = RingTex(); mats[key] = m;
        return m;
    }
    static Texture2D swirlTex; static Material swirlMat;
    public static Material SwirlMat()
    {
        if (swirlMat != null) return swirlMat;
        if (swirlTex == null)
        {
            const int S = 128; swirlTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float ang = Mathf.Atan2(dy, dx);
                    float arms = 0.5f + 0.5f * Mathf.Sin(3f * ang + r * 15f);                // 3 tightly wound arms
                    float edge = Mathf.Clamp01((1f - r) / 0.3f), deep = Mathf.Clamp01(1f - r / 0.7f);
                    float foam = Mathf.Pow(arms, 5f) * (0.35f + 0.65f * r) * edge;            // white foam streaks, stronger outside
                    float dark = deep * deep * 0.6f;                                          // dark funnel in the middle
                    var col = Color.Lerp(new Color(0.08f, 0.3f, 0.55f), Color.white, foam / Mathf.Max(0.001f, foam + dark));
                    px[y * S + x] = r > 1f ? Color.clear : new Color(col.r, col.g, col.b, Mathf.Clamp01(foam * 0.9f + dark));
                }
            swirlTex.SetPixels(px); swirlTex.Apply();
        }
        swirlMat = Fade(Color.white); swirlMat.mainTexture = swirlTex; swirlMat.renderQueue = 2990;
        return swirlMat;
    }

    public static Texture2D RingTex()
    {
        if (ringTex == null)
        {
            const int S = 128; ringTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
            var px = new Color[S * S];
            for (int y = 0; y < S; y++)
                for (int x = 0; x < S; x++)
                {
                    float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
                    float band = Mathf.Clamp01(1f - Mathf.Abs(r - 0.86f) / 0.1f);         // bright rim
                    float fill = r < 0.86f ? 0.3f * (r / 0.86f) : 0f;                     // faint inner glow
                    px[y * S + x] = new Color(1, 1, 1, Mathf.Max(band * band, fill));
                }
            ringTex.SetPixels(px); ringTex.Apply();
        }
        return ringTex;
    }

    // soft rounded-rect shadow (dark centre fading out at the edges), for grounding big objects
    public static Texture2D SoftShadowTex(float aspect, int size = 96)
    {
        int W = size, H = Mathf.Max(8, Mathf.RoundToInt(size / Mathf.Max(0.1f, aspect)));
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[W * H];
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float dd = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y)) / (float)W;
                px[y * W + x] = new Color(1, 1, 1, Mathf.SmoothStep(0, 1, Mathf.Clamp01(dd / 0.16f)));
            }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    // soft round pool of light (alpha falls off from the centre); tinted by the material colour
    static Texture2D glowTex;
    public static Texture2D GlowTex(int size = 128)
    {
        if (glowTex != null) return glowTex;
        glowTex = new Texture2D(size, size, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[size * size];
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float dx = (x + 0.5f) / size * 2 - 1, dy = (y + 0.5f) / size * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy);
                float a = 1f - Mathf.SmoothStep(0f, 1f, Mathf.Clamp01(r)); px[y * size + x] = new Color(1, 1, 1, a * a);
            }
        glowTex.SetPixels(px); glowTex.Apply();
        return glowTex;
    }

    public static Material FadeShared(Color c)
    {
        string key = "fade" + ColorUtility.ToHtmlStringRGBA(c);
        if (!mats.TryGetValue(key, out var m) || m == null) { m = Fade(c); mats[key] = m; }
        return m;
    }

    // Primitive meshes WITHOUT GameObject.CreatePrimitive: that call also adds a physics collider, and the
    // physics module is stripped from the WebGL build, so every call logged an error (thousands at startup,
    // enough to stall phones on the loading screen). Each mesh is fetched once and cached.
    static readonly Dictionary<PrimitiveType, Mesh> primMeshes = new Dictionary<PrimitiveType, Mesh>();
    public static Mesh PrimMesh(PrimitiveType t)
    {
        if (primMeshes.TryGetValue(t, out var m) && m != null) return m;
        string file = t == PrimitiveType.Cube ? "Cube.fbx" : t == PrimitiveType.Cylinder ? "New-Cylinder.fbx" : t == PrimitiveType.Capsule ? "New-Capsule.fbx"
                    : t == PrimitiveType.Quad ? "Quad.fbx" : t == PrimitiveType.Plane ? "New-Plane.fbx" : "New-Sphere.fbx";
        try { m = Resources.GetBuiltinResource<Mesh>(file); } catch { m = null; }
        if (m == null)
        {   // fallback: borrow the mesh from one temporary primitive (at most one log line per type)
            var tmp = GameObject.CreatePrimitive(t); m = tmp.GetComponent<MeshFilter>().sharedMesh; Object.Destroy(tmp);
        }
        primMeshes[t] = m;
        return m;
    }
    public static GameObject NewPrim(PrimitiveType t)
    {
        var go = new GameObject(t.ToString());
        go.AddComponent<MeshFilter>().sharedMesh = PrimMesh(t);
        go.AddComponent<MeshRenderer>();
        return go;
    }

    public static Transform Prim(PrimitiveType t, Transform parent, Vector3 pos, Vector3 scale, Material m, Vector3 euler = default)
    {
        var go = NewPrim(t);
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localScale = scale;
        go.transform.localEulerAngles = euler;
        var rend = go.GetComponent<Renderer>();
        rend.sharedMaterial = m;
        float vol = scale.x * scale.y * scale.z;
        if (vol < 0.004f) { rend.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; rend.receiveShadows = false; } // tiny details
        // Unity's built-in sphere is 768 tris; most of ours are small, so use lighter meshes
        if (t == PrimitiveType.Sphere) go.GetComponent<MeshFilter>().sharedMesh = vol < (App.Mobile ? 0.15f : 0.01f) ? LowSphere : MidSphere;
        return go.transform;
    }

    // ---------------- mesh baking ----------------
    // Merges all opaque toon parts under `root` into ONE mesh (part colours -> vertex colours),
    // cached by `key` so every cookie / duck / crate of the same kind shares a mesh and instances together.
    // Children whose name is in `keep` (animated / transparent / glowing parts) stay separate.
    static readonly Dictionary<string, Mesh> baked = new Dictionary<string, Mesh>();
    static readonly Dictionary<string, Material> bakedMats = new Dictionary<string, Material>();

    public static void Bake(Transform root, string key, float gloss, float outline, params string[] keep)
    {
        // same outline on PC and phones (it used to be ducks-only on phones, everything on PC: inconsistent)
        var parts = new List<MeshFilter>();
        foreach (var mf in root.GetComponentsInChildren<MeshFilter>(true))
        {
            if (IsKept(mf.transform, root, keep)) continue;
            var r = mf.GetComponent<Renderer>();
            if (r == null || r.sharedMaterial == null || !IsToon(r.sharedMaterial.shader)) continue;   // transparent/other stay
            parts.Add(mf);
        }
        if (parts.Count == 0) return;
        if (!baked.TryGetValue(key, out var mesh) || mesh == null)
        {
            var toRoot = root.worldToLocalMatrix;
            var combine = new List<CombineInstance>();
            // overall size, so tiny details (eyes, studs, buttons) can opt out of the outline
            float total = 0.001f;
            foreach (var mf in parts) total = Mathf.Max(total, PartSize(toRoot * mf.transform.localToWorldMatrix, mf.sharedMesh));
            foreach (var mf in parts)
            {
                var src = mf.sharedMesh; var m = Object.Instantiate(src);
                var c = mf.GetComponent<Renderer>().sharedMaterial.color;
                var cols = new Color[m.vertexCount]; for (int i = 0; i < cols.Length; i++) cols[i] = c;
                m.colors = cols;
                var mtx = toRoot * mf.transform.localToWorldMatrix;
                float flag = PartSize(mtx, src) < total * 0.22f ? 0f : 1f;   // w = outline on/off for this part
                var f4 = new List<Vector4>(m.vertexCount); for (int i = 0; i < m.vertexCount; i++) f4.Add(new Vector4(0, 0, 0, flag));
                m.SetUVs(3, f4);
                combine.Add(new CombineInstance { mesh = m, transform = mtx });
            }
            mesh = new Mesh { name = "Baked_" + key, indexFormat = UnityEngine.Rendering.IndexFormat.UInt32 };
            mesh.CombineMeshes(combine.ToArray(), true, true);
            foreach (var ci in combine) Object.Destroy(ci.mesh);
            SmoothOutlineNormals(mesh);
            baked[key] = mesh;
        }
        foreach (var mf in parts) Object.DestroyImmediate(mf.gameObject);   // immediate: baked roots get cloned as templates right after
        var go = new GameObject("Baked");
        go.transform.SetParent(root, false);
        go.AddComponent<MeshFilter>().sharedMesh = mesh;
        go.AddComponent<MeshRenderer>().sharedMaterial = BakedMat(gloss, outline, key != "decor");   // room decor is not in the water
    }

    static float PartSize(Matrix4x4 m, Mesh mesh)
    {
        var s = mesh.bounds.size;
        return Mathf.Max(s.x * m.GetColumn(0).magnitude, Mathf.Max(s.y * m.GetColumn(1).magnitude, s.z * m.GetColumn(2).magnitude));
    }
    // outline normals: averaged over every vertex sharing a position, so the inverted hull of a cube / box / plate
    // stays one closed shell instead of cracking open at every hard edge (stored in uv3.xyz, uv3.w = outline flag)
    static void SmoothOutlineNormals(Mesh mesh)
    {
        var verts = mesh.vertices; var norms = mesh.normals; var uv = new List<Vector4>(); mesh.GetUVs(3, uv);
        if (norms == null || norms.Length != verts.Length) return;
        if (uv.Count != verts.Length) { uv.Clear(); for (int i = 0; i < verts.Length; i++) uv.Add(new Vector4(0, 0, 0, 1)); }
        var sum = new Dictionary<Vector3Int, Vector3>();
        Vector3Int Key(Vector3 p) => new Vector3Int(Mathf.RoundToInt(p.x * 2000f), Mathf.RoundToInt(p.y * 2000f), Mathf.RoundToInt(p.z * 2000f));
        for (int i = 0; i < verts.Length; i++) { var k = Key(verts[i]); sum.TryGetValue(k, out var s); sum[k] = s + norms[i]; }
        for (int i = 0; i < verts.Length; i++)
        {
            var n = sum[Key(verts[i])]; n = n.sqrMagnitude > 1e-6f ? n.normalized : norms[i];
            uv[i] = new Vector4(n.x, n.y, n.z, uv[i].w);
        }
        mesh.SetUVs(3, uv);
    }

    static bool IsKept(Transform t, Transform root, string[] keep)
    {
        for (var x = t; x != null && x != root; x = x.parent)
            foreach (var k in keep) if (x.name == k) return true;
        return false;
    }

    static Material BakedMat(float gloss, float outline, bool ground)
    {
        string key = gloss + "|" + outline + "|" + ground;
        if (bakedMats.TryGetValue(key, out var m) && m != null) return m;
        m = new Material(outline > 0f ? ToonShader : FlatShader) { color = Color.white, enableInstancing = true };
        m.SetFloat("_UseVC", 1); m.SetFloat("_Gloss", gloss); m.SetFloat("_Outline", outline);
        m.SetFloat("_Ground", ground ? 1 : 0);   // baked props + ducks sit "in" the water
        m.SetColor("_OutlineColor", new Color(0.33f, 0.24f, 0.42f)); m.SetColor("_ShadowTint", new Color(0.74f, 0.72f, 0.88f));
        if (outline <= 0f) m.EnableKeyword("NO_OUTLINE");
        bakedMats[key] = m;
        return m;
    }

    static Mesh lowSphere, midSphere;
    static Mesh LowSphere => lowSphere != null ? lowSphere : (lowSphere = UvSphere(8, 6));     // ~80 tris
    static Mesh MidSphere => midSphere != null ? midSphere : (midSphere = UvSphere(16, 11));   // ~320 tris

    static Mesh UvSphere(int lon, int lat)
    {
        var v = new List<Vector3>(); var n = new List<Vector3>(); var uv = new List<Vector2>(); var tri = new List<int>();
        for (int y = 0; y <= lat; y++)
            for (int x = 0; x <= lon; x++)
            {
                float a = x / (float)lon * Mathf.PI * 2, b = y / (float)lat * Mathf.PI;
                var p = new Vector3(Mathf.Sin(b) * Mathf.Cos(a), Mathf.Cos(b), Mathf.Sin(b) * Mathf.Sin(a));
                v.Add(p * 0.5f); n.Add(p); uv.Add(new Vector2(x / (float)lon, 1 - y / (float)lat));
            }
        for (int y = 0; y < lat; y++)
            for (int x = 0; x < lon; x++)
            {
                int i = y * (lon + 1) + x, j = i + lon + 1;
                if (y > 0) { tri.Add(i); tri.Add(i + 1); tri.Add(j); }
                if (y < lat - 1) { tri.Add(i + 1); tri.Add(j + 1); tri.Add(j); }
            }
        var m = new Mesh { name = "UvSphere" + lon + "x" + lat };
        m.SetVertices(v); m.SetNormals(n); m.SetUVs(0, uv); m.SetTriangles(tri, 0); m.RecalculateBounds();
        return m;
    }

    static Texture2D faceTex; static Material faceMat, faceScared;
    static Material FaceMat() { if (faceMat == null) faceMat = MakeFace(false); return faceMat; }
    // "uh-oh" face: wide eyes with tiny pupils and an O mouth - shown on whatever the player is aiming at
    public static Material FaceScared() { if (faceScared == null) faceScared = MakeFace(true); return faceScared; }
    public static Material FaceNormal() => FaceMat();
    static Material faceBlink;
    public static Material FaceBlink() { if (faceBlink == null) faceBlink = MakeFace(false, true); return faceBlink; }
    static Material MakeFace(bool scared, bool blink = false)
    {
        Material faceMat;
        const int S = 128; var faceTex = new Texture2D(S, S, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[S * S]; var ink = new Color(0.16f, 0.1f, 0.22f, 1f);
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float u = (x + 0.5f) / S, v = (y + 0.5f) / S; Color c = Color.clear;
                for (int e = -1; e <= 1; e += 2)
                {
                    float ex = 0.5f + e * 0.2f, ey = 0.58f;
                    float d = Mathf.Sqrt(Mathf.Pow((u - ex) / 0.085f, 2) + Mathf.Pow((v - ey) / 0.11f, 2));
                    if (scared)
                    {   // white eye with a small pupil
                        float ew = Mathf.Sqrt(Mathf.Pow((u - ex) / 0.1f, 2) + Mathf.Pow((v - ey) / 0.12f, 2));
                        if (ew < 1f) c = Color.white; if (ew >= 1f && ew < 1.22f) c = ink;
                        if (Mathf.Sqrt(Mathf.Pow((u - ex) / 0.035f, 2) + Mathf.Pow((v - ey) / 0.045f, 2)) < 1f) c = ink;
                    }
                    else if (blink)
                    {   // closed eyes: little happy arcs
                        float arc = Mathf.Abs(Mathf.Sqrt(Mathf.Pow((u - ex) / 1f, 2) + Mathf.Pow((v - ey + 0.05f) * 1.2f, 2)) - 0.07f);
                        if (arc < 0.014f && v > ey - 0.02f) c = ink;
                    }
                    else
                    {
                        if (d < 1f) c = ink;
                        if (Mathf.Sqrt(Mathf.Pow((u - ex + 0.03f) / 0.03f, 2) + Mathf.Pow((v - ey - 0.04f) / 0.035f, 2)) < 1f) c = Color.white;   // eye shine
                    }
                    float bd = Mathf.Sqrt(Mathf.Pow((u - (0.5f + e * 0.31f)) / 0.08f, 2) + Mathf.Pow((v - 0.4f) / 0.045f, 2));
                    if (bd < 1f && c.a == 0) c = new Color(1f, 0.55f, 0.65f, 0.75f);                                                     // blush
                }
                float sm = Mathf.Abs(Mathf.Sqrt(Mathf.Pow(u - 0.5f, 2) + Mathf.Pow((v - 0.47f) * 1.3f, 2)) - 0.085f);
                if (!scared && sm < 0.016f && v < 0.43f) c = ink;                                                                         // little smile
                if (scared && Mathf.Sqrt(Mathf.Pow((u - 0.5f) / 0.05f, 2) + Mathf.Pow((v - 0.34f) / 0.065f, 2)) < 1f) c = ink;              // "O" mouth
                px[y * S + x] = c;
            }
        faceTex.SetPixels(px); faceTex.Apply();
        if (!scared && !blink) Art.faceTex = faceTex;
        var ui = Shader.Find("UI/Default");
        if (ui != null)
        {   // UI shader: lets us switch the depth test off so the face is never swallowed by the round body
            faceMat = new Material(ui) { mainTexture = faceTex, color = Color.white, renderQueue = 3001 };
            faceMat.SetInt("unity_GUIZTestMode", (int)UnityEngine.Rendering.CompareFunction.Always);
        }
        else { faceMat = Fade(Color.white); faceMat.mainTexture = faceTex; faceMat.renderQueue = 3001; }
        return faceMat;
    }
    // stick a face on the side of a prop that looks at the camera
    public static void Face(Transform root, Vector3 localPos, float size)
    {
        size *= 1.45f; localPos.z *= 0.6f; localPos.y += 0.06f;   // sits on the front of the body; drawn on top of it (no depth test)
        var q = Prim(PrimitiveType.Quad, root, localPos, new Vector3(size, size, 1f), FaceMat());
        q.rotation = Quaternion.Euler(55, 0, 0); q.name = "Face";
        var r = q.GetComponent<Renderer>(); r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; r.receiveShadows = false;
    }

    public static Transform Root(string name, Transform parent)
    {
        var t = new GameObject(name).transform;
        t.SetParent(parent, false);
        return t;
    }

    static Color Hex(string h) { ColorUtility.TryParseHtmlString("#" + h, out var c); return c; }

    // ---------------- palette ----------------
    static readonly Color Beak = Hex("ff9a1f"), Eye = Hex("231a33"), Cheek = Hex("ff8fa8"),
        CookieTop = Hex("f4b25e"), CookieSide = Hex("d98a3a"), Chip = Hex("6b3a1a"),
        Wood = Hex("c98f55"), WoodDark = Hex("8e5b2c"), WoodLight = Hex("e2ae72"),
        Gold = Hex("ffd34d"), Red = Hex("ff5a4f"), Purple = Hex("8b5cff"), StoneCol = Hex("8c94ad"), StoneDark = Hex("6d7590");   // slate: still reads as "solid", without the harsh dark blobs

    // ---------------- ducks ----------------
    public static readonly Dictionary<string, Color> DuckBody = new Dictionary<string, Color>
    {
        { "normal", Hex("ffd84a") },
        { "heavy",  Hex("b9c3d6") },
        { "bomb",   Hex("ff6b6b") },
        { "zap",    Hex("5fd0ff") },
        { "rocket", Hex("ff9a3d") },
        { "rainbow", Hex("fff1fa") },
    };

    // Duck faces +Z. Unit size ~1 = diameter; caller scales by radius.
    public static Transform Duck(Transform parent, string kind, out Transform ring)
    {
        var root = Root("Duck_" + kind, parent);
        var body = Root("Body", root);
        Color c = DuckBody[kind];
        bool heavy = kind == "heavy";
        var mb = Mat(c, heavy ? 0.95f : 0.85f, heavy ? 1 : 0, 0, 0.0018f);   // thinner ink line, glossier
        var md = Mat(Color.Lerp(c, Color.black, 0.12f), heavy ? 0.9f : 0.6f, heavy ? 1 : 0);
        var mbFlat = Mat(c, heavy ? 0.9f : 0.75f, heavy ? 1 : 0);   // same colour, no outline (inner parts)

        // body: plump, slightly tilted forward
        Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.3f, -0.06f), new Vector3(0.98f, 0.66f, 1.08f), mb);
        Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.5f, -0.5f), new Vector3(0.42f, 0.5f, 0.34f), mbFlat, new Vector3(-40, 0, 0));   // tail
        Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.68f, -0.62f), new Vector3(0.22f, 0.26f, 0.18f), mbFlat, new Vector3(-55, 0, 0));// tail tip
        Prim(PrimitiveType.Sphere, body, new Vector3(-0.44f, 0.4f, -0.08f), new Vector3(0.16f, 0.32f, 0.56f), md, new Vector3(0, 0, -12)); // wings
        Prim(PrimitiveType.Sphere, body, new Vector3(0.44f, 0.4f, -0.08f), new Vector3(0.16f, 0.32f, 0.56f), md, new Vector3(0, 0, 12));
        // head: bigger and rounder (toy proportions: the face sells the character)
        Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.9f, 0.24f), new Vector3(0.74f, 0.72f, 0.7f), mb);
        Prim(PrimitiveType.Sphere, body, new Vector3(0, 1.24f, 0.16f), new Vector3(0.13f, 0.18f, 0.13f), mbFlat, new Vector3(-20, 0, 0));   // tuft
        // beak: soft rounded bill with a darker lower lip and a tiny smile line
        var bm = Mat(Beak, 0.8f);
        Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.83f, 0.62f), new Vector3(0.4f, 0.15f, 0.3f), bm);
        Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.76f, 0.58f), new Vector3(0.3f, 0.1f, 0.24f), Mat(Color.Lerp(Beak, Color.black, 0.12f), 0.6f));
        // eyes: big glossy ovals with two highlights (cute, readable from far away)
        var white = Mat(Color.white, 0.95f); var pupil = Mat(Eye, 1f, 0, 0, 0f); var shine = Mat(Color.white, 1f, 0, 0.8f, 0f);
        foreach (int s in new[] { -1, 1 })
        {
            // each eye is its own little group so it can blink (eyes lean back toward the camera, which looks down at 55 deg)
            var eye = Root("Eye", body); eye.localPosition = new Vector3(s * 0.18f, 1.06f, 0.5f); eye.localEulerAngles = new Vector3(-35, s * -12, 0);
            Prim(PrimitiveType.Sphere, eye, new Vector3(0, 0, -0.03f), new Vector3(0.24f, 0.3f, 0.13f), white);
            Prim(PrimitiveType.Sphere, eye, new Vector3(0, 0, 0.02f), new Vector3(0.18f, 0.24f, 0.08f), pupil);
            Prim(PrimitiveType.Sphere, eye, new Vector3(-s * 0.03f, 0.07f, 0.05f), Vector3.one * 0.07f, shine);
            Prim(PrimitiveType.Sphere, eye, new Vector3(s * 0.03f, -0.05f, 0.06f), Vector3.one * 0.032f, shine);
            Prim(PrimitiveType.Sphere, body, new Vector3(s * 0.3f, 0.84f, 0.48f), new Vector3(0.14f, 0.07f, 0.06f), Mat(Cheek, 0.3f, 0, 0, 0f));
        }

        if (kind == "bomb")
        {
            Prim(PrimitiveType.Cylinder, body, new Vector3(0, 1.28f, 0.2f), new Vector3(0.06f, 0.1f, 0.06f), Mat(Hex("4a3a2a"), 0.2f));
            Prim(PrimitiveType.Sphere, body, new Vector3(0, 1.42f, 0.2f), Vector3.one * 0.15f, Mat(Gold, 0.5f, 0, 2.5f, 0f)).name = "Spark";
            Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.62f, -0.05f), new Vector3(0.4f, 0.12f, 0.4f), Mat(Hex("2d2d3a"), 0.6f)); // band
        }
        else if (kind == "zap")
        {
            var bolt = Mat(Gold, 0.5f, 0, 1.5f);
            Prim(PrimitiveType.Cube, body, new Vector3(0.06f, 0.66f, -0.18f), new Vector3(0.09f, 0.06f, 0.42f), bolt, new Vector3(0, 32, 0));
            Prim(PrimitiveType.Cube, body, new Vector3(-0.06f, 0.66f, -0.44f), new Vector3(0.09f, 0.06f, 0.32f), bolt, new Vector3(0, -32, 0));
        }
        else if (kind == "rocket")
        {
            // pilot goggles + a little rocket strapped on the back
            var strap = Mat(Hex("4a3550"), 0.4f);
            Prim(PrimitiveType.Cylinder, body, new Vector3(0, 1.0f, 0.26f), new Vector3(0.68f, 0.025f, 0.64f), strap);
            foreach (int s in new[] { -1, 1 })
                Prim(PrimitiveType.Sphere, body, new Vector3(s * 0.15f, 1.04f, 0.5f), new Vector3(0.17f, 0.15f, 0.08f), Mat(Hex("8fe3ff"), 1f, 0, 0.4f));
            var hull = Mat(Color.white, 0.9f, 0, 0, 0.003f); var red = Mat(Hex("ff4d5e"), 0.8f);
            Prim(PrimitiveType.Capsule, body, new Vector3(0, 0.72f, -0.36f), new Vector3(0.24f, 0.3f, 0.24f), hull, new Vector3(-70, 0, 0));
            Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.82f, -0.1f), new Vector3(0.2f, 0.2f, 0.24f), red);              // nose cone
            Prim(PrimitiveType.Cube, body, new Vector3(0.14f, 0.66f, -0.6f), new Vector3(0.04f, 0.18f, 0.16f), red, new Vector3(0, 0, -25));
            Prim(PrimitiveType.Cube, body, new Vector3(-0.14f, 0.66f, -0.6f), new Vector3(0.04f, 0.18f, 0.16f), red, new Vector3(0, 0, 25));
            Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.62f, -0.72f), new Vector3(0.18f, 0.18f, 0.22f), Mat(Gold, 0.5f, 0, 2.5f, 0f)).name = "Spark"; // flame
        }
        else if (kind == "rainbow")
        {
            // pastel stripes over the back + a sparkling star crown
            string[] cols = { "ff6b8a", "ffb347", "ffe066", "6be08a", "6bc8ff", "b38bff" };
            for (int i = 0; i < cols.Length; i++)
                Prim(PrimitiveType.Sphere, body, new Vector3(0, 0.52f + i * 0.005f, 0.2f - i * 0.12f), new Vector3(0.9f - Mathf.Abs(i - 2.5f) * 0.06f, 0.5f, 0.1f), Mat(Hex(cols[i]), 0.8f));
            var gold = Mat(Gold, 0.9f, 1, 0.3f);
            for (int i = 0; i < 3; i++)
                Prim(PrimitiveType.Sphere, body, new Vector3((i - 1) * 0.13f, 1.2f + (i == 1 ? 0.06f : 0), 0.24f), Vector3.one * (i == 1 ? 0.14f : 0.1f), gold);
            Prim(PrimitiveType.Sphere, body, new Vector3(0, 1.38f, 0.24f), Vector3.one * 0.1f, Mat(Color.white, 1f, 0, 2.5f, 0f)).name = "Spark";
        }
        else if (heavy)
        {
            var helm = Mat(Hex("7d879e"), 1f, 1);
            Prim(PrimitiveType.Sphere, body, new Vector3(0, 1.08f, 0.24f), new Vector3(0.72f, 0.36f, 0.68f), helm);
            Prim(PrimitiveType.Cylinder, body, new Vector3(0, 1.0f, 0.24f), new Vector3(0.76f, 0.03f, 0.72f), helm);
        }

        ring = Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.02f, 0), new Vector3(1.45f, 0.01f, 1.45f), RingShared(new Color(0.37f, 0.9f, 0.37f, 0.75f)));
        ring.name = "Ring";
        return root;
    }

    // ---------------- blocks ----------------
    // 2026-12-08 feedback "too much detail, make the toys bigger, plain shaded 3D, one style for all":
    // every breakable is the same chunky jelly button - a short puck with a domed top, ONE solid colour per kind,
    // drawn a bit bigger than its hit circle so the board reads as big toys. Kinds differ by colour (and by
    // a white mark on the two special kinds), so they tell apart at a glance.
    // 2026-12-09 basic palette, one clear colour per kind: soap RED, glass GREEN, vase BLUE, ring ORANGE, gold YELLOW,
    // bath bomb PURPLE, plates WHITE (grey rims), crate BROWN, stone GREY, TNT BLACK
    public static readonly Dictionary<string, Color> ToyCol = new Dictionary<string, Color>
    {
        { "glass", Hex("1fb83a") }, { "vase", Hex("2b6cf0") }, { "soap", Hex("e8222a") }, { "cookie", Hex("e0a458") },
        { "plates", Hex("f4f6ff") }, { "bathbomb", Hex("9b3ff0") }, { "ring", Hex("ff8a00") }, { "gold", Hex("ffd21f") },
        { "tnt", Hex("2d2d33") }, { "stone", Hex("8d96aa") }, { "crate", Hex("8b5a2b") },
    };
    public static bool IsToy(string type) => ToyCol.ContainsKey(type);
    public static Transform Toy(Transform parent, string type, float d, float w, float h)
    {
        var root = Root("Toy_" + type, parent);
        var c = ToyCol[type]; var top = Color.Lerp(c, Color.white, 0.22f);
        var side = Mat(c, 0.75f, 0, 0, 0.003f); var dome = Mat(top, 0.9f, 0, 0, 0f);
        bool box = type == "stone" || type == "crate";
        if (box)
        {   // walls / crates: the same look as a rounded block
            float bw = w * 1.04f, bh = h * 1.04f;
            Prim(PrimitiveType.Cube, root, new Vector3(0, 0.26f, 0), new Vector3(bw, 0.52f, bh), side);
            Prim(PrimitiveType.Cube, root, new Vector3(0, 0.53f, 0), new Vector3(bw * 0.82f, 0.05f, bh * 0.82f), dome);
            return root;
        }
        float D = d * 1.16f;   // bigger than the hit circle: chunky toys
        if (type == "plates")
        {   // 3 hits = 3 stacked buttons (children Plate1..Plate3 come off one per hit)
            var rim = Mat(Hex("7a7f8c"), 0.8f, 0, 0, 0.003f);   // grey plate rims (blue is the vase)
            for (int i = 1; i <= 3; i++)
            {
                var p = Root("Plate" + i, root); p.localPosition = new Vector3(0, 0.02f + i * 0.13f, 0);
                Prim(PrimitiveType.Cylinder, p, Vector3.zero, new Vector3(D * (1.04f - i * 0.06f), 0.06f, D * (1.04f - i * 0.06f)), i == 3 ? side : rim);
            }
            Prim(PrimitiveType.Sphere, root.Find("Plate3"), new Vector3(0, 0.05f, 0), new Vector3(D * 0.8f, 0.1f, D * 0.8f), dome);
            return root;
        }
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.2f, 0), new Vector3(D, 0.2f, D), side);
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.4f, 0), new Vector3(D * 0.96f, 0.26f, D * 0.96f), dome);
        if (type == "ring") Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.5f, 0), new Vector3(D * 0.36f, 0.02f, D * 0.36f), Mat(Color.white, 0.6f));   // the hole
        if (type == "bathbomb" || type == "tnt")
        {   // explosive kinds: a white star mark + the glowing fuse spark
            var wm = Mat(Color.white, 0.7f, 0, 0.3f);
            Prim(PrimitiveType.Cube, root, new Vector3(0, 0.53f, 0), new Vector3(D * 0.5f, 0.02f, D * 0.12f), wm);
            Prim(PrimitiveType.Cube, root, new Vector3(0, 0.53f, 0), new Vector3(D * 0.12f, 0.02f, D * 0.5f), wm);
            Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.62f, 0), Vector3.one * D * 0.16f, Mat(Color.white, 1f, 0, 2f, 0f)).name = "Spark";
        }
        if (type == "gold") Prim(PrimitiveType.Sphere, root, new Vector3(0.22f * D, 0.55f, 0.2f * D), Vector3.one * 0.1f * D, Mat(Color.white, 1f, 0, 2.5f, 0f)).name = "Spark";
        return root;
    }

    public static Transform Cookie(Transform parent, float d)
    {
        var root = Root("Cookie", parent);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.1f, 0), new Vector3(d, 0.1f, d), Mat(CookieSide, 0.3f));
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.2f, 0), new Vector3(d * 0.94f, 0.12f, d * 0.94f), Mat(CookieTop, 0.35f, 0, 0, 0f));
        var chip = Mat(Chip, 0.7f, 0, 0, 0f);
        Vector2[] pts = { new Vector2(-0.2f, -0.12f), new Vector2(0.2f, -0.05f), new Vector2(0f, 0.22f) };   // fewer chips: calmer
        foreach (var p in pts) Prim(PrimitiveType.Sphere, root, new Vector3(p.x * d, 0.25f, p.y * d), new Vector3(0.15f, 0.08f, 0.13f) * d, chip);
        return root;
    }

    // ---------------- breakable bathroom props ----------------
    public static Transform Glass(Transform parent, float d)
    {
        var root = Root("Glass", parent);
        var g = Mat(Hex("1fb83a"), 1f, 0, 0.05f, 0.003f);   // 2026-12-09 basic palette: GREEN bottle
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.3f, 0), new Vector3(d * 0.72f, 0.28f, d * 0.72f), g);
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.58f, 0), new Vector3(d * 0.72f, 0.22f, d * 0.72f), g);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.76f, 0), new Vector3(d * 0.28f, 0.12f, d * 0.28f), g);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.9f, 0), new Vector3(d * 0.33f, 0.04f, d * 0.33f), Mat(Hex("128a2a"), 0.7f));
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.22f, 0), new Vector3(d * 0.74f, 0.1f, d * 0.74f), Mat(Hex("128a2a"), 0.9f)); // liquid
        Prim(PrimitiveType.Cube, root, new Vector3(d * 0.16f, 0.42f, -d * 0.34f), new Vector3(0.035f, 0.3f, 0.02f), Mat(Color.white, 1f, 0, 0.9f));   // glint
        Face(root, new Vector3(0, 0.4f, -d * 0.4f), d * 0.5f);
        return root;
    }

    public static Transform Vase(Transform parent, float d)
    {
        var root = Root("Vase", parent);
        var body = Mat(Hex("2b6cf0"), 0.85f, 0, 0, 0.003f);   // BLUE vase (was coral - too close to the red soap and the crates)
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.32f, 0), new Vector3(d * 0.86f, 0.56f, d * 0.86f), body);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.34f, 0), new Vector3(d * 0.88f, 0.035f, d * 0.88f), Mat(Color.white, 0.6f));
        var dotM = Mat(Hex("fff3e3"), 0.7f);
        for (int i = 0; i < 0; i++)
        {   // (dots removed: too much detail) painted dots around the belly: prettier, and the vase reads at a glance
            float an = i / 6f * Mathf.PI * 2;
            Prim(PrimitiveType.Sphere, root, new Vector3(Mathf.Cos(an) * d * 0.4f, 0.44f, Mathf.Sin(an) * d * 0.4f), Vector3.one * d * 0.11f, dotM);
        }
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.66f, 0), new Vector3(d * 0.36f, 0.1f, d * 0.36f), body);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.77f, 0), new Vector3(d * 0.5f, 0.025f, d * 0.5f), body);
        Face(root, new Vector3(0, 0.34f, -d * 0.46f), d * 0.52f);
        return root;
    }

    public static Transform Soap(Transform parent, float d)
    {
        var root = Root("Soap", parent);
        var pink = Mat(Hex("e8222a"), 0.95f, 0, 0, 0.003f);   // basic RED soap
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.12f, 0), new Vector3(d * 0.92f, 0.18f, d * 0.64f), pink);
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.21f, 0), new Vector3(d * 0.9f, 0.08f, d * 0.62f), Mat(Hex("ff5050"), 0.95f));
        var foam = Mat(Color.white, 0.9f);
        Prim(PrimitiveType.Sphere, root, new Vector3(-d * 0.18f, 0.27f, 0.02f), Vector3.one * d * 0.24f, foam);
        Prim(PrimitiveType.Sphere, root, new Vector3(d * 0.1f, 0.28f, -0.03f), Vector3.one * d * 0.3f, foam);
        Face(root, new Vector3(0, 0.16f, -d * 0.34f), d * 0.46f);
        return root;
    }

    // stack of 3 plates; children Plate1..Plate3 (top) are knocked off one per hit
    public static Transform Plates(Transform parent, float d)
    {
        var root = Root("Plates", parent);
        var white = Mat(Hex("fbfaff"), 0.95f, 0, 0, 0.003f); var rim = Mat(Hex("7a7f8c"), 0.8f);   // WHITE plates with grey rims (blue now means the vase)
        for (int i = 1; i <= 3; i++)
        {
            var p = Root("Plate" + i, root); p.localPosition = new Vector3(0, 0.02f + i * 0.1f, 0);
            Prim(PrimitiveType.Cylinder, p, Vector3.zero, new Vector3(d * 0.98f, 0.035f, d * 0.98f), white);
            Prim(PrimitiveType.Cylinder, p, new Vector3(0, 0.03f, 0), new Vector3(d * 0.7f, 0.012f, d * 0.7f), rim);
            if (i == 3) Face(p, new Vector3(0, 0.02f, -d * 0.3f), d * 0.42f);
        }
        return root;
    }

    // inflatable swim ring: red / white segments around a hole
    public static Transform FloatRing(Transform parent, float d)
    {
        var root = Root("FloatRing", parent);
        for (int i = 0; i < 10; i++)
        {
            float a = i / 10f * Mathf.PI * 2;
            Prim(PrimitiveType.Sphere, root, new Vector3(Mathf.Cos(a) * d * 0.34f, 0.2f, Mathf.Sin(a) * d * 0.34f), new Vector3(d * 0.34f, d * 0.26f, d * 0.34f),
                Mat(i % 2 == 0 ? Hex("ff8a00") : Color.white, 0.85f, 0, 0, 0.003f));   // ORANGE / white ring (red is the soap)
        }
        Face(root, new Vector3(0, 0.22f, -d * 0.42f), d * 0.42f);
        return root;
    }

    public static Transform BathBomb(Transform parent, float d)
    {
        var root = Root("BathBomb", parent);
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.3f, 0), new Vector3(d * 0.92f, d * 0.85f, d * 0.92f), Mat(Hex("8a5cf0"), 0.45f, 0, 0, 0.003f));   // purple: a blue variant for later levels
        string[] dots = { "ffffff" };
        for (int i = 0; i < 5; i++)
        {
            float a = i / 5f * Mathf.PI * 2, yy = 0.32f + Mathf.Sin(i * 1.7f) * 0.12f;
            Prim(PrimitiveType.Sphere, root, new Vector3(Mathf.Cos(a) * d * 0.4f, yy, Mathf.Sin(a) * d * 0.4f), Vector3.one * d * 0.14f, Mat(Hex(dots[0]), 0.5f));
        }
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.62f, 0), Vector3.one * d * 0.2f, Mat(Color.white, 1f, 0, 2f, 0f)).name = "Spark";
        Face(root, new Vector3(0, 0.3f, -d * 0.48f), d * 0.55f);
        return root;
    }

    public static Transform Domino(Transform parent, float w, float h)
    {
        var root = Root("Domino", parent);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.36f, 0), new Vector3(w, 0.7f, h), Mat(Hex("fff8ea"), 0.8f, 0, 0, 0.003f));
        var ink = Mat(Hex("4a4570"), 0.4f);   // soft navy pips instead of near-black
        bool vert = h > w; float L = Mathf.Max(w, h);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.715f, 0), vert ? new Vector3(w * 0.9f, 0.01f, 0.02f) : new Vector3(0.02f, 0.01f, h * 0.9f), ink);
        foreach (float s in new[] { -0.25f, 0.25f })
            Prim(PrimitiveType.Sphere, root, vert ? new Vector3(0, 0.715f, s * L) : new Vector3(s * L, 0.715f, 0), new Vector3(0.07f, 0.02f, 0.07f), ink);
        return root;
    }

    // bonus cookie: shiny gold with a star stamp (+1 move when smashed)
    public static Transform GoldCookie(Transform parent, float d)
    {
        var root = Root("GoldCookie", parent);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.1f, 0), new Vector3(d, 0.1f, d), Mat(Hex("e8a520"), 0.9f, 1));
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.2f, 0), new Vector3(d * 0.94f, 0.13f, d * 0.94f), Mat(Gold, 0.95f, 1, 0.25f));
        // 2026-12-09: no star stamp (no stars anywhere) - a round boss on the coin
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.29f, 0), new Vector3(d * 0.42f, 0.03f, d * 0.42f), Mat(Hex("fff3b0"), 1f, 0, 0.6f));
        Prim(PrimitiveType.Sphere, root, new Vector3(0.22f * d, 0.45f, 0.2f * d), Vector3.one * 0.12f * d, Mat(Color.white, 1f, 0, 2.5f, 0f)).name = "Spark";
        return root;
    }

    public static Transform Ice(Transform parent, float d)
    {
        var root = Cookie(parent, d);
        root.name = "Ice";
        var shell = Prim(PrimitiveType.Cube, root, new Vector3(0, 0.24f, 0), new Vector3(d * 1.1f, 0.48f, d * 1.1f), FadeShared(new Color(0.8f, 0.95f, 1f, 0.62f)));
        shell.name = "IceShell";
        var glint = Mat(Color.white, 1f, 0, 0.6f, 0f);
        Prim(PrimitiveType.Cube, shell, new Vector3(-0.22f, 0.51f, -0.05f), new Vector3(0.07f, 0.01f, 0.65f), glint, new Vector3(0, 40, 0));
        Prim(PrimitiveType.Cube, shell, new Vector3(0.05f, 0.51f, 0.2f), new Vector3(0.05f, 0.01f, 0.35f), glint, new Vector3(0, 40, 0));
        return root;
    }

    public static Transform Crate(Transform parent, float w, float h)
    {
        var root = Root("Crate", parent);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.28f, 0), new Vector3(w, 0.56f, h), Mat(Wood, 0.25f));
        var frame = Mat(WoodDark, 0.2f, 0, 0, 0f);
        float t = Mathf.Min(w, h) * 0.14f;
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.57f, h / 2 - t / 2), new Vector3(w, 0.03f, t), frame);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.57f, -h / 2 + t / 2), new Vector3(w, 0.03f, t), frame);
        Prim(PrimitiveType.Cube, root, new Vector3(w / 2 - t / 2, 0.57f, 0), new Vector3(t, 0.03f, h), frame);
        Prim(PrimitiveType.Cube, root, new Vector3(-w / 2 + t / 2, 0.57f, 0), new Vector3(t, 0.03f, h), frame);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.575f, 0), new Vector3(t, 0.03f, Mathf.Sqrt(w * w + h * h) * 0.78f), frame, new Vector3(0, 45, 0));
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.565f, 0), new Vector3(w * 0.72f, 0.02f, h * 0.72f), Mat(WoodLight, 0.3f, 0, 0, 0f));
        return root;
    }

    public static Transform Chest(Transform parent, float w, float h)
    {
        var root = Root("Chest", parent);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.24f, 0), new Vector3(w, 0.48f, h), Mat(Hex("c7782a"), 0.35f));
        // rounded lid = half-buried cylinder lying along X
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.5f, 0), new Vector3(h * 1.02f, w * 0.5f, 0.42f), Mat(Hex("e08e36"), 0.4f), new Vector3(0, 0, 90));
        var gold = Mat(Gold, 0.95f, 1);
        Prim(PrimitiveType.Cube, root, new Vector3(-w * 0.32f, 0.36f, 0), new Vector3(0.08f, 0.74f, h * 1.05f), gold);
        Prim(PrimitiveType.Cube, root, new Vector3(w * 0.32f, 0.36f, 0), new Vector3(0.08f, 0.74f, h * 1.05f), gold);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.42f, -h * 0.53f), new Vector3(0.2f, 0.24f, 0.06f), gold);   // lock
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.82f, 0), Vector3.one * 0.18f, Mat(Gold, 1f, 1, 0.6f));   // gem on top
        Face(root, new Vector3(0, 0.22f, -h * 0.5f), Mathf.Min(w, h) * 0.55f);
        return root;
    }

    public static Transform Tnt(Transform parent, float d)
    {
        var root = Root("TNT", parent);
        var red = Mat(Red, 0.55f);
        float s = d * 0.36f;
        Vector2[] sticks = { new Vector2(-0.5f, 0.3f), new Vector2(0.5f, 0.3f), new Vector2(0, -0.45f) };
        foreach (var p in sticks) Prim(PrimitiveType.Cylinder, root, new Vector3(p.x * s * 1.05f, 0.27f, p.y * s * 1.05f), new Vector3(s, 0.27f, s), red);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.27f, 0), new Vector3(d * 1.02f, 0.06f, d * 1.02f), Mat(Hex("3a2e2a"), 0.3f));   // strap
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.62f, 0), new Vector3(0.05f, 0.1f, 0.05f), Mat(Hex("4a3a2a"), 0.2f, 0, 0, 0f));
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.76f, 0), Vector3.one * 0.14f, Mat(Gold, 0.5f, 0, 2.5f, 0f)).name = "Spark";
        return root;
    }

    public static Transform Stone(Transform parent, float w, float h)
    {
        var root = Root("Stone", parent);
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.26f, 0), new Vector3(w * 1.05f, 0.55f, h * 1.05f), Mat(StoneCol, 0.25f, 0, 0, 0.0025f));
        Prim(PrimitiveType.Sphere, root, new Vector3(-w * 0.18f, 0.44f, h * 0.1f), new Vector3(w * 0.55f, 0.36f, h * 0.5f), Mat(Color.Lerp(StoneCol, Color.white, 0.2f), 0.2f));
        Prim(PrimitiveType.Sphere, root, new Vector3(w * 0.22f, 0.32f, -h * 0.2f), new Vector3(w * 0.4f, 0.3f, h * 0.4f), Mat(StoneDark, 0.2f));
        Face(root, new Vector3(0, 0.3f, -h * 0.5f), Mathf.Min(w, h) * 0.5f);
        return root;
    }

    // switch gate (2026-12-10): a coloured bar that rises out of a floor slot; the "Body" child is squashed flat when the gate is down
    public static readonly Color GateA = new Color(0.25f, 0.55f, 1f), GateB = new Color(1f, 0.55f, 0.15f);
    public static Transform Gate(Transform parent, float w, float h, bool b)
    {
        var root = Root("Gate", parent); var c = b ? GateB : GateA;
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.02f, 0), new Vector3(w * 1.02f, 0.04f, h * 1.3f), Mat(Color.Lerp(c, Color.black, 0.55f), 0.3f));
        var body = Root("Body", root);
        Prim(PrimitiveType.Cube, body, new Vector3(0, 0.3f, 0), new Vector3(w, 0.6f, h), Mat(c, 0.5f, 0, 0.25f, 0.0025f));
        for (float x = -w * 0.5f + h; x < w * 0.5f - h * 0.5f; x += h * 2.2f)   // light stripes so a raised gate reads as a barrier
            Prim(PrimitiveType.Cube, body, new Vector3(x, 0.61f, 0), new Vector3(h * 0.7f, 0.02f, h * 1.01f), Mat(Color.Lerp(c, Color.white, 0.55f), 0.5f), new Vector3(0, 35, 0));
        return root;
    }
    // lever: a round switch, half blue half orange - touching it swaps the two gate colours
    public static Transform Lever(Transform parent, float d)
    {
        var root = Root("Lever", parent);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.08f, 0), new Vector3(d * 1.1f, 0.08f, d * 1.1f), Mat(Hex("3a3f52"), 0.4f, 0, 0, 0.0025f));
        Prim(PrimitiveType.Cube, root, new Vector3(-d * 0.22f, 0.3f, 0), new Vector3(d * 0.42f, 0.36f, d * 0.8f), Mat(GateA, 0.6f, 0, 0.35f));
        Prim(PrimitiveType.Cube, root, new Vector3(d * 0.22f, 0.3f, 0), new Vector3(d * 0.42f, 0.36f, d * 0.8f), Mat(GateB, 0.6f, 0, 0.35f));
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.55f, 0), new Vector3(d * 0.3f, d * 0.3f, d * 0.3f), Mat(Color.white, 0.8f, 0, 0.6f));
        return root;
    }

    public static Transform Laser(Transform parent, float d, bool horizontal)
    {
        var root = Root("Laser", parent);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.08f, 0), new Vector3(d, 0.08f, d), Mat(Hex("4b2fa8"), 0.4f));
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.32f, 0), new Vector3(d * 0.7f, d * 0.7f, d * 0.7f), Mat(Purple, 1f, 0, 1.2f)).name = "Glow";
        var arrow = Root("Arrow", root);
        var w = Mat(Color.white, 0.6f, 0, 1f);
        Prim(PrimitiveType.Cube, arrow, new Vector3(0, 0.62f, 0), new Vector3(d * 0.95f, 0.05f, 0.07f), w);
        foreach (int s in new[] { -1, 1 })
        {
            Prim(PrimitiveType.Cube, arrow, new Vector3(s * d * 0.38f, 0.62f, 0.07f), new Vector3(0.22f, 0.05f, 0.07f), w, new Vector3(0, s * 40, 0));
            Prim(PrimitiveType.Cube, arrow, new Vector3(s * d * 0.38f, 0.62f, -0.07f), new Vector3(0.22f, 0.05f, 0.07f), w, new Vector3(0, -s * 40, 0));
        }
        if (!horizontal) arrow.localEulerAngles = new Vector3(0, 90, 0);
        return root;
    }

    public static Transform Screw(Transform parent, float d)
    {
        var root = Root("Screw", parent);
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.86f, 0), new Vector3(d, 0.16f, d), Mat(Hex("dfe5ef"), 1f, 1, 0, 0.0035f));
        var slot = Mat(Hex("4a5266"), 0.5f, 0, 0, 0f);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.93f, 0), new Vector3(d * 0.7f, 0.03f, 0.05f), slot);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.93f, 0), new Vector3(0.05f, 0.03f, d * 0.7f), slot);
        return root;
    }

    public static Transform Plank(Transform parent, float w, float h)
    {
        var root = Root("Plank", parent);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.75f, 0), new Vector3(w, 0.16f, h), Mat(WoodLight, 0.3f));
        var grain = Mat(Wood, 0.25f, 0, 0, 0f);
        for (int i = -1; i <= 1; i++) Prim(PrimitiveType.Cube, root, new Vector3(i * 0.3f, 0.835f, (i == 0 ? 0.1f : -0.08f) * h), new Vector3(w * 0.7f, 0.01f, 0.025f), grain);
        var post = Mat(WoodDark, 0.2f);
        Prim(PrimitiveType.Cylinder, root, new Vector3(-w * 0.45f, 0.35f, 0), new Vector3(0.12f, 0.35f, 0.12f), post);
        Prim(PrimitiveType.Cylinder, root, new Vector3(w * 0.45f, 0.35f, 0), new Vector3(0.12f, 0.35f, 0.12f), post);
        return root;
    }

    public static Transform Pixel(Transform parent, float s, Color c)
    {
        var root = Root("Pixel", parent);
        // glossy toy brick with a round stud: the picture reads as a little plastic mosaic
        var bc = Color.Lerp(c, new Color(1f, 0.97f, 0.95f), 0.1f);
        Prim(PrimitiveType.Cube, root, new Vector3(0, 0.14f, 0), new Vector3(s * 0.96f, 0.28f, s * 0.96f), Mat(bc, 0.85f));
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 0.3f, 0), new Vector3(s * 0.56f, 0.035f, s * 0.56f), Mat(Color.Lerp(bc, Color.white, 0.18f), 0.95f));
        return root;
    }

    public static Transform Boss(Transform parent, float d)
    {
        var root = Root("Boss", parent);
        var c = Cookie(root, d);
        c.localScale = new Vector3(1, 3f, 1);
        var white = Mat(Color.white, 0.9f); var black = Mat(Eye, 0.9f, 0, 0, 0f); var shine = Mat(Color.white, 1, 0, 0.5f, 0f);
        foreach (int s in new[] { -1, 1 })
        {
            Prim(PrimitiveType.Sphere, root, new Vector3(s * d * 0.18f, 0.86f, d * 0.08f), new Vector3(0.42f, 0.22f, 0.42f), white);
            Prim(PrimitiveType.Sphere, root, new Vector3(s * d * 0.16f, 0.96f, d * 0.13f), new Vector3(0.2f, 0.1f, 0.2f), black);
            Prim(PrimitiveType.Sphere, root, new Vector3(s * d * 0.14f, 1.01f, d * 0.16f), Vector3.one * 0.06f, shine);
            Prim(PrimitiveType.Cube, root, new Vector3(s * d * 0.2f, 1.0f, d * 0.28f), new Vector3(0.48f, 0.09f, 0.11f), Mat(Hex("4a2508"), 0.3f), new Vector3(0, s * -22, 0));
        }
        Prim(PrimitiveType.Sphere, root, new Vector3(0, 0.84f, -d * 0.24f), new Vector3(0.6f, 0.08f, 0.16f), Mat(Hex("4a2508"), 0.3f));   // frown
        var gold = Mat(Gold, 1f, 1);
        Prim(PrimitiveType.Cylinder, root, new Vector3(0, 1.0f, d * 0.4f), new Vector3(0.62f, 0.08f, 0.62f), gold);
        for (int i = 0; i < 5; i++)
        {
            float a = i / 5f * Mathf.PI * 2;
            Prim(PrimitiveType.Cube, root, new Vector3(Mathf.Cos(a) * 0.26f, 1.16f, d * 0.4f + Mathf.Sin(a) * 0.26f), new Vector3(0.1f, 0.24f, 0.1f), gold);
            Prim(PrimitiveType.Sphere, root, new Vector3(Mathf.Cos(a) * 0.26f, 1.3f, d * 0.4f + Mathf.Sin(a) * 0.26f), Vector3.one * 0.09f, Mat(Red, 1f, 0, 0.6f, 0f));
        }
        return root;
    }

    public static Transform Bumper(Transform parent, float w, float h)
    {
        var root = Root("Bumper", parent);
        // pill shape along its long side (Z for wall pads, X for flat pads lying across the bath)
        float thick = Mathf.Max(Mathf.Min(w, h), 0.3f), len = Mathf.Max(Mathf.Max(w, h), thick);
        Prim(PrimitiveType.Capsule, root, new Vector3(0, 0.3f, 0), new Vector3(thick, len / 2, thick), Mat(Hex("ff7a9a"), 0.8f, 0, 0, 0.0035f), h >= w ? new Vector3(90, 0, 0) : new Vector3(0, 0, 90));
        return root;
    }

    // ---------------- tub / environment ----------------
    // Soft tileable water with bright caustic lines.
    public static Texture2D WaterTex(int size = 256)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        var px = new Color[size * size];
        Color deep = Hex("1a63a3"), light = Hex("2f8bc8"), line = Hex("9ed4f0");   // deeper water: yellow ducks and pastel toys read at a glance   // balanced: a touch deeper + calmer so every toy colour reads with even contrast   // clean pool turquoise: the toys pop against it   // calmer + deeper: less glare, more contrast
        float k = Mathf.PI * 2 / size;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                float a = Mathf.Sin(x * k * 2 + Mathf.Sin(y * k * 3) * 1.6f) + Mathf.Sin(y * k * 2 + Mathf.Sin(x * k * 3) * 1.6f);
                float b = Mathf.Sin((x + y) * k * 3 + Mathf.Sin(x * k * 1) * 2f);
                float caustic = Mathf.Pow(1 - Mathf.Clamp01(Mathf.Abs(a * 0.5f + b * 0.25f)), 6);
                float shade = 0.5f + 0.5f * Mathf.Sin(y * k + Mathf.Sin(x * k) * 0.8f);
                px[y * size + x] = Color.Lerp(Color.Lerp(deep, light, shade * 0.5f), line, caustic * 0.38f);
            }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    // Pastel bathroom tiles with grout lines.
    // translucent deep-teal band hugging the tub walls (water looks deeper at the edges)
    public static Texture2D EdgeShadeTex(float aspect, int size = 128)
    {
        int W = size, H = Mathf.RoundToInt(size / Mathf.Max(0.1f, aspect));
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, filterMode = FilterMode.Bilinear };
        var px = new Color[W * H]; var c = new Color(0.08f, 0.32f, 0.55f);
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float d = Mathf.Min(Mathf.Min(x, W - 1 - x), Mathf.Min(y, H - 1 - y)) / (float)W;   // distance to edge, in tub widths
                float a = Mathf.Pow(1f - Mathf.Clamp01(d / 0.2f), 1.8f) * 0.6f;
                px[y * W + x] = new Color(c.r, c.g, c.b, a);
            }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    public static Texture2D TileTex(Color tile, Color grout, int tiles = 4, int size = 256)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { wrapMode = TextureWrapMode.Repeat, filterMode = FilterMode.Bilinear };
        var px = new Color[size * size]; int ts = size / tiles; var rnd = new System.Random(3);
        var shades = new float[tiles * tiles]; for (int i = 0; i < shades.Length; i++) shades[i] = (float)rnd.NextDouble() * 0.04f;
        for (int y = 0; y < size; y++)
            for (int x = 0; x < size; x++)
            {
                int tx = x / ts, ty = y / ts, lx = x % ts, ly = y % ts;
                bool g = lx < 3 || ly < 3;
                float bevel = (lx < 8 || ly < 8) ? 0.03f : (lx > ts - 6 || ly > ts - 6) ? -0.03f : 0;
                var c = g ? grout : tile * (1 - shades[ty * tiles + tx] + bevel);
                c.a = 1; px[y * size + x] = c;
            }
        tex.SetPixels(px); tex.Apply();
        return tex;
    }

    public static Texture2D Checker(Color a, Color b, int cells, int size = 256)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, true) { filterMode = FilterMode.Bilinear, wrapMode = TextureWrapMode.Repeat };
        var px = new Color[size * size]; int cs = size / cells;
        for (int y = 0; y < size; y++) for (int x = 0; x < size; x++) px[y * size + x] = ((x / cs + y / cs) % 2 == 0) ? a : b;
        tex.SetPixels(px); tex.Apply();
        return tex;
    }
}
