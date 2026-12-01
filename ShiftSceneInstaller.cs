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
using Motion = Shift.Gameplay.Motion;

namespace Shift.Integration
{
    // Adds mechanisms to the supplied scenes. Never invokes the original architectural builders.
    public static class ShiftSceneInstaller
    {
        [Serializable] class LayoutSet { public Layout[] layouts; }
        [Serializable] class Layout { public string id,title,world; public int chapter; public Ref[] refs; public Part[] boxes; public float[] spawn,exit; }
        [Serializable] class Part { public string n,g; public float[] p,s; }
        [Serializable] class Ref { public string n,kind,rule; public float[] p,s; }
        static Transform runtime;
        static string id,world;
        static Material grey,white,red,blue,orange,green,glass,mirror;
        static readonly List<string> report=new List<string>();
        static Vector3 V(float[] f) { return new Vector3(f[0],f[1],f[2]); }
        static string[] maps;
        static Dictionary<string,ShiftObserved> observed;
        static Dictionary<string,Transform> moving;
        static readonly string[] links={"C-00","C-12","C-23","C-34","C-45","C-50"};

        [MenuItem("SHIFT/Install gameplay into existing whiteboxes")]
        public static void InstallAll()
        {
            maps=Directory.GetFiles("Assets/Shift/Maps","*.unity",SearchOption.AllDirectories).Select(p=>p.Replace('\\','/')).OrderBy(p=>p).ToArray();
            if(maps.Length!=66)throw new Exception("Expected the supplied 66 whitebox world scenes; found "+maps.Length);
            var data=JsonUtility.FromJson<LayoutSet>(File.ReadAllText("Assets/Shift/Editor/Whitebox345Layouts.json"));
            SetupMaterials(); report.Clear();
            foreach(var path in maps)
            {
                var scene=EditorSceneManager.OpenScene(path,OpenSceneMode.Single);
                var stem=Path.GetFileNameWithoutExtension(path); id=stem.Substring(0,4);world=stem.EndsWith("_M")?"M":"R";
                var old=scene.GetRootGameObjects().FirstOrDefault(g=>g.name=="_SHIFT_Gameplay"); if(old)UnityEngine.Object.DestroyImmediate(old);
                runtime=new GameObject("_SHIFT_Gameplay").transform;
                observed=new Dictionary<string,ShiftObserved>(); moving=new Dictionary<string,Transform>();
                var all=scene.GetRootGameObjects().Where(g=>g.transform!=runtime).SelectMany(g=>g.GetComponentsInChildren<Transform>(true)).ToArray();
                var layout=data.layouts.FirstOrDefault(l=>l.id==id&&l.world==world);
                var preview=all.Select(t=>t.GetComponent<Camera>()).FirstOrDefault(c=>c);
                Vector3 spawn=layout!=null?V(layout.spawn):(preview?preview.transform.position-Vector3.up*1.65f:new Vector3(2,0,1));
                var exitRef=all.FirstOrDefault(t=>t.name=="Exit_SpawnOrExit"||t.name=="Exit_SceneLink");
                if(!exitRef)exitRef=all.FirstOrDefault(t=>t.name.StartsWith("Exit_")&&!t.GetComponent<Renderer>()&&t.parent&&t.parent.name.StartsWith("05_"));
                Vector3 exit=layout!=null?V(layout.exit):(exitRef?exitRef.position:new Vector3(4,0,8));
                if(id=="1-06")spawn=new Vector3(5.1f,.2f,4.4f);
                if(id=="1-09")spawn=new Vector3(2.4f,.17f,3.4f);
                foreach(var c in all.Select(t=>t.GetComponent<Camera>()).Where(c=>c)){c.enabled=false;c.tag="Untagged";}
                foreach(var listener in all.Select(t=>t.GetComponent<AudioListener>()).Where(c=>c))listener.enabled=false;
                foreach(var t in all.Where(t=>t.name.IndexOf("Glass",StringComparison.OrdinalIgnoreCase)>=0&&t.GetComponent<Collider>()))if(!t.GetComponent<ShiftGlass>())t.gameObject.AddComponent<ShiftGlass>();
                var spawnPoint=Group("Spawn",runtime,spawn);spawnPoint.rotation=preview?Quaternion.Euler(0,preview.transform.eulerAngles.y,0):Quaternion.identity;
                ShiftSession session=null;if(world=="R"){session=runtime.gameObject.AddComponent<ShiftSession>(); session.levelId=id;session.chapter=id[0]=='C'?0:id[0]-'0'; session.spawn=spawnPoint;session.spawnWorld=world;
                session.allowScale=session.chapter==1||session.chapter==5;session.allowColor=session.chapter==2||session.chapter==5;session.allowMirror=session.chapter==3||session.chapter==5;session.allowObservation=session.chapter==4||session.chapter==5;
                session.nextScene=Next(id);session.mirrorScene=id=="C-23"?FindPath("3-01","M"):world=="R"?FindPath(id,"M"):FindPath(id,"R");
                Player(spawnPoint,true);}
                if(id.StartsWith("1-"))ChapterOne();
                if(id.StartsWith("2-"))ChapterTwo(all);
                if(layout!=null)InstallLayout(layout);
                CreateRecoveryHandles();SetExactColors(all);
                var exitFloor=layout?.boxes?.FirstOrDefault(b=>b.n=="Exit_Threshold");if(exitFloor!=null)exit=V(exitFloor.p)+Vector3.up*exitFloor.s[1]/2;
                if((world=="M")==new[]{"5-03","5-07","5-09"}.Contains(id))Radio(exit,Next(id),id=="C-50");
                if(id=="C-45")GeneralExhibits();
                Checkpoint("EntryCheckpoint",spawn, new Vector3(1.3f,2,1.3f));
                if(id=="4-06")Checkpoint("CornerCheckpoint",new Vector3(3,3,6.25f),new Vector3(1.4f,2,1.4f));
                if(id=="4-09")Checkpoint("PavilionCheckpoint",new Vector3(2,3,6.5f),new Vector3(1.5f,2,1.5f));
                if(id=="5-09"&&world=="M")Checkpoint("FinalFCheckpoint",new Vector3(2.5f,2.4f,8),new Vector3(1.3f,2,1.3f));
                Physics.SyncTransforms();
                var count=runtime.GetComponentsInChildren<MonoBehaviour>(true).Length;
                if(!spawnPoint||(world=="R"&&!runtime.GetComponent<ShiftSession>()))throw new Exception("Missing session in "+path);
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene,path);
                report.Add(path+"\t"+count+"\t"+runtime.GetComponentsInChildren<Collider>(true).Length+"\t"+spawn+"\t"+exit);
            }
            var ordered=new List<string>();ordered.Add(FindPath("C-00","R"));
            for(int c=1;c<=5;c++){for(int n=1;n<=9;n++)ordered.Add(FindPath(c+"-"+n.ToString("00"),"R"));ordered.Add(FindPath(links[c],"R"));}
            ordered.AddRange(maps.Where(p=>p.EndsWith("_M.unity")));EditorBuildSettings.scenes=ordered.Where(p=>!string.IsNullOrEmpty(p)).Distinct().Select(p=>new EditorBuildSettingsScene(p,true)).ToArray();
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("../Reports");File.WriteAllLines("../Reports/SceneIntegration.tsv",new[]{"scene\tbehaviours\tnew_colliders\tspawn\texit"}.Concat(report));
            EditorSceneManager.OpenScene(FindPath("C-00","R"));
            Debug.Log("SHIFT_INSTALL_SUCCESS: integrated "+maps.Length+" existing scenes; original prefab architecture retained.");
        }
        static string FindPath(string key,string w){return maps.FirstOrDefault(p=>Path.GetFileName(p).StartsWith(key+"_")&&p.EndsWith("_M.unity")== (w=="M"))??"";}
        static string Next(string key){if(key=="C-50")return "";int c,n;if(key.StartsWith("C-")){c=Array.IndexOf(links,key)+1;n=1;}else{c=key[0]-'0';n=int.Parse(key.Substring(2))+1;if(n>9)return FindPath(links[c],"R");}return FindPath(c+"-"+n.ToString("00"),"R");}
        static void SetupMaterials()
        {
            Directory.CreateDirectory("Assets/Shift/GameplayMaterials");
            grey=Mat("Mechanism_Grey",new Color(.28f,.32f,.36f)); white=Mat("Observation_White",new Color(.96f,.96f,.94f)); red=Mat("Hue_R",new Color(.65f,.19f,.12f));blue=Mat("Hue_U",new Color(.14f,.32f,.7f));orange=Mat("Hue_O",new Color(.9f,.55f,.1f));green=Mat("Interaction_Green",new Color(.2f,.9f,.55f)); mirror=Mat("Mirror_Surface",new Color(.2f,.4f,.5f));glass=Mat("Mechanism_Glass",new Color(.52f,.72f,.8f,.16f));
            mirror.shader=Shader.Find("SHIFT/MirrorScreen");glass.SetFloat("_Surface",1);glass.SetFloat("_SrcBlend",5);glass.SetFloat("_DstBlend",10);glass.SetFloat("_ZWrite",0);glass.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");glass.renderQueue=3000;
        }
        static Material Mat(string n,Color c){var p="Assets/Shift/GameplayMaterials/"+n+".mat";var m=AssetDatabase.LoadAssetAtPath<Material>(p);if(!m){m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,p);}m.SetColor("_BaseColor",c);EditorUtility.SetDirty(m);return m;}
        static Transform Group(string name,Transform parent,Vector3 p){var g=new GameObject(name);g.transform.SetParent(parent,false);g.transform.localPosition=p;return g.transform;}
        static GameObject Box(string name,Transform parent,Vector3 pos,Vector3 size,Material mat=null){var g=GameObject.CreatePrimitive(PrimitiveType.Cube);g.name=name;g.transform.SetParent(parent,false);g.transform.localPosition=pos;g.transform.localScale=size;g.GetComponent<Renderer>().sharedMaterial=mat?mat:grey;g.isStatic=false;return g;}
        static ShiftMovable Movable(Transform t,float span=1){var m=t.gameObject.AddComponent<ShiftMovable>();m.stableId=id+":"+world+":"+t.name;m.worldId=world;m.gripSpan=span;m.localGrip=new Vector3(0,.5f,0);moving[t.name]=t;return m;}
        static void Rail(ShiftMovable m,Vector3 a,Vector3 b){m.motion=Motion.Rail;m.railStart=a;m.railEnd=b;}
        static void Player(Transform spawn,bool enabled)
        {
            var t=Group("PlayerRoot",runtime,spawn.position);t.rotation=spawn.rotation;var cc=t.gameObject.AddComponent<CharacterController>();cc.height=1.8f;cc.radius=.25f;cc.center=Vector3.up*.9f;cc.stepOffset=.3f;cc.slopeLimit=32;cc.skinWidth=.02f;
            var eye=Group("Eye",t,Vector3.up*1.65f);var cam=eye.gameObject.AddComponent<Camera>();cam.fieldOfView=80;cam.nearClipPlane=.015f;cam.farClipPlane=150;eye.gameObject.AddComponent<AudioListener>();cam.tag="MainCamera";
            var p=t.gameObject.AddComponent<ShiftPlayer>();p.eye=cam;p.worldId=world;t.gameObject.SetActive(enabled);
        }
        static void Checkpoint(string n,Vector3 p,Vector3 size){var g=Group(n,runtime,p);var b=g.gameObject.AddComponent<BoxCollider>();b.isTrigger=true;b.center=Vector3.up;b.size=size;g.gameObject.AddComponent<ShiftCheckpoint>();}
        static void Radio(Vector3 exit,string next,bool ending)
        {
            Vector3 p=exit;if(id=="C-45")p=new Vector3(1.2f,0,4);else if(id=="C-00"||id=="C-50")p=new Vector3(1.2f,0,3.3f);else p+=Vector3.back*.35f;
            Box("RadioPedestal",runtime,p+Vector3.up*.36f,new Vector3(.55f,.72f,.45f));
            var t=Group("RadioRoot",runtime,p+Vector3.up*.85f);Box("RadioBody",t,Vector3.zero,new Vector3(.42f,.25f,.2f));var pivot=Group("SwitchPivot",t,new Vector3(.14f,.16f,0));Box("Switch",pivot,Vector3.zero,new Vector3(.08f,.05f,.06f),green);var led=Box("Indicator",t,new Vector3(-.14f,.04f,-.105f),new Vector3(.04f,.04f,.025f),green);
            var r=t.gameObject.AddComponent<ShiftRadio>();r.targetScene=next;r.ending=ending;r.SwitchPivot=pivot;r.Indicator=led.GetComponent<Renderer>();
        }
        static Transform Steps(string n,Vector3 p,float w,float d,float h,int count)
        {var t=Group(n,runtime,p);for(int i=0;i<count;i++)Box("Step_"+i,t,new Vector3(0,h*(i+1)/count/2,(i+.5f)*d/count-d/2),new Vector3(w,h*(i+1)/count,d/count));Movable(t,Mathf.Min(w,d));return t;}
        static void Ramp(Transform t,string n,Vector3 a,Vector3 b,float width)
        {Vector3 d=b-a;float length=new Vector2(d.x,d.z).magnitude;var g=Box(n,t,(a+b)*.5f-Vector3.up*.025f,new Vector3(width,.05f,d.magnitude));g.transform.localRotation=Quaternion.LookRotation(d,Vector3.up);}
        // Three separated switchback lanes; roof/walls retain true walkable internal voids.
        static Transform Cabinet(string n,Vector3 p,float w,float h,float d,float rise,float entry=.6f,float exit=.3f)
        {
            var t=Group(n,runtime,p);float thick=.035f,lane=(w-.1f)/3,run=d-.18f;
            Box("Floor",t,new Vector3(0,-thick/2,0),new Vector3(w,thick,d));
            Box("WestGlass",t,new Vector3(-w/2,h/2,0),new Vector3(thick,h,d),glass).AddComponent<ShiftGlass>();Box("EastWall",t,new Vector3(w/2,h/2,0),new Vector3(thick,h,d));
            Box("Roof",t,new Vector3(0,h,0),new Vector3(w,thick,d));
            float x0=-lane,x1=0,x2=lane,z0=-run/2,z1=run/2;
            Ramp(t,"Ramp1",new Vector3(x0,0,z0),new Vector3(x0,rise/3,z1),lane);
            Ramp(t,"Ramp2",new Vector3(x1,rise/3,z1),new Vector3(x1,2*rise/3,z0),lane);
            Ramp(t,"Ramp3",new Vector3(x2,2*rise/3,z0),new Vector3(x2,rise,z1),lane);
            Box("Landing1",t,new Vector3(-lane/2,rise/3-.025f,z1),new Vector3(lane*2,.05f,.16f));Box("Landing2",t,new Vector3(lane/2,rise*2/3-.025f,z0),new Vector3(lane*2,.05f,.16f));
            // Front opening is only the first lane; rear opening is only the last lane.
            Box("FrontRight",t,new Vector3(lane/2,h/2,-d/2),new Vector3(lane*2,h,thick));Box("FrontHeader",t,new Vector3(x0,(entry+h)/2,-d/2),new Vector3(lane,h-entry,thick));
            Box("RearLeft",t,new Vector3(-lane/2,h/2,d/2),new Vector3(lane*2,h,thick));Box("RearBelow",t,new Vector3(x2,rise/2,d/2),new Vector3(lane,rise,thick));
            if(h>rise+exit)Box("RearHeader",t,new Vector3(x2,(h+rise+exit)/2,d/2),new Vector3(lane,h-rise-exit,thick));
            Movable(t,Mathf.Min(w,d));return t;
        }
        static void ChapterOne()
        {
            switch(id)
            {
                case "1-02":Steps("StairSample",new Vector3(5,.03f,3),.9f,.7f,.6f,3);break;
                case "1-03":Cabinet("SectionCabinet",new Vector3(5,.04f,3),1.4f,1.4f,1.2f,1.05f);break;
                case "1-04":Cabinet("TransportCabinet",new Vector3(4,.04f,3),1.5f,1.8f,1.1f,1.2f);break;
                case "1-05":Steps("CornerBench",new Vector3(2.7f,.03f,2.7f),1.2f,2.4f,1.2f,4);break;
                case "1-06":{var t=Cabinet("MovingDisplayCabin",new Vector3(6.4f,.04f,5.6f),4.8f,3.4f,3.8f,2.4f,.6f,.65f);var m=t.GetComponent<ShiftMovable>();m.gripSpan=3.8f;Rail(m,t.position,t.position+Vector3.right*3);break;}
                case "1-07":{var t=Group("ZCorridor",runtime,new Vector3(4,.04f,2));float w=.8f,d=1.6f,h=.8f;Box("ContinuousFloor",t,new Vector3(0,-.025f,0),new Vector3(w,.05f,d));Box("Roof",t,new Vector3(0,h,0),new Vector3(w,.04f,d));Box("LeftWall",t,new Vector3(-w/2,h/2,0),new Vector3(.04f,h,d));Box("RightWall",t,new Vector3(w/2,h/2,0),new Vector3(.04f,h,d));Box("Z_Baffle1",t,new Vector3(-.18f,h/2,-.25f),new Vector3(.4f,h,.035f));Box("Z_Baffle2",t,new Vector3(.18f,h/2,.25f),new Vector3(.4f,h,.035f));var m=Movable(t,.8f);m.hingeAxis=Vector3.left;m.angleMin=0;m.angleMax=30;break;}
                case "1-08":{Cabinet("LowerHouse",new Vector3(5,.04f,3),2,.75f,1.5f,.6f,.5f,.14f);var t=Cabinet("UpperHouse",new Vector3(11,.04f,3),4,3,3,2.4f,.6f,.55f);t.GetComponent<ShiftMovable>().gripSpan=3;break;}
                case "1-09":{var t=Cabinet("MovingClinic",new Vector3(4,.04f,4.8f),5,3.4f,4,2.4f,.6f,.65f);var m=t.GetComponent<ShiftMovable>();m.gripSpan=4;Rail(m,t.position,new Vector3(8.7f,.04f,4.8f));Steps("ClinicStairSample",new Vector3(3.2f,.06f,3.3f),.9f,.7f,.6f,3);break;}
            }
        }
        static ShiftSeam Seam(string name,Transform parent,Vector3 p,Vector3 size,Vector3 normal,string hue,int grayValue,string room)
        {
            var t=Group(name,parent,p+Vector3.up*size.y/2);t.rotation=Quaternion.LookRotation(normal);float width=size.x<size.z?size.z:size.x;
            var g=Box("Membrane",t,Vector3.zero,new Vector3(width,size.y,.02f),hue=="R"?red:blue);
            var s=g.AddComponent<ShiftSeam>();s.stableId=id+":"+world+":"+name;s.hueGroup=hue;s.grayGroup=grayValue;s.roomId=room;s.surface=g.GetComponent<BoxCollider>();s.visuals=new[]{g.GetComponent<Renderer>()};return s;
        }
        static void SeamPair(string name,Vector3 p,Vector3 size,string rule,Transform mobile=null,Vector3 mobileAt=default)
        {
            if(rule.StartsWith("never")){Box(name+"_PermanentMembrane",runtime,p+Vector3.up*size.y/2,size,blue);return;}
            Vector3 n=size.x<size.z?Vector3.right:Vector3.forward;
            string h=rule=="B_only"?"U":"R";int g=rule=="A_only"?70:40;
            Seam(name+"_Fixed",runtime,p-n*.015f,size,n,"R",40,name+"_RoomA");
            Vector3 point=mobile?mobile.InverseTransformPoint(p-n*.0f+Vector3.up*0)+mobile.InverseTransformVector(mobile.position-mobileAt):p;
            if(mobile){point=Quaternion.Inverse(mobile.rotation)*(p-mobileAt);}
            Seam(name+"_Other",mobile?mobile:runtime,point+n*.015f,size,-n,h,g,name+"_RoomB");
        }
        static void ChapterTwo(Transform[] all)
        {
            var starts=all.Where(t=>t.name.StartsWith("EXCLUDED_CABIN_")&&t.name.EndsWith("_Stop_A")).ToArray();
            var cabins=new List<Tuple<Transform,Transform,Transform>>();
            foreach(var a in starts)
            {
                var b=all.First(t=>t.name==a.name.Substring(0,a.name.Length-1)+"B");var t=Group(a.name.Replace("EXCLUDED_CABIN_","").Replace("_Stop_A",""),runtime,a.position);
                Vector3 s=a.localScale;Box("CabinFloor",t,new Vector3(0,-.04f,0),new Vector3(s.x,.08f,s.z),red);Box("CabinRoof",t,new Vector3(0,2.4f,0),new Vector3(s.x,.04f,s.z),red);
                foreach(float x in new[]{-s.x/2+.04f,s.x/2-.04f})foreach(float z in new[]{-s.z/2+.04f,s.z/2-.04f})Box("CabinCorner",t,new Vector3(x,1.2f,z),new Vector3(.08f,2.4f,.08f),red);
                var m=Movable(t,1.2f);Rail(m,a.position,b.position);cabins.Add(Tuple.Create(t,a,b));
            }
            foreach(var t in all.Where(t=>t.name.StartsWith("MEMBRANE_RESERVED_")))
            {
                string rule=t.name.Contains("never")?"never":t.name.EndsWith("A_and_B")?"A_and_B":t.name.EndsWith("B_only")?"B_only":"A_only";
                Transform mobile=null;Vector3 at=default;
                foreach(var cabin in cabins)foreach(var stop in new[]{cabin.Item2,cabin.Item3})
                {var d=t.position-stop.position;var size=stop.localScale;bool hit=t.localScale.x<t.localScale.z?Mathf.Abs(Mathf.Abs(d.x)-size.x/2)<.2f&&Mathf.Abs(d.z)<size.z/2:Mathf.Abs(Mathf.Abs(d.z)-size.z/2)<.2f&&Mathf.Abs(d.x)<size.x/2;if(hit){mobile=cabin.Item1;at=stop.position;}}
                SeamPair(t.name,t.position,t.localScale,rule,mobile,at);
            }
        }
        static ShiftObserved Observe(Transform t,bool direct=true)
        {var o=t.gameObject.AddComponent<ShiftObserved>();o.stableId=id+":"+world+":"+t.name;o.solids=t.GetComponentsInChildren<Collider>();o.visuals=t.GetComponentsInChildren<Renderer>();o.worldId=world;o.requiresDirectObservation=direct;observed[t.name]=o;return o;}
        static ShiftPortal Portal(string name,Vector3 p,Vector3 s,bool ordinary,Transform parent=null)
        {
            var t=Group(name,parent?parent:runtime,p);float width=s.x,height=s.y;if(s.x<s.z){width=s.z;t.localRotation=Quaternion.Euler(0,90,0);}
            float edge=.045f;Box("FrameLeft",t,new Vector3(-width/2-edge/2,height/2,0),new Vector3(edge,height+.09f,.16f));Box("FrameRight",t,new Vector3(width/2+edge/2,height/2,0),new Vector3(edge,height+.09f,.16f));Box("FrameTop",t,new Vector3(0,height+edge/2,0),new Vector3(width,edge,.16f));Box("FrameBottom",t,new Vector3(0,-edge/2,0),new Vector3(width,edge,.16f));
            var screen=Box("MirrorScreen",t,new Vector3(0,height/2,0),new Vector3(width,height,.005f),mirror);screen.GetComponent<BoxCollider>().isTrigger=!ordinary;
            var portal=t.gameObject.AddComponent<ShiftPortal>();portal.stableId=id+":"+name;portal.worldId=world;portal.surface=Group("MirrorPlane",t,Vector3.up*height/2);portal.aperture=new Vector2(width,height);portal.screen=screen.GetComponent<Renderer>();portal.worldRoot=runtime;portal.ordinaryMirror=ordinary;return portal;
        }
        static void InstallLayout(Layout l)
        {
            var modelRef=l.refs.FirstOrDefault(r=>r.kind=="movable_model");Transform model=null;
            if(modelRef!=null){model=Cabinet("ClinicModel",V(l.spawn)+new Vector3(.3f,.04f,1.5f),4,3,3,2.4f,.65f,.55f);model.localScale=Vector3.one*.25f;model.GetComponent<ShiftMovable>().gripSpan=1;}
            var cabinRef=l.refs.FirstOrDefault(r=>r.kind=="movable_cabin");Transform dynamicCabin=null;
            if(cabinRef!=null){var cp=V(cabinRef.p);var cs=V(cabinRef.s);dynamicCabin=Group("SlidingCabin",runtime,cp);Box("CabinDeck",dynamicCabin,Vector3.down*.04f,new Vector3(cs.x,.08f,cs.z),red);Box("CabinRoof",dynamicCabin,Vector3.up*cs.y,new Vector3(cs.x,.04f,cs.z),red);var cm=Movable(dynamicCabin,1);Rail(cm,cp,V(l.refs.Last(q=>q.kind=="movable_cabin").p));}
            var skip=new HashSet<Ref>();
            foreach(var set in l.refs.Where(r=>r.kind=="movable_mirror").GroupBy(r=>r.n.StartsWith("Portable")?"PortableMirror":r.n.StartsWith("C_Child")?"ClinicChildMirror":r.n.Split('_')[0]))
            {
                var first=set.First();ShiftPortal port;
                if(model&&first.n.StartsWith("C_Child"))port=Portal(set.Key,V(first.p)-V(modelRef.p),V(first.s),false,model);
                else port=Portal(set.Key,id=="5-02"?new Vector3(4,.04f,2):V(first.p),id=="5-02"?new Vector3(1.2f,2.2f,.16f):V(first.s),false);
                if(!first.n.StartsWith("C_Child")){var m=Movable(port.transform,Mathf.Min(1.2f,V(first.s).x));if(first.n.Contains("Rotatable")){m.motion=Motion.Hinge;m.angleMin=0;m.angleMax=first.n.Contains("180")?180:90;}else if(set.Count()==2&&!first.n.StartsWith("Portable")){Rail(m,port.transform.position,V(set.Last().p));}}
                foreach(var r in set)skip.Add(r);
            }
            foreach(var r in l.refs)
            {
                if(skip.Contains(r)||r.kind=="movable_model")continue;Vector3 p=V(r.p),s=V(r.s);
                switch(r.kind)
                {
                    case "fixed_portal":var preview=Portal(r.n,p,s,false);if(id=="C-23"){preview.previewOnly=true;preview.previewTargetId="3-01:P";preview.movableProxy=false;}break;
                    case "conditional_membrane":SeamPair(r.n,p,s,r.rule,model?model:dynamicCabin,modelRef!=null?V(modelRef.p):cabinRef!=null?V(cabinRef.p):default);break;
                    case "conditional_white":
                    case "conditional_display_reference":
                    {
                        var t=Group(r.n,runtime,p);
                        if(r.n.Contains("WholeWhiteCabin"))
                        {Box("ThinFloor",t,new Vector3(0,-.015f,0),new Vector3(s.x,.03f,s.z),white);Box("Ceiling",t,new Vector3(0,s.y,0),new Vector3(s.x,.04f,s.z),white);foreach(float sign in new[]{-1f,1f}){Box("Side",t,new Vector3(sign*s.x/2,s.y/2,0),new Vector3(.06f,s.y,s.z),white);Box("End",t,new Vector3(0,s.y/2,sign*s.z/2),new Vector3(s.x,s.y,.06f),white);}}
                        else if(r.n.Contains("WholeBridge"))
                        {Box("WhiteBridge",t,new Vector3(0,-.125f,0),new Vector3(s.x,.25f,s.z),white);Box("ConnectedWestEnd",t,new Vector3(-s.x/2-.5f,1.1f,0),new Vector3(1,2.2f,.25f),white);}
                        else if(r.n.Contains("FloorAnd")||r.n.Contains("CombinedFloor"))
                        {Box("WhiteFloor",t,new Vector3(0,-.1f,0),new Vector3(s.x,.2f,s.z),white);Box("WhiteWallAboveSlot",t,new Vector3(0,(s.y+.45f)/2,0),new Vector3(s.x,s.y-.45f,.12f),white);}
                        else Box("WhiteBody",t,Vector3.up*s.y/2,s,white);
                        Observe(t);break;
                    }
                    case "falling_bridge":
                    case "falling_or_conditional_bridge":
                        if(l.refs.Any(q=>q.n.Contains("WholeBridge")))break;
                        var bridge=Group(r.n,runtime,p);Box("GreyDeck",bridge,Vector3.down*s.y/2,s);Observe(bridge,false);Movable(bridge,.6f);break;
                    case "movable_bench":
                        var bench=Group(r.n,runtime,p);Box("BenchBody",bench,Vector3.up*s.y/2,s);Movable(bench,.6f);break;
                    case "movable_screen":
                        var screen=Group(r.n,runtime,p);bool hole=r.rule.Contains("aperture");
                        if(hole){float a=.35f,y=1.65f;Box("LowerPanel",screen,new Vector3(0,(y-a/2)/2,0),new Vector3(s.x,y-a/2,s.z));Box("UpperPanel",screen,new Vector3(0,(y+a/2+s.y)/2,0),new Vector3(s.x,s.y-y-a/2,s.z));foreach(float sign in new[]{-1f,1f})Box("SidePanel",screen,new Vector3(sign*(s.x+a)/4,y,0),new Vector3((s.x-a)/2,a,s.z));}else Box("SolidOccluder",screen,Vector3.up*s.y/2,s);
                        var sm=Movable(screen,.6f);sm.localGrip=new Vector3(0,1.65f,0);sm.carryAtEye=true;sm.carryDistance=.65f;break;
                    case "movable_shutter":
                    case "movable_ordinary_mirror":
                        Transform shutter;
                        if(r.kind=="movable_ordinary_mirror")shutter=Portal(r.n,p,s,true).transform;else{shutter=Group(r.n,runtime,p);Box("OpaqueShutter",shutter,Vector3.up*s.y/2,s);}
                        var sh=Movable(shutter,.6f);Vector3 direction=s.x<s.z?Vector3.forward:Vector3.right;Rail(sh,p,p+direction*2);break;
                    case "movable_cabin":
                        if(moving.ContainsKey("SlidingCabin"))break;
                        var cabin=Group("SlidingCabin",runtime,p);Box("CabinDeck",cabin,Vector3.down*.04f,new Vector3(s.x,.08f,s.z),red);Box("CabinRoof",cabin,Vector3.up*s.y,new Vector3(s.x,.04f,s.z),red);var cm=Movable(cabin,1);var other=l.refs.Last(q=>q.kind=="movable_cabin");Rail(cm,p,V(other.p));break;
                    case "furniture_reference":Box(r.n,runtime,p+Vector3.up*s.y/2,s);break;
                    case "fixed_display_reference":Box(r.n,runtime,p+Vector3.up*s.y/2,s,red);break;
                }
            }
            if(id=="4-06")
            {var a=Group("Window1Shutter",runtime,new Vector3(1.55f,3.4f,3.5f));Box("OpaquePanel",a,Vector3.up*.75f,new Vector3(.08f,1.5f,2.6f));Rail(Movable(a,.6f),a.position,new Vector3(1.55f,3.4f,.7f));var b=Group("Window2Shutter",runtime,new Vector3(5.75f,3.4f,7.65f));Box("OpaquePanel",b,Vector3.up*.75f,new Vector3(2.5f,1.5f,.08f));Rail(Movable(b,.6f),b.position,new Vector3(8.55f,3.4f,7.65f));}
            var supports=observed.Values.Where(o=>o.requiresDirectObservation&&!o.name.StartsWith("W")&&!o.name.Contains("WhiteWall")).ToArray();
            foreach(var b in observed.Values.Where(o=>!o.requiresDirectObservation))
            {
                var nearest=supports.OrderBy(o=>Vector3.Distance(o.transform.position,b.transform.position)).FirstOrDefault();if(nearest)b.supports=new[]{nearest};
                var floors=l.boxes.Where(x=>x.g.StartsWith("02")&&Mathf.Abs(x.p[0]-b.transform.position.x)<=x.s[0]/2&&Mathf.Abs(x.p[2]-b.transform.position.z)<=x.s[2]/2&&x.p[1]+x.s[1]/2<b.transform.position.y-.3f).ToArray();float fy=floors.Length>0?floors.Max(x=>x.p[1]+x.s[1]/2)+.26f:-26;var fallen=Group(b.name+"_FallenPose",runtime,new Vector3(b.transform.position.x,fy,b.transform.position.z));b.unsupportedPose=fallen;
            }
            if(id=="4-09"&&!observed.Values.Any(o=>!o.requiresDirectObservation))
            {var b=Group("SecondGreyBridge",runtime,new Vector3(6,3,6.5f));Box("Deck",b,Vector3.down*.125f,new Vector3(5,.25f,1.6f));var o=Observe(b,false);Movable(b,.6f);var q=supports.FirstOrDefault(x=>x.name.StartsWith("Q"));if(q)o.supports=new[]{q};o.unsupportedPose=Group("SecondGreyBridge_FallenPose",runtime,new Vector3(6,.26f,6.5f));}
        }
        static void CreateRecoveryHandles()
        {
            foreach(var b in observed.Values.Where(o=>!o.requiresDirectObservation))
            {var deck=b.GetComponentsInChildren<Renderer>().FirstOrDefault();if(!deck)continue;var p=b.transform.position;int axis=deck.bounds.size.x>deck.bounds.size.z?0:2;p[axis]-=deck.bounds.size[axis]/2+.45f;if(id=="5-09")p=new Vector3(3.25f,2.4f,8.05f);var h=Group(b.name+"_RecoveryHandle",runtime,p);Box("HandlePost",h,new Vector3(.35f,.45f,0),new Vector3(.12f,.9f,.12f));h.gameObject.AddComponent<ShiftBridgeHandle>().bridge=b;}
        }
        static void SetExactColors(Transform[] original)
        {
            var aliases=new Dictionary<string,Tuple<string,int>>();
            foreach(var t in original){var m=System.Text.RegularExpressions.Regex.Match(t.name,@"^([A-Z]+)_([RUO])(\d+)_NetMin$");if(m.Success)aliases[m.Groups[1].Value]=Tuple.Create(m.Groups[2].Value,int.Parse(m.Groups[3].Value));}
            if(id.StartsWith("5-")){aliases["S"]=Tuple.Create("R",30);aliases["C"]=Tuple.Create("R",60);aliases["D"]=Tuple.Create("U",60);aliases["F"]=Tuple.Create("R",60);aliases["E"]=Tuple.Create(id=="5-03"?"R":"U",id=="5-03"?80:60);aliases["N"]=Tuple.Create("U",25);}
            foreach(var seam in runtime.GetComponentsInChildren<ShiftSeam>())
            {var parts=seam.transform.parent.name.Replace("MEMBRANE_RESERVED_","").Split('_');string label=parts[parts.Length-1]=="Fixed"?parts[0]:parts[1];if(aliases.TryGetValue(label,out var code)){seam.hueGroup=code.Item1;seam.grayGroup=code.Item2;seam.roomId=id+":"+world+":"+label;}}
        }
        static void GeneralExhibits()
        {
            var tray=Group("PictureTray",runtime,new Vector3(7,.8f,3));Box("TrayStand",runtime,new Vector3(7,.39f,3),new Vector3(.8f,.78f,.8f));var item=Steps("PictureSample",new Vector3(7,.81f,3),.4f,.3f,.24f,3);item.gameObject.SetActive(false);
            var frame=Box("PictureFrame",runtime,new Vector3(7,1.5f,4),new Vector3(.8f,.6f,.08f),red);var picture=frame.AddComponent<ShiftPicture>();picture.stableId=id+":R:Picture";picture.item=item.GetComponent<ShiftMovable>();picture.tray=tray;
            var snap=frame.AddComponent<ShiftPerspectiveSnap>();snap.item=picture.item;snap.target=Group("PerspectiveTarget",runtime,new Vector3(7,.81f,3.4f));snap.localPoints=new[]{new Vector3(-.2f,0,-.15f),new Vector3(.2f,0,-.15f),new Vector3(-.2f,.24f,.15f),new Vector3(.2f,.24f,.15f)};snap.targetPoints=snap.localPoints;snap.tolerance=.025f;
        }
    }
}
#endif

