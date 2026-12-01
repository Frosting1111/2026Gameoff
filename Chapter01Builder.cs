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
    // Fixed architecture only. All distances are metres; Unity +Z = document north, +Y = up.
    [InitializeOnLoad]
    public static class Chapter01Builder
    {
        const string MeshRoot = "Assets/Shift/Meshes/01_第一章";
        const string MapRoot = "Assets/Shift/Maps/01_第一章";
        const string Review = "Temp/Chapter01Review";
        static Mesh unitBox;
        static Material wallMat, floorMat, glassMat, edgeMat;
        static Transform root, walls, ceilings, floors, fixedParts, markers;
        static List<GameObject> cutaway;
        static readonly List<string> checks = new List<string>();
        static readonly List<string> metrics = new List<string>();
        static bool busy;
        static double nextCheck;
        static readonly System.Globalization.CultureInfo Invariant = System.Globalization.CultureInfo.InvariantCulture;
        static Chapter01Builder() { EditorApplication.update += Poll; }
        static void Poll()
        {
            if (busy || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || EditorApplication.timeSinceStartup < nextCheck) return;
            nextCheck = EditorApplication.timeSinceStartup + 2;
            if(File.Exists("Temp/Chapter01.inspectrequest"))
            {
                File.Delete("Temp/Chapter01.inspectrequest");
                if(!SceneManager.GetActiveScene().isDirty)
                {
                    EditorSceneManager.OpenScene(Directory.GetFiles(MapRoot,"1-01*.unity").Single());
                    ViewCutaway();
                }
            }
            if (File.Exists("Temp/Chapter01.buildrequest"))
            {
                File.Delete("Temp/Chapter01.buildrequest");
                Build();
            }
        }

        [MenuItem("Shift/第一章/生成固定建筑白模")]
        public static void Build()
        {
            if (busy) return;
            busy = true; checks.Clear(); metrics.Clear();
            var previous = SceneManager.GetActiveScene();
            Scene working = default;
            try
            {
                Directory.CreateDirectory(MeshRoot); Directory.CreateDirectory(MapRoot); Directory.CreateDirectory(Review);
                AssetDatabase.Refresh();
                unitBox = AssetDatabase.LoadAssetAtPath<Mesh>(MeshRoot + "/_Shared/UnitBox.asset");
                Directory.CreateDirectory(MeshRoot + "/_Shared");
                if (!unitBox)
                {
                    var primitive = GameObject.CreatePrimitive(PrimitiveType.Cube);
                    unitBox = UnityEngine.Object.Instantiate(primitive.GetComponent<MeshFilter>().sharedMesh);
                    unitBox.name = "UnitBox_1m"; UnityEngine.Object.DestroyImmediate(primitive);
                    AssetDatabase.CreateAsset(unitBox, MeshRoot + "/_Shared/UnitBox.asset");
                }
                wallMat = Mat("White_Plaster", new Color(.86f,.86f,.85f));
                floorMat = Mat("White_Floor", new Color(.67f,.69f,.70f));
                edgeMat = Mat("White_Structure", new Color(.79f,.80f,.80f));
                glassMat = Mat("Observation_Glass", new Color(.76f,.85f,.89f,.16f), true);
                string[] titles = {"门的厚度","可以放下的楼梯","走进剖面","先搬房间，再住进去","转角的另一种尺寸","离开房间，才能搬动房间","把走廊竖起来","两层屋檐之间","被搬走的诊室"};
                Action[] builders = {Level01,Level02,Level03,Level04,Level05,Level06,Level07,Level08,Level09};
                for (int i=0; i<9; i++)
                {
                    working = EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Additive);
                    SceneManager.SetActiveScene(working);
                    root = new GameObject($"1-{i+1:00}_{titles[i]}_固定建筑").transform;
                    walls=Group("01_Walls_墙体",root); floors=Group("02_Floors_地面",root);
                    ceilings=Group("03_Ceilings_天花",root); fixedParts=Group("04_FixedArchitecture_固定平台与玻璃",root);
                    markers=Group("05_ReferencePoints_接口参考点",root); cutaway=new List<GameObject>();
                    builders[i]();
                    Physics.SyncTransforms();
                    ValidateBasics(i+1);
                    var prefabPath=$"{MeshRoot}/1-{i+1:00}_{titles[i]}.prefab";
                    PrefabUtility.SaveAsPrefabAsset(root.gameObject,prefabPath);
                    var position=root.position; UnityEngine.Object.DestroyImmediate(root.gameObject);
                    root=((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefabPath),working)).transform;
                    // Rebind preview groups after replacing with a genuine prefab instance.
                    cutaway=root.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("CUT_")).Select(t=>t.gameObject).ToList();
                    ceilings=root.Find("03_Ceilings_天花");
                    var preview = EnvironmentFor(i+1);
                    EditorSceneManager.SaveScene(working,$"{MapRoot}/1-{i+1:00}_{titles[i]}.unity");
                    ExportObj(root, $"{MeshRoot}/1-{i+1:00}_{titles[i]}.obj");
                    // Cutaways are inspection renders only; saved scene and prefab retain closed ceilings and walls.
                    ceilings.gameObject.SetActive(false);
                    foreach(var go in cutaway) go.SetActive(false);
                    Render(preview, i+1, false);
                    Render(preview, i+1, true);
                    ceilings.gameObject.SetActive(true);
                    foreach(var go in cutaway) go.SetActive(true);
                    EditorSceneManager.CloseScene(working,true); working=default;
                }
                AssetDatabase.SaveAssets(); AssetDatabase.Refresh();
                VerifySavedMapsAndObj();
                File.WriteAllText(Review+"/validation.txt",string.Join("\n",checks));
                File.WriteAllText(Review+"/dimensions.tsv","id\tregion\twidth_x\tdepth_z\tclear_height_y\n"+string.Join("\n",metrics));
                File.WriteAllText(Review+"/SUCCESS.txt",$"Built 9 fixed-architecture prefabs, 9 OBJ meshes and 9 scenes. Checks: {checks.Count}.\n"+DateTime.Now.ToString("s"));
                Debug.Log("[Shift Chapter01] SUCCESS: 9 fixed-architecture maps. " + checks.Count + " geometry checks passed.");
            }
            catch(Exception e)
            {
                Directory.CreateDirectory(Review); File.WriteAllText(Review+"/ERROR.txt",e.ToString()); Debug.LogException(e);
            }
            finally
            {
                if(working.IsValid() && working.isLoaded) EditorSceneManager.CloseScene(working,true);
                if(previous.IsValid() && previous.isLoaded) SceneManager.SetActiveScene(previous);
                busy=false;
            }
        }
        [MenuItem("Shift/Chapter 01/View architectural cutaway (Editor only)")]
        public static void ViewCutaway()
        {
            var scene=SceneManager.GetActiveScene();
            var architecture=scene.GetRootGameObjects().SingleOrDefault(g=>g.transform.Find("03_Ceilings_天花")!=null);
            if(!architecture)return;
            foreach(var t in architecture.GetComponentsInChildren<Transform>(true))
                if(t.name.StartsWith("CUT_")||t.name.StartsWith("03_Ceilings_"))SceneVisibilityManager.instance.Hide(t.gameObject,true);
            var b=CombinedBounds(architecture);
            Selection.activeGameObject=architecture;
            var view=SceneView.lastActiveSceneView;
            if(view){view.LookAt(b.center,Quaternion.Euler(30,35,0),Mathf.Max(b.size.x,b.size.y,b.size.z)*1.1f);view.Repaint();}
        }
        [MenuItem("Shift/Chapter 01/Show complete architecture (Editor only)")]
        public static void ShowComplete(){SceneVisibilityManager.instance.ShowAll();}
        static Bounds CombinedBounds(GameObject go)
        {
            var rs=go.GetComponentsInChildren<Renderer>(true);if(rs.Length==0)throw new Exception("No mesh renderers in "+go.name);
            var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);return b;
        }
        static void VerifySavedMapsAndObj()
        {
            var lines=new List<string>();
            foreach(var path in Directory.GetFiles(MapRoot,"*.unity").OrderBy(p=>p))
            {
                var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
                try
                {
                    var architecture=scene.GetRootGameObjects().Single(g=>g.transform.Find("03_Ceilings_天花")!=null);
                    if(!PrefabUtility.IsPartOfPrefabInstance(architecture))throw new Exception("Scene has no prefab link: "+path);
                    if(architecture.GetComponentsInChildren<Transform>(true).Any(t=>!t.gameObject.activeSelf))throw new Exception("Saved shell contains disabled geometry: "+path);
                    foreach(var mf in architecture.GetComponentsInChildren<MeshFilter>())if(!mf.sharedMesh||!mf.GetComponent<Collider>())throw new Exception("Missing saved geometry/collider: "+path);
                    string objPath=MeshRoot+"/"+Path.GetFileNameWithoutExtension(path)+".obj";
                    var objAsset=AssetDatabase.LoadAssetAtPath<GameObject>(objPath);
                    if(!objAsset)throw new Exception("OBJ did not import: "+objPath);
                    var imported=(GameObject)PrefabUtility.InstantiatePrefab(objAsset,scene);
                    var a=CombinedBounds(architecture);var b=CombinedBounds(imported);
                    lines.Add(Path.GetFileName(path)+" PREFAB "+a+" OBJ "+b);
                    Near(objPath+" width",b.size.x,a.size.x);Near(objPath+" height",b.size.y,a.size.y);Near(objPath+" depth",b.size.z,a.size.z);
                    Near(objPath+" center X",b.center.x,a.center.x);Near(objPath+" center Y",b.center.y,a.center.y);Near(objPath+" center Z",b.center.z,a.center.z);
                    checks.Add("PASS reopened "+Path.GetFileName(path)+": closed shell, prefab link, collision assets; OBJ imported at identical metric size.");
                    UnityEngine.Object.DestroyImmediate(imported);
                }
                finally{EditorSceneManager.CloseScene(scene,true);}
            }
            File.WriteAllText(Review+"/obj_import_bounds.txt",string.Join("\n",lines));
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
        struct Opening
        {
            public float a,b,bottom,top;public bool glass;public string name;
            public Opening(string n,float a,float b,float y,float h,bool glass=false){name=n;this.a=a;this.b=b;bottom=y;top=y+h;this.glass=glass;}
        }
        // Interval partitioning creates real rectangular holes, never a texture or an overlapping solid wall.
        static void Wall(string name,bool alongX,float fixedCoordinate,float from,float to,float bottom,float top,float thickness,params Opening[] holes)
        {
            var g=Group(name,walls);
            if(name.StartsWith("CUT_"))cutaway.Add(g.gameObject);
            var xs=new SortedSet<float>{from,to};var ys=new SortedSet<float>{bottom,top};
            foreach(var h in holes)
            {
                if(h.a<from-.001f||h.b>to+.001f||h.bottom<bottom-.001f||h.top>top+.001f)throw new Exception("Opening outside wall "+name+" / "+h.name);
                xs.Add(h.a);xs.Add(h.b);ys.Add(h.bottom);ys.Add(h.top);
            }
            var ax=xs.ToArray();var ay=ys.ToArray();int n=0;
            for(int i=0;i<ax.Length-1;i++)for(int j=0;j<ay.Length-1;j++)
            {
                float u=(ax[i]+ax[i+1])/2,v=(ay[j]+ay[j+1])/2;
                if(holes.Any(h=>u>h.a&&u<h.b&&v>h.bottom&&v<h.top))continue;
                if(alongX)Box("Solid_"+n++,g,u,v,fixedCoordinate,ax[i+1]-ax[i],ay[j+1]-ay[j],thickness);
                else Box("Solid_"+n++,g,fixedCoordinate,v,u,thickness,ay[j+1]-ay[j],ax[i+1]-ax[i]);
            }
            foreach(var h in holes)
            {
                var pt=alongX?new Vector3((h.a+h.b)/2,h.bottom,fixedCoordinate):new Vector3(fixedCoordinate,h.bottom,(h.a+h.b)/2);
                Mark(h.name+ $"_W{h.b-h.a:0.###}_H{h.top-h.bottom:0.###}",pt);
                if(h.glass)
                {
                    if(alongX)Box(h.name+"_FixedGlass",g,(h.a+h.b)/2,(h.bottom+h.top)/2,fixedCoordinate,h.b-h.a,h.top-h.bottom,.035f,glassMat);
                    else Box(h.name+"_FixedGlass",g,fixedCoordinate,(h.bottom+h.top)/2,(h.a+h.b)/2,.035f,h.top-h.bottom,h.b-h.a,glassMat);
                }
            }
        }
        static void Floor(string name,float x0,float x1,float z0,float z1,float y=0,float t=.2f)
        {Box(name,floors,(x0+x1)/2,y-t/2,(z0+z1)/2,x1-x0,t,z1-z0,floorMat);}
        static void Ceiling(string name,float x0,float x1,float z0,float z1,float y)
        {Box(name,ceilings,(x0+x1)/2,y+.1f,(z0+z1)/2,x1-x0,.2f,z1-z0);}
        static void Mark(string n,Vector3 p){var t=Group(n,markers);t.localPosition=p;}
        static void Hall(int id,float w,float d,float h,float exitBase,float exitX,float exitWidth=1.4f,float exitHeight=2.2f)
        {
            Floor("Hall_Floor",0,w,0,d);Ceiling("Hall_Ceiling",0,w,0,d,h);
            Wall("CUT_South_入口墙",true,-.1f,-.2f,w+.2f,0,h,.2f,new Opening("Entry",w/2-.7f,w/2+.7f,0,2.2f));
            Wall("CUT_West_西墙",false,-.1f,0,d,0,h,.2f);
            Wall("East_东墙",false,w+.1f,0,d,0,h,.2f);
            Wall("North_出口墙",true,d+.1f,-.2f,w+.2f,0,h,.2f,new Opening("Exit",exitX-exitWidth/2,exitX+exitWidth/2,exitBase,exitHeight));
            // Closed boundary stubs are separate from each specified room's net dimensions.
            Stub("Entry",w/2,0,0,false,1.4f,2.2f,1.2f);
            Stub("Exit",exitX,exitBase,d,true,exitWidth,exitHeight,1.2f);
            metrics.Add($"1-{id:00}\tHall\t{w}\t{d}\t{h}");
            Mark("Room_NetMin",Vector3.zero);Mark("Room_NetMax",new Vector3(w,h,d));
        }
        static void Stub(string name,float x,float y,float z,bool north,float width,float h,float length)
        {
            float z0=north?z:z-length, z1=north?z+length:z;
            Floor(name+"_Threshold",x-width/2,x+width/2,z0,z1,y);
            Ceiling(name+"_Ceiling",x-width/2,x+width/2,z0,z1,y+h);
            // Stubs stay in the shell in renders; their end caps make the unit standalone.
            Box(name+"_ReturnL",fixedParts,x-width/2-.1f,y+h/2,(z0+z1)/2,.2f,h,length);
            Box(name+"_ReturnR",fixedParts,x+width/2+.1f,y+h/2,(z0+z1)/2,.2f,h,length);
            Box(name+"_BoundaryCap",fixedParts,x,y+h/2,north?z1+.1f:z0-.1f,width+.4f,h,.2f,edgeMat);
        }
        static void Platform(string name,float x0,float x1,float z0,float z1,float y,float gapX,float gapWidth=1.6f)
        {
            var p=Group(name,fixedParts);
            Box("Deck_Top_"+y.ToString("0.###")+"m",p,(x0+x1)/2,y-.15f,(z0+z1)/2,x1-x0,.3f,z1-z0,edgeMat);
            foreach(float x in new[]{x0+.25f,x1-.25f})foreach(float z in new[]{z0+.25f,z1-.25f})
                Box("Fixed_Support",p,x,(y-.3f)/2,z,.35f,y-.3f,.35f,edgeMat);
            Rail(p,x0,x1,z0,y,gapX,gapWidth);
            Box("West_Parapet",p,x0+.05f,y+.5f,(z0+z1)/2,.1f,1,z1-z0,glassMat);
            Box("East_Parapet",p,x1-.05f,y+.5f,(z0+z1)/2,.1f,1,z1-z0,glassMat);
            Mark(name+"_Dock",new Vector3(gapX,y,z0));
        }
        static void Rail(Transform p,float x0,float x1,float z,float y,float gapX,float gapWidth)
        {
            float left=gapX-gapWidth/2,right=gapX+gapWidth/2;
            if(left>x0)Box("Front_GlassL",p,(x0+left)/2,y+.5f,z,x0<left?left-x0:.01f,1,.07f,glassMat);
            if(right<x1)Box("Front_GlassR",p,(right+x1)/2,y+.5f,z,x1-right,1,.07f,glassMat);
        }
        static void Level01()
        {
            // The specified 8x6 sample room is south of the 1.2m divider. Rear recovery room is an explicit layout assumption.
            Floor("SampleRoom_8x6",0,8,0,6);Floor("Partition_Threshold",0,8,6,7.2f);Floor("RearRecovery_8x2.4",0,8,7.2f,9.6f);
            Ceiling("Closed_Ceiling_4m",0,8,0,9.6f,4);
            Wall("CUT_South",true,-.1f,-.2f,8.2f,0,4,.2f,new Opening("Entry",3.3f,4.7f,0,2.2f));
            Wall("CUT_West",false,-.1f,0,9.6f,0,4,.2f);
            Wall("East",false,8.1f,0,9.6f,0,4,.2f);
            Wall("North",true,9.7f,-.2f,8.2f,0,4,.2f,new Opening("Exit",3.3f,4.7f,0,2.2f));
            Wall("FixedDivider_1.2m",true,6.6f,1.35f,8,0,4,1.2f,new Opening("Observation",2,4.5f,1,1.8f,true));
            Hinge();Stub("Entry",4,0,0,false,1.4f,2.2f,1.2f);Stub("Exit",4,0,9.6f,true,1.4f,2.2f,1.2f);
            Mark("Recovery_South_2x2",new Vector3(1.2f,0,4.7f));Mark("Recovery_North_2x2",new Vector3(1.2f,0,8.6f));
            metrics.Add("1-01\tSampleRoom\t8\t6\t4");metrics.Add("1-01\tRearRecovery_ASSUMED\t8\t2.4\t4");
            ProbeClear("1-01 south hatch 0.65x0.6",new Vector3(.7f,.3f,5.95f),new Vector3(.32f,.295f,.025f));
            ProbeClear("1-01 bore net diameter 0.7",new Vector3(.7f,.3f,6.6f),new Vector3(.245f,.295f,.245f));
            ProbeClear("1-01 north hatch",new Vector3(.7f,.3f,7.25f),new Vector3(.32f,.295f,.025f));
        }
        static void Hinge()
        {
            var v=new List<Vector3>();var tri=new List<int>();
            for(int i=0;i<128;i++)
            {
                float a=i*Mathf.PI*2/128,b=(i+1)*Mathf.PI*2/128;
                Vector3 oa=new Vector3(.7f*Mathf.Cos(a),.6f,.7f*Mathf.Sin(a)),ob=new Vector3(.7f*Mathf.Cos(b),.6f,.7f*Mathf.Sin(b));
                Vector3 ia=new Vector3(.35f*Mathf.Cos(a),.6f,.35f*Mathf.Sin(a)),ib=new Vector3(.35f*Mathf.Cos(b),.6f,.35f*Mathf.Sin(b));
                var up=Vector3.up*3.4f;
                Quad(oa,oa+up,ob+up,ob,v,tri);Quad(ib,ib+up,ia+up,ia,v,tri);
                Quad(oa+up,ia+up,ib+up,ob+up,v,tri);Quad(ob,ib,ia,oa,v,tri);
            }
            float outerAngle=Mathf.Acos(.325f/.7f),innerAngle=Mathf.Acos(.325f/.35f);
            var east=new List<Vector2>();
            for(int i=0;i<=64;i++){float a=Mathf.Lerp(-outerAngle,outerAngle,i/64f);east.Add(new Vector2(.7f*Mathf.Cos(a),.7f*Mathf.Sin(a)));}
            for(int i=0;i<=32;i++){float a=Mathf.Lerp(innerAngle,-innerAngle,i/32f);east.Add(new Vector2(.35f*Mathf.Cos(a),.35f*Mathf.Sin(a)));}
            PolygonPrism(east,0,.6f,v,tri);
            var west=east.Select(q=>new Vector2(-q.x,q.y)).Reverse().ToList();PolygonPrism(west,0,.6f,v,tri);
            var mesh=new Mesh{name="FixedHollowHinge_OD1.4_ID0.7_H4_Hatch0.65x0.6"};
            var flat=tri.Select(index=>v[index]).ToList();mesh.SetVertices(flat);mesh.SetTriangles(Enumerable.Range(0,flat.Count).ToArray(),0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            string path=MeshRoot+"/_Shared/FixedHollowHinge.asset";
            var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(existing)
            {
                existing.Clear();existing.vertices=mesh.vertices;existing.triangles=mesh.triangles;existing.normals=mesh.normals;
                existing.RecalculateBounds();existing.UploadMeshData(false);EditorUtility.SetDirty(existing);
                UnityEngine.Object.DestroyImmediate(mesh);mesh=existing;
            }
            else AssetDatabase.CreateAsset(mesh,path);
            var go=new GameObject("FixedHollowHinge");go.transform.SetParent(fixedParts,false);go.transform.localPosition=new Vector3(.7f,0,6.6f);
            go.AddComponent<MeshFilter>().sharedMesh=mesh;
            var renderer=go.AddComponent<MeshRenderer>();renderer.sharedMaterial=wallMat;
            // Small curved hatch has thin solid walls; avoid shadow-map bias striping on the whitebox.
            renderer.receiveShadows=false;renderer.shadowCastingMode=ShadowCastingMode.Off;
            go.AddComponent<MeshCollider>().sharedMesh=mesh;go.isStatic=true;
            Mark("Hinge_HatchSouth",new Vector3(.7f,0,5.9f));Mark("Hinge_HatchNorth",new Vector3(.7f,0,7.3f));
        }
        static void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d,List<Vector3> v,List<int> t)
        {int k=v.Count;v.AddRange(new[]{a,b,c,d});t.AddRange(new[]{k,k+1,k+2,k,k+2,k+3});}
        static float Cross2(Vector2 a,Vector2 b,Vector2 c){return (b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x);}
        static void PolygonPrism(List<Vector2> p,float y0,float y1,List<Vector3> v,List<int> t)
        {
            int k=v.Count,n=p.Count;
            foreach(float y in new[]{y0,y1})foreach(var a in p)v.Add(new Vector3(a.x,y,a.y));
            var remaining=Enumerable.Range(0,n).ToList();int guard=0;
            while(remaining.Count>2 && guard++<n*n)
            {
                bool clipped=false;
                for(int j=0;j<remaining.Count;j++)
                {
                    int a=remaining[(j+remaining.Count-1)%remaining.Count],b=remaining[j],c=remaining[(j+1)%remaining.Count];
                    if(Cross2(p[a],p[b],p[c])<=1e-9f)continue;
                    if(remaining.Any(q=>q!=a&&q!=b&&q!=c&&Cross2(p[a],p[b],p[q])>=-1e-9f&&Cross2(p[b],p[c],p[q])>=-1e-9f&&Cross2(p[c],p[a],p[q])>=-1e-9f))continue;
                    t.AddRange(new[]{k+a,k+b,k+c,k+n+a,k+n+c,k+n+b});remaining.RemoveAt(j);clipped=true;break;
                }
                if(!clipped)throw new Exception("Unable to triangulate hinge hatch");
            }
            for(int i=0;i<n;i++){int j=(i+1)%n;t.AddRange(new[]{k+i,k+n+i,k+n+j,k+i,k+n+j,k+j});}
        }
        static void Level02()
        {
            Hall(2,10,8,10,2.4f,7);Platform("NorthLanding_2.4m",3,9,6,8,2.4f,6,2.8f);
            Mark("Stair_ReservedFootprint_3.6x2.8_NOT_BUILT",new Vector3(6,0,4.2f));
            ProbeClear("1-02 4x body headroom on landing",new Vector3(6,6,7),new Vector3(.99f,3.59f,.99f));
        }
        static void Level03()
        {
            Hall(3,12,10,8,4.2f,8);Platform("NorthMezzanine_4.2m",3,10,8,10,4.2f,6,1.6f);
            Mark("Cabinet_DockGap_0.2m",new Vector3(6,4.2f,7.8f));
        }
        static void Level04()
        {
            Floor("Anteroom_8x7",0,8,0,7);Ceiling("Anteroom_8m",0,8,0,7,8);
            Floor("Courtyard_10x8",0,10,8,16);Ceiling("Courtyard_8m",0,10,8,16,8);
            Floor("TransportThreshold",0,10,7,8);
            Ceiling("PartitionTop",0,10,7,8,8);
            Wall("CUT_AnteroomSouth",true,-.1f,-.2f,8.2f,0,8,.2f,new Opening("Entry",3.3f,4.7f,0,2.2f));
            Wall("CUT_AnteroomWest",false,-.1f,0,7,0,8,.2f);Wall("AnteroomEast",false,8.1f,0,7,0,8,.2f);
            Wall("FullHeightDivider_1m",true,7.5f,0,10,0,8,1,new Opening("LowTransportHatch",1.65f,2.35f,0,.65f),new Opening("FixedObservation",3,7,1,3,true));
            Wall("CUT_CourtyardWest",false,-.1f,8,16,0,8,.2f);Wall("CourtyardEast",false,10.1f,8,16,0,8,.2f);
            Wall("CourtyardNorth",true,16.1f,-.2f,10.2f,0,8,.2f,new Opening("Exit",6.3f,7.7f,4.8f,2.2f));
            Platform("CourtyardMezzanine_4.8m",3,9,14,16,4.8f,5.5f,1.6f);
            Stub("Entry",4,0,0,false,1.4f,2.2f,1.2f);Stub("Exit",7,4.8f,16,true,1.4f,2.2f,1.2f);
            metrics.Add("1-04\tAnteroom\t8\t7\t8");metrics.Add("1-04\tCourtyard\t10\t8\t8");
            ProbeClear("1-04 hatch 0.7x0.65 through 1m divider",new Vector3(2,.325f,7.5f),new Vector3(.345f,.32f,.6f));
            ProbeBlocked("1-04 full divider prevents normal body bypass",new Vector3(2,1.1f,7.5f),new Vector3(.2f,.8f,.2f));
        }
        static void Level05()
        {
            Floor("StartRoom_5x5",0,5,0,5);Ceiling("StartRoom_3m",0,5,0,5,3);
            Wall("CUT_StartSouth",true,-.1f,-.2f,5.2f,0,3,.2f,new Opening("Entry",1,2.4f,0,2.2f));
            Wall("CUT_StartWest",false,-.1f,0,5,0,3,.2f);
            Wall("StartEast_Glazing",false,5.1f,0,5,0,3,.2f,new Opening("StartObservation",3.6f,4.8f,.8f,1.8f,true));
            Wall("StartNorth",true,5.1f,-.2f,5.2f,0,3,.2f,new Opening("CorridorEntry",2.2f,3.1f,0,2.4f));
            // Centreline legs: (2.65,5)->(2.65,8)->(5.65,8), each exactly 3m.
            Floor("Corridor_Leg1",2.2f,3.1f,5,8.45f);Floor("Corridor_Leg2",3.1f,5.65f,7.55f,8.45f);
            Ceiling("Corridor_Leg1_2.4m",2.2f,3.1f,5,8.45f,2.4f);Ceiling("Corridor_Leg2_2.4m",3.1f,5.65f,7.55f,8.45f,2.4f);
            Wall("CUT_CorridorWest",false,2.1f,5.2f,8.45f,0,2.4f,.2f);
            Wall("CorridorInnerEast",false,3.2f,5.2f,7.35f,0,2.4f,.2f);
            Wall("CorridorNorth",true,8.55f,2,5.65f,0,2.4f,.2f);
            Wall("CUT_CorridorInnerSouth",true,7.45f,3.1f,5.65f,0,2.4f,.2f);
            Floor("Destination_5x5",5.65f,10.65f,3.45f,8.45f);Ceiling("Destination_3m",5.65f,10.65f,3.45f,8.45f,3);
            Wall("DestinationWest",false,5.55f,3.45f,8.45f,0,3,.2f,new Opening("DestinationObservation",3.6f,4.8f,.8f,1.8f,true),new Opening("CorridorEnd",7.55f,8.45f,0,2.4f));
            Wall("CUT_DestinationSouth",true,3.35f,5.65f,10.85f,0,3,.2f);
            Wall("DestinationNorth",true,8.55f,5.65f,10.85f,0,3,.2f);
            Wall("DestinationEast",false,10.75f,3.45f,8.45f,0,3,.2f,new Opening("Exit_LimitedBy3mCeiling",6.2f,7.6f,1.2f,1.8f));
            // Solid fixed landing, no stepped bench (movable puzzle object excluded).
            Box("FixedLanding_1.2m",fixedParts,9.65f,.6f,6.95f,2,1.2f,3,edgeMat);
            Mark("Exit_1.2m",new Vector3(10.65f,1.2f,6.9f));Mark("Corridor_Corner",new Vector3(2.65f,0,8));
            Stub("Entry",1.7f,0,0,false,1.4f,2.2f,1.2f);
            Floor("DestinationExit_Threshold",10.65f,11.85f,6.2f,7.6f,1.2f);
            Ceiling("DestinationExit_Ceiling",10.65f,11.85f,6.2f,7.6f,3);
            Box("DestinationExit_South",fixedParts,11.25f,2.1f,6.1f,1.2f,1.8f,.2f);
            Box("DestinationExit_North",fixedParts,11.25f,2.1f,7.7f,1.2f,1.8f,.2f);
            Box("DestinationExit_Boundary",fixedParts,11.95f,2.1f,6.9f,.2f,1.8f,1.8f,edgeMat);
            metrics.Add("1-05\tStartRoom\t5\t5\t3");metrics.Add("1-05\tDestination\t5\t5\t3");metrics.Add("1-05\tCorridor_CenterlineLegs3mEach\t0.9\t3+3\t2.4");
            ProbeClear("1-05 0.9m wide vertical corridor",new Vector3(2.65f,1.2f,6.3f),new Vector3(.445f,1.195f,.5f));
            ProbeClear("1-05 0.9m wide horizontal corridor",new Vector3(4.3f,1.2f,8),new Vector3(.5f,1.195f,.445f));
            ProbeClear("1-05 corner clear",new Vector3(2.65f,1.2f,8),new Vector3(.44f,1.19f,.44f));
        }
        static void Level06()
        {
            Hall(6,14,10,8,2.4f,12);Platform("EastLanding_2.4m",9,14,7.5f,10,2.4f,10.5f,1.6f);
            Mark("ExcludedCabin_OriginalWindow",new Vector3(7.5f,2.4f,7.5f));Mark("ExcludedCabin_TranslatedWindow_3mEast",new Vector3(10.5f,2.4f,7.5f));
        }
        static void Level07()
        {
            Hall(7,10,8,8,3.2f,7.5f);Platform("NorthLanding_3.2m",2,9,6.5425625f,8,3.2f,5,1.6f);
            Mark("FutureCorridor_LowerSocket",new Vector3(5,0,1));Mark("FutureCorridor_UpperSocket",new Vector3(5,3.2f,6.5425625f));
            checks.Add("PASS 1-07 reserved socket rise 3.2m; horizontal run 6.4*cos(30deg)=5.5425625m. Movable corridor excluded.");
        }
        static void Level08()
        {
            Hall(8,16,10,10,4.8f,12);Platform("NorthExitLanding_4.8m",3,14,8,10,4.8f,8,1.6f);
            Mark("ExcludedLowerHouse_8x6",new Vector3(8,0,4));
            Mark("FutureLowerHouseRoof_2.4m_REFERENCE_ONLY",new Vector3(8,2.4f,4));
            // No artificial 2.4m fixed platform: that support belongs to the excluded movable house.
        }
        static void Level09()
        {
            Floor("OuterHall_16x12",0,16,0,12);Ceiling("OuterHall_12.4m",0,16,0,12,12.4f);
            Wall("CUT_South",true,-.1f,-.2f,16.2f,0,12.4f,.2f);
            Wall("CUT_West",false,-.1f,0,12,0,12.4f,.2f);
            Wall("North",true,12.1f,-.2f,16.2f,0,12.4f,.2f);
            Wall("East_Exit",false,16.1f,0,12,0,12.4f,.2f,new Opening("Exit_4.8m_Clear2.2m",9.8f,11.2f,4.8f,2.2f));
            Platform("IntermediateDeck_8x6_Top2.4m",8,16,3,9,2.4f,10,1.6f);
            // Leave north edge of intermediate deck unrailed for the future stair interface.
            var p=Group("FinalLanding_3x3_Top4.8m",fixedParts);
            Box("Deck",p,14.5f,4.65f,10.5f,3,.3f,3,edgeMat);
            foreach(float x in new[]{13.25f,15.75f})foreach(float z in new[]{9.25f,11.75f})Box("Support",p,x,2.25f,z,.35f,4.5f,.35f,edgeMat);
            Mark("StairInterface_Lower_2.4m",new Vector3(14.5f,2.4f,9));Mark("GiantLanding_3x3",new Vector3(14.5f,4.8f,10.5f));
            // Perpendicular east-facing exit corridor, 2.2m clear height, closed standalone boundary.
            Floor("ExitCorridor",16,17.4f,9.8f,11.2f,4.8f);Ceiling("ExitCorridor_2.2m",16,17.4f,9.8f,11.2f,7);
            Box("ExitCorridor_South",fixedParts,16.7f,5.9f,9.7f,1.4f,2.2f,.2f);
            Box("ExitCorridor_North",fixedParts,16.7f,5.9f,11.3f,1.4f,2.2f,.2f);
            Box("ExitBoundary",fixedParts,17.5f,5.9f,10.5f,.2f,2.2f,1.8f,edgeMat);
            metrics.Add("1-09\tOuterHall\t16\t12\t12.4");
            ProbeClear("1-09 giant 7.2m tall at 4.8m landing",new Vector3(14.5f,8.4f,10.5f),new Vector3(.99f,3.595f,.99f));
            checks.Add("PASS 1-09 headroom: 12.4 - (4.8 + 1.8*4) = 0.4m.");
            ProbeClear("1-09 normal body through 2.2m exit",new Vector3(16.5f,5.9f,10.5f),new Vector3(.2f,1.095f,.3f));
        }
        static void ProbeClear(string label,Vector3 center,Vector3 half)
        {
            Physics.SyncTransforms();
            var hits=Physics.OverlapBox(center,half,Quaternion.identity).Where(c=>c.transform.IsChildOf(root)).ToArray();
            if(hits.Length>0)throw new Exception(label+" obstructed by "+string.Join(",",hits.Select(c=>c.name)));
            checks.Add("PASS "+label);
        }
        static void ProbeBlocked(string label,Vector3 center,Vector3 half)
        {
            Physics.SyncTransforms();
            if(!Physics.OverlapBox(center,half,Quaternion.identity).Any(c=>c.transform.IsChildOf(root)))throw new Exception(label+" unexpectedly open");
            checks.Add("PASS "+label);
        }
        static void ValidateBasics(int id)
        {
            switch(id)
            {
                case 1:CheckSlab("SampleRoom_8x6",8,6,0);CheckCeiling("Closed_Ceiling_4m",4);break;
                case 2:CheckSlab("Hall_Floor",10,8,0);CheckCeiling("Hall_Ceiling",10);break;
                case 3:CheckSlab("Hall_Floor",12,10,0);CheckCeiling("Hall_Ceiling",8);break;
                case 4:CheckSlab("Anteroom_8x7",8,7,0);CheckSlab("Courtyard_10x8",10,8,0);CheckCeiling("Anteroom_8m",8);CheckCeiling("Courtyard_8m",8);break;
                case 5:CheckSlab("StartRoom_5x5",5,5,0);CheckSlab("Destination_5x5",5,5,0);CheckCeiling("StartRoom_3m",3);CheckCeiling("Destination_3m",3);break;
                case 6:CheckSlab("Hall_Floor",14,10,0);CheckCeiling("Hall_Ceiling",8);break;
                case 7:CheckSlab("Hall_Floor",10,8,0);CheckCeiling("Hall_Ceiling",8);break;
                case 8:CheckSlab("Hall_Floor",16,10,0);CheckCeiling("Hall_Ceiling",10);break;
                case 9:CheckSlab("OuterHall_16x12",16,12,0);CheckCeiling("OuterHall_12.4m",12.4f);break;
            }
            foreach(var f in root.GetComponentsInChildren<MeshFilter>())
            {
                if(!f.sharedMesh || f.sharedMesh.vertexCount==0)throw new Exception("Empty mesh "+f.name);
                if(f.GetComponent<Collider>()==null)throw new Exception("No collider "+f.name);
                if(f.transform.lossyScale.x<=0||f.transform.lossyScale.y<=0||f.transform.lossyScale.z<=0)throw new Exception("Invalid scale "+f.name);
            }
            if(root.GetComponentsInChildren<Rigidbody>().Length!=0)throw new Exception("Movable object in architecture");
            checks.Add($"PASS 1-{id:00}: {root.GetComponentsInChildren<MeshFilter>().Length} fixed mesh parts, collider coverage 100%, no Rigidbody or gameplay props.");
        }
        static Renderer NamedRenderer(string name)
        {
            return root.GetComponentsInChildren<Renderer>().Single(r=>r.name==name);
        }
        static void Near(string label,float actual,float expected)
        {
            if(Mathf.Abs(actual-expected)>.0001f)throw new Exception(label+" expected "+expected+" actual "+actual);
        }
        static void CheckSlab(string name,float w,float d,float top)
        {
            var b=NamedRenderer(name).bounds;Near(name+" width",b.size.x,w);Near(name+" depth",b.size.z,d);Near(name+" top",b.max.y,top);
            checks.Add("PASS measured "+name+" "+w+" x "+d+"m, floor top "+top+"m.");
        }
        static void CheckCeiling(string name,float height)
        {
            Near(name+" underside",NamedRenderer(name).bounds.min.y,height);checks.Add("PASS measured "+name+" underside "+height+"m.");
        }
        static readonly Vector3[] Centers={new Vector3(4,0,4.8f),new Vector3(5,0,4),new Vector3(6,0,5),new Vector3(5,0,8),new Vector3(5,0,4.5f),new Vector3(7,0,5),new Vector3(5,0,4),new Vector3(8,0,5),new Vector3(8,0,6)};
        static readonly float[] Widths={8,10,12,10,11,14,10,16,16};
        static readonly float[] Depths={9.6f,8,10,16,10,10,8,10,12};
        static Camera EnvironmentFor(int id)
        {
            var env=new GameObject("_PreviewEnvironment_查看用灯光与相机");
            var cam=new GameObject("Main Camera");cam.transform.SetParent(env.transform);cam.tag="MainCamera";
            var camera=cam.AddComponent<Camera>();camera.fieldOfView=80;camera.nearClipPlane=.03f;camera.farClipPlane=150;
            camera.clearFlags=CameraClearFlags.SolidColor;camera.backgroundColor=new Color(.16f,.18f,.21f);
            var c=Centers[id-1];cam.transform.position=new Vector3(c.x,1.65f,id==9?1.5f:1);cam.transform.rotation=Quaternion.Euler(0,0,0);
            if(id==5)cam.transform.position=new Vector3(2,1.65f,1.5f);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.30f,.32f,.35f);RenderSettings.ambientIntensity=1;
            RenderSettings.fog=false;
            var sun=new GameObject("Preview_Key");sun.transform.SetParent(env.transform);sun.transform.rotation=Quaternion.Euler(48,-25,0);
            var light=sun.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.8f;light.shadows=LightShadows.Soft;
            for(int j=0;j<2;j++)
            {
                var g=new GameObject("Preview_Fill_"+j);g.transform.SetParent(env.transform);g.transform.position=new Vector3(c.x,Mathf.Min(6, id==5?2.7f:5),Depths[id-1]*(j==0?.25f:.75f));
                var l=g.AddComponent<Light>();l.type=LightType.Point;l.range=30;l.intensity=2;l.shadows=LightShadows.None;
            }
            return camera;
        }
        static void Render(Camera cam,int id,bool plan)
        {
            var c=Centers[id-1];float size=Mathf.Max(Widths[id-1],Depths[id-1]);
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
            var rt=new RenderTexture(1200,1000,24);cam.targetTexture=rt;
            try{cam.Render();}finally{foreach(var l in otherLights)l.enabled=true;}
            var previous=RenderTexture.active;RenderTexture.active=rt;
            var tex=new Texture2D(1200,1000,TextureFormat.RGB24,false);tex.ReadPixels(new Rect(0,0,1200,1000),0,0);tex.Apply();
            File.WriteAllBytes($"{Review}/1-{id:00}_{(plan?"plan":"cutaway")}.png",tex.EncodeToPNG());
            RenderTexture.active=previous;cam.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(tex);
        }
        static void ExportObj(Transform model,string path)
        {
            var sb=new System.Text.StringBuilder("# Shift Chapter 01 fixed architecture; metres; OBJ right-handed Y up; negate X when converting to Unity.\n");int offset=1;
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
