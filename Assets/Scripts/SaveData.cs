using UnityEngine;

// Player progress + settings, stored in PlayerPrefs.
public static class SaveData
{
    const string P = "ds_";

    public static int MaxLevel
    {
        get => PlayerPrefs.GetInt(P + "max", 1);
        set { PlayerPrefs.SetInt(P + "max", value); PlayerPrefs.Save(); }
    }

    public static int Coins
    {
        get => PlayerPrefs.GetInt(P + "coins", 150);
        set { PlayerPrefs.SetInt(P + "coins", value); PlayerPrefs.Save(); }
    }


    // pixel-art album
    public static bool HasArt(string id) => PlayerPrefs.GetInt(P + "art_" + id, 0) == 1;
    public static void SetArt(string id) { PlayerPrefs.SetInt(P + "art_" + id, 1); PlayerPrefs.Save(); }
    // album "MỚI" sticker: a picture counts as seen once the album has been opened with it inside.
    // Saves from before this existed: everything already owned counts as seen (no wall of stickers after the update).
    public static bool ArtSeen(string id)
    {
        if (!PlayerPrefs.HasKey(P + "artseen_init")) { foreach (var a in LevelLibrary.ArtIds) if (HasArt(a)) PlayerPrefs.SetInt(P + "artseen_" + a, 1); PlayerPrefs.SetInt(P + "artseen_init", 1); }
        return PlayerPrefs.GetInt(P + "artseen_" + id, 0) == 1;
    }
    public static void SetArtSeen(string id) { PlayerPrefs.SetInt(P + "artseen_" + id, 1); }

    public static int GetStars(int level) => PlayerPrefs.GetInt(P + "star_" + level, 0);

    public static void SetStars(int level, int stars)
    {
        if (stars <= GetStars(level)) return;
        PlayerPrefs.SetInt(P + "star_" + level, stars);
        PlayerPrefs.Save();
    }

    public static int GetBoost(string key) => PlayerPrefs.GetInt(P + "b_" + key, key == "moves" ? 1 : 2);

    public static void SetBoost(string key, int value)
    {
        PlayerPrefs.SetInt(P + "b_" + key, Mathf.Max(0, value));
        PlayerPrefs.Save();
    }

    public static bool Sound { get => PlayerPrefs.GetInt(P + "snd", 1) == 1; set { PlayerPrefs.SetInt(P + "snd", value ? 1 : 0); PlayerPrefs.Save(); } }
    public static bool Music { get => PlayerPrefs.GetInt(P + "mus", 1) == 1; set { PlayerPrefs.SetInt(P + "mus", value ? 1 : 0); PlayerPrefs.Save(); } }
    public static bool Vibration { get => PlayerPrefs.GetInt(P + "vib", 1) == 1; set { PlayerPrefs.SetInt(P + "vib", value ? 1 : 0); PlayerPrefs.Save(); } }

    // daily challenge: day index (local date), the last day it was cleared, and the run of consecutive days
    public static int DayOverride = -1;   // tests: play the daily challenge of another day
    public static int Today => DayOverride >= 0 ? DayOverride : (int)(System.DateTime.Now.Date - new System.DateTime(2026, 1, 1)).TotalDays;
    public static int DailyDone { get => PlayerPrefs.GetInt(P + "daily_done", -9); set { PlayerPrefs.SetInt(P + "daily_done", value); PlayerPrefs.Save(); } }
    public static int DailyRun { get => PlayerPrefs.GetInt(P + "daily_run", 0); set { PlayerPrefs.SetInt(P + "daily_run", value); PlayerPrefs.Save(); } }
    public static bool DailyDoneToday => DailyDone == Today;
    // star chests: one opens every 15 stars (6 in all); this counts the ones already opened
    public static int StarChests { get => PlayerPrefs.GetInt(P + "starchest", 0); set { PlayerPrefs.SetInt(P + "starchest", value); PlayerPrefs.Save(); } }

    // Clears progress (levels, stars, coins, boosters) but keeps settings.
    public static void ResetProgress()
    {
        PlayerPrefs.DeleteKey(P + "max");
        PlayerPrefs.DeleteKey(P + "coins");
        for (int i = 1; i <= LevelLibrary.Count; i++) PlayerPrefs.DeleteKey(P + "star_" + i);
        foreach (var k in new[] { "hammer", "bomb", "moves" }) PlayerPrefs.DeleteKey(P + "b_" + k);
        PlayerPrefs.DeleteKey(P + "piggy");
        PlayerPrefs.DeleteKey(P + "daily_done"); PlayerPrefs.DeleteKey(P + "daily_run"); PlayerPrefs.DeleteKey(P + "starchest"); PlayerPrefs.DeleteKey(P + "daily_intro"); PlayerPrefs.DeleteKey(P + "album_done");
        foreach (var a in LevelLibrary.ArtIds) PlayerPrefs.DeleteKey(P + "art_" + a);
        PlayerPrefs.Save();
    }
}
