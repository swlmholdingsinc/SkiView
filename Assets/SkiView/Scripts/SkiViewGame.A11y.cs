#if SKIVIEW_GAMEPAD_A11Y
using UnityEngine;
using SkiView.A11y;

namespace SkiView
{
    /// <summary>W3-09 input-injection bridge. Reads the pad once per frame and feeds the SAME entry points the keyboard uses
    /// (JumpPress / JumpArm / skipTurn / HighlightRope / ChooseRope) under the SAME guards as ReadInputAndStep. Never touches sim or rig.
    /// The one hook line in ReadInputAndStep calls A11ySteer just before steerInput is clamped.</summary>
    public partial class SkiViewGame
    {
        internal static readonly A11ySettings A11yCfg = new A11ySettings();
        internal static readonly A11yPad A11yPadState = new A11yPad();
        static A11yTouch a11yTouch; static bool a11yOn, a11yInit; static int a11yFrame = -1;
        static bool a11yAxX = true, a11yAxY = true, a11yAxDx = true, a11yAxDy = true;   // false once an axis turned out undefined in InputManager

        internal static bool A11yOn { get { A11yBoot(); return a11yOn; } }
        static void A11yBoot()
        {
            if (a11yInit) return;
            a11yInit = true;
            a11yOn = A11yFlag.Resolve(System.Environment.GetEnvironmentVariable("SKIVIEW_GAMEPAD_A11Y"), SkiViewArgs.Get("a11y"));
            if (a11yOn) A11yCfg.Load(new A11yPrefsUnity());
            Debug.Log("[SkiView] a11y flag=" + (a11yOn ? 1 : 0) + " touch=" + A11yCfg.TouchSens + " contrast=" + A11yCfg.Contrast + " (compiled SKIVIEW_GAMEPAD_A11Y; env SKIVIEW_GAMEPAD_A11Y < ?a11y=)");
        }

        static float A11yAxis(string name, ref bool ok)
        {
            if (!ok) return 0f;
            try { return Input.GetAxisRaw(name); }
            catch (System.ArgumentException) { ok = false; Debug.Log("[SkiView] a11y: InputManager axis " + name + " missing (see DIEGO-APPLY-W3-09.md), pad axis off"); return 0f; }
        }

        /// <summary>Polls the pad once per frame (first caller wins: game or UI). Legacy Input Manager: axes SkiPadX / SkiPadY / SkiPadDpadX / SkiPadDpadY,
        /// buttons JoystickButton0 A/Cross, 1 B/Circle, 3 Y/Triangle, 7 Start (XInput), 9 Options (DirectInput PS), 10 Start (Android).</summary>
        internal static void A11yPoll(bool menu)
        {
            if (a11yFrame == Time.frameCount) return;
            a11yFrame = Time.frameCount;
            bool start = Input.GetKey(KeyCode.JoystickButton7) || Input.GetKey(KeyCode.JoystickButton9) || Input.GetKey(KeyCode.JoystickButton10);
            A11yPadState.Step(menu, A11yAxis("SkiPadX", ref a11yAxX), A11yAxis("SkiPadDpadX", ref a11yAxDx), A11yAxis("SkiPadY", ref a11yAxY), A11yAxis("SkiPadDpadY", ref a11yAxDy),
                Input.GetKey(KeyCode.JoystickButton0), Input.GetKey(KeyCode.JoystickButton1), Input.GetKey(KeyCode.JoystickButton3), start, Time.unscaledDeltaTime);
        }

