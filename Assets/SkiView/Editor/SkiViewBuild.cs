using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build.Reporting;
using UnityEngine;

/// <summary>Headless builds. Outputs go to /workspace/skiview-unity/Builds/.</summary>
public static class SkiViewBuild
{
    static string Root => Path.GetFullPath(Path.Combine(Application.dataPath, ".."));

    [UnityEditor.Callbacks.PostProcessBuild(950)]
    public static void OnPostProcessBuildIosFileSharing(BuildTarget target, string pathToBuiltProject)
    {
        if (target != BuildTarget.iOS) return;
        string plistPath = Path.Combine(pathToBuiltProject, "Info.plist");
        if (!File.Exists(plistPath)) return;
        string txt = File.ReadAllText(plistPath);
        if (txt.Contains("UIFileSharingEnabled")) return;
        int idx = txt.LastIndexOf("</dict>", StringComparison.Ordinal);
        if (idx >= 0)
        {
            txt = txt.Insert(idx, "  <key>UIFileSharingEnabled</key>" + Environment.NewLine + "  <true/>" + Environment.NewLine);
            File.WriteAllText(plistPath, txt);
            Debug.Log("[SkiView] iOS Info.plist: set UIFileSharingEnabled=true");
        }
    }


    /// <summary>Play upload key for com.swlm.cutline. Reads /workspace/waterski-game/signing/keystore.properties (chmod 600). Never logs passwords.</summary>
    static bool ApplyCutlineUploadSigning()
    {
        string propsPath = Environment.GetEnvironmentVariable("SV_KEYSTORE_PROPS")
            ?? "/workspace/waterski-game/signing/keystore.properties";
        if (!File.Exists(propsPath)) { Debug.LogError("[SkiView] missing keystore.properties at " + propsPath); return false; }
        var map = new System.Collections.Generic.Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var raw in File.ReadAllLines(propsPath))
        {
            var line = raw.Trim(); if (line.Length == 0 || line.StartsWith("#") || !line.Contains("=")) continue;
            int eq = line.IndexOf('='); map[line.Substring(0, eq).Trim()] = line.Substring(eq + 1).Trim();
        }
        if (!map.ContainsKey("storeFile") || !map.ContainsKey("storePassword") || !map.ContainsKey("keyAlias") || !map.ContainsKey("keyPassword"))
        { Debug.LogError("[SkiView] keystore.properties missing required keys"); return false; }
        string store = map["storeFile"];
        if (!Path.IsPathRooted(store)) store = Path.GetFullPath(Path.Combine(Path.GetDirectoryName(propsPath), store));
        if (!File.Exists(store)) { Debug.LogError("[SkiView] keystore file missing: " + store); return false; }
        PlayerSettings.Android.useCustomKeystore = true;
        PlayerSettings.Android.keystoreName = store;
        PlayerSettings.Android.keystorePass = map["storePassword"];
        PlayerSettings.Android.keyaliasName = map["keyAlias"];
        PlayerSettings.Android.keyaliasPass = map["keyPassword"];
        Debug.Log("[SkiView] Android signing: cutline upload keystore (" + Path.GetFileName(store) + ", alias set)");
        return true;
    }

    static void AppIcons()
    {
        const string P = "Assets/SkiView/Branding/";
        var imp = AssetImporter.GetAtPath(P + "icon-512.png") as TextureImporter; if (imp == null) return;
        if (imp.textureType != TextureImporterType.Default || imp.mipmapEnabled || imp.npotScale != TextureImporterNPOTScale.None) { imp.textureType = TextureImporterType.Default; imp.mipmapEnabled = false; imp.npotScale = TextureImporterNPOTScale.None; imp.textureCompression = TextureImporterCompression.Uncompressed; imp.SaveAndReimport(); }
        var icon = AssetDatabase.LoadAssetAtPath<Texture2D>(P + "icon-512.png"); var clear = AssetDatabase.LoadAssetAtPath<Texture2D>(P + "icon-fg-clear.png");
        PlayerSettings.SetIcons(UnityEditor.Build.NamedBuildTarget.Unknown, new[] { icon }, IconKind.Any);
        var tgt = UnityEditor.Build.NamedBuildTarget.Android;
        foreach (var kind in new[] { UnityEditor.Android.AndroidPlatformIconKind.Legacy, UnityEditor.Android.AndroidPlatformIconKind.Round, UnityEditor.Android.AndroidPlatformIconKind.Adaptive })
        {
            var icons = PlayerSettings.GetPlatformIcons(tgt, kind);
            foreach (var ic in icons) { if (kind == UnityEditor.Android.AndroidPlatformIconKind.Adaptive) ic.SetTextures(icon, clear); else ic.SetTexture(icon); }
            PlayerSettings.SetPlatformIcons(tgt, kind, icons);
        }
        // Apple App Store: opaque 1024Ã—1024 RGB (no alpha) for every iOSPlatformIconKind including Marketing.
        const string iosIconPath = P + "icon-1024-ios.png";
        var iosImp = AssetImporter.GetAtPath(iosIconPath) as TextureImporter;
        if (iosImp != null)
        {
            bool dirty = false;
            if (iosImp.textureType != TextureImporterType.Default) { iosImp.textureType = TextureImporterType.Default; dirty = true; }
            if (iosImp.mipmapEnabled) { iosImp.mipmapEnabled = false; dirty = true; }
            if (iosImp.npotScale != TextureImporterNPOTScale.None) { iosImp.npotScale = TextureImporterNPOTScale.None; dirty = true; }
            if (iosImp.textureCompression != TextureImporterCompression.Uncompressed) { iosImp.textureCompression = TextureImporterCompression.Uncompressed; dirty = true; }
            if (iosImp.alphaSource != TextureImporterAlphaSource.None) { iosImp.alphaSource = TextureImporterAlphaSource.None; dirty = true; }
            if (dirty) iosImp.SaveAndReimport();
        }
        var iosIcon = AssetDatabase.LoadAssetAtPath<Texture2D>(iosIconPath);
        if (iosIcon != null)
        {
            var iosTgt = UnityEditor.Build.NamedBuildTarget.iOS;
            foreach (var kind in new[] {
                UnityEditor.iOS.iOSPlatformIconKind.Application,
                UnityEditor.iOS.iOSPlatformIconKind.Spotlight,
                UnityEditor.iOS.iOSPlatformIconKind.Settings,
                UnityEditor.iOS.iOSPlatformIconKind.Notification,
                UnityEditor.iOS.iOSPlatformIconKind.Marketing
            })
            {
                var icons = PlayerSettings.GetPlatformIcons(iosTgt, kind);
                foreach (var ic in icons) ic.SetTexture(iosIcon);
                PlayerSettings.SetPlatformIcons(iosTgt, kind, icons);
            }
            Debug.Log("[SkiView] iOS app icons set from Branding/icon-1024-ios.png (Application/Spotlight/Settings/Notification/Marketing)");
        }
        else Debug.LogWarning("[SkiView] missing Branding/icon-1024-ios.png â€” iOS icons not assigned");
        Debug.Log("[SkiView] app icons set from Branding/icon-512.png (legacy / round / adaptive)");
    }

    // code-audit: one version for every store build (Play versionCode / App Store buildNumber must be monotonic)
    public const string Version = "2.0.8"; public const int BuildCode = 217;   /* 2.0.7 / 216: iOS 2.0.6 (214) went to App Review and iOS build 215 was uploaded; Google Play last released 2.0.5 (213) */ public const string AppId = "com.swlm.cutline";
    static void ApplyReleaseVersion()
    {
        PlayerSettings.bundleVersion = Version;
        PlayerSettings.Android.bundleVersionCode = BuildCode;
        PlayerSettings.iOS.buildNumber = int.TryParse(Environment.GetEnvironmentVariable("SV_IOS_BUILD"), out int ib6d2m) && ib6d2m > BuildCode ? ib6d2m.ToString() : BuildCode.ToString();   /* 6d2m: iOS-only build-number bump (TestFlight 211 used); Android stays BuildCode */
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android, AppId);
        PlayerSettings.SetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.iOS, AppId);   // was the URP template id
        Debug.Log($"[SkiView] version {Version} ({BuildCode}) id {AppId}");
    }

    static void Report(string what, BuildReport r, string outPath)
    {
        var s = r.summary;
        long size = File.Exists(outPath) ? new FileInfo(outPath).Length :
            (Directory.Exists(outPath) ? Directory.GetFiles(outPath, "*", SearchOption.AllDirectories).Sum(f => new FileInfo(f).Length) : 0);
        string line = $"{DateTime.Now:yyyy-MM-dd HH:mm} {what}: {s.result} | {s.totalTime.TotalSeconds:0}s | {size / 1048576.0:0.0} MB | errors {s.totalErrors} warnings {s.totalWarnings} | {outPath}";
        Debug.Log("[SkiView] " + line);
        File.AppendAllText(Path.Combine(Root, "Builds", "build-log.txt"), line + "\n");
        if (s.result != BuildResult.Succeeded && Application.isBatchMode) EditorApplication.Exit(2);
    }

    public static void Android()
    {
        EnsureRuntimeMaterials125();
        AppIcons();   // pass 19: Julia's Play icon (google-play/icon-512.png) as legacy, round and adaptive (background layer; the art sits in the 66% safe circle)
        Directory.CreateDirectory(Path.Combine(Root, "Builds/Android"));
        SkiViewBuilder.ConfigureProject();
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.Android, BuildTarget.Android);
        ApplyReleaseVersion();
        // code-audit: Google Play (Aug 2025+) requires target API 35; pin it instead of "highest installed" (0), arm64-only IL2CPP
        PlayerSettings.Android.targetSdkVersion = (AndroidSdkVersions)36;
        PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
        PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
        EditorUserBuildSettings.development = false;
        bool release = Environment.GetEnvironmentVariable("SV_RELEASE") == "1";
        if (release && !ApplyCutlineUploadSigning()) { if (Application.isBatchMode) EditorApplication.Exit(3); return; }
        SkiViewContent.Setup();
        bool aabOnly = Environment.GetEnvironmentVariable("SV_AAB_ONLY") == "1";
        if (!aabOnly) {
        // 1) sideload APK: Addressables content (all groups) in StreamingAssets inside the APK
        SkiViewContent.SelectBuilder(false);
        EditorUserBuildSettings.buildAppBundle = false; PlayerSettings.Android.splitApplicationBinary = false;
        string outp = Path.Combine(Root, "Builds/Android", release ? "SkiView-release.apk" : "SkiView-N1-greybox-debug.apk");
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = SkiViewBuilder.BuildScenes(), locationPathName = outp, target = BuildTarget.Android, options = BuildOptions.None });
        Report(release ? "Android APK (IL2CPP arm64, cutline upload key, all content inside)" : "Android APK (IL2CPP arm64, debug keystore, all content inside)", r, outp);
        SkiViewContent.BundleReport();
        }
        // 2) Play Store AAB. r6b10_rel (555 MB, packs present) built Addressables inside BuildPlayer
        // (AddressablesPlayerBuildProcessor.DefaultBuild) and the log then has
        // "Copying user files .../AddressablesAssetPack" plus "Modifying property: assetPacks".
        // r6b16 called BuildPlayerContent first and set DoNotBuildWithPlayer; BuildPlayer did not enter
        // DefaultBuild, those Gradle lines were absent, and the AAB kept only UnityDataAssetPack.
        EditorUserBuildSettings.buildAppBundle = true; PlayerSettings.Android.splitApplicationBinary = true;
        SkiViewContent.SelectBuilder(true);
        string aab = Path.Combine(Root, "Builds/Android", release ? "SkiView-release.aab" : "SkiView-N1-greybox.aab");
        try
        {
            var r2 = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = SkiViewBuilder.BuildScenes(), locationPathName = aab, target = BuildTarget.Android, options = BuildOptions.None });
            if (r2.summary.result == BuildResult.Succeeded)
            {
                string gradle = Path.Combine(Root, "Library/Bee/Android/Prj/IL2CPP/Gradle/settings.gradle");
                var missing = SkiViewAndroidPadGate.MissingEntries(SkiViewAndroidPadGate.ReadZipEntryNames(aab));
                if (File.Exists(gradle))
                    foreach (var g in SkiViewAndroidPadGate.MissingGradleIncludes(File.ReadAllText(gradle)))
                        missing.Add("settings.gradle include " + g);
                if (missing.Count > 0)
                {
                    Debug.LogError("[SkiView] AAB is missing Play Asset Delivery payload (" + missing.Count + "):\n  " + string.Join("\n  ", missing.ToArray()));
                    if (Application.isBatchMode) EditorApplication.Exit(4);
                    throw new System.InvalidOperationException("AAB PAD payload missing");
                }
            }
            Report(release ? "Android AAB release (PAD + cutline upload key, com.swlm.cutline)" : "Android AAB (PAD: core install-time, lakes on-demand)", r2, aab);
        }
        finally { EditorUserBuildSettings.buildAppBundle = false; PlayerSettings.Android.splitApplicationBinary = false; SkiViewContent.SelectBuilder(false); }
    }

    public static void WebGL()
    {
        EnsureRuntimeMaterials125();
        WebGL_Orig();
    }

    public static void EnsureRuntimeMaterials125()
    {
        const string dir = "Assets/SkiView/Resources/Materials125";
        if (!AssetDatabase.IsValidFolder("Assets/SkiView/Resources")) AssetDatabase.CreateFolder("Assets/SkiView", "Resources");
        if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.CreateFolder("Assets/SkiView/Resources", "Materials125");
        var lit = Shader.Find("Universal Render Pipeline/Lit");
        if (lit != null)
        {
            string lp = dir + "/RuntimeLit125.mat";
            var lm = AssetDatabase.LoadAssetAtPath<Material>(lp);
            if (lm == null) { lm = new Material(lit) { name = "RuntimeLit125" }; AssetDatabase.CreateAsset(lm, lp); }
            else lm.shader = lit;
            EditorUtility.SetDirty(lm);
        }
        var cs = Shader.Find("SkiView/ContactShadow") ?? Shader.Find("Universal Render Pipeline/Unlit");
        if (cs != null)
        {
            string cp = dir + "/ContactShadow125.mat";
            var cm = AssetDatabase.LoadAssetAtPath<Material>(cp);
            if (cm == null) { cm = new Material(cs) { name = "ContactShadow125" }; AssetDatabase.CreateAsset(cm, cp); }
            else cm.shader = cs;
            EditorUtility.SetDirty(cm);
        }
        // r5b: keep AAA mats bound to live shaders after shader edits
        void Bind(string matName, string shaderName)
        {
            var sh = Shader.Find(shaderName); if (sh == null) { Debug.LogWarning("[SkiView] missing shader "+shaderName); return; }
            string mp = dir + "/" + matName + ".mat";
            var m = AssetDatabase.LoadAssetAtPath<Material>(mp);
            if (m == null) { m = new Material(sh) { name = matName }; AssetDatabase.CreateAsset(m, mp); }
            else m.shader = sh;
            EditorUtility.SetDirty(m);
        }
        Bind("ClearCoatSki125", "SkiView/ClearCoatSki");
        Bind("HumanSkin125", "SkiView/HumanSkin");
        Bind("EyeCornea125", "SkiView/EyeCornea");
        Bind("AnisoHair125", "SkiView/AnisoHair");
        { var hm = AssetDatabase.LoadAssetAtPath<Material>(dir + "/AnisoHair125.mat"); if (hm != null && hm.HasProperty("_AlphaClip")) { hm.SetFloat("_AlphaClip", 0f); EditorUtility.SetDirty(hm); } }
        AssetDatabase.SaveAssets();
    }

    public static void WebGLFast()
    {
        EnsureRuntimeMaterials125();
        Directory.CreateDirectory(Path.Combine(Root, "Builds/WebGL"));
        SkiViewBuilder.ConfigureProject();
        try
        {
            var t = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEditor.WebGL.UserBuildSettings")).FirstOrDefault(x => x != null);
            var p = t?.GetProperty("codeOptimization");
            if (p != null) { var e = Enum.Parse(p.PropertyType, "BuildTimes"); p.SetValue(null, e); Debug.Log("[SkiView] WebGL codeOptimization=BuildTimes"); }
        }
        catch (Exception ex) { Debug.LogWarning("[SkiView] codeOptimization not set: " + ex.Message); }
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
        ApplyReleaseVersion();
        PlayerSettings.WebGL.template = "PROJECT:SkiViewMinimal";
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;   // LAN plain-HTTP play: UnityWebRequest must reach http:// StreamingAssets
        var s = UnityEditor.AddressableAssets.AddressableAssetSettingsDefaultObject.Settings;
        string aaDir = Path.Combine(Root, "Library/com.unity.addressables/aa/WebGL");
        string aaWebGL = Path.Combine(aaDir, "WebGL/core_home_scenes_all.bundle");
        var cohesion = SkiViewContent.PlayerBundleCohesion(aaDir);
        if (s != null && File.Exists(aaWebGL) && cohesion.Proven)
        {
            s.BuildAddressablesWithPlayerBuild = UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.PlayerBuildOption.DoNotBuildWithPlayer;
            EditorUtility.SetDirty(s); AssetDatabase.SaveAssets();
            Debug.Log("[SkiView] WebGLFast: catalog ids match the bundle file names. Reusing them.");
        }
        else
        {
            if (File.Exists(aaWebGL))
                Debug.LogError("[SkiView] WebGLFast refused to reuse bundles. " + cohesion.Reason
                    + (cohesion.Missing.Count > 0 ? " missing " + string.Join(", ", cohesion.Missing) : ""));
            SkiViewContent.Setup(); SkiViewContent.SelectBuilder(false);
            if (s != null)
            {
                s.BuildAddressablesWithPlayerBuild = UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer;
                EditorUtility.SetDirty(s); AssetDatabase.SaveAssets();
            }
        }
        string outp = Path.Combine(Root, "Builds/WebGL");
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = SkiViewBuilder.BuildScenes(),
            locationPathName = outp,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        });
        if (s != null) { s.BuildAddressablesWithPlayerBuild = UnityEditor.AddressableAssets.Settings.AddressableAssetSettings.PlayerBuildOption.BuildWithPlayer; EditorUtility.SetDirty(s); AssetDatabase.SaveAssets(); }
        Report("WebGLFast (gzip + fallback)", r, outp);
        var builtAa = SkiViewContent.PlayerBundleCohesion(Path.Combine(outp, "StreamingAssets", "aa"));
        if (!builtAa.Proven)
            Debug.LogError("[SkiView] player output is not one content set. " + builtAa.Reason
                + (builtAa.Missing.Count > 0 ? " missing " + string.Join(", ", builtAa.Missing) : "")
                + " Files were not renamed.");
    }

    public static void WebGL_Orig()
    {
        Directory.CreateDirectory(Path.Combine(Root, "Builds/WebGL"));
        SkiViewBuilder.ConfigureProject();
        // favour build time over wasm size on this CPU-only box
        try
        {
            var t = AppDomain.CurrentDomain.GetAssemblies().Select(a => a.GetType("UnityEditor.WebGL.UserBuildSettings")).FirstOrDefault(x => x != null);
            var p = t?.GetProperty("codeOptimization");
            if (p != null) { var e = Enum.Parse(p.PropertyType, "BuildTimes"); p.SetValue(null, e); Debug.Log("[SkiView] WebGL codeOptimization=BuildTimes"); }
        }
        catch (Exception ex) { Debug.LogWarning("[SkiView] codeOptimization not set: " + ex.Message); }
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.WebGL, BuildTarget.WebGL);
        ApplyReleaseVersion();
        PlayerSettings.WebGL.template = "PROJECT:SkiViewMinimal";   // Phase 1 review #2: canvas-only page, no Unity footer/logo
        PlayerSettings.insecureHttpOption = InsecureHttpOption.AlwaysAllowed;   // LAN plain-HTTP play: UnityWebRequest must reach http:// StreamingAssets
        SkiViewContent.Setup(); SkiViewContent.SelectBuilder(false);   // pass 16: lakes as Addressables bundles
        string outp = Path.Combine(Root, "Builds/WebGL");
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions
        {
            scenes = SkiViewBuilder.BuildScenes(),
            locationPathName = outp,
            target = BuildTarget.WebGL,
            options = BuildOptions.None
        });
        Report("WebGL (gzip + fallback)", r, outp);
        SkiViewContent.BundleReport();
    }

    /// <summary>code-audit: Apple App Store. Exports an ARM64 IL2CPP Metal Xcode project to Builds/iOS (sign + archive in Xcode on a Mac).</summary>
    public static void iOS()
    {
        EnsureRuntimeMaterials125();
        AppIcons();   // opaque 1024 RGB App Store icon set for every iOSPlatformIconKind
        Directory.CreateDirectory(Path.Combine(Root, "Builds/iOS"));
        SkiViewBuilder.ConfigureProject();
        EditorUserBuildSettings.SwitchActiveBuildTarget(BuildTargetGroup.iOS, BuildTarget.iOS);
        EditorUserBuildSettings.development = false;
        ApplyReleaseVersion();
        var t = UnityEditor.Build.NamedBuildTarget.iOS;
        PlayerSettings.SetScriptingBackend(t, ScriptingImplementation.IL2CPP);
        PlayerSettings.SetArchitecture(t, 1);   // 1 = ARM64
        PlayerSettings.SetUseDefaultGraphicsAPIs(BuildTarget.iOS, false);
        PlayerSettings.SetGraphicsAPIs(BuildTarget.iOS, new[] { UnityEngine.Rendering.GraphicsDeviceType.Metal });
        PlayerSettings.enableFrameTimingStats = true;
        PlayerSettings.iOS.appleEnableProMotion = false;
        PlayerSettings.iOS.targetOSVersionString = "15.0";
        PlayerSettings.iOS.sdkVersion = iOSSdkVersion.DeviceSDK;
        PlayerSettings.iOS.targetDevice = iOSTargetDevice.iPhoneAndiPad;
        PlayerSettings.iOS.hideHomeButton = false; PlayerSettings.iOS.deferSystemGesturesMode = UnityEngine.iOS.SystemGestureDeferMode.BottomEdge;   // home indicator stays, first swipe deferred (steering touches near the bottom edge)
        PlayerSettings.iOS.requiresFullScreen = true;
        PlayerSettings.SetManagedStrippingLevel(t, ManagedStrippingLevel.Low);
        PlayerSettings.iOS.appleDeveloperTeamID = "NGK9AFWK5C";
        if (string.IsNullOrEmpty(PlayerSettings.iOS.appleDeveloperTeamID)) Debug.LogWarning("[SkiView] iOS: appleDeveloperTeamID empty - set the team in Xcode before archiving");
        SkiViewContent.Setup(); SkiViewContent.SelectBuilder(false);
        string outp = Path.Combine(Root, "Builds/iOS");
        var r = BuildPipeline.BuildPlayer(new BuildPlayerOptions { scenes = SkiViewBuilder.BuildScenes(), locationPathName = outp, target = BuildTarget.iOS, options = BuildOptions.None });
        Report("iOS Xcode project (IL2CPP arm64, Metal, " + AppId + " " + Version + " (" + BuildCode + "))", r, outp);
        SkiViewContent.BundleReport();
    }
}
