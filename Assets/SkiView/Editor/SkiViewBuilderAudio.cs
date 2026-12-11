using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEngine;
using SkiView;

/// <summary>
/// Pass 18: brings in James's sound pack from skiview-assets-staging/audio using manifest.json only (_raw/ and _tools/ are never
/// read). Core sounds (boat, skier, UI, the result stings) go to Assets/SkiView/Audio/<folder>/ and into
/// Resources/SkiViewAudio/Bank.asset; each built lake's baked ambient bed (ambient/amb_lake_<id>_loop) is referenced only by that
/// lake's SkiViewGame.ambientClip, so it ships in the lake's own pack. Import per UNITY-AUDIO-SPEC §0.3: loops Compressed In Memory,
/// short SFX Decompress On Load, mono forced where the file is mono, Vorbis q 0.7. Loop points from loop_start/loop_end_samples.
/// </summary>
public static class SkiViewBuilderAudio
{
    const string DST = "Assets/SkiView/Audio", RES = "Assets/SkiView/Audio/Resources/SkiViewAudio";
    // Fold-in (Diego): the source roots were hard-coded box paths (/workspace/...), which do not exist on Booster (Windows), so Setup()
    // returned before any overlay ran. Each root now resolves: env override -> <project>/AudioStaging/<pack> -> legacy box path.
    static string ProjectRoot => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));
    static string Root(string env, string staged, string legacy)
    {
        string e = System.Environment.GetEnvironmentVariable(env);
        if (!string.IsNullOrEmpty(e) && Directory.Exists(e)) return e;
        string s = Path.Combine(ProjectRoot, "AudioStaging", staged);
        if (Directory.Exists(s)) return s;
        return legacy;
    }
    static string SRC => Root("SKIVIEW_AUDIO_SRC", "base", "/workspace/skiview-assets-staging/audio");
    public const string BUILDER_FOLDIN_VERSION = "foldin-w123-1";
    static readonly HashSet<string> CORE = new HashSet<string> {
        "boat_idle_loop", "boat_idle_onboard_loop", "boat_throttle_up", "boat_throttle_up_onboard", "boat_cruise_v8_loop", "boat_hull_slap_loop", "boat_wake_loop",
        "boat_wake_shore_wash", "boat_engine_decel_v8", "boat_gear_clunk",
        "skier_carve_spray", "skier_edge_change", "skier_buoy_pass", "skier_splash_fall", "skier_ski_landing", "skier_jump_ramp_hit", "skier_big_crash",
        "skier_rope_tug", "skier_plow_rush", "skier_float_lap_loop", "skier_jump_runup_hiss", "skier_jump_lip_pop", "skier_flight_wind_loop", "skier_jump_whoosh",
        "ui_click_01", "ui_click_02", "ui_click_03", "ui_click_04", "ui_confirm", "ui_back", "ui_results_sting", "ui_results_sting_fail", "ui_gate_tick",
        // pass 19 (audio pass 2 §1.5 / §1.6): scoreboard, tournament PA + applause, shore birds, menu music
        "ui_scoreboard_beep", "amb_pa_chime", "amb_crowd_applause_cheer", "amb_bird_sandhill_crane", "amb_bird_osprey", "amb_bird_anhinga", "music_menu_loop", "boat_passby_fast", "amb_show_pa_announce",
        // audio passes 4-8 (T13 §6-§10)
        "boat_engine_rpm_low_loop", "boat_engine_rpm_mid_loop", "boat_engine_rpm_high_loop", "boat_passby", "boat_engine_idle_driver_loop",
        "skier_dws_splash", "skier_dws_rope_tension", "skier_dws_planing",
        "skier_rope_slap_01", "skier_rope_slap_02", "skier_edge_chatter_01", "skier_edge_chatter_02", "skier_wake_thump_light", "skier_wake_thump_heavy", "skier_jump_landing_heavy",
        "skier_trick_carve_01", "skier_trick_carve_02", "skier_trick_carve_03", "skier_trick_slide_loop", "skier_trick_spin_180_01", "skier_trick_spin_180_02",
        "skier_trick_spin_360_01", "skier_trick_spin_360_02", "skier_trick_wake_pop_01", "skier_trick_wake_pop_02", "skier_trick_wake_land_01", "skier_trick_wake_land_02",
        "skier_trick_toestrap_on", "skier_trick_toehold_rope_01", "skier_trick_toehold_rope_02", "skier_trick_flip_whoosh_01", "skier_trick_flip_whoosh_02",
        "skier_trick_flip_land_splash", "skier_trick_fall_splash_01", "skier_trick_fall_splash_02",
        "ui_clinic_lesson_start", "ui_clinic_pass", "ui_clinic_fail", "ui_clinic_tip_chime", "ui_ladder_rung_unlock", "ui_ladder_near_miss", "ui_ladder_win",
        "ui_ski_unlock", "ui_personal_best", "ui_results_sting_alt",
        "ui_trick_tally_tick", "ui_trick_timer_beep", "ui_trick_timer_final", "ui_trick_score_chime", "ui_trick_score_chime_big", "ui_trick_result_sting",
        "music_title_loop",
        "amb_reed_rustle_01", "amb_reed_rustle_02", "amb_reed_rustle_03", "amb_bank_lap_01", "amb_bank_lap_02", "amb_bank_lap_03",
        "amb_dock_creak_01", "amb_dock_creak_02", "amb_dock_creak_03",
        // pass 10: presence layer, tournament jump bed (bank clip, swapped in by SkiAudio.TournamentJumpAmbience), spectator reactions
        "boat_engine_rpm_high_presence_loop", "amb_bed_tournament_jump_loop", "amb_crowd_react_big_01", "amb_crowd_react_big_02",
        // post-6d2n audio upgrade (Miles audio-6d2n-staged): 3 new optional loops
        "boat_engine_distant_loop", "skier_rooster_roar_loop", "skier_rope_tension_loop" };   // pass 19 audio pass 3: v8 inboard cruise / decel, show PA


    // Wave 3 (Miles LEGACY-BEATWADE-CLEANUP.md): the staging pack still ships the three ladder stingers under their old file
    // names; they are imported under the ladder ids/file names so no legacy identifier reaches Assets or the Bank.
    static readonly Dictionary<string, string> SOURCE_ALIAS = new Dictionary<string, string> {
        { "ui_beatwade_rung_unlock", "ui_ladder_rung_unlock" }, { "ui_beatwade_near_miss", "ui_ladder_near_miss" }, { "ui_beatwade_win", "ui_ladder_win" } };

    // Wave 3 audio parity overlay (Miles Brooks, manifest md5 351b544f (C6 RESOLVED)): 27 in-place replacements + 27 new ids.
    static string W3_SRC => Root("SKIVIEW_W3_AUDIO_SRC", "wave3-audio-parity", "/workspace/skiview-qa/miles/wave3-audio-parity");
    // audio-6d2n (Miles audio-6d2n-staged, manifest d79294c1, 26 clips) uses the same manifest schema; overlaid first.
    static string A6_SRC => Root("SKIVIEW_AUDIO6D2N_SRC", "audio-6d2n", "/workspace/skiview-qa/miles/audio-6d2n-staged");
    public const int W3_EXPECTED = 54, A6_EXPECTED = 26;
    const float SILENT_DBFS = -60f;   // warn-only: C6 RESOLVED (Miles re-render, manifest 351b544f) — carve_01 and splash_03 are live; we no longer hold or alias them
