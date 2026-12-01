#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Shift.Gameplay;
using Motion=Shift.Gameplay.Motion;
namespace Shift.Integration
{
    public static class ShiftGameplayPlayChecks
    {
        static readonly List<string> results=new List<string>();
        static ShiftPlayer p;static ShiftChapterMap map;
        static void Check(bool value,string label){results.Add((value?"PASS ":"FAIL ")+label);}
        static void At(int index,string world="R")
        {
            p.ClearHeld();map.EnterSection(index,false);p.bodyScale=1;p.modeB=false;p.ApplyScale();p.inputLocked=false;
            Cursor.lockState=CursorLockMode.None;
            p.Warp(map.sections[index].entry.position,Quaternion.identity,world);ShiftPortal.SyncPairs();ShiftSession.Reconcile(p,true);
        }
        static ShiftMovable Item(string name,string world="R")=>map.sections[map.currentSection].GetComponentsInChildren<ShiftMovable>(true).First(m=>m.name==name&&m.worldId==world);
        static void Beside(ShiftMovable item,string world,Vector3 offset)
        {p.Warp(item.transform.position+offset,Quaternion.identity,world);ShiftPortal.SyncPairs();ShiftSession.Reconcile(p,true);}
        static bool WalkThrough(ShiftPortal portal)
        {
            var start=portal.Plane.position;start.y=portal.transform.position.y+.065f;
            p.Warp(start+portal.Plane.forward*.9f,Quaternion.LookRotation(-portal.Plane.forward),portal.worldId);
            p.TryMode(true);portal.CheckCrossing();string source=p.worldId;
            for(int i=0;i<70&&p.worldId==source;i++){p.Motor.Move(-portal.Plane.forward*.025f+Vector3.down*.01f);portal.CheckCrossing();}
            return p.worldId!=source;
        }
        public static string Chapter3()
        {
            if(!EditorApplication.isPlaying||!ShiftSession.Instance.ready)throw new Exception("A ready Play Mode session is required");
            p=ShiftPlayer.Instance;map=ShiftChapterMap.Instance;if(map.chapter!=3)throw new Exception("Open Chapter 3");
            map.persistProgress=false;var initial=ShiftSession.Instance.Capture();results.Clear();
            try
            {
                At(0);var portal=map.sections[0].GetComponentsInChildren<ShiftPortal>().First(x=>x.name=="P"&&x.worldId=="R");
                Check(WalkThrough(portal)&&Mathf.Abs(p.transform.position.y-portal.transform.position.y)<.2f,"3-01 front crossing uses the actual capsule and preserves floor height");
                At(1);var rail=Item("P");Beside(rail,"R",new Vector3(0,0,-1));
                bool moved=true;for(int i=0;i<4;i++)moved&=rail.Operate(p,.25f);
                Check(moved&&rail.railPosition==1,"3-02 horizontal mirror travels across all four rail increments");
                At(3);var portable=Item("P");Beside(portable,"R",new Vector3(0,0,-.8f));
                Check(p.TryGrab(portable)&&p.held==portable,"3-04 portable mirror can be grabbed without its feet clipping the floor");
                Check(p.TryRelease()&&!p.held,"3-04 portable mirror can be placed back onto real supporting ground");
                At(6,"M");var side=Item("P","M");Beside(side,"M",new Vector3(0,0,1));
                moved=true;for(int i=0;i<4;i++)moved&=side.Operate(p,.25f);
                Check(moved&&side.railPosition==1,"3-07 silver-backed carriage clears the full side pocket in both worlds");
                At(7,"M");var lift=Item("P","M");p.Warp(lift.railStart+new Vector3(0,2.4f,-1.3f),Quaternion.identity,"M");ShiftPortal.SyncPairs();
                moved=true;for(int i=0;i<4;i++)moved&=lift.Operate(p,.25f);
                bool rotated=true;for(int i=0;i<4;i++)rotated&=lift.RotateMounted(p,45);
                Check(moved&&rotated&&lift.railPosition==1&&lift.hingeAngle==180,"3-08 mirror lifts and flips without dragging the fixed guide housing");
                // Both proxies share the same valid front; use the physical M north landing after flipping.
                var lp=lift.GetComponent<ShiftPortal>();var start=lp.Plane.position;start.y=lift.railEnd.y+.065f;
                p.modeB=false;p.Warp(start+Vector3.forward*.9f,Quaternion.Euler(0,180,0),"M");p.TryMode(true);lp.CheckCrossing();
                for(int i=0;i<70&&p.worldId=="M";i++){p.Motor.Move(Vector3.back*.025f+Vector3.down*.01f);lp.CheckCrossing();}
                Check(p.worldId=="R"&&p.HasGround(p.transform.position,1)&&Mathf.Abs(p.transform.position.y-lift.railEnd.y)<.2f,"3-08 lifted mirror has real same-height boarding support at its upper stop");
                At(8,"M");var mount=map.sections[8].GetComponentInChildren<ShiftMirrorMount>();var dock=mount.mirror;
                dock.transform.SetPositionAndRotation(mount.lower.position+Vector3.left*.1f,mount.lower.rotation);Physics.SyncTransforms();ShiftPortal.SyncPairs();
                p.Warp(mount.lower.position+new Vector3(-1,0,0),Quaternion.Euler(0,90,0),"M");
                Check(mount.TryDock(dock,p)&&dock.motion==Motion.Rail&&dock.GetComponent<ShiftPortal>().counterpart.GetComponent<ShiftMovable>().motion==Motion.Rail,"3-09 docking changes both mirror representations into one linked lift");
                p.Warp(mount.upper.position+new Vector3(-1.3f,0,0),Quaternion.Euler(0,90,0),"M");
                moved=true;for(int i=0;i<4;i++)moved&=dock.Operate(p,.25f);
                rotated=true;for(int i=0;i<4;i++)rotated&=dock.RotateMounted(p,45);
                Check(moved&&rotated&&dock.railPosition==1&&dock.hingeAngle==180,"3-09 docked mirror lifts and turns through the full 180 degrees");
                var dp=dock.GetComponent<ShiftPortal>();start=dp.Plane.position;start.y=mount.upper.position.y+.065f;
                p.modeB=false;p.Warp(start+Vector3.right*.9f,Quaternion.Euler(0,-90,0),"M");p.TryMode(true);dp.CheckCrossing();
                for(int i=0;i<70&&p.worldId=="M";i++){p.Motor.Move(Vector3.left*.025f+Vector3.down*.01f);dp.CheckCrossing();}
                Check(p.worldId=="R"&&p.HasGround(p.transform.position,1)&&Mathf.Abs(p.transform.position.y-mount.upper.position.y)<.2f,"3-09 final mirror reaches the east upper exit without height compensation");
                var saved=ShiftSession.Instance.Capture();dock.motion=Motion.Free;mount.UpdateDeck();ShiftSession.Instance.Restore(saved);
                Check(dock.motion==Motion.Rail&&mount.boardingDeck.activeSelf,"Dock and carriage deck state survive checkpoint restoration");
            }
            catch(Exception error){results.Add("ERROR "+error);}
            finally{ShiftSession.Instance.Restore(initial);p.inputLocked=false;Cursor.lockState=CursorLockMode.None;}
            Directory.CreateDirectory("ArtSource/GameplayReview");File.WriteAllLines("ArtSource/GameplayReview/chapter3-play-checks.txt",results);
            return string.Join("\n",results);
        }
        public static string Chapter4()
        {
            if(!EditorApplication.isPlaying||!ShiftSession.Instance.ready)throw new Exception("A ready Play Mode session is required");
            p=ShiftPlayer.Instance;map=ShiftChapterMap.Instance;if(map.chapter!=4)throw new Exception("Open Chapter 4");
            map.persistProgress=false;var initial=ShiftSession.Instance.Capture();results.Clear();
            try
            {
                At(0);var white=map.sections[0].GetComponentsInChildren<ShiftObserved>().First(o=>o.requiresDirectObservation&&o.worldId=="R");
                var body=white.solids.First(c=>!c.isTrigger).bounds;p.modeB=true;white.Apply(false,p);
                p.Warp(body.center-Vector3.up*.9f,Quaternion.identity,"R");
                Check(!p.TryMode(false)&&p.modeB&&!white.IsPresent,"4-01 occupied white body rejects A restoration atomically");
                p.Warp(map.sections[0].entry.position,Quaternion.identity,"R");
                Check(p.TryMode(false)&&white.IsPresent,"4-01 leaving the white body permits normal A restoration");
                At(3);var bridge=map.sections[3].GetComponentsInChildren<ShiftObserved>().First(o=>!o.requiresDirectObservation);
                p.Warp(map.sections[3].entry.position,Quaternion.Euler(0,180,0),"R");p.modeB=true;ShiftObserved.Reconcile(true,p,true);
                Check(bridge.Fallen,"4-04 losing direct observation of the named support drops its gray bridge");
                p.modeB=false;ShiftSession.Reconcile(p,true);
                Check(bridge.Fallen&&bridge.supports.All(s=>s.IsPresent),"4-04 A restores its supports while the fallen bridge remains down");
                Check(bridge.TryReset(p)&&!bridge.Fallen,"4-04 the recovery mechanism pulls the same bridge back after support restoration");
                At(4);var screen=Item("ExcludedSolidScreen");Beside(screen,"R",Vector3.back*.8f);
                bool grabbed=p.TryGrab(screen);var anchor=screen.transform.TransformPoint(screen.localViewAnchor)-p.eye.transform.position;
                Check(grabbed&&Vector3.Cross(anchor,p.eye.transform.forward).magnitude<.02f,"4-05 carrying aligns the screen's authored observation anchor with the eye ray");
                At(7);var hole=Item("ExcludedPinholeFrame");Beside(hole,"R",Vector3.back*.8f);
                grabbed=p.TryGrab(hole);anchor=hole.transform.TransformPoint(hole.localViewAnchor)-p.eye.transform.position;
                Check(grabbed&&Vector3.Cross(anchor,p.eye.transform.forward).magnitude<.02f,"4-08 carrying aligns the physical pinhole to normal eye height");
                Check(grabbed&&Mathf.Abs(hole.Bounds.min.y-p.transform.position.y-.05f)<.025f,"4-08 the carried frame keeps its base above the real floor");
            }
            catch(Exception error){results.Add("ERROR "+error);}
            finally{ShiftSession.Instance.Restore(initial);p.inputLocked=false;Cursor.lockState=CursorLockMode.None;}
            File.WriteAllLines("ArtSource/GameplayReview/chapter4-play-checks.txt",results);return string.Join("\n",results);
        }
    }
}
#endif