        /// <summary>Hook target. s = keys + touch + mouse as ReadInputAndStep built it; touch = its touch part. Flag off: returns s.</summary>
        float A11ySteer(float s, float touch, float dt)
        {
            if (!A11yOn) return s;
            bool menu = SkiView.UI.SkiViewUI.Instance?.MenuOpen ?? false;
            A11yPoll(menu);
            var p = A11yPadState;
            float shaped = a11yTouch.Step(touch, A11yCfg.TouchSens, dt);
            if (!menu && RopeChoiceOpen)
            {
                if (p.SideDir == 1) HighlightRope(false);
                if (p.SideDir == 2) HighlightRope(true);
                if (p.Action) ChooseRope(dropShorten);
                return A11yMath.Steer(s, touch, shaped, 0f);
            }
            if (p.Action && !menu && !trickMode)
            {
                if (mode == Mode.Jump) JumpPress();
                else if (jumpMode && mode == Mode.Turn) JumpArm();
            }
            if (p.Skip && mode == Mode.Turn) skipTurn = true;
            return A11yMath.Steer(s, touch, shaped, p.Steer);
        }
    }

    public partial class SkiViewGame
    {
        static readonly System.Collections.Generic.Dictionary<Renderer, Material> a11yOrigMat = new System.Collections.Generic.Dictionary<Renderer, Material>();
        static readonly int a11yBaseColor = Shader.PropertyToID("_BaseColor"), a11yColor = Shader.PropertyToID("_Color");
        readonly System.Collections.Generic.List<Renderer> a11yRends = new System.Collections.Generic.List<Renderer>(8);
        object a11yBuoyList; int a11yBuoyMode = -1, a11yBuoyCount = -1;

        /// <summary>High-contrast course buoys: turn balls neon yellow, gate / guide balls cyan, via a MaterialPropertyBlock (shared materials untouched).
        /// Contrast OFF clears the block (the live tournament orange). Re-applied only when the mode or the buoy set changes; steady state is 3 compares.</summary>
        internal void A11yBuoyTick()
        {
            int hcRow = A11yContrast.Row(A11yCfg.Contrast), n = buoyVis != null ? buoyVis.Count : 0;
            if (hcRow == a11yBuoyMode && ReferenceEquals(a11yBuoyList, buoyVis) && n == a11yBuoyCount) return;
            if (hcRow == 0 && a11yBuoyMode < 0) { a11yBuoyMode = 0; a11yBuoyList = buoyVis; a11yBuoyCount = n; return; }   // never touched: nothing to clear
            a11yBuoyMode = hcRow; a11yBuoyList = buoyVis; a11yBuoyCount = n;
            for (int i = 0; i < n; i++)
            {
                var v = buoyVis[i]; if (v == null || v.t == null) continue;
                uint c = v.turnIdx >= 0 ? A11yContrast.Buoy[1] : A11yContrast.BuoyAlt[1];
                var col = new Color(A11yContrast.R(c), A11yContrast.G(c), A11yContrast.B(c), A11yContrast.A(c));
                v.t.GetComponentsInChildren(true, a11yRends);
                string cKey = "a11y_" + SrpVariantMaterialCache.ColorKey(col);
                for (int k = 0; k < a11yRends.Count; k++)
                {
                    var rr = a11yRends[k]; if (rr == null) continue;
                    if (hcRow == 0) { if (a11yOrigMat.TryGetValue(rr, out var om) && om != null) rr.sharedMaterial = om; continue; }
                    if (!a11yOrigMat.ContainsKey(rr)) a11yOrigMat[rr] = SrpVariantMaterialCache.ResolveBase(rr.sharedMaterial);
                    var bm = a11yOrigMat[rr];
                    if (bm != null) rr.sharedMaterial = SrpVariantMaterialCache.GetOrCreate(bm, cKey, m => { if (m.HasProperty(a11yBaseColor)) m.SetColor(a11yBaseColor, col); if (m.HasProperty(a11yColor)) m.SetColor(a11yColor, col); });
                }
            }
        }
    }

    sealed class A11yPrefsUnity : IA11yPrefs
    {
        public bool Has(string k) => PlayerPrefs.HasKey(k);
        public int GetInt(string k, int d) => PlayerPrefs.GetInt(k, d);
        public float GetFloat(string k, float d) => PlayerPrefs.GetFloat(k, d);
        public void SetInt(string k, int v) => PlayerPrefs.SetInt(k, v);
        public void SetFloat(string k, float v) => PlayerPrefs.SetFloat(k, v);
    }
}
#endif
