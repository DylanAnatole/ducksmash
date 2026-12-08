using System;
using UnityEngine;
using UnityEngine.UI;

// Lives ("mạng"): 5 hearts, one comes back every 20 minutes (real time, also while the game is closed).
// A heart is only spent when a campaign level is lost or abandoned after the first shot; a win or a
// continue keeps it. Tutorials (1-5), the sandbox and the smash levels are free.
// With no hearts a level will not start: the hearts card shows the countdown and a coin refill.
public static class Lives
{
    public const int Max = 5, RegenSec = 20 * 60, RefillPrice = 120;
    const string K = "ds_lives", KT = "ds_lives_t";

    static long Now => DateTimeOffset.UtcNow.ToUnixTimeSeconds();
    static long Stamp { get => long.TryParse(PlayerPrefs.GetString(KT, ""), out var v) ? v : Now; set => PlayerPrefs.SetString(KT, value.ToString()); }

    // hand out every heart the clock has earned since the stamp
    static int Sync()
    {
        int n = PlayerPrefs.GetInt(K, Max);
        if (n >= Max) return n;
        long t = Stamp, el = Now - t;
        if (el < 0) { Stamp = Now; PlayerPrefs.Save(); return n; }   // clock moved back: restart the countdown, never pay out
        int g = (int)(el / RegenSec);
        if (g > 0) { n = Mathf.Min(Max, n + g); PlayerPrefs.SetInt(K, n); Stamp = t + (long)g * RegenSec; PlayerPrefs.Save(); }
        return n;
    }

    // demo cheat: hearts never run out and nothing is spent
    public static bool Infinite { get => PlayerPrefs.GetInt("ds_lives_inf", 0) == 1; set { PlayerPrefs.SetInt("ds_lives_inf", value ? 1 : 0); PlayerPrefs.Save(); } }
    public static int Count => Infinite ? Max : Sync();
    public static bool Full => Count >= Max;
    public static int SecondsToNext { get { if (Sync() >= Max) return 0; return Mathf.Max(0, (int)(RegenSec - (Now - Stamp))); } }

    public static void Lose()
    {
        int n = Sync(); if (n <= 0) return;
        if (n >= Max) Stamp = Now;   // the countdown starts with the first missing heart
        PlayerPrefs.SetInt(K, n - 1); PlayerPrefs.Save();
    }

    public static void Refill() { PlayerPrefs.SetInt(K, Max); PlayerPrefs.Save(); }
    public static void Reset() { PlayerPrefs.DeleteKey(K); PlayerPrefs.DeleteKey(KT); }

    public static bool Costs(int lv) => !Infinite && lv > LevelLibrary.Onboarding && lv <= LevelLibrary.Count;
    public static string Clock(int s) => (s / 60).ToString("00") + ":" + (s % 60).ToString("00");
}

// The hearts card: big heart with the count, the countdown to the next heart, a coin refill.
// Opened by the map's heart pill, and by any level start when no heart is left (then it starts the
// level by itself once a heart is bought).
public class LivesPopup : MonoBehaviour
{
    static readonly Color Ink = new Color(0.15f, 0.2f, 0.32f), Green = new Color(0.3f, 0.75f, 0.4f), Grey = new Color(0.72f, 0.75f, 0.8f), Pink = new Color(0.95f, 0.35f, 0.45f);
    RectTransform root, heartRt; Text title, count, line, refillTxt, note; Button refill, wait; Image glow;
    Action pending; float t, shake;
    public bool IsOpen => root != null && root.gameObject.activeSelf;

    public static LivesPopup Build(Transform canvas)
    {
        var go = new GameObject("LivesCtl"); var p = go.AddComponent<LivesPopup>(); p.Make(canvas); return p;
    }

