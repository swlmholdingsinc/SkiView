#if SKIVIEW_GAMEPAD_A11Y
using System.Collections.Generic;
using UnityEngine;
using SkiView.A11y;

namespace SkiView
{
    /// <summary>W3-09 runtime. Self-boots after scene load when the flag is on. LateUpdate (31600, after SkiAudio.LateUpdate at 0):
    /// menu pad tick, then scales each SkiAudio source by its sub-mix channel gain. SkiA11yAudioRestore puts the raw volumes back at
    /// Update -32000, so SkiAudio's MoveTowards / ducking always read its own values (no compounding, no drift). Channel gain 1 = untouched.</summary>
    [DefaultExecutionOrder(31600)]
    public sealed class SkiA11yDriver : MonoBehaviour
    {
        const int Max = 128;
        internal static readonly AudioSource[] Src = new AudioSource[Max];
        internal static readonly float[] Raw = new float[Max], Out = new float[Max];
        internal static int Count;
        readonly List<AudioSource> scan = new List<AudioSource>(Max);
        readonly Dictionary<int, sbyte> clipCh = new Dictionary<int, sbyte>(256);
        int nextScan;

        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (!SkiViewGame.A11yOn) return;
            var go = new GameObject("SkiA11y"); DontDestroyOnLoad(go);
            go.AddComponent<SkiA11yAudioRestore>(); go.AddComponent<SkiA11yDriver>();
            Debug.Log("[SkiView] a11y bound: deadzone=" + A11yMath.StickDeadzone + " sliders=" + A11ySettings.Channels + " maxSources=" + Max);
        }

        void LateUpdate()
        {
            var ui = SkiView.UI.SkiViewUI.Instance; if (ui != null) { ui.A11yTick(); if (ui.game != null) ui.game.A11yBuoyTick(); }
            Count = 0;
            var au = SkiAudio.Instance; if (au == null) return;
            var gain = SkiViewGame.A11yCfg.Gain;
            if (gain[0] == 1f && gain[1] == 1f && gain[2] == 1f && gain[3] == 1f) return;
            if (Time.frameCount >= nextScan) { nextScan = Time.frameCount + 120; au.GetComponentsInChildren(true, scan); }
            int n = scan.Count < Max ? scan.Count : Max;
            for (int i = 0; i < n; i++)
            {
                var s = scan[i]; if (s == null) continue;
                var clip = s.clip; if (clip == null) continue;
                int id = clip.GetInstanceID();
                if (!clipCh.TryGetValue(id, out var ch)) { ch = (sbyte)A11yAudioMap.Channel(clip.name); clipCh[id] = ch; }   // name read once per clip
                if (ch < 0 || gain[ch] == 1f) continue;
                float raw = s.volume, o = A11yAudioMap.Scaled(raw, ch, gain);
                s.volume = o; Src[Count] = s; Raw[Count] = raw; Out[Count] = s.volume; Count++;
            }
        }

        void OnDisable() { SkiA11yAudioRestore.RestoreAll(); }
    }
}
#endif
