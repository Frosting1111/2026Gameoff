using System;
using System.IO;
using System.Linq;
using System.Text;
using System.Globalization;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.SceneManagement;
using UnityEditor;
using UnityEditor.SceneManagement;

namespace Shift.Art
{
    // Architectural finish pass. Never builds, moves, or replaces gameplay objects.
    [InitializeOnLoad]
    public static class ArchitectureArtBuilder
    {
        public const string ArtRoot = "Assets/Shift/Art";
        const string Review = "ArtSource/ArchitectureReview";
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static readonly Dictionary<string, Material> mats = new Dictionary<string, Material>();
        static readonly Dictionary<string, Mesh> meshes = new Dictionary<string, Mesh>();
        static readonly List<string> report = new List<string>();
        static Queue<string> queue;
        static int done, total;
        static string phase = "idle", failure = "";
        static bool ticking;
        static GameObject root;
        static MeshFilter[] originals;
        static Bounds[] floorBounds;
        static string id;
        static Material floorMat, bandMat;
        static ArchitectureArtBuilder() { EditorApplication.update += Tick; }

        [MenuItem("Shift/场景精细化/制作全部建筑与材质")]
        public static void StartAll() { Start(false); }
        [MenuItem("Shift/场景精细化/制作诊室与第一关样板")]
        public static void StartSamples() { Start(true); }
        static void Start(bool samples)
        {
            if (queue != null) throw new InvalidOperationException("Art build already running");
            Directory.CreateDirectory(Review);
            SetupMaterials();
            var paths = AssetDatabase.FindAssets("t:Prefab", new[] { "Assets/Shift/Meshes" })
                .Select(AssetDatabase.GUIDToAssetPath).Where(p => !p.Contains("/_Shared/"))
                .OrderBy(p => p).Where(p => !samples || Path.GetFileName(p).StartsWith("C-00_") || Path.GetFileName(p).StartsWith("1-01_")).ToArray();
            queue = new Queue<string>(paths); total = paths.Length; done = 0; failure = "";
            phase = "prefabs"; report.Clear(); Status();
        }
        public static object GetStatus() { return new { phase, done, total, remaining = queue == null ? 0 : queue.Count, failure }; }
        [MenuItem("Shift/场景精细化/导出全部精细建筑OBJ与材质")]
        public static void ExportAll()
        {
            foreach(var path in AssetDatabase.FindAssets("t:Prefab",new[]{"Assets/Shift/Meshes"}).Select(AssetDatabase.GUIDToAssetPath).Where(p=>!p.Contains("/_Shared/")))
                ExportObj(AssetDatabase.LoadAssetAtPath<GameObject>(path),path);
        }
        static void Status()
        {
            File.WriteAllText(Review + "/status.json", JsonUtility.ToJson(new BuildStatus { phase=phase, done=done, total=total, failure=failure }, true));
            File.WriteAllLines(Review + "/validation.tsv", report);
        }
        [Serializable] class BuildStatus { public string phase, failure; public int done, total; }
        static void Tick()
        {
            if (queue == null || ticking || EditorApplication.isCompiling || EditorApplication.isUpdating || EditorApplication.isPlayingOrWillChangePlaymode) return;
            ticking = true;
            try
            {
                if (queue.Count > 0)
                {
                    string path = queue.Dequeue();
                    if (phase == "prefabs") BuildPrefab(path); else FinishScene(path);
                    done++; Status();
                }
                else
                {
                    AssetDatabase.SaveAssets();
                    if (phase == "prefabs")
                    {
                        var ids = report.Select(l=>l.Split('\t')[0]).ToArray();
                        var scenes = Directory.GetFiles("Assets/Shift/Maps", "*.unity", SearchOption.AllDirectories)
                            .Select(p=>p.Replace('\\','/')).Where(p=>ids.Contains(Path.GetFileNameWithoutExtension(p))).OrderBy(p=>p).ToArray();
                        queue = new Queue<string>(scenes); phase="scenes"; done=0; total=scenes.Length; Status();
                    }
                    else { queue=null; phase="complete"; Status(); Debug.Log("[Shift Art] Complete: " + report.Count + " architectural prefabs/scenes verified."); }
                }
            }
            catch(Exception e) { failure=e.ToString(); phase="failed"; queue=null; Status(); Debug.LogException(e); }
            finally { ticking=false; }
        }
        static Color Hex(string hex) { Color c; ColorUtility.TryParseHtmlString("#"+hex,out c); return c; }
        static Material M(string key) { return mats[key]; }
        public static void SetupMaterials()
        {
            foreach (var dir in new[]{"Materials","Textures","Meshes"}) Directory.CreateDirectory(ArtRoot+"/"+dir);
            AssetDatabase.Refresh();
            TextureMaps("Plaster",0); TextureMaps("Carpet",1); TextureMaps("Oak",2); TextureMaps("Stone",3); TextureMaps("Resin",4);
            MakeMat("Cream_Plaster", "E4D5BC", "Plaster", .17f);
            MakeMat("Ceiling_Ivory", "E2D5C2", "Plaster", .12f);
            MakeMat("Paint_Teal", "678681", "Plaster", .23f);
            MakeMat("Paint_Salmon", "CB8F81", "Plaster", .23f);
            MakeMat("Pale_Oak", "CFB083", "Oak", .31f);
            MakeMat("Carpet_Teal", "658380", "Carpet", .03f);
            MakeMat("Carpet_Salmon", "C78D80", "Carpet", .03f);
            MakeMat("Resin_Salmon", "C58A7D", "Resin", .39f);
            MakeMat("Slate_Terrazzo", "73797A", "Stone", .26f);
            MakeMat("Limestone_Cream", "C8BDA8", "Stone", .27f);
            MakeMat("Champagne_Metal", "BDA783", "Resin", .60f, .72f);
            MakeMat("Brushed_Silver", "B7BEC0", "Resin", .72f, .88f);
            MakeMat("Seal_Charcoal", "343C3B", null, .14f);
            var glass=MakeMat("Observation_ClearGlass", "B8D6D5", null,.92f);
            Transparent(glass,.09f);
            glass.SetFloat("_SpecularHighlights",0);glass.EnableKeyword("_SPECULARHIGHLIGHTS_OFF");
            glass.SetFloat("_EnvironmentReflections",0);glass.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            var frosted=MakeMat("Clinic_FrostedGlass","D2E1DF","Plaster",.52f);
            Transparent(frosted,.62f); frosted.SetColor("_EmissionColor",Hex("B6C9C8")*.8f); frosted.EnableKeyword("_EMISSION");
            var light=MakeMat("Warm_Light_Diffuser","FFF5DF",null,.30f);
            light.SetColor("_EmissionColor",Hex("FFF1D9")*3f);light.EnableKeyword("_EMISSION");
            foreach(var m in mats.Values) EditorUtility.SetDirty(m);
            AssetDatabase.SaveAssets();
        }
        static Material MakeMat(string name,string color,string texture,float smooth,float metallic=0)
        {
            string path=ArtRoot+"/Materials/"+name+".mat";
            var m=AssetDatabase.LoadAssetAtPath<Material>(path);
            if(!m) {m=new Material(Shader.Find("Universal Render Pipeline/Lit"));AssetDatabase.CreateAsset(m,path);}
            m.SetColor("_BaseColor",Hex(color));m.SetFloat("_Smoothness",smooth);m.SetFloat("_Metallic",metallic);
            m.enableInstancing=true;
            if(texture!=null)
            {
                m.SetTexture("_BaseMap",AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot+"/Textures/"+texture+"_Albedo.png"));
                m.SetTexture("_BumpMap",AssetDatabase.LoadAssetAtPath<Texture2D>(ArtRoot+"/Textures/"+texture+"_Normal.png"));
                m.SetFloat("_BumpScale",texture=="Carpet"?.42f:texture=="Oak"?.22f:.13f);m.EnableKeyword("_NORMALMAP");
            }
            mats[name]=m;return m;
        }
        static void Transparent(Material m,float alpha)
        {
            var c=m.GetColor("_BaseColor");c.a=alpha;m.SetColor("_BaseColor",c);
            m.SetFloat("_Surface",1);m.SetFloat("_Blend",0);m.SetFloat("_SrcBlend",(float)BlendMode.SrcAlpha);m.SetFloat("_DstBlend",(float)BlendMode.OneMinusSrcAlpha);
            m.SetFloat("_ZWrite",0);m.SetFloat("_Cull",0);m.SetOverrideTag("RenderType","Transparent");
            m.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");m.renderQueue=(int)RenderQueue.Transparent;
        }
        static float Noise(float x,float y) {return Mathf.PerlinNoise(x,y)*.6f+Mathf.PerlinNoise(x*2.03f+9,y*2.03f+13)*.28f+Mathf.PerlinNoise(x*4.01f,y*4.01f)*.12f;}
        static void TextureMaps(string key,int kind)
        {
            string path=ArtRoot+"/Textures/"+key;
            if(File.Exists(path+"_Normal.png")&&File.Exists(path+"_Albedo.png")&&key!="Oak")return;
            const int n=512;var heights=new float[n*n];var colors=new Color[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {
                float u=x/(float)n,v=y/(float)n;
                // Blend opposite edges so repeat seams stay invisible at metre texel density.
                float broad=Mathf.Lerp(Mathf.Lerp(Noise(u*12,v*12),Noise((u-1)*12,v*12),u),Mathf.Lerp(Noise(u*12,(v-1)*12),Noise((u-1)*12,(v-1)*12),u),v);
                float fine=Mathf.PerlinNoise(u*236+22,v*236+14);
                float h=.5f, albedo=.95f;
                if(kind==0){h=.68f*fine+.32f*broad;albedo=.94f+.055f*(fine-.5f)+.03f*(broad-.5f);}
                if(kind==1){float weave=Mathf.Sin(u*Mathf.PI*2*128)*Mathf.Sin(v*Mathf.PI*2*128);h=fine*.65f+weave*.13f+broad*.2f;albedo=.89f+.12f*fine+.035f*weave;}
                if(kind==2){float grain=Mathf.Sin((u*54+Noise(u*9,v*1.6f)*2.8f)*Mathf.PI*2);h=grain*.035f+fine*.04f;albedo=.93f+grain*.018f+(broad-.5f)*.055f;}
                if(kind==3){float chips=Mathf.Pow(fine,7)*2.5f;h=fine*.15f;albedo=.88f+broad*.08f+chips*.16f;}
                if(kind==4){h=fine*.08f;albedo=.96f+(broad-.5f)*.025f;}
                heights[y*n+x]=h;colors[y*n+x]=new Color(albedo,albedo,albedo,1);
            }
            var normal=new Color[n*n];
            for(int y=0;y<n;y++)for(int x=0;x<n;x++)
            {float dx=heights[y*n+(x+1)%n]-heights[y*n+(x+n-1)%n],dy=heights[((y+1)%n)*n+x]-heights[((y+n-1)%n)*n+x];var q=new Vector3(-dx*1.3f,-dy*1.3f,1).normalized;normal[y*n+x]=new Color(q.x*.5f+.5f,q.y*.5f+.5f,q.z*.5f+.5f,1);}
            SaveTexture(path+"_Albedo.png",colors,n,false);SaveTexture(path+"_Normal.png",normal,n,true);
        }
        static void SaveTexture(string path,Color[] data,int n,bool normal)
        {
            var t=new Texture2D(n,n,TextureFormat.RGBA32,false,normal);t.SetPixels(data);t.Apply();File.WriteAllBytes(path,t.EncodeToPNG());UnityEngine.Object.DestroyImmediate(t);
            AssetDatabase.ImportAsset(path);var imp=(TextureImporter)AssetImporter.GetAtPath(path);
            imp.textureType=normal?TextureImporterType.NormalMap:TextureImporterType.Default;imp.sRGBTexture=!normal;imp.wrapMode=TextureWrapMode.Repeat;imp.anisoLevel=8;imp.maxTextureSize=n;imp.SaveAndReimport();
        }
        static string Key(Vector3 size) {return string.Join("_",new[]{size.x,size.y,size.z}.Select(x=>Mathf.RoundToInt(x*10000).ToString(Inv)));}
        static Mesh BoxMesh(Vector3 size,bool seamless=false,bool wood=false)
        {
            string key=Key(size)+(seamless?"_seamless":wood?"_grain":"");Mesh found;if(meshes.TryGetValue(key,out found))return found;
            string path=ArtRoot+"/Meshes/Chamfer_"+key+".asset";found=AssetDatabase.LoadAssetAtPath<Mesh>(path);if(found){meshes[key]=found;return found;}
            var vertices=new List<Vector3>();var normals=new List<Vector3>();var uv=new List<Vector2>();var tris=new List<int>();
            Vector3 half=size*.5f;float r=Mathf.Min(seamless?.0002f:.005f,Mathf.Min(size.x,Mathf.Min(size.y,size.z))*.12f);Vector3 inner=half-Vector3.one*r;
            for(int axis=0;axis<3;axis++)for(int sign=-1;sign<=1;sign+=2)
            {
                int a=(axis+1)%3,b=(axis+2)%3;int first=vertices.Count;
                float[] aa={-half[a],-inner[a],inner[a],half[a]},bb={-half[b],-inner[b],inner[b],half[b]};
                for(int j=0;j<4;j++)for(int i=0;i<4;i++)
                {
                    Vector3 p=Vector3.zero;p[axis]=half[axis]*sign;p[a]=aa[i];p[b]=bb[j];
                    Vector3 c=new Vector3(Mathf.Clamp(p.x,-inner.x,inner.x),Mathf.Clamp(p.y,-inner.y,inner.y),Mathf.Clamp(p.z,-inner.z,inner.z));
                    Vector3 no=(p-c).normalized;Vector3 rounded=c+no*r;
                    vertices.Add(new Vector3(rounded.x/size.x,rounded.y/size.y,rounded.z/size.z));normals.Add(Vector3.Scale(no,size).normalized);
                    var texcoord=axis==1?new Vector2(p.x,p.z):axis==2?new Vector2(p.x,p.y):new Vector2(p.z,p.y);
                    if(wood&&size.y<Mathf.Max(size.x,size.z))texcoord=new Vector2(texcoord.y,texcoord.x);
                    uv.Add(texcoord);
                }
                for(int j=0;j<3;j++)for(int i=0;i<3;i++)
                {int t=first+j*4+i;if(sign>0)tris.AddRange(new[]{t,t+1,t+5,t,t+5,t+4});else tris.AddRange(new[]{t,t+5,t+1,t,t+4,t+5});}
            }
            found=new Mesh{name="Architectural_Bevel_"+key};found.SetVertices(vertices);found.SetNormals(normals);found.SetUVs(0,uv);found.SetTriangles(tris,0);found.RecalculateBounds();found.RecalculateTangents();AssetDatabase.CreateAsset(found,path);meshes[key]=found;return found;
        }
        static GameObject Box(Transform parent,string name,Vector3 pos,Vector3 size,Material mat)
        {
            if(size.x<.001f||size.y<.001f||size.z<.001f)return null;
            var g=new GameObject("ART_"+name);g.transform.position=pos;g.transform.localScale=size;g.transform.SetParent(parent,true);g.isStatic=true;
            g.AddComponent<MeshFilter>().sharedMesh=BoxMesh(size,false,mat.name=="Pale_Oak");var r=g.AddComponent<MeshRenderer>();r.sharedMaterial=mat;
            return g;
        }
        static bool Ancestor(Transform t,string prefix)
        {for(;t!=null;t=t.parent)if(t.name.StartsWith(prefix,StringComparison.Ordinal))return true;return false;}
        static string Hierarchy(Transform t) {var n=new List<string>();while(t){n.Add(t.name);t=t.parent;}n.Reverse();return string.Join("/",n);}
        static string Signature(GameObject go)
        {
            return string.Join("\n",go.GetComponentsInChildren<Collider>(true).Select(c=>Hierarchy(c.transform)+" "+c.GetType().Name+" "+c.transform.position.ToString("F5")+" "+c.transform.lossyScale.ToString("F5")+" "+(c is BoxCollider?((BoxCollider)c).center.ToString("F5")+((BoxCollider)c).size.ToString("F5"):c is MeshCollider?AssetDatabase.GetAssetPath(((MeshCollider)c).sharedMesh):"")));
        }
        static void Palette(string stem)
        {
            id=stem.Substring(0,4);
            string tealFloors="C-12 1-01 1-04 1-05 1-08 1-09 2-01 2-02 2-04 2-06 2-09 3-02 3-06 3-08 5-02 5-05";
            string slateFloors="C-34 2-03 2-05 2-08 3-04 3-05 3-09 4-01 4-02 4-03 4-04 4-05 4-06 4-08 4-09 5-03 5-04";
            bool teal=tealFloors.Contains(id),slate=slateFloors.Contains(id);
            floorMat=M(teal?"Carpet_Teal":slate?"Slate_Terrazzo":id=="C-23"?"Limestone_Cream":id=="C-00"||id=="C-50"?"Carpet_Salmon":"Resin_Salmon");
            bandMat=M(teal||slate?"Paint_Salmon":"Paint_Teal");
        }
        static void BuildPrefab(string path)
        {
            root=PrefabUtility.LoadPrefabContents(path);
            try
            {
                // Idempotence: remove only geometry explicitly owned by this pass.
                foreach(var t in root.GetComponentsInChildren<Transform>(true).Where(t=>t.name.StartsWith("ART_")&&(t.parent==null||!t.parent.name.StartsWith("ART_"))).ToArray())UnityEngine.Object.DestroyImmediate(t.gameObject);
                string before=Signature(root);Palette(Path.GetFileNameWithoutExtension(path));
                originals=root.GetComponentsInChildren<MeshFilter>(true);
                floorBounds=originals.Where(f=>Ancestor(f.transform,"02_")||(f.GetComponent<Renderer>().bounds.size.y<.4f&&f.GetComponent<Renderer>().bounds.size.x>.7f&&f.GetComponent<Renderer>().bounds.size.z>.7f&&!Ancestor(f.transform,"03_"))).Select(f=>f.GetComponent<Renderer>().bounds).ToArray();
                foreach(var f in originals) FinishPart(f);
                OpeningFrames();
                if(Signature(root)!=before)throw new Exception("Collision changed: "+path);
                if(root.GetComponentsInChildren<Transform>(true).Where(t=>Ancestor(t,"05_Reference")).Any(t=>t.GetComponent<Renderer>()||t.GetComponent<Collider>()))throw new Exception("Mechanism reserve filled: "+path);
                PrefabUtility.SaveAsPrefabAsset(root,path);
                ExportObj(root,path);
                int details=root.GetComponentsInChildren<MeshFilter>(true).Length-originals.Length;
                report.Add(Path.GetFileNameWithoutExtension(path)+"\tPREFAB\t"+originals.Length+"\t"+details+"\t"+root.GetComponentsInChildren<Collider>(true).Length+"\tcollision/reference coordinates unchanged");
            }
            finally {PrefabUtility.UnloadPrefabContents(root);root=null;}
        }
        static void FinishPart(MeshFilter f)
        {
            var r=f.GetComponent<Renderer>();if(!r||!f.sharedMesh)return;
            var b=r.bounds;var s=b.size;string n=f.name.ToLowerInvariant();string old=r.sharedMaterial?r.sharedMaterial.name:"";
            bool glass=old.Contains("Glass"),mirror=old.Contains("Mirror")||old=="Brushed_Silver"&&n.Contains("mirror");
            bool ceiling=Ancestor(f.transform,"03_"),floor=Ancestor(f.transform,"02_");
            bool wall=Ancestor(f.transform,"01_")||(!glass&&!mirror&&s.y>1.4f&&Mathf.Min(s.x,s.z)<.45f&&!n.Contains("rail")&&!n.Contains("support"));
            bool isCube=f.sharedMesh.vertexCount==24||AssetDatabase.GetAssetPath(f.sharedMesh).Contains("/Chamfer_");
            if(isCube&&Quaternion.Angle(f.transform.rotation,Quaternion.identity)<.01f)f.sharedMesh=BoxMesh(s,wall||floor||ceiling);
            else if(f.sharedMesh.uv.Length!=f.sharedMesh.vertexCount)
            {
                string uvPath=ArtRoot+"/Meshes/UV_"+f.name+"_"+Key(s)+".asset";
                var mapped=AssetDatabase.LoadAssetAtPath<Mesh>(uvPath);
                if(!mapped)
                {
                    mapped=UnityEngine.Object.Instantiate(f.sharedMesh);var v=mapped.vertices;var ns=mapped.normals;var uv=new Vector2[v.Length];
                    for(int j=0;j<v.Length;j++){var p=f.transform.TransformPoint(v[j]);var no=f.transform.TransformDirection(ns[j]);uv[j]=Mathf.Abs(no.y)>.7f?new Vector2(p.x,p.z):Mathf.Abs(no.x)>.7f?new Vector2(p.z,p.y):new Vector2(p.x,p.y);}
                    mapped.uv=uv;mapped.RecalculateTangents();AssetDatabase.CreateAsset(mapped,uvPath);
                }
                f.sharedMesh=mapped;
            }
            if(glass)
            {r.sharedMaterial=M((id=="C-00"||id=="C-50")&&n.Contains("window")?"Clinic_FrostedGlass":"Observation_ClearGlass");r.shadowCastingMode=ShadowCastingMode.Off;Glazing(f,b,n.Contains("parapet")||n.Contains("front_glass"));return;}
            if(mirror){r.sharedMaterial=M("Brushed_Silver");return;}
            r.sharedMaterial=M(ceiling?"Ceiling_Ivory":floor?floorMat.name:"Cream_Plaster");
            if(n.Contains("track")||n.Contains("rail")){r.sharedMaterial=M("Brushed_Silver");return;}
            if(n.Contains("jamb")||n.Contains("lintel")){r.sharedMaterial=M("Pale_Oak");return;}
            if(ceiling){CeilingDetails(f,b);return;}
            if(floor){FloorEdge(f,b);return;}
            if(wall&&isCube){WallDetails(f,b);return;}
            if(n.Contains("hinge"))HingeDetails(f,b);
            if(n.Contains("support")||n.Contains("column")||n.Contains("pillar"))ColumnDetails(f,b);
            if(s.y<.5f&&s.x>.8f&&s.z>.8f)FloorEdge(f,b);
        }
        static void WallDetails(MeshFilter f,Bounds b)
        {
            bool alongX=b.size.x>=b.size.z;
            if(f.transform.parent&&f.transform.parent.name.Contains("Divider"))alongX=true;
            float u0=alongX?b.min.x:b.min.z,u1=alongX?b.max.x:b.max.z,depth=alongX?b.center.z:b.center.x,thick=alongX?b.size.z:b.size.x;
            var levels=floorBounds.Where(q=>q.max.x>=b.min.x-.25f&&q.min.x<=b.max.x+.25f&&q.max.z>=b.min.z-.25f&&q.min.z<=b.max.z+.25f).Select(q=>Mathf.Round(q.max.y*1000)/1000).Distinct().ToArray();
            foreach(float y in levels)
            {
                float lo=Mathf.Max(y+.13f,b.min.y),hi=Mathf.Min(y+1.02f,b.max.y);
                if(hi>lo+.01f&&!Hierarchy(f.transform).Contains("FixedDivider"))
                for(int side=-1;side<=1;side+=2)
                {
                    float d=depth+side*(thick*.5f+.003f);
                    PlaneBox(f.transform,"Wainscot",alongX,(u0+u1)/2,(lo+hi)/2,d,u1-u0,hi-lo,.009f,bandMat);
                    if(y+1.02f<=b.max.y+.002f&&y+1.02f>=b.min.y)
                    {
                        PlaneBox(f.transform,"Dado_Oak",alongX,(u0+u1)/2,y+1.035f,d+side*.008f,u1-u0,.045f,.025f,M("Pale_Oak"));
                        PlaneBox(f.transform,"Dado_Shadow",alongX,(u0+u1)/2,y+1.005f,d,u1-u0,.012f,.011f,M("Seal_Charcoal"));
                    }
                }
                if(y+.09f>=b.min.y&&y+.09f<=b.max.y)
                for(int side=-1;side<=1;side+=2)PlaneBox(f.transform,"Skirting_Oak",alongX,(u0+u1)/2,y+.065f,depth+side*(thick*.5f+.01f),u1-u0,.13f,.028f,M("Pale_Oak"));
            }
            // True wall boundary detection avoids drawing moldings across windows/door openings.
            if(b.size.y>.65f)
            {
                float y=b.max.y-.03f;bool covered=originals.Any(o=>o!=f&&!Ancestor(o.transform,"03_")&&Ancestor(o.transform,"01_")&&o.GetComponent<Renderer>().bounds.min.y<b.max.y+.03f&&o.GetComponent<Renderer>().bounds.max.y>b.max.y+.04f&&Vector2.Distance(new Vector2(o.GetComponent<Renderer>().bounds.center.x,o.GetComponent<Renderer>().bounds.center.z),new Vector2(b.center.x,b.center.z))<.04f);
                if(!covered&&b.max.y>2.3f)for(int side=-1;side<=1;side+=2)PlaneBox(f.transform,"Cornice_Oak",alongX,(u0+u1)/2,y,depth+side*(thick*.5f+.012f),u1-u0,.06f,.035f,M("Pale_Oak"));
            }
        }
        static void PlaneBox(Transform parent,string name,bool alongX,float u,float y,float d,float width,float height,float thickness,Material mat)
        {Box(parent,name,alongX?new Vector3(u,y,d):new Vector3(d,y,u),alongX?new Vector3(width,height,thickness):new Vector3(thickness,height,width),mat);}
        class WallFace { public MeshFilter f; public Bounds b; public bool alongX; public float d,t,u0,u1; }
        static void OpeningFrames()
        {
            var faces=originals.Where(f=>Ancestor(f.transform,"01_")).Select(f=>new WallFace{f=f,b=f.GetComponent<Renderer>().bounds}).ToArray();
            foreach(var q in faces)
            {
                q.alongX=q.b.size.x>=q.b.size.z;
                if(q.f.transform.parent&&q.f.transform.parent.name.Contains("Divider"))q.alongX=true;
                q.d=q.alongX?q.b.center.z:q.b.center.x;q.t=q.alongX?q.b.size.z:q.b.size.x;q.u0=q.alongX?q.b.min.x:q.b.min.z;q.u1=q.alongX?q.b.max.x:q.b.max.z;
            }
            foreach(var group in faces.GroupBy(q=>(q.alongX?"X":"Z")+Mathf.RoundToInt(q.d*1000)+"_"+Mathf.RoundToInt(q.t*1000)))
            {
                var parts=group.ToArray();if(parts.Length<3)continue;
                float[] us=parts.SelectMany(p=>new[]{p.u0,p.u1}).Select(v=>Mathf.Round(v*10000)/10000).Distinct().OrderBy(v=>v).ToArray();
                float[] ys=parts.SelectMany(p=>new[]{p.b.min.y,p.b.max.y}).Select(v=>Mathf.Round(v*10000)/10000).Distinct().OrderBy(v=>v).ToArray();
                int nx=us.Length-1,ny=ys.Length-1;var filled=new bool[nx,ny];var visited=new bool[nx,ny];
                for(int x=0;x<nx;x++)for(int y=0;y<ny;y++)
                {float u=(us[x]+us[x+1])/2,h=(ys[y]+ys[y+1])/2;filled[x,y]=parts.Any(p=>u>p.u0-.0001f&&u<p.u1+.0001f&&h>p.b.min.y-.0001f&&h<p.b.max.y+.0001f);}
                for(int x=0;x<nx;x++)for(int y=0;y<ny;y++)
                {
                    if(filled[x,y]||visited[x,y])continue;
                    var todo=new Queue<Vector2Int>();var cells=new List<Vector2Int>();todo.Enqueue(new Vector2Int(x,y));visited[x,y]=true;
                    while(todo.Count>0)
                    {
                        var c=todo.Dequeue();cells.Add(c);
                        foreach(var v in new[]{new Vector2Int(c.x+1,c.y),new Vector2Int(c.x-1,c.y),new Vector2Int(c.x,c.y+1),new Vector2Int(c.x,c.y-1)})
                        if(v.x>=0&&v.x<nx&&v.y>=0&&v.y<ny&&!visited[v.x,v.y]&&!filled[v.x,v.y]){visited[v.x,v.y]=true;todo.Enqueue(v);}
                    }
                    int x0=cells.Min(c=>c.x),x1=cells.Max(c=>c.x)+1,y0=cells.Min(c=>c.y),y1=cells.Max(c=>c.y)+1;
                    if(x0==0||x1==nx||y1==ny||cells.Count!=(x1-x0)*(y1-y0))continue;
                    float w=us[x1]-us[x0],h=ys[y1]-ys[y0];if(w<.4f||w>6||h<.4f||h>3.2f)continue;
                    var owner=parts.OrderBy(p=>Mathf.Abs(p.b.min.y-ys[y1])+Mathf.Abs((p.u0+p.u1)/2-(us[x0]+us[x1])/2)).First();
                    float trim=w<.9f?.028f:.068f;
                    for(int side=-1;side<=1;side+=2)
                    {
                        float d=owner.d+side*(owner.t*.5f+.018f);
                        PlaneBox(owner.f.transform,"Opening_Left_Oak",owner.alongX,us[x0]-trim*.5f,(ys[y0]+ys[y1])/2,d,trim,h,.042f,M("Pale_Oak"));
                        PlaneBox(owner.f.transform,"Opening_Right_Oak",owner.alongX,us[x1]+trim*.5f,(ys[y0]+ys[y1])/2,d,trim,h,.042f,M("Pale_Oak"));
                        PlaneBox(owner.f.transform,"Opening_Header_Oak",owner.alongX,(us[x0]+us[x1])/2,ys[y1]+trim*.5f,d,w+trim*2,trim,.042f,M("Pale_Oak"));
                    }
                }
            }
        }
        static void Glazing(MeshFilter f,Bounds b,bool rail)
        {
            bool alongX=b.size.x>b.size.z;float w=alongX?b.size.x:b.size.z,d=alongX?b.center.z:b.center.x,u=alongX?b.center.x:b.center.z,t=.05f;
            for(int side=-1;side<=1;side+=2)
            {
                PlaneBox(f.transform,"Glazing_Jamb",alongX,u+side*(w*.5f+t*.5f),b.center.y,d,t,b.size.y+.12f,.10f,M("Pale_Oak"));
                PlaneBox(f.transform,"Glass_Gasket",alongX,u+side*(w*.5f-.008f),b.center.y,d,.016f,b.size.y,.046f,M("Seal_Charcoal"));
            }
            PlaneBox(f.transform,"Glazing_Head",alongX,u,b.max.y+.025f,d,w+.10f,.05f,.10f,M("Pale_Oak"));
            PlaneBox(f.transform,rail?"Handrail_Oak":"Window_Sill_Oak",alongX,u,rail?b.max.y+.065f:b.min.y-.025f,d,w+.14f,rail?.065f:.05f,rail?.12f:.17f,M("Pale_Oak"));
            int divisions=Mathf.CeilToInt(w/(rail?1.4f:1.65f));
            for(int j=1;j<divisions;j++)PlaneBox(f.transform,"Slim_Mullion",alongX,u-w*.5f+w*j/divisions,b.center.y,d,rail?.028f:.038f,b.size.y,.065f,M(rail?"Champagne_Metal":"Pale_Oak"));
        }
        static void FloorEdge(MeshFilter f,Bounds b)
        {
            if(b.size.x<.5f||b.size.z<.5f)return;
            // An inlaid perimeter, only 2 mm above existing floor; no new traversable surface.
            float line=.025f,inset=.085f;
            for(int side=-1;side<=1;side+=2)
            {
                Box(f.transform,"Floor_Inlay",new Vector3(b.center.x,b.max.y+.001f,b.center.z+side*(b.extents.z-inset)),new Vector3(b.size.x-2*inset,.002f,line),M("Pale_Oak"));
                Box(f.transform,"Floor_Inlay",new Vector3(b.center.x+side*(b.extents.x-inset),b.max.y+.001f,b.center.z),new Vector3(line,.002f,b.size.z-2*inset),M("Pale_Oak"));
            }
        }
        static void CeilingDetails(MeshFilter f,Bounds b)
        {
            if(b.size.x<.8f||b.size.z<.8f||b.min.y<2)return;
            int nx=Mathf.Max(1,Mathf.FloorToInt(b.size.x/3.8f)),nz=Mathf.Max(1,Mathf.FloorToInt(b.size.z/3.8f));
            for(int x=0;x<nx;x++)for(int z=0;z<nz;z++)
            {
                float px=b.min.x+b.size.x*(x+.5f)/nx,pz=b.min.z+b.size.z*(z+.5f)/nz;
                float sx=Mathf.Min(1.5f,b.size.x/nx*.40f),sz=Mathf.Min(1.12f,b.size.z/nz*.40f);
                Box(f.transform,"Ceiling_Light_Shadow",new Vector3(px,b.min.y-.009f,pz),new Vector3(sx+.12f,.018f,sz+.12f),M("Seal_Charcoal"));
                Box(f.transform,"Ceiling_Light_Oak_Frame",new Vector3(px,b.min.y-.036f,pz),new Vector3(sx+.08f,.055f,sz+.08f),M("Pale_Oak"));
                var diffuser=Box(f.transform,"Ceiling_Light_Diffuser",new Vector3(px,b.min.y-.067f,pz),new Vector3(sx,.012f,sz),M("Warm_Light_Diffuser"));
                diffuser.GetComponent<Renderer>().shadowCastingMode=ShadowCastingMode.Off;
                var light=new GameObject("ART_Ceiling_Light");light.transform.position=new Vector3(px,b.min.y-.18f,pz);light.transform.SetParent(f.transform,true);
                var l=light.AddComponent<Light>();l.type=LightType.Point;l.color=Hex("FFF4E5");l.intensity=2.8f+Mathf.Max(0,b.min.y-3)*.8f;l.range=Mathf.Max(5,b.min.y*1.65f);l.shadows=LightShadows.None;l.bounceIntensity=1;
            }
            for(int side=-1;side<=1;side+=2)
            {
                Box(f.transform,"Ceiling_Cove",new Vector3(b.center.x,b.min.y-.026f,b.center.z+side*(b.extents.z-.035f)),new Vector3(b.size.x,.052f,.07f),M("Pale_Oak"));
                Box(f.transform,"Ceiling_Cove",new Vector3(b.center.x+side*(b.extents.x-.035f),b.min.y-.026f,b.center.z),new Vector3(.07f,.052f,b.size.z),M("Pale_Oak"));
            }
        }
        static void ColumnDetails(MeshFilter f,Bounds b)
        {
            if(b.size.y<1||b.size.x>1.3f||b.size.z>1.3f)return;
            Box(f.transform,"Column_Plinth",new Vector3(b.center.x,b.min.y+.065f,b.center.z),new Vector3(b.size.x+.04f,.13f,b.size.z+.04f),M("Pale_Oak"));
            Box(f.transform,"Column_Capital",new Vector3(b.center.x,b.max.y-.06f,b.center.z),new Vector3(b.size.x+.045f,.12f,b.size.z+.045f),M("Cream_Plaster"));
        }
        static void HingeDetails(MeshFilter f,Bounds b)
        {
            // Keep the hollow low passage: the decorative collars start above it.
            for(float y=b.min.y+.9f;y<b.max.y-.1f;y+=.82f)
            {
                var g=new GameObject("ART_Hinge_Collar");g.transform.position=new Vector3(b.center.x,y,b.center.z);g.transform.SetParent(f.transform,true);g.isStatic=true;
                string path=ArtRoot+"/Meshes/HingeCollar.asset";var mesh=AssetDatabase.LoadAssetAtPath<Mesh>(path);
                if(!mesh)
                {
                    var v=new List<Vector3>();var uv=new List<Vector2>();var ts=new List<int>();int count=96;float radius=b.size.x*.5f+.006f;
                    for(int j=0;j<=count;j++)for(int k=0;k<4;k++)
                    {float a=j*Mathf.PI*2/count,rad=k<2?radius:radius-.016f,h=(k%2==0?-.012f:.012f);v.Add(new Vector3(Mathf.Cos(a)*rad,h,Mathf.Sin(a)*rad));uv.Add(new Vector2(j/(float)count,k/3f));}
                    for(int j=0;j<count;j++)for(int k=0;k<4;k++){int a=j*4+k,c=j*4+(k+1)%4;ts.AddRange(new[]{a,c,c+4,a,c+4,a+4});}
                    mesh=new Mesh{name="Hinge_Collar_96"};mesh.SetVertices(v);mesh.SetUVs(0,uv);mesh.SetTriangles(ts,0);mesh.RecalculateNormals();mesh.RecalculateTangents();AssetDatabase.CreateAsset(mesh,path);
                }
                g.transform.localScale=new Vector3(1/f.transform.lossyScale.x,1/f.transform.lossyScale.y,1/f.transform.lossyScale.z);g.AddComponent<MeshFilter>().sharedMesh=mesh;g.AddComponent<MeshRenderer>().sharedMaterial=M("Champagne_Metal");
            }
        }
        static void FinishScene(string path)
        {
            var original=SceneManager.GetActiveScene();var loaded=Enumerable.Range(0,SceneManager.sceneCount).Select(SceneManager.GetSceneAt).FirstOrDefault(s=>s.path==path);
            bool wasLoaded=loaded.IsValid();var scene=wasLoaded?loaded:EditorSceneManager.OpenScene(path,OpenSceneMode.Additive);
            try
            {
                if(wasLoaded&&scene.isDirty)throw new Exception("Unsaved scene: "+path);
                SceneManager.SetActiveScene(scene);
                RenderSettings.ambientMode=AmbientMode.Trilight;RenderSettings.ambientSkyColor=Hex("B8ADA0");RenderSettings.ambientEquatorColor=Hex("938879");RenderSettings.ambientGroundColor=Hex("6D655A");RenderSettings.ambientIntensity=1;
                foreach(var env in scene.GetRootGameObjects().Where(g=>g.name.StartsWith("_PreviewEnvironment")))
                foreach(var light in env.GetComponentsInChildren<Light>(true))
                {light.color=Hex("FFF0DC");if(light.type==LightType.Directional){light.intensity=.55f;light.shadows=LightShadows.Soft;}else light.intensity=1.4f;}
                var arch=scene.GetRootGameObjects().First(g=>g.GetComponentsInChildren<Transform>(true).Any(t=>t.name.StartsWith("01_Walls")));
                var materials=arch.GetComponentsInChildren<Renderer>(true).SelectMany(r=>r.sharedMaterials).Where(m=>m).Distinct().ToArray();
                if(materials.Any(m=>m.shader==null||m.shader.name=="Hidden/InternalErrorShader"))throw new Exception("Invalid material: "+path);
                if(!PrefabUtility.IsPartOfPrefabInstance(arch))throw new Exception("Lost prefab link: "+path);
                EditorSceneManager.MarkSceneDirty(scene);EditorSceneManager.SaveScene(scene);
                report.Add(Path.GetFileNameWithoutExtension(path)+"\tSCENE\t"+arch.GetComponentsInChildren<Renderer>(true).Length+"\t"+materials.Length+"\tURP/material/prefab link valid");
            }
            finally {if(!wasLoaded)EditorSceneManager.CloseScene(scene,true);if(original.IsValid()&&original.isLoaded)SceneManager.SetActiveScene(original);}
        }
        static string F(float f) {return f.ToString("0.######",Inv);}
        static void ExportObj(GameObject go,string prefabPath)
        {
            string chapter=Path.GetFileName(Path.GetDirectoryName(prefabPath)),stem=Path.GetFileNameWithoutExtension(prefabPath);
            string directory="Exports/ShiftArchitecture/"+chapter;Directory.CreateDirectory(directory);
            Directory.CreateDirectory("Exports/ShiftArchitecture/Textures");
            var obj=new StringBuilder("# Shift architectural art, metres, Y up\nmtllib "+stem+".mtl\n");var materials=new Dictionary<string,Material>();int offset=1;
            foreach(var f in go.GetComponentsInChildren<MeshFilter>(true))
            {
                var mesh=f.sharedMesh;var renderer=f.GetComponent<Renderer>();if(!mesh||!renderer)continue;
                var mat=renderer.sharedMaterial;string name=mat?mat.name:"Default";if(mat)materials[name]=mat;
                obj.Append("g ").Append(Hierarchy(f.transform).Replace(' ','_')).Append("\nusemtl ").Append(name).Append('\n');
                foreach(var v in mesh.vertices){var w=f.transform.TransformPoint(v);obj.Append("v "+F(w.x)+" "+F(w.y)+" "+F(w.z)+"\n");}
                var uvs=mesh.uv;for(int j=0;j<mesh.vertexCount;j++){var u=uvs.Length>j?uvs[j]:Vector2.zero;obj.Append("vt "+F(u.x)+" "+F(u.y)+"\n");}
                foreach(var n in mesh.normals){var w=f.transform.worldToLocalMatrix.transpose.MultiplyVector(n).normalized;obj.Append("vn "+F(w.x)+" "+F(w.y)+" "+F(w.z)+"\n");}
                var tri=mesh.triangles;for(int j=0;j<tri.Length;j+=3){obj.Append('f');for(int k=0;k<3;k++){int v=tri[j+k]+offset;obj.Append(" "+v+"/"+v+"/"+v);}obj.Append('\n');}offset+=mesh.vertexCount;
            }
            File.WriteAllText(directory+"/"+stem+".obj",obj.ToString(),new UTF8Encoding(false));
            var mtl=new StringBuilder();foreach(var pair in materials)
            {
                var m=pair.Value;var c=m.HasProperty("_BaseColor")?m.GetColor("_BaseColor"):Color.white;
                mtl.Append("newmtl "+pair.Key+"\nKd "+F(c.r)+" "+F(c.g)+" "+F(c.b)+"\nd "+F(c.a)+"\nNs "+F(m.GetFloat("_Smoothness")*128)+"\n");
                if(m.HasProperty("_BaseMap")&&m.GetTexture("_BaseMap")){var source=AssetDatabase.GetAssetPath(m.GetTexture("_BaseMap"));File.Copy(source,"Exports/ShiftArchitecture/Textures/"+Path.GetFileName(source),true);mtl.Append("map_Kd ../Textures/"+Path.GetFileName(source)+"\n");}
                if(m.HasProperty("_BumpMap")&&m.GetTexture("_BumpMap")){var source=AssetDatabase.GetAssetPath(m.GetTexture("_BumpMap"));File.Copy(source,"Exports/ShiftArchitecture/Textures/"+Path.GetFileName(source),true);mtl.Append("map_Bump ../Textures/"+Path.GetFileName(source)+"\n");}
                if(m.IsKeywordEnabled("_EMISSION")){var e=m.GetColor("_EmissionColor");mtl.Append("Ke "+F(e.r)+" "+F(e.g)+" "+F(e.b)+"\n");}mtl.Append('\n');
            }
            File.WriteAllText(directory+"/"+stem+".mtl",mtl.ToString(),new UTF8Encoding(false));
        }
    }
}
