#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;
using Shift.Gameplay;
namespace Shift.Integration
{
    public static class ShiftContinuitySmoke
    {
        static ShiftPlayer player;static ShiftChapterMap map;static Vector3[] path;
        static int target,index,scenes;static ShiftPlayer originalPlayer;static Scene originalScene;static float scale;static bool mode,mirror;
        static double deadline;static string testName;
        public static void Walk(int section,float bodyScale,bool modeB)
        {
            if(!EditorApplication.isPlaying)throw new Exception("Requires Play Mode");
            player=ShiftPlayer.Instance;map=ShiftChapterMap.Instance;
            var route=UnityEngine.Object.FindObjectsByType<ShiftWalkRoute>(FindObjectsSortMode.None).First(r=>r.name==map.sections[section].levelId+"_到_"+map.sections[section+1].levelId);
            map.persistProgress=false;map.EnterSection(section,false);
            var last=route.points.Last();var gate=map.sections[section+1].GetComponentInChildren<ShiftSectionGate>();
            path=route.points.Concat(new[]{last-gate.transform.forward*.6f}).ToArray();
            player.ClearHeld();player.bodyScale=bodyScale;player.modeB=modeB;player.ApplyScale();
            player.Warp(path[0]+Vector3.up*.01f,Quaternion.identity,"R");
            player.inputLocked=true;ShiftSession.Reconcile(player,true);
            target=1;index=section;scale=bodyScale;mode=modeB;mirror=false;
            Begin("chapter"+map.chapter+"_"+map.sections[section].levelId+"_walk");
        }
        public static void ReturnFromMirror(int section)
        {
            player=ShiftPlayer.Instance;map=ShiftChapterMap.Instance;map.persistProgress=false;map.EnterSection(section,false);
            var route=UnityEngine.Object.FindObjectsByType<ShiftWalkRoute>(FindObjectsSortMode.None).First(r=>r.name==map.sections[section].levelId+"_M返回落脚台");
            path=route.points;
            player.ClearHeld();player.bodyScale=1;player.modeB=true;player.ApplyScale();
            player.Warp(route.points[0]+Vector3.up*.01f,Quaternion.LookRotation(path.Last()-path[0]),"M");player.inputLocked=false;Cursor.lockState=CursorLockMode.None;
            ShiftPortal.SyncPairs();ShiftSession.Reconcile(player,true);
            index=section;scale=1;mode=true;mirror=true;
            Begin("chapter"+map.chapter+"_"+map.sections[section].levelId+"_mirror_return");
        }
        static void Begin(string name)
        {
            testName=name;originalPlayer=player;originalScene=player.gameObject.scene;scenes=SceneManager.sceneCount;deadline=EditorApplication.timeSinceStartup+45;
            EditorApplication.update-=Tick;EditorApplication.update+=Tick;
            File.WriteAllText("ArtSource/ChapterAssembly/continuity-smoke-status.json","{\"state\":\"walking\",\"test\":\""+name+"\"}");
        }
        static void Tick()
        {
            if(!EditorApplication.isPlaying||!player){Finish(false,"Player or Play Mode ended");return;}
            if(EditorApplication.timeSinceStartup>deadline){Finish(false,"Walking deadline exceeded at "+player.transform.position);return;}
            if(mirror)
            {
                if(player.worldId=="R"){Finish(true,"Returned to R via the fixed mirror");return;}
                player.Move(Vector2.up,1f/60);
                // Editor-driven movement can occur between game frames; execute the normal crossing check explicitly.
                foreach(var portal in map.sections[index].GetComponentsInChildren<ShiftPortal>().Where(p=>p.enabled&&p.stableId.EndsWith(":Return")))portal.CheckCrossing();
                return;
            }
            if(target>=path.Length)
            {
                if(map.currentSection==index+1){Finish(true,"Walked across the physical section threshold");return;}
                return;
            }
            var delta=path[target]-player.transform.position;delta.y=0;
            if(delta.magnitude<.035f){target++;return;}
            player.transform.rotation=Quaternion.LookRotation(delta);player.Move(Vector2.up,Mathf.Min(.04f,.06f/(player.speed*player.bodyScale)));
        }
        static void Finish(bool success,string message)
        {
            EditorApplication.update-=Tick;
            bool preserved=player&&Mathf.Abs(player.bodyScale-scale)<.0001f&&player.modeB==mode&&player==originalPlayer;
            bool sameScene=player&&player.gameObject.scene==originalScene&&SceneManager.sceneCount==scenes&&!ShiftTransition.IsLoading;
            var result=new{test=testName,passed=success&&preserved&&sameScene,message=message,samePlayer=player&&player==originalPlayer,sameScene=sameScene,scenes=SceneManager.sceneCount,section=map?map.currentSection:-1,scale=player?player.bodyScale:0,modeB=player&&player.modeB,world=player?player.worldId:""};
            var json=Newtonsoft.Json.JsonConvert.SerializeObject(result,Newtonsoft.Json.Formatting.Indented);
            File.WriteAllText("ArtSource/ChapterAssembly/"+testName+".json",json);
            File.WriteAllText("ArtSource/ChapterAssembly/continuity-smoke-status.json",json);
            if(player)player.inputLocked=false;
            if(!result.passed)Debug.LogError(json);else Debug.Log("CONTINUITY_SMOKE_PASS "+testName);
        }
    }
}
#endif
