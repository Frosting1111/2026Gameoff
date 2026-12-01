#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEngine;
using Shift.Gameplay;
namespace Shift.Integration
{
    public static class ShiftLevel107PlayChecks
    {
        static ShiftPlayer p;static Vector3[] route;static int next;static double deadline;static List<string> checks;static float maxY;static string output;
        public static string Begin()
        {
            p=ShiftPlayer.Instance;var item=UnityEngine.Object.FindObjectsByType<ShiftMovable>(FindObjectsSortMode.None).First(m=>m.name=="ZCorridor");var align=item.GetComponent<ShiftCorridorPlacement>();
            if(!p||!ShiftSession.Instance.ready)throw new Exception("Wait for Play Mode initialization");
            output=ShiftChapterMap.Instance&&ShiftChapterMap.Instance.sections!=null&&ShiftChapterMap.Instance.sections.Length>0?"chapter":"source";
            if(ShiftChapterMap.Instance)ShiftChapterMap.Instance.persistProgress=false;
            var chapter=ShiftChapterMap.Instance;if(chapter&&chapter.sections!=null)chapter.EnterSection(6,false);
            checks=new List<string>();p.ClearHeld();p.inputLocked=false;p.modeB=false;p.bodyScale=1;p.ApplyScale();Cursor.lockState=CursorLockMode.None;
            var origin=align.referenceRoot.position;
            item.transform.localScale=Vector3.one;item.sizeMultiplier=1;item.transform.SetPositionAndRotation(origin+new Vector3(8,.03f,3),Quaternion.identity);Physics.SyncTransforms();
            p.Warp(origin+new Vector3(8,.01f,1.65f),Quaternion.identity,"R");
            bool grab=p.TryGrab(item);Check(grab,"Grab the real small corridor");
            Check(p.TryMode(true)&&p.TryScale(4),"Grow held corridor to four times size inside the enlarged hall");
            Check(p.TryMode(false),"Return to A while holding the full-sized corridor");
            float angle=Quaternion.Angle(Quaternion.identity,align.dockRotation);Check(p.RotateHeld(Vector3.right,-angle),"Tilt the real corridor without driving its lower end into the floor");
            Check(p.TryRelease(),"Place and align both ends with collision checks");
            Check(Vector3.Distance(item.transform.position,align.referenceRoot.TransformPoint(align.dockPosition))<.02f,"Released corridor is aligned with the real receiving sockets");
            Check(p.TryMode(true)&&p.TryScale(.25f),"Shrink the player to enter the genuine interior");
            var inner=align.walkingLine.Select(v=>item.transform.TransformPoint(v)).ToArray();
            route=new[]{origin+new Vector3(8,0,4),origin+new Vector3(8,.09f,4.8f)}.Concat(inner).Concat(new[]{origin+new Vector3(6,2.4f,11.4f),origin+new Vector3(8,2.4f,14),origin+new Vector3(8,2.4f,17.4f)}).ToArray();
            next=0;maxY=p.transform.position.y;deadline=EditorApplication.timeSinceStartup+55;EditorApplication.update-=Tick;EditorApplication.update+=Tick;
            return string.Join("\n",checks)+"\nWalking through the Z corridor...";
        }
        static void Check(bool value,string label){checks.Add((value?"PASS ":"FAIL ")+label);if(!value){Write(false,label);throw new Exception(label+": "+p.message);}}
        static void Tick()
        {
            if(!EditorApplication.isPlaying||!p){Finish(false,"Play Mode stopped");return;}
            if(EditorApplication.timeSinceStartup>deadline){Finish(false,"Walking timed out at "+p.transform.position);return;}
            if(next==route.Length){Finish(true,"Walked from the real lower floor through the Z turns to the upper exit");return;}
            var delta=route[next]-p.transform.position;delta.y=0;
            if(delta.magnitude<.035f){next++;return;}
            p.transform.rotation=Quaternion.LookRotation(delta);p.RestoreLook(Quaternion.identity);p.Move(Vector2.up,1f/60);maxY=Mathf.Max(maxY,p.transform.position.y);
        }
        static void Finish(bool passed,string message)
        {
            EditorApplication.update-=Tick;
            if(passed){passed=p.TryScale(1)&&p.HasGround(p.transform.position,1);checks.Add((passed?"PASS ":"FAIL ")+"Restore normal body size on the 2.4 m platform");}
            Write(passed,message);
        }
        static void Write(bool passed,string message)
        {
            Directory.CreateDirectory("ArtSource/SeamRepair");File.WriteAllText("ArtSource/SeamRepair/1-07-"+output+"-play.json",Newtonsoft.Json.JsonConvert.SerializeObject(new{passed=passed,message=message,checks=checks,waypoint=next,maxHeight=maxY,feet=p?p.transform.position.ToString("F3"):""},Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
