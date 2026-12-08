using System;
using UnityEngine;
using UnityEngine.UI;

// Demo cheat panel. Hidden on purpose: 5 quick taps on the map logo or on the in-game level plate open it
// (works in release builds too, so a demo can show any level / booster / popup on a phone or the web).
// Everything here only touches save data or calls the same game paths a real player would trigger.
public class CheatMenu : MonoBehaviour
{
    static readonly Color Ink = new Color(0.15f, 0.2f, 0.32f), Green = new Color(0.3f, 0.75f, 0.4f), Blue = new Color(0.3f, 0.6f, 1f),
        Yellow = new Color(1f, 0.78f, 0.2f), Red = new Color(0.92f, 0.36f, 0.32f), Purple = new Color(0.55f, 0.4f, 0.95f), Grey = new Color(0.72f, 0.75f, 0.8f);
    RectTransform root, card; Text status, lvlTxt, infTxt; Button inf, win, lose, addMoves; int pick = 6; float msgT;
    public bool IsOpen => root != null && root.gameObject.activeSelf;

    public static CheatMenu Build(Transform canvas)
    {
        var go = new GameObject("CheatCtl"); var c = go.AddComponent<CheatMenu>(); c.Make(canvas); return c;
    }

    // a target that opens the menu after 5 taps within 2 seconds
    public static void HookTaps(Graphic g)
    {
        if (g == null) return;
        g.raycastTarget = true;
        var b = g.gameObject.GetComponent<Button>(); if (b == null) b = g.gameObject.AddComponent<Button>();
        b.transition = Selectable.Transition.None;
        int taps = 0; float first = -9f;
        b.onClick.AddListener(() =>
        {
            if (Time.unscaledTime - first > 2f) { first = Time.unscaledTime; taps = 0; }
            if (++taps >= 5) { taps = 0; App.Cheat?.Open(); }
        });
    }

    void Make(Transform canvas)
    {
        root = UIKit.Stretch(UIKit.Rect("Cheat", canvas));
        var dim = root.gameObject.AddComponent<Image>(); dim.color = UIKit.DimColor;
        var db = root.gameObject.AddComponent<Button>(); db.transition = Selectable.Transition.None; db.onClick.AddListener(Close);
        card = UIKit.SkinPanel(root, "panel", "Card").rectTransform; UIKit.Place(card, 0.5f, 0.5f, 0, -10, 960, 1580); card.gameObject.AddComponent<PopIn>();
        card.gameObject.AddComponent<Button>().transition = Selectable.Transition.None;
        var head = UIKit.SkinPanel(card, "ribbon_purple", "Header"); UIKit.Place(head.rectTransform, 0.5f, 1, 0, -30, 1080, 240);
        var t = UIKit.Outlined(UIKit.Label(head.transform, "MENU DEMO", 60, Color.white), new Color(0.15f, 0.05f, 0.3f, 0.5f), 3); t.rectTransform.offsetMin = new Vector2(0, 40);
        var x = UIKit.Btn(card, "", Color.white, Ink, 40, Close, "CloseX"); UIKit.Place((RectTransform)x.transform, 1, 1, -40, -40, 110, 110);
        if (UIKit.Skin("close") != null) { var ci = x.GetComponent<Image>(); ci.sprite = UIKit.Skin("close"); ci.type = Image.Type.Simple; ci.color = Color.white; ci.pixelsPerUnitMultiplier = 1; }
        status = UIKit.Label(card, "", 30, new Color(0.36f, 0.4f, 0.55f)); UIKit.Place(status.rectTransform, 0.5f, 1, 0, -215, 880, 46);

        // section: economy
        Head("Tài nguyên", -285);
        Cell(0, 0, -360, "+1000 xu", Yellow, () => { SaveData.Coins += 1000; Done("+1000 xu"); });
        Cell(1, 0, -360, "+5 mỗi trợ giúp", Yellow, () => { foreach (var k in new[] { "hammer", "bomb", "moves" }) SaveData.SetBoost(k, SaveData.GetBoost(k) + 5); Done("+5 Búa, Bom nước, +3 Lượt"); });
        Cell(0, 1, -360, "Hồi đầy mạng", Green, () => { Lives.Refill(); Done("Mạng: " + Lives.Max + "/" + Lives.Max); });
        inf = Cell(1, 1, -360, "", Green, () => { Lives.Infinite = !Lives.Infinite; Done(Lives.Infinite ? "Mạng vô hạn: BẬT" : "Mạng vô hạn: TẮT"); });
        infTxt = UIKit.BtnText(inf);
        Cell(0, 2, -360, "Hết sạch mạng", Grey, () => { Lives.Infinite = false; for (int i = 0; i < Lives.Max; i++) Lives.Lose(); Done("Mạng: 0 (để demo màn hết mạng)"); });
        Cell(1, 2, -360, "Xu về 0", Grey, () => { SaveData.Coins = 0; Done("Xu: 0 (để demo thiếu xu)"); });

        // section: levels
        Head("Màn chơi", -800);
        Cell(0, 0, -875, "Mở khoá mọi màn", Blue, () => { SaveData.MaxLevel = LevelLibrary.Count; Done("Đã mở " + LevelLibrary.Count + " màn"); });
        var row = UIKit.Rect("Pick", card); UIKit.Place(row, 0.5f, 1, 215, -875, 420, 120);
        var minus = UIKit.Btn(row, "–", Purple, Color.white, 60, () => Step(-1), "Minus"); UIKit.Place((RectTransform)minus.transform, 0, 0.5f, 55, 0, 100, 110);
        lvlTxt = UIKit.Label(row, "", 40, Ink); UIKit.Place(lvlTxt.rectTransform, 0.5f, 0.5f, 0, 0, 200, 110);
        var plus = UIKit.Btn(row, "+", Purple, Color.white, 60, () => Step(1), "Plus"); UIKit.Place((RectTransform)plus.transform, 1, 0.5f, -55, 0, 100, 110);
        Cell(1, 1, -875, "Chơi màn này", Purple, () => { var n = pick; Close(); App.Settings?.Close(); App.StartLevel(n); });
        Cell(0, 1, -875, "Xoá tiến độ", Red, () => { SaveData.ResetProgress(); Close(); App.ShowMap(); });

        // section: in the current level
        Head("Trong màn đang chơi", -1150);
        win = Cell(0, 0, -1225, "Thắng ngay", Green, () => { Close(); App.Game.CheatWin(); });
        lose = Cell(1, 0, -1225, "Thua ngay", Red, () => { Close(); App.Game.CheatLose(); });
        addMoves = Cell(0, 1, -1225, "+5 vịt", Yellow, () => { App.Game.CheatMoves(5); Done("+5 vịt"); });
        Cell(1, 1, -1225, "Về bản đồ", Blue, () => { Close(); App.ShowMap(); });
        root.gameObject.SetActive(false);
    }

