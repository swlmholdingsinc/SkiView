using UnityEngine;

// r12 crew seat sockets (Karthik/Scott 9:16 PM Dec 4 2026; Holly crew MetaHuman heads: driver + spotter).
// Creates, once, under `boat`:
//   SkiView_Crew12/CrewSeat_Driver   (starboard, forward of the pylon, faces bow)
//   SkiView_Crew12/CrewSeat_Spotter  (port, beside the pylon, faces stern / skier)
// Each seat holds a placeholder skinned torso on a mixamorig chain
//   mixamorig:Hips > Spine > Spine1 > Spine2 > Neck > Head
// whose top edge is a 32-vert ring at the Neck top (weld ring for the MH head; ring verts 100% Neck).
// The placeholder renderer is OFF by default (no look change); a crew head bind turns it on.
// Seat offsets are estimates from the pylon (boatTow); tune when the boat interior is checked on the boat cam.
namespace SkiView
{
public partial class SkiViewGame
{
    [System.NonSerialized] public Transform crewSeatDriver12, crewSeatSpotter12;
    [System.NonSerialized] public SkinnedMeshRenderer crewBodyDriver12, crewBodySpotter12;
    [System.NonSerialized] bool crewTried12;
    public const int CREW12_RING_VERTS = 32;

    void UpdateCrew12()
    {
        if (crewTried12 || boat == null) return;
        crewTried12 = true;
        var root = new GameObject("SkiView_Crew12").transform;
        root.SetParent(boat, false);
        Vector3 pylonL = boatTow != null ? boat.InverseTransformPoint(boatTow.position) : new Vector3(0f, 1.0f, 0f);
        float seatY = pylonL.y - 0.55f;                       // seat cushion about 0.55 m below the pylon top
        crewSeatDriver12 = MakeSeat12(root, "CrewSeat_Driver", new Vector3(0.45f, seatY, pylonL.z + 0.95f), 0f);
        crewSeatSpotter12 = MakeSeat12(root, "CrewSeat_Spotter", new Vector3(-0.45f, seatY, pylonL.z + 0.55f), 180f);
        crewBodyDriver12 = MakeCrewBody12(crewSeatDriver12, "CrewBody_Driver");
        crewBodySpotter12 = MakeCrewBody12(crewSeatSpotter12, "CrewBody_Spotter");
        bool show = System.Environment.GetEnvironmentVariable("SKIVIEW_CREW12_SHOW") == "1";   // test hook, stripped at the r12 cut with HbDiag12
        crewBodyDriver12.enabled = show; crewBodySpotter12.enabled = show;
        Debug.Log($"[SkiView] crew12 seats under {boat.name}: driver {crewSeatDriver12.localPosition} spotter {crewSeatSpotter12.localPosition} (pylon {pylonL}), placeholder bodies ring={CREW12_RING_VERTS} show={(show ? 1 : 0)}");
    }

    static Transform MakeSeat12(Transform root, string name, Vector3 localPos, float yaw)
    {
        var t = new GameObject(name).transform;
        t.SetParent(root, false); t.localPosition = localPos; t.localRotation = Quaternion.Euler(0f, yaw, 0f);
        return t;
    }

    // Seated placeholder: hips at the seat, upright torso, 32-segment tube from hips to neck top.
    static SkinnedMeshRenderer MakeCrewBody12(Transform seat, string name)
    {
        var go = new GameObject(name); go.transform.SetParent(seat, false);
        string[] bn = { "mixamorig:Hips", "mixamorig:Spine", "mixamorig:Spine1", "mixamorig:Spine2", "mixamorig:Neck", "mixamorig:Head" };
        float[] by = { 0.10f, 0.10f, 0.12f, 0.14f, 0.16f, 0.10f };   // local Y offsets (m): hips 0.10 above seat, neck base 0.62, head 0.72
        var bones = new Transform[bn.Length]; Transform parent = go.transform;
        for (int i = 0; i < bn.Length; i++)
        {
            bones[i] = new GameObject(bn[i]).transform; bones[i].SetParent(parent, false);
            bones[i].localPosition = new Vector3(0f, by[i], 0f); parent = bones[i];
        }
        // rings: (height above seat, radius X, radius Z, bone)
        float[] rh = { 0.10f, 0.25f, 0.40f, 0.52f, 0.60f, 0.70f };
        float[] rx = { 0.17f, 0.15f, 0.17f, 0.19f, 0.07f, 0.055f };
        float[] rz = { 0.11f, 0.10f, 0.11f, 0.11f, 0.06f, 0.050f };
        int[] rb = { 0, 1, 2, 3, 4, 4 };                              // top ring (neck top, weld ring) 100% Neck
        int R = rh.Length, N = CREW12_RING_VERTS;
        var v = new Vector3[R * N]; var w = new BoneWeight[R * N]; var tri = new int[(R - 1) * N * 6];
        for (int r = 0; r < R; r++) for (int k = 0; k < N; k++)
        {
            float a = k * Mathf.PI * 2f / N; int i = r * N + k;
            v[i] = new Vector3(Mathf.Cos(a) * rx[r], rh[r], Mathf.Sin(a) * rz[r]);
            w[i] = new BoneWeight { boneIndex0 = rb[r], weight0 = 1f };
        }
        int t = 0;
        for (int r = 0; r < R - 1; r++) for (int k = 0; k < N; k++)
        {
            int a0 = r * N + k, a1 = r * N + (k + 1) % N, b0 = a0 + N, b1 = a1 + N;
            tri[t++] = a0; tri[t++] = b0; tri[t++] = a1; tri[t++] = a1; tri[t++] = b0; tri[t++] = b1;
        }
        var bind = new Matrix4x4[bn.Length];
        for (int i = 0; i < bn.Length; i++) bind[i] = bones[i].worldToLocalMatrix * go.transform.localToWorldMatrix;
        var mesh = new Mesh { name = name + "_Placeholder12", vertices = v, triangles = tri, boneWeights = w, bindposes = bind };
        mesh.RecalculateNormals(); mesh.RecalculateBounds();
        var smr = go.AddComponent<SkinnedMeshRenderer>();
        smr.sharedMesh = mesh; smr.bones = bones; smr.rootBone = bones[0];
        var sh = Shader.Find("Universal Render Pipeline/Lit");
        if (sh != null) smr.sharedMaterial = new Material(sh) { name = "M_Crew12_Placeholder", color = new Color(0.5f, 0.5f, 0.5f) };
        smr.updateWhenOffscreen = false;
        return smr;
    }
}
}
