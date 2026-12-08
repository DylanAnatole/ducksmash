using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// Entry point: builds camera, light, UI, map, game and settings at runtime.
// No home screen: the game opens straight on the level map.
public static class App
{
    public static Canvas Canvas;
    public static MapScreen Map;
    public static GameController Game;
    public static SettingsPopup Settings;
    public static LivesPopup LivesPop;
    public static CheatMenu Cheat;
#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern int DS_IsTouchDevice();
#endif
    public static bool Mobile;   // phone/tablet browser: lighter effects + shadows

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
    static void Boot()
    {
        if (GameObject.Find("DuckSmashApp") != null) return;
#if UNITY_WEBGL && !UNITY_EDITOR
        Application.targetFrameRate = -1;   // WebGL: -1 = browser requestAnimationFrame (vsync); a fixed value switches to setTimeout and judders
#else
        Application.targetFrameRate = 60;
        Screen.sleepTimeout = SleepTimeout.NeverSleep;   // aiming takes a while: don't let the phone dim mid-shot
#endif
        var root = new GameObject("DuckSmashApp");

        var cam = Camera.main;
        if (cam == null) { cam = new GameObject("Main Camera").AddComponent<Camera>(); cam.tag = "MainCamera"; }
        cam.clearFlags = CameraClearFlags.SolidColor; cam.backgroundColor = new Color(0.07f, 0.09f, 0.18f);   // night navy: the white tub and bright toys pop
        cam.nearClipPlane = 0.3f; cam.farClipPlane = 200;

        var sun = Object.FindObjectOfType<Light>();
        if (sun == null) sun = new GameObject("Sun").AddComponent<Light>();
        sun.type = LightType.Directional; sun.transform.rotation = Quaternion.Euler(58, -35, 0);
        // phone profile ("ds_forceMobile" pref lets us test it in the editor / on desktop)
        Mobile = Application.isMobilePlatform || PlayerPrefs.GetInt("ds_forceMobile", 0) == 1;
#if UNITY_WEBGL && !UNITY_EDITOR
        if (DS_IsTouchDevice() == 1) Mobile = true;   // iPad: light profile too
#endif
        // phones: no realtime shadow pass at all (ducks get a cheap blob instead), no HDR/MSAA buffers,
        // and no physics stepping (the game has its own 2D sim; Unity physics has nothing to do)
        cam.allowHDR = false; cam.allowMSAA = true;   // MSAA on phones too: jagged model edges looked cheap (tile GPUs resolve 4x almost for free)
        Physics.simulationMode = SimulationMode.Script; Physics2D.simulationMode = SimulationMode2D.Script;
        Physics.autoSyncTransforms = false;
        sun.intensity = 1.05f; sun.shadows = Mobile ? LightShadows.None : LightShadows.Soft; sun.shadowStrength = 0.55f; sun.color = new Color(1f, 0.97f, 0.92f);
        RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Flat;
        RenderSettings.ambientLight = new Color(0.62f, 0.6f, 0.72f);
        QualitySettings.shadowDistance = 32; QualitySettings.shadowCascades = 1;            // whole tub fits in one cascade
        QualitySettings.shadowResolution = Mobile ? ShadowResolution.Low : ShadowResolution.Medium; QualitySettings.shadowProjection = ShadowProjection.StableFit;
        QualitySettings.antiAliasing = 4;   // smooth model edges everywhere (no "răng cưa")
        QualitySettings.pixelLightCount = 1; QualitySettings.softParticles = false;

        if (Object.FindObjectOfType<EventSystem>() == null) new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        var cgo = new GameObject("Canvas", typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        cgo.transform.SetParent(root.transform);
        Canvas = cgo.GetComponent<Canvas>(); Canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        var scaler = cgo.GetComponent<CanvasScaler>(); scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1080, 1920); scaler.matchWidthOrHeight = 0f;   // fit width: phones are tall, never clip sideways

        Sfx.Init(root);
        FxKit.Init(root.transform);
        ScreenFade.Init(root.transform);
        root.AddComponent<AppInput>();
        Game = new GameObject("Game").AddComponent<GameController>(); Game.transform.SetParent(root.transform); Game.Init(cam, Canvas.transform);
        Map = new GameObject("Map").AddComponent<MapScreen>(); Map.transform.SetParent(root.transform); Map.Build(Canvas.transform);
        Settings = new GameObject("SettingsCtl").AddComponent<SettingsPopup>(); Settings.transform.SetParent(root.transform); Settings.Build(Canvas.transform);
        LivesPop = LivesPopup.Build(Canvas.transform); LivesPop.transform.SetParent(root.transform);
        Cheat = CheatMenu.Build(Canvas.transform); Cheat.transform.SetParent(root.transform);
        ShowMap();
        Game.StartCoroutine(Game.Prewarm());   // build block/duck templates in the background while the map is shown
    }

    public static void ShowMap() { ScreenFade.Kick(); Game.Close(); Map.Show(); }
    public static void StartLevel(int n)
    {
        if (Lives.Costs(n) && Lives.Count <= 0) { LivesPop.Open(() => StartLevel(n)); return; }   // no heart: the hearts card instead (it starts the level once one is back)
        ScreenFade.Kick(); Map.Hide(); Game.StartLevel(n);
    }
    public static void OpenSettings(bool inGame) => Settings.Open(inGame);
}
