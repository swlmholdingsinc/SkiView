// r2 PROPOSAL (Colin Reid, Sat Dec 5 2026), STAGED AS A FILE ONLY. partial SkiViewGame: the EyeCatch for the r12 MetaHuman heads (Justin 3: catchlight >= ~2 px at 2k on the face cam on every lake).
// Self-contained copy of the OSPREY 6d2n3 mechanism (OspreyMH211.cs CorneaSplit6n3 / EyeCatch6n3Update, which is gated on mhShown211 and shares its lists, so it is NOT reused and NOT edited):
// a cornea-only twin SMR on rendering-layer bit 6 + one camera-attached directional light that lights only that layer. The head SMR's cornea slots are blanked while it is on.
// Values: SkiMhLook12.CatchI (3.5), up 20 deg, side -5 deg, twin diffuse 0.30, cornea smoothness 0.76 (analysis/p10_catchlight.py). Dev overrides: SKIVIEW_MHCATCH_I / _UP / _SIDE, SKIVIEW_MHCATCH=0 off.
// Master off: Mh12Show never runs, so no twin, no light (the light is created lazily, only when a MetaHuman head is shown at the face cam).
using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        [System.NonSerialized] Light mh12Catch; [System.NonSerialized] int mh12CatchState = -1;
        [System.NonSerialized] List<SkinnedMeshRenderer>[] mh12CTwin; [System.NonSerialized] List<KeyValuePair<Renderer, int[]>>[] mh12CSrc; [System.NonSerialized] Material[] mh12CBase;
        [System.NonSerialized] Material mh12COn, mh12CHole;
        static readonly string[] Mh12AllPasses = { "UniversalForward", "UniversalForwardOnly", "SRPDefaultUnlit", "DepthOnly", "DepthNormals", "DepthNormalsOnly", "ShadowCaster", "MotionVectors", "UniversalGBuffer", "Meta", "Universal2D" };
        static int mh12CatchOff = -1;
        static bool Mh12CatchOn { get { if (mh12CatchOff < 0) mh12CatchOff = System.Environment.GetEnvironmentVariable("SKIVIEW_MHCATCH") == "0" ? 1 : 0; return mh12CatchOff == 0; } }
        static float mh12CatchI = float.NaN, mh12CatchSide = float.NaN, mh12CatchUp = float.NaN;

        /// <summary>Rebuild-time (from Mh12Show, once per athlete): cornea-only twin of the LOD0 head renderer.</summary>
        void Mh12CorneaSplit(int a)
        {
            if (!Mh12CatchOn || mh12Root[a] == null) return;
            int na = SkiMhHeadCore.AthleteKey.Length;
            if (mh12CTwin == null) { mh12CTwin = new List<SkinnedMeshRenderer>[na]; mh12CSrc = new List<KeyValuePair<Renderer, int[]>>[na]; mh12CBase = new Material[na]; }
            if (mh12CSrc[a] != null) return;                                                           // already split for this athlete
            mh12CSrc[a] = new List<KeyValuePair<Renderer, int[]>>(2); mh12CTwin[a] = new List<SkinnedMeshRenderer>(2);
            foreach (var s in mh12Root[a].GetComponentsInChildren<SkinnedMeshRenderer>(true))
            {
                if (SkiMhHeadCore.LodOfName(s.name) != 0 || s.name.Contains("Hair") || s.sharedMesh == null) continue;
                var sm = s.sharedMaterials; var idx = new List<int>(); Material cornea = null;
                for (int i = 0; i < sm.Length && i < s.sharedMesh.subMeshCount; i++)
                    if (sm[i] != null && SkiMhLook12.KindOf(sm[i].name) == SkiMhLook12.Kind.Cornea) { idx.Add(i); cornea = sm[i]; }
                if (idx.Count == 0) continue;
                mh12CSrc[a].Add(new KeyValuePair<Renderer, int[]>(s, idx.ToArray())); mh12CBase[a] = cornea;
                if (mh12CHole == null)
                {
                    mh12CHole = new Material(cornea) { name = "M_MH12_Cornea_Hole" };
                    foreach (var pn in Mh12AllPasses) mh12CHole.SetShaderPassEnabled(pn, false);        // draws nothing in any pass
                    mh12COn = new Material(cornea) { name = "M_MH12_Cornea_Catch" };
                    var bc = mh12COn.GetColor("_BaseColor"); float k = SkiMhLook12.CatchDiffuse;
                    mh12COn.SetColor("_BaseColor", new Color(bc.r * k, bc.g * k, bc.b * k, bc.a));        // premultiplied: alpha kept, lit diffuse scaled, the light adds specular only
                }
                var go = new GameObject(s.name + "_Catch12") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(s.transform.parent, false); go.transform.localPosition = s.transform.localPosition; go.transform.localRotation = s.transform.localRotation; go.transform.localScale = s.transform.localScale;
                go.layer = s.gameObject.layer;
                var t = go.AddComponent<SkinnedMeshRenderer>();
                t.sharedMesh = s.sharedMesh; t.bones = s.bones; t.rootBone = s.rootBone; t.localBounds = s.localBounds; t.updateWhenOffscreen = true; t.quality = s.quality;
                var tm = new Material[sm.Length]; for (int i = 0; i < tm.Length; i++) tm[i] = mh12CHole; foreach (var i in idx) tm[i] = mh12COn;
                t.sharedMaterials = tm;
                t.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off; t.receiveShadows = s.receiveShadows;
                t.lightProbeUsage = s.lightProbeUsage; t.reflectionProbeUsage = s.reflectionProbeUsage; t.probeAnchor = s.probeAnchor;
                t.renderingLayerMask = s.renderingLayerMask | (1u << SkiMhLook12.CatchBit);
                t.enabled = false;
                mh12CTwin[a].Add(t);
            }
        }

        static float Mh12CatchF(string env, float def) { float v; return float.TryParse(System.Environment.GetEnvironmentVariable(env) ?? "", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out v) && v >= -60f && v <= 8f ? v : def; }
        static float Mh12CatchCachedI() { if (float.IsNaN(mh12CatchI)) mh12CatchI = Mh12CatchF("SKIVIEW_MHCATCH_I", SkiMhLook12.CatchI); return mh12CatchI; }
        static float Mh12CatchCachedSide() { if (float.IsNaN(mh12CatchSide)) mh12CatchSide = Mh12CatchF("SKIVIEW_MHCATCH_SIDE", SkiMhLook12.CatchSideDeg); return mh12CatchSide; }
        static float Mh12CatchCachedUp() { if (float.IsNaN(mh12CatchUp)) mh12CatchUp = Mh12CatchF("SKIVIEW_MHCATCH_UP", SkiMhLook3.R35On ? SkiMhLook3.CatchUpDeg35 : SkiMhLook12.CatchUpDeg); return mh12CatchUp; }

        /// <summary>PER FRAME from UpdateMhHeads12 (after the shown check). Changes state only on a transition; aims the light at the camera each frame while on (one rotation write).</summary>
        void Mh12CatchUpdate()
        {
            if (!Mh12CatchOn || mh12Shown < 0 || mh12CSrc == null || mh12CSrc[mh12Shown] == null || mh12CSrc[mh12Shown].Count == 0) { Mh12CatchSet(false); return; }
            bool on = camMode == CamMode.FaceCloseUp || (camMode == CamMode.CloseChase && HeroCloseChase6n());
            if (on && mh12Catch == null)
            {
                var go = new GameObject("SkierEyeCatch12") { hideFlags = HideFlags.DontSave };
                go.transform.SetParent(transform, false);
                mh12Catch = go.AddComponent<Light>();
                mh12Catch.type = LightType.Directional; mh12Catch.shadows = LightShadows.None;
                mh12Catch.color = new Color(1f, 0.97f, 0.93f); mh12Catch.intensity = Mathf.Clamp(Mh12CatchCachedI(), 0f, 8f);
                mh12Catch.renderingLayerMask = 1 << SkiMhLook12.CatchBit;
                var ad = go.GetComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
                if (ad == null) ad = go.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalLightData>();
                ad.renderingLayers = 1u << SkiMhLook12.CatchBit;
                mh12Catch.enabled = false;
                Debug.Log("[SkiView] r12 eyecatch light created I=" + mh12Catch.intensity.ToString("0.00", System.Globalization.CultureInfo.InvariantCulture) + " (expect >= 2 px at 1080p face cam)");
            }
            Mh12CatchSet(on);
            if (on && mh12Catch != null && cam != null)
            {
                var ct = cam.transform;
                var d = Quaternion.AngleAxis(Mh12CatchCachedSide(), ct.up) * Quaternion.AngleAxis(Mh12CatchCachedUp(), ct.right) * ct.forward;
                mh12Catch.transform.rotation = Quaternion.LookRotation(d, ct.up);
            }
        }

        void Mh12CatchSet(bool on)
        {
            int st = on ? 1 : 0; if (st == mh12CatchState) return;
            mh12CatchState = st; if (mh12Catch != null) mh12Catch.enabled = on;
            if (mh12CTwin == null) return;
            for (int a = 0; a < mh12CTwin.Length; a++)
            {
                if (mh12CTwin[a] == null) continue;
                foreach (var t in mh12CTwin[a]) if (t != null) t.enabled = on && a == mh12Shown;
                foreach (var kv in mh12CSrc[a])
                {
                    var r = kv.Key; if (r == null) continue;
                    var want = on && a == mh12Shown ? mh12CHole : mh12CBase[a];
                    var sm = r.sharedMaterials; bool ch = false;
                    foreach (var i in kv.Value) if (want != null && sm[i] != want) { sm[i] = want; ch = true; }
                    if (ch) r.sharedMaterials = sm;
                }
            }
            Debug.Log("[SkiView] r12 eyecatch " + (on ? "ON" : "OFF") + " cam=" + camMode);
        }
    }
}
