using System.Collections.Generic;
using UnityEngine;

// Animation vỡ khối: thay khối bằng bản đã cắt sẵn (Prop_<type>_Frac.fbx, sinh bởi Blender/build_fracture.py).
// Mảnh văng ra theo hướng bị đánh + toả đều + bật lên, xoay, rơi xuống nước nảy một lần, rồi nhỏ dần và chìm (~1 giây).
// Gọi từ GameController lúc khối bị phá (xem README). Trả về false nếu không có bản cắt sẵn -> giữ hiệu ứng cũ.
// Tắt toàn bộ: BlockShatter.Enabled = false.
public class BlockShatter : MonoBehaviour
{
    public static bool Enabled = true;
    const float Gravity = 12f, FadeStart = 0.55f, Life = 1.0f;

    // khối dùng chung bản cắt của khối khác (khối băng: bánh quy bên trong vỡ, vỏ băng game tự xử lý)
    static readonly Dictionary<string, string> Alias = new Dictionary<string, string> { { "ice", "cookie" } };

    class Piece { public Transform t; public Vector3 v, w, s0; public int bounces; }
    readonly List<Piece> pieces = new List<Piece>();
    float life, waterY;

    // hitDir: hướng cú đánh trong toạ độ sim (y hướng xuống), như Block.hitDir
    public static bool Play(string type, Transform view, Vector2 hitDir)
    {
        if (!Enabled || view == null) return false;
        string key = Alias.TryGetValue(type, out var a) ? a : type;
        foreach (Transform c in view) if (c.name.StartsWith("__var_")) { key = c.name.Substring(6); break; }   // look variant: its own pieces
        var prefab = Resources.Load<GameObject>("PropMeshes/Prop_" + key + "_Frac");
        if (prefab == null) return false;

        var go = Object.Instantiate(prefab, view.parent, false);
        go.name = "Shatter_" + type;
        var root = go.transform;
        root.position = view.position; root.rotation = view.rotation;
        // cùng cỡ với khối đang hiển thị: scale gốc (x vis của game) x scale TryBlock đặt cho "Mesh"
        var body = view.Find("Mesh");
        root.localScale = body != null ? Vector3.Scale(view.localScale, body.localScale) : view.localScale;
        DuckMeshArt.DressFragments(root, type);

        var fx = go.AddComponent<BlockShatter>();
        fx.waterY = view.position.y;
        float k = type == "boss" ? 1.7f : 1f;                                 // trùm to: mảnh văng xa hơn
        var hit = hitDir.sqrMagnitude > 0.01f ? new Vector3(hitDir.x, 0, -hitDir.y).normalized : Vector3.zero;
        foreach (Transform c in root)
        {
            var outward = root.TransformDirection(c.localPosition); outward.y = 0;
            outward = outward.sqrMagnitude > 1e-6f ? outward.normalized : Random.insideUnitSphere.normalized;
            var v = outward * Random.Range(1.2f, 2.4f) * k + Vector3.up * Random.Range(2.0f, 3.4f) * k + hit * 1.6f * k;
            fx.pieces.Add(new Piece { t = c, v = v, w = Random.insideUnitSphere * Random.Range(240f, 540f), s0 = c.localScale });
        }
        return true;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        life += dt;
        float fade = life < FadeStart ? 1f : 1f - Mathf.SmoothStep(0f, 1f, (life - FadeStart) / (Life - FadeStart));
        foreach (var p in pieces)
        {
            if (p.t == null) continue;
            var pos = p.t.position;
            if (p.bounces < 2)
            {
                p.v.y -= Gravity * dt;
                pos += p.v * dt;
                p.t.rotation = Quaternion.Euler(p.w * dt) * p.t.rotation;
                if (pos.y < waterY && p.v.y < 0f)
                {   // chạm nước: nảy thấp một lần, lần sau thì nổi lại và trôi chậm
                    pos.y = waterY;
                    p.bounces++;
                    p.v = p.bounces == 1 ? new Vector3(p.v.x * 0.45f, -p.v.y * 0.25f, p.v.z * 0.45f) : new Vector3(p.v.x * 0.3f, 0f, p.v.z * 0.3f);
                    p.w *= 0.35f;
                }
            }
            else
            {
                pos += new Vector3(p.v.x, 0f, p.v.z) * dt;
                p.v *= 1f - Mathf.Min(1f, 3f * dt);
            }
            if (life > FadeStart) pos.y -= 0.35f * dt;                         // chìm dần
            p.t.position = pos;
            p.t.localScale = p.s0 * fade;
        }
        if (life >= Life) Destroy(gameObject);
    }
}
