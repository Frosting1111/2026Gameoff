#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine.SceneManagement;
using Shift.Gameplay;
using Shift.Art;

namespace Shift.Integration
{
    [InitializeOnLoad]
    public static class ShiftChapterAssembly
    {
        public const string Output = "Assets/Shift/ChapterMaps";
        const string Review = "ArtSource/ChapterAssembly";
        const string Props = "Assets/TripoModels/Corrected/Prefabs";
        static readonly string[] Titles = { "比例_物件成为建筑", "色界_房间重新相邻", "镜界_同址的另一侧", "视界_观察与承重", "综合_把诊室变成一条路" };
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static readonly List<string> rows = new List<string>();
        static Queue<string> queue;
        static int chapterToBuild, completed;
        static string phase = "idle", failure = "";
        static bool working;
        static Transform dressing, gameplay;
        static string id, world;
        static Material cream, teal, salmon, metal;
        static string[] scenes;
        [Serializable] class Status { public string phase, failure; public int completed, remaining; }
        static ShiftChapterAssembly() { EditorApplication.update += Tick; }

        [MenuItem("Shift/五个大关卡/制作五章地图并布置全部模型")]
        public static void StartAll()
        {
            if (queue != null || chapterToBuild > 0) throw new InvalidOperationException("Chapter assembly is running");
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Exit Play Mode first");
            EditorSceneManager.SaveOpenScenes();
            Directory.CreateDirectory(Review); Directory.CreateDirectory(Output);
            scenes = Directory.GetFiles("Assets/Shift/Maps", "*.unity", SearchOption.AllDirectories).Select(p => p.Replace('\\', '/')).OrderBy(p => p).ToArray();
            if (scenes.Length != 66) throw new Exception("Expected 66 supplied world scenes, found " + scenes.Length);
            prefabs.Clear();
            foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { Props }).Select(AssetDatabase.GUIDToAssetPath))
                prefabs[Path.GetFileNameWithoutExtension(path)] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            if (prefabs.Count < 44) throw new Exception("Corrected prop library is incomplete");
            cream = AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Cream_Plaster.mat");
            teal = AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Teal.mat");
            salmon = AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Salmon.mat");
            metal = AssetDatabase.LoadAssetAtPath<Material>("Assets/TripoModels/Corrected/Materials/Metal.mat");
            rows.Clear(); rows.Add("scene\tworld\tprop\trole\tx\ty\tz"); completed = 0; failure = "";
            queue = new Queue<string>(scenes); phase = "dressing"; WriteStatus();
        }
        public static string GetStatus() { return File.Exists(Review + "/status.json") ? File.ReadAllText(Review + "/status.json") : phase; }
        static void WriteStatus()
        {
            File.WriteAllText(Review + "/status.json", JsonUtility.ToJson(new Status { phase = phase, failure = failure, completed = completed, remaining = phase == "complete" || phase == "failed" ? 0 : queue == null ? Math.Max(0, 6 - chapterToBuild) : queue.Count }, true));
            File.WriteAllLines(Review + "/placements.tsv", rows, Encoding.UTF8);
        }
        static void Tick()
        {
            if (working || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode || (queue == null && chapterToBuild == 0)) return;
            working = true;
            try
            {
                if (queue != null && queue.Count > 0) { Dress(queue.Dequeue()); completed++; }
                else if (queue != null) { queue = null; chapterToBuild = 1; phase = "chapters"; AssetDatabase.SaveAssets(); }
                else if (chapterToBuild <= 5) { BuildChapter(chapterToBuild++); }
                else
                {
                    phase = "complete"; chapterToBuild = 0; RegisterMaps(); AssetDatabase.SaveAssets();
                    EditorSceneManager.OpenScene(ChapterPath(1));
                    Debug.Log("SHIFT_CHAPTER_ASSEMBLY_COMPLETE: five continuous chapters; radios only at chapter boundaries.");
                }
                WriteStatus();
            }
            catch (Exception e) { failure = e.ToString(); phase = "failed"; queue = null; chapterToBuild = 0; WriteStatus(); Debug.LogException(e); }
            finally { working = false; }
        }
        static GameObject Prop(string key, Transform parent, Vector3 p, float yaw = 0)
        {
            GameObject asset;
            if (!prefabs.TryGetValue(key, out asset)) asset = prefabs.Where(k => k.Key.StartsWith(key + "_")).OrderBy(k => k.Key.Length).First().Value;
            var go = (GameObject)PrefabUtility.InstantiatePrefab(asset, parent);
            go.transform.localPosition = p; go.transform.localRotation = Quaternion.Euler(0, yaw, 0);
            // Optical behaviour is provided by the existing level's portal component.
            foreach (var m in go.GetComponentsInChildren<TripoMirrorSurface>(true)) m.enabled = false;
            foreach (var m in go.GetComponentsInChildren<ShiftPortal>(true)) m.enabled = false;
            rows.Add(id + "\t" + world + "\t" + go.GetComponent<TripoModelInfo>().propId + "\t" + parent.name + "\t" + go.transform.position.x.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "\t" + go.transform.position.y.ToString("F3", System.Globalization.CultureInfo.InvariantCulture) + "\t" + go.transform.position.z.ToString("F3", System.Globalization.CultureInfo.InvariantCulture));
            return go;
        }
        static void HideProxy(Transform root)
        {
            foreach (var r in root.GetComponentsInChildren<Renderer>(true)) r.enabled = false;
            foreach (var c in root.GetComponentsInChildren<Collider>(true)) c.enabled = false;
        }
        static Bounds LocalBounds(GameObject root, Transform relative, bool includeHidden = false)
        {
            bool first = true; Bounds b = new Bounds();
            foreach (var f in root.GetComponentsInChildren<MeshFilter>(true))
            {
                var r = f.GetComponent<Renderer>(); if (!r || (!r.enabled && !includeHidden) || !f.sharedMesh) continue;
                var bb = f.sharedMesh.bounds;
                for (int i = 0; i < 8; i++)
                {
                    var v = bb.center + Vector3.Scale(bb.extents, new Vector3((i & 1) == 0 ? -1 : 1, (i & 2) == 0 ? -1 : 1, (i & 4) == 0 ? -1 : 1));
                    v = relative.InverseTransformPoint(f.transform.TransformPoint(v));
                    if (first) { b = new Bounds(v, Vector3.zero); first = false; } else b.Encapsulate(v);
                }
            }
            return b;
        }
        static GameObject ReplaceSolid(Transform host, string key, Vector3 size, float yaw = 0)
        {
            if (host.GetComponentsInChildren<TripoModelInfo>(true).Length > 0) return host.GetComponentInChildren<TripoModelInfo>(true).gameObject;
            HideProxy(host);
            var g = Prop(key, host, Vector3.zero, yaw);
            var b = LocalBounds(g, host);
            g.transform.localScale = Vector3.Scale(g.transform.localScale, new Vector3(size.x / b.size.x, size.y / b.size.y, size.z / b.size.z));
            b = LocalBounds(g, host); g.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            var movable = host.GetComponent<ShiftMovable>();
            if (movable)
            {
                var grip = g.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.EndsWith("_Grip") && t.GetComponent<Renderer>());
                if (grip) movable.localGrip = host.InverseTransformPoint(grip.position);
            }
            return g;
        }
        static Transform Find(string name) { return gameplay.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name == name); }
        static void Solid(string name, string key, Vector3 size, float yaw = 0) { var t = Find(name); if (t) ReplaceSolid(t, key, size, yaw); }
        static void Dress(string path)
        {
            var scene = EditorSceneManager.OpenScene(path, OpenSceneMode.Single);
            var stem = Path.GetFileNameWithoutExtension(path); id = stem.Substring(0, 4); world = stem.EndsWith("_M") ? "M" : "R";
            gameplay = scene.GetRootGameObjects().First(g => g.name == "_SHIFT_Gameplay").transform;
            var old = scene.GetRootGameObjects().FirstOrDefault(g => g.name == "_SHIFT_PropDressing"); if (old) UnityEngine.Object.DestroyImmediate(old);
            dressing = new GameObject("_SHIFT_PropDressing").transform;
            Mechanisms(); Radios(); Furnish(); Lights(scene);ShiftDoorwayFurnitureRepair.Clear(scene);
            foreach (var eye in gameplay.GetComponentsInChildren<Camera>(true)) eye.cullingMask = -1;
            Physics.SyncTransforms();
            var player = gameplay.GetComponentInChildren<ShiftPlayer>();
            if (player && (!player.CanOccupy(player.transform.position, 1) || !player.HasGround(player.transform.position, 1)))
                throw new Exception("Dressing obstructs player spawn: " + path + " at " + player.transform.position);
            var info = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<TripoModelInfo>(true)).ToArray();
            if (info.Length == 0) throw new Exception("No dressed props in " + path);
            EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
        }
        static void Mechanisms()
        {
            switch (id)
            {
                case "1-02": Solid("StairSample", "P12", new Vector3(.9f, .6f, .7f), 90); break;
                case "1-03": Solid("SectionCabinet", "P14", new Vector3(1.4f, 1.4f, 1.2f)); break;
                case "1-04": Solid("TransportCabinet", "P15", new Vector3(1.5f, 1.8f, 1.1f)); break;
                case "1-05": Solid("CornerBench", "P13", new Vector3(1.2f, 1.2f, 2.4f)); break;
                case "1-06": Solid("MovingDisplayCabin", "P19_1-06_诊室4.8x3.8x3.4", new Vector3(4.8f, 3.4f, 3.8f)); break;
                case "1-07": Solid("ZCorridor", "P16", new Vector3(.8f, .8f, 1.6f), 90); break;
                case "1-08": Solid("LowerHouse", "P17", new Vector3(2, .75f, 1.5f)); Solid("UpperHouse", "P18", new Vector3(4, 3, 3)); break;
                case "1-09": Solid("MovingClinic", "P19", new Vector3(5, 3.4f, 4)); Solid("ClinicStairSample", "P12", new Vector3(.9f, .6f, .7f), 90); break;
                case "4-03": case "4-09":
                    var bench = Find("ExcludedBench"); if (bench) ReplaceSolid(bench, "P11", new Vector3(1.2f, .35f, 4.2f), 90);
                    break;
            }
            foreach (var screen in gameplay.GetComponentsInChildren<ShiftMovable>(true).Where(m => m.name.Contains("SolidScreen") || m.name.Contains("Pinhole") || m.name == "PavilionFrame").ToArray())
                ReplaceSolid(screen.transform, screen.name.Contains("SolidScreen") ? "P07" : "P08", new Vector3(3, 2.5f, .08f));
            foreach (var shutter in gameplay.GetComponentsInChildren<ShiftMovable>(true).Where(m => !m.GetComponent<ShiftPortal>() && (m.name.Contains("Shutter") || m.name.Contains("OrdinaryMirrorOrShutter"))).ToArray())
            {
                var b = LocalBounds(shutter.gameObject, shutter.transform); if (b.size.magnitude < .1f) continue;
                // Keep the exact window slot and travel volume; the library panel supplies the finish.
                ReplaceSolid(shutter.transform, "P10", b.size, b.size.x < b.size.z ? 90 : 0);
            }
            foreach (var portal in gameplay.GetComponentsInChildren<ShiftPortal>(true).Where(p => p.enabled).ToArray()) Mirror(portal);
            var model = Find("ClinicModel");
            if (model && !model.GetComponentsInChildren<TripoModelInfo>(true).Any(p => p.propId == "P20"))
            {
                // Embedded portal and color membranes retain their authoritative transforms.
                var nested = model.GetComponentsInChildren<ShiftPortal>(true).Where(p => p.enabled).Select(p => p.transform).ToArray();
                foreach (Transform t in model) if (!nested.Any(p => p == t || p.IsChildOf(t)) && !t.GetComponentInChildren<ShiftSeam>()) HideProxy(t);
                var g = Prop(id == "5-01" ? "P20_5-01_双膜无镜坡道屋" : "P20", model, Vector3.zero);
                g.transform.localScale *= 4;
                foreach (var p in g.GetComponentsInChildren<ShiftPortal>(true)) p.enabled = false;
                foreach (var c in g.GetComponentsInChildren<Collider>(true)) if (c.name.StartsWith("MEMBRANE_") || c.name.StartsWith("MIRROR_")) c.enabled = false;
                foreach (var r in g.GetComponentsInChildren<Renderer>(true)) if (r.name.StartsWith("MEMBRANE_") || r.name.StartsWith("MIRROR_")) r.enabled = false;
                var b = LocalBounds(g, model); g.transform.localPosition -= new Vector3(b.center.x, b.min.y, b.center.z);
            }
            foreach (var handle in gameplay.GetComponentsInChildren<ShiftBridgeHandle>(true))
            {
                if (handle.GetComponentInChildren<TripoModelInfo>()) continue;
                Prop("P24", handle.transform, new Vector3(.35f, 1, 0));
                Prop("P24", handle.transform, new Vector3(.35f, .2f, 0));
            }
            foreach (var rail in gameplay.GetComponentsInChildren<ShiftMovable>(true).Where(m => m.name.Contains("Cabin") && !m.GetComponentInChildren<TripoModelInfo>()).ToArray())
            { Prop("P24", rail.transform, new Vector3(0, 1.05f, -.1f)); }
            var picture = gameplay.GetComponentInChildren<ShiftPicture>(true);
            if (picture && !picture.GetComponentInChildren<TripoModelInfo>())
            {
                picture.GetComponent<Renderer>().enabled = false;
                var frame = Prop("P22", picture.transform, Vector3.zero);
                // Existing picture root is a scaled cube. Undo that scale for the finished frame.
                var s = picture.transform.lossyScale; frame.transform.localScale = new Vector3(.8f / s.x, .8f / s.y, .8f / s.z);
                frame.transform.position = picture.transform.position - Vector3.up * .32f;
                Prop("P21", dressing, picture.tray.position);
            }
            var exhibit = Find("BoltedExhibitModel");
            if (exhibit) ReplaceSolid(exhibit, "P20", new Vector3(1, .75f, .75f));
        }
        static void Mirror(ShiftPortal portal)
        {
            var existing = portal.GetComponentInChildren<TripoModelInfo>(true);
            if (existing) { FitMirror(existing.gameObject, portal); return; }
            string key = portal.ordinaryMirror ? "P06" : id == "3-08" ? "P05" : (id == "3-03" || id == "3-05") ? "P03" : (id == "3-02" || id == "3-07") ? "P04" : "P02";
            foreach (var r in portal.GetComponentsInChildren<Renderer>(true)) if (r != portal.screen) r.enabled = false;
            foreach (var c in portal.GetComponentsInChildren<Collider>(true)) if (c.transform != portal.screen.transform) c.enabled = false;
            var go = Prop(key, portal.transform, Vector3.zero);
            FitMirror(go, portal);
        }
        static void FitMirror(GameObject go, ShiftPortal portal)
        {
            go.transform.localScale = Vector3.one; go.transform.localRotation = Quaternion.identity; go.transform.localPosition = Vector3.zero;
            var face = go.GetComponentsInChildren<Renderer>(true).FirstOrDefault(r => r.name.StartsWith("MIRROR_"));
            if (face)
            {
                var b = LocalBounds(face.gameObject, portal.transform, true);
                go.transform.localScale = new Vector3(portal.aperture.x / b.size.x, portal.aperture.y / b.size.y, 1);
                go.transform.position += portal.Plane.position - face.bounds.center;
                face.enabled = false;
            }
            foreach (var c in go.GetComponentsInChildren<Collider>(true)) if (c.name.StartsWith("MIRROR_")) c.enabled = false;
        }
        static void Radios()
        {
            foreach (var radio in gameplay.GetComponentsInChildren<ShiftRadio>(true))
            {
                var old = Find("RadioPedestal");
                var floor = old ? old.position - Vector3.up * .36f : radio.transform.position - Vector3.up * .505f;
                if (old) HideProxy(old);
                bool hasModel = radio.GetComponentInChildren<TripoModelInfo>(true);
                if (!hasModel) foreach (Transform t in radio.transform) HideProxy(t);
                bool clinic = id == "C-00" || id == "C-50";
                if (clinic) radio.transform.position = new Vector3(1.75f, .755f, 3.45f);
                else { Prop("P30", dressing, floor); radio.transform.position = floor + Vector3.up * .505f; }
                var go = hasModel ? radio.GetComponentInChildren<TripoModelInfo>(true).gameObject : Prop("P01", radio.transform, Vector3.zero);
                radio.SwitchPivot = go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t => t.name.StartsWith("PIVOT_Knob") && t.GetComponent<Renderer>() && t.GetComponent<Renderer>().enabled);
                radio.Indicator = go.GetComponentsInChildren<Renderer>(true).FirstOrDefault(t => t.enabled && t.name.Contains("Indicator"));
                // A shallow tray marks the no-inventory boundary without narrowing the doorway.
                if (!clinic) Prop("P21", dressing, floor + new Vector3(0, .006f, -.48f));
            }
        }
        static void Furnish()
        {
            if (id == "C-00" || id == "C-50")
            {
                foreach (var t in gameplay.GetComponentsInChildren<Transform>(true).Where(t => t.name.StartsWith("FixedFurnitureCoordinate_")).ToArray()) HideProxy(t);
                Prop("P25", dressing, new Vector3(1.25f, 0, 3.35f));
                Prop("P26", dressing, new Vector3(1.25f, 0, 4.15f), -90);
                Prop("P27", dressing, new Vector3(2.8f, 0, 2.9f), -105);
                Prop("P27", dressing, new Vector3(4.2f, 0, 2.9f), -75);
                Prop("P30", dressing, new Vector3(3.5f, 0, 3.3f));
                Prop("P21", dressing, new Vector3(3.5f, .505f, 3.3f));
                Prop("P34", dressing, new Vector3(.7f, .755f, 3.5f));
                Prop("P39", dressing, new Vector3(1.65f, .755f, 3.04f));
                Prop("P40", dressing, new Vector3(1.08f, .755f, 3.18f));
                Prop("P31", dressing, new Vector3(5.1f, 0, 4.45f));
                Prop("P41", dressing, new Vector3(5.1f, .805f, 4.45f));
                Prop("P37", dressing, new Vector3(5.4f, 0, 1));
                Prop("P23", dressing, new Vector3(.125f, 1.5f, 2.7f), -90);
                return;
            }
            if (id == "2-02")
            {
                foreach (float z in new[] { 2f, 6.2f })
                {
                    Prop("P27", dressing, new Vector3(3.35f, 0, z));
                    Prop("P30", dressing, new Vector3(.5f, 0, z));
                    Prop("P38", dressing, new Vector3(.5f, .505f, z));
                    Prop("P35", dressing, new Vector3(.42f, 0, z + .95f));
                    Prop("P42", dressing, new Vector3(2, .006f, z), 90);
                    Prop("P23", dressing, new Vector3(3.86f, 1.3f, z), 90);
                }
            }
            if (id == "4-01")
            {
                // These are in the treatment bay beyond the real glass, outside the crossing line.
                Prop("P31", dressing, new Vector3(5.15f, 0, 4.95f));
                Prop("P41", dressing, new Vector3(5.15f, .805f, 4.95f));
                Prop("P33", dressing, new Vector3(5.2f, 0, 1.75f));
            }
            if (id == "4-03") Prop("P09", dressing, new Vector3(5.7f, 0, 2.1f), 90);
            if (id.StartsWith("C-") && id != "C-00" && id != "C-50")
            {
                Prop("P29", dressing, new Vector3(1.6f, 0, .55f));
                Prop("P37", dressing, new Vector3(.5f, 0, .5f));
                Prop("P23", dressing, new Vector3(2.9f, 1.45f, .12f), 180);
                if (id == "C-45") { Prop("P28", dressing, new Vector3(8.7f, 0, 2.4f)); Prop("P32", dressing, new Vector3(5, 0, 4)); }
                if (id == "C-34")
                {
                    var mirror = Prop("P06", dressing, new Vector3(.17f, 0, 2.5f), -90);
                    foreach (var m in mirror.GetComponentsInChildren<TripoMirrorSurface>(true)) m.enabled = true;
                }
            }
            // The sample is on a flush recessed display base; this cannot become an extra step.
            if (id == "1-02" || id == "1-03" || id == "1-04")
            {
                var sample = gameplay.GetComponentsInChildren<ShiftMovable>(true).FirstOrDefault(m => m.name.Contains("Sample") || m.name.Contains("Cabinet"));
                if (sample) { var g = Prop("P32", dressing, sample.transform.position - Vector3.up * .73f); foreach (var c in g.GetComponentsInChildren<Collider>()) c.enabled = false; }
            }
        }
        static void Lights(Scene scene)
        {
            var ceilings = scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<Transform>(true)).Where(t => t.name.StartsWith("03_Ceilings")).ToArray();
            var panels = ceilings.SelectMany(t => t.GetComponentsInChildren<Renderer>()).Where(r => !r.name.StartsWith("ART_") && r.enabled).Take(6).ToArray();
            foreach (var panel in panels)
            {
                var b = panel.bounds; if (b.size.x < 1.5f || b.size.z < 1.5f) continue;
                Prop("P36", dressing, new Vector3(b.center.x, b.min.y - .06f, b.center.z));
            }
            // All chapters receive a library light even where ceilings use a bespoke mesh.
            if (!dressing.GetComponentsInChildren<TripoModelInfo>().Any(p => p.propId == "P36"))
            {
                var p = gameplay.Find("Spawn"); if (p) Prop("P36", dressing, p.position + new Vector3(0, id.StartsWith("1-") ? 3.8f : 2.3f, 1.2f));
            }
        }
        public static string ChapterPath(int chapter) { return Output + "/Chapter" + chapter.ToString("00") + "_" + Titles[chapter - 1] + ".unity"; }
        static GameObject Cube(string name, Transform parent, Vector3 p, Vector3 size, Material material)
        {
            var g = GameObject.CreatePrimitive(PrimitiveType.Cube); g.name = name; g.transform.SetParent(parent, false); g.transform.localPosition = p; g.transform.localScale = size; g.GetComponent<Renderer>().sharedMaterial = material; return g;
        }
        static void Label(string value, Transform parent, Vector3 p, int size = 70)
        {
            // Scene signs are supplied by the future UI layer.

        }
        static void BuildChapter(int chapter) { ShiftContinuousChapterBuilder.BuildChapter(chapter); }
        static void RegisterMaps()
        {
            ShiftContinuousChapterBuilder.FinalizeBuild();
        }
        [MenuItem("Shift/五个大关卡/打开第一章总地图")]
        public static void OpenFirst() { EditorSceneManager.OpenScene(ChapterPath(1)); }
        [MenuItem("Shift/五个大关卡/打开第二章总地图")]
        public static void OpenSecond() { EditorSceneManager.OpenScene(ChapterPath(2)); }
        [MenuItem("Shift/五个大关卡/打开第三章总地图")]
        public static void OpenThird() { EditorSceneManager.OpenScene(ChapterPath(3)); }
        [MenuItem("Shift/五个大关卡/打开第四章总地图")]
        public static void OpenFourth() { EditorSceneManager.OpenScene(ChapterPath(4)); }
        [MenuItem("Shift/五个大关卡/打开第五章总地图")]
        public static void OpenFifth() { EditorSceneManager.OpenScene(ChapterPath(5)); }
    }
}
#endif
