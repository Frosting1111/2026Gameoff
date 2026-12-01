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
    // Fixed architecture only; conditional interfaces and mobile cabins are reference transforms.
    [InitializeOnLoad]
    public static class Chapter02Builder
    {
        const string MeshRoot="Assets/Shift/Meshes/02_第二章";
        const string MapRoot="Assets/Shift/Maps/02_第二章";
        const string Review="Temp/Chapter02Review";
        static Mesh unitBox;
        static Material wallMat,floorMat,glassMat,edgeMat;
        static Transform root,walls,ceilings,floors,fixedParts,markers;
        static List<GameObject> cutaway;
        static readonly List<string> checks=new List<string>();
        static readonly List<string> metrics=new List<string>();
        static readonly List<string> interfaces=new List<string>();
        static readonly List<Area> areas=new List<Area>();
        static readonly List<Panel> panels=new List<Panel>();
        static readonly List<Hole> holes=new List<Hole>();
        static readonly List<Socket> sockets=new List<Socket>();
        static readonly List<Travel> travels=new List<Travel>();
        static int level;
        static bool busy;
        static double nextCheck;
        static readonly System.Globalization.CultureInfo Invariant=System.Globalization.CultureInfo.InvariantCulture;
        static readonly string[] Titles={"墙是两个房间的接缝","同一片灰色","中间房不是中间色","把房间推到另一边","门洞由背面决定","借一整面墙","交叉口不是固定的","不是四个独立房间","候诊室的重新分配"};
        static Chapter02Builder(){EditorApplication.update+=Poll;}
        static void Poll()
        {
            if(busy||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode||EditorApplication.timeSinceStartup<nextCheck)return;
            nextCheck=EditorApplication.timeSinceStartup+2;
            if(File.Exists("Temp/Chapter02.buildrequest")){File.Delete("Temp/Chapter02.buildrequest");Build();}
            if(File.Exists("Temp/Chapter02.inspectrequest"))
            {
                File.Delete("Temp/Chapter02.inspectrequest");
                if(!Enumerable.Range(0,SceneManager.sceneCount).Any(i=>SceneManager.GetSceneAt(i).isDirty))
                {EditorSceneManager.OpenScene(MapRoot+"/2-01_"+Titles[0]+".unity");ViewCutaway();}
            }
        }
        [MenuItem("Shift/第二章/生成固定建筑白模")]
        public static void Build()
        {
            if(busy)return;
            busy=true;checks.Clear();metrics.Clear();interfaces.Clear();
            var previous=SceneManager.GetActiveScene();Scene working=default;
            try
            {
                Directory.CreateDirectory(MeshRoot+"/_Shared");Directory.CreateDirectory(MapRoot);Directory.CreateDirectory(Review);
                if(File.Exists(Review+"/SUCCESS.txt"))File.Delete(Review+"/SUCCESS.txt");
                if(File.Exists(Review+"/ERROR.txt"))File.Delete(Review+"/ERROR.txt");
                AssetDatabase.Refresh();
                unitBox=AssetDatabase.LoadAssetAtPath<Mesh>("Assets/Shift/Meshes/01_第一章/_Shared/UnitBox.asset");
                if(!unitBox)throw new Exception("Chapter 01 unit box missing.");
                wallMat=Mat("White_Plaster",new Color(.86f,.86f,.85f));floorMat=Mat("White_Floor",new Color(.67f,.69f,.70f));
                edgeMat=Mat("White_Structure",new Color(.79f,.80f,.80f));glassMat=Mat("Observation_Glass",new Color(.76f,.85f,.89f,.16f),true);
                Action[] builders={Level01,Level02,Level03,Level04,Level05,Level06,Level07,Level08,Level09};
                for(level=1;level<=9;level++)
                {
                    areas.Clear();panels.Clear();holes.Clear();sockets.Clear();travels.Clear();cutaway=new List<GameObject>();
                    working=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(working);
                    root=new GameObject($"2-{level:00}_{Titles[level-1]}_固定建筑").transform;
                    walls=Group("01_Walls_永久墙体",root);floors=Group("02_Floors_固定地面",root);ceilings=Group("03_Ceilings_天花",root);
                    fixedParts=Group("04_FixedArchitecture_固定玻璃与轨道",root);markers=Group("05_ReferencePoints_接口与滑舱预留",root);
                    builders[level-1]();BuildPanels();Validate();
                    File.WriteAllText(Review+"/2-"+level.ToString("00")+"_layout.json",JsonUtility.ToJson(new LayoutSnapshot{id=level,areas=areas,panels=panels,holes=holes,sockets=sockets,travels=travels},true));
                    string stem=$"2-{level:00}_{Titles[level-1]}";
                    string prefab=MeshRoot+"/"+stem+".prefab";
                    PrefabUtility.SaveAsPrefabAsset(root.gameObject,prefab);UnityEngine.Object.DestroyImmediate(root.gameObject);
                    root=((GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(prefab),working)).transform;
                    ceilings=root.Find("03_Ceilings_天花");
                    cutaway=root.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("CUT_")).Select(t=>t.gameObject).ToList();
                    var camera=EnvironmentFor(level);
                    EditorSceneManager.SaveScene(working,MapRoot+"/"+stem+".unity");ExportObj(root,MeshRoot+"/"+stem+".obj");
                    ceilings.gameObject.SetActive(false);foreach(var go in cutaway)go.SetActive(false);
                    Render(camera,level,false);Render(camera,level,true);
                    ceilings.gameObject.SetActive(true);foreach(var go in cutaway)go.SetActive(true);
                    EditorSceneManager.CloseScene(working,true);working=default;
                }
                AssetDatabase.SaveAssets();AssetDatabase.Refresh();VerifySaved();
                File.WriteAllText(MapRoot+"/验证结果.txt",string.Join("\n",checks));
                File.WriteAllText(MapRoot+"/净尺寸记录.tsv","id\tregion\twidth_x\tdepth_z\tclear_height_y\tsource\n"+string.Join("\n",metrics));
                File.WriteAllText(MapRoot+"/接口与停位记录.tsv","id\tinterface\talongX\tfixed_coordinate\tfrom\tto\trule\n"+string.Join("\n",interfaces));
                File.WriteAllText(Review+"/SUCCESS.txt",$"9 scenes / 9 prefabs / 9 OBJ. {checks.Count} checks passed. "+DateTime.Now.ToString("s"));
                Debug.Log("[Shift Chapter02] SUCCESS: 9 fixed-architecture maps; "+checks.Count+" checks passed.");
            }
            catch(Exception e){File.WriteAllText(Review+"/ERROR.txt",e.ToString());Debug.LogException(e);}
            finally
            {
                if(working.IsValid()&&working.isLoaded)EditorSceneManager.CloseScene(working,true);
                if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);busy=false;
            }
        }
        [MenuItem("Shift/第二章/剖面查看（仅编辑器）")]
        public static void ViewCutaway()
        {
            var arch=SceneManager.GetActiveScene().GetRootGameObjects().SingleOrDefault(g=>g.name.StartsWith("2-")&&g.transform.Find("03_Ceilings_天花"));
            if(!arch)return;
            SceneVisibilityManager.instance.ShowAll();
            foreach(var t in arch.GetComponentsInChildren<Transform>(true))if(t.name.StartsWith("CUT_")||t.name.StartsWith("03_Ceilings_"))SceneVisibilityManager.instance.Hide(t.gameObject,true);
            Selection.activeGameObject=arch;var b=CombinedBounds(arch);var v=SceneView.lastActiveSceneView;
            if(v){v.LookAt(b.center,Quaternion.Euler(52,25,0),Mathf.Max(b.size.x,b.size.z)*.85f);v.Repaint();}
        }
        [MenuItem("Shift/第二章/恢复完整建筑（仅编辑器）")]
        public static void ShowComplete(){SceneVisibilityManager.instance.ShowAll();}

        [Serializable] class LayoutSnapshot{public int id;public List<Area> areas;public List<Panel> panels;public List<Hole> holes;public List<Socket> sockets;public List<Travel> travels;}
        [Serializable] class Area{public string n;public float x0,x1,z0,z1,y;public bool track;}
        [Serializable] class Panel{public bool ax;public float f,a,b;public string n;}
        [Serializable] class Hole{public bool ax;public float f,a,b,y,h;public bool glass;public string n;}
        [Serializable] class Socket{public bool ax;public float f,a,b;public string n,rule;}
        [Serializable] class Travel{public string n;public Vector3 p,q;public float w,d;}
        static void Room(string n,float x,float z,float w,float d,string source="assumed",bool slabs=true)
        {
            areas.Add(new Area{n=n,x0=x,x1=x+w,z0=z,z1=z+d});
            if(slabs){Floor(n+"_Floor",x,x+w,z,z+d);Ceiling(n+"_Ceiling",x,x+w,z,z+d,2.4f);}
            PanelAt(n+"_South",true,z-.1f,x-.2f,x+w+.2f);PanelAt(n+"_North",true,z+d+.1f,x-.2f,x+w+.2f);
            PanelAt(n+"_West",false,x-.1f,z,z+d);PanelAt(n+"_East",false,x+w+.1f,z,z+d);
            Mark(n+"_NetMin",new Vector3(x,0,z));Mark(n+"_NetMax",new Vector3(x+w,2.4f,z+d));
            Mark(n+"_SafeCenter",new Vector3(x+w/2,0,z+d/2));
            metrics.Add($"2-{level:00}\t{n}\t{w.ToString(Invariant)}\t{d.ToString(Invariant)}\t2.4\t{source}");
        }
        static float R(float v){return Mathf.Round(v*1000)/1000;}
        static void PanelAt(string n,bool ax,float f,float a,float b){panels.Add(new Panel{n=n,ax=ax,f=R(f),a=R(a),b=R(b)});}
        static void Aperture(string n,bool ax,float f,float a,float b,float y=0,float h=2.4f,bool glass=false)
        {holes.Add(new Hole{n=n,ax=ax,f=R(f),a=R(a),b=R(b),y=R(y),h=R(h),glass=glass});}
        static void Dock(string n,bool ax,float f,float a,float b,string rule)
        {
            Aperture(n,ax,f,a,b);sockets.Add(new Socket{n=n,ax=ax,f=f,a=a,b=b,rule=rule});
            var t=Group("MEMBRANE_RESERVED_"+n+"_"+rule,markers);t.localPosition=ax?new Vector3((a+b)/2,0,f):new Vector3(f,0,(a+b)/2);
            t.localScale=ax?new Vector3(b-a,2.4f,.2f):new Vector3(.2f,2.4f,b-a);
            Bridge(n,ax,f,a,b);
            interfaces.Add($"2-{level:00}\t{n}\t{ax}\t{f.ToString(Invariant)}\t{a.ToString(Invariant)}\t{b.ToString(Invariant)}\t{rule}");
        }
        static void Bridge(string n,bool ax,float f,float a,float b)
        {
            if(ax){Floor(n+"_Threshold",a,b,f-.1f,f+.1f);Ceiling(n+"_Header",a,b,f-.1f,f+.1f,2.4f);}
            else{Floor(n+"_Threshold",f-.1f,f+.1f,a,b);Ceiling(n+"_Header",f-.1f,f+.1f,a,b,2.4f);}
        }
        static void Door(string n,bool ax,float f,float c,float w=1.4f)
        {Aperture(n,ax,f,c-w/2,c+w/2,0,2.2f);Bridge(n,ax,f,c-w/2,c+w/2);}
        static void Window(string n,bool ax,float f,float a,float b){Aperture(n,ax,f,a,b,.6f,1.55f,true);}
        static void Portal(string n,bool ax,float f,float c,bool positive)
        {
            Door(n,ax,f,c);float u0=positive?f+.1f:f-1.3f,u1=positive?f+1.3f:f-.1f;
            if(ax)
            {
                Floor(n+"_Stub",c-.7f,c+.7f,u0,u1);Ceiling(n+"_StubCeiling",c-.7f,c+.7f,u0,u1,2.2f);
                Box(n+"_StubL",fixedParts,c-.8f,1.1f,(u0+u1)/2,.2f,2.2f,u1-u0);
                Box(n+"_StubR",fixedParts,c+.8f,1.1f,(u0+u1)/2,.2f,2.2f,u1-u0);
                Box(n+"_EndBoundary",fixedParts,c,1.1f,positive?u1+.1f:u0-.1f,1.8f,2.2f,.2f,edgeMat);
            }
            else
            {
                Floor(n+"_Stub",u0,u1,c-.7f,c+.7f);Ceiling(n+"_StubCeiling",u0,u1,c-.7f,c+.7f,2.2f);
                Box(n+"_StubL",fixedParts,(u0+u1)/2,1.1f,c-.8f,u1-u0,2.2f,.2f);
                Box(n+"_StubR",fixedParts,(u0+u1)/2,1.1f,c+.8f,u1-u0,2.2f,.2f);
                Box(n+"_EndBoundary",fixedParts,positive?u1+.1f:u0-.1f,1.1f,c,.2f,2.2f,1.8f,edgeMat);
            }
            Mark(n+"_SpawnOrExit",ax?new Vector3(c,0,f+(positive?-.5f:.5f)):new Vector3(f+(positive?-.5f:.5f),0,c));
        }
        static void Track(string n,float x,float z,float w,float d,float cabinW,float cabinD,Vector3 p,Vector3 q,bool slabs=true)
        {
            Room(n,x,z,w,d,"track_envelope_assumed",false);areas[areas.Count-1].track=true;areas[areas.Count-1].y=-.08f;
            if(slabs){Floor(n+"_TrackBed",x,x+w,z,z+d,-.08f);Ceiling(n+"_Ceiling",x,x+w,z,z+d,2.4f);}
            bool alongX=Mathf.Abs(q.x-p.x)>.001f;
            for(int j=0;j<2;j++)
            {
                float offset=(alongX?cabinD:cabinW)*(j==0?.2f:.8f);
                if(alongX)Box(n+"_RecessedRail",fixedParts,(x+x+w)/2,-.055f,z+offset,w,.04f,.045f,edgeMat);
                else Box(n+"_RecessedRail",fixedParts,x+offset,-.055f,(z+z+d)/2,.045f,.04f,d,edgeMat);
            }
            var travel=new Travel{n=n,p=p,q=q,w=cabinW,d=cabinD};travels.Add(travel);
            foreach(var e in new[]{p,q})
            {
                var t=Group("EXCLUDED_CABIN_"+n+"_Stop_"+(e==p?"A":"B"),markers);t.localPosition=e;t.localScale=new Vector3(cabinW,2.4f,cabinD);
            }
            Mark(n+"_Travel_"+Vector3.Distance(p,q).ToString("0.###",Invariant)+"m",(p+q)/2);
        }
        static void BuildPanels()
        {
            foreach(bool ax in new[]{true,false})
            foreach(var set in panels.Where(p=>p.ax==ax).GroupBy(p=>Mathf.RoundToInt(p.f*1000)))
            {
                float f=set.First().f;var spans=set.ToArray();var hs=holes.Where(h=>h.ax==ax&&Mathf.Abs(h.f-f)<.001f).ToArray();
                var xs=new SortedSet<float>(spans.SelectMany(p=>new[]{p.a,p.b}));var ys=new SortedSet<float>{0,2.4f};
                foreach(var h in hs){xs.Add(h.a);xs.Add(h.b);ys.Add(h.y);ys.Add(R(h.y+h.h));}
                var us=xs.ToArray();var vs=ys.ToArray();
                // South-facing walls and left boundary walls are editor-cutaway candidates.
                bool cut=spans.All(p=>p.n.EndsWith("_South")||p.n.EndsWith("_West"));
                var g=Group((cut?"CUT_":"")+(ax?"Z_":"X_")+f.ToString("0.###",Invariant),walls);if(cut)cutaway.Add(g.gameObject);
                for(int i=0;i<us.Length-1;i++)for(int j=0;j<vs.Length-1;j++)
                {
                    float u=(us[i]+us[i+1])/2,v=(vs[j]+vs[j+1])/2;
                    if(!spans.Any(p=>u>p.a&&u<p.b)||hs.Any(h=>u>h.a&&u<h.b&&v>h.y&&v<h.y+h.h))continue;
                    if(ax)Box("Permanent_Wall",g,u,v,f,us[i+1]-us[i],vs[j+1]-vs[j],.2f);
                    else Box("Permanent_Wall",g,f,v,u,.2f,vs[j+1]-vs[j],us[i+1]-us[i]);
                }
                foreach(var h in hs.Where(h=>h.glass))
                {
                    if(ax)Box(h.n+"_FixedGlass",g,(h.a+h.b)/2,h.y+h.h/2,f,h.b-h.a,h.h,.035f,glassMat);
                    else Box(h.n+"_FixedGlass",g,f,h.y+h.h/2,(h.a+h.b)/2,.035f,h.h,h.b-h.a,glassMat);
                }
            }
        }

        static void Level01()
        {
            Room("S_R40",0,0,4,4,"specified");Room("N_R70",0,4.2f,4,4,"specified");
            Dock("S_N",true,4.1f,0,4,"A_only");
            Window("SouthSection",false,-.1f,.8f,3.6f);Window("NorthSection",false,-.1f,4.6f,7.4f);
            Portal("Entry",true,-.1f,2,false);Portal("Exit",true,8.3f,2,true);
        }
        static void Level02()
        {
            Room("S_U55",0,0,4,4,"specified");Room("N_O55",0,4.2f,4,4,"specified");
            Dock("S_N_3m",true,4.1f,.5f,3.5f,"B_only");
            Window("SouthSection",false,-.1f,.8f,3.6f);Window("NorthSection",false,-.1f,4.6f,7.4f);
            Portal("Entry",true,-.1f,2,false);Portal("Exit",true,8.3f,2,true);
        }
        static void Level03()
        {
            string[] names={"S_R35","C_R65","D_U65","E_U25"};
            for(int i=0;i<4;i++){Room(names[i],i*3.2f,0,3,4,"specified");Window(names[i]+"_Section",true,-.1f,i*3.2f+.25f,i*3.2f+2.75f);}
            Dock("S_C",false,3.1f,0,4,"A_only");Dock("C_D",false,6.3f,0,4,"B_only");Dock("D_E",false,9.5f,0,4,"A_only");
            Portal("Entry",false,-.1f,2,false);Portal("Exit",false,12.7f,2,true);
            foreach(float x in new[]{1.5f,4.7f,7.9f,11.1f})Mark("SafeSwitch_1.2m_from_seam",new Vector3(x,0,2));
        }
        static void Level04()
        {
            Room("S_R30",0,0,3,4);Room("E_U60",4,7.4f,3,4);
            Track("C_R60",0,4.2f,7,3,3,3,new Vector3(1.5f,0,5.7f),new Vector3(5.5f,0,5.7f));
            Dock("S_C_WestStop",true,4.1f,0,3,"A_only");Dock("C_E_EastStop",true,7.3f,4,7,"B_only");
            Window("TrackSouthBarrier",true,4.1f,3.2f,6.8f);Window("TrackNorthBarrier",true,7.3f,.2f,3.8f);
            Window("WestTrackEnd",false,-.1f,4.5f,6.9f);Window("EastTrackEnd",false,7.1f,4.5f,6.9f);
            Portal("Entry",true,-.1f,1.5f,false);Portal("Exit",true,11.5f,5.5f,true);
        }
        static void Level05()
        {
            Room("S_R30",0,0,4,4);Room("N_R70",0,4.2f,4,4);Room("D_U30",4.2f,0,4,4);Room("E_U70",4.2f,4.2f,4,4);
            Dock("S_N",true,4.1f,0,3.8f,"A_only");Dock("D_E",true,4.1f,4.4f,8.2f,"A_only");
            Dock("S_D",false,4.1f,0,3.8f,"B_only");Dock("N_E",false,4.1f,4.4f,8.2f,"B_only");
            Box("PermanentCentralCore_NoDiagonal",fixedParts,4.1f,1.2f,4.1f,.6f,2.4f,.6f,edgeMat);
            Window("S_Section",true,-.1f,.3f,3.7f);Window("D_Section",true,-.1f,4.5f,7.9f);
            Window("N_Section",true,8.3f,.3f,3.7f);Window("E_Section",true,8.3f,4.5f,7.9f);
            Portal("Entry",false,-.1f,2,false);Portal("Exit",false,8.3f,6.2f,true);
            ProbeBlocked("2-05 permanent center blocks corner crossing",new Vector3(4.1f,1.2f,4.1f),new Vector3(.1f,1,.1f));
        }
        static void Level06()
        {
            Room("S_R30",0,-4.2f,3,4);Room("D_U60",6.2f,0,3,6);Room("P_U60",0,6.2f,3,3);Room("N_U25",0,9.4f,3,3);
            Track("C_R60",0,0,6,6,3,6,new Vector3(1.5f,0,3),new Vector3(4.5f,0,3));
            Room("EastService",9.4f,-6,1.4f,12);Room("SouthReturn",-1.6f,-6,10.8f,1.4f);Room("WestVacancyAccess",-1.6f,-4.4f,1.4f,10.4f);
            Dock("S_C_WestStop",true,-.1f,0,3,"A_only");Dock("C_D_EastStop",false,6.1f,0,6,"B_only");
            Door("D_PermanentSideDoor",false,9.3f,2);Door("EastToSouth",false,9.3f,-5.3f);Door("SouthToWest",true,-4.5f,-.9f);
            Door("VacancyEntrance",false,-.1f,1.7f);Door("VacancyToP",true,6.1f,1.5f);Dock("P_N",true,9.3f,0,3,"A_only");
            Window("WestTrackObservation",false,-.1f,3,5.6f);Window("TrackSouthBarrier",true,-.1f,3.3f,5.7f);
            Window("D_Observation",true,6.1f,6.5f,8.9f);Portal("Entry",true,-4.3f,1.5f,false);Portal("Exit",true,12.5f,1.5f,true);
        }
        static void Level07()
        {
            Room("C_R60",0,0,4,4);Room("S_R30",0,-4.2f,4,4);Room("W_U60",-4.2f,0,4,4);Room("N_U80",0,8.4f,4,4);
            Track("D_O80",4.2f,1,3,11.4f,3,3,new Vector3(5.7f,0,2.5f),new Vector3(5.7f,0,10.9f));
            Room("WestService",-5.8f,-4.4f,1.4f,8.4f);Room("SouthService",-5.8f,-6,13,1.4f);Room("EastService",7.4f,-6,1.4f,18.4f);
            Dock("S_C",true,-.1f,0,4,"A_only");Dock("C_W",false,-.1f,0,4,"B_only");Dock("C_D_SouthStop",false,4.1f,1,4,"never_A_or_B");
            Dock("D_N_NorthStop",false,4.1f,9.4f,12.4f,"B_only");Door("W_ServiceDoor",false,-4.3f,2);
            Door("WestSouthTurn",true,-4.5f,-5.1f);Door("SouthEastTurn",false,7.3f,-5.3f);
            Door("D_RearAccess_South",false,7.3f,2.5f);Door("D_ServiceFace_North",false,7.3f,10.9f);
            Window("C_NorthObservation",true,4.1f,.4f,3.6f);Window("N_SouthObservation",true,8.3f,.4f,3.6f);
            Window("TrackSouthView",true,.9f,4.5f,6.9f);Window("TrackEastView",false,7.3f,5,8.5f);
            Portal("Entry",true,-4.3f,2,false);Portal("Exit",true,12.5f,2,true);
        }
        static void Level08()
        {
            Room("S_R25",0,-4.2f,3,4);Room("E_R55",3.2f,0,4,4);Room("W_U55",-4.2f,4,4,4);Room("P_U55",-4.2f,8.2f,4,4);Room("N_U25",0,8.2f,3,4);
            Track("C_R55",0,0,3,8,3,4,new Vector3(1.5f,0,2),new Vector3(1.5f,0,6));
            Dock("S_C_SouthStop",true,-.1f,0,3,"A_only");Dock("C_E_SouthStop",false,3.1f,0,4,"A_and_B");
            Dock("C_W_NorthStop",false,-.1f,4,8,"B_only");Dock("C_N_NorthStop",true,8.1f,0,3,"never_A_or_B");
            Dock("W_P",true,8.1f,-4.2f,-.2f,"A_and_B");Dock("P_N",false,-.1f,8.2f,12.2f,"A_only");
            Box("PermanentRingCorner_NW",fixedParts,-.1f,1.2f,8.1f,.2f,2.4f,.2f,edgeMat);
            Window("E_NorthPreview",true,4.1f,3.5f,6.9f);Window("N_EastPreview",false,3.1f,8.5f,11.9f);
            Window("W_SouthPreview",true,3.9f,-3.9f,-.5f);Portal("Entry",true,-4.3f,1.5f,false);Portal("Exit",true,12.3f,1.5f,true);
        }
        static void Level09()
        {
            // The only authored hall envelope is exactly 18 x 12 x 2.4 m; internal subdivision is an explicit assumption.
            var tiles=Group("Hall18x12_FloorTiles",floors);
            float[] xs={0,4.2f,7.2f,7.4f,14.4f,18};float[] zs={0,2.2f,5.4f,8.2f,8.4f,12};
            for(int i=0;i<xs.Length-1;i++)for(int j=0;j<zs.Length-1;j++)
            {
                float x=(xs[i]+xs[i+1])/2,z=(zs[j]+zs[j+1])/2;bool track=(x>4.2f&&x<7.2f&&z>2.2f&&z<8.2f)||(x>7.4f&&x<14.4f&&z>5.4f&&z<8.4f);
                var go=Box("Hall_FloorTile",tiles,x,(track?-.08f:0)-.1f,z,xs[i+1]-xs[i],.2f,zs[j+1]-zs[j],floorMat);
            }
            Ceiling("Hall18x12_Ceiling",0,18,0,12,2.4f);
            PanelAt("Hall_South",true,-.1f,-.2f,18.2f);PanelAt("Hall_North",true,12.1f,-.2f,18.2f);PanelAt("Hall_West",false,-.1f,0,12);PanelAt("Hall_East",false,18.1f,0,12);
            metrics.Add("2-09\tOuterHall\t18\t12\t2.4\tspecified");
            Room("S_R30",.2f,0,3.8f,5.2f,"assumed",false);Room("W_U60",.2f,5.4f,3.8f,3,"assumed",false);
            Track("L_R60",4.2f,2.2f,3,6,3,3,new Vector3(5.7f,0,3.7f),new Vector3(5.7f,0,6.7f),false);
            Track("R_U80",7.4f,5.4f,7,3,3,3,new Vector3(8.9f,0,6.9f),new Vector3(12.9f,0,6.9f),false);
            Room("E_R80",14.6f,5.4f,3.2f,3,"assumed",false);
            Room("W_RearService",.2f,8.6f,8.6f,1.4f,"assumed",false);Room("P_R45",9,8.6f,1.4f,1.4f,"assumed",false);
            Room("N_R80",9,10.2f,3.4f,1.8f,"assumed",false);
            Room("VacancyReturnLeg",7.4f,3.8f,3,1.4f,"assumed",false);Room("SouthReturnRun",10.6f,3.8f,3.8f,1.4f,"assumed",false);Room("E_Return",14.6f,3.8f,3.2f,1.4f,"assumed",false);
            Dock("S_L_SouthStop",false,4.1f,2.2f,5.2f,"A_only");Dock("L_W_NorthStop",false,4.1f,5.4f,8.2f,"B_only");
            Door("W_RearDoor",true,8.5f,2.2f);Door("R_WestOperationPort",true,8.5f,8.1f);
            Door("VacancyToP",true,8.5f,9.7f);Dock("R_E_EastStop",false,14.5f,5.4f,8.4f,"B_only");
            Door("E_SideDoor",true,5.3f,16.2f);Door("E_ReturnTurn",false,14.5f,4.5f);Door("ReturnWestTurn",false,10.5f,4.5f);Door("ReturnToVacancy",true,5.3f,8.9f);
            Dock("P_N",true,10.1f,9,10.4f,"A_only");
            Window("W_Preview",false,-.1f,5.8f,8);Window("W_InnerSection",false,.1f,5.8f,8);Window("N_Preview",true,12.1f,9.2f,10.4f);
            Window("L_EastTrackBarrier",false,7.3f,2.5f,5);Window("R_SouthTrackBarrier",true,5.3f,10.8f,14.1f);
            Portal("Entry",true,-.1f,2.2f,false);Portal("Exit",true,12.1f,11.3f,true);
        }

        static void Validate()
        {
            Physics.SyncTransforms();
            foreach(var a in areas)
            {
                if(a.track)continue;
                var slab=floors.GetComponentsInChildren<Renderer>().SingleOrDefault(r=>r.name==a.n+"_Floor");
                if(slab){Near(a.n+" width",slab.bounds.size.x,a.x1-a.x0);Near(a.n+" depth",slab.bounds.size.z,a.z1-a.z0);}
                // Floors and ceiling are measured from the model, rather than trusted from construction inputs.
                var p=new Vector3((a.x0+a.x1)/2,1.2f,(a.z0+a.z1)/2);
                ProbeClear("2-"+level.ToString("00")+" room center "+a.n,p,new Vector3(.24f,1.19f,.24f));
                var down=Physics.RaycastAll(p,Vector3.down,2).Where(h=>h.collider.transform.IsChildOf(root)).OrderBy(h=>h.distance).ToArray();
                if(down.Length==0)throw new Exception("No fixed floor under "+a.n);
                Near(a.n+" floor",down[0].point.y,0);
                var up=Physics.RaycastAll(p,Vector3.up,2).Where(h=>h.collider.transform.IsChildOf(root)).OrderBy(h=>h.distance).ToArray();
                if(up.Length==0)throw new Exception("No ceiling over "+a.n);Near(a.n+" ceiling",up[0].point.y,2.4f);
            }
            foreach(var h in holes.Where(h=>!h.glass))
            {
                var c=h.ax?new Vector3((h.a+h.b)/2,h.y+h.h/2,h.f):new Vector3(h.f,h.y+h.h/2,(h.a+h.b)/2);
                var half=h.ax?new Vector3((h.b-h.a)/2-.015f,h.h/2-.015f,.095f):new Vector3(.095f,h.h/2-.015f,(h.b-h.a)/2-.015f);
                ProbeClear("2-"+level.ToString("00")+" opening "+h.n,c,half);
            }
            foreach(var s in sockets)
            {
                var c=s.ax?new Vector3((s.a+s.b)/2,1.2f,s.f):new Vector3(s.f,1.2f,(s.a+s.b)/2);
                var half=s.ax?new Vector3((s.b-s.a)/2-.015f,1.19f,.095f):new Vector3(.095f,1.19f,(s.b-s.a)/2-.015f);
                ProbeClear("2-"+level.ToString("00")+" reserved membrane "+s.n+" "+s.rule,c,half);
            }
            foreach(var t in travels)
            {
                for(int i=0;i<=20;i++)
                {
                    var p=Vector3.Lerp(t.p,t.q,i/20f)+Vector3.up*1.2f;
                    ProbeClear("2-"+level.ToString("00")+" cabin envelope "+t.n+" sample "+i,p,new Vector3(t.w/2-.015f,1.19f,t.d/2-.015f));
                }
                checks.Add("PASS "+t.n+" mobile cabin omitted; 21 swept-envelope samples clear; travel="+Vector3.Distance(t.p,t.q).ToString("0.###",Invariant)+"m");
            }
            foreach(var f in root.GetComponentsInChildren<MeshFilter>())
                if(!f.sharedMesh||f.sharedMesh.vertexCount==0||!f.GetComponent<Collider>()||!f.GetComponent<Renderer>().sharedMaterial)throw new Exception("Missing mesh/collider/material "+f.name);
            if(root.GetComponentsInChildren<Rigidbody>().Length!=0)throw new Exception("Movable object in fixed architecture");
            checks.Add($"PASS 2-{level:00}: {root.GetComponentsInChildren<MeshFilter>().Length} fixed mesh parts; 100% collider/material coverage; no movable rooms or props.");
        }
        static void VerifySaved()
        {
            foreach(var path in Directory.GetFiles(MapRoot,"2-*.unity").OrderBy(p=>p))
            {
                var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
                try
                {
                    var go=scene.GetRootGameObjects().Single(g=>g.name.StartsWith("2-"));
                    if(!PrefabUtility.IsPartOfPrefabInstance(go))throw new Exception("Missing prefab link "+path);
                    if(go.GetComponentsInChildren<Transform>(true).Any(t=>!t.gameObject.activeSelf))throw new Exception("Disabled saved geometry "+path);
                    foreach(var mf in go.GetComponentsInChildren<MeshFilter>())if(!mf.sharedMesh||!mf.GetComponent<Collider>())throw new Exception("Missing saved mesh/collision "+path);
                    var obj=AssetDatabase.LoadAssetAtPath<GameObject>(MeshRoot+"/"+Path.GetFileNameWithoutExtension(path)+".obj");if(!obj)throw new Exception("OBJ did not import "+path);
                    var instance=(GameObject)PrefabUtility.InstantiatePrefab(obj,scene);var a=CombinedBounds(go);var b=CombinedBounds(instance);
                    Near("OBJ width",b.size.x,a.size.x);Near("OBJ height",b.size.y,a.size.y);Near("OBJ depth",b.size.z,a.size.z);
                    Near("OBJ center X",b.center.x,a.center.x);Near("OBJ center Y",b.center.y,a.center.y);Near("OBJ center Z",b.center.z,a.center.z);
                    UnityEngine.Object.DestroyImmediate(instance);checks.Add("PASS reopened "+Path.GetFileName(path)+": active shell, prefab link, collision; imported OBJ metric bounds match.");
                }
                finally{EditorSceneManager.CloseScene(scene,true);}
            }
        }

        static Camera EnvironmentFor(int id)
        {
            var env=new GameObject("_PreviewEnvironment_查看用灯光与相机");var c=new GameObject("Main Camera");c.transform.SetParent(env.transform);c.tag="MainCamera";
            var cam=c.AddComponent<Camera>();cam.fieldOfView=80;cam.nearClipPlane=.03f;cam.farClipPlane=200;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.16f,.18f,.21f);
            var spawn=root.GetComponentsInChildren<Transform>().First(t=>t.name=="Entry_SpawnOrExit");c.transform.position=spawn.position+Vector3.up*1.65f;
            c.transform.rotation=Quaternion.LookRotation((new Vector3(CombinedBounds(root.gameObject).center.x,1.65f,CombinedBounds(root.gameObject).center.z)-c.transform.position).normalized,Vector3.up);
            RenderSettings.ambientMode=AmbientMode.Flat;RenderSettings.ambientLight=new Color(.42f,.44f,.47f);RenderSettings.ambientIntensity=1;RenderSettings.fog=false;
            var sun=new GameObject("Preview_Key");sun.transform.SetParent(env.transform);sun.transform.rotation=Quaternion.Euler(48,-25,0);var light=sun.AddComponent<Light>();light.type=LightType.Directional;light.intensity=.8f;light.shadows=LightShadows.Soft;
            foreach(var a in areas.Where(a=>!a.track))
            {var g=new GameObject("Preview_Fill_"+a.n);g.transform.SetParent(env.transform);g.transform.position=new Vector3((a.x0+a.x1)/2,2.1f,(a.z0+a.z1)/2);var l=g.AddComponent<Light>();l.type=LightType.Point;l.range=10;l.intensity=.6f;l.shadows=LightShadows.None;}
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
        static void Floor(string name,float x0,float x1,float z0,float z1,float y=0,float t=.2f)
        {Box(name,floors,(x0+x1)/2,y-t/2,(z0+z1)/2,x1-x0,t,z1-z0,floorMat);}
        static void Ceiling(string name,float x0,float x1,float z0,float z1,float y)
        {Box(name,ceilings,(x0+x1)/2,y+.1f,(z0+z1)/2,x1-x0,.2f,z1-z0);}
        static void Mark(string n,Vector3 p){var t=Group(n,markers);t.localPosition=p;}
        static Bounds CombinedBounds(GameObject go)
        {
            var rs=go.GetComponentsInChildren<Renderer>(true);if(rs.Length==0)throw new Exception("No mesh renderers in "+go.name);
            var b=rs[0].bounds;foreach(var r in rs)b.Encapsulate(r.bounds);return b;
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
        static void Near(string label,float actual,float expected)
        {
            if(Mathf.Abs(actual-expected)>.0001f)throw new Exception(label+" expected "+expected+" actual "+actual);
        }
        static void Render(Camera cam,int id,bool plan)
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
            File.WriteAllBytes($"{Review}/2-{id:00}_{(plan?"plan":"cutaway")}.png",tex.EncodeToPNG());
            RenderTexture.active=previous;cam.targetTexture=null;rt.Release();UnityEngine.Object.DestroyImmediate(rt);UnityEngine.Object.DestroyImmediate(tex);
        }
        static void ExportObj(Transform model,string path)
        {
            var sb=new System.Text.StringBuilder("# Shift Chapter 02 fixed architecture; metres; OBJ right-handed Y up; negate X when converting to Unity.\n");int offset=1;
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
