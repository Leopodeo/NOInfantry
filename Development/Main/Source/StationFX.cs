using HarmonyLib;
using UnityEngine;
using UnityEngine.Rendering;
using Object=UnityEngine.Object;

namespace NOInfantry.Squads
{
    internal static partial class VcsShotFX
    {
        // Set the per-round visual arguments on the native tracer. Leave
        // velocity, damage and the autonomous gun's tracer schedule alone.
        internal static float TracerScale{get;private set;}
        internal static float TracerWidth=>TracerScale*.45f; // Native transverse scale before distance/FOV compensation
        internal static int BrightTracers{get;private set;}
        [HarmonyPatch(typeof(BulletSim),"AddBullet")]
        static class HotLink
        {
            [HarmonyPriority(Priority.First)]
            static void Prefix(Gun ___gun,ref bool __4,ref float __5,ref Color __6)
            {
                if(!___gun)return;
                int kind=VcsFortification.Driver(___gun)!=null?4:VcsBore.Kind(___gun);
                if(kind<0&&VcsDirectLoad.Station&&VcsLink.Local)
                {
                    var s=VcsLink.Local;int i=VcsLink.Index;
                    if((uint)i<s.Members.Length)
                    {
                        var m=s.Members[i];
                        if(m.Weapon==___gun||FieldOperators.For(m)?.Field?.Gun==___gun)
                            kind=VcsDirectLoad.Kind;
                    }
                }
                if(kind!=0&&kind!=1&&kind!=4)return;
                // One cached HDR colour per calibre.
                __4=true;
                __5=TracerScale=kind==4?1.55f:kind==1?2.36f:3.08f;
                __6=kind==4?new Color(4.2f,1.52f,.37f,1):
                    kind==1?new Color(5.4f,2.38f,.51f,1):new Color(6.32f,2.85f,.79f,1);
                BrightTracers++;
            }
        }

