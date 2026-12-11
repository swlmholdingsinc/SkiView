// FRAMEDUMP-DEV-210m3: Development-build / Editor-only in-game frame dump for Blake.
// Captures the active gameplay camera into a 2560x1440 RenderTexture (independent of window
// size, focus, or which desktop window is on top; SV-ENV-210m2-005). The WHOLE file is compiled
// out of Release players: no field, method, enum value or serialized data exists there.
// CamMode (SkiViewGame.cs:1033) and the 0.07 s close-chase smoothing are untouched.
// UI: Screen Space Overlay is NOT included (Camera.Render does not draw it). Camera-space /
// world-space UI parented to this camera would be, if any is assigned.
#if DEVELOPMENT_BUILD || UNITY_EDITOR
using System;
using System.Collections.Concurrent;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using UnityEngine;
using UnityEngine.Experimental.Rendering;
using UnityEngine.Rendering;

namespace SkiView
{
    public partial class SkiViewGame
    {
        // F9 toggles (F8 is the side cam; P/C/V/B/F3/Esc/Tab/Space/Enter/WASD/arrows/QERTYZXFL/1-8 are taken).
        public const KeyCode FRAMEDUMP211_KEY = KeyCode.F9;
        public const int FRAMEDUMP211_W = 2560, FRAMEDUMP211_H = 1440, FRAMEDUMP211_DEFAULT_MAX = 600, FRAMEDUMP211_QUEUE = 8;
        public const float FRAMEDUMP211_LOCKSTEP_DT = 1f / 60f;

        [NonSerialized] bool fdArgsRead211, fdOn211, fdStopping211, fdExr211, fdLockstep211 = true;
        [NonSerialized] bool fdWantSide211, fdWantClose211, fdCamApplied211;
        [NonSerialized] int fdMax211 = FRAMEDUMP211_DEFAULT_MAX, fdAttempted211, fdWritten211, fdDropped211, fdInflight211, fdQueued211;
        [NonSerialized] float fdStartAt211, fdSavedCaptureDt211;
        [NonSerialized] int fdAfterBall211; [NonSerialized] bool fdQuitAfterPass211, fdQuitting211;   // QAFIX-210m4b: -framedump-after-ball <n>, -quit-after-pass
        [NonSerialized] bool fdDirFromArgs211;
        [NonSerialized] float fdStartDelay211 = -1f; [NonSerialized] bool fdWaitLogged211, fdAbLogged211; [NonSerialized] int fdBpWaits211; [NonSerialized] double fdBpMs211;   // QAFIX-210m5c
        readonly AutoResetEvent fdSpace211 = new AutoResetEvent(false);   // QAFIX-210m5c: writer -> main thread 'a queue slot is free' (lockstep back-pressure)
        public const int FRAMEDUMP211_BP_TIMEOUT_MS = 20000;
        [NonSerialized] string fdDir211, fdFmt211 = "png", fdBuild211, fdHash211;
        [NonSerialized] RenderTexture fdRt211;
        [NonSerialized] Thread fdWriter211;
        [NonSerialized] StreamWriter fdCsv211;
        readonly ConcurrentQueue<FdJob211> fdQ211 = new ConcurrentQueue<FdJob211>();
        readonly AutoResetEvent fdKick211 = new AutoResetEvent(false);
        readonly object fdIo211 = new object();

        struct FdJob211
        {
            public int index, dropped;
            public byte[] pixels;
            public GraphicsFormat gfx;
            public string file, camera;
            public float simTime, gameTime, unscaled, realtime, ballTau, passBuoys;
            public float hhV, hhRaw, hhD, ballT, hbOff, hbErr; public int hlOn;   // HANDLE-LIMIT-210m5: handle-to-hip speed (m/s, final / pre-limit), distance (m), ball clock (s), limiter active
            public int nextBuoy;
        }

        void LateUpdate()
        {
            if (!Application.isPlaying) return;
            FrameDumpTick211();
        }

        void OnDisable() { FrameDumpStop211("disable"); }
        void OnApplicationQuit() { FrameDumpStop211("quit"); }

