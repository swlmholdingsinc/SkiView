// SkiFeelV2Core: wake / jump feel and haptics engine (Sol, Wave 3 Deliverable #2, Dec 11 2026). Pure C#, no UnityEngine.
// Compiled only with SKIVIEW_FEEL_V2. Reads SkiViewEvents through a private cursor (TryRead / Head only: read-only).
// Data (all hot, touched every frame): 5 camera channels (x, v floats), <= 16 haptic pulses, <= 8 delayed camera kicks,
// <= 4 mobile requests, 5 cooldown stamps. Fixed arrays allocated once in the constructor; Step / Drain allocate nothing.
// Units: position m (camera-local, +Y up, +Z forward), angles deg (roll +ccw, pitch +nose up), fov deg, motors 0..1, time s (unscaled).
// Camera channels: critically damped 2nd-order spring x'' = -w^2 x - 2 w x', stepped with the exact closed form (stable for any dt).
// A velocity kick v0 from rest peaks at v0 / (w e) after 1 / w, so Kick(peak) injects peak * w * e.
// Invariants: |output| <= Max per channel; ReducedMotion or CameraIntensity 0 => every camera output is exactly 0;
// Silence() => outputs and motors exactly 0 on the next Step; no NaN / Inf ever leaves Step.
#if SKIVIEW_FEEL_V2
using System;

namespace SkiView.FeelV2
{
    public enum FeelKind : byte { StartPull = 0, WakeCross = 1, Takeoff = 2, Landing = 3, Fall = 4 }

    public struct FeelTuning
    {
        public float SpringHz, MaxPos, MaxAngle, MaxFov;
        public float WakeGapHeavy, WakeGapLight, CdWake, CdTakeoff, CdLanding, CdFall, ReleaseAfterFall, MobileGap;
        public float PlaneAt, RmHaptic;
        public static FeelTuning Default => new FeelTuning
        {
            SpringHz = 2.2f, MaxPos = 0.06f, MaxAngle = 1.5f, MaxFov = 2.5f,
            WakeGapHeavy = 0.118f, WakeGapLight = 0.155f,   // twin-wake double crest, same cadence as SkiHaptics / Miles's 6d2n clips
            CdWake = 0.28f, CdTakeoff = 0.5f, CdLanding = 0.35f, CdFall = 1.0f, ReleaseAfterFall = 1.5f, MobileGap = 0.12f,
            PlaneAt = 0.55f, RmHaptic = 0.6f
        };
    }

    public struct FeelOut { public float PosY, PosZ, Roll, Pitch, Fov, MotorLow, MotorHigh; }

    /// <summary>Camera pose as plain floats (position, rotation quaternion, fov) so apply / restore is testable without Unity.</summary>
    public struct FeelPose { public float Px, Py, Pz, Qx, Qy, Qz, Qw, Fov; }

    struct Pulse { public float Start, Hold, Tau, Low, High; }
    struct Kick { public float Due, Peak; public byte Ch; }

    public sealed class FeelCore
    {
        public const int Channels = 5, PulseCap = 16, KickCap = 8, MobileCap = 4;
        public const int PosY = 0, PosZ = 1, Roll = 2, Pitch = 3, Fov = 4;
        const float E = 2.718281828f;

        public FeelTuning Tune;
        public bool Master = true, ReducedMotion;
        public float CameraIntensity = 1f, HapticsIntensity = 1f;
        /// <summary>Bit per FeelKind that this engine sends to the mobile bridge. SkiAudio already fires SkiHaptics for wake, ramp and landing,
        /// so only StartPull and Fall go to phones (no double fire). The gamepad has no other source and gets all 5.</summary>
        public int MobileOwned = (1 << (int)FeelKind.StartPull) | (1 << (int)FeelKind.Fall);

        readonly float[] x = new float[Channels], v = new float[Channels];
        readonly Pulse[] pulses = new Pulse[PulseCap]; int pulseN;
        readonly Kick[] kicks = new Kick[KickCap]; int kickN;
        readonly float[] nextAllowed = new float[5];
        readonly byte[] mobKind = new byte[MobileCap]; readonly float[] mobAmp = new float[MobileCap]; int mobN; float mobNext;
        float now, dwsPrev = -1f, takeoffT = float.NaN, lastFallT = float.NegativeInfinity, sustainLow;
        bool planeDone = true;
        int cursor;

