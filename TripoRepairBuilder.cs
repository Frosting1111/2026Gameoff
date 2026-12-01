using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.Rendering.Universal;
using Shift.Gameplay;

namespace Shift.Art
{
    public static class TripoRepairBuilder
    {
        const string Root="Assets/TripoModels/Corrected";
        [Serializable] public class Config {public Item[] items;}
        [Serializable] public class Item
        {
            public string id,name,source,model,action,usage,notes;
            public bool keepAppearance;
            public float[] size;
            public float validationModelScale,stepHeight,slopeDegrees;
            public Point[] route;
        }
        [Serializable] public class Point{public float[] position;public float bodyScale;}
        static Dictionary<string,Material> mats=new Dictionary<string,Material>();
        static Vector3 V(float[] p){return new Vector3(p[0],p[1],p[2]);}
        static Config Data(){return JsonUtility.FromJson<Config>(File.ReadAllText("Assets/Shift/Editor/TripoRepairConfig.json"));}
        static Bounds BoundsOf(GameObject go)
        {
            var rs=go.GetComponentsInChildren<Renderer>(true).Where(r=>r.enabled).ToArray();var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);return b;
        }
        static Material Mat(string name)
        {
            if(mats.ContainsKey(name))return mats[name];
            string p=Root+"/Materials/"+name+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(p);
            if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,p);}
            Color c=Color.white;
            switch(name){case "Oak":c=new Color(.67f,.48f,.29f);break;case "Cream":c=new Color(.84f,.78f,.65f);break;case "Teal":c=new Color(.30f,.47f,.44f);break;case "Salmon":c=new Color(.76f,.39f,.32f);break;case "Slate":c=new Color(.30f,.34f,.35f);break;case "Metal":case "SilverBack":c=new Color(.65f,.69f,.7f);break;case "Mirror":c=new Color(.93f,.95f,.96f);break;case "Glass":c=new Color(.67f,.84f,.83f,.08f);break;case "Light":c=new Color(1,.93f,.75f);break;}
            m.SetColor("_BaseColor",c);m.SetFloat("_Smoothness",name=="Mirror"?.995f:.42f);m.SetFloat("_Metallic",name=="Mirror"?1:name=="Metal"||name=="SilverBack"?.85f:0);
            if(name=="Glass")
            {
                m.SetFloat("_Surface",1);m.SetFloat("_Blend",0);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);m.SetFloat("_ZWrite",0);m.SetFloat("_Cull",0);m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.renderQueue=3000;
            }
            m.enableInstancing=true;EditorUtility.SetDirty(m);mats[name]=m;return m;
        }
        static void Normalize(GameObject go,Vector3 size)
        {
            var b=BoundsOf(go);go.transform.localScale=Vector3.Scale(go.transform.localScale,new Vector3(size.x/b.size.x,size.y/b.size.y,size.z/b.size.z));
            b=BoundsOf(go);go.transform.position-=new Vector3(b.center.x,b.min.y,b.center.z);
        }
        static void SetupCore(GameObject model,bool visible,string id)
        {
            foreach(var f in model.GetComponentsInChildren<MeshFilter>(true))
            {
                var r=f.GetComponent<MeshRenderer>();if(!r)continue;
                var key=r.sharedMaterial?r.sharedMaterial.name.Split(' ')[0]:"Cream";r.sharedMaterial=Mat(key);r.enabled=visible;
                if(f.name.StartsWith("SILVER_"))continue; // one physical aperture plane; the silver back is its visual reverse
                // FBX meshes can use centimetre vertices with a 100x node transform. Bake the
                // collider in metres so PhysX does not collapse the thin ramp slab during cooking.
                var cg=new GameObject(f.name);cg.transform.SetParent(model.transform.parent,false);
                var mesh=new Mesh();mesh.name=id+"_"+f.name;
                mesh.vertices=f.sharedMesh.vertices.Select(v=>cg.transform.InverseTransformPoint(f.transform.TransformPoint(v))).ToArray();
                var indices=f.sharedMesh.triangles;
                if(f.transform.localToWorldMatrix.determinant<0)for(int i=0;i<indices.Length;i+=3){int swap=indices[i];indices[i]=indices[i+1];indices[i+1]=swap;}
                mesh.triangles=indices;mesh.RecalculateNormals();mesh.RecalculateBounds();
                var mp=Root+"/CollisionMeshes/"+id+"_"+f.name+".asset";
                var saved=AssetDatabase.LoadAssetAtPath<Mesh>(mp);
                if(saved){EditorUtility.CopySerialized(mesh,saved);UnityEngine.Object.DestroyImmediate(mesh);mesh=saved;}else AssetDatabase.CreateAsset(mesh,mp);
                var collider=cg.AddComponent<MeshCollider>();collider.sharedMesh=mesh;collider.convex=true;
                cg.transform.SetParent(f.transform.parent,true);
                if(f.name.StartsWith("MEMBRANE_")){collider.isTrigger=true;}
                if(f.name.StartsWith("GLASS_"))cg.AddComponent<ShiftGlass>();
            }
        }
        static void AddMirror(GameObject root,Transform t,Item item)
        {
            var renderer=t.GetComponent<Renderer>();if(!renderer)return;
            foreach(var c in root.GetComponentsInChildren<MeshCollider>().Where(c=>c.name==t.name).ToArray())UnityEngine.Object.DestroyImmediate(c.gameObject);
            var apertureCollider=t.gameObject.AddComponent<BoxCollider>();apertureCollider.center=t.GetComponent<MeshFilter>().sharedMesh.bounds.center;apertureCollider.size=t.GetComponent<MeshFilter>().sharedMesh.bounds.size;
            var p=new GameObject("OpticalPlane").transform;p.SetParent(root.transform,false);p.position=renderer.bounds.center;
            var normal=t.name.Contains("Embedded")?Vector3.left:Vector3.back;p.rotation=Quaternion.LookRotation(normal,Vector3.up);
            var b=renderer.bounds;p.position+=normal*Mathf.Min(b.size.x,Mathf.Min(b.size.y,b.size.z))*.51f;
            var reflection=t.gameObject.AddComponent<TripoMirrorSurface>();reflection.plane=p;reflection.screen=renderer;
            if(item.id!="P06")
            {
                var portal=t.gameObject.AddComponent<ShiftPortal>();portal.stableId=item.id;portal.surface=p;portal.screen=renderer;portal.aperture=new Vector2(t.name.Contains("Embedded")?b.size.z:b.size.x,b.size.y);portal.worldRoot=root.transform;
            }
        }
        static void AddCanvas(GameObject root,string id)
        {
            var material=AssetDatabase.LoadAssetAtPath<Material>(Root+"/Materials/"+id+"_Canvas.mat");
            if(!material)
            {
                var texture=new Texture2D(256,192,TextureFormat.RGB24,false);texture.name=id+"_Art";
                for(int y=0;y<192;y++)for(int x=0;x<256;x++)
                {
                    Color c=new Color(.87f,.83f,.71f);
                    if((x-167)*(x-167)+(y-129)*(y-129)<1400)c=new Color(.77f,.42f,.33f);
                    if(y<43+x*.14f)c=new Color(.31f,.48f,.45f);
                    if(id=="P22"&&x>60&&x<200&&y<40+((x-60)/35)*24)c=new Color(.75f,.41f,.32f);
                    texture.SetPixel(x,y,c);
                }
                texture.Apply();File.WriteAllBytes(Root+"/Materials/"+id+"_Art.png",texture.EncodeToPNG());UnityEngine.Object.DestroyImmediate(texture);AssetDatabase.ImportAsset(Root+"/Materials/"+id+"_Art.png");
                material=new Material(Shader.Find("Universal Render Pipeline/Lit"));material.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(Root+"/Materials/"+id+"_Art.png"));material.SetFloat("_Smoothness",.1f);material.SetFloat("_Cull",0);AssetDatabase.CreateAsset(material,Root+"/Materials/"+id+"_Canvas.mat");
            }
            var b=BoundsOf(root);var canvas=GameObject.CreatePrimitive(PrimitiveType.Quad);canvas.name="PICTURE_ReplaceableCanvas";canvas.transform.SetParent(root.transform,false);canvas.transform.position=new Vector3(b.center.x,b.center.y,b.min.z-.002f);canvas.transform.localScale=new Vector3(b.size.x*.83f,b.size.y*.8f,1);UnityEngine.Object.DestroyImmediate(canvas.GetComponent<Collider>());canvas.GetComponent<Renderer>().sharedMaterial=material;
        }
        [MenuItem("Shift/Tripo模型/生成修正版道具库")]
        public static string BuildAll()
        {
            Directory.CreateDirectory(Root+"/Prefabs");Directory.CreateDirectory(Root+"/Materials");Directory.CreateDirectory(Root+"/CollisionMeshes");Directory.CreateDirectory("ArtSource/TripoReview/Corrected");AssetDatabase.Refresh();
            mats.Clear();foreach(var n in new[]{"Oak","Cream","Teal","Salmon","Slate","Metal","Mirror","SilverBack","Glass","Light"})Mat(n);
            var report=new List<string>{"id\taction\tsource\tprefab\tmeshCount\ttriangles\tcolliders\twidth\theight\tdepth"};
            foreach(var item in Data().items)
            {
                var root=new GameObject(item.id+"_"+item.name);GameObject core=null;
                try
                {
                    if(!string.IsNullOrEmpty(item.model))
                    {
                        core=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(item.model));core.name="Structure";core.transform.SetParent(root.transform,false);core.transform.rotation=Quaternion.Euler(0,180,0)*core.transform.rotation;SetupCore(core,!item.keepAppearance,item.id);
                    }
                    if(item.keepAppearance)
                    {
                        var visual=new GameObject("OriginalAppearance");visual.transform.SetParent(root.transform,false);
                        var imported=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(item.source));imported.transform.SetParent(visual.transform,false);
                        imported.transform.rotation=Quaternion.Euler(0,item.source.EndsWith(".fbx")?90:180,0)*imported.transform.rotation;
                        Normalize(visual,new Vector3(item.size[0],item.size[2],item.size[1]));
                        if(core==null)
                        {
                            // Furnishing collisions preserve leg gaps and do not seal any puzzle aperture.
                            foreach(var f in visual.GetComponentsInChildren<MeshFilter>())
                            {var c=f.gameObject.AddComponent<MeshCollider>();c.sharedMesh=f.sharedMesh;c.convex=false;}
                        }
                    }
                    if(!item.keepAppearance)foreach(var t in core.GetComponentsInChildren<Transform>().Where(t=>t&&t.name.StartsWith("MIRROR_")&&t.GetComponent<Renderer>()).ToArray())AddMirror(root,t,item);
                    if(item.id=="P22"||item.id=="P23")AddCanvas(root,item.id);
                    var info=root.AddComponent<TripoModelInfo>();info.propId=item.id;info.displayName=item.name;info.sourceAsset=item.source;info.repairAction=item.action;info.usage=item.usage;info.notes=item.notes;info.referenceSize=new Vector3(item.size[0],item.size[2],item.size[1]);
                    var path=Root+"/Prefabs/"+root.name+".prefab";PrefabUtility.SaveAsPrefabAsset(root,path);
                    var b=BoundsOf(root);var fs=root.GetComponentsInChildren<MeshFilter>();
                    report.Add(string.Join("\t",new[]{item.id,item.action,item.source,path,fs.Length.ToString(),fs.Sum(f=>f.sharedMesh.triangles.Length/3).ToString(),root.GetComponentsInChildren<Collider>().Length.ToString(),b.size.x.ToString("F3"),b.size.y.ToString("F3"),b.size.z.ToString("F3")}));
                }
                finally{UnityEngine.Object.DestroyImmediate(root);}
            }
            AssetDatabase.SaveAssets();File.WriteAllLines("ArtSource/TripoReview/asset-audit.tsv",report);return "Built 42 corrected prop prefabs";
        }
        public static string BuildVariants()
        {
            var data=Data();
            var clinic=data.items.First(i=>i.id=="P19");var go=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Prefabs/P19_"+clinic.name+".prefab"));
            try{go.name="P19_1-06_诊室4.8x3.8x3.4";go.transform.localScale=new Vector3(.96f,1,.95f);go.GetComponent<TripoModelInfo>().notes+="；1-06 尺寸变体。";PrefabUtility.SaveAsPrefabAsset(go,Root+"/Prefabs/"+go.name+".prefab");}finally{UnityEngine.Object.DestroyImmediate(go);}
            var house=data.items.First(i=>i.id=="P20");go=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Prefabs/P20_"+house.name+".prefab"));
            try
            {
                go.name="P20_5-01_双膜无镜坡道屋";
                foreach(var surface in go.GetComponentsInChildren<TripoMirrorSurface>()){var r=surface.screen;UnityEngine.Object.DestroyImmediate(surface);r.sharedMaterial=Mat("Salmon");r.name="MEMBRANE_Exit";r.GetComponent<Collider>().isTrigger=true;}
                foreach(var portal in go.GetComponentsInChildren<ShiftPortal>())UnityEngine.Object.DestroyImmediate(portal);
                go.GetComponent<TripoModelInfo>().notes+="；5-01 普通背板/色膜出口，无镜面。";PrefabUtility.SaveAsPrefabAsset(go,Root+"/Prefabs/"+go.name+".prefab");
            }
            finally{UnityEngine.Object.DestroyImmediate(go);}
            AssetDatabase.SaveAssets();return "Built two PDF variants";
        }
        public static string CaptureMirrorProof()
        {
            var previous=SceneManager.GetActiveScene();var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(scene);
            RenderTexture rt=null;Texture2D image=null;
            try
            {
                var origin=new Vector3(10000,0,10000);
                var mirror=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Prefabs/P06_薄框普通镜面板.prefab"));mirror.transform.position=origin;
                var camera=new GameObject("Mirror proof camera").AddComponent<Camera>();camera.enabled=false;camera.transform.position=origin+new Vector3(.15f,1.15f,-3.2f);camera.transform.LookAt(origin+new Vector3(0,1.1f,0));camera.fieldOfView=44;camera.nearClipPlane=.05f;camera.farClipPlane=25;camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.22f,.28f,.31f);
                var cube=GameObject.CreatePrimitive(PrimitiveType.Cube);cube.name="Object behind camera, visible only in mirror";cube.transform.position=origin+new Vector3(-.3f,1,-4.2f);cube.transform.localScale=new Vector3(.55f,1.1f,.4f);cube.GetComponent<Renderer>().sharedMaterial=Mat("Salmon");
                var sphere=GameObject.CreatePrimitive(PrimitiveType.Sphere);sphere.transform.position=origin+new Vector3(.4f,1.5f,-4.5f);sphere.transform.localScale=Vector3.one*.5f;sphere.GetComponent<Renderer>().sharedMaterial=Mat("Teal");
                var light=new GameObject("Proof light").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.8f;light.transform.rotation=Quaternion.Euler(35,-25,0);
                rt=new RenderTexture(960,960,24,RenderTextureFormat.ARGB32);rt.Create();var request=new UniversalRenderPipeline.SingleCameraRequest{destination=rt};RenderPipeline.SubmitRenderRequest(camera,request);RenderPipeline.SubmitRenderRequest(camera,request);
                var old=RenderTexture.active;RenderTexture.active=rt;image=new Texture2D(960,960,TextureFormat.RGB24,false);image.ReadPixels(new Rect(0,0,960,960),0,0);image.Apply();RenderTexture.active=old;
                File.WriteAllBytes("ArtSource/TripoReview/mirror-proof.png",image.EncodeToPNG());
                return "Captured reflection of two objects behind the camera";
            }
            finally{if(image)UnityEngine.Object.DestroyImmediate(image);if(rt){rt.Release();UnityEngine.Object.DestroyImmediate(rt);}EditorSceneManager.CloseScene(scene,true);SceneManager.SetActiveScene(previous);}
        }
        public static string CaptureAll()
        {
            foreach(var p in AssetDatabase.FindAssets("t:Prefab",new[]{Root+"/Prefabs"}).Select(AssetDatabase.GUIDToAssetPath))
                TripoSourceReview.Capture(p,"ArtSource/TripoReview/Corrected/"+Path.GetFileNameWithoutExtension(p)+".png");
            return "Captured corrected prefabs";
        }
        public static string ValidateRoutes()
        {
            var lines=new List<string>{"id\tscale\tsamples\tblocked\tunsupported\tdetail"};
            var setup=EditorSceneManager.GetSceneManagerSetup();var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            var failures=0;
            try
            {
                foreach(var item in Data().items.Where(i=>i.route!=null&&i.route.Length>0))
                {
                    var prefab=AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Prefabs/"+item.id+"_"+item.name+".prefab");var go=UnityEngine.Object.Instantiate(prefab);SceneManager.MoveGameObjectToScene(go,scene);go.transform.position=new Vector3(5000,0,5000);go.transform.localScale=Vector3.one*item.validationModelScale;
                    if(item.id=="P16")go.transform.rotation=Quaternion.Euler(0,0,30);
                    // The P20 exit is crossed in B. Its screen collider changes state; the shell remains solid.
                    if(item.id=="P20")foreach(var portal in go.GetComponentsInChildren<ShiftPortal>())portal.screen.GetComponent<Collider>().isTrigger=true;
                    Physics.SyncTransforms();var path=go.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("ROUTE_")).OrderBy(t=>t.name).ToArray();
                    var samples=new List<Tuple<Vector3,float,int>>();
                    for(int i=0;i<path.Length;i++)
                    {
                        float body=item.route[i].bodyScale;
                        int steps=i==0?1:Mathf.Max(1,Mathf.CeilToInt(Vector3.Distance(path[i-1].position,path[i].position)/.04f));
                        for(int j=1;j<=steps;j++)samples.Add(Tuple.Create(i==0?path[i].position:Vector3.Lerp(path[i-1].position,path[i].position,(float)j/steps),i==0?body:Mathf.Min(body,item.route[i-1].bodyScale),i));
                    }
                    var details=new List<string>();int blocked=0,unsupported=0;
                    foreach(var sample in samples)
                    {
                        int index=sample.Item3;float s=sample.Item2,rad=.25f*s-.004f,height=1.8f*s;
                        // A vertical capsule standing on a slope needs its spherical foot above the centreline contact.
                        float slope=item.id=="P16"?30:item.slopeDegrees;
                        float skin=.008f+rad*(1/Mathf.Cos(slope*Mathf.Deg2Rad)-1);
                        var foot=sample.Item1+Vector3.up*skin;var a=foot+Vector3.up*rad;var b=foot+Vector3.up*(height-rad);
                        var hits=Physics.OverlapCapsule(a,b,rad,~0,QueryTriggerInteraction.Ignore).Where(c=>c.transform.IsChildOf(go.transform)).ToArray();
                        if(hits.Length>0){blocked++;if(details.Count<16)details.Add(index+":"+string.Join(",",hits.Select(c=>c.name)));}
                        // The first connector starts on the host room floor outside the model.
                        if(index>1&&index<path.Length-1&&!Physics.Raycast(foot+Vector3.up*.06f,Vector3.down,.14f,~0,QueryTriggerInteraction.Ignore))unsupported++;
                    }
                    failures+=blocked+unsupported;lines.Add(item.id+"\t"+item.validationModelScale+"\t"+samples.Count+"\t"+blocked+"\t"+unsupported+"\t"+string.Join(";",details));UnityEngine.Object.DestroyImmediate(go);
                }
            }
            finally{EditorSceneManager.CloseScene(scene,true);}
            File.WriteAllLines("ArtSource/TripoReview/route-validation.tsv",lines);return "Route problems: "+failures+". "+string.Join(" | ",lines.Skip(1));
        }
        [MenuItem("Shift/Tripo模型/创建修正版检视场景")]
        public static string CreateShowroom()
        {
            var previous=SceneManager.GetActiveScene();var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(scene);
            var camera=new GameObject("OverviewCamera").AddComponent<Camera>();camera.transform.position=new Vector3(21,32,-25);camera.transform.LookAt(new Vector3(21,0,17.5f));camera.orthographic=true;camera.orthographicSize=25;camera.farClipPlane=150;camera.backgroundColor=new Color(.24f,.28f,.29f);camera.clearFlags=CameraClearFlags.SolidColor;
            var light=new GameObject("MainLight").AddComponent<Light>();light.type=LightType.Directional;light.intensity=1.4f;light.transform.rotation=Quaternion.Euler(50,-25,0);
            foreach(var item in Data().items)
            {
                int index=int.Parse(item.id.Substring(1))-1;var go=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(Root+"/Prefabs/"+item.id+"_"+item.name+".prefab"),scene);go.transform.position=new Vector3((index%7)*7,0,(index/7)*7);
                var label=new GameObject(item.id+" label");label.transform.position=go.transform.position+new Vector3(0,.025f,-1.4f);label.transform.rotation=Quaternion.Euler(90,0,0);var tm=label.AddComponent<TextMesh>();tm.text=item.id;tm.fontSize=50;tm.characterSize=.05f;tm.anchor=TextAnchor.MiddleCenter;tm.color=new Color(.18f,.25f,.25f);
            }
            var floor=GameObject.CreatePrimitive(PrimitiveType.Cube);floor.name="ShowroomFloor";floor.transform.position=new Vector3(21,-.12f,17.5f);floor.transform.localScale=new Vector3(51,.2f,46);floor.GetComponent<Renderer>().sharedMaterial=Mat("Cream");
            Directory.CreateDirectory(Root+"/Scenes");EditorSceneManager.SaveScene(scene,Root+"/Scenes/Tripo_Corrected_Review.unity");EditorSceneManager.CloseScene(scene,true);SceneManager.SetActiveScene(previous);return Root+"/Scenes/Tripo_Corrected_Review.unity";
        }
    }
}
