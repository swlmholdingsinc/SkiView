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
            string detail; byte why = SkiMhHeadCore.CheckBound(man, names.ToArray(), tdecl.ToArray(), tbound.ToArray(), names.Count, out detail);
            if (why != SkiMhHeadCore.OK) Mh12Miss(man.athlete, why == SkiMhHeadCore.RoleMissing ? "role missing" : "texture bind", detail);
            return why;
        }
    }
}