        public int Dropped, EventsDropped;
        public readonly int[] Fired = new int[5];
        public float Now => now;
        public int PulseCount => pulseN;
        public int KickCount => kickN;
        public int MobileCount => mobN;
        public FeelKind MobileKind(int i) => (FeelKind)mobKind[i];
        public float MobileAmp(int i) => mobAmp[i];
        public void ClearMobile() { mobN = 0; }
        public float SpringX(int ch) => x[ch];
        public float SpringV(int ch) => v[ch];
        // read-only views of the pools (tests and the Dev log)
        public int KickCh(int i) => kicks[i].Ch;
        public float KickPeak(int i) => kicks[i].Peak;
        public float KickDue(int i) => kicks[i].Due;
        public float PulseStart(int i) => pulses[i].Start;
        public float PulseHold(int i) => pulses[i].Hold;
        public float PulseTau(int i) => pulses[i].Tau;
        public float PulseLow(int i) => pulses[i].Low;
        public float PulseHigh(int i) => pulses[i].High;

        public FeelCore() { Tune = FeelTuning.Default; cursor = SkiViewEvents.Head; }

        public static float Clamp01(float a) => !(a > 0f) ? 0f : (a > 1f ? 1f : a);
        public static float Clamp(float a, float m) => float.IsNaN(a) ? 0f : (a > m ? m : (a < -m ? -m : a));
        public static float InvLerp(float a, float b, float t) => Clamp01((t - a) / (b - a));
        static float Smooth(float t) { t = Clamp01(t); return t * t * (3f - 2f * t); }
        static float Fin(float a) => a - a == 0f ? a : 0f;   // NaN / Inf -> 0

        public float CameraGain => Master && !ReducedMotion ? Clamp01(CameraIntensity) : 0f;
        public float HapticGain => Master ? Clamp01(HapticsIntensity) * (ReducedMotion ? Clamp01(Tune.RmHaptic) : 1f) : 0f;

        bool Cool(FeelKind k, float cd)
        {
            int i = (int)k;
            if (!Master || now < nextAllowed[i]) return false;
            nextAllowed[i] = now + cd;
            Fired[i]++;
            return true;
        }

        float Max(int ch) => ch == Fov ? Tune.MaxFov : (ch >= Roll ? Tune.MaxAngle : Tune.MaxPos);

        void KickNow(int ch, float peak)
        {
            float w = 6.2831853f * Tune.SpringHz;
            v[ch] = Clamp(v[ch] + peak * w * E, 2f * Max(ch) * w * E);
        }

        void KickLater(int ch, float peak, float delay)
        {
            if (kickN == KickCap) { Dropped++; return; }
            kicks[kickN].Ch = (byte)ch; kicks[kickN].Peak = peak; kicks[kickN].Due = now + delay; kickN++;
        }

        void AddPulse(float delay, float hold, float tau, float low, float high)
        {
            if (pulseN == PulseCap) { Dropped++; return; }
            ref Pulse p = ref pulses[pulseN++];
            p.Start = now + delay; p.Hold = hold; p.Tau = tau; p.Low = Clamp01(low); p.High = Clamp01(high);
        }

        void Mobile(FeelKind k, float amp)
        {
            float a = amp * HapticGain;
            if (((MobileOwned >> (int)k) & 1) == 0 || !(a > 0f) || now < mobNext || mobN == MobileCap) return;
            mobKind[mobN] = (byte)k; mobAmp[mobN] = Clamp01(a); mobN++;
            mobNext = now + Tune.MobileGap;
        }

        /// <summary>Wake crossing. omega01 = SkierSim crossOmega01 (event Value), speed m/s, edge01 = SprayEdge, depth = SkierDepth, side = event Side.
        /// Intensity and heavy split mirror SkiAudio (6d2n), so feel and the thump clip agree.</summary>
        public bool OnWake(float omega01, float speedMs, float edge01, float depth, int side)
        {
            if (!(depth < 0.4f)) return false;
            float smph = Fin(speedMs) * 2.237f;
            float k = Clamp01(0.45f * Clamp01(omega01) + 0.35f * InvLerp(18f, 46f, smph) + 0.20f * Clamp01(edge01));
            if (k < 0.12f || !Cool(FeelKind.WakeCross, Tune.CdWake)) return false;
            bool heavy = smph >= 25f || k >= 0.55f;
            float gap = heavy ? Tune.WakeGapHeavy : Tune.WakeGapLight, s = side > 0 ? 1f : (side < 0 ? -1f : 0f);
            KickNow(PosY, 0.010f + 0.014f * k); KickNow(Roll, s * (0.25f + 0.55f * k));
            KickLater(PosY, 0.65f * (0.010f + 0.014f * k), gap); KickLater(Roll, -0.5f * s * (0.25f + 0.55f * k), gap);
            AddPulse(0f, 0.03f, 0.035f, 0.30f + 0.45f * k, 0.45f + 0.45f * k);
            AddPulse(gap, 0.025f, 0.03f, 0.7f * (0.30f + 0.45f * k), 0.7f * (0.45f + 0.45f * k));
            Mobile(FeelKind.WakeCross, k);
            return true;
        }

