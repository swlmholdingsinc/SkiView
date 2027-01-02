using UnityEngine;

namespace SkiView
{
    /// <summary>Pre-run setup: V3 ski colourway + binding (T28); slalom rope/speed; Jump Phase A speed/ramp (T15/T31).</summary>
    public partial class SkiViewGame
    {
        public const string SKI_PREF = "sv.setup.ski", BIND_PREF = "sv.setup.binding", ROPE_PREF = "sv.setup.rope", MPH_PREF = "sv.setup.mph";
        public const string JUMP_KMH_PREF = "sv.setup.jump.kmh", JUMP_RAMP_PREF = "sv.setup.jump.ramp", JUMP_SKI_PREF = "sv.setup.jump.ski";
        public static readonly string[] JUMP_SKI_NAMES = { "Flight Red 88", "Aero Carbon Gold", "Cobalt Pro 88", "Heritage Ash", "Arctic White", "Stealth Titanium" };
        public static int SetupJumpSki => Mathf.Clamp(PlayerPrefs.GetInt(JUMP_SKI_PREF, 0), 0, JUMP_SKI_NAMES.Length - 1);
        public static void SaveJumpSki(int k) { PlayerPrefs.SetInt(JUMP_SKI_PREF, Mathf.Clamp(k,0,5)); PlayerPrefs.Save(); }
        /// <summary>T15/T31 Jump Phase A boat speeds (km/h).</summary>
        public static readonly float[] JUMP_KMH = { 45f, 48f, 51f, 54f, 57.9f };
        public static readonly string[] JUMP_KMH_LABEL = {
            "45 km/h\n28.0 mph", "48 km/h\n29.8 mph", "51 km/h\n31.7 mph", "54 km/h\n33.6 mph", "57.9 km/h\n36.0 mph"
        };
        /// <summary>T15/T31 ramp heights (m). Default 1.65. Open Women capped at 1.65 by JUMP_DIVISIONS (RunAssist.cs).</summary>
        public static readonly float[] JUMP_RAMP_M = { 1.50f, 1.65f, 1.80f };
        public static readonly string[] JUMP_RAMP_LABEL = { "1.50 m", "1.65 m", "1.80 m" };
        /// <summary>b10.13 V3 colourways (Green default). Plain Title Case per T28. Preview: Resources/SkiViewUI/Skis/ski_N.png (+ ski_N_db.png for double boot).</summary>
        public static readonly string[] SKI_NAMES = { "Green", "Red", "Blue", "Black", "Carbon", "White" };
        public static readonly string[] SKI_IDS = { "green", "red", "blue", "black", "carbon", "white" };
        public static readonly string[] SKI_BLURB = {
            "Fresh green deck with a dark centre stripe.",
            "Bold red, easy to pick out on the water.",
            "Cool blue with the same unbranded stripe.",
            "Solid black, low glare.",
            "Carbon twill weave — charcoal with cool highlights.",
            "Clean white with a dark pinstripe."
        };
        public static readonly string[] BIND_NAMES = { "Toe plate", "Double boot" };
        public const int SETUP_ROPES = 8;   // 15 off .. 41 off
        public static int SetupSki => Mathf.Clamp(PlayerPrefs.GetInt(SKI_PREF, 0), 0, SKI_NAMES.Length - 1);
        public static int SetupBinding => Mathf.Clamp(PlayerPrefs.GetInt(BIND_PREF, 0), 0, BIND_NAMES.Length - 1);
        public static int SetupRope => Mathf.Clamp(PlayerPrefs.GetInt(ROPE_PREF, 0), 0, SETUP_ROPES - 1);
        /// <summary>Slalom boat speed: 34 or 36 mph only. No saved choice = division default (Open Men 36 mph / 58 km/h, Open Women 34 mph / 55 km/h).</summary>
        public static int SetupMph => PlayerPrefs.HasKey(MPH_PREF) ? (PlayerPrefs.GetInt(MPH_PREF, 36) == 36 ? 36 : 34) : DivisionSlalomMph(SetupAthleteFemale);
        public static int DivisionSlalomMph(bool female) => female ? 34 : 36;
        public static bool SetupAthleteFemale { get { int i = PlayerPrefs.GetInt("SkiView_AthleteIdx", 0); return i >= 0 && i < Athletes.Length && Athletes[i].female; } }
        public static int SetupJumpKmhIdx
        {
            get
            {
                float v = PlayerPrefs.GetFloat(JUMP_KMH_PREF, 54f);
                for (int i = 0; i < JUMP_KMH.Length; i++) if (Mathf.Abs(JUMP_KMH[i] - v) < 0.01f) return i;
                return 3; // 54 default
            }
        }
        public static int SetupJumpRampIdx
        {
            get
            {
                float v = PlayerPrefs.GetFloat(JUMP_RAMP_PREF, 1.65f);
                for (int i = 0; i < JUMP_RAMP_M.Length; i++) if (Mathf.Abs(JUMP_RAMP_M[i] - v) < 0.01f) return i;
                return 1; // 1.65 default
            }
        }
        public static void SaveJumpSetup(int kmhIdx, int rampIdx)
        {
            kmhIdx = Mathf.Clamp(kmhIdx, 0, JUMP_KMH.Length - 1);
            rampIdx = Mathf.Clamp(rampIdx, 0, JUMP_RAMP_M.Length - 1);
            PlayerPrefs.SetFloat(JUMP_KMH_PREF, JUMP_KMH[kmhIdx]);
            PlayerPrefs.SetFloat(JUMP_RAMP_PREF, JUMP_RAMP_M[rampIdx]);
            PlayerPrefs.Save();
        }
        public static void SaveSetup(int ski, int rope, int mph) => SaveSetup(ski, SetupBinding, rope, mph);
        public static void SaveSetup(int ski, int binding, int rope, int mph)
        {
            PlayerPrefs.SetInt(SKI_PREF, ski);
            PlayerPrefs.SetInt(BIND_PREF, binding);
            PlayerPrefs.SetInt(ROPE_PREF, rope);
            PlayerPrefs.SetInt(MPH_PREF, mph == 36 ? 36 : 34);
            PlayerPrefs.Save();
        }