        // Two independent short-lived flames keep a twin gun's bursts from
        // jumping sideways. Three crossed gas jets remain visible in profile
        // and a radial core is visible from the gunner's end.
        sealed class Gas
        {
            internal Transform origin;
            internal Material material;
            internal Light light;
            internal int shot;
            internal float born,life,spread,reach;
        }
        static readonly Gas[] flames=new Gas[2];
        static Mesh flame;
        static Texture2D gasTexture;
        static int recent;
        internal static bool StationVisible=>flames[recent]?.origin&&flames[recent].origin.gameObject.activeInHierarchy;
        internal static Vector3 FlashPosition=>StationVisible?flames[recent].origin.position:Vector3.zero;
        static Mesh Burst()
        {
            const int planes=5;
            var v=new Vector3[planes*4];var uv=new Vector2[v.Length];
            var colors=new Color[v.Length];var ix=new int[planes*6];
            void Sheet(int n,Vector3 c,Vector3 x,Vector3 y,Color tint)
            {
                int j=n*4,k=n*6;
                v[j]=c-x-y;v[j+1]=c+x-y;v[j+2]=c+x+y;v[j+3]=c-x+y;
                uv[j]=Vector2.zero;uv[j+1]=Vector2.right;uv[j+2]=Vector2.one;uv[j+3]=Vector2.up;
                for(int i=0;i<4;i++)colors[j+i]=tint;
                ix[k]=j;ix[k+1]=j+2;ix[k+2]=j+1;ix[k+3]=j;ix[k+4]=j+2;ix[k+5]=j+3;
            }
            Vector3 x=Vector3.right,y=Vector3.up,z=Vector3.forward;
            Sheet(0,z*.055f,x*.44f,y*.44f,Color.white);
            Sheet(1,z*.171f,x*.65f,y*.65f,new Color(1,.79f,.51f,.79f));
            for(int i=0;i<3;i++)
            {
                var outwards=Quaternion.AngleAxis(60*i,z)*y;
                Sheet(2+i,z*(.382f+.032f*i),z*(.52f+.031f*i),outwards*.372f,new Color(1,.88f,.72f,.96f));
            }
            var m=new Mesh{name="VCS / Vented muzzle gases",hideFlags=HideFlags.DontSave};
            m.vertices=v;m.uv=uv;m.colors=colors;m.triangles=ix;
            m.RecalculateBounds();m.UploadMeshData(true);return m;
        }
        static Gas MakeGas()
        {
            var shader=Shader.Find("Sprites/Default");
            if(!shader||!shader.isSupported)return null;
            if(!flame)flame=Burst();
            if(!gasTexture)gasTexture=Flare();
            var point=new GameObject("VCS / Bore flash"){hideFlags=HideFlags.DontSave};
            point.SetActive(false);
            point.AddComponent<MeshFilter>().sharedMesh=flame;
            var draw=point.AddComponent<MeshRenderer>();
            var gas=new Gas{origin=point.transform,light=point.AddComponent<Light>(),
                material=new Material(shader){name="VCS / Incandescent gas",mainTexture=gasTexture,
                    hideFlags=HideFlags.DontSave,renderQueue=(int)RenderQueue.Transparent+41}};
            draw.sharedMaterial=gas.material;
            draw.shadowCastingMode=ShadowCastingMode.Off;draw.receiveShadows=false;
            draw.motionVectorGenerationMode=MotionVectorGenerationMode.ForceNoMotion;
            gas.light.type=LightType.Point;gas.light.shadows=LightShadows.None;
            gas.light.color=new Color(1,.51f,.19f);return gas;
        }
        static bool StationFX(Squad s,int index,int fired,Camera camera)
        {
            bool fort=s&&s.Members!=null&&(uint)index<s.Members.Length&&VcsFortification.Selected(s.Members[index]);
            bool rapid=fort||VcsDirectLoad.Station&&VcsDirectLoad.Kind!=2;
            bool tube=VcsHowitzer.Station||VcsCannonLoad.Station&&VcsKit.Slot==2;
            if(!rapid&&!tube)
            {
                if(flame)DropStation();
                return false;
            }
            if(!camera||!s||s.Mode!=SquadMode.Ground||s!=VcsLink.Local||(uint)index>=s.Members.Length||
                VcsView.Blocked||Vcs.Roster||DynamicMap.mapMaximized)
            {
                for(int i=0;i<flames.Length;i++)
                    if(flames[i]?.origin){flames[i].life=0;flames[i].origin.gameObject.SetActive(false);}
                return true;
            }
            float now=Time.time;int kind=fort?4:tube?-1:VcsDirectLoad.Kind;
            var member=s.Members[index];
            if(fired>0)
            {
                for(int i=(kind==VcsRecoilless.FeedKind||kind==0&&fired>1?1:0);i>=0;i--)
                {
                    bool vented=kind==VcsRecoilless.FeedKind;
                    int shot=VcsLink.Shots-(vented?0:i);
                    recent=vented?i:kind==0?shot&1:0;
                    var gas=flames[recent]??=MakeGas();
                    if(gas==null)continue;
                    gas.born=now;gas.shot=shot;
                    gas.life=vented?(i==1?.091f:.079f):kind<0?.125f:kind==4?.067f:kind==1?.046f:.078f;
                    gas.light.range=vented?(i==1?3.4f:6.1f):kind<0?8.7f:kind==4?2.75f:4.7f;
                    float variation=1+.1f*Mathf.Sin(shot*43.74f);
                    gas.spread=(vented?(i==1?.52f:.95f):kind<0?1.53f:kind==4?.35f:kind==1?.51f:.63f)*variation;
                    gas.reach=(vented?(i==1?.97f:1.28f):kind<0?2.26f:kind==4?.45f:kind==1?.69f:.86f)*variation;
                }
            }
            for(int i=0;i<flames.Length;i++)
            {
                var gas=flames[i];if(gas==null||!gas.origin)continue;
                float age=now-gas.born;
                if(age<0||age>=gas.life||!VcsBore.Visual(member,gas.shot,out var tip,out var dir))
                {
                    if(gas.origin.gameObject.activeSelf)gas.origin.gameObject.SetActive(false);
                    continue;
                }
                if(i==1&&kind==VcsRecoilless.FeedKind)
                {
                    tip-=dir*(VcsRecoilless.Length+.554f);
                    dir=-dir;
                }
                float t=age/gas.life,heat=(1-t)*(1-t);
                var rotation=Quaternion.LookRotation(dir)*Quaternion.AngleAxis(gas.shot*137.51f+68*t,Vector3.forward);
                gas.origin.SetPositionAndRotation(tip,rotation);
                float r=gas.spread*(1+t*.66f);
                gas.origin.localScale=new Vector3(r,r,gas.reach*(1+.49f*t));
                gas.material.color=new Color(3.0f,1.74f+.54f*heat,.81f+heat*.49f,heat);
                gas.light.intensity=(kind<0?9.8f:kind==4?2.38f:4.45f)*heat;
                if(!gas.origin.gameObject.activeSelf)gas.origin.gameObject.SetActive(true);
            }
            return true;
        }
        static void DropStation()
        {
            for(int i=0;i<flames.Length;i++)
            {
                var gas=flames[i];if(gas==null)continue;
                if(gas.origin){gas.origin.gameObject.SetActive(false);Object.Destroy(gas.origin.gameObject);}
                if(gas.material)Object.Destroy(gas.material);
                flames[i]=null;
            }
            if(flame)Object.Destroy(flame);
            if(gasTexture)Object.Destroy(gasTexture);
            flame=null;gasTexture=null;recent=0;
        }
    }
}
