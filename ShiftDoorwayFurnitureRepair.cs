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
namespace Shift.Integration
{
    public static class ShiftDoorwayFurnitureRepair
    {
        public struct Door
        {
            public Vector3 center,axis;
            public float halfLength;
            public string name;
        }
        static readonly string[] FurnitureIds={"P26","P27","P28","P29","P30"};
        public static Door[] Doors(Transform[] roots)
        {
            var transforms=roots.SelectMany(r=>r.GetComponentsInChildren<Transform>(true)).ToArray();
            var colliders=roots.SelectMany(r=>r.GetComponentsInChildren<Collider>(true)).ToArray();var doors=new List<Door>();
            foreach(var floor in colliders)
            {
                var name=floor.name.ToLowerInvariant();if(!floor.enabled||!floor.gameObject.activeInHierarchy||floor.isTrigger||floor.GetComponentInParent<TripoModelInfo>()||floor.GetComponentInParent<ShiftMovable>())continue;
                if(!(name.Contains("entry")||name.Contains("exit")||name.Contains("threshold")||name.Contains("nextchapter")))continue;
                if(name.Contains("ceiling")||name.Contains("roof")||!(name.Contains("floor")||name.Contains("threshold")||name=="exitcorridor"))continue;
                var b=floor.bounds;if(b.size.y>.45f||Mathf.Min(b.size.x,b.size.z)>2.7f||Mathf.Max(b.size.x,b.size.z)>5.5f)continue;
                bool entry=name.Contains("entry");var marker=transforms.Where(t=>t.name.ToLowerInvariant().Contains(entry?"entry":"exit")&&(t.name.ToLowerInvariant().Contains("boundary")||t.name.ToLowerInvariant().Contains("endcap"))).OrderBy(t=>Vector3.Distance(t.position,b.center)).FirstOrDefault();
                var axis=Vector3.zero;if(marker&&Vector3.Distance(marker.position,b.center)<4){axis=marker.position-b.center;axis.y=0;}
                if(axis.magnitude<.1f)axis=b.size.x>b.size.z?Vector3.forward:Vector3.right;
                axis=Mathf.Abs(axis.x)>Mathf.Abs(axis.z)?Vector3.right*Mathf.Sign(axis.x):Vector3.forward*Mathf.Sign(axis.z);
                float half=Mathf.Abs(axis.x)*b.extents.x+Mathf.Abs(axis.z)*b.extents.z;
                doors.Add(new Door{center=new Vector3(b.center.x,b.max.y,b.center.z),axis=axis,halfLength=half,name=floor.name});
            }
            return doors.ToArray();
        }
        static Bounds BoundsOf(TripoModelInfo info)
        {
            var colliders=info.GetComponentsInChildren<Collider>(true).Where(c=>c.enabled&&!c.isTrigger&&c.gameObject.activeInHierarchy).ToArray();
            if(colliders.Length==0)return new Bounds(info.transform.position,Vector3.zero);
            var b=colliders[0].bounds;foreach(var c in colliders.Skip(1))b.Encapsulate(c.bounds);return b;
        }
        public static bool Blocks(Door door,Bounds b)
        {
            if(b.size.sqrMagnitude<.001f||b.max.y<door.center.y+.08f||b.min.y>door.center.y+1.8f)return false;
            var side=Vector3.Cross(Vector3.up,door.axis);var delta=b.center-door.center;
            float along=Mathf.Abs(door.axis.x)*b.extents.x+Mathf.Abs(door.axis.z)*b.extents.z;
            float width=Mathf.Abs(side.x)*b.extents.x+Mathf.Abs(side.z)*b.extents.z;
            return Mathf.Abs(Vector3.Dot(delta,door.axis))<door.halfLength+1.5f+along&&Mathf.Abs(Vector3.Dot(delta,side))<.32f+width;
        }
        public static int Clear(Scene scene,List<string> report=null)=>Clear(scene.GetRootGameObjects().Select(g=>g.transform).ToArray(),report);
        public static int Clear(Transform root)=>Clear(new[]{root},null);
        public static int RestoreDoorHeadroom(Scene scene)
        {
            var roots=scene.GetRootGameObjects().Select(g=>g.transform).ToArray();Physics.SyncTransforms();var doors=Doors(roots);int count=0;
            foreach(var c in roots.SelectMany(r=>r.GetComponentsInChildren<BoxCollider>(true)))
            {
                if(!c.enabled||!c.gameObject.activeInHierarchy||c.isTrigger||c.GetComponentInParent<TripoModelInfo>()||c.GetComponentInParent<ShiftMovable>()||c.GetComponentInParent<ShiftPortal>()||c.GetComponentInParent<ShiftObserved>())continue;
                var b=c.bounds;float lift=0;
                foreach(var door in doors)
                {
                    if(b.min.y<door.center.y+1.8f||b.min.y>=door.center.y+2.195f)continue;
                    var delta=b.center-door.center;var side=Vector3.Cross(Vector3.up,door.axis);
                    float along=Mathf.Abs(door.axis.x)*b.extents.x+Mathf.Abs(door.axis.z)*b.extents.z,width=Mathf.Abs(side.x)*b.extents.x+Mathf.Abs(side.z)*b.extents.z;
                    if(Mathf.Abs(Vector3.Dot(delta,door.axis))<door.halfLength+1.5f+along&&Mathf.Abs(Vector3.Dot(delta,side))<.32f+width)lift=Mathf.Max(lift,door.center.y+2.2f-b.min.y);
                }
                if(lift<=0)continue;
                if(b.size.y<.5f)c.transform.position+=Vector3.up*lift;
                else{var scale=c.transform.localScale;scale.y*=(b.size.y-lift)/b.size.y;c.transform.localScale=scale;Physics.SyncTransforms();c.transform.position+=Vector3.up*(b.max.y-c.bounds.max.y);}
                Physics.SyncTransforms();count++;
            }
            return count;
        }
        static int Clear(Transform[] roots,List<string> report)
        {
            Physics.SyncTransforms();var doors=Doors(roots);var props=roots.SelectMany(r=>r.GetComponentsInChildren<TripoModelInfo>(true)).Where(i=>FurnitureIds.Contains(i.propId)&&!i.GetComponentInParent<ShiftMovable>()&&!i.GetComponentInChildren<ShiftObserved>(true)).ToArray();int count=0;
            foreach(var prop in props)
            {
                var bounds=BoundsOf(prop);var matches=doors.Where(d=>Blocks(d,bounds)).OrderBy(d=>Vector3.Distance(d.center,bounds.center)).ToArray();if(matches.Length==0)continue;
                var door=matches[0];var radios=roots.SelectMany(r=>r.GetComponentsInChildren<ShiftRadio>(true)).Where(r=>new Vector2(r.transform.position.x-bounds.center.x,r.transform.position.z-bounds.center.z).magnitude<.65f&&Mathf.Abs(r.transform.position.y-bounds.min.y)<1.2f).ToArray();
                report?.Add("REMOVED DOOR OBSTRUCTION "+prop.gameObject.scene.path+" | "+prop.propId+" "+prop.name+" | "+bounds.center.ToString("F3")+" | "+door.name);
                UnityEngine.Object.DestroyImmediate(prop.gameObject);Physics.SyncTransforms();count++;
                foreach(var radio in radios)SeatRadioOutsideDoor(radio,door,report);
            }
            return count;
        }
        static void SeatRadioOutsideDoor(ShiftRadio radio,Door door,List<string> report)
        {
            var shapes=radio.GetComponentsInChildren<Collider>().Where(c=>c.enabled&&!c.isTrigger).ToArray();if(shapes.Length==0)return;
            var old=radio.transform.position;var bounds=shapes[0].bounds;foreach(var c in shapes.Skip(1))bounds.Encapsulate(c.bounds);var side=Vector3.Cross(Vector3.up,door.axis);
            foreach(float inward in new[]{1.2f,1.8f,2.4f})foreach(float sign in new[]{-1f,1f})
            {
                var point=old-door.axis*inward+side*(.8f*sign);point.y=door.center.y+1;
                var hits=Physics.RaycastAll(point,Vector3.down,1.5f,~0,QueryTriggerInteraction.Ignore).Where(h=>h.normal.y>.9f&&!h.transform.IsChildOf(radio.transform)&&!h.collider.GetComponentInParent<ShiftPlayer>()).OrderBy(h=>h.distance).ToArray();if(hits.Length==0)continue;
                point.y=hits[0].point.y+.01f+old.y-bounds.min.y;radio.transform.position=point;Physics.SyncTransforms();bool clear=true;
                foreach(var c in shapes)foreach(var other in Physics.OverlapBox(c.bounds.center,c.bounds.extents,Quaternion.identity,~0,QueryTriggerInteraction.Ignore))
                {
                    if(other.transform.IsChildOf(radio.transform)||other.GetComponentInParent<ShiftPlayer>())continue;
                    if(Physics.ComputePenetration(c,c.transform.position,c.transform.rotation,other,other.transform.position,other.transform.rotation,out _,out float depth)&&depth>.008f)clear=false;
                }
                if(clear){report?.Add("RADIO PRESERVED beside doorway on floor | "+point.ToString("F3"));return;}radio.transform.position=old;Physics.SyncTransforms();
            }
            // Keep its working controls and make the former table-sized obstruction a low floor radio.
            radio.transform.position=old+Vector3.up*(door.center.y+.01f-bounds.min.y);Physics.SyncTransforms();
            report?.Add("RADIO PRESERVED on floor | "+radio.transform.position.ToString("F3"));
        }
        [MenuItem("Shift/验证与修复/只清理门洞内挡路家具")]
        public static string ApplyAll()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play Mode first");EditorSceneManager.SaveOpenScenes();var original=SceneManager.GetActiveScene().path;
            var paths=Directory.GetFiles("Assets/Shift/Maps","*.unity",SearchOption.AllDirectories).Concat(Directory.GetFiles("Assets/Shift/ChapterMaps","*.unity",SearchOption.AllDirectories)).Select(p=>p.Replace('\\','/')).ToArray();
            var backup="Backups/DoorwayOnly_"+DateTime.Now.ToString("yyyyMMdd_HHmmss");Directory.CreateDirectory(backup);var report=new List<string>();int removed=0,changed=0;
            foreach(var path in paths)
            {
                var scene=EditorSceneManager.OpenScene(path);var rows=new List<string>();int count=Clear(scene,rows);if(count==0)continue;
                File.Copy(path,Path.Combine(backup,Path.GetFileName(path)));removed+=count;changed++;report.AddRange(rows);EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            }
            report.Insert(0,"Doorway-only cleanup: "+removed+" blocking furniture objects in "+changed+" scenes. Other furnishings retained. Backup: "+backup);
            Directory.CreateDirectory("ArtSource/DoorwayCorrection");File.WriteAllLines("ArtSource/DoorwayCorrection/doorway-only-removal.txt",report);if(!string.IsNullOrEmpty(original))EditorSceneManager.OpenScene(original);return report[0];
        }
    }
}
#endif