    void Make(Transform canvas)
    {
        root = UIKit.Stretch(UIKit.Rect("Lives", canvas));
        var dim = root.gameObject.AddComponent<Image>(); dim.color = UIKit.DimColor;
        var db = root.gameObject.AddComponent<Button>(); db.transition = Selectable.Transition.None; db.onClick.AddListener(Close);
        var card = UIKit.SkinPanel(root, "panel", "Card").rectTransform; UIKit.Place(card, 0.5f, 0.5f, 0, -20, 860, 1000); card.gameObject.AddComponent<PopIn>();
        card.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
        var csh = card.gameObject.AddComponent<Shadow>(); csh.effectColor = new Color(0.05f, 0.1f, 0.2f, 0.35f); csh.effectDistance = new Vector2(0, -16);
        var head = UIKit.SkinPanel(card, "ribbon_purple", "Header"); UIKit.Place(head.rectTransform, 0.5f, 1, 0, -30, 1000, 240);
        title = UIKit.Outlined(UIKit.Label(head.transform, "", 60, Color.white), new Color(0.15f, 0.05f, 0.3f, 0.5f), 3); title.rectTransform.offsetMin = new Vector2(0, 40);
        var x = UIKit.Btn(card, "", Color.white, Ink, 40, Close, "CloseX"); UIKit.Place((RectTransform)x.transform, 1, 1, -40, -40, 110, 110);
        if (UIKit.Skin("close") != null) { var ci = x.GetComponent<Image>(); ci.sprite = UIKit.Skin("close"); ci.type = Image.Type.Simple; ci.color = Color.white; ci.pixelsPerUnitMultiplier = 1; }
        glow = UIKit.Rect("Glow", card).gameObject.AddComponent<Image>(); glow.sprite = UIKit.Skin("glow_soft"); glow.raycastTarget = false;
        glow.color = new Color(1f, 0.45f, 0.55f, 0.8f); UIKit.Place(glow.rectTransform, 0.5f, 1, 0, -345, 540, 540);
        var hi = UIKit.Rect("Heart", card).gameObject.AddComponent<Image>(); hi.sprite = UIKit.Skin("heart"); hi.preserveAspect = true; hi.raycastTarget = false;
        if (hi.sprite == null) hi.color = Pink;
        heartRt = UIKit.Place(hi.rectTransform, 0.5f, 1, 0, -345, 300, 280);
        count = UIKit.Outlined(UIKit.Label(heartRt, "", 110, Color.white), new Color(0.42f, 0.05f, 0.14f), 5); UIKit.Place(count.rectTransform, 0.5f, 0.5f, 0, 12, 260, 150);
        line = UIKit.Label(card, "", 38, Ink); UIKit.Place(line.rectTransform, 0.5f, 1, 0, -545, 760, 110); line.horizontalOverflow = HorizontalWrapMode.Wrap;
        refill = UIKit.Btn(card, "", Green, Color.white, 44, Refill, "Refill"); UIKit.Place((RectTransform)refill.transform, 0.5f, 0, 0, 330, 640, 140);
        refillTxt = UIKit.BtnText(refill); refillTxt.supportRichText = true;
        wait = UIKit.Btn(card, "Đợi thêm", new Color(0.3f, 0.6f, 1f), Color.white, 40, Close, "Wait"); UIKit.Place((RectTransform)wait.transform, 0.5f, 0, 0, 190, 400, 110);
        note = UIKit.Label(card, "", 30, new Color(0.36f, 0.4f, 0.55f)); UIKit.Place(note.rectTransform, 0.5f, 0, 0, 110, 760, 44);
        root.gameObject.SetActive(false);
    }

    // onReady: what to do once a heart is available (start the level the player asked for)
    public void Open(Action onReady = null)
    {
        pending = onReady; t = 0; shake = 0;
        root.SetAsLastSibling(); root.gameObject.SetActive(true); Sfx.Play("pop", 0.6f, onReady != null ? 0.8f : 1.1f);
        Refresh();
    }

    public void Close() { if (!IsOpen) return; root.gameObject.SetActive(false); pending = null; Sfx.Play("click"); }

    void Refill()
    {
        if (Lives.Full) { Close(); return; }
        if (SaveData.Coins < Lives.RefillPrice)
        {
            Sfx.Play("squeak", 0.5f, 0.7f); Sfx.Buzz(20); shake = 0.35f;
            note.text = "Chưa đủ xu! Cần " + Lives.RefillPrice + ", bạn có " + SaveData.Coins + "."; note.color = new Color(0.85f, 0.25f, 0.25f);
            return;
        }
        SaveData.Coins -= Lives.RefillPrice; Lives.Refill();
        Sfx.Play("coin"); Sfx.Play("star", 0.8f, 1.2f); Sfx.Buzz(15);
        App.Map?.Refresh();
        var go = pending; root.gameObject.SetActive(false); pending = null;
        go?.Invoke();   // straight back into the level they wanted
    }

    void Refresh(bool clockOnly = false)
    {
        int n = Lives.Count; bool full = n >= Lives.Max;
        title.text = n <= 0 ? "HẾT MẠNG" : "MẠNG CHƠI";
        count.text = n.ToString();
        line.text = full ? "Mạng đầy! Thua 1 màn sẽ mất 1 mạng." : "Mạng tiếp theo sau <b>" + Lives.Clock(Lives.SecondsToNext) + "</b>\n<size=30>Cứ " + Lives.RegenSec / 60 + " phút hồi 1 mạng · tối đa " + Lives.Max + "</size>";
        if (clockOnly) { refill.gameObject.SetActive(!full); return; }
        bool can = SaveData.Coins >= Lives.RefillPrice;
        refill.gameObject.SetActive(!full);
        refillTxt.text = "Hồi đầy " + Lives.Max + " mạng  <size=36>· " + Lives.RefillPrice + " xu</size>";
        UIKit.SkinButton(refill.GetComponent<Image>(), can ? Green : Grey);
        UIKit.BtnText(wait).text = full ? "OK" : n <= 0 ? "Đợi thêm" : "Đóng";
        note.color = new Color(0.36f, 0.4f, 0.55f); note.text = full ? "" : "Bạn có " + SaveData.Coins + " xu";
    }

    void Update()
    {
        if (!IsOpen) return;
        float dt = Mathf.Min(Time.unscaledDeltaTime, 0.05f); t += dt; shake = Mathf.Max(0, shake - dt);
        heartRt.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(t * 5f) * (Lives.Count > 0 ? 1f : 0.4f));   // a weak beat with no hearts left
        glow.rectTransform.localScale = Vector3.one * (0.94f + 0.08f * Mathf.Sin(t * 3.1f));
        ((RectTransform)refill.transform).anchoredPosition = new Vector2(Mathf.Sin(shake * 60f) * 16f * shake, 330);
        if (Time.frameCount % 15 == 0 && shake <= 0)
        {   // the countdown ticks; a heart that arrives while the card is open starts the waiting level
            int before = int.TryParse(count.text, out var c) ? c : 0;
            Refresh(true);
            if (before <= 0 && Lives.Count > 0 && pending != null) { var go = pending; root.gameObject.SetActive(false); pending = null; Sfx.Play("star", 0.8f, 1.2f); go(); }
        }
    }
}
