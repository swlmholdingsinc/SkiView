#if UNITY_IOS
using System.IO;
using UnityEditor;
using UnityEditor.Callbacks;
using UnityEditor.iOS.Xcode;

namespace SkiView.EditorTools
{
    /// <summary>Sign in with Apple + App Attest (DeviceCheck) entitlements and frameworks for the exported Xcode project.
    /// The App Store provisioning profile must include Sign in with Apple AND App Attest (see ANTICHEAT.md). Signing
    /// will fail the same way this morning's SIWA-only profile failed if the App ID capability is missing.</summary>
    public static class SvAccountsIosPostProcess
    {
        [PostProcessBuild(900)]
        public static void OnPostprocessBuild(BuildTarget target, string path)
        {
            if (target != BuildTarget.iOS) return;
            string projPath = PBXProject.GetPBXProjectPath(path);
            var proj = new PBXProject(); proj.ReadFromFile(projPath);
            string fw = proj.GetUnityFrameworkTargetGuid();
            string main = proj.GetUnityMainTargetGuid();
            proj.AddFrameworkToProject(fw, "AuthenticationServices.framework", false);
            proj.AddFrameworkToProject(fw, "DeviceCheck.framework", false);
            proj.AddFrameworkToProject(main, "DeviceCheck.framework", false);
            proj.WriteToFile(projPath);

            const string ent = "Unity-iPhone/SkiView.entitlements";
            var caps = new ProjectCapabilityManager(projPath, ent, null, main);
            caps.AddSignInWithApple();
            caps.WriteToFile();

            string entPath = Path.Combine(path, "Unity-iPhone", "SkiView.entitlements");
            var plist = new PlistDocument();
            if (File.Exists(entPath)) plist.ReadFromFile(entPath);
            plist.root.SetString("com.apple.developer.devicecheck.appattest-environment", "production");
            File.WriteAllText(entPath, plist.WriteToString());
            UnityEngine.Debug.Log("[SkiView] iOS: SIWA + App Attest (production) entitlements + DeviceCheck/AuthenticationServices (" + Path.GetFileName(ent) + ")");
        }
    }
}
#endif
