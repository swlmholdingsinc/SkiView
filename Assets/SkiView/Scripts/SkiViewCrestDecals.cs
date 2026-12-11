using UnityEngine;

namespace SkiView
{
    /// <summary>r6: Seeley Family Crest — dignified gold-and-navy badges on the tow-boat stern quarters
    /// and a factory heritage emblem on the flagship SWLM / Cutline pro ski top-sheet.
    /// Placed from mesh bounds in local space. ?crest=0 hides them.</summary>
    public class SkiViewCrestDecals : MonoBehaviour
    {
        [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.AfterSceneLoad)]
        static void Boot()
        {
            if (SkiViewArgs.Get("crest") == "0") return;
            var go = new GameObject("SkiViewCrestDecals"); DontDestroyOnLoad(go); go.AddComponent<SkiViewCrestDecals>();
        }

        Transform attachedBoat, attachedSki; float nextTry;

        void Update()
        {
            if (Time.unscaledTime < nextTry) return; nextTry = Time.unscaledTime + 1f;
            var game = FindAnyObjectByType<SkiViewGame>();
            if (game == null) return;
            if (game.boat != null && attachedBoat != game.boat)
            {
                if (AttachBoat(game.boat)) attachedBoat = game.boat;
            }
            if (game.ski != null && attachedSki != game.ski)
            {
                if (AttachSki(game.ski)) attachedSki = game.ski;
            }
        }

        static Material CrestMat(Texture2D tex)
        {
            var mat = Resources.Load<Material>("Branding/SeeleyCrestDecal");
            if (mat != null) return mat;
            // Fallback unlit transparent if the authored mat is missing
            var sh = Shader.Find("Universal Render Pipeline/Unlit") ?? Shader.Find("Unlit/Transparent");
            if (sh == null) return null;
            mat = new Material(sh) { name = "SeeleyCrestDecal_Runtime" };
            if (mat.HasProperty("_BaseMap")) mat.SetTexture("_BaseMap", tex);
            if (mat.HasProperty("_MainTex")) mat.SetTexture("_MainTex", tex);
            if (mat.HasProperty("_BaseColor")) mat.SetColor("_BaseColor", Color.white);
            return mat;
        }

        static bool AttachBoat(Transform boat)
        {
            var tex = Resources.Load<Texture2D>("Branding/SeeleyCrest");
            var mat = CrestMat(tex);
            if (mat == null || tex == null) return false;
            // Remove prior badges if boat swapped
            foreach (Transform c in boat)
                if (c.name.StartsWith("SeeleyCrest_")) Object.Destroy(c.gameObject);
            bool any = false; Vector3 mn = Vector3.one * 1e9f, mx = -Vector3.one * 1e9f;
            foreach (var mf in boat.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || mf.name.StartsWith("SeeleyCrest")) continue;
                var b = mf.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var corner = b.center + Vector3.Scale(b.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    var l = boat.InverseTransformPoint(mf.transform.TransformPoint(corner));
                    mn = Vector3.Min(mn, l); mx = Vector3.Max(mx, l); any = true;
                }
            }
            if (!any) return false;
            float len = mx.z - mn.z, height = mx.y - mn.y;
            if (len < 2f || len > 15f) { Debug.LogWarning($"[SkiView] crest boat: odd hull bounds {mn} {mx}"); return false; }
            float size = Mathf.Clamp(len * 0.085f, 0.38f, 0.62f), aspect = (float)tex.width / Mathf.Max(1, tex.height);
            float z = mn.z + len * 0.20f, y = mn.y + Mathf.Min(height * 0.30f, 0.62f);
            for (int s = -1; s <= 1; s += 2)
            {
                var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = s < 0 ? "SeeleyCrest_Port" : "SeeleyCrest_Starboard";
                Object.Destroy(q.GetComponent<Collider>());
                q.transform.SetParent(boat, false);
                q.transform.localPosition = new Vector3(s * (Mathf.Max(Mathf.Abs(mn.x), Mathf.Abs(mx.x)) * 0.94f + 0.015f), y, z);
                q.transform.localRotation = Quaternion.LookRotation(new Vector3(-s, 0, 0), Vector3.up);
                q.transform.localScale = new Vector3(size * aspect, size, 1f);
                var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            }
            Debug.Log($"[SkiView] r6 Seeley Crest boat badges on {boat.name}: len={len:0.00}m size={size:0.00}m");
            return true;
        }

        static bool AttachSki(Transform ski)
        {
            var tex = Resources.Load<Texture2D>("Branding/SeeleyCrest");
            var mat = CrestMat(tex);
            if (mat == null || tex == null) return false;
            foreach (Transform c in ski)
                if (c.name == "SeeleyCrest_SkiHeritage") Object.Destroy(c.gameObject);
            // Prefer the visible V3 ski body renderer bounds
            MeshFilter body = null;
            foreach (var mf in ski.GetComponentsInChildren<MeshFilter>(true))
            {
                if (mf.sharedMesh == null || !mf.gameObject.activeInHierarchy) continue;
                string n = mf.name.ToLowerInvariant();
                if (n.Contains("fin") || n.Contains("boot") || n.Contains("binding") || n.Contains("wing")) continue;
                if (n.Contains("body") || n.Contains("ski") || n.Contains("deck") || n.Contains("top") || body == null) body = mf;
            }
            if (body == null) return false;
            var b = body.sharedMesh.bounds;
            float len = b.size.z > 0.01f ? b.size.z : Mathf.Max(b.size.x, b.size.y);
            if (len < 0.4f) len = 1.6f;   // fallback tournament ski length scale
            float size = Mathf.Clamp(len * 0.11f, 0.10f, 0.18f);
            float aspect = (float)tex.width / Mathf.Max(1, tex.height);
            var q = GameObject.CreatePrimitive(PrimitiveType.Quad); q.name = "SeeleyCrest_SkiHeritage";
            Object.Destroy(q.GetComponent<Collider>());
            q.transform.SetParent(body.transform, false); // r6b6 SB-3: hides with SlalomSki_V3 in Jump/Trick
            // Sit on the topsheet just aft of mid-ski, facing up
            Vector3 local = b.center;
            local.y = b.center.y + b.extents.y + 0.004f;
            local.z -= len * 0.08f;
            q.transform.localPosition = local;
            q.transform.localRotation = Quaternion.Euler(90f, 0f, 0f);
            q.transform.localScale = new Vector3(size * aspect, size, 1f);
            var r = q.GetComponent<MeshRenderer>(); r.sharedMaterial = mat; r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            Debug.Log($"[SkiView] r6 Seeley Crest ski heritage emblem on {ski.name}");
            return true;
        }
    }
}
