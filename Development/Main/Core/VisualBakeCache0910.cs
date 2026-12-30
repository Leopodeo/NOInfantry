using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // Baked presentation assets only. Only use the cache with the exact source
    // visual pack; no native game meshes, textures, materials, or colliders are exported.
    internal static class VisualBakeCache0910
    {
        private const string PackHash="02F465A56F5A40DB7DFFAD44B47062B3E5047E1A903B6175B70110C294822D7F";
        private const string Format="NOINF0910-ART1";
        private static bool checkedPack,packOk;
        private static string DirectoryPath=>Path.Combine(Path.GetDirectoryName(Plugin.Instance.Info.Location),"VisualBake_0.9.10");
        private static bool Export=>Environment.GetEnvironmentVariable("NOINF_VISUAL_BAKE_EXPORT")=="1"&&
            Environment.GetEnvironmentVariable("NO_INFANTRY_SELFTEST")=="1"&&Environment.GetCommandLineArgs().Contains("--infantry-passenger-bake0910");
        private static bool Ready()
        {
            if(checkedPack)return packOk;
            checkedPack=true;
            try
            {
                if(!Directory.Exists(DirectoryPath)&&!Export)return false;
                var packs=Directory.GetFiles(BepInEx.Paths.PluginPath,"NOInfantryVisuals_0.8.35.nobp",SearchOption.AllDirectories);
                if(packs.Length==0)return false;
                packOk=true;
                foreach(string pack in packs)
                    using(var stream=File.OpenRead(pack))using(var hash=SHA256.Create())
                        if(BitConverter.ToString(hash.ComputeHash(stream)).Replace("-","")!=PackHash){packOk=false;break;}
                if(packOk&&Export)Directory.CreateDirectory(DirectoryPath);
                if(packOk)Plugin.Log.LogInfo("Visual bake cache uses the exact verified original art pack.");
                else Plugin.Log.LogWarning("Visual bake cache ignored: original authored art pack differs.");
            }
            catch(Exception e){Plugin.Log.LogWarning("Visual bake cache unavailable: "+e.Message);}
            return packOk;
        }
        private static string Key(string kind,string name)
        {
            using(var h=SHA256.Create())return kind+"-"+BitConverter.ToString(h.ComputeHash(Encoding.UTF8.GetBytes(name))).Replace("-","").Substring(0,24)+".bin.gz";
        }
        private static bool Authored(Mesh m)
        {
            if(!m)return false;
            string n=m.name;
            return n.EndsWith("_IbisTrim",StringComparison.Ordinal)||n.EndsWith("_IbisHeadless",StringComparison.Ordinal)||n.StartsWith("SoldierMesh_",StringComparison.Ordinal);
        }
        private static string MeshKey(Mesh m)=>Key("mesh",m.name+"|"+m.vertexCount+"|"+m.subMeshCount+"|"+m.bindposeCount+"|"+string.Join(",",Enumerable.Range(0,m.subMeshCount).Select(i=>m.GetIndexCount(i))));
        private static void V(BinaryWriter w,Vector3 v){w.Write(v.x);w.Write(v.y);w.Write(v.z);}
        private static Vector3 V(BinaryReader r)=>new Vector3(r.ReadSingle(),r.ReadSingle(),r.ReadSingle());
        internal static Mesh ReadMesh(Mesh source)
        {
            if(!Authored(source)||!Ready())return null;
            string path=Path.Combine(DirectoryPath,MeshKey(source));if(!File.Exists(path))return null;
            Mesh mesh=null;
            try
            {
                using(var file=File.OpenRead(path))using(var gz=new GZipStream(file,CompressionMode.Decompress))using(var r=new BinaryReader(gz))
                {
                    if(r.ReadString()!=Format||r.ReadString()!=source.name||r.ReadInt32()!=source.vertexCount)throw new IOException("Mesh source mismatch");
                    int size=r.ReadInt32();if(size<source.vertexCount||size>source.vertexCount*4)throw new IOException("Invalid baked mesh size");
                    var vs=new Vector3[size];var ns=new Vector3[size];var ts=new Vector4[size];var uv=new Vector2[size];var ws=new BoneWeight[size];
                    for(int i=0;i<size;i++){vs[i]=V(r);ns[i]=V(r);ts[i]=new Vector4(r.ReadSingle(),r.ReadSingle(),r.ReadSingle(),r.ReadSingle());uv[i]=new Vector2(r.ReadSingle(),r.ReadSingle());ws[i]=new BoneWeight{boneIndex0=r.ReadInt32(),boneIndex1=r.ReadInt32(),boneIndex2=r.ReadInt32(),boneIndex3=r.ReadInt32(),weight0=r.ReadSingle(),weight1=r.ReadSingle(),weight2=r.ReadSingle(),weight3=r.ReadSingle()};}
                    int count=r.ReadInt32();if(count!=source.subMeshCount)throw new IOException("Submesh mismatch");
                    mesh=new Mesh{name=source.name+" / refined sleeve fit",indexFormat=size>65535?IndexFormat.UInt32:source.indexFormat};
                    mesh.vertices=vs;mesh.normals=ns;mesh.tangents=ts;mesh.uv=uv;mesh.bindposes=source.bindposes;mesh.boneWeights=ws;mesh.subMeshCount=count;
                    for(int i=0;i<count;i++){int len=r.ReadInt32();if(len<0||len>source.GetIndexCount(i)*4)throw new IOException("Invalid triangle count");var indices=new int[len];for(int j=0;j<len;j++){indices[j]=r.ReadInt32();if(indices[j]<0||indices[j]>=size)throw new IOException("Invalid index");}mesh.SetTriangles(indices,i,false);}
                    mesh.RecalculateBounds();
                }
                Plugin.Log.LogInfo("Loaded baked visual mesh "+source.name+" ("+mesh.vertexCount+" vertices).");return mesh;
            }
            catch(Exception e){if(mesh)UnityEngine.Object.Destroy(mesh);Plugin.Log.LogWarning("Baked mesh fallback: "+source.name+" "+e.Message);return null;}
        }
        internal static void ExportMesh(Mesh source,Mesh result)
        {
            if(!Export||!Authored(source)||!Ready()||!result||result==source)return;
            string path=Path.Combine(DirectoryPath,MeshKey(source));if(File.Exists(path))return;
            using(var file=File.Create(path))using(var gz=new GZipStream(file,System.IO.Compression.CompressionLevel.Optimal))using(var w=new BinaryWriter(gz))
            {
                var vs=result.vertices;var ns=result.normals;var ts=result.tangents;var uv=result.uv;var ws=result.boneWeights;
                if(vs.Length!=ns.Length||vs.Length!=ts.Length||vs.Length!=uv.Length||vs.Length!=ws.Length)throw new IOException("Incomplete mesh streams");
                w.Write(Format);w.Write(source.name);w.Write(source.vertexCount);w.Write(vs.Length);
                for(int i=0;i<vs.Length;i++){V(w,vs[i]);V(w,ns[i]);w.Write(ts[i].x);w.Write(ts[i].y);w.Write(ts[i].z);w.Write(ts[i].w);w.Write(uv[i].x);w.Write(uv[i].y);var b=ws[i];w.Write(b.boneIndex0);w.Write(b.boneIndex1);w.Write(b.boneIndex2);w.Write(b.boneIndex3);w.Write(b.weight0);w.Write(b.weight1);w.Write(b.weight2);w.Write(b.weight3);}
                w.Write(result.subMeshCount);for(int i=0;i<result.subMeshCount;i++){var inds=result.GetTriangles(i);w.Write(inds.Length);foreach(int j in inds)w.Write(j);}
            }
            Plugin.Log.LogInfo("Exported authored baked mesh "+source.name);
        }
        internal static Texture2D ReadTexture(string key,int width,int height,bool linear)
        {
            if(!Ready())return null;
            string path=Path.Combine(DirectoryPath,Key("texture",key));if(!File.Exists(path))return null;
            Texture2D tex=null;
            try
            {
                using(var file=File.OpenRead(path))using(var gz=new GZipStream(file,CompressionMode.Decompress))using(var r=new BinaryReader(gz))
                {
                    if(r.ReadString()!=Format||r.ReadString()!=key||r.ReadInt32()!=width||r.ReadInt32()!=height||r.ReadBoolean()!=linear)throw new IOException("Texture cache mismatch");
                    int size=checked(width*height*4);var raw=r.ReadBytes(size);if(raw.Length!=size)throw new IOException("Texture cache incomplete");
                    tex=new Texture2D(width,height,TextureFormat.RGBA32,true,linear);tex.SetPixelData(raw,0);
                }
                Plugin.Log.LogInfo("Loaded baked texture "+key);return tex;
            }
            catch(Exception e){if(tex)UnityEngine.Object.Destroy(tex);Plugin.Log.LogWarning("Baked texture fallback: "+key+" "+e.Message);return null;}
        }
        internal static void ExportTexture(string key,int width,int height,bool linear,Color32[] data)
        {
            if(!Export||!Ready())return;
            string path=Path.Combine(DirectoryPath,Key("texture",key));if(File.Exists(path))return;
            if(data.Length!=width*height)throw new IOException("Texture data mismatch");
            var raw=new byte[checked(data.Length*4)];
            for(int i=0;i<data.Length;i++){int j=i*4;raw[j]=data[i].r;raw[j+1]=data[i].g;raw[j+2]=data[i].b;raw[j+3]=data[i].a;}
            using(var file=File.Create(path))using(var gz=new GZipStream(file,System.IO.Compression.CompressionLevel.Optimal))using(var w=new BinaryWriter(gz))
            {w.Write(Format);w.Write(key);w.Write(width);w.Write(height);w.Write(linear);w.Write(raw);}
            Plugin.Log.LogInfo("Exported authored baked texture "+key);
        }
    }
}
