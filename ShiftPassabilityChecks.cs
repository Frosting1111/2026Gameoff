#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Shift.Gameplay;
using Motion=Shift.Gameplay.Motion;
namespace Shift.Integration
{
    public static class ShiftPassabilityChecks
    {
        static readonly List<string> results=new List<string>();
        static ShiftPlayer p;static ShiftChapterMap map;static ShiftSession session;
        static void Check(bool value,string name){results.Add((value?"PASS ":"FAIL ")+name);}
        static Bounds Part(ShiftMovable m,string name)=>m.GetComponentsInChildren<Collider>().First(c=>c.name==name).bounds;
        static Vector3 Top(Bounds b)=>new Vector3(b.center.x,b.max.y+.012f,b.center.z);
        static void Setup()
        {
            p=UnityEngine.Object.FindFirstObjectByType<ShiftPlayer>();map=UnityEngine.Object.FindFirstObjectByType<ShiftChapterMap>();session=UnityEngine.Object.FindFirstObjectByType<ShiftSession>();
            ShiftPlayer.Instance=p;ShiftChapterMap.Instance=map;ShiftSession.Instance=session;map.persistProgress=false;session.ready=true;p.inputLocked=false;p.ClearHeld();p.bodyScale=1;p.modeB=false;p.ApplyScale();Physics.SyncTransforms();
        }
        static void At(ShiftChapterSection s,float scale=1)
        {map.EnterSection(s.index,false);p.ClearHeld();p.bodyScale=scale;p.modeB=false;p.ApplyScale();p.Warp((s.index==0?session.spawn.position:s.entry.position)+Vector3.up*.012f,Quaternion.identity,"R");ShiftPortal.SyncPairs();ShiftSession.Reconcile(p,true);}
        static bool Walk(IEnumerable<Vector3> path,string label)
        {
            int waypoint=0;
            foreach(var target in path)
            {
                float still=0;bool reached=false;
                for(int i=0;i<1800;i++)
                {
                    var d=target-p.transform.position;d.y=0;
                    if(d.magnitude<.025f){reached=true;break;}
                    var before=p.transform.position;p.transform.rotation=Quaternion.LookRotation(d);p.Move(Vector2.up,Mathf.Min(1f/30,d.magnitude/(p.speed*p.bodyScale)));
                    if(Vector3.Distance(before,p.transform.position)<.0002f)still+=1f/30;else still=0;
                    if(still>.6f)break;
                }
                if(!reached){Check(false,label+" blocked at waypoint "+waypoint+" feet="+p.transform.position.ToString("F3")+" target="+target.ToString("F3"));return false;}
                waypoint++;
            }
            Check(p.HasGround(p.transform.position,p.bodyScale),label+" real capsule reached supported destination feet="+p.transform.position.ToString("F3"));return true;
        }
        static void Dock(ShiftMovable m)
        {
            var g=m.GetComponent<ShiftCorridorPlacement>();m.transform.SetPositionAndRotation(g.referenceRoot.TransformPoint(g.dockPosition),g.referenceRoot.rotation*g.dockRotation);m.transform.localScale*=g.intendedScale/m.sizeMultiplier;m.sizeMultiplier=g.intendedScale;Physics.SyncTransforms();
            Check(m.Clear(p),m.name+" solved placement clears real geometry");
        }
        static Vector3 Side(Vector3 point,Vector3 turn,Vector3 axis)=>point+axis*Vector3.Dot(turn-point,axis);
        public static Vector3[] Interior(ShiftMovable m,bool roof=false)
        {
            var points=new List<Vector3>();var axis=m.transform.right;var entrance=Part(m,"EntranceLanding");var entry=Top(entrance);float ex=Mathf.Abs(axis.x)*entrance.extents.x+Mathf.Abs(axis.z)*entrance.extents.z;
            var outside=entry-axis*(ex+.6f);outside.y=m.transform.position.y+.01f;points.Add(outside);points.Add(entry);
            for(int i=1;i<=3;i++)
            {
                var b=Part(m,"Ramp_"+i);float extent=Mathf.Abs(axis.x)*b.extents.x+Mathf.Abs(axis.z)*b.extents.z;var direction=axis*(i==2?-1:1);
                var low=b.center-direction*(extent-.025f);low.y=b.min.y+.025f;var high=b.center+direction*(extent-.025f);high.y=b.max.y+.012f;
                points.Add(low);points.Add(high);
                if(i<3)
                {
                    var turn=Top(Part(m,"TurnLanding_"+(i-1)));var next=Part(m,"Ramp_"+(i+1));var a=Side(high,turn,axis);a.y=turn.y;var b1=Side(next.center,turn,axis);b1.y=turn.y;points.Add(a);points.Add(b1);
                }
            }
            if(roof)points.Add(Top(Part(m,"TopTransfer")));
            else {var exit=Part(m,"ExitLanding");var end=Top(exit);points.Add(end);float dx=Mathf.Abs(axis.x)*exit.extents.x+Mathf.Abs(axis.z)*exit.extents.z;points.Add(end+axis*(dx+.2f));}
            return points.ToArray();
        }
        public static string Chapter1()
        {
            Setup();if(map.chapter!=1)throw new Exception("Open chapter 1");results.Clear();var initial=session.Capture();
            try
            {
                foreach(var s in map.sections.Where(s=>!s.restArea))
                {
                    session.Restore(initial);At(s);var items=s.GetComponentsInChildren<ShiftMovable>(true);
                    if(s.levelId=="1-01")
                    {
                        p.bodyScale=.25f;p.modeB=true;p.ApplyScale();var frame=s.GetComponentsInChildren<Transform>().First(t=>t.name=="FixedHollowHinge");var a=frame.position+Vector3.back*.9f;a.y=s.entry.position.y+.012f;p.Warp(a,Quaternion.identity,"R");Walk(new[]{a+Vector3.forward*1.8f},"1-01 quarter-body hatch");continue;
                    }
                    if(new[]{"1-02","1-03","1-04","1-05"}.Contains(s.levelId))
                    {
                        var m=items.Single();Dock(m);float scale=s.levelId=="1-02"?4:s.levelId=="1-05"?1:.25f;p.bodyScale=scale;p.modeB=true;p.ApplyScale();
                        if(s.levelId=="1-02"||s.levelId=="1-05")
                        {
                            var step=m.transform.right*(s.levelId=="1-02"?1:0)+m.transform.forward*(s.levelId=="1-05"?1:0);var a=Top(Part(m,"Step_1"))-step*(s.levelId=="1-02"?1.8f:.7f);a.y=s.entry.position.y+.012f;
                            p.Warp(a,Quaternion.LookRotation(step),"R");var path=Enumerable.Range(1,s.levelId=="1-02"?3:4).Select(i=>Top(Part(m,"Tread_"+i))).ToList();path.Add(path.Last()+step*1.2f);Walk(path,s.levelId+" stair ascent with step margin");
                        }
                        else {var route=Interior(m);p.Warp(route[0],Quaternion.identity,"R");Walk(route.Skip(1),s.levelId+" complete internal ramps and platform");}
                        Check(Mathf.Abs(p.transform.position.y-s.exit.position.y)<.15f,s.levelId+" arrived at exit elevation");
                    }
                    if(s.levelId=="1-08")
                    {
                        var lower=items.Single(m=>m.name=="LowerHouse");var upper=items.Single(m=>m.name=="UpperHouse");upper.gameObject.SetActive(false);Dock(lower);upper.gameObject.SetActive(true);Dock(upper);Check(lower.Clear(p),"1-08 stacked houses clear each other");p.bodyScale=.25f;p.modeB=true;p.ApplyScale();var route=Interior(lower,true);p.Warp(route[0],Quaternion.identity,"R");
                        if(Walk(route.Skip(1),"1-08 lower house interior"))
                        {
                            var next=Interior(upper);var a=next[0];a.y=next[1].y;var shoulder=Part(lower,"RoofShoulder");var corner=Side(p.transform.position,shoulder.center,lower.transform.forward);corner.y=shoulder.max.y+.012f;var crossing=Part(lower,"RoofCrossing");var front=Side(corner,crossing.center,lower.transform.right);var across=Side(front,a,lower.transform.forward);Walk(new[]{corner,front,across,a}.Concat(next.Skip(1)),"1-08 roof transfer and upper house interior");
                        }
                    }
                    if(s.levelId=="1-09")
                    {
                        var cabin=items.Single(m=>m.name=="MovingClinic");cabin.transform.position=cabin.railEnd;cabin.railPosition=1;Physics.SyncTransforms();Check(cabin.Clear(p),"1-09 cabin fits at rail destination");
                        p.bodyScale=.25f;p.modeB=true;p.ApplyScale();var route=Interior(cabin);p.Warp(route[0],Quaternion.identity,"R");Walk(route.Skip(1),"1-09 cabin interior to intermediate deck");
                        var sample=items.Single(m=>m.name=="ClinicStairSample");Dock(sample);p.bodyScale=4;p.ApplyScale();var dir=sample.transform.right;var a=Top(Part(sample,"Step_1"))-dir*1.8f;a.y=sample.transform.position.y+.01f;p.Warp(a,Quaternion.LookRotation(dir),"R");var steps=Enumerable.Range(1,3).Select(i=>Top(Part(sample,"Tread_"+i))).ToList();steps.Add(steps.Last()+dir*1.2f);Walk(steps,"1-09 final stairs");
                    }
                }
            }
            finally{session.Restore(initial);File.WriteAllLines("ArtSource/PassabilityReview/chapter1-walking.txt",results);}
            return string.Join("\n",results);
        }
        public static string Global()
        {
            results.Clear();
            for(int chapter=1;chapter<=5;chapter++)
            {
                EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(chapter));Setup();var initial=session.Capture();
                foreach(var s in map.sections.Where(s=>!s.restArea))
                {
                    session.Restore(initial);At(s);Check(p.HasGround(p.transform.position,1)&&p.CanOccupy(p.transform.position,1),s.levelId+" normal entry ground and clearance");
                    p.Warp(s.exit.position+Vector3.up*.012f,Quaternion.identity,"R");Check(p.HasGround(p.transform.position,1)&&p.CanOccupy(p.transform.position,1),s.levelId+" normal exit ground and clearance");
                    var logic=s.GetComponent<ShiftLevelLogic>();Check(logic&&logic.exit&&logic.Definition!=null&&s.GetComponentInChildren<ShiftLevelExit>(),s.levelId+" physical completion bindings");
                    foreach(var m in s.GetComponentsInChildren<ShiftMovable>(true).Where(m=>m.motion==Motion.Rail&&m.movable&&m.gameObject.activeInHierarchy))
                    {
                        foreach(var loose in s.GetComponentsInChildren<ShiftMovable>().Where(loose=>loose.motion==Motion.Free))loose.gameObject.SetActive(false);
                        p.modeB=false;p.bodyScale=4;p.ApplyScale();p.Warp(s.entry.position+Vector3.up*.012f,Quaternion.identity,m.operationWorld=="M"?"M":m.worldId);
                        bool moved=true;for(int step=0;step<4;step++)moved&=m.Operate(p,.25f);Check(moved,s.levelId+" "+m.worldId+" "+m.name+" rail full swept travel with loose samples removed");session.Restore(initial);At(s);
                    }
                }
                session.Restore(initial);
            }
            File.WriteAllLines("ArtSource/PassabilityReview/global-checks.txt",results);EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(1));
            return results.Count+" checks; failures="+results.Count(r=>r.StartsWith("FAIL"));
        }
        public static string CursorRules()
        {
            Setup();results.Clear();var saved=session.Capture();var at=new Vector3(20000,0,20000);GameObject item=null,wall=null;
            try
            {
                p.Warp(at,Quaternion.identity,"R");p.RestoreLook(Quaternion.identity);p.inputLocked=false;
                item=GameObject.CreatePrimitive(PrimitiveType.Cube);item.transform.position=p.eye.transform.position+Vector3.forward;item.transform.localScale=Vector3.one*.4f;
                var movable=item.AddComponent<ShiftMovable>();movable.gripSpan=.4f;Physics.SyncTransforms();
                Check(p.RefreshInteraction(),"Hand appears on reachable movable in A");
                p.modeB=true;Check(!p.RefreshInteraction(),"B suppresses grab hand");p.modeB=false;
                movable.gripSpan=4;Check(!p.RefreshInteraction(),"Grip too large suppresses grab hand");movable.gripSpan=.4f;
                wall=GameObject.CreatePrimitive(PrimitiveType.Cube);wall.transform.position=p.eye.transform.position+Vector3.forward*.5f;wall.transform.localScale=Vector3.one*.2f;Physics.SyncTransforms();
                Check(!p.RefreshInteraction(),"Occluding wall suppresses hand");wall.SetActive(false);
                item.transform.position+=Vector3.forward*3;Physics.SyncTransforms();Check(!p.RefreshInteraction(),"Out of reach suppresses hand");item.transform.position-=Vector3.forward*3;Physics.SyncTransforms();
                p.inputLocked=true;Check(!p.RefreshInteraction(),"Loading/input lock suppresses hand");p.inputLocked=false;
                var hand=(Texture2D)typeof(ShiftPlayer).GetMethod("HandCursor",System.Reflection.BindingFlags.NonPublic|System.Reflection.BindingFlags.Instance).Invoke(p,null);
                Check(hand&&hand.width==16&&hand.height==16,"Hand texture builds without row indexing errors");
                File.WriteAllBytes("ArtSource/PassabilityReview/interaction-hand.png",hand.EncodeToPNG());
            }
            finally
            {
                if(item)UnityEngine.Object.DestroyImmediate(item);if(wall)UnityEngine.Object.DestroyImmediate(wall);session.Restore(saved);p.RefreshInteraction();File.WriteAllLines("ArtSource/PassabilityReview/cursor-checks.txt",results);
            }
            return string.Join("\n",results);
        }
    }
}
#endif
