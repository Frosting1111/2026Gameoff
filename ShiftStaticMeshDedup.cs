#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Shift.Gameplay;
namespace Shift.Integration
{
    [InitializeOnLoad]
    public static class ShiftStaticMeshDedup
    {
        static Queue<string> pending;static bool busy;static int changed,total;static readonly List<string> report=new List<string>();
        static ShiftStaticMeshDedup(){EditorApplication.update+=Tick;}
        static bool Controlled(Renderer r)=>r.GetComponentInParent<ShiftMovable>()||r.GetComponentInParent<ShiftObserved>()||r.GetComponentInParent<ShiftSeam>()||r.GetComponentInParent<ShiftPortal>()||r.GetComponentInParent<ShiftMechanismHandle>()||r.GetComponentInParent<ShiftBridgeHandle>();
        static IEnumerable<IGrouping<string,MeshRenderer>> Groups(Scene scene)
        {
            return scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<MeshRenderer>()).Where(r=>r.enabled&&r.gameObject.activeInHierarchy&&!Controlled(r)&&r.GetComponent<MeshFilter>()&&r.GetComponent<MeshFilter>().sharedMesh)
                .GroupBy(r=>AssetDatabase.GetAssetPath(r.GetComponent<MeshFilter>().sharedMesh)+"/"+r.GetComponent<MeshFilter>().sharedMesh.name+"/"+r.transform.localToWorldMatrix.ToString("F5")+"/"+string.Join("|",r.sharedMaterials.Select(m=>m?AssetDatabase.GetAssetPath(m)+m.name:"null")));
        }
        public static int Apply(Scene scene)
        {
            int hidden=0;
            foreach(var group in Groups(scene).Where(g=>g.Count()>1))foreach(var extra in group.Skip(1))
            {
                // Retain the scene object, colliders and children; only the exactly identical static draw is redundant.
                extra.enabled=false;hidden++;report.Add(scene.path+"\t"+extra.transform.parent.name+"/"+extra.name);
            }
            if(hidden>0)EditorSceneManager.MarkSceneDirty(scene);return hidden;
        }
        public static void StartAll()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play Mode first");
            var paths=Directory.GetFiles("Assets/Shift/Maps","*.unity",SearchOption.AllDirectories).Select(p=>p.Replace('\\','/')).Concat(Enumerable.Range(1,5).Select(ShiftChapterAssembly.ChapterPath)).ToArray();
            pending=new Queue<string>(paths);changed=total=0;report.Clear();Directory.CreateDirectory("ArtSource/SeamRepair");Status("deduplicating");
        }
        static void Status(string phase){File.WriteAllText("ArtSource/SeamRepair/dedup-status.json",Newtonsoft.Json.JsonConvert.SerializeObject(new{phase=phase,scenes=total,remaining=pending==null?0:pending.Count,hiddenDuplicateDraws=changed},Newtonsoft.Json.Formatting.Indented));File.WriteAllLines("ArtSource/SeamRepair/dedup-details.tsv",report);}
        static void Tick()
        {
            if(pending==null||busy||EditorApplication.isCompiling||EditorApplication.isUpdating||EditorApplication.isPlayingOrWillChangePlaymode)return;busy=true;
            try
            {
                if(pending.Count==0){pending=null;Status("complete");AssetDatabase.SaveAssets();EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(1));return;}
                var scene=EditorSceneManager.OpenScene(pending.Dequeue());int n=Apply(scene);changed+=n;total++;if(n>0)EditorSceneManager.SaveScene(scene);Status("deduplicating");
            }
            catch(Exception e){pending=null;Status("failed");Debug.LogException(e);}
            finally{busy=false;}
        }
        public static string AuditChapters()
        {
            var rows=new List<string>();int count=0;
            for(int ch=1;ch<=5;ch++){var scene=EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(ch));int n=Groups(scene).Count(g=>g.Count()>1);count+=n;rows.Add("Chapter "+ch+": "+n);}
            rows.Insert(0,"Coincident visible static mesh groups: "+count);File.WriteAllLines("ArtSource/SeamRepair/duplicate-model-audit.txt",rows);EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(1));return string.Join("\n",rows);
        }
    }
}
#endif
