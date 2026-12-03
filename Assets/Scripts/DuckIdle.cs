using UnityEngine;

// Animation cánh cho vịt nạp từ FBX (Wing_L / Wing_R, pivot ở vai). DuckMeshArt.TryDuck tự gắn.
// Chỉ xoay hai cánh: Body / Eye vẫn do GameController điều khiển (nhún, co giãn, chớp mắt), cánh nằm dưới Body
// nên vẫn co giãn theo các hiệu ứng đó.
//
//   Đứng yên   : phập phồng ±3° như thở, thỉnh thoảng vỗ nhanh hai cái (3–7 giây).
//   Đang bay   : vỗ nhanh, mạnh dần theo tốc độ.
//   Va chạm    : cánh bung ra rồi rung tắt dần (~0.6 giây), mạnh theo độ va.
//   Choáng     : cánh rũ xuống, lắc lư chậm.
//   Ăn mừng/thắng : hai cánh vẫy luân phiên như giơ tay reo hò.
//   Thua       : cánh rũ, gần như không động.
//
// Trạng thái lấy từ game qua Feed(...) (thêm 1 dòng vào GameController, xem README).
// Không có Feed thì vẫn tự đoán va chạm khi tốc độ giảm đột ngột. Tắt toàn bộ: DuckIdle.Enabled = false.
public class DuckIdle : MonoBehaviour
{
    public static bool Enabled = true;

    Transform wingL, wingR; Quaternion baseL, baseR;
    Vector3 lastPos; float speed, phase, nextFlap, flapT = -1f;
    float impactT = 99f, impactK, lastSquash, cheer, dizzy, fedAt = -9f;
    string mood = "play";
    float angL, angR;   // góc hiện tại (làm mượt)

    // Gọi mỗi khung hình từ GameController với số liệu của chính con vịt này.
    public void Feed(float squash, float cheerT, float dizzyT, string state)
    {
        if (squash > lastSquash + 0.04f) Impact(squash / 0.3f);   // game vừa đặt squash mới -> vừa va chạm
        lastSquash = squash; cheer = cheerT; dizzy = dizzyT; mood = state; fedAt = Time.time;
    }

    // strength 0..1 (0.4 ~ va nhẹ vào khối, 1 ~ đâm mạnh vào thành bồn)
    public void Impact(float strength)
    {
        impactT = 0f; impactK = Mathf.Clamp01(strength);
    }

    void Start()
    {
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "Wing_L") wingL = t;
            else if (t.name == "Wing_R") wingR = t;
        }
        if (wingL) baseL = wingL.localRotation;
        if (wingR) baseR = wingR.localRotation;
        lastPos = transform.position;
        phase = Random.value * 10f;
        nextFlap = Time.time + Random.Range(2f, 6f);
    }

    void Update()
    {
        if (!Enabled || (wingL == null && wingR == null)) return;
        float dt = Mathf.Max(Time.deltaTime, 1e-4f);
        float v = (transform.position - lastPos).magnitude / dt; lastPos = transform.position;
        float prev = speed;
        speed = Mathf.Lerp(speed, v, 1f - Mathf.Exp(-10f * dt));
        bool fed = Time.time - fedAt < 0.5f;
        if (!fed && prev > 6f && speed < prev * 0.55f) Impact(Mathf.Clamp01(prev / 15f));   // tự đoán va chạm

        float t = Time.time + phase;
        float both = 0f, l = 0f, r = 0f;   // góc chung + riêng từng cánh (độ, dương = xoè ra)

        bool win = mood == "win", lose = mood == "lose";
        if (lose)
        {
            both = -9f + 1f * Mathf.Sin(t * 1.2f);                                    // rũ, thở rất nhẹ
        }
        else if (win || cheer > 0.05f)
        {   // vẫy luân phiên như reo hò
            float k = win ? 1f : Mathf.Clamp01(cheer * 2f);
            l = k * (32f + 22f * Mathf.Sin(t * 9f));
            r = k * (32f + 22f * Mathf.Sin(t * 9f + Mathf.PI));
        }
        else if (dizzy > 0.05f)
        {
            both = -7f + 6f * Mathf.Sin(t * 2.3f);                                    // choáng: rũ, lắc lư
        }
        else
        {
            both = 3f * Mathf.Sin(t * 1.6f);                                          // thở
            if (flapT < 0f && Time.time > nextFlap) flapT = 0f;                       // thỉnh thoảng vỗ hai cái
            if (flapT >= 0f)
            {
                flapT += dt;
                both += 22f * Mathf.Max(0f, Mathf.Sin(flapT * Mathf.PI * 2f * 3.5f)) * Mathf.Clamp01(1f - flapT / 0.6f);
                if (flapT > 0.6f) { flapT = -1f; nextFlap = Time.time + Random.Range(3f, 7f); }
            }
            float fast = Mathf.Clamp01((speed - 2f) / 8f);                             // bay: ~2 -> 10 đơn vị/giây
            both += fast * (12f + 26f * (0.5f + 0.5f * Mathf.Sin(Time.time * Mathf.PI * 2f * 7f)));
        }

        // va chạm: bung ra rồi rung tắt dần, cộng lên mọi trạng thái
        if (impactT < 0.7f)
        {
            impactT += dt;
            both += impactK * 48f * Mathf.Exp(-impactT * 6f) * Mathf.Cos(impactT * 30f);
        }

        float tl = both + l, tr = both + r;
        float s = 1f - Mathf.Exp(-(impactT < 0.1f ? 60f : 18f) * dt);                 // va chạm: phản ứng tức thì
        angL = Mathf.Lerp(angL, tl, s); angR = Mathf.Lerp(angR, tr, s);

        // vịt nhìn +Z: xoay dương quanh Z đưa mép dưới cánh phải ra ngoài (+X); cánh trái ngược dấu
        if (wingR) wingR.localRotation = baseR * Quaternion.Euler(0f, 0f, angR);
        if (wingL) wingL.localRotation = baseL * Quaternion.Euler(0f, 0f, -angL);
    }
}
