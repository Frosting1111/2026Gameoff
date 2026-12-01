using System;
using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace Shift.Art
{
    public static class ArchitectureArtReview
    {
        public static string Capture(string id, bool cutaway=false, int width=1440)
        {
            string path=AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Shift/Meshes"}).Select(AssetDatabase.GUIDToAssetPath)
                .First(p=>Path.GetFileName(p).StartsWith(id+"_")&&!Path.GetFileNameWithoutExtension(p).EndsWith("_M"));
            return CapturePath(path,cutaway,width);
        }
        public static string CapturePath(string path,bool cutaway,int width)
        {
            string stem=Path.GetFileNameWithoutExtension(path);var preview=new PreviewRenderUtility();
            try
            {
                var go=preview.InstantiatePrefabInScene(AssetDatabase.LoadAssetAtPath<GameObject>(path));preview.AddSingleGO(go);go.SetActive(true);
                var original=go.GetComponentsInChildren<MeshFilter>(true).Where(f=>!f.name.StartsWith("ART_")).Select(f=>f.GetComponent<Renderer>()).ToArray();
                var bounds=original[0].bounds;foreach(var r in original)bounds.Encapsulate(r.bounds);
                var cam=preview.camera;cam.nearClipPlane=.035f;cam.farClipPlane=200;cam.clearFlags=CameraClearFlags.SolidColor;cam.backgroundColor=new Color(.18f,.21f,.22f);cam.aspect=1.5f;
                preview.ambientColor=new Color(.50f,.47f,.43f);
                preview.lights[0].intensity=.32f;preview.lights[0].transform.rotation=Quaternion.Euler(45,25,0);preview.lights[1].intensity=.16f;
                if(cutaway)
                {
                    foreach(var t in go.GetComponentsInChildren<Transform>(true).Where(t=>t.name.Contains("CUT_")||t.name.StartsWith("03_Ceilings")))t.gameObject.SetActive(false);
                    cam.orthographic=true;cam.orthographicSize=Mathf.Max(bounds.size.x*.37f,bounds.size.z*.37f)+bounds.size.y*.28f;
                    cam.transform.position=bounds.center+new Vector3(-.8f,.85f,-1.1f).normalized*(bounds.size.magnitude+4);cam.transform.LookAt(bounds.center);
                    preview.lights[0].intensity=1;preview.lights[1].intensity=.45f;
                }
                else
                {
                    cam.orthographic=false;cam.fieldOfView=70;
                    var marker=go.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="Entry_Spawn"||t.name=="Entry_SpawnOrExit");
                    Vector3 p=marker?marker.position+Vector3.up*1.65f:new Vector3(bounds.center.x,1.65f,bounds.min.z+1.4f);
                    Vector3 target=new Vector3(bounds.center.x,Mathf.Min(p.y+.25f,bounds.center.y),Mathf.Max(bounds.center.z,bounds.max.z-1));
                    if(stem.StartsWith("C-00_")||stem.StartsWith("C-50_")){p=new Vector3(3,1.65f,.55f);target=new Vector3(3,1.55f,5);}
                    if(stem.StartsWith("1-01_")){p=new Vector3(6.8f,1.65f,1.6f);target=new Vector3(2.2f,1.7f,6.2f);}
                    cam.transform.position=p;cam.transform.LookAt(target);
                }
                preview.BeginStaticPreview(new Rect(0,0,width,width*2/3));
                preview.Render(true,false);preview.Render(true,false);
                var image=preview.EndStaticPreview();string output="ArtSource/ArchitectureReview/"+stem+(cutaway?"-cutaway":"-interior")+".png";
                Directory.CreateDirectory(Path.GetDirectoryName(output));File.WriteAllBytes(output,image.EncodeToPNG());UnityEngine.Object.DestroyImmediate(image);return output;
            }
            finally {preview.Cleanup();}
        }
    }
}