        void FrameDumpTick211()
        {
            if (!fdArgsRead211) FrameDumpReadArgs211();
            if (Input.GetKeyDown(FRAMEDUMP211_KEY))
            {
                if (fdOn211) FrameDumpStop211("F9");
                else FrameDumpStart211(true);
            }
            if (fdQuitAfterPass211 && !fdQuitting211 && (passes > 0 || mode == Mode.Fallen) && !fdOn211) { fdQuitting211 = true; Debug.Log("[SkiView] framedump211 quit-after-pass: passes=" + passes + " mode=" + mode); Application.Quit(); }
            if (!fdOn211) return;
            if (argsFfwd211) { if (!fdWaitLogged211) { fdWaitLogged211 = true; Debug.Log("[SkiView] framedump211 waiting for the -at fast-forward to finish (no frames are captured during it)"); } return; }   // QAFIX-210m5c
            if (fdStartDelay211 > 0f) { fdStartAt211 = Time.unscaledTime + fdStartDelay211; fdStartDelay211 = -1f; Debug.Log("[SkiView] framedump211 start in " + (fdStartAt211 - Time.unscaledTime).ToString("0.##", CultureInfo.InvariantCulture) + " s"); }
            if (fdStartAt211 > 0f && Time.unscaledTime < fdStartAt211) return;
            if (fdAfterBall211 > 0 && fdAttempted211 == 0 && !fdAbLogged211 && !(mode == Mode.Pass && passTrkBall211 >= fdAfterBall211)) { fdAbLogged211 = true; Debug.Log("[SkiView] framedump211 armed: first frame on the ball-" + fdAfterBall211 + " line cross (-framedump-after-ball)"); }
            if (fdAfterBall211 > 0 && fdAttempted211 == 0 && !(mode == Mode.Pass && passTrkBall211 >= fdAfterBall211)) {   // QAFIX-210m5c: gate only the FIRST frame; once started it runs to -framedump-frames
                if (mode == Mode.Fallen || passes > 0) FrameDumpStop211("after-ball-not-reached"); return; }   // QAFIX-210m4b: start on the ball-n line crossing (wake pull follows)
            if (fdAttempted211 >= fdMax211) { FrameDumpStop211("max-frames"); return; }
            FrameDumpApplyCam211();
            FrameDumpCapture211();
        }

        void FrameDumpReadArgs211()
        {
            fdArgsRead211 = true;
            var a = Environment.GetCommandLineArgs();
            bool want = FdArg211(a, "framedump", out string dir) || SkiViewArgs.Has("framedump");
            if (!want && !SkiViewArgs.Has("framedump-fmt") && !SkiViewArgs.Has("framedump-frames")) return;
            if (string.IsNullOrEmpty(dir)) dir = SkiViewArgs.Get("framedump");
            if (FdArg211(a, "framedump-fmt", out string fmt) || (fmt = SkiViewArgs.Get("framedump-fmt")) != null)
                fdFmt211 = (fmt ?? "png").Trim().ToLowerInvariant();
            if (FdArg211(a, "framedump-frames", out string nf) || (nf = SkiViewArgs.Get("framedump-frames")) != null)
            { if (int.TryParse(nf, out int n) && n > 0) fdMax211 = n; }
            if (FdArg211(a, "framedump-start", out string st) || (st = SkiViewArgs.Get("framedump-start")) != null)
            { if (float.TryParse(st, NumberStyles.Float, CultureInfo.InvariantCulture, out float s) && s > 0f) fdStartDelay211 = s; }   // QAFIX-210m5c: seconds after the -at fast-forward (was: after launch)
            if (FdArg211(a, "framedump-cam", out string cam) || (cam = SkiViewArgs.Get("framedump-cam")) != null)
            {
                cam = (cam ?? "current").Trim().ToLowerInvariant();
                fdWantClose211 = cam == "close";
                fdWantSide211 = cam == "side";
            }
            fdLockstep211 = !(FdFlag211(a, "framedump-realtime") || SkiViewArgs.On("framedump-realtime"));
            if (FdArg211(a, "framedump-after-ball", out string ab) || (ab = SkiViewArgs.Get("framedump-after-ball")) != null) { if (int.TryParse(ab, out int nb) && nb > 0 && nb <= 6) fdAfterBall211 = nb; }
            fdQuitAfterPass211 = FdFlag211(a, "quit-after-pass") || SkiViewArgs.On("quit-after-pass");
            fdExr211 = fdFmt211 == "exr";
            if (!string.IsNullOrEmpty(dir)) { fdDir211 = dir; fdDirFromArgs211 = true; }
            if (want) FrameDumpStart211(false);
        }

