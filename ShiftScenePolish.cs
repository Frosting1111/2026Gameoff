#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering.Universal;
using UnityEngine.SceneManagement;
using Shift.Art;
using Shift.Gameplay;
using Motion = Shift.Gameplay.Motion;

namespace Shift.Integration
{
    // Conservative dressing: fixed floors only, with gameplay volumes and doorway approaches reserved.
    public static class ShiftScenePolish
    {
        const string Review = "ArtSource/PolishReview";
        const string GroupName = "_SHIFT_ExtraDecor";
        static readonly List<string> report = new List<string>();
        static readonly Dictionary<string, GameObject> prefabs = new Dictionary<string, GameObject>();
        static string original, backup;
        static Queue<string> pending;
        static int added, duplicates, cleaned, scenes;
        static bool busy;

        static bool Controlled(Component c) => c.GetComponentInParent<ShiftMovable>() || c.GetComponentInParent<ShiftObserved>() ||
            c.GetComponentInParent<ShiftPortal>() || c.GetComponentInParent<ShiftSeam>() || c.GetComponentInParent<ShiftMechanismHandle>() || c.GetComponentInParent<ShiftBridgeHandle>();
        static T[] All<T>(Scene scene) where T : Component => scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<T>(true)).ToArray();
        static Bounds BoundsOf(GameObject g)
        {
            var renderers = g.GetComponentsInChildren<Renderer>().Where(r => r.enabled).ToArray();
            if (renderers.Length == 0) return new Bounds(g.transform.position, Vector3.zero);
            var b = renderers[0].bounds; foreach (var r in renderers.Skip(1)) b.Encapsulate(r.bounds); return b;
        }
        static bool Opaque(Renderer r) => r.sharedMaterials.All(m => m && m.renderQueue < 2450);
        static string BoundsKey(MeshRenderer r)
        {
            var b = r.bounds;
            return Vector3Int.RoundToInt(b.center * 1000) + "/" + Vector3Int.RoundToInt(b.size * 1000) + "/" + r.GetComponent<MeshFilter>().sharedMesh.vertexCount;
        }
        static string GeometryKey(MeshRenderer r)
        {
            var mesh = r.GetComponent<MeshFilter>().sharedMesh;
            if (!mesh.isReadable) return null;
            return string.Join(";", mesh.vertices.Select(v => Vector3Int.RoundToInt(r.transform.TransformPoint(v) * 1000))
                .OrderBy(v => v.x).ThenBy(v => v.y).ThenBy(v => v.z).Select(v => v.ToString()));
        }
        public static int RemoveCoincidentDraws(Scene scene)
        {
            int count = 0;
            var candidates = All<MeshRenderer>(scene).Where(r => r.enabled && r.gameObject.activeInHierarchy && !Controlled(r) && Opaque(r) &&
                r.GetComponent<MeshFilter>() && r.GetComponent<MeshFilter>().sharedMesh);
            foreach (var group in candidates.GroupBy(BoundsKey).Where(g => g.Count() > 1))
            {
                var seen = new HashSet<string>();
                // Prefer finished artwork over a coincident whitebox surface, irrespective of material or mesh asset name.
                foreach (var r in group.OrderByDescending(r => r.transform.GetComponentsInParent<Transform>().Any(t => t.name.Contains("Art"))))
                {
                    string key = GeometryKey(r); if (key == null || seen.Add(key)) continue;
                    r.enabled = false; count++;
                    report.Add("DUPLICATE_DRAW\t" + scene.path + "\t" + r.name + "\t" + r.bounds.center);
                }
            }
            return count;
        }
        static int CleanMirrors(Scene scene)
        {
            int count = 0;
            foreach (var portal in All<ShiftPortal>(scene).Where(p => p.enabled && !string.IsNullOrEmpty(p.stableId)))
            {
                foreach (var child in portal.GetComponentsInChildren<ShiftPortal>(true))
                    if (child != portal && child.enabled && string.IsNullOrEmpty(child.stableId)) { child.enabled = false; count++; }
                foreach (var child in portal.GetComponentsInChildren<TripoMirrorSurface>(true))
                    if (child.enabled) { child.enabled = false; count++; }
                foreach (var r in portal.GetComponentsInChildren<Renderer>(true))
                    if (r != portal.screen && r.name.StartsWith("MIRROR_") && r.enabled) { r.enabled = false; count++; }
            }
            return count;
        }
        static IEnumerable<Bounds> Reserved(Transform root)
        {
            foreach (var m in root.GetComponentsInChildren<ShiftMovable>(true))
            {
                var b = m.Bounds;
                if (m.motion == Motion.Rail) { var a = b; a.center += m.railStart - m.transform.position; b.Encapsulate(a); a.center += m.railEnd - m.railStart; b.Encapsulate(a); }
                if (m.motion == Motion.Hinge || m.allowRailRotation) b.Expand(new Vector3(b.size.magnitude, 0, b.size.magnitude));
                b.Expand(1.2f); yield return b;
            }
            foreach (var portal in root.GetComponentsInChildren<ShiftPortal>(true).Where(p => p.enabled && p.screen))
            {
                var b = portal.screen.bounds;
                b.Expand(Vector3.one * 1.2f + new Vector3(Mathf.Abs(portal.Plane.forward.x), 0, Mathf.Abs(portal.Plane.forward.z)) * 3.6f);
                yield return b;
            }
            foreach (var t in root.GetComponentsInChildren<Transform>(true).Where(t => t.GetComponent<ShiftMechanismHandle>() || t.GetComponent<ShiftBridgeHandle>() || t.GetComponent<ShiftRadio>() || t.GetComponent<ShiftLevelExit>() || t.GetComponent<ShiftCheckpoint>()))
                yield return new Bounds(t.position + Vector3.up * .6f, new Vector3(2.1f, 2.5f, 2.1f));
        }
        static float SegmentDistance(Vector3 p, Vector3 a, Vector3 b)
        {
            p.y = a.y = b.y = 0; var d = b - a;
            return Vector3.Distance(p, a + d * Mathf.Clamp01(Vector3.Dot(p - a, d) / Mathf.Max(.001f, d.sqrMagnitude)));
        }
        static bool Fits(GameObject g, Collider floor, Bounds[] reserved, ShiftDoorwayFurnitureRepair.Door[] doors, Vector3 entry, Vector3 exit)
        {
            var b = BoundsOf(g); var padding = b; padding.Expand(new Vector3(.2f, .03f, .2f));
            if (reserved.Any(r => r.Intersects(padding)) || doors.Any(d => ShiftDoorwayFurnitureRepair.Blocks(d, padding))) return false;
            if (SegmentDistance(b.center, entry, exit) < .9f + Mathf.Max(b.extents.x, b.extents.z)) return false;
            foreach (var c in Physics.OverlapBox(padding.center, padding.extents, Quaternion.identity, ~0, QueryTriggerInteraction.Ignore))
                if (c != floor && !c.transform.IsChildOf(g.transform) && !c.GetComponentInParent<ShiftPlayer>()) return false;
            // Verify the full footprint, not just the origin, is supported by permanent floor.
            foreach (float x in new[] { -.9f, .9f }) foreach (float z in new[] { -.9f, .9f })
            {
                var p = new Vector3(b.center.x + x * b.extents.x, b.min.y + .12f, b.center.z + z * b.extents.z);
                if (!floor.Raycast(new Ray(p, Vector3.down), out var hit, .2f) || hit.normal.y < .95f) return false;
            }
            return true;
        }
        static int Dress(Transform root, Vector3 entry, Vector3 exit, int limit)
        {
            if (root.Find(GroupName)) return 0;
            var reserved = Reserved(root).ToArray();
            var doors = ShiftDoorwayFurnitureRepair.Doors(new[] { root });
            var floors = root.GetComponentsInChildren<BoxCollider>(true).Where(c => c.enabled && c.gameObject.activeInHierarchy && !c.isTrigger &&
                !Controlled(c) && !c.GetComponentInParent<TripoModelInfo>() && c.bounds.size.y < .5f && c.bounds.size.x >= 3 && c.bounds.size.z >= 3 &&
                Mathf.Abs(c.bounds.max.y - entry.y) < .3f && Mathf.Abs(c.bounds.center.x - entry.x) < 40).OrderByDescending(c => c.bounds.size.x * c.bounds.size.z).ToArray();
            var group = new GameObject(GroupName).transform; group.SetParent(root, false);
            int placed = 0;
            foreach (var floor in floors)
            {
                var b = floor.bounds;
                var positions = new List<Vector3>();
                foreach (float offset in new[] { .8f, 1.5f, 2.3f }) foreach (int x in new[] { -1, 1 }) foreach (int z in new[] { -1, 1 })
                    positions.Add(new Vector3(b.center.x + x * (b.extents.x - offset), b.max.y, b.center.z + z * (b.extents.z - offset)));
                foreach (var position in positions)
                {
                    if (placed >= limit) break;
                    string id = new[] { "P37", "P27", "P30", "P29", "P37", "P27", "P30", "P37" }[placed % 8];
                    var g = (GameObject)PrefabUtility.InstantiatePrefab(prefabs[id], group);
                    g.name = "Decor_" + id + "_" + placed;
                    var direction = b.center - position; direction.y = 0;
                    g.transform.SetPositionAndRotation(position, direction.sqrMagnitude > .01f ? Quaternion.LookRotation(direction) : Quaternion.identity);
                    var visual = BoundsOf(g); g.transform.position += Vector3.up * (b.max.y + .008f - visual.min.y);
                    Physics.SyncTransforms();
                    if (!Fits(g, floor, reserved, doors, entry, exit)) { UnityEngine.Object.DestroyImmediate(g); continue; }
                    placed++;
                    report.Add("DECOR\t" + root.gameObject.scene.path + "\t" + root.name + "\t" + id + "\t" + g.transform.position);
                }
                if (placed >= limit) break;
            }
            if (placed == 0) UnityEngine.Object.DestroyImmediate(group.gameObject);
            return placed;
        }
        static int DressScene(Scene scene)
        {
            var sections = All<ShiftChapterSection>(scene); int count = 0;
            if (sections.Length > 0)
            {
                foreach (var section in sections.Where(s => s.restArea || s.levelId.StartsWith("3-")))
                    count += Dress(section.transform, section.entry.position, section.exit.position, section.restArea ? 8 : 2);
            }
            else if (!scene.path.EndsWith("_M.unity"))
            {
                var id = Path.GetFileName(scene.path).Substring(0, 4);
                if (id.StartsWith("C-") || id.StartsWith("3-"))
                {
                    var session = All<ShiftSession>(scene).FirstOrDefault();
                    var root = new GameObject("_SHIFT_DecorLayout").transform;
                    // A temporary common parent lets the same clearance rules inspect the whole supplied scene.
                    var roots = scene.GetRootGameObjects().Where(g => g != root.gameObject).ToArray();
                    foreach (var item in roots) item.transform.SetParent(root, true);
                    Vector3 entry = session && session.spawn ? session.spawn.position : Vector3.zero;
                    Vector3 exit = All<ShiftRadio>(scene).FirstOrDefault()?.transform.position ?? entry + Vector3.forward * 6;
                    count = Dress(root, entry, exit, id.StartsWith("C-") ? 8 : 2);
                    foreach (var item in roots) item.transform.SetParent(null, true);
                    var decor = root.Find(GroupName); if (decor) decor.SetParent(null, true);
                    UnityEngine.Object.DestroyImmediate(root.gameObject);
                }
            }
            return count;
        }
        [MenuItem("Shift/Polish/Optimize mirrors and add safe decorations")]
        public static string StartAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode || pending != null) throw new InvalidOperationException("Requires idle edit mode");
            EditorSceneManager.SaveOpenScenes(); original = SceneManager.GetActiveScene().path;
            Directory.CreateDirectory(Review); backup = "Backups/Polish_" + DateTime.Now.ToString("yyyyMMdd_HHmmss"); Directory.CreateDirectory(backup);
            foreach (var path in AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/TripoModels/Corrected/Prefabs" }).Select(AssetDatabase.GUIDToAssetPath))
            {
                string id = Path.GetFileName(path).Substring(0, 3); if (!prefabs.ContainsKey(id)) prefabs[id] = AssetDatabase.LoadAssetAtPath<GameObject>(path);
            }
            report.Clear(); added = duplicates = cleaned = scenes = 0;
            pending = new Queue<string>(Directory.GetFiles("Assets/Shift/Maps", "*.unity", SearchOption.AllDirectories).Concat(Directory.GetFiles("Assets/Shift/ChapterMaps", "*.unity")).Select(p => p.Replace('\\', '/')));
            EditorApplication.update += Tick; Status("running"); return "Scene polish started; backups: " + backup;
        }
        static void Status(string phase)
        {
            File.WriteAllText(Review + "/status.json", Newtonsoft.Json.JsonConvert.SerializeObject(new { phase, scenes, added, duplicates, cleaned, remaining = pending?.Count ?? 0, backup }, Newtonsoft.Json.Formatting.Indented));
            File.WriteAllLines(Review + "/changes.tsv", report);
        }
        static void Tick()
        {
            if (busy || EditorApplication.isCompiling || EditorApplication.isUpdating || pending == null) return;
            busy = true;
            try
            {
                if (pending.Count == 0)
                {
                    pending = null; EditorApplication.update -= Tick; AssetDatabase.SaveAssets(); Status("complete");
                    if (!string.IsNullOrEmpty(original)) EditorSceneManager.OpenScene(original); return;
                }
                var path = pending.Dequeue(); var scene = EditorSceneManager.OpenScene(path);
                var destination = Path.Combine(backup, path.Substring("Assets/Shift/".Length)); Directory.CreateDirectory(Path.GetDirectoryName(destination)); File.Copy(path, destination, true);
                int n = CleanMirrors(scene), d = RemoveCoincidentDraws(scene), a = DressScene(scene);
                foreach (var player in All<ShiftPlayer>(scene).Where(p => p.eye))
                {
                    var data = player.eye.GetUniversalAdditionalCameraData(); data.renderPostProcessing = true;
                    data.antialiasing = AntialiasingMode.SubpixelMorphologicalAntiAliasing; data.antialiasingQuality = AntialiasingQuality.High;
                }
                cleaned += n; duplicates += d; added += a; scenes++;
                EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene); Status("running");
            }
            catch (Exception e) { pending = null; EditorApplication.update -= Tick; report.Add("ERROR\t" + e); Status("failed"); Debug.LogException(e); }
            finally { busy = false; }
        }
    }
}
#endif
