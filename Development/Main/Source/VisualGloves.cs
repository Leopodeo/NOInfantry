using UnityEngine;
using static NOInfantry.Squads.FieldWeapons;
using Grip=NOInfantry.Squads.VcsTailor.Grip;

namespace NOInfantry.Squads
{
    internal static partial class VcsFieldWeapons
    {
        internal static readonly Vector3 Palm=P(0,-.013f,.405f),Wrist=P(-.070f,-.062f,.352f);
        internal static readonly Vector3 TriggerWrist=P(.040f,-.101f,.135f);
        internal static Vector3 LoaderWrist(bool breech)=>P(breech?-.100f:-.085f,-.044f,-.053f);
        internal static Mesh CableGloves(bool tan=false)
        {
            var gloves=new VcsTailor(tan);
            var held=new VcsTailor(tan,Grip.Cable);held.Hand();
            var sleeve=new VcsTailor(tan);sleeve.Sleeve(false);
            var upper=new VcsTailor(tan);upper.Sleeve(true);
            var turn=Quaternion.Euler(-90,-74,0);
            for(int side=-1;side<=1;side+=2)
            {
                var at=P(0,side<0?.075f:-.069f,0);
                gloves.Place(held,at,turn,1,side>0);
                var wrist=turn*P(-.076f,-.044f,-.053f);
                if(side>0)wrist.x=-wrist.x;
                wrist+=at;
                // Both elbows remain attached if the rider looks down past
                // the grips. The shoulders sit aft of the nominal head point.
                var shoulder=side<0?P(-.375f,-.070f,-.50f):P(.021f,-.080f,-.485f);
                var elbow=side<0?P(-.325f,-.246f,-.255f):P(.156f,-.33f,-.270f);
                var axis=wrist-elbow;
                gloves.Place(sleeve,elbow,Quaternion.LookRotation(axis),axis.magnitude/.38f,false);
                axis=elbow-shoulder;
                gloves.Place(upper,shoulder,Quaternion.LookRotation(axis),axis.magnitude/.32f,false);
            }
            return gloves.Finish("Rope / paired gloves");
        }
        internal static Mesh BuildArm(bool tan)
        {
            var model=new VcsTailor(tan);
            model.Sleeve(false);
            return model.Finish("Forearm / cuff");
        }
        internal static Mesh BuildUpperArm(bool tan)
        {
            var model=new VcsTailor(tan);
            model.Sleeve(true);
            return model.Finish("Upper sleeve / elbow");
        }
        internal static Mesh LeverGlove(bool tan)
        {
            var model=new VcsTailor(tan,Grip.Lever);
            model.Hand();return model.Finish("Loader / operating handle",Grip.LeverOpen);
        }
        internal static Mesh BuildLoaderGlove(bool breech,bool tan)
        {
            var model=new VcsTailor(tan,breech?Grip.Breech:Grip.Loader);
            model.Hand();
            return model.Finish("Loader / grip",breech?Grip.BreechOpen:Grip.LoaderOpen);
        }
        internal static Mesh BuildGlove(bool left,bool tan)
        {
            var model=new VcsTailor(tan,left?Grip.Guard:Grip.Trigger);
            model.Hand();
            return left?model.Finish("Support / glove",Grip.Relax,Grip.Magazine,Grip.Heavy,Grip.Box):
                model.Finish("Firing / glove",Grip.Press,Grip.Canister,Grip.Release);
        }
    }

    internal sealed partial class VcsTailor
    {
        bool Loading=>grip>=Grip.Loader;
        bool Unloading=>grip==Grip.LoaderOpen||grip==Grip.BreechOpen||grip==Grip.LeverOpen;
        bool Feeding=>grip==Grip.Magazine||grip==Grip.Heavy;
        bool Right=>grip>=Grip.Trigger&&grip<=Grip.Release;
        float Round=>grip==Grip.Breech||grip==Grip.BreechOpen?56:grip==Grip.Lever||grip==Grip.LeverOpen?22:grip==Grip.Cable?PhysicalRopes.Radius*1000:41;
        int Backing=>tan?5:7;
        int Leather=>tan?8:1;
        int Thread=>tan?14:4;
        internal void Hand()
        {
            PalmShell();
            for(int i=0;i<4;i++)Digit(i);
            Thumb();
        }

