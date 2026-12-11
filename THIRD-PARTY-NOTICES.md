# THIRD-PARTY-NOTICES entry (STAGED PROPOSAL for the SkiView repo; not applied) v1.3.1: adds LICENSE.md line 3 verbatim and cites the project PackageCache copy. Shader headers unchanged from v1.3 (f9e6d302).

## Universal Render Pipeline (com.unity.render-pipelines.universal)
- **Package / version:** `com.unity.render-pipelines.universal` **17.3.0**. Its `package.json` lists `"version": "17.3.0"` and `"unity": "6000.3"`. That file is in Diego's read-only copy `diego/nextver-1a/urp-17.3-src/universal/package.json` (copy MD5SUMS 4ca90f65f1d70926345de25075188968).
- **Copyright:** "com.unity.render-pipelines.universal copyright © 2020 Unity Technologies ApS".
  - This is quoted from the package `LICENSE.md` on Unity's public Graphics repo, branch `6000.3/staging` (the 6000.3 line that matches 17.3.0): https://raw.githubusercontent.com/Unity-Technologies/Graphics/6000.3/staging/Packages/com.unity.render-pipelines.universal/LICENSE.md, loaded Dec 4 2026.
  - Diego's source copy had no LICENSE.md, and the copied source files have no in-file copyright header. The project's own copy, `Library/PackageCache/com.unity.render-pipelines.universal@746735fb06f2/LICENSE.md` (17.3.0), md5 46bb402cc385d839a93f0d293cc3c842, was copied read-only by Diego to `diego/nextver-1a/nora-v13-sol-v4-compile-20261204/urp-license/LICENSE.md`. Its lines 1-2 match the copyright and licence lines here word for word (Diego compile report b8917005).
- **Licence:** Unity Companion License. The LICENSE.md says "Licensed under the Unity Companion License for Unity-dependent projects--see [Unity Companion License](http://www.unity3d.com/legal/licenses/Unity_Companion_License)". The current text (v1.4, 10.29.2024, per Spencer) is at https://unity.com/legal/licenses/unity-companion-license.
- **Warranty (LICENSE.md line 3, verbatim):** "Unless expressly provided otherwise, the Software under this license is made available strictly on an “AS IS” BASIS WITHOUT WARRANTY OF ANY KIND, EXPRESS OR IMPLIED. Please review the license for details on these and other terms and conditions."
- **Files in SkiView derived from it (modified by SWLM Holdings Inc, Dec 2026):**
  | SkiView file | Derived from (URP 17.3.0) | Source md5 (Diego copy) |
  |---|---|---|
  | `Assets/SkiView/Shaders/SkiViewGear125WetLit.shader` | `Shaders/Lit.shader` | 0cb142a59a78824f7b8349352303de0d |
  | `Assets/SkiView/Shaders/SkiViewGear125WetLitInput.hlsl` | `Shaders/LitInput.hlsl` | f32869e641b24a763ccc2990745c4555 |
  | `Assets/SkiView/Shaders/SkiViewGear125WetForwardPass.hlsl` | `Shaders/LitForwardPass.hlsl` (`LitPassFragment` l.223-270 mirrored) | 797fe2cd09aa42c7b17bc33d9dbf30eb |
- **Not derived (SWLM original):** `Assets/SkiView/Shaders/SkiView/Gear125Wet.hlsl` and the C# changes in `SkiViewGame.Gear125.cs`.
- **Package Third Party Notices:** the 6000.3/staging `Third Party Notices.md` lists one component, `FXAA3_11.h (renamed to FXAA3_11.hlsl)`. That component is not in the files above, so no extra terms apply to these files.
- **Legal review:** Spencer Caldwell's note `spencer/dec04/urp-lit-copy-companion-license.md`, **md5 16998bdc6046e63a61745543ae304933** (verdict: allowed with notice conditions; Spencer Griffin decides).
- **Scope: Unity-only.** These derived files are Companion Use under a Unity Engine License. They **must not go to the Unreal port**, or any use outside Unity.
