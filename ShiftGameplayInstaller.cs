#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Shift.Gameplay;
using Shift.Art;
using Motion=Shift.Gameplay.Motion;

namespace Shift.Integration
{
    [InitializeOnLoad]
    public static class ShiftGameplayInstaller
    {
        const string Review="ArtSource/GameplayReview";
        static int next;static bool running;
        static readonly List<string> report=new List<string>();
        static ShiftGameplayInstaller(){EditorApplication.update+=Tick;}
        [MenuItem("Shift/玩法/按照玩法PDF安装45关逻辑")]
        public static void StartAll()
        {
            if(next!=0)throw new Exception("Gameplay installation is already running");
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play Mode first");
            EditorSceneManager.SaveOpenScenes();Directory.CreateDirectory(Review);
            if(ShiftLevelCatalog.All.Length!=45)throw new Exception("Expected all 45 PDF level definitions");
            report.Clear();report.Add("level\ttitle\tmovables\tportals\tseams\twhite_groups\trecovery_bridges\tphysical_exit");
            next=1;Status("installing","");
        }
        static void Status(string phase,string error)
        {
            File.WriteAllText(Review+"/status.json",Newtonsoft.Json.JsonConvert.SerializeObject(new{phase=phase,nextChapter=next,error=error}));
            File.WriteAllLines(Review+"/level-bindings.tsv",report);
        }
        static void Tick()
        {
            if(next==0||running||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;
            running=true;
            try
            {
                if(next<=5)
                {
                    var scene=EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(next));BindScene(scene);
                    EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);next++;Status("installing","");
                }
                else
                {
                    next=0;Status("complete","");AssetDatabase.SaveAssets();EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(1));
                    Debug.Log("SHIFT_GAMEPLAY_INSTALLED: 45 level rules, player interactions, physical goals and chapter loading.");
                }
            }
            catch(Exception error){next=0;Status("failed",error.ToString());Debug.LogException(error);}
            finally{running=false;}
        }
        public static void BindScene(Scene scene)
        {
            var map=scene.GetRootGameObjects().Select(g=>g.GetComponent<ShiftChapterMap>()).FirstOrDefault(m=>m);
            if(!map||!map.continuous)throw new Exception("A continuous chapter is required");
            foreach(var section in map.sections.Where(s=>!s.restArea))Bind(section);
            foreach(var radio in map.GetComponentsInChildren<ShiftRadio>(true))radio.requireChapterCompletion=true;
            Physics.SyncTransforms();
        }
        static Transform Root(ShiftChapterSection section)
        {
            foreach(var handle in section.GetComponentsInChildren<ShiftMechanismHandle>(true).Where(h=>h.name.StartsWith("扶手_")).ToArray())UnityEngine.Object.DestroyImmediate(handle.gameObject);
            var old=section.transform.Find("_SHIFT_LevelLogic");if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);
            return Group("_SHIFT_LevelLogic",section.transform);
        }
        static Transform Group(string name,Transform parent)
        {var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        static ShiftMovable Movable(ShiftChapterSection section,string name,string world="R")
        {return section.GetComponentsInChildren<ShiftMovable>(true).FirstOrDefault(m=>m.name==name&&m.worldId==world);}
        static ShiftObserved Observed(ShiftChapterSection section,string name)
        {return section.GetComponentsInChildren<ShiftObserved>(true).FirstOrDefault(o=>o.name==name);}
        static void Bind(ShiftChapterSection section)
        {
            string id=section.levelId;var definition=ShiftLevelCatalog.Find(id);if(definition==null)throw new Exception("Missing PDF definition "+id);
            var root=Root(section);var logic=section.GetComponent<ShiftLevelLogic>();if(!logic)logic=section.gameObject.AddComponent<ShiftLevelLogic>();
            logic.levelId=id;logic.section=section;logic.exit=section.exit;logic.completed=false;
            var exit=Group("实际出口完成判定",root);exit.position=section.exit.position+Vector3.up*.8f;
            var trigger=exit.gameObject.AddComponent<BoxCollider>();trigger.isTrigger=true;trigger.size=new Vector3(1.65f,1.6f,1.65f);
            exit.gameObject.AddComponent<ShiftLevelExit>().level=logic;
            foreach(var portal in section.GetComponentsInChildren<ShiftPortal>(true).Where(p=>p.enabled&&!p.stableId.EndsWith(":Return")))
                if(portal.surface){portal.surface.localRotation=Quaternion.Euler(0,180,0);AlignFrameBase(portal);}
            foreach(var bridge in section.GetComponentsInChildren<ShiftObserved>(true).Where(o=>!o.requiresDirectObservation))
            {var move=bridge.GetComponent<ShiftMovable>();if(move)move.movable=false;}
            switch(id)
            {
                case "1-01": break; // The hollow hinge is fixed; only the body changes size.
                case "1-02":case "1-03":case "1-04":case "1-05":case "1-07":case "1-08": break;
                case "1-06":case "1-09":
                    var clinic=Movable(section,id=="1-06"?"MovingDisplayCabin":"MovingClinic");
                    clinic.motion=Motion.Rail;clinic.allowRailRotation=false;clinic.gripSpan=id=="1-06"?3.8f:4;break;
                case "2-01":case "2-02":case "2-03":case "2-05": break;
                case "2-04":case "2-06":case "2-07":case "2-08":case "2-09":
                    foreach(var cabin in section.GetComponentsInChildren<ShiftMovable>(true).Where(m=>m.motion==Motion.Rail))CabinHandles(root,cabin);break;
                case "3-01": break;
                case "3-02": RailMirror(section,"P",false,root);break;
                case "3-03": foreach(var q in section.GetComponentsInChildren<ShiftMovable>(true).Where(m=>m.name=="Q")){q.motion=Motion.Hinge;q.angleMin=0;q.angleMax=180;q.hingeAxis=Vector3.up;}break;
                case "3-04":case "3-06": FreeMirrors(section,"P");break;
                case "3-05":
                    foreach(var p in section.GetComponentsInChildren<ShiftMovable>(true).Where(m=>m.name=="P"))
                    {p.transform.rotation=Quaternion.Euler(0,90,0);p.motion=Motion.Hinge;p.hingeAxis=Vector3.up;p.hingeAngle=0;p.angleMin=0;p.angleMax=90;}break;
                case "3-07":
                    RailMirror(section,"P",true,root);
                    foreach(var p in section.GetComponentsInChildren<ShiftMovable>(true).Where(m=>m.name=="P"))p.transform.rotation=Quaternion.Euler(0,180,0);break;
                case "3-08": RailMirror(section,"P",true,root,true);break;
                case "3-09": MountMirror(section,root);break;
                case "4-01":case "4-02":break;
                case "4-03":break;
                case "4-04": Bridge(section,"ExcludedBridge","P_BridgeSupportEnd");ShutterHandles(section,root);break;
                case "4-05": ViewFrame(section,"ExcludedSolidScreen");SeatPortableOnFloor(Movable(section,"ExcludedSolidScreen"));break;
                case "4-06":Bridge(section,"Bridge1","P_WhiteSupport");Bridge(section,"Bridge2","Q_WhiteSupport");ShutterHandles(section,root);break;
                case "4-07":Bridge(section,"ExcludedBridge","P_WestEnd");ShutterHandles(section,root);break;
                case "4-08":Bridge(section,"ExcludedBridge","P_WestEnd");ViewFrame(section,"ExcludedPinholeFrame");break;
                case "4-09":Bridge(section,"SecondGreyBridge","Q_OuterEnd");ViewFrame(section,"PavilionFrame");ShutterHandles(section,root);break;
                case "5-01":break;
                case "5-02":FreeMirrors(section,"PortableMirror");break;
                case "5-03":FreeMirrors(section,"P");break;
                case "5-04":
                    Bridge(section,"C_Grey2mBridge","P_WideSupport");var sliding=Movable(section,"SlidingCabin");CabinHandles(root,sliding);break;
                case "5-05":Bridge(section,"ExcludedBridge","P_LowEnd");ShutterHandles(section,root);break;
                case "5-06":case "5-08":
                    FreeMirrors(section,"K");Bridge(section,"MovableGreyBridge","P_OuterEnd");MaintenanceHandle(section,root);break;
                case "5-07":break;
                case "5-09":Bridge(section,"ExcludedGreyBridge","P_WhiteEnd");ShutterHandles(section,root);break;
                default:throw new Exception("Unbound exercise "+id);
            }
            foreach(var portal in section.GetComponentsInChildren<ShiftPortal>(true).Where(p=>p.enabled&&!p.stableId.EndsWith(":Return")))SplitFixedGuides(portal,root);
            foreach(var mirror in section.GetComponentsInChildren<ShiftMovable>(true).Where(m=>m.GetComponent<ShiftPortal>()))
            {
                if(id=="3-08"&&mirror.name=="P")BoardingDeck(mirror,true);
                if(id=="3-02"&&mirror.name=="P")FitCarriage(mirror,new Vector3(1.2f,2.2f,.16f));
                if(id=="3-07"&&mirror.name=="P")FitCarriage(mirror,new Vector3(1.35f,2.3f,.16f));
                var portal=mirror.GetComponent<ShiftPortal>();
                if(!portal.worldRoot||mirror.name!="P")continue;
                foreach(var c in section.GetComponentsInChildren<Collider>(true).Where(c=>(c.name=="MirrorHorizontalRail"||c.name=="P_FixedSideRail"||c.name=="P_LiftRail"||c.name=="VerticalMirrorRail")&&Mathf.Abs(c.bounds.center.x-portal.worldRoot.position.x)<100))
                {
                    var fixture=c.GetComponent<ShiftMechanismFixture>();if(!fixture)fixture=c.gameObject.AddComponent<ShiftMechanismFixture>();fixture.target=mirror;
                }
            }
            foreach(var handle in section.GetComponentsInChildren<ShiftBridgeHandle>(true))
                if(!handle.bridge)throw new Exception("Unbound recovery handle "+id);
            if(id=="3-08")
            {
                var origin=section.GetComponentsInChildren<ShiftPortal>(true).First(p=>p.name=="P"&&p.worldId=="M").worldRoot.position;
                UpperLanding(root,origin+new Vector3(3.7f,2.3f,5.2f),new Vector3(1.4f,.2f,1.2f));
            }
            if(id=="3-09")
            {
                var origin=section.GetComponentsInChildren<ShiftPortal>(true).First(p=>p.name=="P"&&p.worldId=="M").worldRoot.position;
                UpperLanding(root,origin+new Vector3(9.5f,2.3f,11.6f),new Vector3(1.8f,.2f,.8f));
                UpperLanding(root,origin+new Vector3(10f,2.3f,9.7f),new Vector3(.8f,.2f,3f));
            }
            RepairAssembly(section,root);
            if(id=="2-06"||id=="2-07"||id=="2-09")ShiftChapter2Repair.ApplySection(section);
            report.Add(id+"\t"+definition.title+"\t"+section.GetComponentsInChildren<ShiftMovable>(true).Length+"\t"+section.GetComponentsInChildren<ShiftPortal>(true).Count(p=>p.enabled)+"\t"+section.GetComponentsInChildren<ShiftSeam>(true).Length+"\t"+section.GetComponentsInChildren<ShiftObserved>(true).Length+"\t"+section.GetComponentsInChildren<ShiftObserved>(true).Count(o=>!o.requiresDirectObservation)+"\tbound");
        }
        static void Bridge(ShiftChapterSection section,string name,string support)
        {
            var deck=Observed(section,name);var column=Observed(section,support);
            if(!deck||!column)throw new Exception("Missing authored support chain "+section.levelId+" "+name);
            deck.requiresDirectObservation=false;deck.supports=new[]{column};
            var move=deck.GetComponent<ShiftMovable>();if(move)move.movable=false;
        }
        static void FreeMirrors(ShiftChapterSection section,string name)
        {
            foreach(var m in section.GetComponentsInChildren<ShiftMovable>(true).Where(m=>m.name==name))
            {m.motion=Motion.Free;m.operationWorld="";m.requiresHandle=false;m.allowRailRotation=false;m.gripSpan=Mathf.Min(m.gripSpan,1.2f);}
        }
        static void ViewFrame(ShiftChapterSection section,string name)
        {
            var frame=Movable(section,name);if(!frame)throw new Exception("Missing occlusion frame "+section.levelId);
            frame.carryAtEye=true;frame.carryDistance=.65f;frame.useViewAnchor=true;frame.localViewAnchor=new Vector3(0,1.6f,0);frame.gripSpan=.6f;
        }
        static void CabinHandles(Transform root,ShiftMovable cabin)
        {
            if(!cabin)return;var b=cabin.Bounds;float half=Mathf.Min(b.extents.x,1.5f);
            Handle(root,cabin,cabin.transform.position+new Vector3(-half*.75f,1.05f,0),"",false);
            Handle(root,cabin,cabin.transform.position+new Vector3(half*.75f,1.05f,0),"",false);
            // Attach these grips to the real moving floor, not the building.
            foreach(var h in root.GetComponentsInChildren<ShiftMechanismHandle>().Where(h=>h.target==cabin).ToArray())h.transform.SetParent(cabin.transform,true);
        }
        static ShiftMechanismHandle Handle(Transform root,ShiftMovable target,Vector3 p,string world,bool rotate)
        {
            var t=Group("扶手_"+target.name+(rotate?"_翻转":"_移动"),root);t.position=p;
            var prefab=AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TripoModels/Corrected/Prefabs/P24_通用操作握把.prefab");
            if(!prefab)throw new Exception("Missing visible operating grip prefab");
            var visual=(GameObject)PrefabUtility.InstantiatePrefab(prefab,t);visual.transform.localPosition=Vector3.zero;visual.transform.localScale=Vector3.one*.75f;
            var box=t.gameObject.AddComponent<BoxCollider>();box.size=new Vector3(.5f,.14f,.14f);
            var handle=t.gameObject.AddComponent<ShiftMechanismHandle>();handle.target=target;handle.allowedWorld=world;handle.rotate=rotate;
            t.gameObject.AddComponent<ShiftMechanismFixture>().target=target;
            return handle;
        }
        static void AlignFrameBase(ShiftPortal portal)
        {
            var info=portal.GetComponentInChildren<TripoModelInfo>(true);if(!info)return;
            if(portal.frameLift>0)
            {
                info.transform.localPosition-=Vector3.up*portal.frameLift;
                portal.surface.localPosition-=Vector3.up*portal.frameLift;
                portal.screen.transform.localPosition-=Vector3.up*portal.frameLift;portal.frameLift=0;
            }
            var colliders=info.GetComponentsInChildren<Collider>(true).Where(c=>c.enabled).ToArray();if(colliders.Length==0)return;
            Physics.SyncTransforms();float min=colliders.Min(c=>c.bounds.min.y);
            float lift=Mathf.Max(0,(portal.transform.position.y-min)/Mathf.Abs(portal.transform.lossyScale.y));
            if(lift>.001f)
            {
                info.transform.localPosition+=Vector3.up*lift;portal.surface.localPosition+=Vector3.up*lift;portal.screen.transform.localPosition+=Vector3.up*lift;portal.frameLift=lift;
            }
        }
        static void SplitFixedGuides(ShiftPortal portal,Transform root)
        {
            var info=portal.GetComponentInChildren<TripoModelInfo>(true);var target=portal.GetComponent<ShiftMovable>();
            if(!info||!target||!(info.propId=="P03"||info.propId=="P04"||info.propId=="P05"))return;
            Func<string,bool> fixedPart=n=>info.propId=="P04"?n.StartsWith("Track"):info.propId=="P05"?n.StartsWith("Fixed"):n.StartsWith("Fixed_")||n.StartsWith("AXIS_");
            var path=PrefabUtility.GetPrefabAssetPathOfNearestInstanceRoot(info.gameObject);
            if(string.IsNullOrEmpty(path))path=AssetDatabase.FindAssets(info.propId+" t:Prefab",new[]{"Assets/TripoModels/Corrected/Prefabs"}).Select(AssetDatabase.GUIDToAssetPath).First();
            var copy=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>(path),root);
            copy.name="固定导轨_"+target.name+"_"+target.worldId;
            copy.transform.SetPositionAndRotation(info.transform.position,info.transform.rotation);copy.transform.localScale=info.transform.lossyScale;
            copy.AddComponent<ShiftMechanismFixture>().target=target;
            foreach(var p in copy.GetComponentsInChildren<ShiftPortal>(true))p.enabled=false;
            foreach(var p in copy.GetComponentsInChildren<TripoMirrorSurface>(true))p.enabled=false;
            foreach(var r in copy.GetComponentsInChildren<Renderer>(true))r.enabled=fixedPart(r.name);
            foreach(var c in copy.GetComponentsInChildren<Collider>(true))c.enabled=fixedPart(c.name)&&!c.name.StartsWith("AXIS_");
            foreach(var r in info.GetComponentsInChildren<Renderer>(true))if(fixedPart(r.name)||r.name=="ClosedBackHousing")r.enabled=false;
            foreach(var c in info.GetComponentsInChildren<Collider>(true))if(fixedPart(c.name)||c.name=="ClosedBackHousing")c.enabled=false;
            if(portal.stableId.StartsWith("3-07:"))UnityEngine.Object.DestroyImmediate(copy);
        }
        static void FitCarriage(ShiftMovable mirror,Vector3 envelope)
        {
            Physics.SyncTransforms();var b=mirror.Bounds;var size=b.size;
            mirror.transform.localScale=Vector3.Scale(mirror.transform.localScale,new Vector3(envelope.x/size.x,envelope.y/size.y,envelope.z/size.z));
            Physics.SyncTransforms();
        }
        static GameObject BoardingDeck(ShiftMovable mirror,bool active)
        {
            var old=mirror.transform.Find("升降镜承步板");if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);
            var deck=GameObject.CreatePrimitive(PrimitiveType.Cube);deck.name="升降镜承步板";deck.transform.SetParent(mirror.transform,false);
            deck.transform.localPosition=Vector3.up*.03f;deck.transform.localScale=new Vector3(1.2f,.06f,1.2f);
            deck.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Metal.mat");
            deck.SetActive(active);return deck;
        }
        static void UpperLanding(Transform parent,Vector3 center,Vector3 size)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name="M_上层镜前落脚台";g.transform.SetParent(parent,false);g.transform.position=center;g.transform.localScale=size;
            g.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Ceiling_Ivory.mat");
        }
        static void SeatPortableOnFloor(ShiftMovable item)
        {
            Physics.SyncTransforms();var b=item.Bounds;float lift=0;
            foreach(var hit in Physics.RaycastAll(new Vector3(b.center.x,b.min.y+.1f,b.center.z),Vector3.down,.2f,~0,QueryTriggerInteraction.Ignore))
                if(!hit.transform.IsChildOf(item.transform)&&hit.normal.y>.99f)lift=Mathf.Max(lift,hit.point.y-b.min.y+.005f);
            if(lift>.006f&&lift<.1f)item.transform.position+=Vector3.up*lift;
        }
        static void RepairAssembly(ShiftChapterSection section,Transform root)
        {
            string id=section.levelId;
            foreach(var lamp in section.GetComponentsInChildren<TripoModelInfo>(true).Where(p=>p.propId=="P36"))foreach(var c in lamp.GetComponentsInChildren<Collider>(true))c.enabled=false;
            if(id=="4-03"||id=="4-09")
            {
                var bench=Movable(section,"ExcludedBench");var p=bench.transform.position;p.y=bench.transform.parent.position.y+.01f;bench.transform.position=p;
                bench.localGrip=new Vector3(0,.2f,-1.9f);
            }
            if(id=="1-06")foreach(var glass in section.GetComponentsInChildren<Collider>().Where(c=>c.name.StartsWith("Front_Glass")))
            {var p=glass.transform.localPosition;p.z=7.65f;glass.transform.localPosition=p;}
            if(id=="1-06")ShiftLevel106Repair.ApplySection(section);
            if(id=="4-09")
            {
                var frame=Movable(section,"PavilionFrame");var p=frame.transform.position;p.z=Observed(section,"SecondGreyBridge").transform.position.z-.25f;frame.transform.position=p;
            }
            if(id=="1-09"&&!section.GetComponentsInChildren<Transform>(true).Any(t=>t.name=="_PassabilityV2"))
            {
                var clinic=Movable(section,"MovingClinic");var sample=Movable(section,"ClinicStairSample");
                var cp=clinic.transform.localPosition;cp.z=4;clinic.transform.localPosition=cp;
                clinic.railStart.z=clinic.transform.position.z;clinic.railEnd.z=clinic.transform.position.z;
                var landing=section.GetComponentsInChildren<Transform>(true).First(t=>t.name=="IntermediateDeck_8x6_Top2.4m");
                var lp=landing.localPosition;lp.z=3;landing.localPosition=lp;
                foreach(var glass in landing.GetComponentsInChildren<Collider>().Where(c=>c.name.StartsWith("Front_Glass")))
                {var gp=glass.transform.localPosition;gp.z=3.15f;glass.transform.localPosition=gp;}
                sample.transform.position=clinic.transform.position+new Vector3(-.8f,.91f,-1.5f);
                var old=clinic.transform.Find("样品承台");if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);
                var tray=GameObject.CreatePrimitive(PrimitiveType.Cube);tray.name="样品承台";tray.transform.SetParent(clinic.transform,false);
                tray.transform.localPosition=new Vector3(-.8f,.86f,-1.5f);tray.transform.localScale=new Vector3(1,.08f,.8f);
                tray.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Oak.mat");
            }
            if(id=="5-03")foreach(var mirror in section.GetComponentsInChildren<ShiftMovable>().Where(m=>m.name=="P"))
            {var size=mirror.Bounds.size;size.y=2.2f;FitCarriage(mirror,size);}
            foreach(var cabin in section.GetComponentsInChildren<ShiftMovable>().Where(m=>m.motion==Motion.Rail&&(m.name.StartsWith("C_")||m.name=="D_O80"||m.name=="L_R60"||m.name=="R_U80")))
            {
                foreach(var roof in cabin.GetComponentsInChildren<BoxCollider>().Where(c=>c.name=="CabinRoof"))
                {var center=roof.center;center.y=-.07f/Mathf.Abs(roof.transform.lossyScale.y);roof.center=center;}
                foreach(var c in section.GetComponentsInChildren<Collider>().Where(c=>c.name==cabin.name+"_RecessedRail"))
                {var fixture=c.GetComponent<ShiftMechanismFixture>();if(!fixture)fixture=c.gameObject.AddComponent<ShiftMechanismFixture>();fixture.target=cabin;}
            }
            foreach(var shutter in section.GetComponentsInChildren<ShiftMovable>().Where(m=>m.motion==Motion.Rail&&(m.name.Contains("Shutter")||m.name.Contains("SlidingMirror"))))SeparateWindowMount(shutter,section);
            if(id=="4-04")
            {
                var shutter=Movable(section,"SouthShutterPocket");FitCarriage(shutter,new Vector3(.12f,1.4f,1.6f));
            }
            if(id=="4-06")
            {
                var shutter=Movable(section,"Window1Shutter");
                foreach(var box in section.GetComponentsInChildren<BoxCollider>(true).Where(c=>c.name.StartsWith("CUT_South_")).ToArray())
                {
                    var bounds=new Bounds(box.transform.TransformPoint(box.center),Vector3.Scale(box.size,ShiftSeam.Abs(box.transform.lossyScale)));
                    float lo=shutter.transform.position.x-.12f,hi=shutter.transform.position.x+.12f;
                    if(hi<bounds.min.x||lo>bounds.max.x||Mathf.Abs(bounds.center.z-shutter.railEnd.z)>shutter.Bounds.extents.z+.2f)continue;
                    var renderer=box.GetComponent<Renderer>();box.enabled=false;if(renderer)renderer.enabled=false;
                    foreach(var interval in new[]{new Vector2(bounds.min.x,Mathf.Min(lo,bounds.max.x)),new Vector2(Mathf.Max(hi,bounds.min.x),bounds.max.x)})
                    {
                        if(interval.y-interval.x<.005f)continue;var piece=GameObject.CreatePrimitive(PrimitiveType.Cube);piece.name="遮板南槽_永久墙";piece.transform.SetParent(root,false);
                        piece.transform.position=new Vector3((interval.x+interval.y)*.5f,bounds.center.y,bounds.center.z);piece.transform.localScale=new Vector3(interval.y-interval.x,bounds.size.y,bounds.size.z);
                        if(renderer)piece.GetComponent<Renderer>().sharedMaterial=renderer.sharedMaterial;
                    }
                }
            }
            if(id=="5-04")
            {
                var cabin=Movable(section,"SlidingCabin");var bridge=Observed(section,"C_Grey2mBridge");var support=Observed(section,"P_WideSupport");
                foreach(var handle in section.GetComponentsInChildren<ShiftBridgeHandle>())if(handle.bridge==bridge)handle.transform.position=cabin.railStart+Vector3.back*1.5f;
                var b=bridge.transform.position;b.x=cabin.transform.position.x;bridge.transform.position=b;bridge.transform.SetParent(cabin.transform,true);
                if(bridge.unsupportedPose){b=bridge.unsupportedPose.position;b.x=cabin.transform.position.x;bridge.unsupportedPose.position=b;bridge.unsupportedPose.SetParent(cabin.transform,true);}
                var white=support.solids.FirstOrDefault(c=>c.name=="WhiteBody");
                if(white){float top=bridge.GetComponent<ShiftMovable>().Bounds.min.y;var d=white.bounds.max.y-top;if(d>.008f)support.transform.position-=Vector3.up*d;}
                var deck=cabin.transform.Find("CabinDeck");if(deck){foreach(var c in deck.GetComponents<Collider>())c.enabled=false;foreach(var r in deck.GetComponents<Renderer>())r.enabled=false;}
                foreach(string name in new[]{"舱底南岸","舱底北岸"}){var old=cabin.transform.Find(name);if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);}
                for(int i=0;i<2;i++)
                {
                    var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=i==0?"舱底南岸":"舱底北岸";g.transform.SetParent(cabin.transform,false);
                    g.transform.localPosition=new Vector3(0,-.04f,i==0?-1.5f:1.5f);g.transform.localScale=new Vector3(4,.08f,1);
                    g.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Salmon.mat");
                }
            }
            Physics.SyncTransforms();
        }
        static void SeparateWindowMount(ShiftMovable item,ShiftChapterSection section)
        {
            for(int pass=0;pass<4;pass++)
            {
                Vector3 correction=Vector3.zero;var original=item.transform.position;
                for(int stop=0;stop<=4;stop++)
                {
                item.transform.position=Vector3.Lerp(item.railStart,item.railEnd,stop/4f);Physics.SyncTransforms();
                foreach(var c in item.GetComponentsInChildren<Collider>())if(c.enabled&&!c.isTrigger)
                foreach(var other in Physics.OverlapBox(c.bounds.center,c.bounds.extents,Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
                {
                    if(other.transform.IsChildOf(item.transform))continue;
                    if(!(other.name.Contains("Window")||other.name.Contains("ObservationSlot")||other.name=="HalfMetreLightHood"))continue;
                    if(Physics.ComputePenetration(c,c.transform.position,c.transform.rotation,other,other.transform.position,other.transform.rotation,out var direction,out float depth)&&depth>.008f&&depth<.15f)
                    {
                        var a=item.Bounds;var b=other.bounds;bool x=a.size.x<a.size.z;
                        float distance=x?a.center.x-b.center.x:a.center.z-b.center.z;
                        float span=x?a.extents.x+b.extents.x:a.extents.z+b.extents.z;
                        var delta=(x?Vector3.right:Vector3.forward)*(distance>0?1:-1)*(span-Mathf.Abs(distance)+.012f);
                        if(delta.magnitude>correction.magnitude&&delta.magnitude<.6f)correction=delta;
                    }
                }
                }
                item.transform.position=original;Physics.SyncTransforms();
                if(correction.sqrMagnitude<.00001f)break;
                item.transform.position+=correction;item.railStart+=correction;item.railEnd+=correction;
                foreach(var handle in section.GetComponentsInChildren<ShiftMechanismHandle>().Where(h=>h.target==item&&!h.transform.IsChildOf(item.transform)))handle.transform.position+=correction;
            }
        }
        static void RailMirror(ShiftChapterSection section,string name,bool onlyMirrorWorld,Transform root,bool vertical=false)
        {
            foreach(var mirror in section.GetComponentsInChildren<ShiftMovable>(true).Where(m=>m.name==name))
            {
                mirror.motion=Motion.Rail;mirror.operationWorld=onlyMirrorWorld?"M":"";mirror.requiresHandle=onlyMirrorWorld;
                mirror.allowRailRotation=vertical;mirror.angleMin=0;mirror.angleMax=180;
                if(onlyMirrorWorld&&mirror.worldId!="M")continue;
                Handle(root,mirror,mirror.railStart+new Vector3(.72f,1.05f,0),onlyMirrorWorld?"M":"",false);
                Handle(root,mirror,mirror.railEnd+new Vector3(.72f,1.05f,0),onlyMirrorWorld?"M":"",false);
            }
        }
        static void MountMirror(ShiftChapterSection section,Transform root)
        {
            FreeMirrors(section,"P");var mirror=Movable(section,"P","M");
            if(!mirror)throw new Exception("Missing movable mirror P in 3-09");
            Vector3 origin=mirror.GetComponent<ShiftPortal>().worldRoot.position;
            var lower=Group("P_竖轨底停位",root);lower.position=origin+new Vector3(9,0,9.6f);lower.rotation=Quaternion.Euler(0,90,0);
            var upper=Group("P_竖轨顶停位",root);upper.position=lower.position+Vector3.up*2.4f;upper.rotation=lower.rotation;
            var mount=root.gameObject.AddComponent<ShiftMirrorMount>();mount.mirror=mirror;mount.lower=lower;mount.upper=upper;
            mount.boardingDeck=BoardingDeck(mirror,false);
            var other=Movable(section,"P","R");if(other)BoardingDeck(other,false);
            Handle(root,mirror,lower.position+new Vector3(0,1.05f,-.8f),"M",false);
            Handle(root,mirror,upper.position+new Vector3(0,1.05f,-.8f),"M",false);
            Handle(root,mirror,upper.position+new Vector3(0,1.05f,.8f),"M",true);
        }
        static void ShutterHandles(ShiftChapterSection section,Transform root)
        {
            foreach(var shutter in section.GetComponentsInChildren<ShiftMovable>(true).Where(m=>m.motion==Motion.Rail&&!m.GetComponent<ShiftObserved>()))
            {
                Handle(root,shutter,shutter.railStart+Vector3.up*.75f,shutter.worldId,false);
                Handle(root,shutter,shutter.railEnd+Vector3.up*.75f,shutter.worldId,false);
            }
        }
        static void MaintenanceHandle(ShiftChapterSection section,Transform root)
        {
            var shutter=Movable(section,"OrdinaryMirrorOrShutter");if(!shutter)throw new Exception("Missing maintenance shutter "+section.levelId);
            shutter.operationWorld="R";shutter.requiresHandle=true;
            var q=section.GetComponentsInChildren<ShiftPortal>().First(p=>p.enabled&&p.worldId=="R"&&p.name=="Q_Maintenance");
            Handle(root,shutter,q.transform.position+q.Plane.forward*.65f+Vector3.up*1.05f,"R",false);
        }
    }
}
#endif
