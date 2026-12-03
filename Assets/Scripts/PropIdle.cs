using UnityEngine;

// Chuyển động của khối nạp từ FBX. DuckMeshArt.TryBlock / TryBumper tự gắn.
//   1. Lúc đứng yên: nhấp nhô, xoay chậm, phập phồng... nhẹ, lệch pha theo vị trí.
//   2. Bị đánh trúng mà chưa vỡ (Hit): ngả ra xa phía bị đánh, dẹt xuống rồi bật lại kiểu thạch, tắt dần ~0.7 giây;
//      thùng gỗ / bình gốm / rương / boss nứt dần theo máu (dùng mảnh cắt sẵn Prop_<type>_Frac ghép khít, hé màu ruột);
//      phao xẹp bớt theo máu.
// Chỉ động vào các con (Mesh, Spark, Glow, Arrow, Plate1..3, Cracked), không động vào gốc, nên không đụng tới
// vị trí / scale / chớp trắng / hiệu ứng vỡ mà GameController đặt cho b.view. Tắt toàn bộ: PropIdle.Enabled = false.
public class PropIdle : MonoBehaviour
{
    public static bool Enabled = true;
    public string Kind;
    public string FracKey;   // look variant (Prop_<type>_v<N>): its own pre-cut pieces for the cracks

    Transform[] parts; Vector3[] basePos; Quaternion[] baseRot; Vector3[] baseScale;
    float phase;

    // phản ứng trúng đòn
    float hitT = 99f, hitAmp; Vector3 hitAxis = Vector3.right;
    float deflate;                                   // phao: 0 -> xẹp dần
    Transform cracked; Vector3[] crackBase, crackDir; Quaternion[] crackRot;

    void Start() { Capture(); var p = transform.position; phase = p.x * 1.7f + p.z * 1.3f; }

    void Capture()
    {
        int n = transform.childCount;
        parts = new Transform[n]; basePos = new Vector3[n]; baseRot = new Quaternion[n]; baseScale = new Vector3[n];
        for (int i = 0; i < n; i++)
        {
            var c = transform.GetChild(i);
            parts[i] = c; basePos[i] = c.localPosition; baseRot[i] = c.localRotation; baseScale[i] = c.localScale;
        }
    }

    // Gọi khi khối bị đánh trúng mà chưa vỡ. hitDirSim: hướng cú đánh theo toạ độ sim (y xuống), hpLeft: máu còn lại / máu tối đa.
    public void Hit(Vector2 hitDirSim, float hpLeft, bool hard = false)
    {
        if (parts == null) Capture();
        var d = hitDirSim.sqrMagnitude > 0.01f ? new Vector3(hitDirSim.x, 0, -hitDirSim.y).normalized : Random.insideUnitSphere;
        d.y = 0; if (d.sqrMagnitude < 1e-4f) d = Vector3.forward;
        // trục ngả: vuông góc hướng đánh, tính trong không gian của khối
        hitAxis = transform.InverseTransformDirection(Vector3.Cross(Vector3.up, d.normalized)).normalized;
        hitAmp = hard ? 3f : Kind == "boss" ? 4f : Kind == "crate" || Kind == "chest" ? 7f : 10f;
        hitT = 0f;
        if (Kind == "ring") deflate = 1f - Mathf.Clamp01(hpLeft);
        if (Kind == "crate" || Kind == "vase" || Kind == "chest" || Kind == "boss") Crack(1f - Mathf.Clamp01(hpLeft));
    }

    // Nứt: thay Mesh bằng các mảnh cắt sẵn ghép khít, hé ra theo mức hư hại (0..1)
    void Crack(float damage)
    {
        if (cracked == null)
        {
            var mesh = transform.Find("Mesh");
            var prefab = Resources.Load<GameObject>("PropMeshes/Prop_" + (string.IsNullOrEmpty(FracKey) ? Kind : FracKey) + "_Frac");
            if (mesh == null || prefab == null) return;
            var go = Instantiate(prefab, transform, false); go.name = "Cracked";
            cracked = go.transform;
            cracked.localPosition = mesh.localPosition; cracked.localRotation = mesh.localRotation; cracked.localScale = mesh.localScale;
            DuckMeshArt.DressFragments(cracked, Kind);
            foreach (var r in mesh.GetComponentsInChildren<Renderer>()) r.enabled = false;
            int n = cracked.childCount;
            crackBase = new Vector3[n]; crackDir = new Vector3[n]; crackRot = new Quaternion[n];
            for (int i = 0; i < n; i++)
            {
                var c = cracked.GetChild(i);
                crackBase[i] = c.localPosition; crackRot[i] = c.localRotation;
                var o = c.localPosition; o.y *= 0.3f;
                crackDir[i] = o.sqrMagnitude > 1e-6f ? o.normalized : Random.onUnitSphere;
            }
            Capture();   // thêm "Cracked" vào danh sách con được lắc
        }
        float gap = damage * (Kind == "boss" ? 0.14f : 0.07f);    // đơn vị model (khối chuẩn ~0.7, boss 2.3)
        for (int i = 0; i < cracked.childCount; i++)
        {
            var c = cracked.GetChild(i);
            c.localPosition = crackBase[i] + crackDir[i] * gap;
            c.localRotation = Quaternion.Euler(crackDir[i].z * damage * 6f, 0, -crackDir[i].x * damage * 6f) * crackRot[i];
        }
    }

