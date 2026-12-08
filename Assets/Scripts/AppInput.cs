using UnityEngine;

// Phone conventions: the Android Back key closes whatever is on top (settings, album) or pauses the level,
// and leaving the app mid-level opens the pause menu so the player comes back to a paused game.
public class AppInput : MonoBehaviour
{
    void Update()
    {
        if (!Input.GetKeyDown(KeyCode.Escape)) return;
        if (App.Cheat != null && App.Cheat.IsOpen) { App.Cheat.Close(); return; }
        if (App.LivesPop != null && App.LivesPop.IsOpen) { App.LivesPop.Close(); return; }
        if (App.Settings != null && App.Settings.IsOpen) { Sfx.Play("click"); App.Settings.Close(); return; }
        if (App.Map != null && App.Map.AlbumOpen) { Sfx.Play("click"); App.Map.CloseAlbum(); return; }
        if (App.Game != null && App.Game.Active)
        {
            Sfx.Play("click");
            if (App.Game.InPlay) App.OpenSettings(true);   // pause menu (it has Continue / Replay / Map)
            else App.ShowMap();                            // result card showing: Back = to the map
        }
        // on the map itself Back does nothing: no accidental exits
    }

    // phone browsers: switching tab / app only sends a focus change (no pause event in WebGL)
    void OnApplicationFocus(bool focused)
    {
        if (!focused && App.Mobile) OnApplicationPause(true);
    }

    void OnApplicationPause(bool paused)
    {
        if (paused && App.Game != null && App.Game.Active && App.Game.InPlay && App.Settings != null && !App.Settings.IsOpen)
            App.OpenSettings(true);
    }
}
