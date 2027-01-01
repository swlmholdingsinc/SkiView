// W2M2BuildingsApply.cs - Diego, Dec 11 2026. Editor-only. Menu: SkiView/W2M2/Apply Wave2 Building Materials
// Creates one URP Lit material per kit_<id>_<role> LOD0 slot (Nora DIEGO-APPLY-buildings 0b5aa188 s2 + s2b),
// then remaps each staged FBX's embedded material of that name via ModelImporter.AddRemap (no .meta GUID change).
// Batch: -executeMethod W2M2BuildingsApply.Run
using System.Collections.Generic; using System.IO; using System.Linq; using UnityEditor; using UnityEngine;
public static class W2M2BuildingsApply {
  const string TEX = "Assets/SkiView/Kits/wave2-buildings/textures/"; const string MATD = "Assets/SkiView/Kits/wave2-buildings/Materials/";
  static readonly Dictionary<string,float> UVM = new Dictionary<string,float>{
{"cb_barn",22.710f},{"cb_farmhouse",12.010f},{"cb_moorage",16.195f},{"cb_shed",9.710f},{"cb_shed_gw24",24.710f},{"cb_shed_gw30",30.710f},{"cb_shed_gw36",36.710f},{"cb_shed_mw16",16.710f},{"desert_dock_lift",17.819f},{"desert_float_dock",13.709f},{"desert_modern_1s",41.610f},{"desert_modern_pavilion",42.361f},{"desert_pueblo",37.671f},{"desert_ramada",9.200f},{"desert_shade_dock",13.720f},{"desert_territorial",43.040f},{"gulf_boathouse_deck",19.173f},{"gulf_brick_ranch",41.343f},{"gulf_dock_lift",16.200f},{"gulf_estate_1s",43.612f},{"gulf_estate_2s",41.837f},{"gulf_pier",13.330f},{"gulf_pier_lift",15.000f},{"gulf_seawall_10m",10.177f},{"gulf_siding_ranch",41.253f},{"med_breakwater",90.900f},{"med_dock_lift",14.253f},{"med_dock_pergola_lift",14.253f},{"med_estate_2s",37.052f},{"med_grandstand",50.000f},{"med_longdock_boathouse",47.215f},{"med_longdock_gazebo",49.096f},{"med_ranch_marrowind",39.064f},{"med_seawall_10m",10.153f},{"med_spire",72.000f},{"med_villa_cage",38.794f},{"med_villa_tower",41.634f},{"pnw_bridge",60.000f},{"se_boathouse_2storey",30.346f},{"se_boathouse_lift",18.569f},{"se_clubhouse",40.829f},{"se_clubhouse_harrow",44.026f},{"se_dock_launch",15.399f},{"se_dock_lift_white",13.929f},{"se_farmhouse_bnb",40.127f},{"se_shed_white",6.954f},{"tour_judges_tower",8.957f},{"tour_start_dock",15.950f},{"tour_tent",4.800f} };
  static readonly Dictionary<string,float> POOLGLASS = new Dictionary<string,float>{ {"desert_modern_1s",27.740f},{"desert_modern_pavilion",28.241f},{"gulf_estate_1s",31.151f},{"gulf_estate_2s",27.891f},{"med_villa_cage",32.328f},{"med_villa_tower",29.739f} };
  static readonly Dictionary<string,string> ROLE = new Dictionary<string,string>{ {"siding","siding_clapboard"},{"stucco","stucco"},{"stone","stone_ashlar"},{"roofshingle","roofshingle"},{"rooftile","rooftile"},{"roofmetal","roofmetal"},{"trim","trim"},{"deck","deck"},{"piling","piling"},{"metal","metal"} };
  static readonly Dictionary<string,string> OVR = new Dictionary<string,string>{ {"gulf_brick_ranch:stone","stone_brick"},{"cb_barn:siding","siding_battens"},{"cb_shed:siding","siding_battens"},{"cb_shed_gw36:siding","siding_battens"},{"cb_shed_gw30:siding","siding_battens"},{"cb_shed_gw24:siding","siding_battens"},{"cb_shed_mw16:siding","siding_battens"},{"se_clubhouse_harrow:siding","siding_shake"},{"se_clubhouse:siding","siding_shake"},{"se_boathouse_2storey:siding","siding_battens"},{"se_farmhouse_bnb:siding","siding_battens"},{"se_shed_white:siding","siding_battens"},{"tour_judges_tower:siding","siding_battens"},{"med_grandstand:stone","stone_ashlar"},{"pnw_bridge:stone","stone_ashlar"} };
  static Texture2D T(string n){ var t=AssetDatabase.LoadAssetAtPath<Texture2D>(TEX+n); if(t==null) Debug.LogError("[W2M2] missing texture "+n); return t; }
  static void FixImporters(){ foreach(var p in Directory.GetFiles(TEX,"*.png")){ var ti=(TextureImporter)AssetImporter.GetAtPath(p.Replace('\\','/')); if(ti==null) continue; bool ch=false;
      if(p.EndsWith("_Normal.png")&&ti.textureType!=TextureImporterType.NormalMap){ti.textureType=TextureImporterType.NormalMap;ch=true;}
      if(p.EndsWith("_MaskMS.png")&&ti.sRGBTexture){ti.sRGBTexture=false;ch=true;}
      if(ti.maxTextureSize<2048){ti.maxTextureSize=2048;ch=true;} if(ch) ti.SaveAndReimport(); } }
  static Material Mk(string name, string set, float tile, bool glass, string id){
    Directory.CreateDirectory(MATD); string mp=MATD+name+".mat"; var m=AssetDatabase.LoadAssetAtPath<Material>(mp);
    if(m==null){ m=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m,mp); }
    if(glass){ bool pool=POOLGLASS.ContainsKey(id); string b=pool?"T_W2B_glass_"+id:"T_W2B_glass";
      m.SetTexture("_BaseMap",T(b+"_BaseColor.png")); m.SetTexture("_EmissionMap",T(b+"_Emission.png")); m.SetColor("_EmissionColor",Color.black); m.EnableKeyword("_EMISSION");
      m.globalIlluminationFlags=MaterialGlobalIlluminationFlags.RealtimeEmissive; float g=pool?POOLGLASS[id]:tile*0.5f; m.SetTextureScale("_BaseMap",new Vector2(g,g)); }
    else { m.SetTexture("_BaseMap",T("T_W2B_"+set+"_BaseColor.png")); m.SetTexture("_BumpMap",T("T_W2B_"+set+"_Normal.png")); m.EnableKeyword("_NORMALMAP"); m.SetFloat("_BumpScale",1f);
      m.SetTexture("_MetallicGlossMap",T("T_W2B_"+set+"_MaskMS.png")); m.EnableKeyword("_METALLICSPECGLOSSMAP"); m.SetFloat("_Metallic",1f); m.SetFloat("_Smoothness",1f); m.SetFloat("_SmoothnessTextureChannel",0f);
      m.SetTextureScale("_BaseMap",new Vector2(tile,tile)); }
    m.SetColor("_BaseColor",Color.white); EditorUtility.SetDirty(m); return m; }
  public static void Run(){
    FixImporters(); int remaps=0, fbxs=0; var log=new List<string>();
    foreach(var guid in AssetDatabase.FindAssets("t:Model", new[]{"Assets/SkiView/Kits"})){
      string p=AssetDatabase.GUIDToAssetPath(guid); string id=Path.GetFileNameWithoutExtension(p); if(!UVM.ContainsKey(id)) continue;
      var mi=(ModelImporter)AssetImporter.GetAtPath(p); fbxs++;
      var names=AssetDatabase.LoadAllAssetsAtPath(p).OfType<Material>().Select(x=>x.name).Distinct().ToList();
      foreach(var n in names){ string pre="kit_"+id+"_"; if(!n.StartsWith(pre)) continue; string role=n.Substring(pre.Length);
        if(role=="body"||role=="impostor") continue; // LOD1/LOD2 keep live atlas (s2)
        Material mat=null;
        if(role=="glass") mat=Mk(n,"glass",UVM[id],true,id);
        else { string set; if(!OVR.TryGetValue(id+":"+role,out set)&&!ROLE.TryGetValue(role,out set)){ log.Add("SKIP "+id+" "+role); continue; } mat=Mk(n,set,UVM[id],false,id); }
        mi.AddRemap(new AssetImporter.SourceAssetIdentifier(typeof(Material),n),mat); remaps++; }
      mi.SaveAndReimport(); }
    AssetDatabase.SaveAssets(); foreach(var l in log) Debug.LogWarning("[W2M2] "+l);
    Debug.Log("[W2M2] buildings fbx="+fbxs+" remaps="+remaps); }
}