    void Update()
    {
        if (!Enabled || parts == null) return;
        float t = Time.time + phase;
        // trúng đòn: ngả + dẹt rồi bật lại, tắt dần
        Quaternion knock = Quaternion.identity; Vector3 squash = Vector3.one;
        if (hitT < 0.75f)
        {
            hitT += Time.deltaTime;
            float e = Mathf.Exp(-6f * hitT);
            knock = Quaternion.AngleAxis(hitAmp * e * Mathf.Cos(hitT * 18f), hitAxis);
            float sq = 0.12f * Mathf.Exp(-10f * hitT) * Mathf.Cos(hitT * 22f);
            squash = new Vector3(1f + sq * 0.5f, 1f - sq, 1f + sq * 0.5f);
        }
        for (int i = 0; i < parts.Length; i++)
        {
            var c = parts[i]; if (c == null) continue;   // đĩa bị hất, vỏ băng vỡ: đã bị huỷ
            string n = c.name;
            if (n == "Contact" || n == "Ring" || n == "__mesh") continue;   // bóng tròn dưới khối, vòng chọn, marker: đứng yên
            Vector3 pos = basePos[i]; Quaternion rot = baseRot[i]; Vector3 sc = baseScale[i];

            if (n == "Spark") sc *= 1f + 0.18f * Mathf.Sin(t * 19f) * Mathf.Sin(t * 7.3f);   // tia lửa nhấp nháy
            else if (n == "Glow") sc *= 1f + 0.06f * Mathf.Sin(t * 2.6f);                    // quả cầu laser phập phồng
            else if (n == "Arrow") pos.y += 0.02f * Mathf.Sin(t * 2.6f + 0.6f);
            else Bob(ref pos, ref rot, ref sc, t, i);

            if (deflate > 0f) { sc = new Vector3(sc.x * (1f + 0.08f * deflate), sc.y * (1f - 0.3f * deflate), sc.z * (1f + 0.08f * deflate)); pos.y *= 1f - 0.3f * deflate; }
            // trúng đòn quanh chân khối (gốc ở mặt nước)
            pos = knock * Vector3.Scale(pos, squash); rot = knock * rot; sc = Vector3.Scale(sc, squash);
            c.localPosition = pos; c.localRotation = rot; c.localScale = sc;
        }
    }

    void Bob(ref Vector3 pos, ref Quaternion rot, ref Vector3 sc, float t, int i)
    {
        switch (Kind)
        {
            case "cookie": case "ice": case "soap": case "vase": case "glass": case "tnt": case "plates":
                pos.y += 0.012f * Mathf.Sin(t * 1.6f + i * 0.5f);                            // nổi lềnh bềnh
                rot = Quaternion.Euler(1.5f * Mathf.Sin(t * 1.1f), 0, 1.5f * Mathf.Sin(t * 1.3f + 1f)) * rot;
                break;
            case "gold":
                pos.y += 0.012f * Mathf.Sin(t * 1.6f);
                rot = Quaternion.Euler(0, Time.time * 28f, 0) * rot;                         // ánh kim lướt qua ngôi sao
                break;
            case "ring":
                pos.y += 0.02f * Mathf.Sin(t * 1.4f);
                rot = Quaternion.Euler(2f * Mathf.Sin(t * 1.2f), Time.time * 10f, 0) * rot;
                break;
            case "bathbomb":
                float f = 1f + 0.025f * Mathf.Sin(t * 3.2f);                                   // sủi bọt
                sc = new Vector3(sc.x * f, sc.y * (2f - f), sc.z * f);
                pos.y += 0.008f * Mathf.Sin(t * 1.6f);
                break;
            case "boss":
                float b = Mathf.Sin(t * 1.25f);                                               // "thở"
                sc = new Vector3(sc.x * (1f - 0.012f * b), sc.y * (1f + 0.025f * b), sc.z * (1f - 0.012f * b));
                break;
            case "pixel":
                pos.y += 0.006f * Mathf.Sin(t * 2f);
                break;
            case "bumper":
                sc *= 1f + 0.015f * Mathf.Sin(t * 2.2f);
                break;
            // crate, chest, stone, domino, plank, screw, laser: đứng yên (vật nặng / cấu trúc)
        }
    }
}