        int runMph = 34;
        /// <summary>Slalom boat speed for this run (34 or 36 mph); jump runs use jumpBoatKmh.</summary>
        public float RunMph => runMph;
        float SpeedMul => jumpMode || trickMode ? 1f : runMph / 34f;
        string MphTag => runMph + " MPH";

        public void ApplySetup()
        {
            if (ChallengeActive) { runMph = 36; ApplySki(SetupSki); if (AthleteIdx >= 0) SetAthlete(AthleteIdx); return; }
            runMph = SetupMph;
            if (trickMode)
            {
                trickBoatKmh = TRICK_KMH[SetupTrickKmhIdx];
                trickRopeM = TRICK_ROPE_M[SetupTrickRopeIdx];
                if (sim != null) { sim.ropeM = trickRopeM; ropeTarget = trickRopeM; }
                ApplyTrickSki(true);
                if (AthleteIdx >= 0) SetAthlete(AthleteIdx);
                return;
            }
            if (jumpMode)
            {
                bool female = AthleteIdx >= 0 && Athletes[AthleteIdx].female;
                jumpBoatKmh = DivisionJumpKmh(female, SetupJumpKmhIdx);      // skis-runsetup: JUMP_DIVISIONS table (RunAssist.cs)
                rampHeight = DivisionRampM(female, SetupJumpRampIdx);         // Open Women ramp capped at 1.65 m
                FixRampVisualHeight();   // jump-control v2: ramp visuals follow the chosen ramp height
                jumpRopeM = 23f;
                if (sim != null) { sim.ropeM = jumpRopeM; ropeTarget = jumpRopeM; }
                ApplyJumpSkis();
                JumpGeometry();
                ResetJumpRound();
                if (AthleteIdx >= 0) SetAthlete(AthleteIdx);
                return;
            }
            if (sim != null) { sim.ropeIndex = SetupRope; sim.ropeM = SkierSim.ROPE_M[sim.ropeIndex]; ropeTarget = sim.ropeM; ApplyRopeColor(sim.ropeIndex); }
            ApplySki(SetupSki);
            // r5b: re-assert athlete so ?skier=female survives ApplySetup ski swaps
            if (AthleteIdx >= 0) SetAthlete(AthleteIdx);
        }

