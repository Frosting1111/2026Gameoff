#if UNITY_EDITOR
using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;
using Shift.Art;
using Shift.Gameplay;

namespace Shift.Integration
{
    // Remove only the overlapping portions of coplanar opaque cuboid faces. Solid collision stays intact.
    public static class ShiftCoplanarRepair
    {
        sealed class Face
        {
            public MeshRenderer renderer;
            public int axis, sign;
            public float plane;
            public Rect rectangle;
            public Vector2 a, b, c, uvA, uvB, uvC;
            public readonly List<Rect> pieces = new List<Rect>();
            public Vector2 UV(Vector2 p)
            {
                var x = b - a; var y = c - a; var d = p - a;
                float det = x.x * y.y - x.y * y.x;
                return uvA + (uvB - uvA) * ((d.x * y.y - d.y * y.x) / det) + (uvC - uvA) * ((x.x * d.y - x.y * d.x) / det);
            }
        }
        static Vector2 Project(Vector3 p, int axis) => new Vector2(p[(axis + 1) % 3], p[(axis + 2) % 3]);
        static List<Face> Faces(MeshRenderer r)
        {
            var mf = r.GetComponent<MeshFilter>(); if (!mf || !mf.sharedMesh) return null;
            var mesh = mf.sharedMesh;
            if (!mesh.isReadable || mesh.vertexCount != 24 || mesh.subMeshCount != 1 || r.transform.localToWorldMatrix.determinant <= 0) return null;
            var vertices = mesh.vertices.Select(r.transform.TransformPoint).ToArray(); var bounds = r.bounds;
            if (vertices.Any(v => Enumerable.Range(0, 3).Any(k => Mathf.Min(Mathf.Abs(v[k] - bounds.min[k]), Mathf.Abs(v[k] - bounds.max[k])) > .0001f))) return null;
            var triangles = mesh.triangles; var uv = mesh.uv; if (uv.Length != vertices.Length) return null;
            var faces = new Dictionary<string, Face>();
            for (int i = 0; i < triangles.Length; i += 3)
            {
                int ia = triangles[i], ib = triangles[i + 1], ic = triangles[i + 2];
                var normal = Vector3.Cross(vertices[ib] - vertices[ia], vertices[ic] - vertices[ia]).normalized;
                int axis = Mathf.Abs(normal.x) > .99f ? 0 : Mathf.Abs(normal.y) > .99f ? 1 : Mathf.Abs(normal.z) > .99f ? 2 : -1;
                if (axis < 0) return null;
                int sign = normal[axis] > 0 ? 1 : -1; string key = axis + "/" + sign;
                if (faces.ContainsKey(key)) continue;
                var min = Project(bounds.min, axis); var max = Project(bounds.max, axis);
                var f = new Face { renderer = r, axis = axis, sign = sign, plane = vertices[ia][axis], rectangle = Rect.MinMaxRect(min.x, min.y, max.x, max.y),
                    a = Project(vertices[ia], axis), b = Project(vertices[ib], axis), c = Project(vertices[ic], axis), uvA = uv[ia], uvB = uv[ib], uvC = uv[ic] };
                f.pieces.Add(f.rectangle); faces.Add(key, f);
            }
            return faces.Count == 6 ? faces.Values.ToList() : null;
        }
        static void Subtract(Rect source, Rect cut, List<Rect> output)
        {
            float x0 = Mathf.Max(source.xMin, cut.xMin), x1 = Mathf.Min(source.xMax, cut.xMax);
            float y0 = Mathf.Max(source.yMin, cut.yMin), y1 = Mathf.Min(source.yMax, cut.yMax);
            if (x1 - x0 < .0001f || y1 - y0 < .0001f) { output.Add(source); return; }
            Add(output, source.xMin, source.yMin, x0, source.yMax); Add(output, x1, source.yMin, source.xMax, source.yMax);
            Add(output, x0, source.yMin, x1, y0); Add(output, x0, y1, x1, source.yMax);
        }
        static void Add(List<Rect> result, float x0, float y0, float x1, float y1)
        { if (x1 - x0 > .0001f && y1 - y0 > .0001f) result.Add(Rect.MinMaxRect(x0, y0, x1, y1)); }
        static void Save(MeshRenderer renderer, List<Face> faces)
        {
            var vertices = new List<Vector3>(); var uv = new List<Vector2>(); var triangles = new List<int>();
            foreach (var face in faces) foreach (var piece in face.pieces)
            {
                int first = vertices.Count;
                foreach (var p in new[] { new Vector2(piece.xMin, piece.yMin), new Vector2(piece.xMax, piece.yMin), new Vector2(piece.xMax, piece.yMax), new Vector2(piece.xMin, piece.yMax) })
                {
                    var world = Vector3.zero; world[face.axis] = face.plane; world[(face.axis + 1) % 3] = p.x; world[(face.axis + 2) % 3] = p.y;
                    vertices.Add(renderer.transform.InverseTransformPoint(world)); uv.Add(face.UV(p));
                }
                triangles.AddRange(face.sign > 0 ? new[] { first, first + 1, first + 2, first, first + 2, first + 3 } : new[] { first, first + 2, first + 1, first, first + 3, first + 2 });
            }
            var mesh = new Mesh { name = renderer.name + "_SeparatedFaces" }; mesh.SetVertices(vertices); mesh.SetUVs(0, uv); mesh.SetTriangles(triangles, 0);
            mesh.RecalculateNormals(); mesh.RecalculateTangents(); mesh.RecalculateBounds();
            const string folder = "Assets/Shift/Art/PolishMeshes"; Directory.CreateDirectory(folder);
            string key = renderer.gameObject.scene.path + "/" + string.Join("/", renderer.GetComponentsInParent<Transform>().Reverse().Select(t => t.name + "_" + t.GetSiblingIndex()));
            string path = folder + "/" + Hash128.Compute(key) + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if (existing) { EditorUtility.CopySerialized(mesh, existing); UnityEngine.Object.DestroyImmediate(mesh); mesh = existing; }
            else AssetDatabase.CreateAsset(mesh, path);
            renderer.GetComponent<MeshFilter>().sharedMesh = mesh;
        }
        public static int Apply(Scene scene, List<string> report)
        {
            var objects = new Dictionary<MeshRenderer, List<Face>>();
            foreach (var r in scene.GetRootGameObjects().SelectMany(g => g.GetComponentsInChildren<MeshRenderer>()))
            {
                if (!r.enabled || !r.gameObject.activeInHierarchy || r.GetComponentInParent<TripoModelInfo>() || r.GetComponentInParent<ShiftMovable>() || r.GetComponentInParent<ShiftObserved>() ||
                    r.GetComponentInParent<ShiftSeam>() || r.GetComponentInParent<ShiftPortal>() || r.sharedMaterials.Any(m => !m || m.renderQueue >= 2450)) continue;
                var faces = Faces(r); if (faces != null) objects.Add(r, faces);
            }
            var changed = new HashSet<MeshRenderer>(); int overlaps = 0;
            foreach (var group in objects.Values.SelectMany(f => f).GroupBy(f => f.axis + "/" + f.sign + "/" + Mathf.RoundToInt(f.plane * 1000)))
            {
                var previous = new List<Face>();
                foreach (var f in group.OrderBy(f => f.rectangle.width * f.rectangle.height))
                {
                    foreach (var other in previous)
                    {
                        if (Mathf.Abs(f.plane - other.plane) > .0005f || !f.rectangle.Overlaps(other.rectangle)) continue;
                        float area = f.pieces.Sum(p => p.width * p.height); var pieces = new List<Rect>();
                        foreach (var piece in f.pieces) Subtract(piece, other.rectangle, pieces);
                        if (area - pieces.Sum(p => p.width * p.height) < .00001f) continue;
                        f.pieces.Clear(); f.pieces.AddRange(pieces); changed.Add(f.renderer); overlaps++;
                        report.Add("COPLANAR_FACE\t" + scene.path + "\t" + f.renderer.name + " / " + other.renderer.name + "\taxis=" + f.axis + " plane=" + f.plane);
                    }
                    previous.Add(f);
                }
            }
            foreach (var r in changed) Save(r, objects[r]);
            return overlaps;
        }
        public static string ApplyAll()
        {
            if (EditorApplication.isPlayingOrWillChangePlaymode) throw new InvalidOperationException("Stop Play Mode first");
            string original = SceneManager.GetActiveScene().path;
            var report = new List<string>(); int count = 0;
            string backup = "Backups/Coplanar_" + DateTime.Now.ToString("yyyyMMdd_HHmmss");
            foreach (var path in Directory.GetFiles("Assets/Shift/Maps", "*.unity", SearchOption.AllDirectories).Concat(Directory.GetFiles("Assets/Shift/ChapterMaps", "*.unity")))
            {
                var scene = EditorSceneManager.OpenScene(path); int n = Apply(scene, report); if (n == 0) continue;
                string destination = Path.Combine(backup, path.Substring("Assets/Shift/".Length)); Directory.CreateDirectory(Path.GetDirectoryName(destination)); File.Copy(path, destination);
                count += n; EditorSceneManager.MarkSceneDirty(scene); EditorSceneManager.SaveScene(scene);
            }
            AssetDatabase.SaveAssets(); File.WriteAllLines("ArtSource/PolishReview/coplanar-repairs.tsv", report);
            if (!string.IsNullOrEmpty(original)) EditorSceneManager.OpenScene(original);
            return "Separated " + count + " coplanar overlaps. Backup: " + backup;
        }
    }
}
#endif
