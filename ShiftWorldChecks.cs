using System;
using System.Collections.Generic;
using System.IO;
using UnityEngine;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Shift.Gameplay;

namespace Shift.Validation
{
    public static class ShiftWorldChecks
    {
        [MenuItem("Shift/Validation/World mechanism checks")]
        public static void Run()
        {
            var previous=SceneManager.GetActiveScene();
            var scene=EditorSceneManager.NewScene(NewSceneSetup.EmptyScene,NewSceneMode.Additive);
            SceneManager.SetActiveScene(scene);
            var oldSession=ShiftSession.Instance;
            var results=new List<string>();
            var origin=new Vector3(20000,0,0);
            try
            {
                var session=new GameObject("Test Session").AddComponent<ShiftSession>();session.allowColor=true;session.allowObservation=true;ShiftSession.Instance=session;
                var a=Box("Seam A",origin+new Vector3(0,1,0),new Vector3(2,2,.02f)).AddComponent<ShiftSeam>();
                var b=Box("Seam B",origin+new Vector3(0,1,.02f),new Vector3(2,2,.02f)).AddComponent<ShiftSeam>();
                a.surface=a.GetComponent<BoxCollider>();b.surface=b.GetComponent<BoxCollider>();
                a.roomId="A";b.roomId="B";a.hueGroup="R";b.hueGroup="R";a.grayGroup=40;b.grayGroup=70;
                b.transform.rotation=Quaternion.Euler(0,180,0);
                Check(a.CanJoin(b,false)&&!a.CanJoin(b,true),"A-only hue pairing independent of gray group",results);
                b.hueGroup="B";b.grayGroup=40;
                Check(!a.CanJoin(b,false)&&a.CanJoin(b,true),"B-only gray pairing independent of hue",results);
                b.transform.position+=Vector3.right*2;
                Check(!a.CanJoin(b,true),"Edge-only contact remains closed",results);
                b.transform.position-=Vector3.right;
                Check(!a.CanJoin(b,true),"Partial tile overlap never removes uncovered wall",results);
                b.transform.position-=Vector3.right;b.transform.position+=Vector3.forward;
                Check(!a.CanJoin(b,true),"Matching colors with spatial gap remain closed",results);
                UnityEngine.Object.DestroyImmediate(a.gameObject);UnityEngine.Object.DestroyImmediate(b.gameObject);
                var eye=new GameObject("Test Eye").AddComponent<Camera>();eye.transform.position=origin+Vector3.up;eye.fieldOfView=80;
                var white=Box("Observed",origin+new Vector3(0,1,4),new Vector3(2,2,1)).AddComponent<ShiftObserved>();white.stableId="test-white";white.Initialize();
                Physics.SyncTransforms();Check(white.Evaluate(eye,true),"Direct visible external face exists in B",results);
                var wall=Box("Occluder",origin+new Vector3(0,1,2),new Vector3(4,4,.1f));Physics.SyncTransforms();
                Check(!white.Evaluate(eye,true)&&white.Evaluate(eye,false),"Full occlusion removes B body while A stays solid",results);
                var glass=wall.AddComponent<ShiftGlass>();Check(white.Evaluate(eye,true),"Real glass transmits observation rays",results);
                UnityEngine.Object.DestroyImmediate(glass);
                wall.transform.localScale=new Vector3(.4f,4,.1f);Physics.SyncTransforms();
                Check(white.Evaluate(eye,true),"Partially occluded body remains whole",results);
                wall.transform.localScale=new Vector3(4,4,.1f);wall.GetComponent<Collider>().isTrigger=true;
                var mirror=wall.AddComponent<ShiftPortal>();mirror.ordinaryMirror=true;Physics.SyncTransforms();
                Check(!white.Evaluate(eye,true),"Mirror screen never forwards direct observation",results);
                UnityEngine.Object.DestroyImmediate(wall);
                var playerGo=new GameObject("Test Player");playerGo.transform.position=origin+new Vector3(0,0,4);
                var cc=playerGo.AddComponent<CharacterController>();cc.height=1.8f;cc.radius=.25f;cc.center=Vector3.up*.9f;
                var player=playerGo.AddComponent<ShiftPlayer>();Physics.SyncTransforms();white.Apply(false,player);
                Check(!white.Apply(true,player)&&white.PendingRestore,"Restoration waits when the character occupies hidden body",results);
                playerGo.transform.position=origin+new Vector3(0,0,-4);Physics.SyncTransforms();
                Check(white.Apply(true,player)&&white.IsPresent,"White body restores after occupancy clears",results);
                var portal=new GameObject("Portal R").AddComponent<ShiftPortal>();portal.transform.position=origin+new Vector3(0,0,5);portal.surface=portal.transform;portal.ordinaryMirror=true;
                Vector3 point=origin+new Vector3(1,2,3),mapped=portal.Mapping.MultiplyPoint3x4(point);
                Check(Vector3.Distance(mapped,origin+new Vector3(1,2,7))<.001f,"Mirror mapping preserves height and reflects plane distance",results);
                var partner=new GameObject("Portal M").AddComponent<ShiftPortal>();partner.transform.position=origin+new Vector3(1000,0,5);partner.surface=partner.transform;
                portal.ordinaryMirror=false;portal.counterpart=partner;partner.counterpart=portal;
                mapped=portal.Mapping.MultiplyPoint3x4(point);
                Check(Vector3.Distance(partner.Mapping.MultiplyPoint3x4(mapped),point)<.001f,"Paired mirror round trip returns identical world position",results);
                Check(Vector3.Dot(portal.Mapping.MultiplyVector(Vector3.forward),Vector3.back)>.999f,"Paired mirror forward direction is reflected",results);
            }
            catch(Exception e){results.Add("FAIL "+e);Debug.LogException(e);throw;}
            finally
            {
                ShiftSession.Instance=oldSession;
                EditorSceneManager.CloseScene(scene,true);
                if(previous.IsValid()&&previous.isLoaded)SceneManager.SetActiveScene(previous);
                Directory.CreateDirectory("ArtSource/GameplayReview");File.WriteAllLines("ArtSource/GameplayReview/WorldMechanismChecks.txt",results);
            }
            Debug.Log("SHIFT world mechanism checks: "+results.Count+" passed.");
        }
        static GameObject Box(string name,Vector3 position,Vector3 size)
        {var go=GameObject.CreatePrimitive(PrimitiveType.Cube);go.name=name;go.transform.position=position;go.transform.localScale=size;return go;}
        static void Check(bool pass,string name,List<string> results)
        {results.Add((pass?"PASS ":"FAIL ")+name);if(!pass)throw new InvalidOperationException(name);}
    }
}
