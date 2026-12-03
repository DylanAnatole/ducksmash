using UnityEngine;

// Small "what does this duck do" effects on the FBX ducks (added by DuckMeshArt.TryDuck):
//   bomb    : the fuse spark flickers hard, like it is about to go off
//   rocket  : the exhaust flame flutters and stretches
//   zap     : blue/yellow electric arcs crackle around the body now and then
//   rainbow : the sparkle cycles through the rainbow
// Only touches its own children (Spark, the arcs); Body / wings / root stay with the game and DuckIdle.
public class DuckKindFx : MonoBehaviour
{
    public static bool Enabled = true;
    public string Kind;

    Transform spark; Vector3 sparkBase; Renderer sparkR; Material sparkMat;
    LineRenderer[] arcs; float nextArc, arcT;
    float seed;
    static Material arcMat;

    void Start()
    {
        seed = Random.value * 10f;
        foreach (var t in GetComponentsInChildren<Transform>(true)) if (t.name == "Spark") { spark = t; break; }
        if (spark != null) { sparkBase = spark.localScale; sparkR = spark.GetComponent<Renderer>(); }
        if (Kind == "rainbow" && sparkR != null) sparkMat = sparkR.material;   // own copy: hue cycles per duck
        if (Kind == "zap")
        {
            if (arcMat == null) { var sh = Shader.Find("Sprites/Default"); if (sh != null) arcMat = new Material(sh); }
            if (arcMat != null)
            {
                arcs = new LineRenderer[2];
                for (int i = 0; i < 2; i++)
                {
                    var go = new GameObject("Arc" + i); go.transform.SetParent(transform, false);
                    var lr = go.AddComponent<LineRenderer>(); lr.sharedMaterial = arcMat; lr.useWorldSpace = false;
                    lr.positionCount = 7; lr.widthMultiplier = 0.05f; lr.numCapVertices = 2;
                    lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; lr.receiveShadows = false;
                    lr.startColor = lr.endColor = i == 0 ? new Color(0.55f, 0.95f, 1f) : new Color(1f, 0.95f, 0.45f);
                    lr.enabled = false; arcs[i] = lr;
                }
            }
            nextArc = Time.time + Random.Range(0.2f, 0.8f);
        }
    }

    void Update()
    {
        if (!Enabled) return;
        float t = Time.time + seed;
        switch (Kind)
        {
            case "bomb":
                if (spark) spark.localScale = sparkBase * (0.75f + 0.55f * Mathf.PerlinNoise(t * 9f, 0.3f));
                break;
            case "rocket":
                if (spark) { float n = Mathf.PerlinNoise(t * 12f, 1.7f); spark.localScale = Vector3.Scale(sparkBase, new Vector3(0.85f + 0.3f * n, 0.85f + 0.3f * n, 0.9f + 0.7f * n)); }
                break;
            case "rainbow":
                if (sparkMat) sparkMat.color = Color.HSVToRGB(Mathf.Repeat(t * 0.35f, 1f), 0.55f, 1f);
                if (spark) spark.localScale = sparkBase * (0.9f + 0.2f * Mathf.Sin(t * 5f));
                break;
            case "zap":
                if (arcs == null) break;
                if (arcT > 0)
                {
                    arcT -= Time.deltaTime;
                    if (arcT <= 0) foreach (var a in arcs) a.enabled = false;
                    else foreach (var a in arcs) Jag(a);   // re-jag every frame: crackle
                }
                else if (Time.time > nextArc)
                {
                    arcT = Random.Range(0.08f, 0.16f); nextArc = Time.time + Random.Range(0.45f, 1.3f);
                    foreach (var a in arcs) { a.enabled = true; Jag(a); }
                }
                break;
        }
    }

    // a short zig-zag bolt hugging the body (duck is ~1 unit wide, ~1.4 tall)
    void Jag(LineRenderer lr)
    {
        float a0 = Random.Range(0f, Mathf.PI * 2), a1 = a0 + Random.Range(1.2f, 2.2f) * (Random.value < 0.5f ? 1 : -1);
        float y0 = Random.Range(0.35f, 1.2f), y1 = Random.Range(0.35f, 1.2f);
        int n = lr.positionCount;
        for (int i = 0; i < n; i++)
        {
            float k = i / (float)(n - 1), a = Mathf.Lerp(a0, a1, k), r = 0.62f + (i % 2 == 0 ? 0.06f : -0.04f) + Random.Range(-0.05f, 0.05f);
            lr.SetPosition(i, new Vector3(Mathf.Cos(a) * r, Mathf.Lerp(y0, y1, k) + Random.Range(-0.08f, 0.08f), Mathf.Sin(a) * r * 1.25f));
        }
    }
}