        /// <summary>Jump ramp takeoff (skis leave the lip). vy = vertical launch speed m/s (Takeoff event Value).</summary>
        public bool OnTakeoff(float vy)
        {
            takeoffT = now;
            if (!Cool(FeelKind.Takeoff, Tune.CdTakeoff)) return false;
            float k = InvLerp(1.5f, 6f, Fin(vy));
            KickNow(PosY, 0.02f + 0.02f * k); KickNow(Pitch, 0.5f + 0.7f * k); KickNow(Fov, 1.0f + 1.2f * k);
            AddPulse(0f, 0.04f, 0.05f, 0.2f, 0.55f + 0.4f * k);
            Mobile(FeelKind.Takeoff, k);
            return true;
        }

        /// <summary>Mid-air reset (Abort): forget the open takeoff so the next landing does not count a stale airtime.</summary>
        public void OnAbort() { takeoffT = float.NaN; }

        /// <summary>Landing scale 0..1 from impact speed (m/s, down +) and airtime (s), with a tanh knee so big jumps saturate smoothly.</summary>
        public static float LandScale(float vz, float air)
        {
            float k = Clamp01(0.75f * InvLerp(2.5f, 11f, Fin(vz)) + 0.25f * InvLerp(0.4f, 2.2f, Fin(air)));
            return (float)(Math.Tanh(1.6 * k) / Math.Tanh(1.6));
        }

        /// <summary>Jump touchdown. vz = impact speed m/s, down + (Land event Value). Airtime = now - the last takeoff.</summary>
        public bool OnLand(float vz)
        {
            float air = float.IsNaN(takeoffT) ? 0f : now - takeoffT;
            takeoffT = float.NaN;
            if (!Cool(FeelKind.Landing, Tune.CdLanding)) return false;
            float k = LandScale(vz, air);
            KickNow(PosY, -(0.015f + 0.045f * k)); KickNow(Pitch, -(0.3f + 1.1f * k)); KickNow(Fov, -(0.4f + 0.8f * k));
            AddPulse(0f, 0.05f + 0.06f * k, 0.09f + 0.10f * k, 0.4f + 0.6f * k, 0.15f + 0.35f * k);
            Mobile(FeelKind.Landing, k);
            return true;
        }

        /// <summary>Fall (release false) or handle release (true, 0.45 strength, skipped within ReleaseAfterFall of a fall: one hit per crash).</summary>
        public bool OnFall(bool release, int side)
        {
            if (release && now - lastFallT < Tune.ReleaseAfterFall) return false;
            if (!Cool(FeelKind.Fall, Tune.CdFall)) return false;
            if (!release) lastFallT = now;
            float a = release ? 0.45f : 1f, s = side > 0 ? 1f : (side < 0 ? -1f : 0f);
            KickNow(PosY, -0.03f * a); KickNow(Roll, s * 1.0f * a); KickNow(Pitch, -0.6f * a);
            AddPulse(0f, 0.03f, 0.06f, 0.6f * a, 0.9f * a);
            Mobile(FeelKind.Fall, a);
            return true;
        }

