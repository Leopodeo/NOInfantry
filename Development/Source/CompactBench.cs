using UnityEngine;
using UnityEngine.Rendering;
using Bays = NOInfantry.Squads.CargoBayOccupancy.Bays;

namespace NOInfantry.Squads
{
    // One shared draw per usable bench. These live on the visual side only:
    // no collider, Rigidbody, damage component or entry in the cargo roster.
    internal sealed class CompactBench : MonoBehaviour
    {
        private Aircraft ship;
        private MeshRenderer port,starboard;
        private float refresh;
        private bool outward;
        internal static void Attach(Aircraft a)
        {
            if(!a||GameManager.IsHeadless||SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null||
                !CompactAirTransport.Is(a.definition)||a.GetComponent<CompactBench>()!=null)return;
            var holder=a.gameObject.AddComponent<CompactBench>();
            holder.ship=a;
            holder.outward=CompactAirTransport.Vandal(a.definition);
        }
        private void LateUpdate()
        {
            if(!ship||Time.unscaledTime<refresh)return;
            refresh=Time.unscaledTime+.32f;
            // Do not install anything in a bay reserved by the aircraft mod.
            bool occupied=!ship.disabled&&ship.weaponStations!=null&&
                InfantryViewCache.Near(ship.transform.position,500f)&&Transport.SeatsUsed(ship)>0;
            Bays busy=occupied?CargoBayOccupancy.NativeLoadout(ship,ship.loadout):Bays.Unknown;
            Set(ref port,-1,busy==Bays.None||busy==Bays.Starboard);
            Set(ref starboard,1,busy==Bays.None||busy==Bays.Port);
        }
        private void Set(ref MeshRenderer row,int side,bool active)
        {
            if(!row)
            {
                if(!active)return;
                ModelAssets.Init();
                bool backToBack=outward;
                var mesh=ModelAssets.Get(backToBack?"Keel jump seats 0922":"Cabin sling seats 0922",
                    b=>Build(b,backToBack));
                row=ModelAssets.MeshObject("NO Infantry folding web seats",transform,
                    new Vector3(side*(backToBack?.37f:.512f),Cabin.For(ship).Floor,backToBack?1.21f:.66f),mesh);
                row.gameObject.layer=ship.gameObject.layer;
                row.shadowCastingMode=ShadowCastingMode.Off;
                if(side<0)row.transform.localRotation=Quaternion.Euler(0,180f,0);
            }
            if(row.enabled!=active)row.enabled=active;
        }
        private static void Build(MeshBuild b,bool outward)
        {
            float pitch=outward?.77f:.70f;
            float top=outward?.315f:.195f;
            float post=outward?-.197f:.155f;
            Vector3 P(float x,float y,float z)=>new Vector3(x,y,z);
            b.Cylinder(P(post,top-.065f,-1.47f*pitch-.23f),P(post,top-.065f,1.47f*pitch+.23f),.022f,10,7);
            for(int i=0;i<4;i++)
            {
                float z=(i-1.5f)*pitch;
                // Thin dark seat pans and woven pads stay below the knees and
                // clear of the sill. The hinged Vepr wall cannot take a backrest.
                b.BevelBox(P(0,top-.064f,z),P(.365f,.052f,.488f),2,.008f);
                b.BevelBox(P(0,top-.023f,z),P(.356f,.048f,.473f),1,.009f);
                foreach(int dir in new[]{-1,1})
                {
                    float d=z+.19f*dir;
                    b.Cylinder(P(post,.018f,d),P(post,top-.056f,d),.015f,10,6);
                    b.Cylinder(P(post,.037f,d),P(-post*.82f,top-.068f,d),.013f,10,6);
                    b.Box(P(post,.016f,d),P(.074f,.03f,.084f),2);
                    if(outward)b.Box(P(-.216f,top+.282f,d),P(.024f,.67f,.06f),1);
                }
                if(outward)
                {
                    for(int j=0;j<4;j++)b.Box(P(-.208f,top+.14f*j+.093f,z),P(.023f,.066f,.42f),5);
                    b.Cylinder(P(-.216f,top+.612f,z-.226f),P(-.216f,top+.612f,z+.226f),.016f,10,6);
                }
            }
        }
        private void OnDisable()
        {
            if(port)port.enabled=false;
            if(starboard)starboard.enabled=false;
            refresh=0;
        }
    }
}
