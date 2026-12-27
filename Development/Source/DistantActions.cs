using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    // One draw for small on-screen figures. The animation phase comes from
    // the same target, reload countdown, shot stamp and stance as the near rig.
    // No collision, navigation, aiming or projectile state is written here.
    internal static class DistantActions
    {
        private const int Levels=6, Motions=7;
        private static readonly Mesh[,,] poses=new Mesh[3,Levels,Motions];
        private static readonly Mesh[] resting=new Mesh[2];

        private static int Family(Role role) => role==Role.Sniper?2:
            role==Role.MachineGun||role==Role.LightMachineGun?1:0;

        internal static void Prepare(Role role)
        {
            if(SystemInfo.graphicsDeviceType==GraphicsDeviceType.Null)return;
            int kit=Family(role);
            if(poses[kit,0,0]!=null)return;
            // Catalogue preparation instead of a mesh allocation during a shot.
            for(int stance=0;stance<Levels;stance++)
            {
                for(int phase=0;phase<Motions;phase++)
                {
                    if(stance>0&&stance<4&&phase!=0)continue;
                    var mesh=new MeshBuild();
                    Build(mesh,kit,stance,phase);
                    poses[kit,stance,phase]=mesh.Finish("distant_action_"+kit+"_"+stance+"_"+phase);
                }
            }
            for(int side=0;side<2;side++)if(!resting[side])
            {
                var mesh=new MeshBuild();
                Rest(mesh,side==0?-1f:1f);
                resting[side]=mesh.Finish("settled_"+side);
            }
        }

        // Only used after the animated fall has ended. The original, fully
        // articulated final pose is still available in a close view or optic.
        internal static void RestingLOD(GameObject corpse,Material cloth,float side)
        {
            if(!cloth||!corpse)return;
            var lod=corpse.GetComponent<LODGroup>();
            int i=side<0?0:1;
            if(!lod||!resting[i])return;
            var levels=lod.GetLODs();
            if(levels.Length!=1)return;
            var low=ModelAssets.MeshObject("Distant resting uniform",corpse.transform,Vector3.zero,resting[i]);
            low.gameObject.layer=corpse.layer;
            low.sharedMaterial=cloth;
            lod.SetLODs(new[]{new LOD(SoldierModel.DetailedLODHeight,levels[0].renderers),
                new LOD(SoldierModel.DistantLODHeight,new Renderer[]{low})});
            lod.localReferencePoint=new Vector3(0,.27f,0);lod.size=2.8f;
        }

        internal static void Reset(ModelRig r)
        {
            if(!r.DistantAction)return;
            r.DistantAction=false;
            if(!r.Distant||r.Dead)return;
            r.DistantDown=0;r.DistantYaw=0;
            r.Distant.transform.localRotation=Quaternion.identity;
            r.Distant.sharedMesh=r.DistantPose<0?r.DistantRest:r.DistantWalking[r.DistantPose];
        }

        internal static bool Present(ModelRig r,Role role,float crouch,bool prone,
            float yaw,float sinceShot,float reload)
        {
            int kit=Family(role);
            int stance=prone?5:Mathf.Clamp(Mathf.RoundToInt(crouch*4f),0,4);
            int phase=sinceShot<.065f?1:sinceShot<.145f?2:
                reload>0?Mathf.Clamp(3+(int)(4f*(1f-reload)),3,6):0;
            var frame=poses[kit,stance,phase]??poses[kit,stance,0];
            if(!frame||!r.Distant||r.Dead)return false;
            if(!r.DistantAction)r.DistantDown=0;
            r.DistantAction=true;
            if(r.Distant.sharedMesh!=frame)r.Distant.sharedMesh=frame;
            if(Mathf.Abs(Mathf.DeltaAngle(r.DistantYaw,yaw))>.2f)
            {
                r.Distant.transform.localRotation=Quaternion.Euler(0,yaw,0);
                r.DistantYaw=yaw;
            }
            return true;
        }

        private static void Build(MeshBuild b,int kit,int stance,int phase)
        {
            bool prone=stance==5;
            float crouch=prone?0f:stance*.25f;
            float recoil=phase==1?1f:phase==2?.43f:0f;
            float change=phase<3?0f:phase==3||phase==6?.37f:1f;
            float lift=prone?.309f:1.324f-.336f*crouch;
            // The body transform is the boots. Anchor the distant prone mesh
            // there too, otherwise it appears a metre behind its hitbox.
            const float proneOffset=1.043f;
            var back=new Vector3(.02f,lift,prone?.16f+proneOffset:.045f);
            var tilt=Quaternion.Euler(prone?66f:8+17*crouch-4*recoil,0,0);
            var waist=back+tilt*new Vector3(0,-.415f,-.015f);
            b.Box(waist,new Vector3(.33f,.203f,.235f),0,tilt);
            b.Box(back+tilt*new Vector3(0,-.151f,0),new Vector3(.383f,.414f,.251f),1,tilt);
            b.Box(back+tilt*new Vector3(0,-.207f,-.175f),new Vector3(.32f,.4f,.183f),0,tilt);
            b.Box(back+tilt*new Vector3(0,-.179f,.125f),new Vector3(.325f,.178f,.123f),5,tilt);
            var face=back+new Vector3(.023f,prone?.111f:.17f,prone?.18f:.092f);
            b.Ellipsoid(face,new Vector3(.112f,.146f,.117f),3,6,3);
            b.Ellipsoid(face+new Vector3(0,.074f,0),new Vector3(.142f,.123f,.152f),0,7,3);
            b.Box(face+new Vector3(.012f,.02f,.106f),new Vector3(.182f,.076f,.048f),4);
            var stock=back+new Vector3(.115f,.028f,.076f-.037f*recoil);
            var bore=Quaternion.Euler(change*(prone?8f:18f)-recoil*4f,-change*8f,change*32f);
            Vector3 Gun(float y,float z)=>stock+bore*new Vector3(0,y,z);
            var mag=Gun(-.102f-.105f*change,.333f-.046f*change);
            var length=kit==2?1.16f:kit==1?.935f:.776f;
            b.Beam(stock,Gun(0,.55f),kit==1?.113f:.08f,2);
            b.Beam(Gun(0,.55f),Gun(0,length),kit==1?.049f:.034f,2);
            b.Box(mag,new Vector3(kit==1?.126f:.059f,.165f,.10f),2,bore);
            b.Box(Gun(.067f,.266f),new Vector3(.07f,.063f,kit==2?.203f:.095f),2,bore);
            for(int side=-1;side<=1;side+=2)
            {
                var hip=waist+new Vector3(side*.096f,0,0);
                var elbow=back+new Vector3(side*.246f,prone?-.215f:-.191f,side<0?.248f:.015f);
                var hand=side>0?Gun(-.063f,.195f):Vector3.Lerp(Gun(-.045f,.459f),mag,change);
                b.Beam(back+new Vector3(side*.20f,0,0),elbow,.139f,0);
                b.Beam(elbow,hand,.106f,0);b.Box(hand,new Vector3(.111f,.115f,.11f),2);
                var boot=prone?new Vector3(side*.196f,.084f,0f):
                    new Vector3(side*.161f,.081f,side*.137f-.095f*crouch);
                var half=(boot-hip)*.5f;
                var knee=prone?new Vector3(side*.186f,.094f,-.645f+proneOffset):
                    hip+half+new Vector3(0,half.z,-half.y).normalized*
                        Mathf.Sqrt(Mathf.Max(.001f,.431f*.431f-half.sqrMagnitude));
                b.Beam(hip,knee,.15f,0);
                b.Beam(knee,boot,.126f,0);
                b.Box(boot+Vector3.forward*.047f,new Vector3(.139f,.15f,.247f),2);
                b.Box(knee+Vector3.forward*.049f,new Vector3(.139f,.139f,.094f),1);
            }
        }

        private static void Rest(MeshBuild b,float side)
        {
            // Side-lying, with legs separated, arms at different angles and
            // the weapon laid down. Kept distinct from a braced prone shooter.
            var flat=Quaternion.Euler(82f,side*6,side*53);
            b.Box(new Vector3(0,.175f,.197f),new Vector3(.36f,.483f,.276f),1,flat);
            b.Box(new Vector3(.129f*side,.193f,.182f),new Vector3(.286f,.389f,.168f),0,flat);
            b.Box(new Vector3(0,.137f,-.134f),new Vector3(.29f,.22f,.229f),0);
            b.Ellipsoid(new Vector3(.035f*side,.136f,.552f),new Vector3(.135f,.14f,.171f),0,7,3);
            b.Beam(new Vector3(-.386f*side,.068f,.344f),new Vector3(-.225f*side,.056f,-.368f),.075f,2);
            for(int i=-1;i<=1;i+=2)
            {
                var sign=i*side;
                var knee=new Vector3(i<0?sign*.292f:sign*.077f,.114f,-.515f);
                var ankle=new Vector3(sign*.146f,.089f,i<0?-.805f:-.954f);
                b.Beam(new Vector3(i*.07f,.146f,-.142f),knee,.154f,0);
                b.Beam(knee,ankle,.129f,0);
                b.Box(ankle,new Vector3(.176f,.145f,.218f),2);
                var elbow=new Vector3(sign*.306f,.112f,.212f);
                b.Beam(new Vector3(0,.21f,.347f),elbow,.127f,0);
                b.Beam(elbow,new Vector3(sign*.37f,.082f,i<0?.01f:.45f),.101f,0);
            }
        }
    }
}
