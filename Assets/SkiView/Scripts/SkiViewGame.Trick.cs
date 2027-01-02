using System.Collections.Generic;
using UnityEngine;

namespace SkiView
{
    /// <summary>
    /// Tournament Trick Skiing (1 Trick Ski, 2 x 20.00 s passes):
    ///   - Immediate planing start entering the orange trick entry buoys on Pass 1 &amp; Pass 2 (zero dead-lake wait)
    ///   - Frame-latched keyboard &amp; clickable HUD Trick Deck inputs
    ///   - Real 3D skier + TrickSki_V1 spin, ballistic wake pop, and full 3D aerial Wake Backflips, Frontflips &amp; Flip-180s
    ///   - Official AWSA/IWWF Chart point values + Reverse-trick credit
    /// </summary>
    public partial class SkiViewGame
    {
        public const string TRICK_KMH_PREF = "sv.setup.trick.kmh";
        public const string TRICK_SKI_PREF = "sv.setup.trick.ski";
        public const string TRICK_BIND_PREF = "sv.setup.trick.bind";
        public static readonly string[] TRICK_SKI_NAMES = { "Pro Carbon Cyan", "Factory Crimson", "Cobalt Aero", "Stealth Gold", "Solar Orange", "Glacier White" };
        public static readonly string[] TRICK_BIND_NAMES = { "Rear Toe Strap", "Double Boot" };
        public static int SetupTrickSki => Mathf.Clamp(PlayerPrefs.GetInt(TRICK_SKI_PREF, 0), 0, TRICK_SKI_NAMES.Length - 1);
        public static int SetupTrickBind => Mathf.Clamp(PlayerPrefs.GetInt(TRICK_BIND_PREF, 0), 0, TRICK_BIND_NAMES.Length - 1);
        public static void SaveTrickSkiSetup(int ski, int bind) { PlayerPrefs.SetInt(TRICK_SKI_PREF, Mathf.Clamp(ski,0,5)); PlayerPrefs.SetInt(TRICK_BIND_PREF, Mathf.Clamp(bind,0,1)); PlayerPrefs.Save(); }
        public const string TRICK_ROPE_PREF = "sv.setup.trick.rope";
        public const float TRICK_PASS_SECONDS = 20f;
        public const int TRICK_PASSES = 2;

        public static readonly float[] TRICK_KMH = { 26f, 28f, 30f, 31f, 32f, 34f, 36f };
        public static readonly string[] TRICK_KMH_LABEL = {
            "26 km/h\n16.2 mph", "28 km/h\n17.4 mph", "30 km/h\n18.6 mph", "31 km/h\n19.3 mph",
            "32 km/h\n19.9 mph", "34 km/h\n21.1 mph", "36 km/h\n22.4 mph"
        };
        public static readonly float[] TRICK_ROPE_M = { 11.5f, 12.0f, 12.5f, 13.0f, 13.5f, 14.0f };
        public static readonly string[] TRICK_ROPE_LABEL = { "11.5 m", "12.0 m", "12.5 m", "13.0 m", "13.5 m", "14.0 m" };

        public enum TPhase { Off, Armed, Active, PassDone, Results }
        public enum TrickStance { Front, Back, SlideLeft, SlideRight }
        public enum TrickCode { S, B, F, O, BB, WB, WF, WO, WBB, W5B, BFL, FFL, BFLB, TO, TWB, TS, TB, TF, TBB, TWF, TWO, TWBB }

        // Serialized fields kept identical for baked scene compatibility:
        public bool trickMode;
        public TPhase tphase = TPhase.Off;
        public float trickBoatKmh = 31f, trickRopeM = 12.5f;
        public int trickPass = 0;

        [System.NonSerialized] float trickClock;
        [System.NonSerialized] int trickScore, trickPass1Score, trickPass2Score;
        [System.NonSerialized] bool trickRoundOver;
        [System.NonSerialized] TrickStance trickStance = TrickStance.Front;
        [System.NonSerialized] float trickYaw, trickYawStart, trickYawGoal;
        [System.NonSerialized] float trickFlipPitch, trickFlipGoal;
        [System.NonSerialized] float trickAirY, trickAirV;
        [System.NonSerialized] float trickAnimT, trickAnimDur;
        [System.NonSerialized] bool trickAnimating;
        [System.NonSerialized] TrickCode trickAnimCode;
        [System.NonSerialized] bool trickAnimRev;
        [System.NonSerialized] TrickCode? trickLast;
        [System.NonSerialized] bool trickLastHadRev;
        [System.NonSerialized] float trickNextPassT;
        [System.NonSerialized] string trickPendingAction;
        [System.NonSerialized] public bool trickToeHandsFree;
        public bool TrickToe => trickToeHandsFree;

        [System.NonSerialized] readonly HashSet<string> trickUsed = new HashSet<string>();
        [System.NonSerialized] readonly List<string> trickSeq1 = new List<string>();
        [System.NonSerialized] readonly List<string> trickSeq2 = new List<string>();
        [System.NonSerialized] GameObject trickBuoyL, trickBuoyR;

        public float TrickClock => trickClock;
        public int TrickScore => trickScore;
        public bool TrickRoundOver => trickRoundOver;
        public bool TrickResultsOpen => tphase == TPhase.Results;
        public float TrickAirY => trickAirY;
        public bool TrickAirborne => trickAirY > 0.06f;
        public bool TrickGearOn { get; private set; }
        public struct TrickEntry { public string code, name, reason; public int pts, pass; public bool credited, reverse; }
        [System.NonSerialized] readonly List<TrickEntry> trickLog = new List<TrickEntry>();
        public IReadOnlyList<TrickEntry> TrickLog => trickLog;

        public static int ChartPoints(TrickCode c) => c switch
        {
            TrickCode.S    => 40,
            TrickCode.B    => 60,
            TrickCode.F    => 60,
            TrickCode.O    => 90,
            TrickCode.BB   => 90,
            TrickCode.WB   => 80,
            TrickCode.WF   => 80,
            TrickCode.WO   => 150,
            TrickCode.WBB  => 150,
            TrickCode.W5B  => 310,
            TrickCode.BFL  => 500,
            TrickCode.FFL  => 800,
            TrickCode.BFLB => 750,
            TrickCode.TS   => 130,
            TrickCode.TB   => 100,
            TrickCode.TF   => 100,
            TrickCode.TO   => 200,
            TrickCode.TBB  => 200,
            TrickCode.TWB  => 150,
            TrickCode.TWF  => 150,
            TrickCode.TWO  => 300,
            TrickCode.TWBB => 330,
            _ => 0
        };

