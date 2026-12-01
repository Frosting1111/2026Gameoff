#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Shift.Art;
using Shift.Gameplay;

namespace Shift.Integration
{
    public static class ShiftChapterReview
    {
        const string Review = "ArtSource/ChapterAssembly";
        public static string Capture(string path, bool overview)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var hidden = new List<GameObject>();
            if (overview)
            {
                foreach (var t in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.gameObject.activeSelf && (t.name.StartsWith("CUT_") || t.name.StartsWith("03_Ceilings") || t.name == "M_镜界空间" || t.name == "回到章节主路_M" || t.name.EndsWith("_M返回落脚台"))))
                { hidden.Add(t.gameObject); t.gameObject.SetActive(false); }
            }
            var go = new GameObject("Review Camera"); var camera = go.AddComponent<Camera>();
            RenderTexture rt = null; Texture2D image = null;
            try
            {
                camera.nearClipPlane = .02f; camera.farClipPlane = 500; camera.clearFlags = CameraClearFlags.SolidColor;
                camera.backgroundColor = new Color(.20f, .24f, .25f);
                if (overview)
                {
                    var rs=scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Renderer>()).Where(r=>r.enabled).ToArray();
                    var b=rs[0].bounds;foreach(var r in rs.Skip(1))b.Encapsulate(r.bounds);
                    camera.orthographic = true;
                    camera.transform.position=b.center+new Vector3(.8f,1,-1).normalized*b.size.magnitude;camera.transform.LookAt(b.center);
                    float h=0,w=0;
                    for(int i=0;i<8;i++){var v=Vector3.Scale(b.extents,new Vector3((i&1)==0?-1:1,(i&2)==0?-1:1,(i&4)==0?-1:1));h=Mathf.Max(h,Mathf.Abs(Vector3.Dot(v,camera.transform.up)));w=Mathf.Max(w,Mathf.Abs(Vector3.Dot(v,camera.transform.right)));}
                    camera.orthographicSize=Mathf.Max(h,w/(1600f/1050f))*1.08f;
                    camera.farClipPlane=b.size.magnitude*4+100;
                }
                else
                {
                    var source = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Camera>()).First(c => c != camera && c.enabled);
                    camera.CopyFrom(source);
                    camera.cullingMask = -1;
                    camera.transform.SetPositionAndRotation(source.transform.position, source.transform.rotation);
                    camera.fieldOfView = 80;
                    if (Path.GetFileName(path).StartsWith("C-"))
                    { camera.transform.position = new Vector3(3.2f, 1.65f, .75f); camera.transform.LookAt(new Vector3(2.7f, 1.25f, 3.5f)); }
                }
                int width = 1600, height = 1050; camera.aspect = (float)width / height;
                rt = new RenderTexture(width, height, 24, RenderTextureFormat.ARGB32); rt.Create();
                var request = new UniversalRenderPipeline.SingleCameraRequest { destination = rt };
                RenderPipeline.SubmitRenderRequest(camera, request); RenderPipeline.SubmitRenderRequest(camera, request);
                var old = RenderTexture.active; RenderTexture.active = rt;
                image = new Texture2D(width, height, TextureFormat.RGB24, false); image.ReadPixels(new Rect(0, 0, width, height), 0, 0); image.Apply(); RenderTexture.active = old;
                var output = Review + "/" + Path.GetFileNameWithoutExtension(path) + (overview ? "_总图.png" : "_室内.png");
                File.WriteAllBytes(output, image.EncodeToPNG()); return output;
            }
            finally
            {
                if (rt) { rt.Release(); UnityEngine.Object.DestroyImmediate(rt); }
                if (image) UnityEngine.Object.DestroyImmediate(image);
                UnityEngine.Object.DestroyImmediate(go);
                foreach (var g in hidden) if (g) g.SetActive(true);
                EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            }
        }
        public static string ValidateAll()
        {
            var lines = new List<string> { "scene\tprops\tenabled_portals\tradios\tspawn_clear\tspawn_grounded\tmissing_scripts" };
            var errors = new List<string>(); var totals = new Dictionary<string,int>();
            var paths = Directory.GetFiles("Assets/Shift/Maps", "*.unity", SearchOption.AllDirectories).Concat(Enumerable.Range(1,5).Select(ShiftChapterAssembly.ChapterPath)).ToArray();
            foreach (var path in paths)
            {
                var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
                var roots = scene.GetRootGameObjects();
                var props = roots.SelectMany(g => g.GetComponentsInChildren<TripoModelInfo>(true)).ToArray();
                foreach (var prop in props) { if (!totals.ContainsKey(prop.propId)) totals[prop.propId] = 0; totals[prop.propId]++; }
                var sessions = roots.SelectMany(g => g.GetComponentsInChildren<ShiftSession>(true)).ToArray();
                var players = roots.SelectMany(g => g.GetComponentsInChildren<ShiftPlayer>(true)).ToArray();
                var portals = roots.SelectMany(g => g.GetComponentsInChildren<ShiftPortal>(true)).Where(p => p.enabled).ToArray();
                var radios = roots.SelectMany(g => g.GetComponentsInChildren<ShiftRadio>(true)).ToArray();
                int missing = roots.SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Sum(t => GameObjectUtility.GetMonoBehavioursWithMissingScriptCount(t.gameObject));
                Physics.SyncTransforms();
                bool clear = players.All(p => p.CanOccupy(p.transform.position, 1));
                bool ground = players.All(p => p.HasGround(p.transform.position, 1));
                foreach (var radio in radios) if (!radio.ending && !EditorBuildSettings.scenes.Any(s => s.enabled && s.path == radio.targetScene)) errors.Add("Missing radio target: " + path);
                foreach (var portal in portals) if (!portal.screen || !portal.surface) errors.Add("Unbound portal: " + path);
                foreach (var prop in props)
                {
                    var renderers = prop.GetComponentsInChildren<Renderer>(true).Where(r => r.enabled).ToArray();
                    if (renderers.Any(r => r.bounds.size.magnitude > 30)) errors.Add("Oversize prop: " + path + " / " + prop.name);
                }
                if (!clear || !ground || missing > 0) errors.Add("Spawn or missing script issue: " + path);
                if (props.Length == 0) errors.Add("No props: " + path);
                var stem = Path.GetFileNameWithoutExtension(path);
                if ((stem.StartsWith("5-01_") || stem.StartsWith("5-07_") || stem.StartsWith("5-09_")) && !stem.EndsWith("_M") && !props.Any(p => p.propId == "P20")) errors.Add("Missing combined model: " + path);
                if (path.Contains("ChapterMaps") && (sessions.Length != 1 || players.Length != 1 || radios.Length != 1)) errors.Add("Invalid continuous chapter configuration: " + path);
                lines.Add(path.Replace('\\','/') + "\t" + props.Length + "\t" + portals.Length + "\t" + radios.Length + "\t" + clear + "\t" + ground + "\t" + missing);
            }
            for (int n = 1; n <= 42; n++) if (!totals.ContainsKey("P" + n.ToString("00"))) errors.Add("Unused library prop P" + n.ToString("00"));
            File.WriteAllLines(Review + "/validation.tsv", lines);
            File.WriteAllLines(Review + "/prop-coverage.tsv", new[] { "prop\tinstances" }.Concat(totals.OrderBy(p => p.Key).Select(p => p.Key + "\t" + p.Value)));
            File.WriteAllLines(Review + "/validation-result.txt", new[] { "Scenes checked: " + paths.Length, "Library types used: " + totals.Count, "Instances: " + totals.Values.Sum(), "Errors: " + errors.Count }.Concat(errors));
            EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(1));
            return File.ReadAllText(Review + "/validation-result.txt");
        }
        public static string ValidateContinuous()
        {
            var lines=new List<string>{"chapter\tunits\tsection_gates\tradios\troutes\tsampled_points\tspawn_ok\tresult"};
            var errors=new List<string>();int samples=0;
            for(int n=1;n<=5;n++)
            {
                var scene=EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(n));
                var roots=scene.GetRootGameObjects();var map=roots.Select(g=>g.GetComponent<ShiftChapterMap>()).First(m=>m);
                var player=roots.SelectMany(g=>g.GetComponentsInChildren<ShiftPlayer>()).Single();
                var sessions=roots.SelectMany(g=>g.GetComponentsInChildren<ShiftSession>()).ToArray();
                var radios=roots.SelectMany(g=>g.GetComponentsInChildren<ShiftRadio>()).ToArray();
                var gates=roots.SelectMany(g=>g.GetComponentsInChildren<ShiftSectionGate>()).ToArray();
                var routes=roots.SelectMany(g=>g.GetComponentsInChildren<ShiftWalkRoute>()).ToArray();
                var portals=roots.SelectMany(g=>g.GetComponentsInChildren<ShiftPortal>()).Where(p=>p.enabled).ToArray();
                int before=errors.Count,checkedPoints=0;Physics.SyncTransforms();
                bool spawn=player.CanOccupy(player.transform.position,1)&&player.HasGround(player.transform.position,1);
                if(!spawn)errors.Add("Blocked spawn: "+n);
                if(!map.continuous||map.sections.Length!=10||map.unitRoots.Length!=9||gates.Length!=19||sessions.Length!=1||radios.Length!=1)errors.Add("Invalid chapter structure: "+n);
                if(!string.IsNullOrEmpty(sessions[0].mirrorScene))errors.Add("Unexpected chapter subscene loading: "+n);
                foreach(var renderer in roots.SelectMany(g=>g.GetComponentsInChildren<Renderer>()).Where(r=>r.enabled))
                    if(renderer.sharedMaterials.Any(m=>!m||!m.shader))errors.Add("Missing visible material: "+n+" "+renderer.name);
                foreach(var section in map.sections.Take(9))if(section.GetComponentsInChildren<ShiftRadio>(true).Length>0)errors.Add("Radio inside exercise: "+section.levelId);
                if(n<5&&radios[0].targetScene!=ShiftChapterAssembly.ChapterPath(n+1))errors.Add("Incorrect chapter radio target: "+n);
                if(n==5&&!radios[0].ending)errors.Add("Final chapter has no ending radio");
                foreach(var p in portals.Where(p=>!p.ordinaryMirror))
                {
                    var key=string.IsNullOrEmpty(p.previewTargetId)?p.stableId:p.previewTargetId;
                    if(!portals.Any(q=>q!=p&&!q.ordinaryMirror&&q.stableId==key&&q.worldId!=p.worldId))errors.Add("Missing embedded mirror partner: "+n+" "+p.stableId);
                }
                foreach(var route in routes)
                {
                    bool failed=false;
                    for(int i=1;i<route.points.Length;i++)
                    {
                        int steps=Mathf.CeilToInt(Vector3.Distance(route.points[i-1],route.points[i])/.15f);
                        for(int k=0;k<=steps;k++)
                        {
                            var foot=Vector3.Lerp(route.points[i-1],route.points[i],(float)k/Mathf.Max(1,steps))+Vector3.up*.02f;
                            checkedPoints++;
                            if(!WalkClear(player,foot)||!player.HasGround(foot,1))
                            {
                                if(!failed)errors.Add("Connector obstruction: "+n+" "+route.name+" at "+foot);
                                failed=true;
                            }
                        }
                    }
                }
                samples+=checkedPoints;
                lines.Add(n+"\t9\t"+gates.Length+"\t"+radios.Length+"\t"+routes.Length+"\t"+checkedPoints+"\t"+spawn+"\t"+(errors.Count==before?"PASS":"FAIL"));
            }
            File.WriteAllLines(Review+"/continuous-validation.tsv",lines);
            File.WriteAllLines(Review+"/continuous-validation-result.txt",new[]{"Chapters: 5", "Continuous exercise boundaries: 40", "Chapter end connections: 5", "Walking samples: "+samples,"Errors: "+errors.Count}.Concat(errors));
            EditorSceneManager.OpenScene(ShiftChapterAssembly.ChapterPath(1));return File.ReadAllText(Review+"/continuous-validation-result.txt");
        }
        static bool WalkClear(ShiftPlayer player,Vector3 foot)
        {
            foreach(var c in Physics.OverlapCapsule(foot+Vector3.up*.26f,foot+Vector3.up*1.56f,.24f,~0,QueryTriggerInteraction.Ignore))
            {
                if(c.transform.IsChildOf(player.transform))continue;
                var portal=c.GetComponentInParent<ShiftPortal>();
                if(portal&&portal.stableId.EndsWith(":Return")&&portal.screen&&c.transform==portal.screen.transform)continue;
                return false;
            }
            return true;
        }
    }
}
#endif
