// STAGED, NOT APPLIED. r12 LINNET card-ponytail sway: Unity glue (partial SkiViewGame, namespace SkiView). Sol Park, Sat Dec 5 2026.
// ONE call per frame (Mh12PonySwayTick, from UpdateMhHeads12), skier only, zero allocation: 3 transform reads, one SkiPonySwayCore.Step, Shader.SetGlobalVector x4.
// No new component, no new bone, no renderer change, no MaterialPropertyBlock (a MPB would take the hair out of the SRP Batcher); globals are not per-material.
// Material gate: _PonySway = 1 only on a hair CARDS material of an athlete whose manifest says legacy_ponytail125 == false. The cap material keeps 0.
// Weight source: _PonyWeightSrc on the material (0 = head-space distance, 1 = vertex colour A).
// Set AFTER SkiMhLook3.Apply, on the final instance. A Hair-role manifest float wins (including 0 = force the head-space fallback).
// If the manifest has no such float, LINNET and KESTREL default to 1 (Holly r3 / KESTREL bake is in vc.a); every other head defaults to 0.
// Neither live materials.json (LINNET b9f550c3, KESTREL 94e7beb6) has the Hair float yet — only a documentation note — so the code default is what arms the bake today.
// Kill switch: SKIVIEW_PONYSWAY=0 / ?ponysway=0 (dev env + URL/CLI) or SetPonySwaySwitch("0") (release, Diego's CP1 reader); Settings "Reduced motion" also turns it off.
// Never: SkierRig / SkierSim (reads Head transform only, writes nothing to the sim), SetColor, renderer.material.
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        static readonly int ID_PonySway = Shader.PropertyToID("_SkiPonySway"), ID_PonyTie = Shader.PropertyToID("_SkiPonyTie"), ID_PonyAxis = Shader.PropertyToID("_SkiPonyAxis"), ID_PonyGate = Shader.PropertyToID("_SkiPonyGate");
        static int ponySwayExplicit = -1; static bool ponySwayRead, ponySwayHooked;
        static SkiPonySwayCore.Params ponyP = SkiPonySwayCore.Linnet();
        [System.NonSerialized] Transform ponyHead; [System.NonSerialized] SkiPonySwayCore.State ponyS; [System.NonSerialized] bool ponyLive;

        static bool PonySwayOn()
        {
            if (!ponySwayRead)
            {
                ponySwayRead = true;
                if (!ponySwayHooked)
                {
                    string v = System.Environment.GetEnvironmentVariable(SkiPonySwayCore.Env);
                    if (SkiViewArgs.Has(SkiPonySwayCore.Arg)) { string a = SkiViewArgs.Get(SkiPonySwayCore.Arg); v = a.Length == 0 ? "1" : a; }
                    ponySwayExplicit = string.IsNullOrEmpty(v) ? -1 : (SkiMhHeadCore.IsOff(v) ? 0 : 1);
                }
            }
            return ponySwayExplicit != 0 && !ReducedMotion;
        }

        /// <summary>Release hook for Diego's CP1 args reader: raw value of <c>ponysway</c> ("0"/"off"/"false" = off; null/empty = default on). Same precedence as MhHeads12SetChaseOverride.</summary>
        public void SetPonySwaySwitch(string raw)
        {
            ponySwayHooked = true; ponySwayRead = true;
            ponySwayExplicit = string.IsNullOrEmpty(raw) ? -1 : (SkiMhHeadCore.IsOff(raw) ? 0 : 1);
            if (ponySwayExplicit == 0) Mh12PonySwayUnbind();
        }

        /// <summary>Build time only (Mh12BuildMat): arm the sway on the hair CARDS material. Not called for the cap, head, lashes, brows.</summary>
        /// <summary>Manifest Hair float _PonyWeightSrc wins (0 = force head-space distance). Else LINNET and KESTREL default to 1 (vc.a bake). Everyone else 0.</summary>
        static float PonyWeightSrcFor(SkiMhHeadCore.Manifest man)
        {
            if (man != null && man.roles != null)
            {
                for (int i = 0; i < man.roles.Length; i++)
                {
                    var r = man.roles[i];
                    if (r == null || r.floats == null) continue;
                    bool hair = r.role == "Hair";
                    if (!hair && r.materials != null)
                    {
                        for (int j = 0; j < r.materials.Length && !hair; j++)
                            if (r.materials[j] != null && (r.materials[j].EndsWith("_Hair_Cards") || r.materials[j].EndsWith("_Hair_Cap"))) hair = true;
                    }
                    if (!hair) continue;
                    for (int j = 0; j < r.floats.Length; j++)
                        if (r.floats[j] != null && r.floats[j].prop == "_PonyWeightSrc") return r.floats[j].value;
                }
            }
            if (man != null && (man.athlete == "LINNET" || man.athlete == "KESTREL")) return 1f;
            return 0f;
        }

        static void Mh12PonySwayMat(Material m, string slot, SkiMhHeadCore.Manifest man)
        {
            if (m == null || man == null) return;
            // After Look3.Apply: re-assert on the final instance (a template clone copies textures, not floats).
            if (m.HasProperty("_PonyWeightSrc")) m.SetFloat("_PonyWeightSrc", PonyWeightSrcFor(man));
            if (!m.HasProperty("_PonySway")) return;
            bool cards = slot != null && slot.EndsWith("_Hair_Cards");
            m.SetFloat("_PonySway", cards && !man.legacy_ponytail125 && PonySwayOn() ? 1f : 0f);
        }

        /// <summary>Rebuild time (Mh12Show): find the Head bone once. Allocates here only.</summary>
        void Mh12PonySwayBind(int a)
        {
            ponyHead = null; ponyLive = false; SkiPonySwayCore.Reset(ref ponyS);
            if (a < 0 || !PonySwayOn() || mh12Man[a] == null || mh12Man[a].legacy_ponytail125 || rig == null || rig.animator == null) return;
            foreach (var t in rig.animator.transform.GetComponentsInChildren<Transform>(true)) if (t.name == "mixamorig:Head") { ponyHead = t; break; }
            ponyLive = ponyHead != null;
            Debug.Log("[SkiView] ponysway12 " + SkiMhHeadCore.AthleteKey[a] + (ponyLive ? " ON head=" + ponyHead.name : " OFF (no mixamorig:Head)") + " freq=" + ponyP.FreqHz + " zeta=" + ponyP.Zeta + " gain=" + ponyP.Gain + " max=" + ponyP.MaxOffset);
        }

        void Mh12PonySwayUnbind()
        {
            ponyHead = null; ponyLive = false; SkiPonySwayCore.Reset(ref ponyS);
            Shader.SetGlobalVector(ID_PonySway, Vector4.zero);
        }

        /// <summary>PER FRAME, after the skier is posed (UpdateMhHeads12). Zero allocation.</summary>
        void Mh12PonySwayTick()
        {
            if (!ponyLive) return;
            if (ponyHead == null || ReducedMotion || ponySwayExplicit == 0) { Mh12PonySwayUnbind(); return; }
            Transform h = ponyHead; var P = ponyP;
            Quaternion q = h.rotation; Vector3 rx = q * Vector3.right, ry = q * Vector3.up, rz = q * Vector3.forward;
            Vector3 pv = h.TransformPoint(new Vector3(P.TieX, P.TieY, P.TieZ));
            float ox, oy, oz;
            SkiPonySwayCore.Step(ref ponyS, P, Time.deltaTime, pv.x, pv.y, pv.z, rx.x, rx.y, rx.z, ry.x, ry.y, ry.z, rz.x, rz.y, rz.z, out ox, out oy, out oz);
            Vector3 off = h.TransformVector(new Vector3(ox, oy, oz));
            Vector3 axW = h.TransformVector(new Vector3(P.AxisX, P.AxisY, P.AxisZ)); float l2 = axW.sqrMagnitude; float il2 = l2 > 1e-8f ? 1f / l2 : 0f;
            Shader.SetGlobalVector(ID_PonySway, new Vector4(off.x, off.y, off.z, 0f));
            Shader.SetGlobalVector(ID_PonyTie, new Vector4(pv.x, pv.y, pv.z, l2));
            Shader.SetGlobalVector(ID_PonyAxis, new Vector4(axW.x * il2, axW.y * il2, axW.z * il2, P.StartT));
            Shader.SetGlobalVector(ID_PonyGate, new Vector4(P.LatLo, P.LatHi, 1f / (P.LatHi - P.LatLo), 1f / (1f - P.StartT)));   // constants; head scale 1 assumed (see PROPOSAL failure modes)
        }
    }
}
