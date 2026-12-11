using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// COLIN-OCC210 (PATCH-PLAN patch 1 / SPRAY-LOOK-OCCLUSION-SPEC: the turn wall must not hide the skier from the chase cameras).
    /// View corridor for the slalom turn wall: particles of the wall core / edge that sit between the active player camera
    /// (high chase or close chase) and the skier's body, head, arms and handle fade out (to aMin, 0 = clear). Everything outside
    /// the corridor keeps its authored look, so the wall still reads as a dense curtain from the side / boat (wall-core-206).
    /// Pure C#, stock ParticleSystem API: only the per-particle startColor alpha is rewritten each frame, from the system's
    /// current main.startColor alpha (the authored / sun-look value), so the fade is absolute and never accumulates.
    /// No materials are touched. No per-frame allocations (the particle buffer grows only when the cap grows).
    /// The geometry: one capsule per body anchor, running from the camera to the anchor, radius tapering from the camera end
    /// (rInCam / rOutCam) to the skier end (rInSkier / rOutSkier), smoothstep between rIn and rOut. Particles past the anchor
    /// (t >= 1, behind the skier: hidden by the body's depth anyway) or right at the lens (t <= tNear) are left alone.
    /// </summary>
    public static class SprayOcclusion125
    {
        public const int MaxAnchors = 8;
        /// <summary>Corridor radii (m), camera end -> skier end. Booster probe sweep (OCCLUSION-PATCH1.md): 0.30 / 0.65 at the skier meets the
        /// targets as well as 0.55 / 1.05 does, and keeps more of the wall visible from the chase cameras.</summary>
        public const float RInSkier = 0.30f, ROutSkier = 0.65f, RInCam = 0.25f, ROutCam = 0.60f, TNear = 0.03f;
        /// <summary>Corridor floor (fraction of the authored alpha). 0 = clear: the wall stacks 15-25 particles deep over the skier from the
        /// chase cameras (Booster probe overdraw), so any per-particle veil adds back up (0.08 per particle gave 0.3-0.6 over the body).
        /// The smoothstep band between rIn and rOut keeps the hole's edge soft.</summary>
        public const float AMinCore = 0f, AMinEdge = 0f;

        /// <summary>Body anchors along feet -> head (ankle, knee, hip, chest, shoulder, head) plus the handle and the mid-arm point.
        /// Writes up to MaxAnchors entries into <paramref name="a"/>; returns the count.</summary>
        public static int BodyAnchors(Vector3 feet, Vector3 head, Vector3 handle, Vector3[] a)
        {
            if (a == null || a.Length < 8) return 0;
            Vector3 shoulder = Vector3.Lerp(feet, head, 0.85f);
            a[0] = Vector3.Lerp(feet, head, 0.30f);   // knee
            a[1] = Vector3.Lerp(feet, head, 0.55f);   // hip
            a[2] = Vector3.Lerp(feet, head, 0.78f);   // chest
            a[3] = shoulder;
            a[4] = head;
            a[5] = handle;
            a[6] = Vector3.Lerp(shoulder, handle, 0.5f);   // arms (the reach)
            a[7] = Vector3.Lerp(feet, head, 0.07f);        // ankle / boots (the wall is born at the ski, in front of the shins)
            return 8;
        }

        /// <summary>Alpha multiplier for a world-space point: 1 outside every corridor capsule, aMin at the core of one.</summary>
        public static float Fade(Vector3 p, Vector3 cam, Vector3[] anchors, int n, float aMin)
        {
            float f = 1f;
            Vector3 ap = p - cam;
            for (int k = 0; k < n; k++)
            {
                Vector3 ab = anchors[k] - cam;
                float l2 = ab.x * ab.x + ab.y * ab.y + ab.z * ab.z;
                if (l2 < 1e-4f) continue;
                float t = (ap.x * ab.x + ap.y * ab.y + ap.z * ab.z) / l2;
                if (t <= TNear || t >= 1f) continue;
                float dx = ap.x - ab.x * t, dy = ap.y - ab.y * t, dz = ap.z - ab.z * t;
                float d = Mathf.Sqrt(dx * dx + dy * dy + dz * dz);
                float rIn = RInCam + (RInSkier - RInCam) * t, rOut = ROutCam + (ROutSkier - ROutCam) * t;
                if (d >= rOut) continue;
                float s = d <= rIn ? 0f : (d - rIn) / (rOut - rIn);
                s = s * s * (3f - 2f * s);
                if (s < f) { f = s; if (f <= 0f) break; }
            }
            return aMin + (1f - aMin) * f;
        }

        /// <summary>Rewrites every live particle's startColor alpha: authored alpha x Fade when <paramref name="on"/>, the authored
        /// alpha otherwise (restores a previous fade). World-space systems only (SkiSpray.MakeSystem). Returns the number of
        /// particles below the authored alpha this call; -1 when nothing was done.</summary>
        public static int Apply(ParticleSystem ps, ref ParticleSystem.Particle[] buf, bool on, Vector3 cam, Vector3[] anchors, int n, float aMin)
        {
            if (ps == null) return -1;
            int alive = ps.particleCount;
            if (alive <= 0) return -1;
            var main = ps.main;
            if (main.simulationSpace != ParticleSystemSimulationSpace.World) return -1;
            int cap = Mathf.Max(main.maxParticles, alive);
            if (buf == null || buf.Length < cap) buf = new ParticleSystem.Particle[cap];   // grows only when the cap grows (quality preset change)
            int got = ps.GetParticles(buf, alive);
            byte baseA = (byte)Mathf.Clamp(Mathf.RoundToInt(main.startColor.color.a * 255f), 0, 255);
            int faded = 0;
            for (int i = 0; i < got; i++)
            {
                byte a = baseA;
                if (on && n > 0)
                {
                    float f = Fade(buf[i].position, cam, anchors, n, aMin);
                    if (f < 0.999f) { a = (byte)Mathf.RoundToInt(baseA * f); faded++; }
                }
                Color32 c = buf[i].startColor;
                if (c.a != a) { c.a = a; buf[i].startColor = c; }
            }
            ps.SetParticles(buf, got);
            return faded;
        }
    }
}