        // The wrist, heel, thenar mass, palm and metacarpals share one shell.
        // Work from transverse slices, tapering the heel before the cuff and
        // rolling the outside over the last knuckle. The four fingers blend
        // into the underside of this volume, rather than floating over it.
        void PalmShell()
        {
            bool right=Right;
            var section=right
                ?new[]{M(46,-101,107),M(46,-100,117),M(41,-99,132),M(37,-90,145),M(33,-82,159),
                    M(33,-79,170),M(34,-79,184),M(34,-80,194),M(32,-80,202),M(31,-79,207)}
                :new[]{M(-73,-65,321),M(-72,-64,331),M(-69,-58,347),M(-60,-44,360),M(-50,-32,374),
                    M(-44,-26,389),M(-42,-25,406),M(-41,-26,424),M(-39,-28,438),M(-37,-31,447)};
            float[] rx=right?new float[]{.65f,21,29,25,22,18,16,14,9,.65f}:
                new float[]{.65f,19,27,24,19,16,15,14,10,.65f};
            float[] ry=right?new float[]{.65f,22,31,34,40,43,43,40,27,.65f}:
                new float[]{.65f,21,28,30,30,26,23,21,15,.65f};
            var palm=Grid(40,38,Leather,(u,t)=>{
                var center=Curve(section,t);
                float forward=Ease(.25f,.76f,t);
                float sign=right?1:-1;
                float a=(u-.5f)*Tau,ca=Rounded(Mathf.Cos(a),.84f),sa=Rounded(Mathf.Sin(a),.89f);
                float depth=Curve(rx,t);
                float flank=Curve(ry,t);
                if(Loading)
                {
                    center+=M(-(Round-26),18-18*forward,-405);
                }
                else if(Feeding)
                {
                    center+=M(grip==Grip.Heavy?3:8,-19,0)*forward;
                }
                else if(grip==Grip.Box)center+=M(-2,-6,0)*forward;
                else if(grip==Grip.Relax)center+=M(-4,-2,0)*forward;
                else if(grip==Grip.Canister||grip==Grip.Release)center+=M(19,3,-7)*forward;
                // Fullness on the thumb side and a shallow crease into the
                // heel. Small asymmetric gathers follow the cuff compression.
                float pad=1+.088f*Rise(t,.48f,.25f)*Rise(u,.35f,.2f);
                float crease=1-.044f*Rise(t+.025f*Mathf.Sin(3*a),.305f,.053f);
                var p=center+sign*M(depth*ca*pad*crease,flank*sa*crease,0);
                if(!right)p.x+=sa*forward*Mathf.Min(3.3f,depth*.34f);
                else p.z+=sa*forward*4.2f;
                return p;
            },true,.97f,.92f,true);
            var inlay=Panel(palm,Backing,.315f,.235f,.685f,.858f,1.42f,21,24,.012f,.28f,.18f);
            // Reinforce the heel and thumb crotch against abrasion. Offset
            // the closure to the thumb side so it remains clear of the grip.
            var side=Panel(palm,11,right?.68f:.115f,.209f,right?.885f:.32f,.624f,1.36f,11,16,right?-.027f:.027f,.295f);
            Panel(side,Backing,.196f,.126f,.83f,.83f,.94f,9,13,.016f,.27f);
            Stitches(side,Thread,.158f,.21f,.164f,.78f,9,.27f,.10f);
            Stitches(side,Thread,.843f,.20f,.869f,.782f,9,.27f,.10f);
            // A rounded top-stitch closes the neoprene wrist panel.
            var wrap=Panel(palm,2,.157f,.202f,.836f,.327f,1.96f,33,8,0,.074f);
            Welt(wrap,11,.05f,.621f,.948f,.623f,.57f,32,.18f);
            Stitches(wrap,Thread,.061f,.65f,.939f,.65f,23,.294f,.67f);
            // Reinforced web flares from the wrist toward the index. Place
            // the two rows of lockstitching on the curved seam itself.
            Welt(inlay,11,.185f,.095f,.095f,.833f,.69f,17,.14f);
            Welt(inlay,11,.803f,.105f,.898f,.831f,.69f,17,.14f);
            Stitches(inlay,Thread,.25f,.111f,.155f,.811f,16);
            Stitches(inlay,Thread,.75f,.111f,.838f,.811f,16);
            var keeper=Panel(inlay,11,.27f,.10f,.731f,.281f,1.16f,10,5,-.025f,.24f);
            for(int j=0;j<3;j++)
                Panel(keeper,6,.22f+j*.212f,.215f,.32f+j*.212f,.83f,.49f,4,4,.036f);
            // The protection is divided at the metacarpals so the glove can
            // close without a solid plate bridging two adjacent knuckles.
            for(int i=0;i<4;i++)
            {
                float u=right?.713f-i*.158f:.59f;
                float v=right?.72f-Mathf.Abs(i-1)*.025f:.79f-i*.162f;
                float du=right?.079f:.175f,dv=right?.154f:.083f;
                var pad=Panel(inlay,2,u-du,v-dv,u+du,v+dv,3.55f,8,9,.005f,.32f,.46f);
                for(int j=0;j<3;j++)
                {
                    float d=.212f+j*.214f;
                    if(right)Panel(pad,6,.16f,d,.83f,d+.106f,1.01f,7,4,.018f);
                    else Panel(pad,6,d,.155f,d+.111f,.844f,1.01f,4,7,-.018f);
                }
            }
        }
    }
}