        /// <summary>Deep-water start, called every Step: p = DeepStart progress 0..1, &lt; 0 when not in DeepStart.
        /// Sustained low rumble ramps up to the plane point and fades out by the end; one pull-back kick when the skier rises onto plane.</summary>
        void DeepStart(float p)
        {
            if (!(p >= 0f)) { dwsPrev = -1f; sustainLow = 0f; return; }
            if (p > 1f) p = 1f;
            if (dwsPrev < 0f || p < dwsPrev - 0.25f) planeDone = p >= Tune.PlaneAt;   // a new start (or a restart); already past plane = no kick
            dwsPrev = p;
            sustainLow = p < Tune.PlaneAt ? 0.15f + 0.40f * Smooth(p / Tune.PlaneAt) : 0.55f * (1f - Smooth((p - Tune.PlaneAt) / (1f - Tune.PlaneAt)));
            if (planeDone || p < Tune.PlaneAt || !Cool(FeelKind.StartPull, 0f)) return;
            planeDone = true;
            KickNow(PosZ, -0.035f); KickNow(Fov, 1.4f); KickNow(Pitch, 0.4f);
            AddPulse(0f, 0.06f, 0.12f, 0.7f, 0.3f);
            Mobile(FeelKind.StartPull, 0.7f);
        }

        /// <summary>Drain new SkiViewEvents (read-only cursor). A Head that went backwards (SkiViewEvents.Reset = restart) resyncs and silences.
        /// speed / edge / depth are the current SkiViewGame values. Returns the number of events read.</summary>
        public int Drain(float speedMs, float edge01, float depth)
        {
            if (SkiViewEvents.Head < cursor) { Silence(); cursor = SkiViewEvents.Head; }
            int n = 0;
            while (SkiViewEvents.TryRead(ref cursor, out SkiViewEvent e, ref EventsDropped))
            {
                n++;
                if (e.Kind == SkiViewEventKind.WakePop && e.Src == SkiViewEventSrc.Sim) OnWake(e.Value, speedMs, edge01, depth, e.Side);
                else if (e.Kind == SkiViewEventKind.Takeoff && e.Src == SkiViewEventSrc.Jump) OnTakeoff(e.Value);
                else if (e.Kind == SkiViewEventKind.Land && e.Src == SkiViewEventSrc.Jump) OnLand(e.Value);
                else if (e.Kind == SkiViewEventKind.Abort && e.Src == SkiViewEventSrc.Jump) OnAbort();
                else if (e.Kind == SkiViewEventKind.Fall) OnFall(false, e.Side);
                else if (e.Kind == SkiViewEventKind.HandleRelease) OnFall(true, 0);
            }
            return n;
        }

        /// <summary>Skip everything emitted so far (pause / menu / replay: those events are never felt late).</summary>
        public void SkipToHead() { cursor = SkiViewEvents.Head; }

        /// <summary>Menu, pause, replay, restart, disable: camera punch and motors are exactly 0 from now on. Cooldowns are kept (anti-spam).</summary>
        public void Silence()
        {
            for (int c = 0; c < Channels; c++) { x[c] = 0f; v[c] = 0f; }
            pulseN = 0; kickN = 0; mobN = 0; sustainLow = 0f; takeoffT = float.NaN; dwsPrev = -1f;
        }

        /// <summary>One frame: advance by dt (unscaled s, NaN / negative = 0, capped 0.1), p = DeepStart progress. Single top-to-bottom update.</summary>
        public FeelOut Step(float dt, float p)
        {
            if (!(dt > 0f)) dt = 0f; else if (dt > 0.1f) dt = 0.1f;
            now += dt;
            DeepStart(Master ? p : -1f);
            for (int i = 0; i < kickN; i++)
            {
                if (now < kicks[i].Due) continue;
                KickNow(kicks[i].Ch, kicks[i].Peak);
                kicks[i--] = kicks[--kickN];
            }
            float w = 6.2831853f * Tune.SpringHz, ex = (float)Math.Exp(-w * dt);
            for (int c = 0; c < Channels; c++)
            {
                float x0 = x[c], v0 = v[c], tmp = (v0 + w * x0) * dt;
                float xn = (x0 + tmp) * ex, vn = (v0 - w * tmp) * ex;
                if (Math.Abs(xn) < 1e-6f && Math.Abs(vn) < 1e-5f) { xn = 0f; vn = 0f; }   // exact rest
                x[c] = Clamp(xn, 2f * Max(c)); v[c] = Fin(vn);   // state bounded at 2x the output limit under spam
            }
            float low = sustainLow, high = 0.25f * sustainLow;
            for (int i = 0; i < pulseN; i++)
            {
                float t = now - pulses[i].Start;
                if (t < 0f) continue;
                float env = t < pulses[i].Hold ? 1f : (float)Math.Exp(-(t - pulses[i].Hold) / pulses[i].Tau);
                if (env < 0.01f) { pulses[i--] = pulses[--pulseN]; continue; }
                low = Math.Max(low, env * pulses[i].Low); high = Math.Max(high, env * pulses[i].High);
            }
            float gc = CameraGain, gh = HapticGain;
            FeelOut o;
            o.PosY = Clamp(x[PosY], Tune.MaxPos) * gc; o.PosZ = Clamp(x[PosZ], Tune.MaxPos) * gc;
            o.Roll = Clamp(x[Roll], Tune.MaxAngle) * gc; o.Pitch = Clamp(x[Pitch], Tune.MaxAngle) * gc; o.Fov = Clamp(x[Fov], Tune.MaxFov) * gc;
            o.MotorLow = Clamp01(low) * gh; o.MotorHigh = Clamp01(high) * gh;
            return o;
        }