    void Head(string s, float y)
    {
        var h = UIKit.Label(card, s.ToUpper(), 32, new Color(0.45f, 0.3f, 0.85f), TextAnchor.MiddleLeft); UIKit.Place(h.rectTransform, 0.5f, 1, 0, y, 860, 50);
    }

    // two columns of buttons; row index steps down 130
    Button Cell(int col, int row, float y0, string label, Color c, Action a)
    {
        var b = UIKit.Btn(card, label, c, c == Yellow || c == Grey ? Ink : Color.white, 34, a, "Cheat_" + label);
        UIKit.Place((RectTransform)b.transform, 0.5f, 1, col == 0 ? -215 : 215, y0 - row * 130, 420, 116);
        return b;
    }

    void Step(int d) { pick = Mathf.Clamp(pick + d, 1, LevelLibrary.Count); lvlTxt.text = "Màn " + pick; }

    void Done(string msg) { Sfx.Play("coin", 0.6f, 1.2f); status.text = "Xong: " + msg; status.color = new Color(0.2f, 0.6f, 0.3f); msgT = 2.5f; App.Map?.Refresh(); Refresh(); }

    public void Open()
    {
        if (App.Game != null && App.Game.Active) pick = Mathf.Clamp(App.Game.CurrentLevel, 1, LevelLibrary.Count);
        Step(0); Refresh(); status.text = "Dành cho demo · bấm ngoài để đóng"; status.color = new Color(0.36f, 0.4f, 0.55f);
        root.SetAsLastSibling(); root.gameObject.SetActive(true); Sfx.Play("pop", 0.6f, 1.3f);
    }

    public void Close() { if (IsOpen) { root.gameObject.SetActive(false); Sfx.Play("click"); } }

    void Refresh()
    {
        infTxt.text = Lives.Infinite ? "Mạng vô hạn: BẬT" : "Mạng vô hạn: TẮT";
        UIKit.SkinButton(inf.GetComponent<Image>(), Lives.Infinite ? Green : Grey); infTxt.color = Lives.Infinite ? Color.white : Ink;
        bool inLevel = App.Game != null && App.Game.Active && App.Game.InPlay;
        foreach (var b in new[] { win, lose, addMoves }) { b.interactable = inLevel; var cg = b.GetComponent<CanvasGroup>(); if (cg == null) cg = b.gameObject.AddComponent<CanvasGroup>(); cg.alpha = inLevel ? 1f : 0.4f; }
    }

    void Update()
    {
        if (!IsOpen || msgT <= 0) return;
        msgT -= Time.unscaledDeltaTime;
        if (msgT <= 0) { status.text = "Dành cho demo · bấm ngoài để đóng"; status.color = new Color(0.36f, 0.4f, 0.55f); }
    }
}
