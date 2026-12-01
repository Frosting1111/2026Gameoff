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
using Motion=Shift.Gameplay.Motion;
namespace Shift.Integration
{
    public static class ShiftLevel106Repair
    {
        const string PrefabPath="Assets/Shift/Runtime/Prefabs/Level106_AlignedCabin.prefab";
        const string MeshFolder="Assets/Shift/Runtime/Level106Meshes";
        const string ModelName="P19_1-06_南检修口_北出口";
        static Bounds BoundsOf(Transform root){var shapes=root.GetComponentsInChildren<Collider>().Where(c=>c.enabled).ToArray();var b=shapes[0].bounds;foreach(var c in shapes.Skip(1))b.Encapsulate(c.bounds);return b;}
        static Mesh Bake(Mesh source,Matrix4x4 matrix,string name)
        {
            var mesh=UnityEngine.Object.Instantiate(source);mesh.name=name;mesh.vertices=source.vertices.Select(matrix.MultiplyPoint3x4).ToArray();
            if(matrix.determinant<0)for(int sub=0;sub<mesh.subMeshCount;sub++){var triangles=mesh.GetTriangles(sub);for(int i=0;i<triangles.Length;i+=3){int v=triangles[i+1];triangles[i+1]=triangles[i+2];triangles[i+2]=v;}mesh.SetTriangles(triangles,sub);}
            var normalMatrix=matrix.inverse.transpose;if(source.normals.Length==source.vertexCount)mesh.normals=source.normals.Select(n=>normalMatrix.MultiplyVector(n).normalized).ToArray();else mesh.RecalculateNormals();
            mesh.RecalculateBounds();string path=MeshFolder+"/"+name+".asset";var existing=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(existing){EditorUtility.CopySerialized(mesh,existing);UnityEngine.Object.DestroyImmediate(mesh);return existing;}AssetDatabase.CreateAsset(mesh,path);return mesh;
        }
        static GameObject EnsureModel()
        {
            var asset=AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);if(asset&&asset.GetComponentsInChildren<MeshCollider>().Any(c=>c.name=="ExitLanding"))return asset;
            if(!AssetDatabase.IsValidFolder("Assets/Shift/Runtime/Prefabs"))AssetDatabase.CreateFolder("Assets/Shift/Runtime","Prefabs");
            if(!AssetDatabase.IsValidFolder(MeshFolder))AssetDatabase.CreateFolder("Assets/Shift/Runtime","Level106Meshes");
            var source=UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TripoModels/Corrected/Prefabs/P19_1-06_诊室4.8x3.8x3.4.prefab"));
            var root=new GameObject(ModelName);
            try
            {
                source.transform.SetPositionAndRotation(Vector3.zero,Quaternion.identity);source.transform.localScale=Vector3.one;Physics.SyncTransforms();var b=BoundsOf(source.transform);
                source.transform.localScale=new Vector3(4.8f/b.size.x,3.4f/b.size.y,3.8f/b.size.z);Physics.SyncTransforms();b=BoundsOf(source.transform);source.transform.position-=new Vector3(b.center.x,b.min.y,b.center.z);Physics.SyncTransforms();
                var info=root.AddComponent<TripoModelInfo>();JsonUtility.FromJsonOverwrite(JsonUtility.ToJson(source.GetComponent<TripoModelInfo>()),info);info.referenceSize=new Vector3(4.8f,3.4f,3.8f);info.notes+="；1-06 入口朝南、出口朝北，网格已烘焙轴变换，无负缩放。";
                var map=Matrix4x4.zero;map.m02=4.8f/3.8f;map.m11=1;map.m20=3.8f/4.8f;map.m33=1;
                foreach(var filter in source.GetComponentsInChildren<MeshFilter>())
                {
                    if(!filter.sharedMesh)continue;var part=new GameObject(filter.name);part.transform.SetParent(root.transform,false);
                    var matrix=map*filter.transform.localToWorldMatrix;
                    part.AddComponent<MeshFilter>().sharedMesh=Bake(filter.sharedMesh,matrix,filter.name+"_Visual");
                    var renderer=part.AddComponent<MeshRenderer>();renderer.sharedMaterials=filter.GetComponent<Renderer>().sharedMaterials;renderer.enabled=filter.GetComponent<Renderer>().enabled;
                    var original=filter.GetComponent<MeshCollider>();if(original){var c=part.AddComponent<MeshCollider>();c.sharedMesh=Bake(original.sharedMesh,matrix,filter.name+"_Collision");c.convex=original.convex;c.isTrigger=original.isTrigger;c.enabled=original.enabled;c.sharedMaterial=original.sharedMaterial;}
                    if(filter.name.Contains("GLASS"))part.AddComponent<ShiftGlass>();
                    if(filter.name.StartsWith("CarryGrip")){renderer.enabled=false;foreach(var c in part.GetComponents<Collider>())c.enabled=false;}
                }
                foreach(var original in source.GetComponentsInChildren<MeshCollider>())
                {
                    if(original.GetComponent<MeshFilter>())continue;
                    var part=new GameObject(original.name);part.transform.SetParent(root.transform,false);
                    var c=part.AddComponent<MeshCollider>();c.sharedMesh=Bake(original.sharedMesh,map*original.transform.localToWorldMatrix,original.name+"_Collision");c.convex=original.convex;c.isTrigger=original.isTrigger;c.enabled=original.enabled&&!original.name.StartsWith("CarryGrip");c.sharedMaterial=original.sharedMaterial;
                    if(original.GetComponent<ShiftGlass>()||original.name.Contains("GLASS"))part.AddComponent<ShiftGlass>();
                }
                asset=PrefabUtility.SaveAsPrefabAsset(root,PrefabPath);AssetDatabase.SaveAssets();return asset;
            }
            finally{UnityEngine.Object.DestroyImmediate(root);UnityEngine.Object.DestroyImmediate(source);}
        }
        public static void RepairSource()
        {
            var path=Directory.GetFiles("Assets/Shift/Maps","1-06_*.unity",SearchOption.AllDirectories).Single().Replace('\\','/');var scene=EditorSceneManager.OpenScene(path);
            var cabin=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<ShiftMovable>()).Single(m=>m.name=="MovingDisplayCabin");Apply(cabin,scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray());
            var session=cabin.transform.parent.GetComponent<ShiftSession>();var entry=InteriorRoute(cabin)[0];session.spawn.position=entry;session.spawn.rotation=Quaternion.identity;
            var player=cabin.transform.parent.GetComponentInChildren<ShiftPlayer>();player.transform.SetPositionAndRotation(entry,Quaternion.identity);player.bodyScale=1;player.ApplyScale();
            foreach(var cp in cabin.transform.parent.GetComponentsInChildren<ShiftCheckpoint>())cp.transform.position=entry;
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }
        public static void ApplySection(ShiftChapterSection section)
        {Apply(section.GetComponentsInChildren<ShiftMovable>().Single(m=>m.name=="MovingDisplayCabin"),section.GetComponentsInChildren<Transform>(true));}
        static void Apply(ShiftMovable cabin,Transform[] scope)
        {
            var template=EnsureModel();var frame=cabin.transform.parent;var old=cabin.GetComponentInChildren<TripoModelInfo>(true);
            if(!old||old.name!=ModelName)
            {if(old)UnityEngine.Object.DestroyImmediate(old.gameObject);var visual=(GameObject)PrefabUtility.InstantiatePrefab(template,cabin.transform);visual.name=ModelName;visual.transform.localPosition=Vector3.zero;visual.transform.localRotation=Quaternion.identity;visual.transform.localScale=Vector3.one;}
            cabin.transform.localScale=Vector3.one;cabin.sizeMultiplier=1;cabin.railStart=frame.TransformPoint(new Vector3(6.4f,0,5.6f));cabin.railEnd=frame.TransformPoint(new Vector3(9.4f,0,5.6f));cabin.transform.SetPositionAndRotation(cabin.railStart,frame.rotation);
            cabin.motion=Motion.Rail;cabin.railPosition=0;cabin.gripSpan=3.8f;cabin.requiresHandle=true;cabin.allowRailRotation=false;cabin.localGrip=new Vector3(0,1,-2);
            var oldGrip=cabin.transform.Find("外侧搬运横梁");if(oldGrip)UnityEngine.Object.DestroyImmediate(oldGrip.gameObject);
            var grip=new GameObject("外侧搬运横梁").transform;grip.SetParent(cabin.transform,false);grip.localPosition=cabin.localGrip;
            var model=(GameObject)PrefabUtility.InstantiatePrefab(AssetDatabase.LoadAssetAtPath<GameObject>("Assets/TripoModels/Corrected/Prefabs/P24_通用操作握把.prefab"),grip);model.transform.localPosition=Vector3.zero;model.transform.localScale=new Vector3(6.33f,1,1);
            var box=grip.gameObject.AddComponent<BoxCollider>();box.size=new Vector3(3.8f,.18f,.18f);grip.gameObject.AddComponent<ShiftMechanismHandle>().target=cabin;grip.gameObject.AddComponent<ShiftMechanismFixture>().target=cabin;
            float gapCenter=9.4f+LocalBounds(cabin,"ExitLanding").center.x;float left=gapCenter-.8f,right=gapCenter+.8f;
            foreach(var glass in scope.Where(t=>t&&(t.name=="Front_GlassL"||t.name=="Front_GlassR")))
            {
                float x0=glass.name=="Front_GlassL"?9:right,x1=glass.name=="Front_GlassL"?left:14;
                glass.position=frame.TransformPoint(new Vector3((x0+x1)*.5f,2.9f,7.65f));var scale=glass.localScale;scale.x=x1-x0;glass.localScale=scale;
            }
            foreach(var info in scope.Where(t=>t).Select(t=>t.GetComponent<TripoModelInfo>()).Where(i=>i&&(i.propId=="P21"||i.propId=="P30")).ToArray())UnityEngine.Object.DestroyImmediate(info.gameObject);
            var oldMarkers=frame.Find("_106_定位标记");if(oldMarkers)UnityEngine.Object.DestroyImmediate(oldMarkers.gameObject);
            var markers=new GameObject("_106_定位标记").transform;markers.SetParent(frame,false);
            var line=GameObject.CreatePrimitive(PrimitiveType.Cube);line.name="三米平移轨迹";line.transform.SetParent(markers,false);line.transform.localPosition=new Vector3(7.9f,.003f,3.1f);line.transform.localScale=new Vector3(3,.006f,.04f);line.GetComponent<Renderer>().sharedMaterial=AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Teal.mat");UnityEngine.Object.DestroyImmediate(line.GetComponent<Collider>());
            Physics.SyncTransforms();
            foreach(var checkpoint in frame.GetComponentsInChildren<ShiftCheckpoint>())checkpoint.transform.position=InteriorRoute(cabin)[0];
        }
        static Bounds LocalBounds(ShiftMovable cabin,string part)
        {return cabin.GetComponentsInChildren<MeshCollider>().First(c=>c.name==part).sharedMesh.bounds;}
        public static Vector3[] InteriorRoute(ShiftMovable cabin)
        {
            var entry=LocalBounds(cabin,"EntranceLanding");var exit=LocalBounds(cabin,"ExitLanding");var a=LocalBounds(cabin,"Ramp_1");var b=LocalBounds(cabin,"Ramp_2");var c=LocalBounds(cabin,"Ramp_3");var turn0=LocalBounds(cabin,"TurnLanding_0");var turn1=LocalBounds(cabin,"TurnLanding_1");
            return new[]{new Vector3(entry.center.x,entry.max.y+.015f,entry.center.z),new Vector3(a.center.x,a.min.y+.018f,a.min.z+.02f),new Vector3(a.center.x,a.max.y,a.max.z-.02f),new Vector3(a.center.x,a.max.y,turn0.center.z),new Vector3(b.center.x,b.min.y+.018f,turn0.center.z),new Vector3(b.center.x,b.min.y+.018f,b.max.z-.02f),new Vector3(b.center.x,b.max.y,b.min.z+.02f),new Vector3(b.center.x,b.max.y,turn1.center.z),new Vector3(c.center.x,c.min.y+.018f,turn1.center.z),new Vector3(c.center.x,c.min.y+.018f,c.min.z+.02f),new Vector3(c.center.x,c.max.y,c.max.z-.02f),new Vector3(exit.center.x,exit.max.y,exit.center.z),new Vector3(exit.center.x,exit.max.y,2.05f)}.Select(cabin.transform.TransformPoint).ToArray();
        }
        public static Vector3 HatchOutside(ShiftMovable cabin)=>cabin.transform.TransformPoint(new Vector3(LocalBounds(cabin,"EntranceLanding").center.x,0,-2.25f));
    }
}
#endif