        static bool FdFlag211(string[] a, string name)
        {
            for (int i = 0; i < a.Length; i++)
            {
                string s = a[i];
                if (s == "-" + name || s == "--" + name) return true;
                if (s.StartsWith("-" + name + "=", StringComparison.Ordinal) || s.StartsWith("--" + name + "=", StringComparison.Ordinal)) return true;
            }
            return false;
        }

        static bool FdArg211(string[] a, string name, out string val)
        {
            val = null;
            for (int i = 0; i < a.Length; i++)
            {
                string s = a[i];
                if (s == "-" + name || s == "--" + name)
                {
                    if (i + 1 < a.Length && !a[i + 1].StartsWith("-")) val = a[i + 1];
                    else val = "";
                    return true;
                }
                string p1 = "-" + name + "=", p2 = "--" + name + "=";
                if (s.StartsWith(p1, StringComparison.OrdinalIgnoreCase)) { val = s.Substring(p1.Length); return true; }
                if (s.StartsWith(p2, StringComparison.OrdinalIgnoreCase)) { val = s.Substring(p2.Length); return true; }
            }
            return false;
        }

        void FrameDumpApplyCam211()
        {
            if (fdCamApplied211) return;
            fdCamApplied211 = true;
            if (fdWantClose211) SetCamera(CamMode.CloseChase);
            if (fdWantSide211)
            {
                sideCamOn211 = true; sideCamLocked211 = false;
                DebugSideCam211();   // pose this camera now (Update already ran this frame)
            }
        }

        void FrameDumpStart211(bool fromKey)
        {
            if (fdOn211) return;
            fdExr211 = fdFmt211 == "exr";
            if (fromKey) { fdStartAt211 = 0f; fdStartDelay211 = -1f; }
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss", CultureInfo.InvariantCulture);
            if (string.IsNullOrEmpty(fdDir211))
            {
                string root;
                try { root = Directory.GetParent(Application.dataPath)?.FullName; } catch { root = null; }
                if (string.IsNullOrEmpty(root)) root = Application.persistentDataPath;
                fdDir211 = Path.Combine(root, "framedump-" + stamp);
            }
            try { Directory.CreateDirectory(fdDir211); }
            catch (Exception e) { Debug.LogError("[SkiView] framedump211 cannot create " + fdDir211 + ": " + e.Message); return; }

            fdAttempted211 = fdWritten211 = fdDropped211 = fdInflight211 = fdQueued211 = 0; fdBpWaits211 = 0; fdBpMs211 = 0;
            fdStopping211 = fdCamApplied211 = false;
            fdBuild211 = "210m6c " + Application.version + " guid=" + Application.buildGUID + " unity=" + Application.unityVersion;
            fdHash211 = FdAssemblyHash211();
            fdSavedCaptureDt211 = Time.captureDeltaTime;
            if (fdLockstep211) Time.captureDeltaTime = FRAMEDUMP211_LOCKSTEP_DT;

            if (fdRt211 != null) { fdRt211.Release(); Destroy(fdRt211); }
            fdRt211 = new RenderTexture(FRAMEDUMP211_W, FRAMEDUMP211_H, 24, fdExr211 ? RenderTextureFormat.ARGBHalf : RenderTextureFormat.ARGB32)
            { name = "FrameDump211", antiAliasing = 4, filterMode = FilterMode.Bilinear, autoGenerateMips = false };
            if (!fdRt211.Create()) { Debug.LogError("[SkiView] framedump211 RenderTexture.Create failed"); FrameDumpRestoreDt211(); return; }

            try
            {
                fdCsv211 = new StreamWriter(Path.Combine(fdDir211, "manifest.csv"), false, new UTF8Encoding(false)) { AutoFlush = true };
                fdCsv211.WriteLine("frame,file,sim_time,game_time,unscaled_time,realtime,camera,ball_tau,next_buoy,pass_buoys,dropped_total,build,assembly_hash,ball_t,handle_hip_mps,handle_hip_raw_mps,handle_hip_m,handle_lim,handle_band_off_m,handle_band_err_m");
            }
            catch (Exception e) { Debug.LogError("[SkiView] framedump211 manifest: " + e.Message); FrameDumpRestoreDt211(); return; }

            fdWriter211 = new Thread(FrameDumpWriter211) { IsBackground = true, Name = "FrameDump211" };
            fdWriter211.Start();
            fdOn211 = true;
            Debug.Log($"[SkiView] framedump211 ON dir={fdDir211} fmt={(fdExr211 ? "exr" : "png")} lockstep={(fdLockstep211 ? "1" : "0")} max={fdMax211} queue={FRAMEDUMP211_QUEUE} res={FRAMEDUMP211_W}x{FRAMEDUMP211_H} start={fdStartAt211:0.###} (F9, dev only; Overlay UI not included) build={fdBuild211} hash={fdHash211} aa={fdRt211.antiAliasing}");
        }

