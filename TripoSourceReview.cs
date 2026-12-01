using System.IO;
using System.Linq;
using UnityEngine;
using UnityEditor;

namespace Shift.Art
{
    public static class TripoSourceReview
    {
        public static string CaptureSources()
        {
            Directory.CreateDirectory("ArtSource/TripoReview/Originals");
            foreach(var path in AssetDatabase.FindAssets("t:Model",new[]{"Assets/TripoModels"}).Select(AssetDatabase.GUIDToAssetPath))
                Capture(path,"ArtSource/TripoReview/Originals/"+Path.GetFileNameWithoutExtension(path)+".png");
            return "Captured original FBX models";
        }
        public static void Capture(string path,string output,bool cutaway=false)
        {
            var preview=new PreviewRenderUtility();
            try
            {
                var go=preview.InstantiatePrefabInScene(AssetDatabase.LoadAssetAtPath<GameObject>(path));
                preview.AddSingleGO(go);go.SetActive(true);
                if(cutaway)foreach(var r in go.GetComponentsInChildren<Renderer>().Where(r=>r.name=="Roof"||r.name=="InnerCeiling"||r.name.StartsWith("ClosedOuterSide")||r.name.StartsWith("GLASS_")))r.enabled=false;
                var rs=go.GetComponentsInChildren<Renderer>();var b=rs[0].bounds;
                foreach(var r in rs)b.Encapsulate(r.bounds);
                preview.ambientColor=new Color(.6f,.6f,.6f);
                preview.lights[0].intensity=1.2f;preview.lights[0].transform.rotation=Quaternion.Euler(40,30,0);
                preview.lights[1].intensity=.5f;
                var cam=preview.camera;cam.orthographic=true;cam.orthographicSize=b.size.magnitude*.62f;
                cam.nearClipPlane=.001f;cam.farClipPlane=1000;cam.backgroundColor=new Color(.17f,.2f,.21f);cam.clearFlags=CameraClearFlags.SolidColor;
                cam.transform.position=b.center+new Vector3(-1,.7f,-1.2f).normalized*b.size.magnitude*3;cam.transform.LookAt(b.center);
                preview.BeginStaticPreview(new Rect(0,0,420,420));preview.Render(true);
                var tex=preview.EndStaticPreview();File.WriteAllBytes(output,tex.EncodeToPNG());Object.DestroyImmediate(tex);
            }
            finally{preview.Cleanup();}
        }
    }
}
