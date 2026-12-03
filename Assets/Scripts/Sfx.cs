using System;
using System.Collections.Generic;
using UnityEngine;

// Procedurally generated sound effects + a soft music loop (no audio assets needed).
public class Sfx : MonoBehaviour
{
    static Sfx I;
    AudioSource music;
    AudioSource[] voices; int voiceIdx;   // a small pool: each sound keeps its own pitch (one shared source re-pitched everything already playing)
    readonly Dictionary<string, AudioClip> clips = new Dictionary<string, AudioClip>();
    readonly Dictionary<string, float> lastPlayed = new Dictionary<string, float>();
    const int SR = 44100;
    int frame, playedThisFrame;

    public static void Init(GameObject host)
    {
        I = host.AddComponent<Sfx>();
        I.voices = new AudioSource[8];
        for (int i = 0; i < I.voices.Length; i++) { var v = host.AddComponent<AudioSource>(); v.playOnAwake = false; v.spatialBlend = 0; I.voices[i] = v; }
        I.music = host.AddComponent<AudioSource>();
        I.music.loop = true; I.music.volume = 0.16f;
        I.Build();
        I.StartCoroutine(I.MusicAsync());   // ~750k samples: synthesized over many frames so boot doesn't freeze
        ApplySettings();
    }

    public static void ApplySettings()
    {
        if (I == null) return;
        I.music.mute = !SaveData.Music;
    }

    // music tempo follows the tension: a touch faster on FRENZY / last move, eased so it never jumps
    public static void MusicMood(float targetPitch)
    {
        if (I == null || I.music == null) return;
        I.music.pitch = Mathf.MoveTowards(I.music.pitch, targetPitch, Time.unscaledDeltaTime * 0.15f);
    }

    public static void Play(string name, float volume = 1f, float pitch = 1f)
    {
        if (I == null || !SaveData.Sound || !I.clips.TryGetValue(name, out var clip)) return;
        // every PlayOneShot is a new WebAudio node: throttle each sound and cap sounds per frame
        if (Time.frameCount != I.frame) { I.frame = Time.frameCount; I.playedThisFrame = 0; }
        if (I.playedThisFrame >= 4) return;
        I.lastPlayed.TryGetValue(name, out float last);
        bool busy = name == "pop" || name == "crunch" || name == "wood" || name == "splash" || name == "ice" || name == "glass" || name == "thud";
        if (Time.unscaledTime - last < (busy ? 0.045f : 0.03f)) return;
        I.lastPlayed[name] = Time.unscaledTime; I.playedThisFrame++;
        var v = I.voices[I.voiceIdx]; I.voiceIdx = (I.voiceIdx + 1) % I.voices.Length;
        v.pitch = pitch * UnityEngine.Random.Range(0.965f, 1.035f);   // tiny random detune: repeated hits never sound machine-gunned
        v.PlayOneShot(clip, volume);
    }

#if UNITY_WEBGL && !UNITY_EDITOR
    [System.Runtime.InteropServices.DllImport("__Internal")] static extern void DS_Vibrate(int ms);
#endif
    static float lastBuzz = -9f;
    public static void Vibrate() => Buzz(40);
    // short haptic tick (Android browsers support navigator.vibrate; iOS ignores it). Rate-limited so chains don't buzz nonstop.
    public static void Buzz(int ms)
    {
        if (!SaveData.Vibration || Time.unscaledTime - lastBuzz < 0.09f) return;
        lastBuzz = Time.unscaledTime;
#if UNITY_WEBGL && !UNITY_EDITOR
        if (Application.isMobilePlatform) DS_Vibrate(ms);
#elif UNITY_ANDROID && !UNITY_EDITOR
        AndroidBuzz(ms);   // a short tick, not Handheld.Vibrate's long buzz
#elif UNITY_IOS
        if (ms >= 30) Handheld.Vibrate();
#endif
    }

#if UNITY_ANDROID && !UNITY_EDITOR
    static AndroidJavaObject vibrator;
    static bool vibratorTried;
    static void AndroidBuzz(int ms)
    {
        try
        {
            if (!vibratorTried)
            {
                vibratorTried = true;
                using (var up = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var act = up.GetStatic<AndroidJavaObject>("currentActivity"))
                    vibrator = act.Call<AndroidJavaObject>("getSystemService", "vibrator");
            }
            if (vibrator != null) vibrator.Call("vibrate", (long)Mathf.Clamp(ms, 8, 60));
            else Handheld.Vibrate();   // also keeps the VIBRATE permission in the manifest
        }
        catch (System.Exception) { vibrator = null; }
    }
#endif