        public static string TrickDisplayName(TrickCode c) => c switch
        {
            TrickCode.S    => "SIDE SLIDE",
            TrickCode.B    => "SURFACE 180",
            TrickCode.F    => "FRONT 180",
            TrickCode.O    => "SURFACE 360",
            TrickCode.BB   => "BACK 360",
            TrickCode.WB   => "WAKE 180",
            TrickCode.WF   => "WAKE FRONT 180",
            TrickCode.WO   => "WAKE 360",
            TrickCode.WBB  => "WAKE BACK 360",
            TrickCode.W5B  => "WAKE 540",
            TrickCode.BFL  => "WAKE BACKFLIP",
            TrickCode.FFL  => "WAKE FRONTFLIP",
            TrickCode.BFLB => "WAKE BACKFLIP 180",
            TrickCode.TO   => "TOE 360",
            TrickCode.TWB  => "TOE WAKE BACK",
            TrickCode.TS   => "TOE SLIDE",
            TrickCode.TB   => "TOE BACK 180",
            TrickCode.TF   => "TOE FRONT 180",
            TrickCode.TBB  => "TOE BACK 360",
            TrickCode.TWF  => "TOE WAKE FRONT",
            TrickCode.TWO  => "TOE WAKE 360",
            TrickCode.TWBB => "TOE WAKE BACK 360",
            _ => c.ToString()
        };

        public static int SetupTrickKmhIdx
        {
            get
            {
                float v = PlayerPrefs.GetFloat(TRICK_KMH_PREF, 31f);
                for (int i = 0; i < TRICK_KMH.Length; i++) if (Mathf.Abs(TRICK_KMH[i] - v) < 0.01f) return i;
                return 3;
            }
        }
        public static int SetupTrickRopeIdx
        {
            get
            {
                float v = PlayerPrefs.GetFloat(TRICK_ROPE_PREF, 12.5f);
                for (int i = 0; i < TRICK_ROPE_M.Length; i++) if (Mathf.Abs(TRICK_ROPE_M[i] - v) < 0.01f) return i;
                return 2;
            }
        }
        public static void SaveTrickSetup(int kmhIdx, int ropeIdx)
        {
            kmhIdx = Mathf.Clamp(kmhIdx, 0, TRICK_KMH.Length - 1);
            ropeIdx = Mathf.Clamp(ropeIdx, 0, TRICK_ROPE_M.Length - 1);
            PlayerPrefs.SetFloat(TRICK_KMH_PREF, TRICK_KMH[kmhIdx]);
            PlayerPrefs.SetFloat(TRICK_ROPE_PREF, TRICK_ROPE_M[ropeIdx]);
            PlayerPrefs.Save();
        }

        public void ToggleTrickMode()
        {
            if (jumpMode) ToggleJumpMode();
            ChallengeCancel();
            trickMode = !trickMode;
            SetTrickGear(trickMode);
            if (trickMode) BeginTrickRound();
            else { tphase = TPhase.Off; HideTrickBuoys(); SkipToSetup(); }
        }

        public void BeginTrickRound()
        {
            ChallengeCancel();
            trickMode = true;
            SetTrickGear(true);
            trickBoatKmh = TRICK_KMH[SetupTrickKmhIdx];
            trickRopeM = TRICK_ROPE_M[SetupTrickRopeIdx];
            trickPass = 1;
            trickClock = TRICK_PASS_SECONDS;
            trickScore = trickPass1Score = trickPass2Score = 0;
            trickRoundOver = false;
            trickRoundAssisted = autopilot || DeepLinkRun;   // jump-control v3/v3b: latch per round; ?at= runs are assisted
            trickUsed.Clear(); trickSeq1.Clear(); trickSeq2.Clear();
            ResetTrickState();
            W3TrickBeginRound();   // Wave 3 round state only
            passDir = StartDir;
            StartTrickPassAtEntry(passDir, 1);
            AccountsTrickBegin();   // hold item 11
        }

        /// <summary>Pause → RESTART PASS. Same pass number, that pass's start direction, via the staged entry placement.</summary>
        public void RestartTrickPass()
        {
            if (!trickMode) return;
            int pass = trickPass <= 1 ? 1 : trickPass;
            if (pass <= 1)
            {
                trickScore = trickPass1Score = trickPass2Score = 0;
                trickUsed.Clear(); trickSeq1.Clear(); trickSeq2.Clear();
                trickRoundOver = false;
                trickRoundAssisted = autopilot || DeepLinkRun;   // jump-control v3/v3b: restarting pass 1 restarts the round
            }
            int dir = SkiView.Logic.PassRestart.TrickPassDirection(pass, StartDir);
            StartTrickPassAtEntry(dir, pass);
            if (pass <= 1) AccountsTrickBegin();   // hold item 11: a restarted round is a new run
            else SkiView.Accounts.SvRuns.Cancel();   // a restarted pass 2 can't be re-scored cleanly: not submitted
        }

        void StartTrickPassAtEntry(int dir, int passNum)
        {
            if (path == null || path.Count == 0) return;
            DropReset();
            passDir = dir == 0 ? 1 : dir;
            trickPass = passNum;
            trickClock = TRICK_PASS_SECONDS;
            ResetTrickState();
            W3TrickBeginPass();   // Wave 3 pass state only (IWWF 9.19 basic-before-reverse is per pass)
#if SKIVIEW_W3_CLINICS_COACH
            SkiViewMicroCoach.BeginRun(SkiViewMicroCoach.Discipline.Trick); SkiViewClinicJT.BeginTrickPass();   // W3-11 / W3-13
#endif
            tphase = TPhase.Armed;
            mode = Mode.Trick;
            turnaround = false; skipTurn = false; spinSink = false; spinCall = false;
            actionT = 0f; throttle = 1f;
            sim.Recover();
            sim.ropeM = trickRopeM;
            ropeTarget = trickRopeM;
            sim.theta = 0.06f; sim.omega = 0f; sim.lean = 0f;

            // Place boat on plane 128 m before course center so skier moves immediately into the orange trick buoys!
            boatS = path.FindS(passDir, -128f);
            boatPos = path.Position(boatS);
            boatFwd = path.Tangent(boatS);
            prevHeading = Heading(boatFwd);
            PlaceSkier();
            float spd = trickBoatKmh / 3.6f;
            skierPrev = skierPos - boatFwd * (spd * FIXED);
            skierVel = boatFwd * spd;
            headPrev = float.NaN; headRate = 0f; wakeN = 0; skiN = 0; lastRopeT = -1f;
            snapCamNext = true;
            if (rig != null) rig.ResetSmoothing();
            PlaceTrickBuoys(passDir);
            banner = $"TRICK PASS {passNum} OF 2 · PRESS Q/E SPIN · W BACKFLIP · F FRONTFLIP · SPACE POP";
            bannerT = 3.6f;
        }

