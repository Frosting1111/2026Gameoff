#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Shift.Gameplay;
namespace Shift.Integration
{
    public static class ShiftPlacementChecks
    {
        static readonly List<string> results=new List<string>();
        static ShiftPlayer p;static Transform objects;static readonly Vector3 origin=new Vector3(24000,0,24000);
        static void Check(bool pass,string label){results.Add((pass?"PASS ":"FAIL ")+label);}
        static GameObject Box(string name,Vector3 position,Vector3 size)
        {
            var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(objects,false);g.transform.position=origin+position;g.transform.localScale=size;return g;
        }
        static void Reset()
        {
            p.ClearHeld();if(objects)UnityEngine.Object.DestroyImmediate(objects.gameObject);
            objects=new GameObject("Placement case").transform;p.bodyScale=1;p.modeB=false;p.inputLocked=false;p.ApplyScale();p.Warp(origin+Vector3.back*4,Quaternion.identity,"R");
        }
        static ShiftMovable Held(Vector3 position,Vector3 size)
        {
            var item=Box("Held sample",position,size).AddComponent<ShiftMovable>();item.gripSpan=.3f;p.RestoreHeld(item);Physics.SyncTransforms();return item;
        }
        [MenuItem("Shift/验证与修复/验证宽容放置规则")]
        public static string RunRules()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Use edit mode for isolated placement checks");
            results.Clear();var previous=SceneManager.GetActiveScene();var oldPlayer=ShiftPlayer.Instance;var oldSession=ShiftSession.Instance;var oldMap=ShiftChapterMap.Instance;
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(scene);
            try
            {
                ShiftChapterMap.Instance=null;var session=new GameObject("Placement session").AddComponent<ShiftSession>();session.allowScale=true;ShiftSession.Instance=session;
                var actor=new GameObject("Placement player");actor.AddComponent<CharacterController>();p=actor.AddComponent<ShiftPlayer>();ShiftPlayer.Instance=p;
                var camera=new GameObject("Eye");camera.transform.SetParent(actor.transform,false);p.eye=camera.AddComponent<Camera>();p.ApplyScale();
                Reset();Box("Left platform",new Vector3(-1,-.1f,0),new Vector3(.65f,.2f,2));Box("Right platform",new Vector3(1,-.1f,0),new Vector3(.65f,.2f,2));
                var item=Held(new Vector3(0,1,0),new Vector3(2,.5f,1));
                Check(p.TryGetHeldPlacement(out var bridge)&&!bridge.aligned,"A gap below the centre accepts support at both ends");
                Check(p.RefreshInteraction()&&p.TryRelease()&&!p.held,"Supported bridge shows a hand and releases with E rules");

                Reset();Box("Platform edge",new Vector3(-1,-.1f,0),new Vector3(2,.2f,2));item=Held(new Vector3(.3f,1,0),new Vector3(1.4f,.5f,1));
                Check(p.TryRelease()&&!p.held,"Partial platform support accepts an overhanging object");

                Reset();Box("Ground",Vector3.down*.1f,new Vector3(16,.2f,16));Box("Wall edge",new Vector3(.95f,1.5f,0),new Vector3(.2f,3,4));item=Held(new Vector3(0,1,0),new Vector3(1.8f,.5f,1));
                Check(p.TryGetHeldPlacement(out var adjusted)&&p.TryRelease(),"Light wall contact automatically nudges placement clear");
                Check(Mathf.Abs(adjusted.position.x-origin.x)>.05f&&item.ClearForPlacement(p),"Nudged placement actually shifts clear of the solid wall");

                Reset();Box("Ground",Vector3.down*.1f,new Vector3(16,.2f,16));item=Held(Vector3.up,Vector3.one*.5f);
                Box("Unrelated handle in aim",new Vector3(0,1.65f,-2),Vector3.one*.25f).AddComponent<ShiftMechanismHandle>();Physics.SyncTransforms();
                Check(p.Interact()&&!p.held,"Holding an item makes E release even when aimed at another handle");

                Reset();Box("Ground",Vector3.down*.1f,new Vector3(16,.2f,16));Box("Solid wall",new Vector3(0,1.5f,0),new Vector3(2,3,2));item=Held(new Vector3(0,1,0),Vector3.one*.8f);var before=item.transform.position;
                Check(!p.TryRelease()&&p.held==item&&item.transform.position==before,"Deep wall overlap rejects without changing held state");

                Reset();Box("Ground",Vector3.down*.1f,new Vector3(16,.2f,16));p.Warp(origin,Quaternion.identity,"R");item=Held(Vector3.up,Vector3.one*.8f);
                Check(!p.TryRelease()&&p.held==item,"An occupied player capsule still rejects placement");

                Reset();item=Held(Vector3.up,Vector3.one*.8f);Check(!p.TryRelease()&&p.held==item,"No supporting surface retains the held object");

                Reset();Box("Ground",Vector3.down*.1f,new Vector3(24,.2f,24));p.bodyScale=4;p.ApplyScale();p.Warp(origin+Vector3.back*8,Quaternion.identity,"R");
                item=Held(new Vector3(-1,2,-1),new Vector3(3.3f,1.65f,3.3f));item.sizeMultiplier=3.3f;item.transform.rotation=Quaternion.Euler(15,110,0);
                var guide=item.gameObject.AddComponent<ShiftCorridorPlacement>();guide.referenceRoot=objects;guide.dockPosition=origin+new Vector3(2,1,2);guide.dockRotation=Quaternion.identity;guide.intendedScale=4;guide.positionTolerance=2;guide.angleTolerance=12;
                Physics.SyncTransforms();before=item.transform.position;var oldRotation=item.transform.rotation;var oldScale=item.transform.localScale;float oldSize=item.sizeMultiplier;
                Check(p.TryGetHeldPlacement(out var preview)&&preview.aligned,"Rough approach accepts a large yaw/tilt error and 3.3 of intended 4 scale");
                Check(item.transform.position==before&&item.transform.rotation==oldRotation&&item.transform.localScale==oldScale&&item.sizeMultiplier==oldSize,"Preview query leaves real object pose and size unchanged");
                Check(p.RefreshInteraction()&&p.TryRelease(),"Guided hand and E release agree");
                Check(Vector3.Distance(item.transform.position,preview.position)<.005f&&Quaternion.Angle(item.transform.rotation,preview.rotation)<.1f&&Vector3.Distance(item.transform.localScale,preview.scale)<.005f&&Mathf.Abs(item.sizeMultiplier-4)<.001f,"Released pose and corrected size exactly match the preview");

                p.RestoreHeld(item);item.sizeMultiplier=3.3f;item.transform.localScale=new Vector3(3.3f,1.65f,3.3f);item.transform.SetPositionAndRotation(origin+new Vector3(-1,2,-1),Quaternion.Euler(15,110,0));
                Box("Full wall between sample and dock",new Vector3(.5f,3,.5f),new Vector3(.3f,6,8));Physics.SyncTransforms();
                Check(!guide.TryGetPlacement(p,out _),"A full wall between rooms blocks assisted docking");
                p.modeB=true;Check(!p.TryRelease()&&!p.RefreshInteraction(),"B mode retains the object and suppresses the release hand");
            }
            catch(Exception error){results.Add("ERROR "+error);}
            finally
            {
                if(p)p.ClearHeld();EditorSceneManager.CloseScene(scene,true);if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
                ShiftPlayer.Instance=oldPlayer;ShiftSession.Instance=oldSession;ShiftChapterMap.Instance=oldMap;
                Directory.CreateDirectory("ArtSource/PlacementReview");File.WriteAllLines("ArtSource/PlacementReview/placement-rules.txt",results);
            }
            return string.Join("\n",results);
        }
    }
}
#endif