        // ---------- camera apply / restore (drift-free) ----------
        FeelPose basePose, appliedPose; bool applied;
        public bool Applied => applied;

        /// <summary>cam = the pose Cams.cs left this frame. Writes cam = base + camera-local offset, stores base and the applied pose.
        /// The camera never goes below min(base y, floorY) (floorY = water + 0.3 m, Cams.cs's own limit). Call Restore before the next camera update.</summary>
        public void Apply(ref FeelPose cam, in FeelOut o, float floorY)
        {
            if (applied) Restore(ref cam);
            basePose = cam;
            float qx = cam.Qx, qy = cam.Qy, qz = cam.Qz, qw = cam.Qw;
            // rotate the local offset (0, dy, dz) by the camera rotation: v' = v + 2 q x (q x v + w v)
            float vx = 0f, vy = o.PosY, vz = o.PosZ;
            float tx = 2f * (qy * vz - qz * vy), ty = 2f * (qz * vx - qx * vz), tz = 2f * (qx * vy - qy * vx);
            float ox = vx + qw * tx + (qy * tz - qz * ty), oy = vy + qw * ty + (qz * tx - qx * tz), oz = vz + qw * tz + (qx * ty - qy * tx);
            cam.Px += ox; cam.Pz += oz;
            float ny = cam.Py + oy, floor = Math.Min(basePose.Py, floorY);
            cam.Py = ny < floor ? floor : ny;
            // local rotation: pitch about X (nose up = negative Unity X), then roll about Z
            double hp = -o.Pitch * 0.5 * Math.PI / 180.0, hr = o.Roll * 0.5 * Math.PI / 180.0;
            float px = (float)Math.Sin(hp), pw = (float)Math.Cos(hp), rz = (float)Math.Sin(hr), rw = (float)Math.Cos(hr);
            float lx = px * rw, ly = px * rz, lz = pw * rz, lw = pw * rw;   // (px,0,0,pw) * (0,0,rz,rw)
            cam.Qw = qw * lw - qx * lx - qy * ly - qz * lz;
            cam.Qx = qw * lx + qx * lw + qy * lz - qz * ly;
            cam.Qy = qw * ly - qx * lz + qy * lw + qz * lx;
            cam.Qz = qw * lz + qx * ly - qy * lx + qz * lw;
            float f = cam.Fov + o.Fov; cam.Fov = f < 1f ? 1f : (f > 179f ? 179f : f);
            appliedPose = cam; applied = true;
        }

        /// <summary>Undo Apply. 1 = restored to base, 2 = someone moved the camera since Apply (their pose is kept, offset dropped), 0 = nothing applied.</summary>
        public int Restore(ref FeelPose cam)
        {
            if (!applied) return 0;
            applied = false;
            bool same = Math.Abs(cam.Px - appliedPose.Px) <= 1e-4f && Math.Abs(cam.Py - appliedPose.Py) <= 1e-4f && Math.Abs(cam.Pz - appliedPose.Pz) <= 1e-4f
                     && Math.Abs(cam.Qx * appliedPose.Qx + cam.Qy * appliedPose.Qy + cam.Qz * appliedPose.Qz + cam.Qw * appliedPose.Qw) >= 1f - 1e-6f;
            if (!same) return 2;
            cam.Px = basePose.Px; cam.Py = basePose.Py; cam.Pz = basePose.Pz;
            cam.Qx = basePose.Qx; cam.Qy = basePose.Qy; cam.Qz = basePose.Qz; cam.Qw = basePose.Qw;
            if (Math.Abs(cam.Fov - appliedPose.Fov) <= 1e-4f) cam.Fov = basePose.Fov;
            return 1;
        }
    }
}
#endif
