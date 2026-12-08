using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// "New thing!" tutorial in the genre style: the screen dims, a spotlight opens over the new item on the
// board, a hand points at it, and a small card says its name + ONE short line. Tap (or the button) to go on.
public class MechCard
{
    public class Entry { public string title, line; public Texture icon; public Func<Vector2> focus; public float radius = 130f; }

    RectTransform root, spotRt, ringRt, handRt, cardRt, badgeRt; RawImage spot, ring, icon; Image hand;
    Text title, line; Button ok; CanvasGroup cg, cardCg;
    readonly Queue<Entry> queue = new Queue<Entry>(); Entry cur;
    float t, closing = -1f; Vector2 focusNow;
    public Action onDone;
    public bool Visible => root != null && root.gameObject.activeSelf;

    static Texture2D spotTex;
    const float HOLE = 0.06f;   // hole radius as a fraction of the texture's half-size

    public void Build(Transform parent)
    {
        root = UIKit.Stretch(UIKit.Rect("MechCard", parent)); cg = root.gameObject.AddComponent<CanvasGroup>();
        var catcher = root.gameObject.AddComponent<Image>(); catcher.color = new Color(0, 0, 0, 0);   // eats taps on the board
        var bk = root.gameObject.AddComponent<Button>(); bk.transition = Selectable.Transition.None; bk.onClick.AddListener(Next);

        spot = UIKit.Rect("Spot", root).gameObject.AddComponent<RawImage>(); spot.texture = SpotTex(); spot.raycastTarget = false; spotRt = spot.rectTransform;
        spotRt.anchorMin = spotRt.anchorMax = new Vector2(0.5f, 0.5f);
        ring = UIKit.Rect("Ring", root).gameObject.AddComponent<RawImage>(); ring.texture = Art.RingTex(); ring.raycastTarget = false; ring.color = new Color(1f, 0.9f, 0.4f, 0.9f); ringRt = ring.rectTransform;
        ringRt.anchorMin = ringRt.anchorMax = new Vector2(0.5f, 0.5f);
        hand = UIKit.SkinPanel(root, "hand", "Hand"); hand.raycastTarget = false; handRt = hand.rectTransform;
        handRt.anchorMin = handRt.anchorMax = new Vector2(0.5f, 0.5f); handRt.sizeDelta = new Vector2(190, 190); handRt.pivot = new Vector2(0.3f, 0.9f);
        if (hand.sprite == null) hand.gameObject.SetActive(false);

        // the card: name + one line; the button hangs off its bottom edge
        var card = UIKit.SkinPanel(root, "board", "Card", 1.8f); card.raycastTarget = false; cardRt = card.rectTransform; cardCg = card.gameObject.AddComponent<CanvasGroup>();
        cardRt.anchorMin = cardRt.anchorMax = new Vector2(0.5f, 0.5f); cardRt.sizeDelta = new Vector2(920, 330);
        var badge = UIKit.SkinPanel(cardRt, "pill_red", "New", 1f); badge.raycastTarget = false; badgeRt = badge.rectTransform;
        UIKit.Place(badgeRt, 0, 1, 120, -6, 210, 86); badgeRt.localRotation = Quaternion.Euler(0, 0, 8);
        UIKit.Outlined(UIKit.Label(badgeRt, "MỚI!", 46, Color.white), new Color(0.45f, 0.05f, 0.1f, 0.9f), 3).rectTransform.offsetMin = new Vector2(0, 6);
        icon = UIKit.Rect("Icon", cardRt).gameObject.AddComponent<RawImage>(); icon.raycastTarget = false; UIKit.Place(icon.rectTransform, 0, 0.5f, 150, 10, 220, 220);
        title = UIKit.Outlined(UIKit.Label(cardRt, "", 74, new Color(1f, 0.62f, 0.12f)), new Color(0.35f, 0.17f, 0.05f, 1f), 4);
        line = UIKit.Label(cardRt, "", 46, new Color(0.15f, 0.2f, 0.32f));
        ok = UIKit.Btn(cardRt, "ĐÃ HIỂU!", new Color(0.3f, 0.75f, 0.4f), Color.white, 50, Next, "Ok");
        UIKit.Place((RectTransform)ok.transform, 0.5f, 0, 0, -8, 440, 136);
        root.gameObject.SetActive(false);
    }

    public void Show(List<Entry> entries)
    {
        queue.Clear(); foreach (var e in entries) queue.Enqueue(e);
        if (queue.Count == 0) return;
        root.gameObject.SetActive(true); root.SetAsLastSibling(); Open(queue.Dequeue());
    }

    public void Hide() { queue.Clear(); cur = null; if (root) root.gameObject.SetActive(false); }

