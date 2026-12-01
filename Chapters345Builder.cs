using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using UnityEngine.Rendering;

namespace Shift.Whitebox
{
 public static class Chapters345Builder
 {
  const string MeshRoot="Assets/Shift/Meshes/_Architecture";
  const string Review="Temp/Chapters345Review";
  const string DataPath="Assets/Shift/Editor/Whitebox345Layouts.json";
  static Mesh unitBox;static Material wallMat,floorMat,glassMat,edgeMat,mirrorMat;
  static Transform root,walls,floors,ceilings,fixedParts,markers;
  static readonly List<string> checks=new List<string>(), failures=new List<string>();
  static Layout current;static bool busy;
  static readonly System.Globalization.CultureInfo Inv=System.Globalization.CultureInfo.InvariantCulture;
  [Serializable] public class Database {public Layout[] layouts;}
  [Serializable] public class Layout {public string id,title,world,sourceLayout,sourceInitial;public int chapter;public Part[] boxes;public Reference[] refs;public Metric[] metrics;public Probe[] probes;public string[] notes;public float[] spawn,exit;}
  [Serializable] public class Part {public string n,g,mat,kind;public float[] p,s,rot;}
  [Serializable] public class Reference {public string n,kind,rule,note;public float[] p,s;}
  [Serializable] public class Metric {public string n,source;public float x0,x1,z0,z1,y,h;}
  [Serializable] public class Probe {public string n,expect;public float[] p,s;}
  static string Folder(int ch){return ch==0?"00_连通空间":ch==3?"03_第三章":ch==4?"04_第四章":"05_第五章";}
  static string Maps(Layout l){return "Assets/Shift/Maps/"+Folder(l.chapter);}
  static string Meshes(Layout l){return "Assets/Shift/Meshes/"+Folder(l.chapter);}
  static string Stem(Layout l){return l.id+"_"+l.title+(l.world=="M"?"_M":"");}
  static string Key(Layout l){return l.id+"_"+l.world;}
  static Vector3 V(float[] a){return new Vector3(a[0],a[1],a[2]);}
  [MenuItem("Shift/第三至五章及连通空间/生成全部固定建筑白模")]
  public static void BuildAll(){Build(-1);}
  [MenuItem("Shift/第三至五章及连通空间/仅重建第三章")]
  public static void BuildThird(){Build(3);}
  [MenuItem("Shift/第三至五章及连通空间/仅重建第四章")]
  public static void BuildFourth(){Build(4);}
  [MenuItem("Shift/第三至五章及连通空间/仅重建第五章")]
  public static void BuildFifth(){Build(5);}
  [MenuItem("Shift/第三至五章及连通空间/仅重建连通空间")]
  public static void BuildConnections(){Build(0);}
  public static void Build(int chapter)
  {
   if(busy)return;busy=true;checks.Clear();failures.Clear();
   Directory.CreateDirectory(Review);if(File.Exists(Review+"/SUCCESS.txt"))File.Delete(Review+"/SUCCESS.txt");if(File.Exists(Review+"/ERROR.txt"))File.Delete(Review+"/ERROR.txt");
   var previous=SceneManager.GetActiveScene();Scene working=default;
   var results=new List<Tuple<Layout,string[]>>();
   try
   {
    var db=JsonUtility.FromJson<Database>(File.ReadAllText(DataPath));
    var layouts=db.layouts.Where(l=>chapter<0||l.chapter==chapter).ToArray();
    Directory.CreateDirectory(MeshRoot+"/_Shared");AssetDatabase.Refresh();
    unitBox=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Shift/Meshes/01_第一章/_Shared/UnitBox.asset");if(!unitBox)throw new Exception("Unit box missing");
    wallMat=Mat("White_Plaster",new Color(.86f,.86f,.85f));floorMat=Mat("White_Floor",new Color(.67f,.69f,.70f));edgeMat=Mat("White_Structure",new Color(.79f,.80f,.80f));
    glassMat=Mat("Observation_Glass",new Color(.76f,.85f,.89f,.16f),true);mirrorMat=Mat("Ordinary_MirrorBlank",new Color(.47f,.52f,.57f));mirrorMat.SetFloat("_Metallic",.8f);mirrorMat.SetFloat("_Smoothness",.95f);
    foreach(var l in layouts)
    {
     current=l;int start=checks.Count;Directory.CreateDirectory(Maps(l));Directory.CreateDirectory(Meshes(l));
     working=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(working);
     root=new GameObject(Key(l)+"_"+l.title+"_固定建筑").transform;
     walls=Group("01_Walls_永久墙体",root);floors=Group("02_Floors_固定地面",root);ceilings=Group("03_Ceilings_天花",root);fixedParts=Group("04_FixedArchitecture_固定构筑与玻璃",root);markers=Group("05_ReferencePoints_机关与同址预留",root);
     foreach(var p in l.boxes)CreatePart(p);
     foreach(var r in l.refs){var t=Group(r.kind+"__"+r.n+(string.IsNullOrEmpty(r.rule)?"":"__"+r.rule),markers);t.localPosition=V(r.p);t.localScale=V(r.s);}
     var spawn=Group("Entry_Spawn",markers);spawn.localPosition=V(l.spawn);var exit=Group("Exit_SceneLink",markers);exit.localPosition=V(l.exit);
     Physics.SyncTransforms();Validate(l);ReuseClinicCore(l,working);
     string prefab=Meshes(l)+"/"+Stem(l)+".prefab";
     PrefabUtility.SaveAsPrefabAsset(root.gameObject,prefab);UnityEngine.Object.DestroyImmediate(root.gameObject);
     root=((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab),working)).transform;
     ceilings=root.Find("03_Ceilings_天花");var cam=Environment(l);
     EditorSceneManager.SaveScene(working,Maps(l)+"/"+Stem(l)+".unity");ExportObj(root,Meshes(l)+"/"+Stem(l)+".obj");
     var hidden=root.GetComponentsInChildren<Transform>(true).Where(t=>t.name.Contains("CUT_")||t.name.StartsWith("03_Ceilings")).Select(t=>t.gameObject).ToArray();foreach(var g in hidden)g.SetActive(false);
     Render(cam,false);Render(cam,true);foreach(var g in hidden)g.SetActive(true);
     EditorSceneManager.CloseScene(working,true);working=default;results.Add(Tuple.Create(l,checks.Skip(start).ToArray()));
    }
    AssetDatabase.SaveAssets();AssetDatabase.Refresh();
    foreach(var l in layouts)VerifySaved(l);
    foreach(var batch in results.GroupBy(x=>x.Item1.chapter))
    {
     var l=batch.First().Item1;
     File.WriteAllText(Maps(l)+"/验证结果.txt",string.Join("\n",batch.SelectMany(x=>x.Item2).Concat(checks.Where(c=>c.StartsWith("PASS reopened ")&&batch.Any(x=>c.Contains(Stem(x.Item1)+".unity"))))));
     File.WriteAllText(Maps(l)+"/净尺寸记录.tsv","id\tworld\tregion\twidth_x\tdepth_z\tfloor_y\tclear_height_reference\tsource\n"+string.Join("\n",batch.SelectMany(x=>x.Item1.metrics.Select(m=>$"{x.Item1.id}\t{x.Item1.world}\t{m.n}\t{F(m.x1-m.x0)}\t{F(m.z1-m.z0)}\t{F(m.y)}\t{F(m.h)}\t{m.source}"))));
     File.WriteAllText(Maps(l)+"/机关与同址预留.tsv","id\tworld\tkind\tname\tx\ty\tz\tsize_x\tsize_y\tsize_z\trule\n"+string.Join("\n",batch.SelectMany(x=>x.Item1.refs.Select(r=>$"{x.Item1.id}\t{x.Item1.world}\t{r.kind}\t{r.n}\t{F(r.p[0])}\t{F(r.p[1])}\t{F(r.p[2])}\t{F(r.s[0])}\t{F(r.s[1])}\t{F(r.s[2])}\t{r.rule}"))));
    }
    File.WriteAllText(Review+"/validation.txt",string.Join("\n",checks));
    if(failures.Count>0)throw new Exception(string.Join("\n",failures));
    File.WriteAllText(Review+"/SUCCESS.txt",$"{layouts.Select(l=>l.id).Distinct().Count()} units; {layouts.Length} world scenes / prefabs / OBJ; {checks.Count} checks passed. "+DateTime.Now.ToString("s"));
    Debug.Log("[Shift Chapters345] SUCCESS "+layouts.Length+" worlds, "+checks.Count+" checks.");
   }
   catch(Exception e){File.WriteAllText(Review+"/ERROR.txt",e.ToString());Debug.LogException(e);}
   finally{if(working.IsValid()&&working.isLoaded)EditorSceneManager.CloseScene(working,true);if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);busy=false;}
  }
  static string F(float f){return f.ToString("0.#####",Inv);}
  static void ReuseClinicCore(Layout l,Scene scene)
  {
   if(l.id!="C-00"&&l.id!="C-50")return;
   string folder="Assets/Shift/Meshes/00_连通空间/_Shared";Directory.CreateDirectory(folder);string path=folder+"/ClinicCore_共用诊室.prefab";
   var core=new GameObject("ClinicCore_共用诊室");core.transform.SetParent(root,false);
   foreach(var parent in new[]{walls,floors,ceilings,fixedParts})
   {
    var group=Group(parent.name,core.transform);
    foreach(var t in parent.Cast<Transform>().Where(t=>!t.name.StartsWith("EastTransition")).ToArray())t.SetParent(group,false);
   }
   if(l.id=="C-00"||!AssetDatabase.LoadAssetAtPath<GameObject>(path))PrefabUtility.SaveAsPrefabAsset(core,path);
   UnityEngine.Object.DestroyImmediate(core);var instance=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path),scene);instance.transform.SetParent(root,false);
   checks.Add("PASS "+Key(l)+" nested shared clinic core prefab; furniture coordinates retained as references");
  }
  static void CreatePart(Part p)
  {
   var parent=p.g.StartsWith("01")?walls:p.g.StartsWith("02")?floors:p.g.StartsWith("03")?ceilings:fixedParts;
   Material mat=p.mat=="floor"?floorMat:p.mat=="glass"?glassMat:p.mat=="wall"?wallMat:p.mat=="mirror"?mirrorMat:edgeMat;
   if(p.kind=="ramp")
   {
    string path=MeshRoot+"/_Shared/Ramp_"+F(p.s[0])+"_"+F(p.s[1])+"_"+F(p.s[2])+".asset";
    var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
    if(!mesh)
    {
     float w=p.s[0]/2,h=p.s[1],d=p.s[2];
     var v=new[]{new Vector3(-w,0,0),new Vector3(w,0,0),new Vector3(w,h,d),new Vector3(-w,h,d),new Vector3(-w,-.2f,0),new Vector3(w,-.2f,0),new Vector3(w,h-.2f,d),new Vector3(-w,h-.2f,d)};
     int[] tri={0,2,1,0,3,2,4,5,6,4,6,7,0,1,5,0,5,4,3,7,6,3,6,2,0,4,7,0,7,3,1,2,6,1,6,5};
     mesh=new Mesh{name="FixedRamp_28deg"};mesh.vertices=tri.Select(i=>v[i]).ToArray();mesh.triangles=Enumerable.Range(0,tri.Length).ToArray();mesh.RecalculateNormals();mesh.RecalculateBounds();AssetDatabase.CreateAsset(mesh,path);
    }
    var g=new GameObject(p.n);g.transform.SetParent(parent,false);g.transform.localPosition=V(p.p);g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterial=mat;g.AddComponent<MeshCollider>().sharedMesh=mesh;g.isStatic=true;
   }
   else{var go=Box(p.n,parent,p.p[0],p.p[1],p.p[2],p.s[0],p.s[1],p.s[2],mat);go.transform.localRotation=Quaternion.Euler(V(p.rot));}
  }
  static void Check(bool valid,string label){string msg=(valid?"PASS ":"FAIL ")+Key(current)+" "+label;checks.Add(msg);if(!valid)failures.Add(msg);}
  static void Validate(Layout l)
  {
   var renderers=root.GetComponentsInChildren<Renderer>();
   foreach(var m in l.metrics)
   {
    var r=renderers.FirstOrDefault(q=>q.name==m.n);
    Check(r&&Mathf.Abs(r.bounds.size.x-(m.x1-m.x0))<.0002f&&Mathf.Abs(r.bounds.size.z-(m.z1-m.z0))<.0002f&&Mathf.Abs(r.bounds.max.y-m.y)<.0002f,"measured floor "+m.n);
   }
   foreach(var p in l.probes)
   {
    var hits=Physics.OverlapBox(V(p.p),V(p.s)*.5f,Quaternion.identity).Where(c=>c.transform.IsChildOf(root)).ToArray();
    bool ok=p.expect=="blocked"?hits.Length>0:p.expect=="glass"?hits.Any(c=>c.GetComponent<Renderer>()&&c.GetComponent<Renderer>().sharedMaterial==glassMat):hits.Length==0;
    Check(ok,p.n+(ok?"":" collided: "+string.Join(",",hits.Select(c=>c.name))));
   }
   Check(root.GetComponentsInChildren<MeshFilter>().All(m=>m.sharedMesh&&m.GetComponent<Collider>()&&m.GetComponent<Renderer>().sharedMaterial),"mesh/material/collider coverage100%");
   Check(root.GetComponentsInChildren<Rigidbody>().Length==0,"fixed architecture contains no Rigidbody");
   Check(markers.GetComponentsInChildren<Renderer>().Length==0&&markers.GetComponentsInChildren<Collider>().Length==0,"mechanism references have no render mesh or collider");
  }
  static void VerifySaved(Layout l)
  {
   current=l;var s=EditorSceneManager.OpenScene(Maps(l)+"/"+Stem(l)+".unity",OpenSceneMode.Additive);
   try
   {
    var arch=s.GetRootGameObjects().Single(g=>g.transform.Find("03_Ceilings_天花"));
    if(!PrefabUtility.IsPartOfPrefabInstance(arch)||arch.GetComponentsInChildren<Transform>(true).Any(t=>!t.gameObject.activeSelf))throw new Exception("Invalid saved shell "+Stem(l));
    var obj=AssetDatabase.LoadAssetAtPath<GameObject>(Meshes(l)+"/"+Stem(l)+".obj");if(!obj)throw new Exception("OBJ missing "+Stem(l));
    var model=(GameObject)PrefabUtility.InstantiatePrefab(obj,s);var a=CombinedBounds(arch);var b=CombinedBounds(model);
    if(Vector3.Distance(a.center,b.center)>.001f||Vector3.Distance(a.size,b.size)>.001f)throw new Exception("OBJ scale/position mismatch "+Stem(l));
    UnityEngine.Object.DestroyImmediate(model);checks.Add("PASS reopened "+Stem(l)+".unity: prefab link, enabled shell, OBJ metric bounds match");
   }
   finally{EditorSceneManager.CloseScene(s,true);}
  }
  [MenuItem("Shift/第三至五章及连通空间/剖面查看（仅编辑器）")]
  public static void ViewCutaway()
  {
   var arch=SceneManager.GetActiveScene().GetRootGameObjects().SingleOrDefault(g=>g.transform.Find("03_Ceilings_天花"));if(!arch)return;SceneVisibilityManager.instance.ShowAll();
   foreach(var t in arch.GetComponentsInChildren<Transform>())if(t.name.Contains("CUT_")||t.name.StartsWith("03_Ceilings"))SceneVisibilityManager.instance.Hide(t.gameObject,true);
   var b=CombinedBounds(arch);Selection.activeGameObject=arch;var view=SceneView.lastActiveSceneView;if(view){view.LookAt(b.center,Quaternion.Euler(45,25,0),Mathf.Max(b.size.x,b.size.z)*.95f);view.Repaint();}
  }
  [MenuItem("Shift/第三至五章及连通空间/恢复完整建筑（仅编辑器）")]
  public static void ShowComplete(){SceneVisibilityManager.instance.ShowAll();}
  static Camera Environment(Layout l)
  {
   var env=new GameObject("_PreviewEnvironment_查看用相机与灯光");var camgo=new GameObject("Main Camera");camgo.transform.SetParent(env.transform);camgo.tag="MainCamera";
   var cam=camgo.AddComponent<Camera>();cam.fieldOfView=80;cam.nearClipPlane=.02f;cam.farClipPlane=300;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.16f,.18f,.21f);camgo.transform.position=V(l.spawn)+Vector3.up*1.65f;camgo.transform.rotation=Quaternion.identity;
   RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.43f,.45f,.48f);RenderSettings.fog=false;
   var sun=new GameObject("Preview_Key");sun.transform.SetParent(env.transform);sun.transform.rotation=Quaternion.Euler(48,-25,0);var dl=sun.AddComponent<Light>();dl.type=LightType.Directional;dl.intensity=.8f;dl.shadows=LightShadows.Soft;
   var bounds=CombinedBounds(root.gameObject);
   for(int j=0;j<3;j++){var go=new GameObject("Preview_Fill");go.transform.SetParent(env.transform);go.transform.position=new Vector3(bounds.center.x,Mathf.Max(2,bounds.max.y-1),Mathf.Lerp(bounds.min.z,bounds.max.z,(j+1)/4f));var light=go.AddComponent<Light>();light.type=LightType.Point;light.range=15;light.intensity=.6f;}
   return cam;
  }
        static Material Mat(string name,Color color,bool transparent=false)
        {
            string path=MeshRoot+"/_Shared/"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m) { m=new Material(Shader.Find("Universal Render Pipeline/Lit")); AssetDatabase.CreateAsset(m,path); }
            m.SetColor("_BaseColor",color); m.SetFloat("_Smoothness",transparent?.65f:.06f); m.SetFloat("_Metallic",0);
            if(transparent)
            {
                m.SetFloat("_Surface",1); m.SetFloat("_Blend",0); m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha); m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
                m.SetFloat("_ZWrite",0); m.SetFloat("_Cull",0); m.SetOverrideTag("RenderType","Transparent");
                m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT"); m.renderQueue=(int)RenderQueue.Transparent;
            }
            EditorUtility.SetDirty(m);return m;
        }
        static Transform Group(string name,Transform parent)
        { var g=new GameObject(name); g.transform.SetParent(parent,false); return g.transform; }
        static GameObject Box(string name,Transform parent,float x,float y,float z,float sx,float sy,float sz,Material material=null)
        {
            if(sx<=.00001f||sy<=.00001f||sz<=.00001f) throw new Exception("Non-positive geometry: "+name);
            var g=new GameObject(name); g.transform.SetParent(parent,false);g.transform.localPosition=new Vector3(x,y,z);g.transform.localScale=new Vector3(sx,sy,sz);
            g.AddComponent<MeshFilter>().sharedMesh=unitBox;g.AddComponent<MeshRenderer>().sharedMaterial=material?material:wallMat;
            g.AddComponent<BoxCollider>();g.isStatic=true;return g;
        }
        static Bounds CombinedBounds(GameObject go)
        {
            var rs=go.GetComponentsInChildren<Renderer>(true);if(rs.Length==0)throw new Exception("No mesh renderers in "+go.name);
            var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);return b;
        }
        static void Render(Camera cam,bool plan)
        {
            float size=Mathf.Max(CombinedBounds(root.gameObject).size.x,CombinedBounds(root.gameObject).size.z);
            var renderers=root.GetComponentsInChildren<Renderer>().Where(r=>r.gameObject.activeInHierarchy).ToArray();
            var bounds=renderers[0].bounds;foreach(var r in renderers)bounds.Encapsulate(r.bounds);
            var target=bounds.center;
            cam.orthographic=true;cam.aspect=1.2f;
            cam.transform.position=target+(plan?new Vector3(0,size*4,0):new Vector3(-size*2,size*2.3f,-size*3));
            cam.transform.LookAt(target);
            float ex=0,ey=0;
            for(int k=0;k<8;k++)
            {
                var corner=new Vector3((k&1)==0?bounds.min.x:bounds.max.x,(k&2)==0?bounds.min.y:bounds.max.y,(k&4)==0?bounds.min.z:bounds.max.z);
                var projected=cam.transform.InverseTransformPoint(corner);ex=Mathf.Max(ex,Mathf.Abs(projected.x));ey=Mathf.Max(ey,Mathf.Abs(projected.y));
            }
            cam.orthographicSize=1.08f*Mathf.Max(ey,ex/cam.aspect);
            var otherLights=UnityEngine.Object.FindObjectsByType<Light>().Where(l=>l.enabled && l.gameObject.scene!=cam.gameObject.scene).ToArray();
            foreach(var l in otherLights)l.enabled=false;
            var otherRenderers=UnityEngine.Object.FindObjectsByType<Renderer>().Where(r=>r.enabled&&r.gameObject.scene!=cam.gameObject.scene).ToArray();
            foreach(var r in otherRenderers)r.enabled=false;
            var rt=new RenderTexture(1200,1000,24);cam.targetTexture=rt;
            ulong used=0;for(int i=0;i<SceneManager.sceneCount;i++)used|=EditorSceneManager.GetSceneCullingMask(SceneManager.GetSceneAt(i));
            ulong isolated=1;while((used&isolated)!=0&&isolated!=0)isolated<<=1;
            if(isolated==0)throw new Exception("No free scene culling mask for isolated review render");
            ulong originalMask=EditorSceneManager.GetSceneCullingMask(cam.gameObject.scene),originalOverride=cam.overrideSceneCullingMask;
            EditorSceneManager.SetSceneCullingMask(cam.gameObject.scene,isolated);cam.overrideSceneCullingMask=isolated;
            try{cam.Render();}finally{EditorSceneManager.SetSceneCullingMask(cam.gameObject.scene,originalMask);cam.overrideSceneCullingMask=originalOverride;foreach(var l in otherLights)l.enabled=true;foreach(var r in otherRenderers)r.enabled=true;}
            var previous=RenderTexture.active;RenderTexture.active=rt;
            var tex=new Texture2D(1200,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1200,1000),0,0);tex.Apply();
            File.WriteAllBytes($"{Review}/{Key(current)}_{(plan?"plan":"cutaway")}.png",tex.EncodeToPNG());
            RenderTexture.active=previous;cam.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(tex);
        }
        static void ExportObj(Transform model,string path)
        {
            var sb=new System.Text.StringBuilder("# Shift Chapters 03 04 05 and connections fixed architecture; metres; OBJ right-handed Y up; negate X when converting to Unity.\n");int offset=1;
            var inv=System.Globalization.CultureInfo.InvariantCulture;
            foreach(var mf in model.GetComponentsInChildren<MeshFilter>())
            {
                sb.AppendLine("o "+mf.name.Replace(' ','_'));
                var mesh=mf.sharedMesh;
                foreach(var v in mesh.vertices)
                {
                    var p=model.InverseTransformPoint(mf.transform.TransformPoint(v));
                    // OBJ is right-handed; Unity's importer mirrors X when converting back.
                    sb.Append("v ").Append((-p.x).ToString("G9",inv)).Append(' ').Append(p.y.ToString("G9",inv)).Append(' ').Append(p.z.ToString("G9",inv)).AppendLine();
                }
                foreach(var normal in mesh.normals)
                {
                    var n = mf.transform.localToWorldMatrix.inverse.transpose.MultiplyVector(normal).normalized;
                    sb.Append("vn ").Append((-n.x).ToString("G9",inv)).Append(' ').Append(n.y.ToString("G9",inv)).Append(' ').Append(n.z.ToString("G9",inv)).AppendLine();
                }
                var triangles=mesh.triangles;
                for(int i=0;i<triangles.Length;i+=3)
                {
                    int a=offset+triangles[i],b=offset+triangles[i+1],c=offset+triangles[i+2];
                    sb.AppendLine($"f {c}//{c} {b}//{b} {a}//{a}");
                }
                offset+=mesh.vertexCount;
            }
            File.WriteAllText(path,sb.ToString());
        }
 }
}