        void FrameDumpCapture211()
        {
            if (cam == null || fdRt211 == null) { fdDropped211++; fdAttempted211++; return; }
            if (fdLockstep211)   // QAFIX-210m5c: lockstep back-pressures (game time is 1/60 s per frame, so waiting costs only wall time) instead of dropping
            {
                if (Volatile.Read(ref fdQueued211) >= FRAMEDUMP211_QUEUE)
                {
                    var sw = System.Diagnostics.Stopwatch.StartNew(); fdBpWaits211++;
                    while (Volatile.Read(ref fdQueued211) >= FRAMEDUMP211_QUEUE && sw.ElapsedMilliseconds < FRAMEDUMP211_BP_TIMEOUT_MS) fdSpace211.WaitOne(50);
                    fdBpMs211 += sw.Elapsed.TotalMilliseconds;
                    if (Volatile.Read(ref fdQueued211) >= FRAMEDUMP211_QUEUE) { Debug.LogWarning("[SkiView] framedump211 writer stalled > " + FRAMEDUMP211_BP_TIMEOUT_MS + " ms, frame dropped"); fdDropped211++; fdAttempted211++; return; }
                }
                var prevL = cam.targetTexture;
                bool prevMsaaL = cam.allowMSAA; cam.allowMSAA = true;
                try { cam.targetTexture = fdRt211; cam.Render(); }
                catch (Exception e) { cam.allowMSAA = prevMsaaL; cam.targetTexture = prevL; Debug.LogWarning("[SkiView] framedump211 Render: " + e.Message); fdDropped211++; fdAttempted211++; return; }
                cam.allowMSAA = prevMsaaL; cam.targetTexture = prevL;
                int idxL = fdAttempted211++;
                fdInflight211++;
                var reqL = AsyncGPUReadback.Request(fdRt211, 0, fdExr211 ? TextureFormat.RGBAHalf : TextureFormat.RGBA32);
                reqL.WaitForCompletion();   // synchronous in lockstep: no in-flight readbacks can pile up or be skipped
                FrameDumpOnReadback211(reqL, idxL);
                return;
            }
            if (fdInflight211 + fdQueued211 >= FRAMEDUMP211_QUEUE)
            {
                fdDropped211++; fdAttempted211++;
                return;   // bound the queue: drop rather than hitch
            }

            var prev = cam.targetTexture; bool prevMsaa = cam.allowMSAA; cam.allowMSAA = true;   // 6d2n Colin 05: MSAA dump RT (aa 4) + allowMSAA for this render only
            try
            {
                cam.targetTexture = fdRt211;
                cam.Render();
            }
            catch (Exception e)
            {
                cam.allowMSAA = prevMsaa; cam.targetTexture = prev;
                Debug.LogWarning("[SkiView] framedump211 Render: " + e.Message);
                fdDropped211++; fdAttempted211++;
                return;
            }
            cam.allowMSAA = prevMsaa; cam.targetTexture = prev;

            int idx = fdAttempted211++;
            fdInflight211++;
            var texFmt = fdExr211 ? TextureFormat.RGBAHalf : TextureFormat.RGBA32;
            AsyncGPUReadback.Request(fdRt211, 0, texFmt, req => FrameDumpOnReadback211(req, idx));
        }