    void Open(Entry e)
    {
        cur = e; t = 0; closing = -1f;
        title.text = e.title; line.text = e.line;
        bool hasIcon = e.icon != null; icon.gameObject.SetActive(hasIcon); if (hasIcon) icon.texture = e.icon;
        float tx = hasIcon ? 110 : 0, tw = hasIcon ? 640 : 860;
        UIKit.Place(title.rectTransform, 0.5f, 0.5f, tx, 62, tw, 100); UIKit.Place(line.rectTransform, 0.5f, 0.5f, tx, -38, tw, 70);
        line.horizontalOverflow = HorizontalWrapMode.Wrap; line.verticalOverflow = VerticalWrapMode.Overflow; line.supportRichText = true;
        if (e.line != null && e.line.Contains("\n")) line.rectTransform.anchoredPosition = new Vector2(tx, -30);   // two lines: what it does + how to make more
        focusNow = e.focus != null ? e.focus() : Vector2.zero;
        PlaceCard();
        Sfx.Play("pop", 0.7f, 1.15f);
    }

    // the card sits on the other half of the screen from the thing it points at, anchored to that screen edge.
    // Re-checked every frame: on the level's first frame the canvas/focus may not be laid out yet.
    void PlaceCard()
    {
        float half = ((RectTransform)root.parent).rect.height * 0.5f;
        bool below = focusNow.y > -half * 0.1f;
        cardRt.anchorMin = cardRt.anchorMax = new Vector2(0.5f, below ? 0f : 1f);
        cardRt.anchoredPosition = new Vector2(0, below ? 520f : -470f);
    }

    void Next()
    {
        if (cur == null || t < 0.35f || closing >= 0) return;   // ignore the tap that opened it
        closing = 0f; Sfx.Play("click");
    }

    public void Tick(float dt)
    {
        if (!Visible || cur == null) return;
        t += dt;
        if (cur.focus != null) focusNow = Vector2.Lerp(focusNow, cur.focus(), 1f - Mathf.Exp(-dt * 12f));   // follows a sliding pad
        PlaceCard();
        float open = Mathf.Clamp01(t / 0.35f), o = 1f - (1f - open) * (1f - open);
        float r = cur.radius * Mathf.Lerp(4f, 1f, o) * (1f + 0.03f * Mathf.Sin(t * 3f));
        spotRt.anchoredPosition = focusNow; spotRt.sizeDelta = Vector2.one * (r / HOLE * 2f);
        spot.color = new Color(1, 1, 1, o);
        ringRt.anchoredPosition = focusNow; float rp = (t * 0.9f) % 1f;
        ringRt.sizeDelta = Vector2.one * r * 2f * (1f + rp * 0.35f); ring.color = new Color(1f, 0.9f, 0.4f, 0.9f * (1f - rp) * o);
        if (hand.gameObject.activeSelf)
        {   // hand taps on the item from below-right
            float tap = Mathf.Abs(Mathf.Sin(t * 3.2f));
            handRt.anchoredPosition = focusNow + new Vector2(r * 0.28f, -r * 0.3f) + new Vector2(20f, -20f) * tap;
            hand.color = new Color(1, 1, 1, Mathf.Clamp01((t - 0.3f) / 0.2f));
        }
        float ci = Mathf.Clamp01((t - 0.15f) / 0.35f);
        cardRt.localScale = Vector3.one * (0.6f + 0.4f * WinScreen.BackOut(ci)); cardCg.alpha = Mathf.Clamp01(ci * 2f);
        badgeRt.localRotation = Quaternion.Euler(0, 0, 8f + 4f * Mathf.Sin(t * 5f));
        badgeRt.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(t * 6f));
        if (icon.gameObject.activeSelf) icon.rectTransform.anchoredPosition = new Vector2(150, 10 + 8f * Mathf.Sin(t * 2.6f));
        if (t > 0.8f) ok.transform.localScale = Vector3.one * (1f + 0.04f * Mathf.Sin((t - 0.8f) * 4.2f));
        cg.alpha = 1f;
        if (closing >= 0)
        {
            closing += dt; float k = Mathf.Clamp01(closing / 0.18f);
            cg.alpha = 1f - k;
            if (k >= 1f)
            {
                if (queue.Count > 0) { cg.alpha = 1f; Open(queue.Dequeue()); }
                else { cur = null; root.gameObject.SetActive(false); onDone?.Invoke(); }
            }
        }
    }

    // dark sheet with a soft round hole in the middle
    static Texture2D SpotTex()
    {
        if (spotTex != null) return spotTex;
        const int S = 512; spotTex = new Texture2D(S, S, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp };
        var px = new Color[S * S];
        for (int y = 0; y < S; y++)
            for (int x = 0; x < S; x++)
            {
                float dx = (x + 0.5f) / S * 2 - 1, dy = (y + 0.5f) / S * 2 - 1, r = Mathf.Sqrt(dx * dx + dy * dy) / HOLE;
                float a = Mathf.SmoothStep(0f, 1f, Mathf.Clamp01((r - 0.92f) / 0.35f));
                px[y * S + x] = new Color(0f, 0.01f, 0.05f, 0.8f * a);
            }
        spotTex.SetPixels(px); spotTex.Apply();
        return spotTex;
    }
}