#pragma warning disable 0649   // JsonUtility fills these DTO fields by reflection
    [System.Serializable] class W3Clip { public string id; public string path; public string action; public bool loop; public int channels; public string import_preset; public float peak_dbfs; }
    [System.Serializable] class W3Manifest { public string pack; public W3Clip[] clips; }
#pragma warning restore 0649

    /// <summary>Copy one of Miles's packs (manifest.json: clips[] with id / path / action / loop / channels / import_preset / peak_dbfs)
    /// into Assets/SkiView/Audio/&lt;path&gt;, import per preset and replace / add Bank entries. A peak below SILENT_DBFS is logged
    /// but the clip is still copied (C6: the carve_01 keep-existing fallback and the splash_03 alias to _01 are gone; all 54 Wave 3
    /// ids are Miles's recordings). Returns the number of manifest ids present in the Bank afterwards.</summary>
    static int OverlayPack(List<SkiAudioBank.Entry> entries, string root, string label, int expected, List<string> held)
    {
        string mp = Path.Combine(root, "manifest.json");
        if (!File.Exists(mp)) { Debug.LogWarning("[SkiView] audio: no " + label + " pack at " + root + ", overlay skipped"); return 0; }
        var man = JsonUtility.FromJson<W3Manifest>(File.ReadAllText(mp));
        if (man == null || man.clips == null) { Debug.LogWarning("[SkiView] audio: " + label + " manifest unreadable"); return 0; }
        int present = 0, copiedN = 0;
        foreach (var c in man.clips)
        {
            if (string.IsNullOrEmpty(c.id) || string.IsNullOrEmpty(c.path)) continue;
            if (c.peak_dbfs < SILENT_DBFS)
            {
                held.Add(label + ":" + c.id + "(" + c.action + ",WARN-COPIED)");
                Debug.LogWarning("[SkiView] audio: " + label + " " + c.id + " peak_dbfs " + c.peak_dbfs + " < " + SILENT_DBFS + " — copied anyway (no hold, no _01 alias)");
            }
            string src = Path.Combine(root, c.path); if (!File.Exists(src)) { Debug.LogWarning("[SkiView] audio: " + label + " missing " + c.path); continue; }
            string dst = DST + "/" + c.path; Directory.CreateDirectory(Path.GetDirectoryName(dst));
            File.Copy(src, dst, true); AssetDatabase.ImportAsset(dst); copiedN++;
            var imp = AssetImporter.GetAtPath(dst) as AudioImporter;
            if (imp != null)
            {
                imp.forceToMono = c.channels == 1; imp.loadInBackground = c.import_preset == "Streaming_Vorbis";
                var st = imp.defaultSampleSettings;
                if (c.import_preset == "Streaming_Vorbis") { st.loadType = AudioClipLoadType.Streaming; st.compressionFormat = AudioCompressionFormat.Vorbis; }
                else if (c.import_preset == "CompressedInMemory_Vorbis" || c.loop) { st.loadType = AudioClipLoadType.CompressedInMemory; st.compressionFormat = AudioCompressionFormat.Vorbis; }
                else { st.loadType = AudioClipLoadType.DecompressOnLoad; st.compressionFormat = AudioCompressionFormat.ADPCM; }
                st.quality = 0.7f; st.preloadAudioData = c.import_preset != "Streaming_Vorbis";
                imp.defaultSampleSettings = st; imp.SaveAndReimport();
            }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(dst);
            if (clip == null) { Debug.LogWarning("[SkiView] audio: " + label + " import failed " + dst); continue; }
            entries.RemoveAll(e => e.id == c.id);
            entries.Add(new SkiAudioBank.Entry { id = c.id, clip = clip, lufs = 0f, loop = c.loop, loopStart = 0, loopEnd = 0 });
            present++;
        }
        Debug.Log("[SkiView] audio: " + label + " overlay " + present + "/" + man.clips.Length + " ids in bank (expected " + expected + "), " + copiedN + " clips copied, silence-warn (still copied): " + held.FindAll(h => h.StartsWith(label + ":")).Count);
        if (man.clips.Length != expected) Debug.LogWarning("[SkiView] audio: " + label + " manifest has " + man.clips.Length + " clips, expected " + expected);
        return present;
    }

    /// <summary>When the base source pack is absent (Booster), start from the Bank already in the project instead of bailing out,
    /// renaming the legacy ladder ids (ui_beatwade_* -> ui_ladder_*) the same way the source path does.</summary>
    static List<SkiAudioBank.Entry> SeedFromExistingBank()
    {
        var list = new List<SkiAudioBank.Entry>();
        var bank = AssetDatabase.LoadAssetAtPath<SkiAudioBank>(RES + "/Bank.asset");
        if (bank == null || bank.entries == null) return list;
        foreach (var e in bank.entries)
        {
            if (e == null || string.IsNullOrEmpty(e.id)) continue;
            string id = SOURCE_ALIAS.TryGetValue(e.id, out var a) ? a : e.id;
            list.RemoveAll(x => x.id == id);
            list.Add(new SkiAudioBank.Entry { id = id, clip = e.clip, lufs = e.lufs, loop = e.loop, loopStart = e.loopStart, loopEnd = e.loopEnd });
        }
        return list;
    }

    /// <summary>Stamp of everything the Bank depends on (builder version + both overlay manifests). FoldInEditorHooks rebuilds the
    /// Bank once after a compile whenever this differs from the stamp written by the last successful build.</summary>
    public static string InputsStamp()
    {
        var sb = new System.Text.StringBuilder(BUILDER_FOLDIN_VERSION);
        foreach (var r in new[] { A6_SRC, W3_SRC })
        {
            string m = Path.Combine(r, "manifest.json");
            sb.Append('|').Append(File.Exists(m) ? Hash(File.ReadAllBytes(m)) : "absent");
        }
        return sb.ToString();
    }
    static string Hash(byte[] b) { using (var md5 = System.Security.Cryptography.MD5.Create()) return System.BitConverter.ToString(md5.ComputeHash(b)).Replace("-", "").ToLowerInvariant(); }
    public const string STAMP = "Assets/SkiView/Audio/.foldin_bank_stamp";   // dot-file: never imported by Unity
    public static bool LastBuildOk { get; private set; }

    /// <summary>Batch entry: -executeMethod SkiViewBuilderAudio.BuildBatch (exits 3 if the Wave 3 count is short).</summary>
    public static void BuildBatch()
    {
        Setup();
        if (!LastBuildOk) { Debug.LogError("[SkiView] audio: BANK_FAIL"); if (Application.isBatchMode) EditorApplication.Exit(3); }
    }

    static List<Dictionary<string, string>> Manifest()
    {
        // manifest.json is a flat array of objects with mixed-type fields; pull the handful we need with a tiny scanner
        var list = new List<Dictionary<string, string>>();
        string txt = File.ReadAllText(Path.Combine(SRC, "manifest.json"));
        int i = 0;
        while ((i = txt.IndexOf("\"file\":", i)) >= 0)
        {
            int end = txt.IndexOf("\"sources\"", i); if (end < 0) end = txt.Length;
            string blk = txt.Substring(i, end - i); var d = new Dictionary<string, string>();
            foreach (var k in new[] { "file", "loop", "loop_start_samples", "loop_end_samples", "channels", "integrated_lufs" })
            {
                int p = blk.IndexOf("\"" + k + "\":"); if (p < 0) continue; p += k.Length + 3;
                int q = blk.IndexOfAny(new[] { ',', '\n' }, p); string v = blk.Substring(p, (q < 0 ? blk.Length : q) - p).Trim().Trim('"');
                d[k] = v;
            }
            list.Add(d); i = end;
        }
        return list;
    }

    public static AudioClip Ambient(string lakeId)
    {
        // pass 5/8: prefer the new per-lake bed amb_bed_<id>_loop (Src -6 in SkiAudio), fall back to the old amb_lake_<id>_loop
        var bed = AssetDatabase.LoadAssetAtPath<AudioClip>(DST + "/ambient/amb_bed_" + lakeId + "_loop.ogg");
        return bed != null ? bed : AssetDatabase.LoadAssetAtPath<AudioClip>(DST + "/ambient/amb_lake_" + lakeId + "_loop.ogg");
    }

    [MenuItem("SkiView/Setup audio")]
    public static void Setup()
    {
        LastBuildOk = false;
        bool haveBase = File.Exists(Path.Combine(SRC, "manifest.json"));
        if (!haveBase) Debug.LogWarning("[SkiView] audio: no base manifest at " + SRC + "; seeding from the existing Bank (fold-in)");
        var lakes = new HashSet<string>(SkiViewBuilder.LAKES) { "skiview" };
        var man = haveBase ? Manifest() : new List<Dictionary<string, string>>();
        var entries = haveBase ? new List<SkiAudioBank.Entry>() : SeedFromExistingBank(); int copied = 0, beds = 0; long bytes = 0;
        int seeded = entries.Count;
        foreach (var e in man)
        {
            string f = e["file"]; if (f.StartsWith("_raw") || f.StartsWith("_tools")) continue;
            string id = Path.GetFileNameWithoutExtension(f);
            string srcF = f;
            if (SOURCE_ALIAS.TryGetValue(id, out var alias)) { f = Path.Combine(Path.GetDirectoryName(f), alias + Path.GetExtension(f)).Replace('\\', '/'); id = alias; }
            bool bed = (id.StartsWith("amb_lake_") || id.StartsWith("amb_bed_")) && id.EndsWith("_loop") && lakes.Contains(id.Substring(id.IndexOf('_', 4) + 1, id.Length - (id.IndexOf('_', 4) + 1) - 5));
            if (id == "amb_bed_tournament_jump_loop") bed = false;   // pass 10: event bed, lives in the Bank, not a lake bed
            if (!CORE.Contains(id) && !bed) continue;
            string dst = DST + "/" + f; Directory.CreateDirectory(Path.GetDirectoryName(dst));
            if (!File.Exists(dst) || new FileInfo(dst).Length != new FileInfo(Path.Combine(SRC, srcF)).Length || File.GetLastWriteTimeUtc(Path.Combine(SRC, srcF)) > File.GetLastWriteTimeUtc(dst)) { File.Copy(Path.Combine(SRC, srcF), dst, true); copied++; }
            bytes += new FileInfo(dst).Length;
            AssetDatabase.ImportAsset(dst);
            bool loop = e.TryGetValue("loop", out var lp) && lp == "yes";
            var imp = AssetImporter.GetAtPath(dst) as AudioImporter;
            if (imp != null)
            {
                imp.forceToMono = e.TryGetValue("channels", out var ch) && ch == "1";
                imp.loadInBackground = bed;
                var st = imp.defaultSampleSettings;
                st.loadType = loop || bed ? AudioClipLoadType.CompressedInMemory : AudioClipLoadType.DecompressOnLoad;
                st.compressionFormat = (loop || bed) ? AudioCompressionFormat.Vorbis : AudioCompressionFormat.ADPCM; st.quality = 0.7f; st.preloadAudioData = !bed;
                imp.defaultSampleSettings = st; imp.SaveAndReimport();
            }
            if (bed) { beds++; continue; }
            var clip = AssetDatabase.LoadAssetAtPath<AudioClip>(dst);
            int.TryParse(e.TryGetValue("loop_start_samples", out var ls) ? ls : "0", out int l0);
            int.TryParse(e.TryGetValue("loop_end_samples", out var le) ? le : "0", out int l1);
            float.TryParse(e.TryGetValue("integrated_lufs", out var lu) ? lu : "0", System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out float lufs);
            entries.Add(new SkiAudioBank.Entry { id = id, clip = clip, lufs = lufs, loop = loop, loopStart = l0, loopEnd = l1 });
        }
        var held = new List<string>();
        int a6 = OverlayPack(entries, A6_SRC, "audio-6d2n", A6_EXPECTED, held);
        int w3 = OverlayPack(entries, W3_SRC, "wave3", W3_EXPECTED, held);
        Directory.CreateDirectory(RES);
        string bp = RES + "/Bank.asset";
        var bank = AssetDatabase.LoadAssetAtPath<SkiAudioBank>(bp);
        if (bank == null) { bank = ScriptableObject.CreateInstance<SkiAudioBank>(); AssetDatabase.CreateAsset(bank, bp); }
        bank.entries = entries.ToArray(); EditorUtility.SetDirty(bank); AssetDatabase.SaveAssets();
        LastBuildOk = w3 == W3_EXPECTED && a6 == A6_EXPECTED;
        if (LastBuildOk) File.WriteAllText(STAMP, InputsStamp());
        Debug.Log($"[SkiView] audio: {entries.Count} core sounds in the bank ({(haveBase ? "base pack" : "seeded " + seeded + " from existing Bank")}), {beds} lake beds, {copied} files copied, audio-6d2n {a6}/{A6_EXPECTED}, Wave 3 {w3}/{W3_EXPECTED}, silence-warn [{string.Join(", ", held)}], {bytes / 1024} KB source OGG -> {(LastBuildOk ? "BANK_OK" : "BANK_SHORT")}");
    }
}
