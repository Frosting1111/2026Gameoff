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
using Motion=Shift.Gameplay.Motion;
namespace Shift.Integration
{
    public static class ShiftGameplayChecks
    {
        const string Output="ArtSource/GameplayReview";
        static readonly List<string> checks=new List<string>();
        static void Check(bool value,string name)
        {checks.Add((value?"PASS ":"FAIL ")+name);if(!value)throw new Exception(name);}
        static GameObject Box(string name,Vector3 p,Vector3 size,Transform parent=null)
        {var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.position=p;g.transform.localScale=size;if(parent)g.transform.SetParent(parent,true);return g;}
        [MenuItem("Shift/玩法/验证基础移动与交互规则")]
        public static string RunFoundation()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Foundation checks require edit mode");
            var previous=SceneManager.GetActiveScene().path;EditorSceneManager.SaveOpenScenes();checks.Clear();
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Single);
            try
            {
                var origin=new Vector3(20000,0,20000);
                var map=new GameObject("Review map").AddComponent<ShiftChapterMap>();map.continuous=true;map.persistProgress=false;ShiftChapterMap.Instance=map;
                var session=new GameObject("Review session").AddComponent<ShiftSession>();session.chapter=1;session.levelId="1-01";session.allowScale=session.allowColor=session.allowMirror=session.allowObservation=true;ShiftSession.Instance=session;
                Box("Ground",origin-Vector3.up*.1f,new Vector3(24,.2f,24));
                var actor=new GameObject("Review player");actor.transform.position=origin;actor.AddComponent<CharacterController>();
                var p=actor.AddComponent<ShiftPlayer>();ShiftPlayer.Instance=p;var eye=new GameObject("Eye");eye.transform.SetParent(actor.transform,false);p.eye=eye.AddComponent<Camera>();p.ApplyScale();
                Physics.SyncTransforms();
                Check(ShiftLevelCatalog.All.Length==45&&ShiftLevelCatalog.All.Select(d=>d.id).Distinct().Count()==45,"45 unique PDF exercise definitions");
                Check(p.HasGround(origin,1)&&p.CanOccupy(origin,1),"Normal body starts on real supporting ground");
                var before=p.transform.position;p.Move(new Vector2(1,1),.1f);
                var travel=p.transform.position-before;Check(Mathf.Abs(new Vector2(travel.x,travel.z).magnitude-.3f)<.03f,"Diagonal movement is normalized to 3 m/s");
                p.Warp(origin,Quaternion.identity,"R");p.modeB=true;
                Check(p.TryScale(.25f),"B allows quarter-scale body");
                Check(Vector3.Distance(p.transform.position,origin)<.001f&&Mathf.Abs(p.eye.transform.localPosition.y-.4125f)<.001f,"Scaling preserves feet and sets 0.4125 m eye height");
                Check(Mathf.Abs(p.Motor.height-.45f)<.001f&&Mathf.Abs(p.Motor.stepOffset-.075f)<.001f&&p.eye.fieldOfView==80,"Capsule, step height and fixed FOV scale correctly");
                var ceiling=Box("Low ceiling",origin+Vector3.up*2.4f,new Vector3(4,.2f,4));Physics.SyncTransforms();
                Check(!p.TryScale(4)&&Mathf.Approximately(p.bodyScale,.25f)&&Vector3.Distance(p.transform.position,origin)<.001f,"Blocked enlargement rolls back all body state");
                Check(p.TryScale(1),"Return to normal scale under sufficient clearance");UnityEngine.Object.DestroyImmediate(ceiling);
                p.modeB=false;
                var sample=Box("Sample",origin+new Vector3(0,.2f,1),Vector3.one*.4f).AddComponent<ShiftMovable>();sample.stableId="review:sample";sample.gripSpan=.4f;sample.localGrip=Vector3.up*.2f;
                Physics.SyncTransforms();Check(p.TryGrab(sample)&&p.held==sample,"A grabs a visible reachable physical item");
                Check(p.TryMode(true)&&p.held==sample,"A to B preserves held object identity");
                Check(!p.TryRelease(),"B cannot release held objects");
                Check(p.TryScale(.25f)&&Mathf.Abs(sample.sizeMultiplier-.25f)<.001f,"Held item changes by relative body scale");
                Check(p.TryMode(false)&&p.TryRelease()&&!p.held&&Mathf.Abs(sample.sizeMultiplier-.25f)<.001f,"A release preserves the independently scaled item");
                UnityEngine.Object.DestroyImmediate(sample.gameObject);p.modeB=true;p.TryScale(1);p.modeB=false;
                var carriage=new GameObject("Sliding room");carriage.transform.position=origin+new Vector3(3,.6f,0);
                Box("Cabin floor",origin+new Vector3(3,.5f,0),new Vector3(2,.2f,2),carriage.transform);
                var rail=carriage.AddComponent<ShiftMovable>();rail.stableId="review:rail";rail.motion=Motion.Rail;rail.gripSpan=.5f;rail.railStart=carriage.transform.position;rail.railEnd=rail.railStart+Vector3.forward*2;
                p.Warp(origin+new Vector3(3,.6f,0),Quaternion.identity,"R");Physics.SyncTransforms();
                Check(rail.Operate(p,.5f)&&Vector3.Distance(p.transform.position,origin+new Vector3(3,.6f,1))<.01f,"A sliding room carries its rider by the same translation");
                var obstacle=Box("Rider obstacle",origin+new Vector3(3,1.7f,1.55f),new Vector3(2.2f,2.2f,.2f));Physics.SyncTransforms();
                Check(!rail.Operate(p,.5f)&&Mathf.Abs(rail.railPosition-.5f)<.001f&&Vector3.Distance(p.transform.position,origin+new Vector3(3,.6f,1))<.01f,"Rider collision rolls back both room and player");
                UnityEngine.Object.DestroyImmediate(obstacle);p.Warp(origin,Quaternion.identity,"R");
                var item=Box("Picture item",origin+new Vector3(-3,.12f,0),Vector3.one*.2f).AddComponent<ShiftMovable>();item.stableId="review:picture";item.gameObject.SetActive(false);
                var tray=new GameObject("Tray").transform;tray.position=origin+new Vector3(-3,.12f,0);
                var picture=new GameObject("Picture").AddComponent<ShiftPicture>();picture.item=item;picture.tray=tray;picture.stableId="review:picture-frame";
                picture.Interact(p);Check(picture.taken&&item.gameObject.activeSelf,"Picture outputs one physical item onto a clear tray");
                picture.Interact(p);Check(!picture.taken&&!item.gameObject.activeSelf,"Returning an item reuses its original identity");
                var occupied=Box("Occupied tray",tray.position,Vector3.one*.5f);Physics.SyncTransforms();picture.Interact(p);
                Check(!picture.taken&&!item.gameObject.activeSelf,"An occupied tray rejects extraction without creating duplicates");UnityEngine.Object.DestroyImmediate(occupied);
                session.ready=true;
                var goal=new GameObject("Goal").AddComponent<ShiftLevelLogic>();goal.levelId="1-01";goal.exit=new GameObject("Exit").transform;goal.exit.position=origin;
                Check(goal.TryComplete(p)&&session.CompletedInChapter==1&&!goal.TryComplete(p),"Physical exit completion is recorded exactly once");
                rail.allowRailRotation=true;rail.operationWorld="M";
                var saved=session.Capture();var json=JsonUtility.ToJson(saved);var decoded=JsonUtility.FromJson<ShiftSnapshot>(json);
                rail.motion=Motion.Free;rail.transform.position+=Vector3.right*3;session.completedLevels.Clear();
                session.Restore(decoded);
                Check(rail.motion==Motion.Rail&&rail.allowRailRotation&&rail.operationWorld=="M"&&session.completedLevels.Contains("1-01"),"Save/checkpoint round trip restores constraints and level progress");
            }
            catch(Exception error){checks.Add("ERROR "+error);throw;}
            finally
            {
                Directory.CreateDirectory(Output);File.WriteAllLines(Output+"/foundation-checks.txt",checks);
                if(ShiftSession.Instance)ShiftSession.Instance.BeginNewJourney();
                ShiftPlayer.Instance=null;ShiftSession.Instance=null;ShiftChapterMap.Instance=null;
                if(!string.IsNullOrEmpty(previous))EditorSceneManager.OpenScene(previous);
            }
            return checks.Count+" foundation checks passed";
        }
        public static string ValidateBindings()
        {
            var results=new List<string>();var errors=new List<string>();int levels=0;
            for(int chapter=1;chapter<=5;chapter++)
            {
                var scene=EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(chapter));var map=UnityEngine.Object.FindFirstObjectByType<ShiftChapterMap>();
                foreach(var section in map.sections.Where(s=>!s.restArea))
                {
                    levels++;var logic=section.GetComponent<ShiftLevelLogic>();
                    if(!logic||logic.Definition==null||!section.GetComponentInChildren<ShiftLevelExit>(true))errors.Add("Missing per-level logic: "+section.levelId);
                    foreach(var m in section.GetComponentsInChildren<ShiftMovable>(true))
                    {
                        if((section.levelId=="3-04"||section.levelId=="3-06"||section.levelId=="5-03")&&m.GetComponent<ShiftPortal>()&&m.motion!=Motion.Free)errors.Add("Portable mirror constrained: "+section.levelId);
                        if(m.GetComponent<ShiftObserved>()&&!m.GetComponent<ShiftObserved>().requiresDirectObservation&&m.movable)errors.Add("Support bridge can be carried: "+section.levelId);
                    }
                    foreach(var p in section.GetComponentsInChildren<ShiftPortal>(true).Where(p=>p.enabled))if(!p.surface||!p.screen)errors.Add("Unbound mirror: "+section.levelId);
                    if(section.levelId=="3-09"&&!section.GetComponentInChildren<ShiftMirrorMount>())errors.Add("Missing mirror lift dock in 3-09");
                    results.Add(section.levelId+"\t"+(logic&&logic.Definition!=null?logic.Definition.title:"MISSING")+"\t"+section.GetComponentsInChildren<ShiftMechanismHandle>(true).Length+" handles");
                }
                var radios=map.GetComponentsInChildren<ShiftRadio>(true);
                if(radios.Length!=1||!radios[0].requireChapterCompletion)errors.Add("Chapter loading gate invalid: "+chapter);
            }
            File.WriteAllLines(Output+"/binding-validation.txt",new[]{"Levels: "+levels,"Errors: "+errors.Count}.Concat(errors).Concat(results));
            EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(1));return levels+" levels checked; errors: "+errors.Count;
        }
    }
}
#endif
