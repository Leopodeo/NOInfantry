using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // The game's long-range shadows lose heels and toes at their near edge.
    // One dynamic batch for the contact areas within 24 m of the camera.
    // Reuse the same surface sample and boot geometry as the ankle constraints.
    [DefaultExecutionOrder(3900)]
    internal sealed class FootContactShade:MonoBehaviour
    {
        private const int Capacity=224;
        private static int frame,count,layer;
        private static readonly Vector3[] vertices=new Vector3[4*Capacity];
        private static readonly Color32[] tint=new Color32[4*Capacity];
        private Mesh mesh;
        private Material material;
        private Texture2D gradient;
        private int[] triangles;
        private bool missing;

        internal static void Record(Vector3 position,Vector3 heading,Vector3 normal,float opacity,int rendererLayer)
        {
            if(opacity<.012f)return;
            if(frame!=Time.frameCount){count=0;frame=Time.frameCount;layer=rendererLayer;}
            if(count==Capacity)return;
            var front=Vector3.ProjectOnPlane(heading,normal).normalized;
            var side=Vector3.Cross(normal,front)*.164f;
            var middle=position+normal*.011f+front*.044f;
            var toe=front*.254f;
            int k=count++*4;
            vertices[k]=middle-side-toe;
            vertices[k+1]=middle-side+toe;
            vertices[k+2]=middle+side+toe;
            vertices[k+3]=middle+side-toe;
            tint[k]=tint[k+1]=tint[k+2]=tint[k+3]=new Color32(9,8,7,(byte)(170*Mathf.Clamp01(opacity)));
        }

        private void Create()
        {
            var shader=Shader.Find("Sprites/Default");
            if(shader==null||!shader.isSupported){missing=true;return;}
            const int size=48;
            gradient=new Texture2D(size,size,TextureFormat.RGBA32,false,true)
                {name="Infantry contact falloff",wrapMode=TextureWrapMode.Clamp,filterMode=FilterMode.Bilinear};
            var colors=new Color32[size*size];
            for(int y=0;y<size;y++)for(int x=0;x<size;x++)
            {
                float u=2f*(x+.5f)/size-1,v=2f*(y+.5f)/size-1;
                float r=Mathf.Max(0,1-u*u-v*v);
                colors[y*size+x]=new Color32(255,255,255,(byte)(255*r*r));
            }
            gradient.SetPixels32(colors);gradient.Apply(false,true);
            material=new Material(shader){name="Infantry ground contact",mainTexture=gradient,renderQueue=2985};
            mesh=new Mesh{name="Near boot contacts"};mesh.MarkDynamic();
            triangles=new int[6*Capacity];
            var uv=new Vector2[vertices.Length];
            for(int q=0;q<Capacity;q++)
            {
                int i=q*4,j=q*6;
                uv[i]=Vector2.zero;uv[i+1]=Vector2.up;uv[i+2]=Vector2.one;uv[i+3]=Vector2.right;
                triangles[j]=i;triangles[j+1]=triangles[j+3]=i+1;
                triangles[j+2]=triangles[j+5]=i+3;triangles[j+4]=i+2;
            }
            mesh.vertices=vertices;mesh.uv=uv;
        }

        private void LateUpdate()
        {
            if(frame!=Time.frameCount||count==0||missing)return;
            if(!mesh)Create();
            if(!mesh||!material)return;
            mesh.vertices=vertices;mesh.colors32=tint;
            mesh.SetTriangles(triangles,0,6*count,0,false);
            var bounds=new Bounds(vertices[0],Vector3.one);
            for(int i=4;i<count*4;i+=4)bounds.Encapsulate(vertices[i]);
            bounds.Expand(1.2f);mesh.bounds=bounds;
            Graphics.DrawMesh(mesh,Matrix4x4.identity,material,layer,null,0,null,ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
        }

        private void OnDestroy()
        {
            if(mesh)Destroy(mesh);
            if(material)Destroy(material);
            if(gradient)Destroy(gradient);
            count=0;frame=-1;
        }
    }
}