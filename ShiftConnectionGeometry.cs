#if UNITY_EDITOR
using System;
using System.Collections.Generic;
using System.Linq;
using UnityEngine;
using UnityEditor;
using UnityEngine.SceneManagement;
using Shift.Gameplay;
namespace Shift.Integration
{
    // A connector is a planar union. Every square metre has one floor and one ceiling.
    public static class ShiftConnectionGeometry
    {
        struct R {public float x0,x1,z0,z1;public bool Has(float x,float z){return x>x0+.0001f&&x<x1-.0001f&&z>z0+.0001f&&z<z1-.0001f;}}
        class Shape
        {
            public readonly List<Vector3> v=new List<Vector3>();public readonly List<int> t=new List<int>();
            public void Quad(Vector3 a,Vector3 b,Vector3 c,Vector3 d){int n=v.Count;v.AddRange(new[]{a,b,c,d});t.AddRange(new[]{n,n+1,n+2,n,n+2,n+3});}
            public void Box(Bounds b)
            {
                var a=b.min;var z=b.max;
                Quad(new Vector3(a.x,z.y,a.z),new Vector3(a.x,z.y,z.z),new Vector3(z.x,z.y,z.z),new Vector3(z.x,z.y,a.z));
                Quad(new Vector3(a.x,a.y,a.z),new Vector3(z.x,a.y,a.z),new Vector3(z.x,a.y,z.z),new Vector3(a.x,a.y,z.z));
                Quad(new Vector3(a.x,a.y,a.z),new Vector3(a.x,a.y,z.z),new Vector3(a.x,z.y,z.z),new Vector3(a.x,z.y,a.z));
                Quad(new Vector3(z.x,a.y,a.z),new Vector3(z.x,z.y,a.z),new Vector3(z.x,z.y,z.z),new Vector3(z.x,a.y,z.z));
                Quad(new Vector3(a.x,a.y,a.z),new Vector3(a.x,z.y,a.z),new Vector3(z.x,z.y,a.z),new Vector3(z.x,a.y,a.z));
                Quad(new Vector3(a.x,a.y,z.z),new Vector3(z.x,a.y,z.z),new Vector3(z.x,z.y,z.z),new Vector3(a.x,z.y,z.z));
            }
        }
        static List<float> Axis(IEnumerable<float> values)
        {var result=new List<float>();foreach(float value in values.OrderBy(x=>x))if(result.Count==0||value-result.Last()>.0002f)result.Add(value);return result;}
        static R Strip(Vector3 a,Vector3 b,float half)
        {bool x=Mathf.Abs(a.x-b.x)>Mathf.Abs(a.z-b.z);return x?new R{x0=Mathf.Min(a.x,b.x),x1=Mathf.Max(a.x,b.x),z0=a.z-half,z1=a.z+half}:new R{x0=a.x-half,x1=a.x+half,z0=Mathf.Min(a.z,b.z),z1=Mathf.Max(a.z,b.z)};}
        public static void Build(Transform parent,Vector3[] path,string name)
        {
            var go=new GameObject(name);go.transform.SetParent(parent,false);go.AddComponent<ShiftWalkRoute>().points=path;
        }
        public static void FinalizeAll(Transform parent)
        {
            var routes=parent.GetComponentsInChildren<ShiftWalkRoute>();var remaining=new List<ShiftWalkRoute>(routes);
            Func<ShiftWalkRoute,Bounds> envelope=r=>{var b=new Bounds(r.points[0],Vector3.zero);foreach(var p in r.points)b.Encapsulate(p);b.Expand(new Vector3(2.3f,.04f,2.3f));return b;};
            while(remaining.Count>0)
            {
                var group=new List<ShiftWalkRoute>{remaining[0]};remaining.RemoveAt(0);bool added=true;
                while(added){added=false;foreach(var r in remaining.ToArray())if(group.Any(g=>envelope(g).Intersects(envelope(r)))){group.Add(r);remaining.Remove(r);added=true;}}
                var root=group.Count==1?group[0].transform:new GameObject("连续合并接缝_"+group[0].name).transform;
                if(group.Count>1)root.SetParent(parent,false);
                BuildUnion(parent,root,group.Select(r=>r.points).ToArray());
            }
        }
        static void BuildUnion(Transform parent,Transform root,Vector3[][] paths)
        {
            var path=paths[0];
            float y=path[0].y;var rects=new List<R>();
            foreach(var line in paths)
            {
            path=line;
            for(int i=1;i<path.Length;i++)
            {
                var a=path[i-1];var b=path[i];var direction=(b-a).normalized;float length=Vector3.Distance(a,b);
                float start=i==1?Mathf.Min(.9f,length*.45f):0,end=i==path.Length-1?Mathf.Min(.9f,length*.45f):0;
                if(start>0)rects.Add(Strip(a-direction*.25f,a+direction*start,.7f));
                if(end>0)rects.Add(Strip(b-direction*end,b+direction*.25f,.7f));
                if(length-start-end>.001f)rects.Add(Strip(a+direction*start,b-direction*end,1.1f));
            }
            for(int i=1;i<path.Length-1;i++)rects.Add(new R{x0=path[i].x-1.1f,x1=path[i].x+1.1f,z0=path[i].z-1.1f,z1=path[i].z+1.1f});
            }
            var bounds=new Bounds(paths[0][0],Vector3.zero);foreach(var p in paths.SelectMany(a=>a))bounds.Encapsulate(p);bounds.Expand(new Vector3(3,6,3));
            var existing=parent.gameObject.scene.GetRootGameObjects().SelectMany(g=>g.GetComponentsInChildren<Collider>()).Where(c=>c.enabled&&!c.isTrigger&&!c.GetComponentInParent<ShiftMovable>()&&!c.GetComponentInParent<ShiftObserved>()&&!c.GetComponentInParent<ShiftPlayer>()&&!c.transform.IsChildOf(parent)&&c.bounds.Intersects(bounds)).ToArray();
            var floors=existing.Where(c=>Mathf.Abs(c.bounds.max.y-y)<.035f&&c.bounds.size.y<.5f&&c.bounds.size.x>.2f&&c.bounds.size.z>.2f).Select(c=>c.bounds).ToArray();
            var ceilings=existing.Where(c=>Mathf.Abs(c.bounds.min.y-y-2.6f)<.06f&&c.bounds.size.y<.5f).Select(c=>c.bounds).ToArray();
            var xs=Axis(rects.SelectMany(r=>new[]{r.x0,r.x1}).Concat(floors.Concat(ceilings).SelectMany(b=>new[]{b.min.x,b.max.x})).Where(x=>x>=bounds.min.x&&x<=bounds.max.x));
            var zs=Axis(rects.SelectMany(r=>new[]{r.z0,r.z1}).Concat(floors.Concat(ceilings).SelectMany(b=>new[]{b.min.z,b.max.z})).Where(z=>z>=bounds.min.z&&z<=bounds.max.z));
            var ground=new Shape();var roof=new Shape();var walls=new Shape();
            Func<float,float,bool> inside=(x,z)=>rects.Any(r=>r.Has(x,z));
            Func<Bounds,float,float,bool> contains=(b,x,z)=>x>b.min.x+.0001f&&x<b.max.x-.0001f&&z>b.min.z+.0001f&&z<b.max.z-.0001f;
            for(int xi=0;xi<xs.Count-1;xi++)for(int zi=0;zi<zs.Count-1;zi++)
            {
                float x0=xs[xi],x1=xs[xi+1],z0=zs[zi],z1=zs[zi+1],cx=(x0+x1)*.5f,cz=(z0+z1)*.5f;
                if(!inside(cx,cz))continue;
                if(!floors.Any(b=>contains(b,cx,cz)))ground.Box(new Bounds(new Vector3(cx,y-.1f,cz),new Vector3(x1-x0,.2f,z1-z0)));
                if(!ceilings.Any(b=>contains(b,cx,cz)))roof.Box(new Bounds(new Vector3(cx,y+2.7f,cz),new Vector3(x1-x0,.2f,z1-z0)));
                if(!inside(x0-.003f,cz))Wall(walls,new Vector3(x0-.07f,y+1.3f,cz),new Vector3(.14f,2.6f,z1-z0),paths,existing,false);
                if(!inside(x1+.003f,cz))Wall(walls,new Vector3(x1+.07f,y+1.3f,cz),new Vector3(.14f,2.6f,z1-z0),paths,existing,false);
                if(!inside(cx,z0-.003f))Wall(walls,new Vector3(cx,y+1.3f,z0-.07f),new Vector3(x1-x0,2.6f,.14f),paths,existing,true);
                if(!inside(cx,z1+.003f))Wall(walls,new Vector3(cx,y+1.3f,z1+.07f),new Vector3(x1-x0,2.6f,.14f),paths,existing,true);
            }
            var floor=AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Ceiling_Ivory.mat");var plaster=AssetDatabase.LoadAssetAtPath<Material>("Assets/Shift/Art/Materials/Cream_Plaster.mat");
            Save(root,"连续地面",ground,floor);Save(root,"03_Ceilings_连续顶棚",roof,plaster);Save(root,"连续封闭墙体",walls,plaster);
            foreach(var line in paths){path=line;
            for(int i=1;i<path.Length;i++){var l=new GameObject("连接区照明").AddComponent<Light>();l.transform.SetParent(root,false);l.transform.position=(path[i-1]+path[i])*.5f+Vector3.up*2.3f;l.type=LightType.Point;l.intensity=1.5f;l.range=7;l.color=new Color(1,.94f,.84f);}
            }
        }
        static void Wall(Shape shape,Vector3 center,Vector3 size,Vector3[][] paths,Collider[] existing,bool alongX)
        {
            // A grid cell can be narrower than wall thickness. Its edge, rather than
            // its longest dimension, determines which doorway plane must stay open.
            var b=new Bounds(center,size);
            // Only the exact end plane is open; side walls and the shoulder over the doorway remain closed.
            foreach(var path in paths)for(int i=0;i<2;i++)
            {
                var p=i==0?path[0]:path.Last();var direction=i==0?(path[1]-p).normalized:(p-path[path.Length-2]).normalized;
                if(Mathf.Abs(Vector3.Dot(center-p,direction))<.4f&&Mathf.Abs(Vector3.Dot(center-p,new Vector3(-direction.z,0,direction.x)))<.7f&&((alongX&&Mathf.Abs(direction.z)>.9f)||(!alongX&&Mathf.Abs(direction.x)>.9f)))
                {
                    float baseY=b.min.y;
                    float head=existing.Select(c=>c.bounds).Where(q=>q.size.y<.5f&&q.min.y>baseY+1.8f&&q.min.y<baseY+2.65f&&center.x>=q.min.x&&center.x<=q.max.x&&center.z>=q.min.z&&center.z<=q.max.z).Select(q=>q.min.y).DefaultIfEmpty(baseY+2.4f).Min();
                    if(head>=b.max.y-.005f)return;
                    b.SetMinMax(new Vector3(b.min.x,head,b.min.z),b.max);center=b.center;size=b.size;
                }
            }
            var touching=existing.Select(c=>c.bounds).Where(q=>q.size.y>.05f&&q.Intersects(b)&&Mathf.Min(q.max.x,b.max.x)-Mathf.Max(q.min.x,b.min.x)>.01f&&Mathf.Min(q.max.z,b.max.z)-Mathf.Max(q.min.z,b.min.z)>.01f).ToArray();
            float lo=alongX?b.min.x:b.min.z,hi=alongX?b.max.x:b.max.z;
            var length=Axis(new[]{lo,hi}.Concat(touching.SelectMany(q=>new[]{Mathf.Clamp(alongX?q.min.x:q.min.z,lo,hi),Mathf.Clamp(alongX?q.max.x:q.max.z,lo,hi)})));
            var height=Axis(new[]{b.min.y,b.max.y}.Concat(touching.SelectMany(q=>new[]{Mathf.Clamp(q.min.y,b.min.y,b.max.y),Mathf.Clamp(q.max.y,b.min.y,b.max.y)})));
            for(int i=1;i<length.Count;i++)for(int j=1;j<height.Count;j++)
            {
                float a=(length[i-1]+length[i])*.5f,y=(height[j-1]+height[j])*.5f;
                if(touching.Any(q=>y>q.min.y&&y<q.max.y&&a>(alongX?q.min.x:q.min.z)&&a<(alongX?q.max.x:q.max.z)))continue;
                var p=alongX?new Vector3(a,y,center.z):new Vector3(center.x,y,a);var s=alongX?new Vector3(length[i]-length[i-1],height[j]-height[j-1],size.z):new Vector3(size.x,height[j]-height[j-1],length[i]-length[i-1]);shape.Box(new Bounds(p,s));
            }
        }
        static void Save(Transform parent,string name,Shape data,Material material)
        {
            if(data.v.Count==0)return;var g=new GameObject(name);g.transform.SetParent(parent,false);
            var mesh=new Mesh{name=name};mesh.indexFormat=UnityEngine.Rendering.IndexFormat.UInt32;mesh.SetVertices(data.v);mesh.SetTriangles(data.t,0);mesh.RecalculateNormals();mesh.RecalculateBounds();
            string folder="Assets/Shift/ChapterMaps/ConnectionGeometry";if(!AssetDatabase.IsValidFolder(folder))AssetDatabase.CreateFolder("Assets/Shift/ChapterMaps","ConnectionGeometry");
            string scene=System.IO.Path.GetFileNameWithoutExtension(parent.gameObject.scene.path);if(string.IsNullOrEmpty(scene))scene=parent.root.name;
            string path=folder+"/"+scene+"_"+parent.name+"_"+name+".asset";var previous=AssetDatabase.LoadAssetAtPath<Mesh>(path);
            if(previous){EditorUtility.CopySerialized(mesh,previous);UnityEngine.Object.DestroyImmediate(mesh);mesh=previous;}else AssetDatabase.CreateAsset(mesh,path);
            g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterial=material;g.AddComponent<MeshCollider>().sharedMesh=mesh;
        }
    }
}
#endif