        void ResetTrickState()
        {
            SkiViewEvents.AbortOpen(SkiViewEventSrc.Trick, sim != null ? sim.ropeIndex : 0);   // SkiViewEvents v2 (observe-only): trick air reset closes an open Takeoff
            trickStance = TrickStance.Front;
            trickYaw = trickYawStart = trickYawGoal = 0f;
            trickFlipPitch = trickFlipGoal = 0f;
            trickAirY = trickAirV = 0f;
            trickAnimT = trickAnimDur = 0f;
            trickAnimating = false;
            trickLast = null; trickLastHadRev = false;
            trickNextPassT = 0f;
            trickPendingAction = null;
            trickToeHandsFree = false; if (rig != null) { rig.toeHandsFree125 = false; rig.trickAirborne125 = false; }   // r6b7 B1
        }

        public void CloseTrickResults()
        {
            tphase = TPhase.Off;
            trickToeHandsFree = false; if (rig != null) { rig.toeHandsFree125 = false; rig.trickOn125 = rig.trickAirborne125 = false; }
            HideTrickBuoys();
            if (trickMode) { trickMode = false; SetTrickGear(false); }
        }

        public void SetTrickGear(bool on)
        {
            bool wasOn210b = TrickGearOn;   // jumptrick-210b
            TrickGearOn = on;
            ApplyTrickSki(on);
            if (!on) { HideTrickBuoys(); trickToeHandsFree = false; if (rig != null) { rig.toeHandsFree125 = false; rig.trickOn125 = rig.trickAirborne125 = false; } }
            if (wasOn210b && !on) ResetJumpTrickState210b();   // jumptrick-210b (a): leaving trick mode
        }

        int trickSkiStyledK = -1;
        int jumpSkiStyledK = -1;
        bool prewarmedGear;
        static readonly System.Collections.Generic.List<Object> prewarmPinnedRefs = new System.Collections.Generic.List<Object>(32);
        static void PinPrewarmRef(Object o) { if (o != null && !prewarmPinnedRefs.Contains(o)) prewarmPinnedRefs.Add(o); }

        void PrewarmTrickAndJumpGear()
        {
            if (prewarmedGear || ski == null) return;
            prewarmedGear = true;
            ApplyTrickSki(true);
            ApplyTrickSki(false);
            EnsureTrickBuoys();
            HideTrickBuoys();
            BuildJumpBuoys();
            if (jbRoot != null) jbRoot.SetActive(false);
            NormalizeJumpGear();
            ApplyJumpSkis();
            SetHair125(true); SetGear125(true);
            SetHair125(false); SetGear125(false);
            SetTrickGear(true); SetTrickGear(false);
            if (!jumpMode) { SetJumpGear(true); FixRampVisualHeight(); JumpGeometry(); SetJumpGear(false); }
            SkiViewW2M3Fix.Prewarm(skier);
            if (!trickMode && !jumpMode) { ApplyTrickSki(false); if (ski != null) ski.gameObject.SetActive(true); }
            if (solidRends == null) solidRends = Object.FindObjectsByType<Renderer>(FindObjectsSortMode.None);
        }