        static readonly string[] KIT_SKI = { "SkiBody", "Fin", "FinWing", "FinBlock" };

        /// <summary>211/210 root cause for Scott's "regardless of what color ski you choose ... it always gives you the green ski".
        /// The colourway loops skipped every renderer with a SkiSpray in its parents, to leave the spray alone. But
        /// SkiSpray.Create adds the component to the ski root itself, so every ski mesh was skipped and the scene-baked
        /// green top sheet stayed on. Spray is particle / trail geometry, so skip only that.</summary>
        static bool SprayPart211(Renderer r) => r == null || r is ParticleSystemRenderer || r is TrailRenderer || r is LineRenderer || r.GetComponent<ParticleSystem>() != null;

        /// <summary>Save the slalom ski + binding as soon as they are picked (Back used to throw the pick away, and QUICK START then used the old ski).</summary>
        public static void SaveSkiChoice(int ski, int binding)
        {
            PlayerPrefs.SetInt(SKI_PREF, Mathf.Clamp(ski, 0, SKI_NAMES.Length - 1));
            PlayerPrefs.SetInt(BIND_PREF, Mathf.Clamp(binding, 0, BIND_NAMES.Length - 1));
            PlayerPrefs.Save();
        }
        public void ApplySki(int k) { if (ski != null) ApplySkiTo(ski, k, SetupBinding); }

