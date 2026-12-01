#if UNITY_EDITOR
using System;
using System.IO;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Shift.Gameplay;
using Motion=Shift.Gameplay.Motion;

namespace Shift.Integration
{
    public static class ShiftInteractionChecks
    {
        static readonly List<string> results=new List<string>();
        static readonly Vector3 origin=new Vector3(26000,0,26000);
        static ShiftPlayer player;
        static Transform objects;
        static void Check(bool pass,string label){results.Add((pass?"PASS ":"FAIL ")+label);}
        static GameObject Box(string name,Vector3 position,Vector3 size)
        {
            var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;
            go.transform.SetParent(objects,false);go.transform.position=origin+position;go.transform.localScale=size;return go;
        }
        static ShiftMechanismHandle Handle(Vector3 position,Vector3? size=null)
        {
            var target=new GameObject("Rail target").AddComponent<ShiftMovable>();target.transform.SetParent(objects,false);
            target.transform.position=origin+new Vector3(5,0,5);target.motion=Motion.Rail;target.gripSpan=.2f;
            target.railStart=target.transform.position;target.railEnd=target.railStart+Vector3.right;
            var handle=Box("Operating grip",position,size??new Vector3(.2f,.14f,.14f)).AddComponent<ShiftMechanismHandle>();
            handle.target=target;return handle;
        }
        static void Reset()
        {
            player.ClearHeld();if(objects)UnityEngine.Object.DestroyImmediate(objects.gameObject);
            objects=new GameObject("Interaction case").transform;player.bodyScale=1;player.modeB=false;player.inputLocked=false;
            player.ApplyScale();player.Warp(origin,Quaternion.identity,"R");player.eye.transform.localRotation=Quaternion.identity;
        }
        [MenuItem("Shift/验证与修复/验证宽容交互范围")]
        public static string RunRules()
        {
            if(EditorApplication.isPlayingOrWillChangePlaymode)throw new Exception("Use edit mode for isolated interaction checks");
            results.Clear();var previous=SceneManager.GetActiveScene();var oldPlayer=ShiftPlayer.Instance;
            var oldSession=ShiftSession.Instance;var oldMap=ShiftChapterMap.Instance;
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);SceneManager.SetActiveScene(scene);
            try
            {
                ShiftChapterMap.Instance=null;
                var session=new GameObject("Interaction session").AddComponent<ShiftSession>();session.chapter=1;ShiftSession.Instance=session;
                var actor=new GameObject("Interaction player");actor.transform.position=origin;actor.AddComponent<CharacterController>();
                player=actor.AddComponent<ShiftPlayer>();ShiftPlayer.Instance=player;
                var eye=new GameObject("Eye");eye.transform.SetParent(actor.transform,false);player.eye=eye.AddComponent<Camera>();

                Reset();var handle=Handle(new Vector3(0,1.65f,3.2f));Physics.SyncTransforms();
                Check(player.RefreshInteraction()&&player.Interact()&&handle.target.railPosition==.25f,"A grip at 3.2 m shows the hand and operates with E");

                Reset();handle=Handle(new Vector3(.45f,1.3f,2.4f));Physics.SyncTransforms();
                Check(player.RefreshInteraction()&&player.Interact()&&handle.target.railPosition==.25f,"Horizontal and vertical aim error still reaches a thin grip");

                Reset();handle=Handle(new Vector3(0,1.65f,.3f));Physics.SyncTransforms();
                Check(player.RefreshInteraction()&&player.Interact(),"A nearby grip inside the assistance sphere remains usable");

                Reset();handle=Handle(new Vector3(1.8f,1.65f,3.2f),new Vector3(3.8f,.14f,.14f));Physics.SyncTransforms();
                Check(Vector3.Distance(player.eye.transform.position,handle.transform.position)>player.InteractionReach&&player.RefreshInteraction()&&player.Interact(),"The reachable end of a long grip works even when its pivot is out of reach");

                Reset();handle=Handle(new Vector3(.4f,1.65f,2.4f));
                var cabinet=Box("Carriage behind grip",new Vector3(0,1.65f,2.7f),new Vector3(2,2,.2f)).AddComponent<ShiftMovable>();
                cabinet.motion=Motion.Rail;cabinet.requiresHandle=true;Physics.SyncTransforms();
                Check(player.RefreshInteraction()&&player.Interact()&&handle.target.railPosition==.25f,"Aiming at the carriage beside its grip still selects the grip");

                Reset();var direct=Handle(new Vector3(0,1.65f,2.6f));var nearby=Handle(new Vector3(.4f,1.65f,2));Physics.SyncTransforms();
                Check(player.RefreshInteraction()&&player.Interact()&&direct.target.railPosition==.25f&&nearby.target.railPosition==0,"The exact crosshair target wins over a closer assisted grip");

                Reset();handle=Handle(new Vector3(.4f,1.65f,2.4f));Box("Occluding wall",new Vector3(0,1.5f,1.2f),new Vector3(3,3,.2f));Physics.SyncTransforms();
                Check(!player.RefreshInteraction()&&!player.Interact()&&handle.target.railPosition==0,"Aim assistance cannot operate through a wall");

                Reset();handle=Handle(new Vector3(0,1.65f,3.8f));Physics.SyncTransforms();
                Check(!player.RefreshInteraction()&&!player.Interact(),"Grips beyond the enlarged reach remain unavailable");
                Reset();handle=Handle(new Vector3(1,1.65f,2.4f));Physics.SyncTransforms();
                Check(!player.RefreshInteraction()&&!player.Interact(),"Targets outside the aim assistance radius remain unavailable");
                handle.transform.position=origin+new Vector3(0,1.65f,-2);Physics.SyncTransforms();
                Check(!player.RefreshInteraction()&&!player.Interact(),"Grips behind the player remain unavailable");

                Reset();handle=Handle(new Vector3(0,1.65f,2));handle.target.gripSpan=3.8f;Physics.SyncTransforms();
                Check(!player.RefreshInteraction()&&!player.Interact()&&handle.target.railPosition==0,"A large mechanism still requires the intended body size");
                handle.target.gripSpan=.2f;handle.allowedWorld="M";
                Check(!player.RefreshInteraction()&&!player.Interact(),"The authored operating side is still required");
                handle.allowedWorld="";player.modeB=true;
                Check(!player.RefreshInteraction()&&!player.Interact(),"B mode still suppresses mechanism operation");
                player.modeB=false;player.inputLocked=true;
                Check(!player.RefreshInteraction()&&!player.Interact(),"Input lock still suppresses interaction");

                Reset();player.bodyScale=.25f;player.ApplyScale();handle=Handle(new Vector3(0,.4125f,.8f),Vector3.one*.05f);Physics.SyncTransforms();
                Check(player.RefreshInteraction()&&player.Interact(),"Enlarged grip reach scales down with the player");
                handle.transform.position=origin+new Vector3(0,.4125f,1.1f);Physics.SyncTransforms();
                Check(!player.RefreshInteraction()&&!player.Interact(),"A small body cannot use the normal body's full reach");

                Reset();var radio=Box("Radio",new Vector3(.4f,1.4f,3.2f),new Vector3(.2f,.25f,.2f)).AddComponent<ShiftRadio>();radio.requireChapterCompletion=true;radio.ending=true;Physics.SyncTransforms();
                Check(!player.RefreshInteraction()&&!player.Interact(),"Assistance preserves the radio chapter completion requirement");
                radio.requireChapterCompletion=false;
                Check(player.RefreshInteraction(),"Radios use the same wider aim assistance and reach");

                Reset();var picture=Box("Picture",new Vector3(.4f,1.4f,3.2f),new Vector3(.2f,.3f,.08f)).AddComponent<ShiftPicture>();
                picture.item=Box("Picture item",new Vector3(4,1,4),Vector3.one*.2f).AddComponent<ShiftMovable>();picture.item.gameObject.SetActive(false);
                picture.tray=new GameObject("Tray").transform;picture.tray.SetParent(objects,false);picture.tray.position=origin+new Vector3(4,1,4);Physics.SyncTransforms();
                Check(player.RefreshInteraction()&&player.Interact()&&picture.taken,"Picture interaction shares the wider reach and aim assistance");
            }
            catch(Exception error){results.Add("ERROR "+error);}
            finally
            {
                if(player)player.ClearHeld();EditorSceneManager.CloseScene(scene,true);
                if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
                ShiftPlayer.Instance=oldPlayer;ShiftSession.Instance=oldSession;ShiftChapterMap.Instance=oldMap;
                Directory.CreateDirectory("ArtSource/InteractionReview");File.WriteAllLines("ArtSource/InteractionReview/interaction-rules.txt",results);
            }
            return string.Join("\n",results);
        }
    }
}
#endif
