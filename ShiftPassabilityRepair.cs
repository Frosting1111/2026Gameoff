#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Shift.Gameplay;
using Shift.Art;
namespace Shift.Integration
{
    public static class ShiftPassabilityRepair
    {
        static Transform group;
        static Material material;
        static GameObject Box(string name,Vector3 p,Vector3 size)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.SetParent(group,false);go.transform.position=p;go.transform.localScale=size;go.GetComponent<Renderer>().sharedMaterial=material;return go;
        }
        static Bounds Part(ShiftMovable m,string name)=>m.GetComponentsInChildren<Collider>().First(c=>c.name==name).bounds;
        static void FitHeight(ShiftMovable m,float ratio)
        {
            var art=m.GetComponentInChildren<TripoModelInfo>(true).transform;
            art.localPosition=Vector3.Scale(art.localPosition,new Vector3(1,ratio,1));art.localScale=Vector3.Scale(art.localScale,new Vector3(1,ratio,1));m.localGrip=Vector3.Scale(m.localGrip,new Vector3(1,ratio,1));
        }
        static ShiftCorridorPlacement Guide(ShiftMovable m,Vector3 position,Quaternion rotation,float scale=4)
        {
            var g=m.GetComponent<ShiftCorridorPlacement>();if(!g)g=m.gameObject.AddComponent<ShiftCorridorPlacement>();
            g.referenceRoot=group.parent;g.dockPosition=g.referenceRoot.InverseTransformPoint(position);g.dockRotation=Quaternion.Inverse(g.referenceRoot.rotation)*rotation;g.intendedScale=scale;g.positionTolerance=3;g.angleTolerance=25;
            g.alignedMessage="已对齐承托平台；可缩小进入，物件仍可自由搬动。";
            var mark=Box(m.name+"_放置标线",position+Vector3.up*.003f,new Vector3(1.6f,.006f,.06f));UnityEngine.Object.DestroyImmediate(mark.GetComponent<Collider>());
            return g;
        }
        static void Approach(ShiftMovable m,Vector3 dock,Quaternion q,float multiplier)
        {
            var oldP=m.transform.position;var oldQ=m.transform.rotation;var oldS=m.transform.localScale;
            m.transform.SetPositionAndRotation(dock,q);m.transform.localScale=oldS*multiplier;Physics.SyncTransforms();
            var b=Part(m,"EntranceLanding");var foot=b.center;foot.y=b.max.y;
            // Models open on local -X. A shallow approach makes their floor thickness walkable at 1/4 size.
            var outward=q*Vector3.left;var edge=foot+outward*(Mathf.Abs(outward.x)*b.extents.x+Mathf.Abs(outward.z)*b.extents.z);
            var center=edge+outward*.43f;float rise=Mathf.Max(.03f,foot.y-dock.y);
            var ramp=Box(m.name+"_入口浅坡",center-Vector3.up*.03f,new Vector3(1.1f,.06f,.8f));ramp.transform.rotation=Quaternion.LookRotation(-outward)*Quaternion.Euler(-Mathf.Atan2(rise,.8f)*Mathf.Rad2Deg,0,0);ramp.transform.position=new Vector3(center.x,dock.y+rise*.5f-.03f,center.z);
            m.transform.SetPositionAndRotation(oldP,oldQ);m.transform.localScale=oldS;Physics.SyncTransforms();
        }
        static void RaiseHall(Transform architecture,string id)
        {
            var roofs=architecture.GetComponentsInChildren<Collider>().Where(c=>c.name=="Hall_Ceiling"||c.name.StartsWith("Courtyard_8m")||c.name.StartsWith("Anteroom_8m")||c.name=="OuterHall_12.4m").ToArray();
            // Restore original vertical intervals before raising the top-most wall cells.
            // Sync each resize and anchor its lower edge, so another roof cannot extend stale bounds twice.
            foreach(var c in architecture.GetComponentsInChildren<Collider>().Where(c=>c.name.StartsWith("Solid_")||roofs.Contains(c)))
            {
                var source=PrefabUtility.GetCorrespondingObjectFromSource(c.transform);if(!source)continue;
                var pos=c.transform.localPosition;pos.y=source.localPosition.y;c.transform.localPosition=pos;
                var scale=c.transform.localScale;scale.y=source.localScale.y;c.transform.localScale=scale;
            }
            Physics.SyncTransforms();
            foreach(var roof in roofs)
            {
                float oldTop=roof.bounds.min.y,top=id=="1-09"?15:14;
                foreach(var wall in architecture.GetComponentsInChildren<Collider>().Where(w=>w!=roof&&w.bounds.size.y>1&&Mathf.Abs(w.bounds.max.y-oldTop)<.08f).ToArray())
                {
                    var b=wall.bounds;var scale=wall.transform.localScale;scale.y*=(b.size.y+top-oldTop)/b.size.y;wall.transform.localScale=scale;
                    Physics.SyncTransforms();wall.transform.position+=Vector3.up*(b.min.y-wall.bounds.min.y);Physics.SyncTransforms();
                }
                roof.transform.position+=Vector3.up*(top-oldTop);Physics.SyncTransforms();
            }
        }
        [MenuItem("Shift/验证与修复/修复第一章通行余量")]
        public static void RepairSources()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Stop Play Mode first");
            EditorSceneManager.SaveOpenScenes();
            material=AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Ceiling_Ivory.mat");
            foreach(var id in new[]{"1-02","1-03","1-04","1-05","1-08","1-09"})
            {
                var path=Directory.GetFiles("Assets/Shift/Maps",id+"_*.unity",SearchOption.AllDirectories).Single();var scene=EditorSceneManager.OpenScene(path);
                var gameplay=scene.GetRootGameObjects().Single(o=>o.name=="_SHIFT_Gameplay").transform;
                var previous=gameplay.Find("_PassabilityV2");bool upgraded=previous;if(previous)UnityEngine.Object.DestroyImmediate(previous.gameObject);
                var architecture=scene.GetRootGameObjects().Single(o=>o.name.StartsWith(id+"_")).transform;
                var items=gameplay.GetComponentsInChildren<ShiftMovable>(true);
                float sy=id=="1-09"?.9f:.85f;var ratio=new Vector3(1.25f,sy,1.25f);
                if(!upgraded&&id!="1-05")
                {
                    architecture.localScale=Vector3.Scale(architecture.localScale,ratio);
                    var dressing=scene.GetRootGameObjects().FirstOrDefault(o=>o.name=="_SHIFT_PropDressing");if(dressing)dressing.transform.localScale=Vector3.Scale(dressing.transform.localScale,ratio);
                    foreach(var t in gameplay.GetComponentsInChildren<Transform>(true).Where(t=>t!=gameplay&&!t.GetComponentInParent<ShiftMovable>()&&(t.GetComponent<ShiftCheckpoint>()||t==gameplay.GetComponent<ShiftSession>().spawn)))t.position=Vector3.Scale(t.position,ratio);
                    foreach(var m in items){m.transform.position=Vector3.Scale(m.transform.position,ratio);m.railStart=Vector3.Scale(m.railStart,ratio);m.railEnd=Vector3.Scale(m.railEnd,ratio);FitHeight(m,sy);}
                    Physics.SyncTransforms();
                }
                else if(!upgraded)foreach(var m in items)FitHeight(m,sy);
                group=new GameObject("_PassabilityV2").transform;group.SetParent(gameplay,false);Physics.SyncTransforms();
                if(id!="1-05"&&!gameplay.Find("_ClearanceV5"))
                {RaiseHall(architecture,id);new GameObject("_ClearanceV5").transform.SetParent(gameplay,false);}
                if(id=="1-04"&&!gameplay.Find("_CourtyardV6"))
                {
                    // Leave enough run-up for the four-times cabinet and the giant behind it.
                    foreach(var c in architecture.GetComponentsInChildren<Collider>().Where(c=>c.name=="Courtyard_10x8"||c.name=="Courtyard_8m"||c.transform.parent.name=="CUT_CourtyardWest"||c.transform.parent.name=="CourtyardEast"))
                    {
                        var b=c.bounds;var scale=c.transform.localScale;scale.z*=(b.size.z+2)/b.size.z;c.transform.localScale=scale;Physics.SyncTransforms();c.transform.position+=Vector3.forward*(b.min.z-c.bounds.min.z);Physics.SyncTransforms();
                    }
                    foreach(var t in architecture.GetComponentsInChildren<Transform>().Where(t=>t.name=="CourtyardNorth"||t.name=="CourtyardMezzanine_4.8m"))t.position+=Vector3.forward*2;
                    foreach(var c in architecture.GetComponentsInChildren<Collider>().Where(c=>c.name.StartsWith("Exit_")))c.transform.position+=Vector3.forward*2;
                    foreach(var radio in gameplay.GetComponentsInChildren<ShiftRadio>())radio.transform.position+=Vector3.forward*2;
                    new GameObject("_CourtyardV6").transform.SetParent(gameplay,false);Physics.SyncTransforms();
                }
                if(id=="1-04"&&!gameplay.Find("_CourtyardPropsV7"))
                {
                    foreach(var prop in scene.GetRootGameObjects().SelectMany(o=>o.GetComponentsInChildren<TripoModelInfo>(true)).Where(info=>(info.propId=="P21"||info.propId=="P30")&&!info.GetComponentInParent<ShiftMovable>()&&info.transform.position.y>3))prop.transform.position+=Vector3.forward*2;
                    new GameObject("_CourtyardPropsV7").transform.SetParent(gameplay,false);Physics.SyncTransforms();
                }
                if(id=="1-05"&&!gameplay.Find("_ClearanceV3"))
                {
                    foreach(var c in architecture.GetComponentsInChildren<Collider>().Where(c=>c.bounds.max.y>2.98f&&c.bounds.max.y<3.22f&&c.bounds.center.x>5.6f).ToArray())
                    {
                        if(c.bounds.size.y<.3f)c.transform.position+=Vector3.up*.6f;
                        else{var b=c.bounds;var scale=c.transform.localScale;scale.y*=(b.size.y+.6f)/b.size.y;c.transform.localScale=scale;c.transform.position+=Vector3.up*.3f;}
                    }
                    new GameObject("_ClearanceV3").transform.SetParent(gameplay,false);
                }
                var left=architecture.GetComponentsInChildren<Collider>().FirstOrDefault(c=>c.name=="Front_GlassL");
                var right=architecture.GetComponentsInChildren<Collider>().FirstOrDefault(c=>c.name=="Front_GlassR");
                if(id=="1-02"||id=="1-03"||id=="1-04")
                {
                    var m=items.Single();float gap=(left.bounds.max.x+right.bounds.min.x)*.5f,front=left.bounds.center.z;
                    var q=Quaternion.Euler(0,-90,0);var oldQ=m.transform.rotation;var oldP=m.transform.position;
                    m.transform.SetPositionAndRotation(Vector3.zero,q);m.transform.localScale=Vector3.one*4;Physics.SyncTransforms();
                    var exit=id=="1-02"?Part(m,"Tread_3"):Part(m,"ExitLanding");
                    float platform=architecture.GetComponentsInChildren<Collider>().First(c=>c.name.StartsWith("Deck_Top_")).bounds.max.y;
                    var dock=new Vector3(gap-exit.center.x,platform-exit.max.y,front-m.Bounds.max.z-.09f);
                    m.transform.SetPositionAndRotation(oldP,oldQ);m.transform.localScale=Vector3.one;Physics.SyncTransforms();
                    Guide(m,dock,q);
                    if(id!="1-02")Approach(m,dock,q,4);
                }
                if(id=="1-08")
                {
                    var lower=items.Single(m=>m.name=="LowerHouse");var upper=items.Single(m=>m.name=="UpperHouse");var q=Quaternion.Euler(0,-90,0);
                    float front=left.bounds.center.z,gap=(left.bounds.max.x+right.bounds.min.x)*.5f;
                    var lowerDock=new Vector3(gap+1,0,front-4.025f);Guide(lower,lowerDock,q);Approach(lower,lowerDock,q,4);
                    if(!lower.transform.Find("RoofShoulder"))
                    {
                        var shoulder=Box("RoofShoulder",Vector3.zero,Vector3.one).transform;shoulder.SetParent(lower.transform,false);shoulder.localPosition=new Vector3(0,.49f,.85f);shoulder.localScale=new Vector3(2,.04f,.26f);
                        var shell=lower.GetComponentsInChildren<Collider>().Single(c=>c.name=="RightShell");var b=shell.bounds;float roof=Part(lower,"LoadBearingRoof").max.y;var ss=shell.transform.localScale;ss.y*=(roof-b.min.y)/b.size.y;shell.transform.localScale=ss;Physics.SyncTransforms();shell.transform.position+=Vector3.up*(b.min.y-shell.bounds.min.y);
                    }
                    foreach(var shell in lower.GetComponentsInChildren<Collider>().Where(c=>c.name=="RightShell"||c.name=="RearShell"))
                    {
                        var b=shell.bounds;float roof=Part(lower,"LoadBearingRoof").max.y;if(b.max.y<=roof+.005f)continue;
                        var scale=shell.transform.localScale;scale.y*=(roof-b.min.y)/b.size.y;shell.transform.localScale=scale;Physics.SyncTransforms();shell.transform.position+=Vector3.up*(b.min.y-shell.bounds.min.y);
                    }
                    if(!lower.transform.Find("RoofCrossing"))
                    {
                        var crossing=Box("RoofCrossing",Vector3.zero,Vector3.one).transform;crossing.SetParent(lower.transform,false);crossing.localPosition=new Vector3(-.8f,.49f,.61f);crossing.localScale=new Vector3(.32f,.04f,.74f);
                    }
                    // Upper house remains its original size after the 4 -> 1/4 -> 4 carry cycle.
                    var oldP=upper.transform.position;upper.transform.SetPositionAndRotation(Vector3.zero,q);Physics.SyncTransforms();var exit=Part(upper,"ExitLanding");var top=architecture.GetComponentsInChildren<Collider>().First(c=>c.name.StartsWith("Deck_Top_")).bounds.max.y;
                    var upperDock=new Vector3(gap-exit.center.x,top-exit.max.y,front-upper.Bounds.max.z-.09f);upper.transform.SetPositionAndRotation(oldP,Quaternion.identity);Guide(upper,upperDock,q,1);
                }
                if(id=="1-05")
                {
                    var bench=items.Single();var landing=architecture.GetComponentsInChildren<Collider>().Single(c=>c.name=="FixedLanding_1.2m").bounds;
                    if(!gameplay.Find("_BenchApronV4"))
                    {
                        foreach(var c in architecture.GetComponentsInChildren<Collider>().Where(c=>c.name=="Destination_5x5"||c.name=="Destination_3m"))
                        {var b=c.bounds;var scale=c.transform.localScale;scale.z*=(b.size.z+1.2f)/b.size.z;c.transform.localScale=scale;c.transform.position+=Vector3.back*.6f;}
                        var wall=architecture.GetComponentsInChildren<Transform>().First(t=>t.name=="CUT_DestinationSouth");wall.position+=Vector3.back*1.2f;
                        Box("DestinationApron_West",new Vector3(5.55f,1.8f,2.85f),new Vector3(.2f,3.6f,1.2f));
                        Box("DestinationApron_East",new Vector3(10.75f,1.8f,2.85f),new Vector3(.2f,3.6f,1.2f));
                        foreach(var t in group.GetComponentsInChildren<Transform>().Where(t=>t.name.StartsWith("DestinationApron_")).ToArray())t.SetParent(architecture,true);
                        new GameObject("_BenchApronV4").transform.SetParent(gameplay,false);
                    }
                    Guide(bench,new Vector3(landing.center.x,.005f,landing.min.z-1.225f),Quaternion.identity,1);
                }
                if(id=="1-09")
                {
                    var cabin=items.Single(m=>m.name=="MovingClinic");var old=cabin.transform.position;Physics.SyncTransforms();
                    // Its side exit faces the west edge of the intermediate deck; leave the actual aperture open.
                    var deck=architecture.GetComponentsInChildren<Collider>().Single(c=>c.name=="Deck_Top_2.4m").bounds;
                    var exit=Part(cabin,"ExitLanding");var shift=new Vector3(deck.min.x-cabin.Bounds.max.x-.025f,deck.max.y-exit.max.y,0);
                    cabin.railEnd=cabin.transform.position+shift;cabin.railEnd.z=deck.center.z-1.4f;
                    cabin.requiresHandle=false;
                    var sample=items.Single(m=>m.name=="ClinicStairSample");
                    // Stair climbs north from the intermediate deck to the final deck.
                    var final=architecture.GetComponentsInChildren<Collider>().Single(c=>c.name=="Deck").bounds;
                    var q=Quaternion.Euler(0,-90,0);var op=sample.transform.position;sample.transform.SetPositionAndRotation(Vector3.zero,q);sample.transform.localScale=Vector3.one*4;Physics.SyncTransforms();var tread=Part(sample,"Tread_3");
                    Guide(sample,new Vector3(final.center.x-tread.center.x,final.max.y-tread.max.y,final.min.z-sample.Bounds.max.z-.025f),q);
                    sample.transform.SetPositionAndRotation(op,Quaternion.identity);sample.transform.localScale=Vector3.one;
                    // Open a 2 m boarding gap at the actual east-facing window, leaving the rest of the rail intact.
                    foreach(var c in architecture.GetComponentsInChildren<Collider>().Where(c=>c.name=="West_Parapet"))c.gameObject.SetActive(false);
                }
                var player=gameplay.GetComponentInChildren<ShiftPlayer>();var session=gameplay.GetComponent<ShiftSession>();player.transform.position=session.spawn.position;player.ApplyScale();
                ShiftDoorwayFurnitureRepair.RestoreDoorHeadroom(scene);
                Physics.SyncTransforms();EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets();ShiftContinuousChapterBuilder.BuildChapter(1);
        }
    }
}
#endif