        void FrameDumpOnReadback211(AsyncGPUReadbackRequest req, int idx)
        {
            fdInflight211 = Mathf.Max(0, fdInflight211 - 1);
            if (fdStopping211) return;
            if (req.hasError)
            {
                fdDropped211++;
                Debug.LogWarning("[SkiView] framedump211 readback failed at frame " + idx);
                return;
            }
            var src = req.GetData<byte>();
            var buf = new byte[src.Length];
            src.CopyTo(buf);
            var job = new FdJob211
            {
                index = idx,
                pixels = buf,
                gfx = fdExr211 ? GraphicsFormat.R16G16B16A16_SFloat : GraphicsFormat.R8G8B8A8_UNorm,
                file = string.Format(CultureInfo.InvariantCulture, "frame_{0:000000}.{1}", idx, fdExr211 ? "exr" : "png"),
                camera = FrameDumpCamName211(),
                simTime = simTime,
                gameTime = Time.time,
                unscaled = Time.unscaledTime,
                realtime = Time.realtimeSinceStartup,
                ballTau = (rig != null) ? rig.ballTau : float.NaN,
                nextBuoy = sim != null ? sim.nextBuoy : -1,
                passBuoys = sim != null ? sim.passBuoys : float.NaN,
                dropped = fdDropped211,
                hhV = rig != null ? rig.HandleHipSpeed211 : float.NaN, hhRaw = rig != null ? rig.HandleHipSpeedRaw211 : float.NaN, hhD = rig != null ? rig.HandleHipDist211 : float.NaN,
                ballT = rig != null ? rig.PoseFixClock211 : float.NaN, hlOn = rig != null && rig.HandleLimitActive211 ? 1 : 0,
                hbOff = rig != null ? rig.HandleBandOffset211 : float.NaN, hbErr = rig != null ? rig.HandleBandErr211 : float.NaN
            };
            Interlocked.Increment(ref fdQueued211);
            fdQ211.Enqueue(job);
            fdKick211.Set();
        }

        string FrameDumpCamName211()
        {
            if (sideCamOn211) return "side";
            return camMode.ToString();
        }

        void FrameDumpWriter211()
        {
            var inv = CultureInfo.InvariantCulture;
            while (true)
            {
                if (!fdQ211.TryDequeue(out var job))
                {
                    if (fdStopping211 && fdInflight211 <= 0 && fdQ211.IsEmpty) break;
                    fdKick211.WaitOne(50);
                    continue;
                }
                try
                {
                    byte[] encoded = fdExr211
                        ? ImageConversion.EncodeArrayToEXR(job.pixels, job.gfx, (uint)FRAMEDUMP211_W, (uint)FRAMEDUMP211_H, 0, Texture2D.EXRFlags.CompressZIP)
                        : ImageConversion.EncodeArrayToPNG(job.pixels, job.gfx, (uint)FRAMEDUMP211_W, (uint)FRAMEDUMP211_H, 0);
                    if (encoded != null && encoded.Length > 0)
                        File.WriteAllBytes(Path.Combine(fdDir211, job.file), encoded);
                    string tau = float.IsNaN(job.ballTau) ? "" : job.ballTau.ToString("0.######", inv);
                    string pb = float.IsNaN(job.passBuoys) ? "" : job.passBuoys.ToString("0.###", inv);
                    string line = string.Format(inv,
                        "{0},{1},{2:0.######},{3:0.######},{4:0.######},{5:0.######},{6},{7},{8},{9},{10},{11},{12}",
                        job.index, job.file, job.simTime, job.gameTime, job.unscaled, job.realtime,
                        job.camera, tau, job.nextBuoy, pb, job.dropped,
                        FdCsv211(fdBuild211), fdHash211)
                        + string.Format(inv, ",{0},{1},{2},{3},{4}", float.IsNaN(job.ballT) ? "" : job.ballT.ToString("0.####", inv), job.hhV.ToString("0.####", inv), job.hhRaw.ToString("0.####", inv), job.hhD.ToString("0.####", inv), job.hlOn)
                        + string.Format(inv, ",{0},{1}", job.hbOff.ToString("0.####", inv), job.hbErr.ToString("0.####", inv));
                    lock (fdIo211) { fdCsv211?.WriteLine(line); }
                    Interlocked.Increment(ref fdWritten211);
                }
                catch (Exception e)
                {
                    Interlocked.Increment(ref fdDropped211);
                    try { Debug.LogWarning("[SkiView] framedump211 write " + job.file + ": " + e.Message); } catch { }
                }
                finally
                {
                    Interlocked.Decrement(ref fdQueued211);
                    fdSpace211.Set();   // QAFIX-210m5c: wake a back-pressured main thread
                }
            }
        }

