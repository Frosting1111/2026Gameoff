#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Shift.Art;
using Shift.Gameplay;

namespace Shift.Integration
{
    [InitializeOnLoad]
    public static class ShiftContinuousChapterBuilder
    {
        const string Review = "ArtSource/ChapterAssembly";
        static readonly string[] RestIds = { "C-12", "C-23", "C-34", "C-45", "C-50" };
        static readonly string[] Names = { "比例：物件成为建筑", "色界：房间重新相邻", "镜界：同址的另一侧", "视界：观察与承重", "综合：把诊室变成一条路" };
        static readonly Vector3 MirrorOffset = new Vector3(1000, 0, 0);
        static string[] sources;
        static Material wall, floor, teal, oak, mirrorMaterial;
        static int pending;
        static bool busy;
        static string failure;
        static readonly List<string> connections = new List<string>();
        class Port { public Vector3 p, normal; public Transform cap; }
        class Imported
        {
            public Transform root;
            public Port entry, exit;
            public Vector3 spawn;
            public Quaternion rotation;
            public Bounds bounds;
        }
        static ShiftContinuousChapterBuilder() { EditorApplication.update += Tick; }
        static void Setup()
        {
            sources = Directory.GetFiles("Assets/Shift/Maps", "*.unity", SearchOption.AllDirectories).Select(p=>p.Replace('\\','/')).ToArray();
            wall = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Cream_Plaster.mat");
            floor = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Ceiling_Ivory.mat");
            if(!floor) floor=wall;
            teal = AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Teal.mat");
            oak = AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Oak.mat");
            mirrorMaterial = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Runtime/Materials/mirror.mat");
            if(!mirrorMaterial)throw new Exception("Missing project mirror screen material");
            Directory.CreateDirectory(Review);
        }
        [MenuItem("Shift/五个大关卡/重建连续章节（章内步行衔接）")]
        public static void StartAll()
        {
            if (pending>0) throw new Exception("Continuous chapter build is already running");
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new Exception("Stop Play Mode first");
            EditorSceneManager.SaveOpenScenes(); Setup();
            pending=1;failure=""; connections.Clear();
            connections.Add("chapter\tfrom\tto\tworld\tlength_m\tvertices"); Status("building");
        }
        static void Status(string phase)
        {
            File.WriteAllText(Review+"/continuous-status.json", "{\"phase\":\""+phase+"\",\"nextChapter\":"+pending+",\"failure\":"+Newtonsoft.Json.JsonConvert.SerializeObject(failure??"")+"}");
            File.WriteAllLines(Review+"/continuous-connections.tsv",connections);
        }
        static void Tick()
        {
            if(pending==0||busy||EditorApplication.isUpdating||EditorApplication.isCompiling||EditorApplication.isPlayingOrWillChangePlaymode)return;
            busy=true;
            try
            {
                if(pending<=5) { BuildChapter(pending++); Status("building"); }
                else
                {
                    FinalizeBuild(); pending=0; Status("complete");
                    AssetDatabase.SaveAssets(); EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(1));
                    Debug.Log("SHIFT_CONTINUOUS_COMPLETE: five live chapters, no radio or scene loads between exercises.");
                }
            }
            catch(Exception e) { failure=e.ToString(); pending=0;Status("failed");Debug.LogException(e); }
            finally {busy=false;}
        }
        static string Source(string key,bool m=false)
        { return sources.FirstOrDefault(p=>Path.GetFileName(p).StartsWith(key+"_")&&p.EndsWith("_M.unity")==m); }
        static Transform Group(string name,Transform parent)
        { var g=new GameObject(name).transform;g.SetParent(parent,false);return g; }
        static GameObject Box(string name,Transform parent,Vector3 p,Vector3 size,Material mat)
        { var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(parent,false);g.transform.position=p;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=mat;return g; }
        static Bounds BoundsOf(Transform root)
        {
            var rs=root.GetComponentsInChildren<Renderer>(true).Where(r=>r.enabled&&r.gameObject.activeInHierarchy&&!r.GetComponentInParent<TripoModelInfo>()).ToArray();
            var b=rs[0].bounds;foreach(var r in rs.Skip(1))b.Encapsulate(r.bounds);return b;
        }
        static Port GetPort(Transform root,bool entry,Vector3 fallback,Bounds room)
        {
            var candidates=root.GetComponentsInChildren<Renderer>(true).Where(r=>r.enabled&&r.gameObject.activeInHierarchy&&(r.name.StartsWith(entry?"Entry":"Exit")||(!entry&&r.name.StartsWith("DestinationExit")))&&r.name.Contains("Boundary")).ToArray();
            if(candidates.Length>0)
            {
                var r=candidates.OrderBy(r=>Vector3.Distance(r.bounds.center,fallback)).First(); var b=r.bounds;
                bool x=b.size.x<b.size.z; var normal=x?(b.center.x<room.center.x?Vector3.left:Vector3.right):(entry?Vector3.back:Vector3.forward);
                return new Port {p=new Vector3(b.center.x,b.min.y,b.center.z),normal=normal,cap=r.transform};
            }
            var marker=root.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name==(entry?"Entry_Spawn":"Exit_SceneLink"));
            var p=marker?marker.position:fallback;
            if(entry) p=new Vector3(fallback.x,fallback.y,room.min.z+.1f);
            return new Port{p=p,normal=entry?Vector3.back:Vector3.forward};
        }
        static Imported Import(string path,Transform section,Scene destination,bool keepRadio,string key,string world)
        {
            var source=EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);SceneManager.SetActiveScene(destination);
            var root=Group(world=="R"?"R_现实空间":"M_镜界空间",section);
            foreach(var g in source.GetRootGameObjects().Where(g=>!g.name.StartsWith("_Preview")))
            {var copy=UnityEngine.Object.Instantiate(g);copy.name=g.name;copy.transform.SetParent(root,false);}
            var session=root.GetComponentInChildren<ShiftSession>(true);
            var spawn=session&&session.spawn?session.spawn.position:Vector3.zero;
            var rotation=session&&session.spawn?session.spawn.rotation:Quaternion.identity;
            var radio=root.GetComponentInChildren<ShiftRadio>(true);
            var fallbackExit=radio?radio.transform.position-Vector3.up*.505f:spawn+Vector3.forward*10;
            var bounds=BoundsOf(root);
            var imported=new Imported{root=root,spawn=spawn,rotation=rotation,bounds=bounds};
            imported.entry=GetPort(root,true,spawn,bounds);imported.exit=GetPort(root,false,fallbackExit,bounds);
            foreach(var p in root.GetComponentsInChildren<ShiftPlayer>(true)) UnityEngine.Object.DestroyImmediate(p.gameObject);
            foreach(var s in root.GetComponentsInChildren<ShiftSession>(true)) UnityEngine.Object.DestroyImmediate(s);
            foreach(var c in root.GetComponentsInChildren<Camera>(true)) UnityEngine.Object.DestroyImmediate(c.gameObject);
            foreach(var c in root.GetComponentsInChildren<AudioListener>(true)) UnityEngine.Object.DestroyImmediate(c);
            foreach(var c in root.GetComponentsInChildren<ShiftCheckpoint>(true)) c.stableId=key+":"+world+":"+c.name;
            if(!keepRadio) RemoveRadios(root);
            ShiftDoorwayFurnitureRepair.Clear(root);
            EditorSceneManager.CloseScene(source,true);
            return imported;
        }
        static void RemoveRadios(Transform root)
        {
            foreach(var radio in root.GetComponentsInChildren<ShiftRadio>(true).ToArray())
            {
                Vector3 p=radio.transform.position-Vector3.up*.505f;
                foreach(var info in root.GetComponentsInChildren<TripoModelInfo>(true).Where(i=>(i.propId=="P30"||i.propId=="P21")&&Vector3.Distance(i.transform.position,p)<1).ToArray())
                    UnityEngine.Object.DestroyImmediate(info.gameObject);
                UnityEngine.Object.DestroyImmediate(radio.gameObject);
            }
            foreach(var t in root.GetComponentsInChildren<Transform>(true).Where(t=>t.name=="RadioPedestal").ToArray())UnityEngine.Object.DestroyImmediate(t.gameObject);
        }
        static void Move(Imported data,Vector3 offset)
        {
            data.root.position+=offset;
            foreach(var m in data.root.GetComponentsInChildren<ShiftMovable>(true)) {m.railStart+=offset;m.railEnd+=offset;}
            data.entry.p+=offset;data.exit.p+=offset;data.spawn+=offset;
            data.bounds=new Bounds(data.bounds.center+offset,data.bounds.size);
            Physics.SyncTransforms();
        }
        static void Open(Imported data,Port port,bool entry)
        {
            if(port.cap) port.cap.gameObject.SetActive(false);
            else
            {
                // Only the original standalone outer wall is cut, leaving puzzle geometry intact.
                var opening=new Bounds(port.p+Vector3.up*1.15f,new Vector3(1.42f,2.3f,.8f));
                foreach(var c in data.root.GetComponentsInChildren<Collider>().Where(c=>c.enabled&&!c.isTrigger&&!c.GetComponentInParent<TripoModelInfo>()).ToArray())
                {
                    var b=c.bounds; if(b.size.y<.4f||b.size.z>.35f||!b.Intersects(opening))continue;
                    var r=c.GetComponent<Renderer>();if(!r)continue;
                    c.gameObject.SetActive(false);
                    float left=Mathf.Max(b.min.x,opening.min.x),right=Mathf.Min(b.max.x,opening.max.x);
                    if(left>b.min.x+.01f)Box("ConnectedWall_Left",data.root,new Vector3((b.min.x+left)/2,b.center.y,b.center.z),new Vector3(left-b.min.x,b.size.y,b.size.z),r.sharedMaterial);
                    if(right<b.max.x-.01f)Box("ConnectedWall_Right",data.root,new Vector3((right+b.max.x)/2,b.center.y,b.center.z),new Vector3(b.max.x-right,b.size.y,b.size.z),r.sharedMaterial);
                    float top=opening.max.y;
                    if(b.max.y>top+.01f)Box("ConnectedWall_Lintel",data.root,new Vector3((left+right)/2,(top+b.max.y)/2,b.center.z),new Vector3(right-left,b.max.y-top,b.size.z),r.sharedMaterial);
                }
                Box("ConnectedEntryThreshold",data.root,port.p-Vector3.up*.1f,new Vector3(1.42f,.2f,1.5f),floor);
            }
        }
        static void ClearEntranceApproach(Imported room,Vector3 from,Vector3 to)
        {
            // Some standalone entry stubs overlap the outside service wall. Keep
            // the stub's side walls and open only its straight central passage.
            var volume=new Bounds((from+to)*.5f+Vector3.up*1.15f,new Vector3(Mathf.Abs(to.x-from.x)+1.18f,2.34f,Mathf.Abs(to.z-from.z)+1.18f));
            foreach(var c in room.root.GetComponentsInChildren<Collider>().Where(c=>c.enabled&&!c.isTrigger&&!c.GetComponentInParent<TripoModelInfo>()&&!c.GetComponentInParent<ShiftMovable>()).ToArray())
            {
                var b=c.bounds;
                if(!b.Intersects(volume)||b.center.y<from.y+.02f||Mathf.Min(b.size.x,b.size.z)>.36f)continue;
                var r=c.GetComponent<Renderer>();if(!r)continue;
                bool alongX=b.size.x>b.size.z;
                float lo=alongX?b.min.x:b.min.z,hi=alongX?b.max.x:b.max.z;
                float cutLo=Mathf.Max(lo,alongX?volume.min.x:volume.min.z),cutHi=Mathf.Min(hi,alongX?volume.max.x:volume.max.z);
                c.gameObject.SetActive(false);
                Action<float,float,float,float> piece=(a,z,y0,y1)=>
                {
                    if(z-a<.005f||y1-y0<.005f)return;
                    var p=alongX?new Vector3((a+z)/2,(y0+y1)/2,b.center.z):new Vector3(b.center.x,(y0+y1)/2,(a+z)/2);
                    var size=alongX?new Vector3(z-a,y1-y0,b.size.z):new Vector3(b.size.x,y1-y0,z-a);
                    Box("连续入口墙体补片",room.root,p,size,r.sharedMaterial);
                };
                piece(lo,cutLo,b.min.y,b.max.y);piece(cutHi,hi,b.min.y,b.max.y);
                piece(cutLo,cutHi,b.min.y,Mathf.Min(b.max.y,volume.min.y));
                piece(cutLo,cutHi,Mathf.Max(b.min.y,volume.max.y),b.max.y);
            }
            Physics.SyncTransforms();
        }
        public static void BuildChapter(int chapter)
        {
            Setup();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            var root=new GameObject("Chapter"+chapter.ToString("00")+"_连续关卡").transform;
            var map=root.gameObject.AddComponent<ShiftChapterMap>();map.continuous=true;map.chapter=chapter;map.chapterTitle=Names[chapter-1];map.currentSection=0;
            map.unitRoots=new Transform[9];map.unitScenes=new string[9];map.sections=new ShiftChapterSection[10];
            map.layoutNotes="九个可玩的单元在同一场景内用真实走廊衔接。章内无收音机、无加载、无传送、不重置倍率或 A/B；章末连接区的唯一收音机加载下一大关。";
            var units=Group("01_连续的九个解谜空间",root);
            var corridors=Group("02_小关间步行走廊",root);
            Imported previous=null;ShiftChapterSection previousSection=null;Vector3 initialSpawn=Vector3.zero;Quaternion initialRotation=Quaternion.identity;
            for(int index=0;index<10;index++)
            {
                bool rest=index==9;string key=rest?RestIds[chapter-1]:chapter+"-"+(index+1).ToString("00");
                var section=Group(key+(rest?"_章末休息与换大关":"_完整机关"),units).gameObject.AddComponent<ShiftChapterSection>();
                section.index=index;section.levelId=key;section.restArea=rest;map.sections[index]=section;
                var r=Import(Source(key),section.transform,scene,rest,key,"R");
                if(!rest){map.unitRoots[index]=section.transform;map.unitScenes[index]=Source(key);}
                bool mirrorExit=key=="5-03"||key=="5-07"||key=="5-09";
                var mirrorPath=Source(key,true);Imported m=null;
                if(!string.IsNullOrEmpty(mirrorPath))m=Import(mirrorPath,section.transform,scene,false,key,"M");
                else if(key=="C-23")m=Import(Source("3-01",true),section.transform,scene,false,"Preview3-01","M");
                var exitData=mirrorExit&&m!=null?m:r;
                Vector3 delta=Vector3.zero;
                if(previous!=null)
                {
                    delta.x=previous.exit.p.x-r.entry.p.x;
                    delta.y=previous.exit.p.y-r.entry.p.y;
                    delta.z=previous.bounds.max.z+7-r.bounds.min.z;
                }
                Move(r,delta);
                if(m!=null)Move(m,delta+MirrorOffset);
                Open(r,r.entry,true);
                if(previous!=null)ClearEntranceApproach(r,r.entry.p+r.entry.normal*2.6f,r.entry.p-r.entry.normal*1.45f);
                if(key=="C-23"&&m!=null)
                {
                    var preview=r.root.GetComponentsInChildren<ShiftPortal>().First(p=>p.enabled&&p.previewOnly);
                    foreach(var partner in m.root.GetComponentsInChildren<ShiftPortal>().Where(p=>p.enabled))
                    {
                        if(partner.stableId!=preview.previewTargetId)partner.enabled=false;
                        else {partner.previewOnly=true;partner.previewTargetId=preview.stableId;partner.movableProxy=false;}
                    }
                }
                if(!rest)
                {
                    if(mirrorExit&&m!=null)
                    {
                        Open(m,m.exit,false);
                        var returned=m.exit.p-MirrorOffset+m.exit.normal*2.6f;
                        CreateReturnMirror(section.transform,key,returned,m.exit.normal,r.root,m.root);
                        r.exit=new Port{p=returned+Vector3.forward*2,normal=Vector3.forward};
                        Hall(corridors,new[]{m.exit.p,m.exit.p+m.exit.normal*2.6f},key+"_M返回落脚台");
                        Hall(corridors,new[]{returned,returned+Vector3.forward*2},key+"_R返回落脚台");
                        r.bounds.Encapsulate(r.exit.p);
                    }
                    else Open(r,r.exit,false);
                }
                section.entry=Group("SectionEntry",section.transform);section.entry.position=r.entry.p;
                section.exit=Group("SectionExit",section.transform);section.exit.position=r.exit.p;
                if(previous!=null)
                {
                    var a=previous.exit;var b=r.entry;float mid=(previous.bounds.max.z+r.bounds.min.z)/2;
                    Vector3 a1=a.p+a.normal*2,b1=b.p+b.normal*2;
                    var path=Compact(new[]{a.p,a1,new Vector3(a1.x,a.p.y,mid),new Vector3(b1.x,a.p.y,mid),b1,b.p});
                    Hall(corridors,path,previousSection.levelId+"_到_"+key);
                    connections.Add(chapter+"\t"+previousSection.levelId+"\t"+key+"\tR\t"+Length(path).ToString("F2",System.Globalization.CultureInfo.InvariantCulture)+"\t"+string.Join(";",path.Select(p=>p.ToString("F3"))));
                }
                Gate(map,section,r.entry.p-r.entry.normal*.18f,r.entry.normal);
                if(!rest)Gate(map,section,r.exit.p-r.exit.normal*.3f,r.exit.normal);
                if(index==0){initialSpawn=r.spawn;initialRotation=r.rotation;}
                if(rest)
                {
                    foreach(var radio in r.root.GetComponentsInChildren<ShiftRadio>(true))
                    {radio.targetScene=chapter<5?ShiftChapterAssembly.ChapterPath(chapter+1):"";radio.ending=chapter==5;}
                }
                previous=r;previousSection=section;
            }
            ShiftConnectionGeometry.FinalizeAll(corridors);
            CreatePlayer(root,map,initialSpawn,initialRotation);
            var sun=Group("Main Light",root).gameObject.AddComponent<Light>();sun.type=LightType.Directional;sun.intensity=.6f;sun.color=new Color(1,.94f,.83f);sun.transform.rotation=Quaternion.Euler(48,-28,0);sun.shadows=LightShadows.Soft;
            RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=new Color(.65f,.68f,.68f);RenderSettings.ambientEquatorColor=new Color(.48f,.48f,.45f);RenderSettings.ambientGroundColor=new Color(.32f,.32f,.31f);
            Physics.SyncTransforms();
            var player=root.GetComponentInChildren<ShiftPlayer>();
            if(!player.CanOccupy(initialSpawn,1)||!player.HasGround(initialSpawn,1))throw new Exception("Continuous chapter spawn obstructed: "+chapter+" "+initialSpawn);
            ShiftGameplayInstaller.BindScene(scene);
            ShiftStaticMeshDedup.Apply(scene);
            EditorSceneManager.SaveScene(scene,ShiftChapterAssembly.ChapterPath(chapter));
        }
        static void Gate(ShiftChapterMap map,ShiftChapterSection section,Vector3 p,Vector3 normal)
        {
            var t=Group("直接步行进入_"+section.levelId,section.transform);t.position=p+Vector3.up*1.2f;t.rotation=Quaternion.LookRotation(normal);
            var c=t.gameObject.AddComponent<BoxCollider>();c.isTrigger=true;c.size=new Vector3(1.4f,2.4f,.35f);
            var gate=t.gameObject.AddComponent<ShiftSectionGate>();gate.chapterMap=map;gate.sectionIndex=section.index;
        }
        static Vector3[] Compact(IEnumerable<Vector3> points)
        {
            var result=new List<Vector3>();foreach(var p in points)if(result.Count==0||Vector3.Distance(result.Last(),p)>.02f)result.Add(p);return result.ToArray();
        }
        static float Length(Vector3[] path){float length=0;for(int i=1;i<path.Length;i++)length+=Vector3.Distance(path[i-1],path[i]);return length;}
        static void Hall(Transform parent,Vector3[] points,string name)
        {
            points=Compact(points);if(points.Length<2)return;
            ShiftConnectionGeometry.Build(parent,points,name);
        }
        static void CreateReturnMirror(Transform section,string key,Vector3 p,Vector3 direction,Transform rRoot,Transform mRoot)
        {
            var a=Portal(section,"R",p,Vector3.forward,key+":Return",rRoot);
            var b=Portal(section,"M",p+MirrorOffset,-direction,key+":Return",mRoot);
            a.counterpart=b;b.counterpart=a;
        }
        static ShiftPortal Portal(Transform parent,string world,Vector3 p,Vector3 facing,string id,Transform origin)
        {
            var t=Group("回到章节主路_"+world,parent);t.position=p;t.rotation=Quaternion.LookRotation(facing);
            var mat=oak;float w=1.6f,h=2.4f;
            foreach(float sign in new[]{-1f,1f}) {var g=Box("厚框",t,t.TransformPoint(new Vector3(sign*.85f,h/2,0)),new Vector3(.1f,h,.16f),mat);g.transform.rotation=t.rotation;}
            var top=Box("顶框",t,t.TransformPoint(new Vector3(0,h+.05f,0)),new Vector3(1.8f,.1f,.16f),mat);top.transform.rotation=t.rotation;
            var screen=Box("MirrorScreen",t,t.TransformPoint(new Vector3(0,h/2,0)),new Vector3(w,h,.006f),mirrorMaterial);screen.transform.rotation=t.rotation;
            var plane=Group("MirrorPlane",t);plane.localPosition=Vector3.up*h/2;
            var portal=t.gameObject.AddComponent<ShiftPortal>();portal.stableId=id;portal.worldId=world;portal.surface=plane;portal.aperture=new Vector2(w,h);portal.screen=screen.GetComponent<Renderer>();portal.worldRoot=origin;portal.movableProxy=false;
            return portal;
        }
        static void CreatePlayer(Transform root,ShiftChapterMap map,Vector3 spawnPosition,Quaternion rotation)
        {
            var runtime=Group("_SHIFT_Gameplay",root);var spawn=Group("Spawn",runtime);spawn.position=spawnPosition;spawn.rotation=rotation;
            var session=runtime.gameObject.AddComponent<ShiftSession>();session.levelId=map.chapter+"-01";session.chapter=map.chapter;session.spawn=spawn;
            session.allowScale=map.chapter==1||map.chapter==5;session.allowColor=map.chapter==2||map.chapter==5;session.allowMirror=map.chapter==3||map.chapter==5;session.allowObservation=map.chapter==4||map.chapter==5;
            var player=Group("PlayerRoot",runtime);player.position=spawnPosition;player.rotation=rotation;
            var motor=player.gameObject.AddComponent<CharacterController>();motor.height=1.8f;motor.radius=.25f;motor.center=Vector3.up*.9f;motor.stepOffset=.3f;motor.skinWidth=.02f;
            var eye=Group("Eye",player);eye.localPosition=Vector3.up*1.65f;var camera=eye.gameObject.AddComponent<Camera>();camera.tag="MainCamera";camera.fieldOfView=80;camera.nearClipPlane=.015f;camera.farClipPlane=150;camera.cullingMask=-1;eye.gameObject.AddComponent<AudioListener>();player.gameObject.AddComponent<ShiftPlayer>().eye=camera;
        }
        static void PatchSourceBoundaries()
        {
            foreach(var path in sources)
            {
                var scene=EditorSceneManager.OpenScene(path);var key=Path.GetFileNameWithoutExtension(path).Substring(0,4);
                if(key.StartsWith("C-"))
                {
                    int next=key=="C-00"?1:Array.IndexOf(RestIds,key)+2;
                    foreach(var radio in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<ShiftRadio>(true)))
                        if(next<=5)radio.targetScene=ShiftChapterAssembly.ChapterPath(next);
                }
                else
                {
                    foreach(var root in scene.GetRootGameObjects())RemoveRadios(root.transform);
                    foreach(var session in scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<ShiftSession>(true)))session.nextScene="";
                }
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            }
        }
        public static void RegisterBuildScenes()
        {
            var paths=new[]{Source("C-00")}.Concat(Enumerable.Range(1,5).Select(ShiftChapterAssembly.ChapterPath)).ToArray();
            EditorBuildSettings.scenes=paths.Select(p=>new EditorBuildSettingsScene(p,true)).ToArray();
        }
        public static void FinalizeBuild() { Setup(); PatchSourceBoundaries(); RegisterBuildScenes(); }
    }
}
#endif
