using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Wave 3 (Miles AUDIOMIXER-SNAPSHOT-SPEC.md §2-§3): script-fader parity for the mixer snapshot matrix.
    /// SkiAudio uses script faders on purpose (Unity Web supports mixers only partly), so this is the runtime authority on every
    /// platform. Values are offsets in dB relative to the Normal snapshot, added on top of SkiAudio's group bases
    /// (Boat -3, Skier 0, Ambient -6, PA_Crowd -2, UI -4, Music -2). Each group moves linearly in dB and reaches the target
    /// in exactly the transition time of the edge being taken (in-time entering a non-Normal snapshot, the previous
    /// snapshot's out-time when returning to Normal). PA duck (§2 secondary rule) stacks on top: Boat -3.5, Ambient -3.0,
    /// attack 0.10 s, release 0.35 s, held for the callout length. LPF cutoffs are exposed for the AudioMixer asset /
    /// AudioLowPassFilter path; WebGL has no DSP so it gets the volume moves only. Zero allocation.
    /// </summary>
    public sealed class SkiAudioSnapshots
    {
        public enum Snap { Normal = 0, JumpAir = 1, CrashDuck = 2, Results = 3 }
        public const int GROUPS = 6;   // Boat, Skier, Ambient, PA_Crowd, UI, Music
        public const int BOAT = 0, SKIER = 1, AMB = 2, PA = 3, UI = 4, MUSIC = 5;

        // absolute snapshot dB per spec table, rows = Snap, cols = group
        static readonly float[] ABS = {
            -3f,   0f,   -6f,  -2f,  -4f,  -2f,    // Normal
            -9f,  -1.5f, -10f,  1f,  -4f, -18f,    // Jump-Air
            -14f, -2f,  -12f,  -6f,  -4f, -22f,    // Crash-Duck
            -18f, -20f,  -8f,  1.5f, -2f,  -2f };  // Results
        static readonly float[] IN_S = { 0.25f, 0.08f, 0.06f, 0.45f };
        static readonly float[] OUT_S = { 0.25f, 0.05f, 0.85f, 0.35f };
        static readonly float[] LPF_BOAT = { 22000f, 2400f, 550f, 22000f };
        static readonly float[] LPF_AMB = { 22000f, 22000f, 550f, 22000f };

        public const float PA_DUCK_BOAT = -3.5f, PA_DUCK_AMB = -3.0f, PA_ATTACK_S = 0.10f, PA_RELEASE_S = 0.35f;

        readonly float[] cur = new float[GROUPS];
        readonly float[] rate = new float[GROUPS];
        float paDuck01, paHoldUntil = -1f;
        float lpfBoat = 22000f, lpfAmb = 22000f, lpfRate;
        public Snap Current { get; private set; }

        /// <summary>Offset (dB) relative to Normal for a group, including the PA duck.</summary>
        public float Offset(int g)
        {
            float o = cur[g];
            if (g == BOAT) o += PA_DUCK_BOAT * paDuck01; else if (g == AMB) o += PA_DUCK_AMB * paDuck01;
            return o;
        }
        public float BoatLpfHz => lpfBoat;
        public float AmbLpfHz => lpfAmb;
        public float PaDuck01 => paDuck01;

        public static float Target(Snap s, int g) => ABS[(int)s * GROUPS + g] - ABS[g];

        public void Reset() { for (int g = 0; g < GROUPS; g++) { cur[g] = 0f; rate[g] = 0f; } Current = Snap.Normal; paDuck01 = 0f; paHoldUntil = -1f; lpfBoat = lpfAmb = 22000f; }

        /// <summary>Request a snapshot; a no-op when already current. Rates are set so every group lands together.</summary>
        public void TransitionTo(Snap s)
        {
            if (s == Current) return;
            float t = s == Snap.Normal ? OUT_S[(int)Current] : IN_S[(int)s];
            t = Mathf.Max(0.01f, t);
            for (int g = 0; g < GROUPS; g++) rate[g] = Mathf.Abs(Target(s, g) - cur[g]) / t;
            lpfRate = Mathf.Max(Mathf.Abs(LPF_BOAT[(int)s] - lpfBoat), Mathf.Abs(LPF_AMB[(int)s] - lpfAmb)) / t;
            Current = s;
        }

        /// <summary>Hold the PA duck for a callout of the given length (seconds, from the clip).</summary>
        public void PaDuck(float holdS, float now) { paHoldUntil = Mathf.Max(paHoldUntil, now + Mathf.Max(0.1f, holdS)); }

        public void Tick(float dt, float now)
        {
            int s = (int)Current;
            for (int g = 0; g < GROUPS; g++) cur[g] = Mathf.MoveTowards(cur[g], ABS[s * GROUPS + g] - ABS[g], rate[g] * dt);
            lpfBoat = Mathf.MoveTowards(lpfBoat, LPF_BOAT[s], lpfRate * dt);
            lpfAmb = Mathf.MoveTowards(lpfAmb, LPF_AMB[s], lpfRate * dt);
            bool hold = now < paHoldUntil;
            paDuck01 = Mathf.MoveTowards(paDuck01, hold ? 1f : 0f, dt / (hold ? PA_ATTACK_S : PA_RELEASE_S));
        }
    }
}