        /// <summary>Show V3 colourway k + binding b on a kit ski root. Prefabs from Resources/Skis/SlalomSki_V3_*.</summary>
        public static void ApplySkiTo(Transform skiT, int k) => ApplySkiTo(skiT, k, SetupBinding);
        public static void ApplySkiTo(Transform skiT, int k, int binding)
        {
            k = Mathf.Clamp(k, 0, SKI_NAMES.Length - 1);
            binding = Mathf.Clamp(binding, 0, BIND_NAMES.Length - 1);
            string want = binding == 1 ? "SlalomSki_V3_DoubleBoot" : "SlalomSki_V3_ToePlate";
            // Hide kit + any V2 leftover
            foreach (var n in KIT_SKI) { var t = skiT.Find(n); if (t != null) t.gameObject.SetActive(false); }
            var oldV2 = skiT.Find("SlalomSki_V2"); if (oldV2 != null) oldV2.gameObject.SetActive(false);
            Transform v3 = null;
            foreach (var nm in new[] { "SlalomSki_V3_ToePlate", "SlalomSki_V3_DoubleBoot" })
            {
                var t = skiT.Find(nm);
                if (t == null) continue;
                bool on = nm == want;
                t.gameObject.SetActive(on);
                if (on) v3 = t;
            }
            if (v3 == null)
            {
                var pf = Resources.Load<GameObject>("Skis/" + want);
                if (pf == null) { Debug.LogWarning("[SkiView] Resources/Skis/" + want + " missing"); return; }
                v3 = Object.Instantiate(pf, skiT, false).transform; v3.name = want;
                v3.localPosition = new Vector3(0, 0, 0.671f); v3.localRotation = Quaternion.identity;
            }
            RestoreSlalomSkiMetres(v3);
            AlignSkiV3207(v3);   // 207 (Scott 6:10 PM "legs look grey... just the ski"): the ski stood up along his legs
            string colour = SKI_IDS[k];
            var alb = Resources.Load<Texture2D>("Skis/V3/" + colour + "_albedo");
            var nrm = Resources.Load<Texture2D>("Skis/V3/" + colour + "_normal");
            var ms = Resources.Load<Texture2D>("Skis/V3/" + colour + "_metallic_smoothness");
            foreach (var r in v3.GetComponentsInChildren<Renderer>(true))
            {
                if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                if (SprayPart211(r)) continue;   // 210: was GetComponentInParent<SkiSpray>() — SkiSpray sits on the ski root, so it skipped the whole ski
                var mats = r.sharedMaterials; bool ch = false;
                for (int i = 0; i < mats.Length; i++)
                {
                    var m = mats[i]; if (m == null) continue;
                    string bn = m.name.Replace(" (Instance)", "");
                    if (!(bn.Contains("top") || bn.Contains("base") || bn.Contains("skin"))) continue;
                    if (!skinOrig.TryGetValue(r, out var orig) || !orig.name.Contains(bn.Split('_')[0])) { /* keep per-slot */ }
                    // Clone once per renderer+slot so we do not dirty the shared green mat across colourways
                    var key = r.GetInstanceID() + ":" + i;
                    if (!skinByKey.TryGetValue(key, out var sm) || sm == null)
                    {
                        var coat = Resources.Load<Material>("Materials125/ClearCoatSki125");
                        sm = coat != null ? new Material(coat) { name = bn + "_rt_coat" } : new Material(m) { name = bn + "_rt" };
                        skinByKey[key] = sm;
                    }
                    if (alb != null) sm.SetTexture("_BaseMap", alb);
                    sm.SetColor("_BaseColor", Color.white);
                    if (nrm != null) { sm.SetTexture("_BumpMap", nrm); if (sm.HasProperty("_BumpScale")) sm.SetFloat("_BumpScale", 1f); else sm.EnableKeyword("_NORMALMAP"); }
                    if (ms != null)
                    {
                        sm.SetTexture("_MetallicGlossMap", ms);
                        if (sm.HasProperty("_Smoothness")) sm.SetFloat("_Smoothness", 0.88f);
                        if (sm.HasProperty("_Metallic")) sm.SetFloat("_Metallic", 0.65f);
                        if (sm.HasProperty("_ClearCoat")) sm.SetFloat("_ClearCoat", 1f);
                        if (sm.HasProperty("_ClearCoatRoughness")) sm.SetFloat("_ClearCoatRoughness", 0.055f);
                        sm.EnableKeyword("_METALLICSPECGLOSSMAP");
                    }
                    mats[i] = sm; ch = true;
                }
                if (ch) r.sharedMaterials = mats;
            }
            // Kit boots stay hidden — V3 carries its own bindings
            foreach (var bn in new[] { "FrontBoot", "RearBoot" })
            {
                var b = skiT.Find(bn); if (b == null) continue;
                foreach (var r in b.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            }
            // Spray from V3 emitter if present
            var spray = skiT.GetComponentInChildren<SkiSpray>(true);
            var em = FindDeep(v3, "SprayEmitter");
            if (em != null && spray != null) spray.tailZ = skiT.InverseTransformPoint(em.position).z;
            // Re-seat kit boot IK after AlignSkiV3207 so the front foot is in the binding (see SkierRig.AlignKitBootsToV3).
            var skier = skiT.parent;
            var boots = skier != null ? skier.GetComponentInChildren<SkierRig>(true) : null;
            if (boots != null) boots.AlignKitBootsToV3();
        }

        /// <summary>The V3 FBX is authored in centimetres. The Resources prefab root carries 100x, but the lake scenes saved that
        /// root at scale 1 after the boot markers were already moved into metres. The mesh then draws about 2 cm long, so the
        /// rider stands on a stub. Scale the mesh children back up and leave the metre markers where they are.</summary>
        static void RestoreSlalomSkiMetres(Transform v3)
        {
            if (v3 == null) return;
            Renderer body = null;
            foreach (var r in v3.GetComponentsInChildren<Renderer>(true))
            {
                if (r == null || r is ParticleSystemRenderer) continue;
                if (r.name.StartsWith("SkiV3_LOD0", System.StringComparison.Ordinal)) { body = r; break; }
            }
            if (body == null) return;
            Vector3 sz = body.bounds.size;
            float longest = Mathf.Max(sz.x, Mathf.Max(sz.y, sz.z));
            if (longest >= 0.80f) return;
            Transform boot = v3.Find("FrontBoot");
            bool markersInMetres = boot != null && Mathf.Abs(boot.localPosition.z) > 0.05f;
            if (markersInMetres)
            {
                foreach (Transform ch in v3)
                {
                    if (ch == null) continue;
                    if (ch.name.IndexOf("Boot", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (ch.name.IndexOf("Emitter", System.StringComparison.OrdinalIgnoreCase) >= 0) continue;
                    if (ch.GetComponent<MeshFilter>() == null) continue;
                    ch.localScale *= 100f;
                }
            }
            else if (v3.localScale.x < 2f) v3.localScale = Vector3.one * 100f;
            sz = body.bounds.size;
            Debug.Log($"[SkiView] slalom ski restored {v3.name} root={v3.localScale.x:0.##} lod0={sz.x:0.00},{sz.y:0.00},{sz.z:0.00}");
        }

        /// <summary>207 root-cause fix for the "grey legs / no legs, just the ski" look. Since r6b21 the SlalomSki_V3 prefabs carry the
        /// FBX axis conversion (+90 deg X) on their ROOT, with the ski mesh long axis on local Y. ApplySkiTo (and the lake builder)
        /// forced that root to Quaternion.identity, so the 1.7 m ski stood up along the body (QA log: long-axis elevation 80 deg
        /// upright, 46 deg at the ball) and hid both legs from the chase cameras. This lays the V3 ski flat from its own geometry,
        /// whatever the import: mesh long axis -> ski forward (tail = the FinTip / SprayEmitter end), thinnest axis -> up (bindings
        /// side). Identity when the ski is already flat, so a correct prefab or scene copy is left as it is.</summary>
        static void AlignSkiV3207(Transform v3)
        {
            if (v3 == null) return;
            MeshFilter body = null;
            foreach (var mf in v3.GetComponentsInChildren<MeshFilter>(true))
                if (mf.sharedMesh != null && mf.name.StartsWith("SkiV3_LOD") && (body == null || string.CompareOrdinal(mf.name, body.name) < 0)) body = mf;
            if (body == null) return;
            Vector3 e = body.sharedMesh.bounds.size;
            Vector3 aL = e.x >= e.y && e.x >= e.z ? Vector3.right : e.y >= e.z ? Vector3.up : Vector3.forward;
            Vector3 aT = e.x <= e.y && e.x <= e.z ? Vector3.right : e.y <= e.z ? Vector3.up : Vector3.forward;
            if (aL == aT) return;
            // directions and points in the v3 root's own frame (independent of the root rotation being fixed)
            Vector3 dL = v3.InverseTransformDirection(body.transform.TransformDirection(aL)).normalized;
            Vector3 dT = v3.InverseTransformDirection(body.transform.TransformDirection(aT)).normalized;
            Vector3 c = v3.InverseTransformPoint(body.transform.TransformPoint(body.sharedMesh.bounds.center));
            var tail = FindDeep(v3, "FinTip") ?? FindDeep(v3, "SprayEmitter");
            if (tail != null && Vector3.Dot(v3.InverseTransformPoint(tail.position) - c, dL) > 0f) dL = -dL;   // the tip points forward
            Transform bind = null; foreach (var r in v3.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("BindingsV3_LOD")) { bind = r.transform; break; }
            if (bind != null)
            {
                var bmf = bind.GetComponent<MeshFilter>();
                Vector3 bc = bmf != null && bmf.sharedMesh != null ? v3.InverseTransformPoint(bind.TransformPoint(bmf.sharedMesh.bounds.center)) : c;
                if (Vector3.Dot(bc - c, dT) < 0f) dT = -dT;   // bindings on top
            }
            dT = Vector3.ProjectOnPlane(dT, dL).normalized; if (dT.sqrMagnitude < 0.5f) return;
            var fix = Quaternion.Inverse(Quaternion.LookRotation(dL, dT));
            if (Quaternion.Angle(v3.localRotation, fix) > 1f) Debug.Log($"[SkiView] 207 ski V3 laid flat: {v3.name} root {v3.localEulerAngles} -> {fix.eulerAngles} (mesh long axis {aL}, thin {aT})");
            v3.localRotation = fix;
        }

        static Transform FindDeep(Transform t, string name)
        {
            if (t.name == name) return t;
            for (int i = 0; i < t.childCount; i++) { var f = FindDeep(t.GetChild(i), name); if (f != null) return f; }
            return null;
        }

        static readonly System.Collections.Generic.Dictionary<Renderer, Material> skinOrig = new System.Collections.Generic.Dictionary<Renderer, Material>();
        static readonly System.Collections.Generic.Dictionary<string, Material> skinByKey = new System.Collections.Generic.Dictionary<string, Material>();

        public void ApplyJumpSkis()
        {
            int k = SetupJumpSki;
            bool needStyle = jumpSkiStyledK != k;
            Texture2D alb = null, nrm = null, ms = null;
            Material coat = null;
            if (needStyle)
            {
                jumpSkiStyledK = k;
                alb = Resources.Load<Texture2D>("Skis/JumpV2/jump_" + k + "_albedo"); PinPrewarmRef(alb);
                nrm = Resources.Load<Texture2D>("Skis/JumpV2/jump_" + k + "_normal"); PinPrewarmRef(nrm);
                ms = Resources.Load<Texture2D>("Skis/JumpV2/jump_" + k + "_ms"); PinPrewarmRef(ms);
                coat = Resources.Load<Material>("Materials125/ClearCoatSki125"); PinPrewarmRef(coat);
            }
            string vkey = "jump_ski_" + k;
            foreach (var skiT in new[] { jumpSkiL, jumpSkiR })
            {
                if (skiT == null) continue;
                skiT.gameObject.SetActive(true);
                if (!needStyle) continue;
                foreach (var r in skiT.GetComponentsInChildren<Renderer>(true))
                {
                    if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                    if (SprayPart211(r)) continue;   // 210: jump skis carry their own SkiSpray on the ski root
                    string rn = r.name.ToLowerInvariant();
                    if (rn.Contains("boot") || rn.Contains("bind") || rn.Contains("strap") || rn.Contains("fin")) continue;
                    var mats = r.sharedMaterials;
                    bool chg = false;
                    for (int i = 0; i < mats.Length; i++)
                    {
                        var srcMat = mats[i]; if (srcMat == null) continue;
                        var proto = (coat != null && (srcMat.shader == null || srcMat.shader.name != "SkiView/ClearCoatSki")) ? coat : SrpVariantMaterialCache.ResolveBase(srcMat);
                        var vm = SrpVariantMaterialCache.GetOrCreate(proto, vkey, m =>
                        {
                            if (alb != null) m.SetTexture("_BaseMap", alb);
                            m.SetColor("_BaseColor", Color.white);
                            if (nrm != null) { m.SetTexture("_BumpMap", nrm); if (m.HasProperty("_BumpScale")) m.SetFloat("_BumpScale", 1f); else m.EnableKeyword("_NORMALMAP"); }
                            if (ms != null) {
                                m.SetTexture("_MetallicGlossMap", ms);
                                if (m.HasProperty("_Smoothness")) m.SetFloat("_Smoothness", 0.88f);
                                if (m.HasProperty("_Metallic")) m.SetFloat("_Metallic", 0.65f);
                                if (m.HasProperty("_ClearCoat")) m.SetFloat("_ClearCoat", 1f);
                                m.EnableKeyword("_METALLICSPECGLOSSMAP");
                            }
                        });
                        if (!ReferenceEquals(mats[i], vm)) { mats[i] = vm; chg = true; }
                    }
                    if (chg) r.sharedMaterials = mats;
                }
            }
            // Hide slalom ski while jumping
            if (ski != null)
            {
                foreach (var n in new[] { "SkiBody", "Fin", "FinWing", "FinBlock", "SlalomSki_V2", "SlalomSki_V3_ToePlate", "SlalomSki_V3_DoubleBoot", "TrickSki_V1" })
                { var x = ski.Find(n); if (x != null) x.gameObject.SetActive(false); }
            }
        }

        public void CycleCurrentModeSki()
        {
            if (trickMode)
            {
                int k = (SetupTrickSki + 1) % TRICK_SKI_NAMES.Length;
                SaveTrickSkiSetup(k, SetupTrickBind);
                ApplyTrickSki(true);
                banner = "TRICK SKI: " + TRICK_SKI_NAMES[k].ToUpperInvariant(); bannerT = 1.8f;
            }
            else if (jumpMode)
            {
                int k = (SetupJumpSki + 1) % JUMP_SKI_NAMES.Length;
                SaveJumpSki(k);
                ApplyJumpSkis();
                banner = "JUMPERS: " + JUMP_SKI_NAMES[k].ToUpperInvariant(); bannerT = 1.8f;
            }
            else
            {
                int k = (SetupSki + 1) % SKI_NAMES.Length;
                SaveSetup(k, SetupBinding, SetupRope, SetupMph);
                ApplySki(k);
                banner = "SLALOM SKI: " + SKI_NAMES[k].ToUpperInvariant(); bannerT = 1.8f;
            }
        }
    }
}
