#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using Shift.Gameplay;

namespace Shift.Integration
{
    // Plans with extra lateral clearance, then replays through the real motor and handles.
    // No teleport, resize or jump is permitted between the entry and the exit.
    public static class ShiftChapter2RouteChecks
    {
        const float Cell=.2f;
        static ShiftPlayer player;
        static ShiftChapterSection section;
        static ShiftSeam[] seams;
        static Vector3 origin;
        static int width,depth,count,plane;
        static Vector3[][] feet;
        static bool[][] valid;
        static int[] previous;
        static readonly List<string> report=new List<string>();
        static readonly List<string> trace=new List<string>();
        static float clearance;
        static Vector3 Point(int node)=>feet[node/count][node%count];
        static int Node(Vector3 p,bool mode)
        {
            int i=Mathf.Clamp(Mathf.RoundToInt((p.z-origin.z)/Cell),0,depth-1)*width+Mathf.Clamp(Mathf.RoundToInt((p.x-origin.x)/Cell),0,width-1);
            if(valid[mode?1:0][i+plane]&&(!valid[mode?1:0][i]||Mathf.Abs(feet[mode?1:0][i+plane].y-p.y)<Mathf.Abs(feet[mode?1:0][i].y-p.y)))i+=plane;
            return i+(mode?count:0);
        }
        static void SetMode(bool mode)
        {
            foreach(var seam in seams)seam.SetOpen(seams.Any(other=>seam.CanJoin(other,mode)));
            Physics.SyncTransforms();
        }
        static void Grid()
        {
            var colliders=section.GetComponentsInChildren<Collider>().Where(c=>c.enabled&&!c.isTrigger).ToArray();
            var bounds=new Bounds(section.entry.position,Vector3.zero);foreach(var c in colliders)bounds.Encapsulate(c.bounds);
            origin=new Vector3(section.entry.position.x+Mathf.Floor((bounds.min.x-section.entry.position.x)/Cell)*Cell,section.entry.position.y,section.entry.position.z+Mathf.Floor((bounds.min.z-section.entry.position.z)/Cell)*Cell);
            width=Mathf.CeilToInt((bounds.max.x-origin.x)/Cell)+1;depth=Mathf.CeilToInt((bounds.max.z-origin.z)/Cell)+1;plane=width*depth;count=plane*2;
            feet=new[]{new Vector3[count],new Vector3[count]};valid=new[]{new bool[count],new bool[count]};
            for(int mode=0;mode<2;mode++)
            {
                SetMode(mode==1);
                for(int i=0;i<count;i++)
                {
                    var p=origin+new Vector3(i%plane%width*Cell,0,i%plane/width*Cell);
                    var ground=Physics.RaycastAll(p+Vector3.up*(i<plane?.32f:-1.7f),Vector3.down,(i<plane?4f:2.2f),~0,QueryTriggerInteraction.Ignore).Where(h=>!h.transform.IsChildOf(player.transform)&&h.normal.y>.9f).OrderBy(h=>h.distance).ToArray();
                    if(ground.Length==0)continue;
                    p.y=ground[0].point.y+.015f;feet[mode][i]=p;
                    valid[mode][i]=!Physics.OverlapCapsule(p+Vector3.up*(clearance+.31f),p+Vector3.up*(1.8f-clearance),clearance,~0,QueryTriggerInteraction.Ignore).Any(c=>!c.transform.IsChildOf(player.transform));
                }
            }
            SetMode(player.modeB);
        }
        static List<int> Flood()
        {
            previous=Enumerable.Repeat(-2,count*2).ToArray();var queue=new Queue<int>();var all=new List<int>();
            int start=Node(player.transform.position,player.modeB);previous[start]=-1;queue.Enqueue(start);
            while(queue.Count>0)
            {
                int n=queue.Dequeue(),i=n%count,m=n/count;all.Add(n);
                foreach(int step in new[]{-1,1,-width,width,plane,count})
                {
                    int next=step==count?(1-m)*count+i:step==plane?m*count+(i<plane?i+plane:i-plane):n+step;
                    if(next<0||next>=count*2||previous[next]!=-2)continue;
                    if(step!=count&&(next/count!=m||(step!=plane&&next%count/plane!=i/plane)||(Mathf.Abs(step)==1&&next%plane/width!=i%plane/width)))continue;
                    if(!valid[next/count][next%count])continue;
                    if(step==count&&(!valid[m][i]||Mathf.Abs(Point(n).y-Point(next).y)>.04f))continue;
                    if(step!=count&&Mathf.Abs(Point(n).y-Point(next).y)>.2f)continue;
                    previous[next]=n;queue.Enqueue(next);
                }
            }
            return all;
        }
        static bool Walk(int destination)
        {
            var path=new List<int>();for(int n=destination;n>=0;n=previous[n])path.Add(n);path.Reverse();
            foreach(int n in path)
            {
                bool mode=n/count==1;
                if(player.modeB!=mode&&!player.TryMode(mode)){report.Add("FAIL mode switch at "+player.transform.position);return false;}
                var target=Point(n);bool reached=false;
                for(int frame=0;frame<100;frame++)
                {
                    var delta=target-player.transform.position;delta.y=0;
                    if(delta.magnitude<.025f&&Mathf.Abs(target.y-player.transform.position.y)<.2f){reached=true;break;}
                    if(delta.magnitude<.001f)break;
                    player.transform.rotation=Quaternion.LookRotation(delta);
                    player.Move(Vector2.up,Mathf.Min(1f/30,delta.magnitude/player.speed));
                }
                if(!reached){report.Add("FAIL "+section.levelId+" motor blocked at "+player.transform.position.ToString("F3")+" target "+target.ToString("F3"));return false;}
                trace.Add(section.levelId+"\t"+(mode?"B":"A")+"\t"+player.transform.position.ToString("F3"));
            }
            return true;
        }
        static bool Ride(ShiftMovable cabin,List<int> reachable)
        {
            var handles=cabin.GetComponentsInChildren<ShiftMechanismHandle>();var b=cabin.Bounds;
            var candidates=reachable.Where(n=>n<count&&Point(n).x>b.min.x+.5f&&Point(n).x<b.max.x-.5f&&Point(n).z>b.min.z+.5f&&Point(n).z<b.max.z-.5f).OrderBy(n=>(Point(n)-cabin.transform.position).sqrMagnitude).ToArray();
            int target=-1;
            foreach(int n in candidates)
            {
                var p=Point(n);var eye=p+Vector3.up*1.65f;
                if(!Physics.RaycastAll(p+Vector3.up*.08f,Vector3.down,.2f).Any(h=>h.transform.IsChildOf(cabin.transform)))continue;
                if(handles.Any(h=>Vector3.Distance(eye,h.transform.position)<2.8f&&!Physics.Linecast(eye,h.transform.position,out var hit,~0,QueryTriggerInteraction.Ignore))) {target=n;break;}
                // A ray ending inside the grip is visible as well.
                if(handles.Any(h=>Vector3.Distance(eye,h.transform.position)<2.8f&&Physics.Linecast(eye,h.transform.position,out var hit,~0,QueryTriggerInteraction.Ignore)&&hit.transform.IsChildOf(h.transform))) {target=n;break;}
            }
            if(target<0)return false;
            if(!Walk(target))return false;
            for(int i=0;i<4;i++)
            {
                var handle=handles.FirstOrDefault(h=>h.CanInteract(player));
                if(!handle||!handle.Interact(player)){report.Add("FAIL "+section.levelId+" occupied cabin cannot travel: "+cabin.name+" step="+i+" "+player.message);return false;}
                trace.Add(section.levelId+"\tRIDE "+cabin.name+"\t"+player.transform.position.ToString("F3"));
            }
            report.Add("PASS "+section.levelId+" occupied "+cabin.name+" 4 reachable handle operations");return true;
        }
        public static string Run(float radius=.35f,string only=null)
        {
            if(!EditorApplication.isPlaying||!ShiftSession.Instance||!ShiftSession.Instance.ready)throw new Exception("A ready Play Mode session is required");
            player=UnityEngine.Object.FindFirstObjectByType<ShiftPlayer>();var map=UnityEngine.Object.FindFirstObjectByType<ShiftChapterMap>();var session=UnityEngine.Object.FindFirstObjectByType<ShiftSession>();
            if(!map||map.chapter!=2)throw new Exception("Open chapter 2");
            ShiftPlayer.Instance=player;ShiftChapterMap.Instance=map;ShiftSession.Instance=session;map.persistProgress=false;session.ready=true;clearance=radius;
            report.Clear();trace.Clear();var initial=session.Capture();
            try
            {
                foreach(var s in map.sections.Where(s=>!s.restArea&&(only==null||s.levelId==only)))
                {
                    session.Restore(initial);section=s;map.EnterSection(s.index,false);player.ClearHeld();player.bodyScale=1;player.modeB=false;player.inputLocked=false;player.ApplyScale();
                    player.Warp((s.index==0?session.spawn.position:s.entry.position)+Vector3.up*.015f,Quaternion.identity,"R");seams=s.GetComponentsInChildren<ShiftSeam>();ShiftSession.Reconcile(player,true);
                    var cabins=s.GetComponentsInChildren<ShiftMovable>().Where(m=>m.motion==Shift.Gameplay.Motion.Rail).ToArray();bool done=false;
                    for(int stage=0;stage<=cabins.Length;stage++)
                    {
                        Grid();var reachable=Flood();int exit=reachable.Where(n=>Vector3.Distance(Point(n),s.exit.position)<.3f).DefaultIfEmpty(-1).First();
                        if(exit>=0&&cabins.All(m=>m.railPosition>.99f)){done=Walk(exit)&&(s.GetComponent<ShiftLevelLogic>().completed||s.GetComponent<ShiftLevelLogic>().TryComplete(player));break;}
                        var cabin=cabins.FirstOrDefault(m=>m.railPosition<.99f&&Ride(m,reachable));
                        if(!cabin){report.Add("FAIL "+s.levelId+" no reachable exit or operable cabin; reachable="+reachable.Count+" feet="+player.transform.position.ToString("F3"));
                            var reached=new HashSet<int>(reachable);File.WriteAllLines("ArtSource/PlayabilityReview20261130/"+s.levelId+"-grid.tsv",Enumerable.Range(0,count*2).Where(n=>valid[n/count][n%count]).Select(n=>Point(n).x+"\t"+Point(n).y+"\t"+Point(n).z+"\t"+(n/count)+"\t"+reached.Contains(n)));
                            break;}
                    }
                    report.Add((done?"PASS ":"FAIL ")+s.levelId+" entry-to-exit walking, radius="+clearance+", no resize/jump/teleport");
                }
            }
            finally
            {
                session.Restore(initial);Directory.CreateDirectory("ArtSource/PlayabilityReview20261130");
                File.WriteAllLines("ArtSource/PlayabilityReview20261130/chapter2-routes-"+radius.ToString("F2")+".txt",report);
                File.WriteAllLines("ArtSource/PlayabilityReview20261130/chapter2-trace.tsv",trace);
            }
            return string.Join("\n",report);
        }
    }
}
#endif