        void ApplyTrickSki(bool on)
        {
            if (ski == null) return;
            var ts = ski.Find("TrickSki_V1");
            if (on)
            {
                foreach (var n in new[] { "SkiBody", "Fin", "FinWing", "FinBlock", "SlalomSki_V2", "SlalomSki_V3_ToePlate", "SlalomSki_V3_DoubleBoot" })
                { var x = ski.Find(n); if (x != null) x.gameObject.SetActive(false); }
                foreach (var bn in new[] { "FrontBoot", "RearBoot" })
                { var b = ski.Find(bn); if (b != null) foreach (var r in b.GetComponentsInChildren<Renderer>(true)) r.enabled = false; }
                if (ts == null)
                {
                    var pf = Resources.Load<GameObject>("Skis/TrickSki_V1"); PinPrewarmRef(pf);
                    if (pf != null)
                    {
                        ts = Object.Instantiate(pf, ski, false).transform;
                        ts.name = "TrickSki_V1";
                        ts.localPosition = new Vector3(0f, 0.025f, 0.56f);   // w3dev2: +2.5 cm ride height so the deck + rail sit on the water surface (Justin w3dev1 HOLD)
                        ts.localRotation = Quaternion.identity;
                        ts.localScale = pf.transform.localScale; // w3dev1: keep the prefab root's own scale (Nora's W2F TrickSki FBX root carries 100x over the cm file unit); Vector3.one shrank the ski + bindings to 1/100
                        if (ts.GetComponent<LODGroup>() == null) { var l0 = new System.Collections.Generic.List<Renderer>(); var l1 = new System.Collections.Generic.List<Renderer>(); var l2 = new System.Collections.Generic.List<Renderer>();   // w3dev1: W2F has _LOD2, no LODGroup -> all 3 LODs drew stacked
                            foreach (var lr in ts.GetComponentsInChildren<Renderer>(true)) { if (lr.name.EndsWith("_LOD0")) l0.Add(lr); else if (lr.name.EndsWith("_LOD1")) l1.Add(lr); else if (lr.name.EndsWith("_LOD2")) l2.Add(lr); }
                            if (l1.Count + l2.Count > 0) { var lg = ts.gameObject.AddComponent<LODGroup>(); lg.SetLODs(new[] { new LOD(0.25f, l0.ToArray()), new LOD(0.08f, l1.ToArray()), new LOD(0.01f, l2.ToArray()) }); lg.RecalculateBounds(); } }
                        { var b0 = ts.Find("TrickSki_V1_LOD0"); var r0 = b0 != null ? b0.GetComponent<Renderer>() : null; Debug.Log("[SkiView] w3dev1 trickski scale=" + ts.localScale.x.ToString("0.###") + " lossy=" + ts.lossyScale.x.ToString("0.###") + " lod0 size=" + (r0 != null ? r0.bounds.size.ToString("0.000") : "-") + " lodgroup=" + (ts.GetComponent<LODGroup>() != null)); }
                    }
                }
                if (ts != null)
                {
                    ts.gameObject.SetActive(true);
                    // r6b6: binding visual — Double Boot shows rear boot shell; Rear Toe Strap keeps it hidden (toe strap only)
                    { var rb = ski.Find("RearBoot"); if (rb != null) foreach (var r in rb.GetComponentsInChildren<Renderer>(true)) r.enabled = SetupTrickBind == 1; }
                    // skis-runsetup: the trick FBX carries its own rear hardware - rear toe strap (toe-hold) or rear boot (double boot)
                    foreach (var r in ts.GetComponentsInChildren<Renderer>(true))
                    {
                        if (r.name.StartsWith("TrickRearToeStrap")) r.enabled = SetupTrickBind == 0;
                        else if (r.name.StartsWith("TrickRearBoot")) r.enabled = SetupTrickBind == 1 && ski.Find("RearBoot") == null; // rig rear boot wins if present
                    }
                    int k = SetupTrickSki;
                    if (trickSkiStyledK != k)
                    {
                        trickSkiStyledK = k;
                        var alb = Resources.Load<Texture2D>("Skis/TrickV2/trick_" + k + "_albedo"); PinPrewarmRef(alb);
                        var nrm = Resources.Load<Texture2D>("Skis/TrickV2/trick_" + k + "_normal"); PinPrewarmRef(nrm);
                        var ms = Resources.Load<Texture2D>("Skis/TrickV2/trick_" + k + "_ms"); PinPrewarmRef(ms);
                        var coat = Resources.Load<Material>("Materials125/ClearCoatSki125"); PinPrewarmRef(coat);
                        string vkey = "trick_ski_" + k;
                        foreach (var r in ts.GetComponentsInChildren<Renderer>(true))
                        {
                            if (!(r is MeshRenderer || r is SkinnedMeshRenderer)) continue;
                            if (SprayPart211(r)) continue;
                            string rn = r.name.ToLowerInvariant();
                            if (rn.Contains("boot") || rn.Contains("bind") || rn.Contains("strap")) continue;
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
                }
            }
            else
            {
                if (ts != null) ts.gameObject.SetActive(false);
                ApplySki(SetupSki);
            }
        }

        void PlaceTrickBuoys(int dir)
        {
            EnsureTrickBuoys();
            if (path == null) return;
            Vector3 cf = path.CourseFwd(dir);
            Vector3 right = Vector3.Cross(Vector3.up, cf);
            // -115 m along course direction (13 m ahead of -128 m start so boat & skier cross right between them!)
            Vector3 center = -cf * 115f;
            if (trickBuoyL != null) { trickBuoyL.transform.position = center - right * 11f + Vector3.up * 0.14f; trickBuoyL.SetActive(true); }
            if (trickBuoyR != null) { trickBuoyR.transform.position = center + right * 11f + Vector3.up * 0.14f; trickBuoyR.SetActive(true); }
        }

        void EnsureTrickBuoys()
        {
            if (trickBuoyL != null && trickBuoyR != null) return;
            var sh = Shader.Find("Universal Render Pipeline/Lit") ?? Shader.Find("Standard");
            var mat = new Material(sh) { color = new Color(0.96f, 0.44f, 0.08f) };
            mat.SetColor("_BaseColor", new Color(0.96f, 0.44f, 0.08f));
            mat.SetFloat("_Smoothness", 0.65f);
            GameObject Make(string nm)
            {
                var g = GameObject.CreatePrimitive(PrimitiveType.Sphere);
                g.name = nm;
                var col = g.GetComponent<Collider>(); if (col != null) Object.Destroy(col);
                g.transform.localScale = new Vector3(0.46f, 0.34f, 0.46f);
                g.GetComponent<Renderer>().sharedMaterial = mat;
                g.SetActive(false);
                return g;
            }
            if (trickBuoyL == null) trickBuoyL = Make("TrickEntryBuoyL");
            if (trickBuoyR == null) trickBuoyR = Make("TrickEntryBuoyR");
        }

        void HideTrickBuoys()
        {
            if (trickBuoyL != null) trickBuoyL.SetActive(false);
            if (trickBuoyR != null) trickBuoyR.SetActive(false);
        }

        /// <summary>Called every Update() frame so GetKeyDown is never missed between FixedStep ticks.</summary>
        void LatchTrickKeys()
        {
            if (!trickMode || (SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false)) return;
            if (tphase == TPhase.Results) return;
            if (W3.TrickKeys) W3KeysLatch();   // Wave 3 (w3_trick_keys): latch the remapped chords/spin chain (keys free of every store binding) for TrickStep; store keys below unchanged
            if (Input.GetKeyDown(KeyCode.Z) || Input.GetKeyDown(KeyCode.X) || Input.GetKeyDown(KeyCode.Alpha1)) trickPendingAction = "slide";
            else if (Input.GetKeyDown(KeyCode.Q)) trickPendingAction = "spinL";
            else if (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Alpha2)) trickPendingAction = "spinR";
            else if (Input.GetKeyDown(KeyCode.Alpha3)) trickPendingAction = "spin360";
            else if (Input.GetKeyDown(KeyCode.Alpha4)) trickPendingAction = "wake360";
            else if (Input.GetKeyDown(KeyCode.Alpha8)) trickPendingAction = "wake540";
            else if (Input.GetKeyDown(KeyCode.W) || Input.GetKeyDown(KeyCode.UpArrow) || Input.GetKeyDown(KeyCode.Alpha5)) trickPendingAction = "backflip";
            else if (Input.GetKeyDown(KeyCode.F) || Input.GetKeyDown(KeyCode.Alpha6)) trickPendingAction = "frontflip";
            else if (Input.GetKeyDown(KeyCode.Alpha7)) trickPendingAction = "flip180";
            else if (Input.GetKeyDown(KeyCode.R)) trickPendingAction = "reverse";
            else if (Input.GetKeyDown(KeyCode.T)) trickPendingAction = "toe360";
            else if (Input.GetKeyDown(KeyCode.Y)) trickPendingAction = "toeWakeBack";
            else if (Input.GetKeyDown(KeyCode.Space)) { if (W2PopBuffered()) return; trickPendingAction = "pop"; }   // Sol W2 (w2_touch_buffer): early pop buffered 80 ms
        }

        /// <summary>Clickable HUD Trick Controls Deck entry point (works for mouse, touch, and automated playtests).</summary>
        public void TriggerTrickAction(string actionId)
        {
            if (!trickMode || tphase == TPhase.Results) return;
            if (mode != Mode.Trick && tphase != TPhase.PassDone)
            {
                mode = Mode.Trick;
                if (tphase == TPhase.Off) tphase = TPhase.Armed;
            }
            if (actionId == "pop" && W2PopBuffered()) return;   // Sol W2 (w2_touch_buffer): deck/touch pop buffered like Space
            trickPendingAction = actionId;
        }

        void TrickBoatAndTrigger(float dt, bool onLine, int dir)
        {
            if (!trickMode) return;
            if (tphase == TPhase.PassDone)
            {
                trickNextPassT -= dt;
                if (trickNextPassT <= 0f)
                {
                    if (trickPass < TRICK_PASSES && !trickRoundOver) StartTrickPassAtEntry(-passDir, 2);
                    else { tphase = TPhase.Results; mode = Mode.Turn; }
                }
                return;
            }
            float prog = path.Progress(boatS);
            if (mode == Mode.Trick && tphase == TPhase.Armed && onLine && prog >= -115f)
            {
                tphase = TPhase.Active;
                banner = $"PASS {trickPass} CLOCK RUNNING · 20.0 S"; bannerT = 2.0f;
            }
        }

        bool NearWake => Mathf.Abs(sim.theta) < 0.34f || trickAirY > 0.05f;
        /// <summary>Sol W2 (w2_touch_buffer): true when an early pop was buffered instead of executed (flag ON, outside the store NearWake window).</summary>
        bool W2PopBuffered()
        {
            if (!SkiFeatureFlags.W2TouchBuffer || carveInput == null || NearWake) return false;
            carveInput.BufferTrickPop();
            return true;
        }
        // jumptrick-211: trick lane half-width (rad, unchanged value) and the trick carve lean, from FOOTAGE-MEASUREMENTS.md (Abelson, Lang, Ross):
        // 16-25 deg, reaching it in 0.10-0.20 s, held while the edge is held, standing up in ~0.3 s on release. TUNING PLACEHOLDERS.
        const float TRICK_LANE_RAD = 0.78f;
        const float TL_MIN_DEG = 16f, TL_MAX_DEG = 24f;   // lean while edging: light carve -> hard carve
        const float TL_ATTACK_S = 0.05f;                   // time constant toward the edged lean (90% in ~0.12 s)
        const float TL_RELEASE_S = 0.10f;                  // time constant back to upright on release (within 5 deg in ~0.15-0.3 s)
        // jumptrick-210b (b): on toe-hold (trickToeHandsFree, set by StartTrickAnim for the toe trick codes) pros stay near upright: cap 10 deg,
        // reached at TL_TOE_CAP_RATE_DEG from a larger carve lean (24 -> 10 deg in ~35 ms). TUNING PLACEHOLDERS.
        const float TL_TOE_MAX_DEG = 10f, TL_TOE_CAP_RATE_DEG = 400f;
        float trickSteer211;                               // signed trick steer of the last step (+ = A / left)

        void TrickStep(float dt)
        {
            // Smooth carving across the wake on trick ski
            if (autopilot) trickRoundAssisted = true;   // jump-control v3: autopilot at any point of the round
            float steer = autopilot ? Mathf.Sin(simTime * 1.45f) * 0.68f : steerInput;
            sim.Step(dt, steer * 0.78f, 0.72f);
            trickSteer211 = steer;
            if (Mathf.Abs(sim.theta) > TRICK_LANE_RAD)
            {
                sim.theta = Mathf.Clamp(sim.theta, -TRICK_LANE_RAD, TRICK_LANE_RAD);
                // jumptrick-211: the lane edge is a wall, so drop the swing speed into it (SkierSim does the same at its own 1.62 rad limit).
                // Before, omega kept growing while the position was pinned and a reversal sat frozen ~0.6 s unwinding it.
                if (sim.theta * sim.omega > 0f) sim.omega = 0f;
            }
            skierPrev = skierPos;
            PlaceSkier();
            KeepSkierOnWater();
            skierVel = (skierPos - skierPrev) / dt;
            UpdateHeadRate(dt);   // jumptrick-211: feed the turn rate in trick mode (it stayed at the 0 set in StartTrick, so the carve term was dead)

            // Ballistic vertical wake pop / aerial flip arc
            if (W3.TrickCrestAir) W3DeckAirStep(dt); else   // Wave 3 (w3_trick_crest_air): crest window + W3 parabola replace the store ballistic (trickAirY = w3AirY)
            if (trickAirY > 0f || trickAirV > 0f)
            {
                float prevY = trickAirY;
                trickAirY += trickAirV * dt;
                trickAirV -= 9.81f * dt;
                if (trickAirY <= 0f)
                {
                    trickAirY = 0f;
                    float impactV = Mathf.Abs(trickAirV);
                    trickAirV = 0f;
                    SkiViewEvents.Emit(SkiViewEventKind.Land, SkiViewEventSrc.Trick, 0, 0, sim.ropeIndex, -1, impactV);   // SkiViewEvents (observe-only)
                    if (prevY > 0.05f && impactV > 1.8f)
                    {
                        Vector3 sp = skierPos; sp.y = 0.03f;
                        EmitBurst(plowSpray, sp, 42, skierVel * 0.45f, 2.4f, 1.0f, 3.0f, 1.05f, fxRnd);
                        if (crashDrops != null) EmitBurst(crashDrops, sp, 55, skierVel * 0.5f, 2.8f, 1.4f, 3.8f, 0.85f, fxRnd);
                        splash[4] = new Vector4(sp.x, sp.z, simTime, 0.65f);
                    }
                }
            }
            // A store hop peaks under 2 m. A stuck height near 6 m left the entry skier standing in the sky.
            if (trickAirY > 2.2f || float.IsNaN(trickAirY) || float.IsInfinity(trickAirY))
            {
                trickAirY = 0f;
                trickAirV = 0f;
            }

#if SKIVIEW_W3_CLINICS_COACH
            SkiViewClinicJT.TickTrick(dt, trickAirY);   // W3-13 0 B
#endif
            if (tphase == TPhase.PassDone) return;

            // Sol W2 (w2_touch_buffer): a buffered pop fires when NearWake opens within 80 ms, else expires (TickAndConsumeTrickPop)
            if (SkiFeatureFlags.W2TouchBuffer && carveInput != null && carveInput.TrickPopBufferRemaining > 0f
                && carveInput.TickAndConsumeTrickPop(dt, NearWake) && string.IsNullOrEmpty(trickPendingAction)) trickPendingAction = "pop";
            if (W3DeckEngine) ReadTrickInput(dt);   // Wave 3 store port (w3_trick_crest_air / w3_trick_keys): w3AirDt + latched keys, after the air step (main order)
            // Process queued player or autopilot trick action
            if (autopilot && !trickAnimating && tphase == TPhase.Active && string.IsNullOrEmpty(trickPendingAction))
            {
                string[] demo = { "spinL", "backflip", "spin360", "frontflip", "flip180", "wake540", "slide", "reverse" };
                trickPendingAction = demo[(trickSeq1.Count + trickSeq2.Count) % demo.Length];
            }

            if (!string.IsNullOrEmpty(trickPendingAction))
            {
                string act = trickPendingAction;
                trickPendingAction = null;
                if (W3DeckEngine) W3DeckAction(act); else   // Wave 3 store port: deck action -> W3 spin engine (BeginSpin's first statement is the v3.4 gate)
                ExecuteTrickAction(act);
            }
            if (W3DeckEngine) W3DeckAdvance(dt);   // Wave 3 store port: AdvanceTrickSpin (hang-synced air rate / 420 surface, credit on the water), slide hold
            if (W3.TrickRules) W3PendingStep(dt);   // Wave 3 IWWF 9.16-9.17 confirm window

            // Active 20.00 s pass timer
            if (tphase == TPhase.Active)
            {
                trickClock -= dt;
                if (trickClock <= 0f && !(W3.TrickRules && W3TrickHoldAtHorn()))   // Wave 3 (w3_trick_rules): 9.15 airborne at horn, 9.17 hold
                {
                    trickClock = 0f;
                    FinishTrickPass(fell: false);
                    return;
                }
            }

            // Advance 3D trick spin & aerial flip animation
            if (trickAnimating)
            {
                trickAnimT += dt;
                float u = Mathf.Clamp01(trickAnimT / Mathf.Max(0.1f, trickAnimDur));
                float s = u * u * (3f - 2f * u);
                trickYaw = Mathf.Lerp(trickYawStart, trickYawGoal, s);
                trickFlipPitch = trickFlipGoal * s;
                if (u >= 1f)
                {
                    trickAnimating = false;
                    trickYaw = NormalizeTrickYaw(trickYawGoal);
                    trickFlipPitch = 0f;
                    bool wasAerial = Mathf.Abs(trickFlipGoal) > 1f;
                    trickFlipGoal = 0f;
                    // r6b6: wake tricks must land aligned (within 30 deg of fore/aft) to be credited; surface spins credit cleanly
                    float yawErr = Mathf.Abs(Mathf.DeltaAngle(trickYaw, Mathf.Round(trickYaw / 180f) * 180f));
                    if (!wasAerial || yawErr <= 30f) CreditTrick(trickAnimCode, trickAnimRev);
                    trickToeHandsFree = false; if (rig != null) rig.toeHandsFree125 = false;
                }
            }
        }

        static float NormalizeTrickYaw(float deg)
        {
            deg %= 360f;
            if (deg < 0f) deg += 360f;
            return deg;
        }

        void LaunchWakePop(float upVel)
        {
#if SKIVIEW_W3_CLINICS_COACH
            SkiViewClinicJT.OnTrickPop(Mathf.Abs(sim.theta), false);   // W3-13
#endif
            bool evGround = trickAirY <= 0f && trickAirV <= 0f;   // SkiViewEvents (observe-only): on the surface before this pop
            float wakeBonus = Mathf.Abs(sim.theta) < 0.28f ? 1.12f : 1.0f;
            trickAirV = Mathf.Max(trickAirV, upVel * wakeBonus);
            if (trickAirY < 0.02f) trickAirY = 0.02f;
            SkiViewEvents.Emit(SkiViewEventKind.WakePop, SkiViewEventSrc.Trick, 0, 0, sim.ropeIndex, -1, upVel * wakeBonus);   // SkiViewEvents (observe-only)
            if (evGround) SkiViewEvents.Emit(SkiViewEventKind.Takeoff, SkiViewEventSrc.Trick, 0, 0, sim.ropeIndex, -1, upVel * wakeBonus);
            Vector3 sp = skierPos; sp.y = 0.04f;
            EmitBurst(plowSpray, sp, 34, skierVel * 0.4f, 2.0f, 1.2f, 2.8f, 0.95f, fxRnd);
        }

        void ExecuteTrickAction(string act)
        {
            // Pure wake hop allowed before or during tricks
            if (act == "pop" && !trickAnimating)
            {
                if (tphase == TPhase.Armed) tphase = TPhase.Active;
                LaunchWakePop(4.55f);
                banner = NearWake ? "WAKE POP! · PRESS W BACKFLIP / F FRONTFLIP / 3 360" : "HOP! · CUT ACROSS WAKES FOR BIGGER AIR";
                bannerT = 1.6f;
                return;
            }
            if (trickAnimating) return;
            if (tphase == TPhase.Armed) tphase = TPhase.Active;
            if (tphase != TPhase.Active) return;

            bool wake = NearWake;
            switch (act)
            {
                case "slide":
                {
                    float to = trickStance == TrickStance.SlideLeft ? 0f : 90f;
                    trickStance = to > 45f ? TrickStance.SlideLeft : TrickStance.Front;
                    StartTrickAnim(TrickCode.S, false, to - trickYaw, 0f, 0.46f);
                    break;
                }
                case "spinL":
                case "spinR":
                {
                    float dirSgn = act == "spinL" ? -1f : 1f;
                    if (trickStance == TrickStance.SlideLeft || trickStance == TrickStance.SlideRight)
                    {
                        trickStance = TrickStance.Front;
                        StartTrickAnim(TrickCode.S, false, -trickYaw, 0f, 0.44f);
                    }
                    else if (trickStance == TrickStance.Front)
                    {
                        trickStance = TrickStance.Back;
                        if (wake) LaunchWakePop(3.9f);
                        StartTrickAnim(wake ? TrickCode.WB : TrickCode.B, dirSgn < 0f, dirSgn * 180f, 0f, 0.56f);
                    }
                    else
                    {
                        trickStance = TrickStance.Front;
                        if (wake) LaunchWakePop(3.9f);
                        StartTrickAnim(wake ? TrickCode.WF : TrickCode.F, dirSgn < 0f, dirSgn * 180f, 0f, 0.56f);
                    }
                    break;
                }
                case "spin360":
                {
                    bool fromBack = trickStance == TrickStance.Back;
                    if (wake) LaunchWakePop(4.45f);
                    var code = wake ? (fromBack ? TrickCode.WBB : TrickCode.WO) : (fromBack ? TrickCode.BB : TrickCode.O);
                    StartTrickAnim(code, false, 360f, 0f, 0.78f);
                    break;
                }
                case "wake360":
                {
                    bool fromBack = trickStance == TrickStance.Back;
                    LaunchWakePop(4.85f);
                    StartTrickAnim(fromBack ? TrickCode.WBB : TrickCode.WO, false, 360f, 0f, 0.82f);
                    break;
                }
                case "wake540":
                {
                    LaunchWakePop(5.35f);
                    trickStance = trickStance == TrickStance.Front ? TrickStance.Back : TrickStance.Front;
                    StartTrickAnim(TrickCode.W5B, false, 540f, 0f, 0.96f);
                    break;
                }
                case "backflip":
                {
                    LaunchWakePop(5.65f);
                    StartTrickAnim(TrickCode.BFL, false, 0f, -360f, 0.94f);
                    break;
                }
                case "frontflip":
                {
                    LaunchWakePop(5.85f);
                    StartTrickAnim(TrickCode.FFL, false, 0f, 360f, 0.98f);
                    break;
                }
                case "flip180":
                {
                    LaunchWakePop(5.80f);
                    trickStance = trickStance == TrickStance.Front ? TrickStance.Back : TrickStance.Front;
                    StartTrickAnim(TrickCode.BFLB, false, 180f, -360f, 0.98f);
                    break;
                }
                case "toe360":
                {
                    // Pro Tour toe-hold 360: rear toe strap, both arms free for balance (IWWF TO · 200)
                    if (wake) LaunchWakePop(3.6f);
                    StartTrickAnim(TrickCode.TO, false, 360f, 0f, 0.88f);
                    break;
                }
                case "toeWakeBack":
                {
                    LaunchWakePop(4.6f);
                    StartTrickAnim(TrickCode.TWB, false, -180f, 0f, 0.82f);
                    break;
                }
                case "reverse":
                {
                    if (trickLast == null || trickLastHadRev)
                    {
                        banner = "DO A SPIN OR FLIP FIRST, THEN PRESS R FOR REVERSE";
                        bannerT = 1.6f;
                        return;
                    }
                    var c = trickLast.Value;
                    float dy = (c == TrickCode.O || c == TrickCode.BB || c == TrickCode.WO || c == TrickCode.WBB) ? -360f
                             : (c == TrickCode.W5B) ? -540f
                             : (c == TrickCode.BFL || c == TrickCode.FFL) ? 0f
                             : (c == TrickCode.BFLB) ? -180f : -180f;
                    float dp = c == TrickCode.BFL ? -360f : c == TrickCode.FFL ? 360f : c == TrickCode.BFLB ? -360f : 0f;
                    if (dp != 0f || c == TrickCode.WO || c == TrickCode.WBB || c == TrickCode.W5B || c == TrickCode.WB || c == TrickCode.WF)
                        LaunchWakePop(dp != 0f ? 5.70f : 4.45f);
                    if (Mathf.Abs(dy) == 180f || Mathf.Abs(dy) == 540f)
                        trickStance = trickStance == TrickStance.Front ? TrickStance.Back : TrickStance.Front;
                    StartTrickAnim(c, true, dy, dp, dp != 0f ? 0.96f : 0.68f);
                    break;
                }
            }
        }

        void StartTrickAnim(TrickCode c, bool rev, float deltaYaw, float deltaFlipPitch, float dur)
        {
            trickAnimCode = c;
            trickAnimRev = rev;
            trickToeHandsFree = c == TrickCode.TO || c == TrickCode.TWB || c == TrickCode.TS || c == TrickCode.TB || c == TrickCode.TF || c == TrickCode.TBB || c == TrickCode.TWF || c == TrickCode.TWO || c == TrickCode.TWBB;
            if (rig != null) rig.toeHandsFree125 = trickToeHandsFree;
            trickYawStart = trickYaw;
            trickYawGoal = trickYaw + deltaYaw;
            trickFlipPitch = 0f;
            trickFlipGoal = deltaFlipPitch;
            trickAnimT = 0f;
            trickAnimDur = dur;
            trickAnimating = true;
            SkiAudio.Instance?.UiConfirm();
        }

        void CreditTrick(TrickCode c, bool rev)
        {
#if SKIVIEW_W3_CLINICS_COACH
            if (!W3DeckEngine) SkiViewClinicJT.OnTrickLanded((int)c, rev, SkiViewClinicJT.IsWakeCode((int)c), true, float.NaN);   // W3-13 store engine (credit is called only when aligned, Trick.cs:556)
#endif
            if (W3.TrickRules && !W3DeckEngine) { W3DeckStoreCredit(c, rev); return; }   // Wave 3 (w3_trick_rules) on the store deck engine: IWWF 9.15-9.22
            string key = rev ? "R" + c : c.ToString();
            int pts = ChartPoints(c);
            bool repeat = !trickUsed.Add(key);
            AccountsTrickCredited(key, repeat);   // hold item 11: trick timing in the run log
            var seq = trickPass == 1 ? trickSeq1 : trickSeq2;
            if (repeat)
            {
                seq.Add($"{key}(RPT)");
                banner = $"{(rev ? "REV " : "")}{TrickDisplayName(c)} · REPEAT (0 PTS)";
                bannerT = 1.8f;
            }
            else
            {
                trickScore += pts;
                if (trickPass == 1) trickPass1Score += pts; else trickPass2Score += pts;
                seq.Add($"{key}({pts})");
                banner = $"{(rev ? "REVERSE " : "")}{TrickDisplayName(c)}  +{pts} PTS  ·  TOTAL {trickScore}";
                bannerT = 2.2f;
            }
            trickLast = c;
            trickLastHadRev = rev;
        }

        void FinishTrickPass(bool fell)
        {
#if SKIVIEW_W3_CLINICS_COACH
            SkiViewClinicJT.OnTrickPassEnd(fell);   // W3-13
#endif
            trickAnimating = false;
            trickFlipPitch = 0f; trickFlipGoal = 0f;
            trickToeHandsFree = false; if (rig != null) { rig.toeHandsFree125 = false; rig.trickAirborne125 = false; }
            HideTrickBuoys();
            if (fell && W3.TrickRules) W3PendingOnFall();   // Wave 3 IWWF 9.17: a fall zeros a pending trick
            if (fell && trickPass == 1 && !W3.TrickRules)   // Wave 3 (w3_trick_rules): IWWF 9.08, Karthik 27 Nov 2026 - Pass 1 fall ends Pass 1 only
            {
                trickRoundOver = true;
                tphase = TPhase.Results;
                mode = Mode.Turn;
                banner = $"FALL IN PASS 1 · FINAL SCORE {trickScore} PTS";
                bannerT = 3.5f;
                AccountsTrickEnd(true);   // hold item 11
                return;
            }
            if (trickPass == 1)
            {
                tphase = TPhase.PassDone;
                trickNextPassT = 1.9f;
                banner = $"PASS 1 COMPLETE · {trickPass1Score} PTS · LINING UP PASS 2…";
                bannerT = 2.2f;
                if (fell) banner = "FALL · PASS 1 OVER · PASS 2 OPPOSITE";   // Wave 3 IWWF 9.08 (only reachable with w3_trick_rules)
            }
            else
            {
                tphase = TPhase.Results;
                mode = Mode.Turn;
                banner = $"TRICK ROUND COMPLETE · {trickScore} PTS";
                bannerT = 4.0f;
                AccountsTrickEnd(fell);   // hold item 11
            }
        }

        /// <summary>Poses the full #125 skier root + trick ski in 3D during Trick Mode (yaw spins, wake pop air, and 360° flips).</summary>
        bool TrickRootPose(Vector3 face, Vector3 pyl)
        {
            if (mode != Mode.Trick || skier == null) return false;
            Vector3 toBoat = pyl - skierPos; toBoat.y = 0f;
            if (toBoat.sqrMagnitude > 1e-4f) toBoat.Normalize(); else toBoat = boatFwd;
            Vector3 r = Vector3.Cross(Vector3.up, face);
            // jumptrick-211: the carve lean follows the commanded edge (positive steer swings the skier left, SkierSim.Lateral), not the rope
            // geometry, so it no longer holds the old side for ~0.3 s. Frame-rate independent (1 - exp(-dt / tau)); dt = 0 re-evaluations hold.
            float vl211 = lastVisT < 0f ? FIXED : Mathf.Clamp(simTime - lastVisT, 0f, 0.25f);
            float cmd211 = Mathf.Abs(trickSteer211) > 0.05f ? trickSteer211 : 0f;
            float carve211 = Mathf.Clamp01(Mathf.Abs(skierVel.magnitude * headRate) / (0.6f * 9.81f));
            float wantLean = trickAirY > 0.08f || cmd211 == 0f ? 0f
                : -Mathf.Sign(cmd211) * Mathf.Lerp(TL_MIN_DEG, TL_MAX_DEG, carve211) * Mathf.Min(1f, Mathf.Abs(cmd211) / 0.5f);
            if (trickToeHandsFree) wantLean = Mathf.Clamp(wantLean, -TL_TOE_MAX_DEG, TL_TOE_MAX_DEG);   // jumptrick-210b (b)
            if (vl211 > 0f) leanRightDeg += (wantLean - leanRightDeg) * (1f - Mathf.Exp(-vl211 / (cmd211 == 0f ? TL_RELEASE_S : TL_ATTACK_S)));
            if (trickToeHandsFree && vl211 > 0f)   // jumptrick-210b (b): pull a larger lean down to the toe-hold cap
                leanRightDeg = Mathf.MoveTowards(leanRightDeg, Mathf.Clamp(leanRightDeg, -TL_TOE_MAX_DEG, TL_TOE_MAX_DEG), TL_TOE_CAP_RATE_DEG * vl211);

            Quaternion baseHeading = Quaternion.LookRotation(face, Vector3.up);
            Quaternion carveRoll = Quaternion.Euler(3f, 0f, -leanRightDeg);
            Quaternion spinYaw = Quaternion.Euler(0f, trickYaw, 0f);
            Quaternion aerialFlip = Mathf.Abs(trickFlipPitch) > 0.01f ? Quaternion.Euler(trickFlipPitch, 0f, 0f) : Quaternion.identity;

            // Pivot aerial flips around the skier's center of mass (~0.92 m above ski) so backflips/frontflips rotate cleanly in mid-air!
            Quaternion rot = baseHeading * carveRoll * spinYaw * aerialFlip;
            Vector3 comLocal = new Vector3(0f, 0.92f, 0f);
            Vector3 pos = skierPos + Vector3.up * trickAirY;
            if (Mathf.Abs(trickFlipPitch) > 0.01f)
            {
                Quaternion noFlip = baseHeading * carveRoll * spinYaw;
                pos += (noFlip * comLocal) - (rot * comLocal);
            }
            skier.SetPositionAndRotation(pos, rot);
            return true;
        }

        void ApplyTrickYawPose()
        {
            // Keep TrickSki_V1 aligned cleanly under the skier's feet (3D spin/flip is now applied to the whole skier root in TrickRootPose!)
            if (!trickMode || ski == null) return;
        }

        public string TrickResultsSummary()
        {
            string s1 = trickSeq1.Count > 0 ? string.Join(" · ", trickSeq1) : "no scored tricks";
            string s2 = trickRoundOver ? "not skied (Pass 1 fall)" : (trickSeq2.Count > 0 ? string.Join(" · ", trickSeq2) : "no scored tricks");
            return $"Pass 1 ({trickPass1Score} pts): {s1}\nPass 2 ({trickPass2Score} pts): {s2}";
        }
    }
}
