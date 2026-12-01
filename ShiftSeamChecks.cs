#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Shift.Gameplay;
namespace Shift.Integration
{
    [InitializeOnLoad]
    public static class ShiftSeamChecks
    {
        static int chapter,samples,routes,lastChapter=5;static bool busy;static readonly List<string> errors=new List<string>();static readonly List<string> rows=new List<string>();
        static ShiftSeamChecks(){EditorApplication.update+=Tick;}
        public static void StartAll(){if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play Mode");chapter=1;lastChapter=5;samples=routes=0;errors.Clear();rows.Clear();Directory.CreateDirectory("ArtSource/SeamRepair");Status("checking");}
        public static void StartChapter(int n){StartAll();chapter=n;lastChapter=n;}
        static void Status(string phase){File.WriteAllText("ArtSource/SeamRepair/seam-checks.json",Newtonsoft.Json.JsonConvert.SerializeObject(new{phase=phase,nextChapter=chapter,routes=routes,samples=samples,errorCount=errors.Count,errors=errors,chapters=rows},Newtonsoft.Json.Formatting.Indented));}
        static void Tick()
        {
            if(chapter==0||busy||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;busy=true;
            try
            {
                if(chapter>lastChapter){chapter=0;Status("complete");EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(1));return;}
                EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(chapter));Physics.SyncTransforms();int before=errors.Count,count=0;
                var player=UnityEngine.Object.FindAnyObjectByType<ShiftPlayer>();
                foreach(var route in UnityEngine.Object.FindObjectsByType<ShiftWalkRoute>())
                {
                    routes++;
                    for(int segment=1;segment<route.points.Length;segment++)
                    {
                        var a=route.points[segment-1];var b=route.points[segment];var direction=(b-a).normalized;var side=new Vector3(-direction.z,0,direction.x);int n=Mathf.CeilToInt(Vector3.Distance(a,b)/.12f);
                        for(int i=0;i<=n;i++)for(int lane=-1;lane<=1;lane++)
                        {
                            var expected=Vector3.Lerp(a,b,i/(float)Mathf.Max(1,n))+side*lane*.32f;samples++;count++;
                            if(!Floor(expected,out var foot)){Error(route,"floor gap",expected);continue;}
                            foreach(var c in Physics.OverlapCapsule(foot+Vector3.up*.26f,foot+Vector3.up*1.56f,.24f,~0,QueryTriggerInteraction.Ignore))
                            {
                                if(c.transform.IsChildOf(player.transform))continue;var portal=c.GetComponentInParent<ShiftPortal>();if(portal&&portal.stableId.EndsWith(":Return")&&portal.screen&&c.transform==portal.screen.transform)continue;
                                Error(route,"capsule blocked by "+c.name,foot);break;
                            }
                            if(!Physics.Raycast(foot+Vector3.up*1.85f,Vector3.up,1.2f,~0,QueryTriggerInteraction.Ignore))Error(route,"open ceiling",foot);
                            foreach(float sign in new[]{-1f,1f})
                                if(!Physics.Raycast(foot+Vector3.up*1.1f,side*sign,1.7f,~0,QueryTriggerInteraction.Ignore)&&!Floor(expected+side*sign*1.5f,out _))Error(route,"open side wall",expected);
                            var floorHits=Physics.RaycastAll(expected+Vector3.up*.12f,Vector3.down,.3f,~0,QueryTriggerInteraction.Ignore).Where(h=>h.normal.y>.99f&&Mathf.Abs(h.point.y-expected.y)<.04f).ToArray();
                            if(floorHits.Any(h=>h.collider.name=="连续地面")&&floorHits.Any(h=>h.collider.name!="连续地面"&&!h.collider.GetComponentInParent<ShiftMovable>()&&h.collider.GetComponent<Renderer>()&&h.collider.GetComponent<Renderer>().enabled))
                            {
                                // A shared edge is allowed; positive-area coincident floors are not.
                                var other=floorHits.First(h=>h.collider.name!="连续地面").collider.bounds;
                                if(expected.x>other.min.x+.012f&&expected.x<other.max.x-.012f&&expected.z>other.min.z+.012f&&expected.z<other.max.z-.012f)Error(route,"duplicate visible floor",expected);
                            }
                        }
                    }
                }
                rows.Add("Chapter "+chapter+": "+count+" samples, "+(errors.Count-before)+" errors");chapter++;Status("checking");
            }
            catch(Exception e){errors.Add(e.ToString());chapter=0;Status("failed");Debug.LogException(e);}
            finally{busy=false;}
        }
        static bool Floor(Vector3 expected,out Vector3 foot)
        {
            var hits=Physics.RaycastAll(expected+Vector3.up*.12f,Vector3.down,.3f,~0,QueryTriggerInteraction.Ignore).Where(h=>h.normal.y>.9f&&!h.collider.GetComponentInParent<ShiftPlayer>()).OrderBy(h=>Mathf.Abs(h.point.y-expected.y)).ToArray();
            foot=hits.Length>0?hits[0].point+Vector3.up*.015f:expected;return hits.Length>0;
        }
        static void Error(ShiftWalkRoute route,string message,Vector3 p){string line=chapter+" "+route.name+": "+message; if(!errors.Any(e=>e.StartsWith(line+" at ")))errors.Add(line+" at "+p.ToString("F3"));}
    }
}
#endif
