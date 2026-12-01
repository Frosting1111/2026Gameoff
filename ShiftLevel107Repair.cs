#if UNITY_EDITOR
using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Shift.Gameplay;
using Shift.Art;
using Motion=Shift.Gameplay.Motion;
namespace Shift.Integration
{
    public static class ShiftLevel107Repair
    {
        static Material cream,floor,teal,oak;
        static Transform Group(string name,Transform parent){var t=new GameObject(name).transform;t.SetParent(parent,false);return t;}
        static GameObject Box(string name,Transform parent,Vector3 p,Vector3 size,Material material)
        {var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(parent,false);g.transform.localPosition=p;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=material;return g;}
        public static void RepairSource()
        {
            var path=System.IO.Directory.GetFiles("Assets/Shift/Maps","1-07_*.unity",System.IO.SearchOption.AllDirectories).Single().Replace('\\','/');
            var scene=EditorSceneManager.OpenScene(path);
            cream=AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Cream_Plaster.mat");
            floor=AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Ceiling_Ivory.mat");
            teal=AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Teal.mat");
            oak=AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Oak.mat");
            foreach(var root in scene.GetRootGameObjects().Where(g=>g.name.StartsWith("1-07_")||g.name=="_SHIFT_PropDressing").ToArray())UnityEngine.Object.DestroyImmediate(root);
            var architecture=new GameObject("1-07_把走廊竖起来").transform;
            var floors=Group("02_Floors",architecture);var walls=Group("01_Walls",architecture);var ceilings=Group("03_Ceilings",architecture);var fixedParts=Group("04_FixedArchitecture",architecture);
            Box("Hall_Floor",floors,new Vector3(8,-.1f,9),new Vector3(16,.2f,18),floor);
            Box("Hall_Ceiling",ceilings,new Vector3(8,12.1f,9),new Vector3(16,.2f,18),cream);
            Box("CUT_West",walls,new Vector3(-.1f,6,9),new Vector3(.2f,12,18),cream);
            Box("East",walls,new Vector3(16.1f,6,9),new Vector3(.2f,12,18),cream);
            DoorWall(walls,"CUT_South",-.1f,0);DoorWall(walls,"North",18.1f,2.4f);
            Stub(fixedParts,true);Stub(fixedParts,false);
            // The front edge is outside the complete tilted envelope; the short receiving pad bridges the entry sill.
            Box("NorthLanding_2.4m",fixedParts,new Vector3(8,2.25f,14.52f),new Vector3(12,.3f,6.96f),floor);
            Box("NorthLanding_FrontLeft",fixedParts,new Vector3(3.6f,2.9f,11.2f),new Vector3(3.2f,1,.08f),teal);
            Box("NorthLanding_FrontRight",fixedParts,new Vector3(10.4f,2.9f,11.2f),new Vector3(7.2f,1,.08f),teal);
            var gameplay=scene.GetRootGameObjects().Single(g=>g.name=="_SHIFT_Gameplay").transform;
            var item=gameplay.GetComponentsInChildren<ShiftMovable>(true).Single(m=>m.name=="ZCorridor");
            item.transform.SetPositionAndRotation(new Vector3(8,.03f,3),Quaternion.identity);item.transform.localScale=Vector3.one;item.sizeMultiplier=1;item.motion=Motion.Free;item.gripSpan=.8f;
            var model=item.GetComponentInChildren<TripoModelInfo>(true).transform;
            // Fit the complete shell once from its existing dressed dimensions.
            var fit=item.transform.Find("通行净空校准");if(!fit){fit=Group("通行净空校准",item.transform);model.SetParent(fit,true);}
            var current=item.Bounds.size;fit.localScale=Vector3.Scale(fit.localScale,new Vector3(1/current.x,.92f/current.y,1.6f/current.z));Physics.SyncTransforms();
            item.localGrip=item.transform.InverseTransformPoint(model.GetComponentsInChildren<Transform>().First(t=>t.name=="TopGrip_Grip").position);
            var align=item.GetComponent<ShiftCorridorPlacement>();if(!align)align=item.gameObject.AddComponent<ShiftCorridorPlacement>();align.referenceRoot=gameplay;
            // Find the exact useful angle against the physical shell bottom, including the floor thickness.
            var initialP=item.transform.position;var initialQ=item.transform.rotation;item.transform.localScale=Vector3.one*4;item.transform.position=Vector3.zero;
            float lo=15,hi=26;Vector3 upper=new Vector3(-.25f,.02875f,.8f),lower=new Vector3(.25f,.02875f,-.8f);
            for(int i=0;i<25;i++){float angle=(lo+hi)*.5f;item.transform.rotation=Quaternion.Euler(-angle,0,0);Physics.SyncTransforms();float height=item.transform.TransformPoint(upper).y-item.Bounds.min.y+.005f;if(height<2.4f)lo=angle;else hi=angle;}
            var rotation=Quaternion.Euler(-(lo+hi)*.5f,0,0);item.transform.rotation=rotation;Physics.SyncTransforms();
            var target=new Vector3(7,-item.Bounds.min.y+.005f,5-item.transform.TransformPoint(lower).z);
            align.dockPosition=target;align.dockRotation=rotation;align.positionTolerance=2.3f;
            align.walkingLine=new[]{new Vector3(.25f,.02875f,-.8f),new Vector3(.25f,.02875f,-.38f),new Vector3(-.25f,.02875f,.38f),new Vector3(-.25f,.02875f,.8f)};
            item.transform.SetPositionAndRotation(initialP,initialQ);item.transform.localScale=Vector3.one;Physics.SyncTransforms();
            // A 10 cm pad with a real shallow approach removes the quarter-scale step problem at the shell floor.
            Box("LowerReceivingPad",fixedParts,new Vector3(8,.045f,4.72f),new Vector3(1.35f,.09f,.40f),floor);
            Ramp(fixedParts,new Vector3(8,0,4),new Vector3(8,.09f,4.52f),1.35f);
            Box("LowerSocket_Mark",fixedParts,new Vector3(8,.002f,5),new Vector3(1.5f,.004f,.025f),teal);
            Box("UpperSocket_Mark",fixedParts,new Vector3(6,2.402f,11.15f),new Vector3(1.5f,.004f,.025f),teal);
            var session=gameplay.GetComponent<ShiftSession>();session.spawn.position=new Vector3(8,0,1.1f);session.spawn.rotation=Quaternion.identity;
            var player=gameplay.GetComponentInChildren<ShiftPlayer>();player.transform.SetPositionAndRotation(session.spawn.position,session.spawn.rotation);player.bodyScale=1;player.ApplyScale();
            foreach(var checkpoint in gameplay.GetComponentsInChildren<ShiftCheckpoint>())checkpoint.transform.position=new Vector3(8,.1f,1.25f);
            foreach(var t in architecture.GetComponentsInChildren<Transform>())if(t.name=="Exit_SceneLink")t.position=new Vector3(8,2.4f,17.4f);
            var dressing=new GameObject("_SHIFT_PropDressing").transform;
            for(int z=3;z<=15;z+=6){var light=Group("CeilingLight",dressing).gameObject.AddComponent<Light>();light.type=LightType.Point;light.transform.localPosition=new Vector3(8,10,z);light.intensity=2;light.range=16;}
            EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
        }
        static void DoorWall(Transform parent,string name,float z,float elevation)
        {
            Box(name+"_Left",parent,new Vector3(3.55f,6,z),new Vector3(7.3f,12,.2f),cream);
            Box(name+"_Right",parent,new Vector3(12.45f,6,z),new Vector3(7.3f,12,.2f),cream);
            if(elevation>0)Box(name+"_Below",parent,new Vector3(8,elevation*.5f,z),new Vector3(1.6f,elevation,.2f),cream);
            float top=elevation+2.4f;Box(name+"_Lintel",parent,new Vector3(8,(top+12)*.5f,z),new Vector3(1.6f,12-top,.2f),cream);
        }
        static void Stub(Transform parent,bool entry)
        {
            string prefix=entry?"Entry":"Exit";float y=entry?0:2.4f,z=entry?-.75f:18.75f;
            Box(prefix+"_Threshold",parent,new Vector3(8,y-.1f,z),new Vector3(1.6f,.2f,1.3f),floor);
            Box(prefix+"_Ceiling",parent,new Vector3(8,y+2.5f,z),new Vector3(1.6f,.2f,1.3f),cream);
            Box(prefix+"_Left",parent,new Vector3(7.1f,y+1.2f,z),new Vector3(.2f,2.4f,1.3f),cream);
            Box(prefix+"_Right",parent,new Vector3(8.9f,y+1.2f,z),new Vector3(.2f,2.4f,1.3f),cream);
            Box(prefix+"_Boundary",parent,new Vector3(8,y+1.2f,entry?-1.5f:19.5f),new Vector3(2,2.4f,.2f),cream);
            var marker=Group(entry?"Entry_Spawn":"Exit_SceneLink",parent);marker.localPosition=new Vector3(8,y,entry?.8f:17.4f);
        }
        static void Ramp(Transform parent,Vector3 a,Vector3 b,float width)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name="LowerSocket_ApproachRamp";g.transform.SetParent(parent,false);
            var d=b-a;g.transform.localPosition=(a+b)*.5f-Vector3.up*.025f;g.transform.localRotation=Quaternion.LookRotation(d,Vector3.up);g.transform.localScale=new Vector3(width,.05f,d.magnitude);
            g.GetComponent<Renderer>().sharedMaterial=floor;
        }
    }
}
#endif