        void FrameDumpStop211(string why)
        {
            if (!fdOn211 && !fdStopping211) return;
            if (!fdOn211 && fdStopping211) { FrameDumpJoin211(); return; }
            fdOn211 = false;
            fdStopping211 = true;
            fdKick211.Set();
            FrameDumpJoin211();
            lock (fdIo211)
            {
                try
                {
                    fdCsv211?.WriteLine("# summary written=" + fdWritten211 + " dropped=" + fdDropped211 + " attempted=" + fdAttempted211 + " why=" + why + " lockstep=" + (fdLockstep211 ? 1 : 0) + " bp_waits=" + fdBpWaits211 + " bp_ms=" + fdBpMs211.ToString("0", CultureInfo.InvariantCulture));
                    fdCsv211?.Dispose();
                }
                catch { }
                fdCsv211 = null;
            }
            if (fdRt211 != null) { fdRt211.Release(); Destroy(fdRt211); fdRt211 = null; }
            FrameDumpRestoreDt211();
            Debug.Log($"[SkiView] framedump211 OFF why={why} wrote={fdWritten211} dropped={fdDropped211} attempted={fdAttempted211} lockstep={(fdLockstep211 ? 1 : 0)} bp_waits={fdBpWaits211} bp_ms={fdBpMs211:0} dir={fdDir211}");
            if (!fdDirFromArgs211) fdDir211 = null;
            fdStopping211 = false;
        }

        void FrameDumpJoin211()
        {
            var t = fdWriter211;
            fdWriter211 = null;
            if (t != null && t.IsAlive)
            {
                fdKick211.Set();
                if (!t.Join(15000)) Debug.LogWarning("[SkiView] framedump211 writer join timed out");
            }
        }

        void FrameDumpRestoreDt211()
        {
            if (fdLockstep211) Time.captureDeltaTime = fdSavedCaptureDt211;
        }

        static string FdCsv211(string s)
        {
            if (string.IsNullOrEmpty(s)) return "";
            if (s.IndexOfAny(new[] { ',', '"', '\n' }) < 0) return s;
            return "\"" + s.Replace("\"", "\"\"") + "\"";
        }

        static string FdAssemblyHash211()
        {
            try
            {
                string loc = Assembly.GetExecutingAssembly().Location;
                if (!string.IsNullOrEmpty(loc) && File.Exists(loc))
                {
                    using (var sha = SHA256.Create())
                    using (var fs = File.OpenRead(loc))
                    {
                        var h = sha.ComputeHash(fs);
                        var sb = new StringBuilder(16);
                        for (int i = 0; i < 8; i++) sb.Append(h[i].ToString("x2"));
                        return sb.ToString();
                    }
                }
            }
            catch { }
            return Application.buildGUID ?? "";
        }
    }
}
#endif