    // ---------- synthesis ----------
    void Build()
    {
        var rnd = new System.Random(7);
        float Noise() => (float)rnd.NextDouble() * 2f - 1f;

        // Phase-accumulating oscillator so pitch sweeps sound clean (no chirp artifacts).
        Func<float, float> Osc(Func<float, float> freq, Func<float, float> env, int shape = 0)
        {
            float ph = 0;
            return t =>
            {
                ph += 2 * Mathf.PI * freq(t) / SR;
                float w = shape == 0 ? Mathf.Sin(ph) : shape == 1 ? Mathf.Sign(Mathf.Sin(ph)) * 0.6f : (Mathf.Repeat(ph / (2 * Mathf.PI), 1) * 2 - 1) * 0.7f;
                return w * env(t);
            };
        }
        Func<float, float> Filtered(float k, Func<float, float> env) { float lp = 0; return t => { lp = Mathf.Lerp(lp, Noise(), k); return lp * env(t); }; }

        // bubbly pop
        clips["pop"] = Make("pop", 0.1f, Osc(t => Mathf.Lerp(1200, 420, Mathf.Sqrt(t / 0.1f)), t => Mathf.Exp(-t * 38) * Mathf.Min(1, t * 900)));
        // cookie crunch: short band-limited noise grains
        var crunchN = Filtered(0.55f, t => 1);
        clips["crunch"] = Make("crunch", 0.16f, t => crunchN(t) * (Mathf.Exp(-t * 30) + 0.5f * Mathf.Exp(-Mathf.Abs(t - 0.05f) * 120) + 0.35f * Mathf.Exp(-Mathf.Abs(t - 0.09f) * 140)) * 1.6f);
        // wood knock
        var woodO = Osc(t => Mathf.Lerp(340, 220, t / 0.15f), t => Mathf.Exp(-t * 32));
        var woodN = Filtered(0.3f, t => Mathf.Exp(-t * 60));
        clips["wood"] = Make("wood", 0.15f, t => woodO(t) * 0.9f + woodN(t) * 1.2f);
        // rubber-duck squeak: rising then falling nasal tone with vibrato
        var sq = Osc(t => 900 + 700 * Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.22f)) + 40 * Mathf.Sin(t * 120), t => Mathf.Min(1, t * 60) * Mathf.Exp(-t * 7), 2);
        clips["squeak"] = Make("squeak", 0.26f, t => sq(t) * 0.7f);
        // water splash
        var spN = Filtered(0.35f, t => Mathf.Min(1, t * 200) * Mathf.Exp(-t * 14));
        var spB = Osc(t => Mathf.Lerp(500, 1400, t / 0.25f), t => Mathf.Exp(-t * 25) * 0.25f);
        clips["splash"] = Make("splash", 0.3f, t => spN(t) * 1.4f + spB(t));
        clips["click"] = Make("click", 0.05f, Osc(t => 1800, t => Mathf.Exp(-t * 110)));
        // metallic "clank" for hitting things that don't break (stone, shelf boards): inharmonic partials, fast decay
        clips["clank"] = Make("clank", 0.22f, t => (Mathf.Sin(2 * Mathf.PI * 1180 * t) + 0.7f * Mathf.Sin(2 * Mathf.PI * 1730 * t) + 0.45f * Mathf.Sin(2 * Mathf.PI * 2650 * t)) * Mathf.Exp(-t * 24) * 0.35f);
        clips["push"] = Make("push", 0.12f, Osc(t => Mathf.Lerp(260, 110, t / 0.12f), t => Mathf.Exp(-t * 30)));
        var whoosh = Filtered(0.12f, t => Mathf.Sin(Mathf.PI * Mathf.Clamp01(t / 0.22f)));
        clips["shoot"] = Make("shoot", 0.22f, t => whoosh(t) * 2.2f);
        // explosion: sub-bass kick for the chest thump + low rumble + soft-clipped noise body + crackle tail
        var boomN = Filtered(0.1f, t => Mathf.Exp(-t * 5f)); var boomS = Osc(t => Mathf.Lerp(80, 34, Mathf.Sqrt(Mathf.Clamp01(t / 0.5f))), t => Mathf.Min(1, t * 400) * Mathf.Exp(-t * 5.5f));
        var boomK = Osc(t => 140 * Mathf.Exp(-t * 18) + 45, t => Mathf.Exp(-t * 14));
        var crk = new System.Random(5);
        clips["boom"] = Make("boom", 0.95f, t =>
        {
            float body = Tanh(boomN(t) * 3.2f) * 0.8f + boomS(t) * 1.0f + boomK(t) * 0.9f;
            float crackle = t > 0.08f && crk.NextDouble() < 0.0016 ? (float)(crk.NextDouble() * 2 - 1) * 0.9f * Mathf.Exp(-t * 3) : 0;
            return Tanh(body * 1.2f) + crackle;
        });
        // glass / china shatter: a dense cluster of bright inharmonic tinkles with random onsets over a crisp noise burst
        var gr = new System.Random(3); var tinkF = new float[14]; var tinkT = new float[14]; var tinkA = new float[14];
        for (int i = 0; i < 14; i++) { tinkF[i] = 2200f + (float)gr.NextDouble() * 4800f; tinkT[i] = (float)(gr.NextDouble() * gr.NextDouble()) * 0.16f; tinkA[i] = 0.25f + (float)gr.NextDouble() * 0.35f; }
        float ghp = 0, gprev = 0;
        clips["glass"] = Make("glass", 0.38f, t =>
        {
            float s = 0;
            for (int i = 0; i < 14; i++) { float lt = t - tinkT[i]; if (lt > 0) s += Mathf.Sin(2 * Mathf.PI * tinkF[i] * lt) * Mathf.Exp(-lt * 26) * tinkA[i]; }
            float nz = Noise(); ghp = 0.6f * (ghp + nz - gprev); gprev = nz;   // high-passed hiss = the "crsh"
            return s * 0.45f + ghp * Mathf.Exp(-t * 28) * 0.9f;
        });
        // rubber pad "boing": a springy pitch wobble that settles
        clips["boing"] = Make("boing", 0.32f, Osc(t => 210 + 140 * Mathf.Exp(-t * 9) * Mathf.Sin(t * 70) + 90 * Mathf.Exp(-t * 14), t => Mathf.Min(1, t * 500) * Mathf.Exp(-t * 9) * 0.9f));
        // body thump under every break: gives each smash weight (low sine drop, very short)
        clips["thud"] = Make("thud", 0.14f, Osc(t => Mathf.Lerp(150, 55, t / 0.14f), t => Mathf.Min(1, t * 600) * Mathf.Exp(-t * 26)));
        // bath-bomb fizz: bubbling hiss with a rising sweep
        var fzN = Filtered(0.7f, t => Mathf.Min(1, t * 30) * Mathf.Exp(-t * 3.2f));
        var fzB = new System.Random(9);
        clips["fizz"] = Make("fizz", 0.75f, t => fzN(t) * 0.7f * (0.6f + 0.4f * Mathf.Sin(t * 90)) + (fzB.NextDouble() < 0.004 ? 0.5f * Mathf.Exp(-t * 3) : 0));
        var crashN = Filtered(0.22f, t => Mathf.Exp(-t * 4.5f)); var crashS = Osc(t => Mathf.Lerp(140, 60, t / 0.6f), t => Mathf.Exp(-t * 8));
        clips["crash"] = Make("crash", 0.7f, t => crashN(t) * 1.8f + crashS(t) * 0.7f);
        clips["zap"] = Make("zap", 0.22f, Osc(t => 700 + 500 * Mathf.Sin(t * 260), t => Mathf.Exp(-t * 12) * 0.5f, 1));
        var lz1 = Osc(t => Mathf.Lerp(400, 2200, t / 0.35f), t => Mathf.Exp(-t * 5) * 0.5f, 2);
        var lz2 = Osc(t => Mathf.Lerp(404, 2210, t / 0.35f), t => Mathf.Exp(-t * 5) * 0.5f, 2);
        clips["laser"] = Make("laser", 0.35f, t => lz1(t) + lz2(t));
        var iceO = Osc(t => 2600, t => Mathf.Exp(-t * 30) * 0.5f); var iceN = Filtered(0.8f, t => Mathf.Exp(-t * 45));
        clips["ice"] = Make("ice", 0.18f, t => iceO(t) + iceN(t) * 0.8f);
        // win fanfare: bright plucked run, then a warm major chord that rings out with a shimmer on top
        clips["win"] = Make("win", 1.6f, t =>
        {
            float run = Arp(t, new[] { 523f, 659f, 784f, 1047f }, 0.1f) * (t < 0.42f ? 1f : Mathf.Exp(-(t - 0.42f) * 10));
            float ct = t - 0.4f; if (ct < 0) return run;
            float env = Mathf.Min(1, ct * 40) * Mathf.Exp(-ct * 2.2f), chord = 0;
            foreach (var f in new[] { 523f, 659f, 784f, 1047f }) chord += (Mathf.Sin(2 * Mathf.PI * f * t) + 0.35f * Mathf.Sin(4 * Mathf.PI * f * t) + 0.12f * Mathf.Sin(6 * Mathf.PI * f * t)) * 0.16f;
            float shimmer = Mathf.Sin(2 * Mathf.PI * 2093f * t) * 0.08f * (0.5f + 0.5f * Mathf.Sin(ct * 40)) * Mathf.Exp(-ct * 3);
            return run + (chord * (1 + 0.08f * Mathf.Sin(ct * 30)) + shimmer) * env;
        });
        clips["lose"] = Make("lose", 0.9f, t => Arp(t, new[] { 392f, 349f, 294f, 262f }, 0.2f));
        clips["coin"] = Make("coin", 0.3f, t => Mathf.Sin(2 * Mathf.PI * (t < 0.07f ? 988 : 1319) * t) * Mathf.Exp(-t * 10) * 0.6f);
        clips["star"] = Make("star", 0.5f, t => (Mathf.Sin(2 * Mathf.PI * 1568 * t) + 0.5f * Mathf.Sin(2 * Mathf.PI * 2349 * t)) * Mathf.Exp(-t * 7) * 0.45f);
        clips["combo"] = Make("combo", 0.35f, t => Arp(t, new[] { 784f, 988f, 1175f }, 0.07f));
        var frz = Osc(t => Mathf.Lerp(200, 1200, t / 0.6f), t => Mathf.Sin(Mathf.PI * t / 0.6f) * 0.4f, 2);
        var frzN = Filtered(0.2f, t => Mathf.Sin(Mathf.PI * t / 0.6f));
        clips["frenzy"] = Make("frenzy", 0.6f, t => frz(t) + frzN(t) * 1.2f);
        // rubber duck "quack": nasal saw with a falling pitch and quick vibrato, low-passed
        var qk = Osc(t => 420 - 160 * (t / 0.2f) + 25 * Mathf.Sin(t * 180), t => Mathf.Min(1, t * 80) * Mathf.Exp(-t * 9), 2);
        float qlp = 0;
        clips["quack"] = Make("quack", 0.22f, t => { qlp = Mathf.Lerp(qlp, qk(t), 0.35f); return qlp * 1.3f; });
    }

    static float Tanh(float x) { float e = Mathf.Exp(2 * Mathf.Clamp(x, -8, 8)); return (e - 1) / (e + 1); }

    static float Arp(float t, float[] notes, float step)
    {
        int i = Mathf.Min(notes.Length - 1, (int)(t / step));
        float lt = t - i * step;
        return Mathf.Sin(2 * Mathf.PI * notes[i] * t) * Mathf.Exp(-lt * 6) * 0.6f;
    }

    static AudioClip Make(string name, float dur, Func<float, float> f)
    {
        int n = Mathf.CeilToInt(dur * SR);
        var data = new float[n];
        for (int i = 0; i < n; i++) data[i] = Mathf.Clamp(f(i / (float)SR), -1f, 1f) * 0.8f;
        var clip = AudioClip.Create(name, n, 1, SR, false);
        clip.SetData(data, 0);
        return clip;
    }

    // Bouncy 8-bar loop (~17 s @ 112 BPM): soft kick, plucked bass, ukulele-like arpeggio, pad, shaker.
    int wantTrack;
    // 0 = the original easy-going loop, 1 = a brighter, bouncier loop (later chapters + hard levels)
    public static void SetTrack(int track)
    {
        if (I == null) return;
        I.wantTrack = track;
        if (I.clips.TryGetValue(track == 1 ? "music2" : "music", out var c) && I.music.clip != c) { I.music.clip = c; I.music.Play(); }
    }

    System.Collections.IEnumerator MusicAsync()
    {
        yield return null;
        float[][] chordsA = {
            new[] { 261.6f, 329.6f, 392f }, new[] { 220f, 261.6f, 329.6f }, new[] { 174.6f, 220f, 261.6f }, new[] { 196f, 246.9f, 293.7f },
            new[] { 261.6f, 329.6f, 392f }, new[] { 164.8f, 196f, 246.9f }, new[] { 174.6f, 220f, 261.6f }, new[] { 196f, 246.9f, 293.7f } };
        yield return BuildLoop("music", chordsA, 112f, new[] { 0, 1, 2, 1, 0, 2, 1, 2 }, 11, false);
        // second loop: G - Em - C - D, I - vi - IV - V, a bit faster, syncopated arpeggio + clap on 2 and 4
        float[][] chordsB = {
            new[] { 196f, 246.9f, 293.7f }, new[] { 164.8f, 196f, 246.9f }, new[] { 261.6f, 329.6f, 392f }, new[] { 293.7f, 370f, 440f },
            new[] { 196f, 246.9f, 293.7f }, new[] { 164.8f, 196f, 246.9f }, new[] { 220f, 261.6f, 329.6f }, new[] { 293.7f, 370f, 440f } };
        yield return BuildLoop("music2", chordsB, 122f, new[] { 0, 2, 1, 2, 0, 1, 2, 1 }, 23, true);
    }

    System.Collections.IEnumerator BuildLoop(string name, float[][] chords, float bpm, int[] pat, int seed, bool clap)
    {
        float beat = 60f / bpm, bar = beat * 4, eighth = beat / 2;
        int n = (int)(bar * 8 * SR);
        var data = new float[n];
        var rnd = new System.Random(seed); float hp = 0, prevN = 0;
        for (int i = 0; i < n; i++)
        {
            if (i > 0 && (i & 32767) == 0) yield return null;
            float t = i / (float)SR; int b = (int)(t / bar) % 8; float lt = t - (int)(t / bar) * bar;
            var ch = chords[b];
            float s = 0;
            // pad (quiet, slow swell)
            foreach (var f in ch) s += Mathf.Sin(2 * Mathf.PI * f * t) * 0.05f;
            // kick on beats 1 & 3
            float kb = lt % (beat * 2); s += Mathf.Sin(2 * Mathf.PI * (55 + 90 * Mathf.Exp(-kb * 30)) * kb) * Mathf.Exp(-kb * 9) * 0.35f;
            // plucked bass: root on beat 1/3, octave on the "and" of 2/4
            float bt = lt % beat; int bi = (int)(lt / beat);
            float bf = ch[0] / 2 * (bi % 2 == 1 && bt > eighth ? 2 : 1); float bt2 = bt > eighth && bi % 2 == 1 ? bt - eighth : bt;
            s += (Mathf.Sin(2 * Mathf.PI * bf * t) + 0.3f * Mathf.Sin(4 * Mathf.PI * bf * t)) * Mathf.Exp(-bt2 * 6) * 0.22f;
            // ukulele arpeggio in 8ths
            int ei = (int)(lt / eighth); float et = lt - ei * eighth;
            float af = ch[pat[ei % 8]] * 2;
            s += (Mathf.Sin(2 * Mathf.PI * af * t) + 0.5f * Mathf.Sin(4 * Mathf.PI * af * t) + 0.25f * Mathf.Sin(6 * Mathf.PI * af * t)) * Mathf.Exp(-et * 14) * 0.11f;
            // shaker on off-beats (high-passed noise)
            float nz = (float)rnd.NextDouble() * 2 - 1; hp = 0.85f * (hp + nz - prevN); prevN = nz;
            float st = lt % eighth; bool off = ((int)(lt / eighth)) % 2 == 1;
            s += hp * Mathf.Exp(-st * 60) * (off ? 0.07f : 0.03f);
            if (clap) { float ct = (lt + beat) % (beat * 2); s += hp * Mathf.Exp(-ct * 28) * 0.16f; }   // soft clap on beats 2 and 4
            data[i] = Mathf.Clamp(s, -1, 1) * 0.8f;
        }
        var clip = AudioClip.Create(name, n, 1, SR, false);
        clip.SetData(data, 0);
        clips[name] = clip;
        if ((name == "music2") == (wantTrack == 1) || music.clip == null) { music.clip = clip; music.Play(); }
    }
}
