#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using Shift.Gameplay;
namespace Shift.Integration
{
    public static class ShiftLevel106PlayChecks
    {
        static ShiftPlayer p;static ShiftMovable cabin;static Transform frame;static Vector3[] path;static int next;static string phase,variant;static double deadline,lastWrite;static List<string> checks;
        public static string Begin()
        {
            p=ShiftPlayer.Instance;if(!p||!ShiftSession.Instance.ready)throw new Exception("Wait for Play Mode initialization");
            cabin=UnityEngine.Object.FindObjectsByType<ShiftMovable>().Single(m=>m.name=="MovingDisplayCabin");frame=cabin.transform.parent;
            var map=ShiftChapterMap.Instance;variant=map&&map.sections!=null&&map.sections.Length>0?"chapter":"source";if(map){map.persistProgress=false;if(variant=="chapter")map.EnterSection(5,false);}
            checks=new List<string>();cabin.transform.position=cabin.railStart;cabin.railPosition=0;p.ClearHeld();p.inputLocked=false;p.modeB=false;p.bodyScale=1;p.ApplyScale();Cursor.lockState=CursorLockMode.None;
            var inside=ShiftLevel106Repair.InteriorRoute(cabin)[0];p.Warp(inside,Quaternion.identity,"R");Check(p.HasGround(inside,1)&&p.CanOccupy(inside,1),"Start inside the real cabin on valid ground");
            var handle=cabin.GetComponentsInChildren<ShiftMechanismHandle>().Single(h=>h.target==cabin);
            Check(!handle.Interact(p)&&cabin.railPosition==0,"Normal body cannot move the full cabin");
            Check(p.TryMode(true)&&p.TryScale(.25f),"Shrink to quarter size inside the cabin");
            var hatch=ShiftLevel106Repair.HatchOutside(cabin);var local=frame.InverseTransformPoint(hatch);
            StartPath("escape",new[]{hatch,frame.TransformPoint(new Vector3(local.x,0,1.2f)),frame.TransformPoint(new Vector3(6.4f,0,1.2f))});
            deadline=EditorApplication.timeSinceStartup+100;lastWrite=0;EditorApplication.update-=Tick;EditorApplication.update+=Tick;Write(false,"walking");return string.Join("\n",checks)+"\nWalking out through the south service hatch...";
        }
        static void StartPath(string name,Vector3[] points){phase=name;path=points;next=0;}
        static void Aim(Vector3 target)
        {
            var d=target-p.eye.transform.position;p.transform.rotation=Quaternion.LookRotation(new Vector3(d.x,0,d.z));p.RestoreLook(Quaternion.Euler(-Mathf.Atan2(d.y,new Vector2(d.x,d.z).magnitude)*Mathf.Rad2Deg,0,0));
        }
        static void Check(bool ok,string text)
        {checks.Add((ok?"PASS ":"FAIL ")+text);if(!ok)throw new Exception(text+": "+p.message);}
        static void Tick()
        {
            try
            {
                if(!EditorApplication.isPlaying||!p)throw new Exception("Play Mode stopped");if(EditorApplication.timeSinceStartup>deadline)throw new Exception("Timed out at "+p.transform.position);
                if(next<path.Length)
                {
                    var d=path[next]-p.transform.position;d.y=0;
                    if(d.magnitude<.035f){next++;return;}
                    p.transform.rotation=Quaternion.LookRotation(d);p.RestoreLook(Quaternion.identity);p.Move(Vector2.up,Mathf.Min(1f/30,d.magnitude/(p.speed*p.bodyScale)));
                    if(EditorApplication.timeSinceStartup-lastWrite>2){lastWrite=EditorApplication.timeSinceStartup;Write(false,"walking");}return;
                }
                if(phase=="escape")
                {
                    Check(p.HasGround(p.transform.position,.25f),"Walk out of the real south hatch and reach the open hall");
                    Check(p.TryScale(4)&&p.TryMode(false),"Grow to four times size outside the cabin and return to A");
                    for(int i=0;i<4;i++)
                    {
                        var handle=cabin.GetComponentsInChildren<ShiftMechanismHandle>().Single(h=>h.target==cabin);Aim(handle.transform.position);Check(p.Interact(),"Operate the visible outer beam with E, increment "+(i+1));
                    }
                    Check(Vector3.Distance(cabin.transform.position,cabin.railEnd)<.01f&&Mathf.Abs(Vector3.Distance(cabin.railStart,cabin.railEnd)-3)<.01f,"Move the whole cabin exactly three metres");
                    Check(cabin.transform.localScale==Vector3.one&&cabin.sizeMultiplier==1,"The cabin keeps its original size");
                    Check(p.TryMode(true)&&p.TryScale(.25f),"Shrink back to quarter size after docking");
                    StartPath("return",new[]{ShiftLevel106Repair.HatchOutside(cabin)});Write(false,"walking");return;
                }
                if(phase=="return")
                {StartPath("interior",ShiftLevel106Repair.InteriorRoute(cabin));Write(false,"walking");return;}
                if(phase=="interior")
                {
                    Check(Mathf.Abs(p.transform.position.y-frame.position.y-2.4f)<.08f,"Walk all three real ramps and cross the north window onto the platform");
                    var x=frame.InverseTransformPoint(p.transform.position).x;StartPath("platform",new[]{frame.TransformPoint(new Vector3(x,2.4f,8.2f))});return;
                }
                if(phase=="platform")
                {
                    Check(p.TryScale(1)&&p.CanOccupy(p.transform.position,1),"Restore normal body size on the real exit platform");
                    StartPath("exit",new[]{frame.TransformPoint(new Vector3(12,2.4f,9.2f)),frame.TransformPoint(new Vector3(12,2.4f,10.8f))});return;
                }
                Check(p.HasGround(p.transform.position,1),"Walk through the exit doorway at normal scale");EditorApplication.update-=Tick;Write(true,"complete");
            }
            catch(Exception error){EditorApplication.update-=Tick;Write(false,error.Message);Debug.LogWarning("LEVEL106_REVIEW "+error.Message);}
        }
        static void Write(bool passed,string message)
        {
            Directory.CreateDirectory("ArtSource/Level106Repair");File.WriteAllText("ArtSource/Level106Repair/"+variant+"-play.json",Newtonsoft.Json.JsonConvert.SerializeObject(new{passed=passed,message=message,phase=phase,waypoint=next,checks=checks,feet=p?p.transform.position.ToString("F3"):"",scale=p?p.bodyScale:0,rail=cabin?cabin.railPosition:0},Newtonsoft.Json.Formatting.Indented));
        }
    }
}
#endif
