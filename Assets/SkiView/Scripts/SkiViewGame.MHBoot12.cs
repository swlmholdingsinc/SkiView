// r4c (Sol, Sat Dec 5 2026), STAGED AS A FILE ONLY. partial SkiViewGame: the loud-failure helpers and the per-head boot summary for the r12 MetaHuman heads.
// OBSERVABILITY / FAIL-LOUD ONLY: nothing here sets a keyword, surface, queue, opacity, sort order or texture. Render state is Colin's (SkiMhLook12.Post, r3); this file only READS what
// the built materials actually carry and prints it, so the next capture proves iris / brow render state from the log.
//   READY head (delivered handoff, or a materials.json that exists): any failure -> Debug.LogError "[SkiView] mhheads12 <KEY> MANIFEST ERROR <what>: <detail> -> LEGACY (...)" and the head is dropped.
//   No handoff (DRIVER / SPOTTER / KESTREL / HARRIER today): one quiet Debug.Log "mhheads12 <KEY> no handoff (not built yet, expected) -> LEGACY".
// Zero per-frame cost: runs once per head, inside Mh12Ensure (rebuild path only).
using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    public partial class SkiViewGame
    {
        static void Mh12MissLog(int a, bool manifestFileExists, string what, string detail)
        {
            bool err; string line = SkiMhHeadCore.MissLine(a, manifestFileExists, what, detail, out err);
            if (err) Debug.LogError("[SkiView] " + line); else Debug.Log("[SkiView] " + line);
        }

        /// <summary>Failure after the manifest loaded (a manifest in hand is a delivered handoff -> always loud).</summary>
        static void Mh12Miss(string athleteKey, string what, string detail)
        {
            Debug.LogError("[SkiView] " + SkiMhHeadCore.ErrorLine(athleteKey ?? "?", what, detail));
        }

        /// <summary>After Spawn + Lods: one summary line per head, then fail closed when a manifest-listed material is absent or a declared texture did not bind.</summary>
        byte Mh12BootCheck(int a, SkiMhHeadCore.Manifest man, List<GameObject> heads, bool tex1k)
        {
            var names = new List<string>(12); var tdecl = new List<int>(12); var tbound = new List<int>(12); var entries = new List<string>(12);
            var rolesSeen = new bool[SkiMhHeadCore.RoleCount]; int rolesBound = 0, rolesDeclared = 0;
            var on = new bool[SkiMhHeadCore.KeywordKey.Length];
            for (int h = 0; h < heads.Count; h++)
            {
                if (heads[h] == null) continue;
                foreach (var rd in heads[h].GetComponentsInChildren<Renderer>(true))
                {
                    var sm = rd.sharedMaterials;
                    for (int i = 0; i < sm.Length; i++)
                    {
                        var m = sm[i]; if (m == null || names.Contains(m.name)) continue;
                        int k = SkiMhHeadCore.RoleOfMaterial(man, m.name); if (k < 0) continue;
                        SkiMhHeadCore.Role ro = null;
                        for (int q = 0; q < man.roles.Length && ro == null; q++) if (man.roles[q] != null && SkiMhHeadCore.RoleOfKey(man.roles[q].role) == k) ro = man.roles[q];
                        var tex = tex1k ? ro.textures_1k : ro.textures; int decl = 0, bound = 0;
                        if (tex != null) for (int t = 0; t < tex.Length; t++)
                        {
                            if (tex[t] == null || string.IsNullOrEmpty(tex[t].path)) continue;
                            decl++; if (m.HasProperty(tex[t].prop) && m.GetTexture(tex[t].prop) != null) bound++;
                        }
                        for (int q = 0; q < on.Length; q++) on[q] = m.IsKeywordEnabled(SkiMhHeadCore.KeywordKey[q]);
                        int surf = m.HasProperty("_Surface") ? (int)m.GetFloat("_Surface") : -1;
                        names.Add(m.name); tdecl.Add(decl); tbound.Add(bound); if (!rolesSeen[k]) { rolesSeen[k] = true; rolesBound++; }
                        entries.Add(SkiMhHeadCore.SummaryRole(SkiMhHeadCore.RoleKey[k], m.name, bound, decl, m.shader != null ? m.shader.name : null, surf, m.renderQueue, on, ro.render_state));
                    }
                }
            }
            for (int q = 0; q < man.roles.Length; q++) if (man.roles[q] != null && man.roles[q].materials != null && man.roles[q].materials.Length > 0) rolesDeclared++;
            Debug.Log("[SkiView] " + SkiMhHeadCore.SummaryLine(man.athlete ?? "?", rolesBound, rolesDeclared, string.Join(" | ", entries.ToArray())));
            if (man._N6Wet != 0) Debug.Log("[SkiView] " + SkiMhHeadCore.DeclaredN6Line(man.athlete ?? "?", man._N6Wet));   // r4d: declared-only; does not opt the head into _N6
            string detail; byte why = SkiMhHeadCore.CheckBound(man, names.ToArray(), tdecl.ToArray(), tbound.ToArray(), names.Count, out detail);
            if (why != SkiMhHeadCore.OK) Mh12Miss(man.athlete, why == SkiMhHeadCore.RoleMissing ? "role missing" : "texture bind", detail);
            return why;
        }

        // Bind-time scratch, allocated once (SetAthlete / jump-mode rebind). No per-frame path calls Mh12TexCheck.
        [System.NonSerialized] string[] mh12TexLines;
        [System.NonSerialized] string[] mh12TexSeen;
        [System.NonSerialized] int mh12TexSeenN;
        [System.NonSerialized] string[] mh12TexProps;
        [System.NonSerialized] bool[] mh12TexPresent;

        /// <summary>After SHOW (every bind, not only first Ensure): walk the live sharedMaterials and LogError each mhtex MISSING role.prop, then one summary. Includes Eye._UseEyeTex. Does not write materials or drop the head.</summary>
        void Mh12TexCheck(int a, SkiMhHeadCore.Manifest man, bool tex1k)
        {
            if (man == null || man.roles == null) return;
            if (mh12TexLines == null) { mh12TexLines = new string[32]; mh12TexSeen = new string[16]; mh12TexProps = new string[8]; mh12TexPresent = new bool[8]; }
            var lines = mh12TexLines; int n = 0, missing = 0, checkedN = 0; mh12TexSeenN = 0;
            if (mh12Root[a] != null)
            {
                foreach (var rd in mh12Root[a].GetComponentsInChildren<Renderer>(true))
                {
                    var sm = rd.sharedMaterials;
                    for (int i = 0; i < sm.Length; i++)
                    {
                        var m = sm[i]; if (m == null || Mh12TexSeen(m.name)) continue; if (mh12TexSeenN < mh12TexSeen.Length) mh12TexSeen[mh12TexSeenN++] = m.name;
                        int k = SkiMhHeadCore.RoleOfMaterial(man, m.name); if (k < 0) continue;
                        SkiMhHeadCore.Role ro = null;
                        for (int q = 0; q < man.roles.Length && ro == null; q++) if (man.roles[q] != null && SkiMhHeadCore.RoleOfKey(man.roles[q].role) == k) ro = man.roles[q];
                        if (ro == null) continue;
                        var tex = tex1k ? ro.textures_1k : ro.textures;
                        int tn = 0; var props = mh12TexProps; var present = mh12TexPresent;
                        if (tex != null) for (int ti = 0; ti < tex.Length && tn < props.Length; ti++)
                        {
                            if (tex[ti] == null || string.IsNullOrEmpty(tex[ti].path)) continue;
                            props[tn] = tex[ti].prop; present[tn] = m.HasProperty(tex[ti].prop) && m.GetTexture(tex[ti].prop) != null; tn++;
                        }
                        bool isEye = k == SkiMhHeadCore.R_Eye;
                        bool has = isEye && m.HasProperty(SkiMhHeadCore.UseEyeTexProp);
                        float uv = has ? m.GetFloat(SkiMhHeadCore.UseEyeTexProp) : 0f;
                        SkiMhHeadCore.CheckLiveMat(SkiMhHeadCore.RoleKey[k], props, tn, present, isEye, has, uv, lines, ref n, ref missing, ref checkedN);
                    }
                }
            }
            for (int i = 0; i < n; i++) Debug.LogError("[SkiView] " + lines[i]);
            string sum = SkiMhHeadCore.TexSummaryLine(man.athlete ?? SkiMhHeadCore.AthleteKey[a], missing, checkedN);
            if (missing == 0) Debug.Log("[SkiView] " + sum); else Debug.LogError("[SkiView] " + sum);
            Mh12HairStateLog(a);
        }

        /// <summary>Bind-time. One line per hair LOD renderer: enabled, active, whether it is in the root LOD lists, and its material slots (Cap and Cards share one renderer).</summary>
        void Mh12HairStateLog(int a)
        {
            if (mh12Root[a] == null) return;
            string key = SkiMhHeadCore.AthleteKey[a];
            foreach (var rd in mh12Root[a].GetComponentsInChildren<Renderer>(true))
            {
                if (rd == null || rd.name.IndexOf("Hair", System.StringComparison.OrdinalIgnoreCase) < 0) continue;
                bool lodMember = false;
                if (mh12Lods[a] != null) for (int k = 0; k < 3 && !lodMember; k++)
                {
                    var arr = mh12Lods[a][k]; if (arr == null) continue;
                    for (int i = 0; i < arr.Length; i++) if (arr[i] == rd) { lodMember = true; break; }
                }
                var sm = rd.sharedMaterials;
                var sb = new System.Text.StringBuilder();
                for (int i = 0; i < sm.Length; i++) { if (i > 0) sb.Append('|'); sb.Append(sm[i] != null ? sm[i].name : "null"); }
                Debug.Log("[SkiView] mhtex hair " + key + " renderer=" + rd.name + " enabled=" + (rd.enabled ? "1" : "0") + " active=" + (rd.gameObject.activeInHierarchy ? "1" : "0") + " lodMember=" + (lodMember ? "1" : "0") + " slots=" + sb);
            }
        }




        bool Mh12TexSeen(string name)
        {
            for (int i = 0; i < mh12TexSeenN; i++) if (mh12TexSeen[i] == name) return true;
            return false;
        }

    }
}
