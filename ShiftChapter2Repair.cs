#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
namespace Shift.Integration
{
    public static class ShiftChapter2Repair
    {
        static void Pair(Gameplay.ShiftChapterSection section,string key,string cabinName,bool mobileA,string mobileRoom,string fixedRoom)
        {
            var cabin=section.GetComponentsInChildren<Gameplay.ShiftMovable>().Single(m=>m.name==cabinName);
            var pair=section.GetComponentsInChildren<Gameplay.ShiftSeam>().Where(s=>s.stableId.Contains(key)).ToArray();
            var a=pair.Single(s=>s.stableId.EndsWith("_A"));var b=pair.Single(s=>s.stableId.EndsWith("_B"));
            var marker=section.GetComponentsInChildren<Transform>().First(t=>t.name=="MEMBRANE_RESERVED_"+key);
            var n=marker.localScale.x<marker.localScale.z?Vector3.right:Vector3.forward;
            var moving=mobileA?a:b;var stationary=mobileA?b:a;
            var stop=Vector3.Distance(marker.position,cabin.railStart)<Vector3.Distance(marker.position,cabin.railEnd)?cabin.railStart:cabin.railEnd;
            var center=marker.position+Vector3.up*1.2f;
            var runtime=cabin.transform.parent;
            stationary.transform.parent.SetParent(runtime,true);
            stationary.transform.position=center+n*(mobileA?.015f:-.015f);
            moving.transform.parent.SetParent(cabin.transform,true);
            moving.transform.position=center+n*(mobileA?-.015f:.015f)+cabin.transform.position-stop;
            moving.roomId=section.levelId+":R:"+mobileRoom;stationary.roomId=section.levelId+":R:"+fixedRoom;
            // Preserve the room's actual hue/gray identity when the moving side is A.
            string hue=cabinName.Split('_')[1].Substring(0,1);int gray=int.Parse(cabinName.Split('_')[1].Substring(1));
            moving.hueGroup=hue;moving.grayGroup=gray;
            if(section.levelId=="2-07"){stationary.hueGroup="U";stationary.grayGroup=80;}
            if(section.levelId=="2-09"&&fixedRoom=="W"){stationary.hueGroup="U";stationary.grayGroup=60;}
            if(section.levelId=="2-09"&&fixedRoom=="E"){stationary.hueGroup="R";stationary.grayGroup=80;}
        }
        public static void ApplySection(Gameplay.ShiftChapterSection section)
        {
            if(section.levelId=="2-06")ServiceUnderpass(section);
            if(section.levelId=="2-07")
            {
                Pair(section,"D_N_NorthStop_B_only","D_O80",true,"D","N");
                ServiceUnderpass(section);
            }
            if(section.levelId=="2-09")
            {
                Pair(section,"L_W_NorthStop_B_only","L_R60",true,"L","W");
                Pair(section,"R_E_EastStop_B_only","R_U80",true,"R","E");
                var cabin=section.GetComponentsInChildren<Gameplay.ShiftMovable>().Single(m=>m.name=="L_R60");
                var first=cabin.GetComponentsInChildren<Gameplay.ShiftSeam>().Single(s=>s.stableId.Contains("S_L_"));
                var duplicate=cabin.GetComponentsInChildren<Gameplay.ShiftSeam>().Single(s=>s.stableId.Contains("L_W_"));
                // Both stops expose the same west wall. One wall must match either neighbour.
                duplicate.transform.position=first.transform.position;duplicate.transform.localScale=first.transform.localScale;
                duplicate.transform.rotation=first.transform.rotation;
                var fixedWest=section.GetComponentsInChildren<Gameplay.ShiftSeam>().Single(s=>s.stableId.Contains("L_W_")&&!s.GetComponentInParent<Gameplay.ShiftMovable>());
                fixedWest.transform.position=new Vector3(fixedWest.transform.position.x,fixedWest.transform.position.y,first.transform.position.z+3);
                fixedWest.transform.localScale=first.transform.localScale;
                fixedWest.transform.rotation=first.transform.rotation*Quaternion.Euler(0,180,0);
            }
            Physics.SyncTransforms();
        }
        static void ServiceUnderpass(Gameplay.ShiftChapterSection section)
        {
            var previous=section.transform.Find("_ServiceUnderpass");if(previous&&previous.Find("Entry_OverpassDeck")){FinishMaterials(previous);return;}if(previous)UnityEngine.Object.DestroyImmediate(previous.gameObject);
            bool six=section.levelId=="2-06";
            var cabin=section.GetComponentsInChildren<Gameplay.ShiftMovable>().Single(m=>m.name==(six?"C_R60":"D_O80"));
            var offset=cabin.railStart-(six?new Vector3(1.5f,0,3):new Vector3(5.7f,0,2.5f));
            var floors=section.GetComponentsInChildren<Collider>().Where(c=>(six?new[]{"WestVacancyAccess_Floor","SouthReturn_Floor","EastService_Floor"}:new[]{"WestService_Floor","SouthService_Floor","EastService_Floor"}).Contains(c.name)).ToArray();
            var material=floors[0].GetComponent<Renderer>().sharedMaterial;
            foreach(var c in floors){c.enabled=false;c.GetComponent<Renderer>().enabled=false;}
            var root=new GameObject("_ServiceUnderpass").transform;root.SetParent(section.transform,false);
            Action<string,Vector3,Vector3,Quaternion> box=(name,p,size,q)=>
            {
                var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(root,false);g.transform.SetPositionAndRotation(offset+p,q);g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=material;
            };
            // A 3 m underpass keeps the W service route separate from the chapter entrance.
            // The two ramps are below 24 degrees, with 1.4 m width and 2.6 m headroom.
            Action<Vector3,Vector3> corridor=(a,b)=>
            {
                var delta=b-a;var q=Quaternion.LookRotation(delta);var mid=(a+b)*.5f;float length=delta.magnitude;
                box("Service_Floor",mid-q*Vector3.up*.1f,new Vector3(1.4f,.2f,length+.04f),q);
                box("Service_Ceiling",mid+Vector3.up*2.7f,new Vector3(1.4f,.2f,length+.04f),q);
                if(length>1.5f&&(Mathf.Abs(delta.y)>.01f||a.y<0))foreach(float side in new[]{-1f,1f})box("Service_SideWall",mid+q*Vector3.right*side*.8f+Vector3.up*1.3f,new Vector3(.2f,2.8f,length-1.4f),q);
            };
            float wx=six?-.9f:-5.1f,ex=six?10.1f:8.1f;
            var westTop=new Vector3(wx,0,1.5f);var westBottom=new Vector3(wx,-3,-6);
            var eastBottom=new Vector3(ex,-3,-6);var eastTop=new Vector3(ex,0,2.1f);
            corridor(new Vector3(wx,0,six?6:4),westTop);corridor(westTop,westBottom);corridor(westBottom,eastBottom);corridor(eastBottom,eastTop);corridor(eastTop,new Vector3(ex,0,six?6:12.4f));
            box("Entry_OverpassDeck",new Vector3(six?1.5f:2,-.1f,-5.3f),new Vector3(1.4f,.2f,1.4f),Quaternion.identity);
            foreach(var p in new[]{westBottom,eastBottom})
            {
                box("Service_TurnFloor",p-Vector3.up*.1f,new Vector3(1.4f,.2f,1.4f),Quaternion.identity);
                box("Service_TurnCeiling",p+Vector3.up*2.7f,new Vector3(1.4f,.2f,1.4f),Quaternion.identity);
                box("Service_TurnGuard",p+new Vector3(0,1.3f,-.8f),new Vector3(1.8f,2.8f,.2f),Quaternion.identity);
                box("Service_TurnGuard",p+new Vector3(p.x<0?-.8f:.8f,1.3f,0),new Vector3(.2f,2.8f,1.8f),Quaternion.identity);
            }
            FinishMaterials(root);
        }
        static void FinishMaterials(Transform root)
        {
            var wall=AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Cream_Plaster.mat");
            var ceiling=AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Ceiling_Ivory.mat");
            foreach(var r in root.GetComponentsInChildren<Renderer>())
                if(r.name.Contains("Ceiling"))r.sharedMaterial=ceiling;else if(r.name.Contains("Wall")||r.name.Contains("Guard"))r.sharedMaterial=wall;
        }
        public static string ApplyAll()
        {
            if(EditorApplication.isPlaying)throw new Exception("Stop Play Mode");int changed=0;
            var paths=Directory.GetFiles("Assets/Shift/Maps","2-*.unity",SearchOption.AllDirectories)
                .Where(path=>new[]{"2-06","2-07","2-09"}.Any(id=>Path.GetFileName(path).StartsWith(id)))
                .Concat(new[]{ShiftChapterAssembly.ChapterPath(2)});
            foreach(var path in paths)
            {
                var scene=EditorSceneManager.OpenScene(path);var sections=UnityEngine.Object.FindObjectsByType<Gameplay.ShiftChapterSection>(FindObjectsSortMode.None);
                // Standalone source scenes use a temporary section wrapper for the same repair.
                if(sections.Length==0)
                {
                    var root=new GameObject("Chapter2RepairScope");var section=root.AddComponent<Gameplay.ShiftChapterSection>();section.levelId=Path.GetFileName(path).Substring(0,4);
                    foreach(var g in scene.GetRootGameObjects().Where(g=>g!=root).ToArray())g.transform.SetParent(root.transform,true);
                    if(section.levelId=="2-06"||section.levelId=="2-07"||section.levelId=="2-09")ApplySection(section);
                    foreach(Transform t in root.transform.Cast<Transform>().ToArray())t.SetParent(null,true);UnityEngine.Object.DestroyImmediate(root);
                }
                else foreach(var s in sections.Where(s=>s.levelId=="2-06"||s.levelId=="2-07"||s.levelId=="2-09"))ApplySection(s);
                string backup="Backups/20261130_Playability/"+path;Directory.CreateDirectory(Path.GetDirectoryName(backup));if(!File.Exists(backup))File.Copy(path,backup);
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);changed++;
            }
            return "Repaired "+changed+" source/chapter scenes";
        }
    }
}
#endif
