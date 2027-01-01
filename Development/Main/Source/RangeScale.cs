using UnityEngine;

namespace NOInfantry.Squads
{
    // One observer, one trajectory table. Entries are tangents in the
    // camera basis. Projection follows the current FOV even mid-zoom.
    internal static class VcsRangeScale
    {
        internal readonly struct Mark
        {
            internal readonly int Metres;
            internal readonly Vector2 Tangent;
            internal Mark(int metres,Vector3 relative)
            {
                Metres=metres;
                Tangent=new Vector2(relative.x,-relative.y)/relative.z;
            }
        }
        internal static readonly Mark[] Marks=new Mark[64];
        internal readonly struct Division
        {
            internal readonly Vector2 Delta;
            internal readonly string Label;
            internal readonly int Side;
            internal Division(Vector2 p,string label,int side){Delta=p;Label=label;Side=side;}
        }
        internal static readonly Division[] Ticks=new Division[64];
        static readonly string[] labels=new string[65];
        static readonly int[] intervals={100,200,400,500,600,800,1000,1200,1600,2000,3000,4000};
        // Space labels in display pixels, preserving the exact angular
        // position of each line. Alternate the two sides at close spacing.
        internal static int Layout(int n,float focal,float reach,float width,float radius=0)
        {
            if(n<=0)return 0;
            int step=Marks[0].Metres,every=step;
            foreach(int spacing in intervals)
            {
                if(spacing%step!=0||spacing>Marks[n-1].Metres)continue;
                every=spacing;
                if(spacing/step<n&&focal*(Marks[spacing/step].Tangent.y-Marks[0].Tangent.y)>=11f)break;
            }
            int tick=0,side=1;
            float previous=-10,left=-10,right=-10;
            for(int i=0;i<n;i++)
            {
                var mark=Marks[i];
                var p=mark.Tangent*focal;
                if(radius>0)
                {
                    float d=p.magnitude;
                    if(d>0)p*=VcsOpticalGlass.Offset(d,radius)/d;
                }
                if(!(p.y>4&&p.y<=reach&&Mathf.Abs(p.x)<=width))continue;
                int hand=p.x>30?1:p.x< -30?-1:side;
                // Keep the end of the marksman's scale legible when labels crowd
                // together at low power. Never move a line off its projection.
                if(i==n-1&&mark.Metres==2500&&p.y>=10)
                {
                    if(Mathf.Abs(p.x)<=30)hand=left<right?-1:1;
                    while(tick>0&&p.y-Ticks[tick-1].Delta.y<4)tick--;
                    for(int j=tick-1;j>=0&&p.y-Ticks[j].Delta.y<18;j--)
                    {
                        var t=Ticks[j];
                        if(t.Side==hand&&t.Label!=null)Ticks[j]=new Division(t.Delta,null,hand);
                    }
                    Ticks[tick++]=new Division(p,"2500 m",hand);
                    break;
                }
                bool major=(mark.Metres%every==0||i==n-1)&&p.y>=10&&p.y-(hand<0?left:right)>=18;
                if(p.y-previous<4)
                {
                    if(!major||tick==0||Ticks[tick-1].Label!=null)continue;
                    // A small division may approach the next numbered one
                    // as the zoom changes. Keep the numbered line instead.
                    tick--;
                }
                if(major)
                {
                    if(hand<0)left=p.y;else right=p.y;
                    side=-hand;
                }
                string text=major?(labels[mark.Metres/100]??=mark.Metres+" m"):null;
                Ticks[tick++]=new Division(p,text,hand);
                previous=p.y;
            }
            return tick;
        }
        static Gun previous;
        static WeaponInfo cartridge;
        static Vector3 lastAxis,lastDrift,lastOffset;
        static float next,lastSpeed,lastDrag,lastGravity;
        static int count;

        internal static float Focal(Camera camera,float height)=>
            camera?Mathf.Abs(camera.projectionMatrix.m11)*height*.5f:height;
        internal static int MajorMil(float mil)=>mil>=15?2:mil>=6?5:mil>=3?10:mil>=1.5f?20:50;

        internal static void Clear(){previous=null;cartridge=null;count=0;next=0;}

        internal static int Personal(Camera camera)
        {
            if(!camera||VcsKit.Optical)return 0;
            if(VcsVehicle.Door)return VcsVehicle.DoorScale(camera);
            var team=VcsLink.Local;
            if(!team||(uint)VcsLink.Index>=team.Members.Length)return 0;
            var member=team.Members[VcsLink.Index];
            if(!(member?.Weapon is Gun gun)||!gun||!gun.info)return 0;
            var eye=camera.transform;
            // ShotLine converges on closer obstructions only inside 75 m.
            // Every engraved distance is beyond this intersection.
            if(VcsKit.Primary&&(member.Role==Role.Sniper||VcsKit.Dual))
            {
                var socket=VcsMotor.RifleOffset;
                var forward=(Vector3.forward*VcsMotor.RifleConvergence-socket).normalized;
                return Build(camera,gun,socket,forward,Vector3.zero,false);
            }
            // Only the directly-fired 120 mm uses the eye for tube elevation.
            // Mortars and the 155 have separate fire missions and charges.
            if(VcsKit.Slot!=2||!VcsCannon.Is(member)||!member.Part||FieldOperators.Detached(member))return 0;
            var pivot=member.Part.transform.TransformPoint(new Vector3(0,.9f,.75f));
            var start=eye.InverseTransformPoint(pivot)+Vector3.forward*1.9f;
            return Build(camera,gun,start,Vector3.forward,Vector3.zero,false);
        }

        internal static int Mounted(Camera camera,Gun gun,Vector3 muzzle,Vector3 bore,Vector3 velocity,bool native)
        {
            if(!camera||!gun||!gun.info)return 0;
            var eye=camera.transform;
            return Build(camera,gun,eye.InverseTransformPoint(muzzle),eye.InverseTransformDirection(bore),
                eye.InverseTransformDirection(velocity),native);
        }

        static int Build(Camera camera,Gun gun,Vector3 start,Vector3 bore,Vector3 drift,bool native)
        {
            var info=gun.info;
            float speed=info.muzzleVelocity,drag=info.dragCoef,gravity=info.gravMult;
            if(!(speed>1&&gravity>0&&bore.z>.92f))return 0;
            var down=camera.transform.InverseTransformDirection(Vector3.down);
            float now=Time.unscaledTime;
            if(previous==gun&&cartridge==info&&speed==lastSpeed&&drag==lastDrag&&gravity==lastGravity&&
                now<next&&next-now<=.16f&&(lastAxis-bore).sqrMagnitude<.0000001f&&
                (drift-lastDrift).sqrMagnitude<1&&(lastOffset-start).sqrMagnitude<.04f)return count;
            previous=gun;cartridge=info;lastSpeed=speed;lastDrag=drag;lastGravity=gravity;
            lastAxis=bore;lastDrift=drift;lastOffset=start;next=now+.15f;count=0;
            float life=F.Get<float>(gun,"bulletSelfDestruct");
            float limit=info.targetRequirements.maxRange;
            if(life<=0)life=12;
            // Manual vehicle zeroing can exceed the AI engagement envelope.
            // The printed scale stops at the round lifetime or end of the dial.
            if(native||limit<=0)limit=6400;
            else if(info.shortName=="7.62 DMR")limit=Mathf.Max(2500,limit);
            limit=Mathf.Min(limit,6400f);
            var velocity=bore*speed+drift;
            if(native)
                MountedCurve(camera,info,start,velocity,life,limit);
            else
                BulletCurve(start,velocity,down*(9.81f*gravity),drag/speed,Time.fixedDeltaTime,life,limit);
            return count;
        }

        // Match BulletSim and VcsBearing.Predict: gravity, speed-dependent
        // damping, then travel. Interpolate each slant range inside its tick.
        static void BulletCurve(Vector3 position,Vector3 velocity,Vector3 acceleration,float drag,
            float dt,float life,float limit)
        {
            if(!(dt>0))return;
            float range=position.magnitude;
            int metres=100;
            for(int step=0;step<2048&&step*dt<life&&metres<=limit;step++)
            {
                velocity+=acceleration*dt;
                float attenuation=1-velocity.magnitude*drag*dt;
                if(!(attenuation>0))break;
                velocity*=attenuation;
                var end=position+velocity*Mathf.Min(dt,life-step*dt);
                float distance=end.magnitude;
                if(!(distance>range&&end.z>0))break;
                while(metres<=distance&&metres<=limit&&count<Marks.Length)
                {
                    var p=Vector3.Lerp(position,end,(metres-range)/(distance-range));
                    if(p.z>0)Marks[count++]=new Mark(metres,p);
                    metres+=100;
                }
                position=end;range=distance;
            }
        }

        // Use the same native simulator and time step as a manual vehicle
        // zero. The bore already includes the saved correction, if active.
        static void MountedCurve(Camera camera,WeaponInfo info,Vector3 offset,Vector3 velocity,float life,float limit)
        {
            var eye=camera.transform;
            var start=eye.TransformPoint(offset).ToGlobalPosition();
            velocity=eye.TransformDirection(velocity);
            for(int metres=200;metres<=limit;metres+=200)
            {
                var along=eye.forward*metres;
                float interval=Mathf.Clamp(metres/(info.muzzleVelocity*96),.005f,.06f);
                Kinematics.TrajectorySim(false,info,velocity,start,(eye.position+along).ToGlobalPosition(),
                    Vector3.zero,Vector3.zero,interval,out var miss,out var flight);
                if(!(flight>0&&flight<life&&miss.sqrMagnitude<metres*metres*.09f))break;
                var p=eye.InverseTransformDirection(along+miss);
                if(!(p.z>0))break;
                Marks[count++]=new Mark(metres,p);
            }
        }
    }

    internal static partial class VcsVehicle
    {
        internal static int DoorScale(Camera camera)
        {
            if(!Door||mine.Soldier?.Weapon is not Gun gun||!DoorPoint(mine,out var eye))return 0;
            var side=VehicleRules.Side(mine.Role)*mine.Unit.transform.right;
            var tip=eye+side*.26f+mine.Axis*.53f;
            var velocity=mine.Unit.rb?mine.Unit.rb.GetPointVelocity(tip):Vector3.zero;
            return VcsRangeScale.Mounted(camera,gun,tip,mine.Axis,velocity,false);
        }
        static int GunScale(Camera camera)
        {
            if(mine.Order!=null||sightBrowsing||ArtilleryDesk||LaserStation(mine)||
                CurrentMount?.Weapon is not Gun gun||!CurrentMount.Muzzle)return 0;
            var tip=CurrentMount.Muzzle.position;
            var velocity=mine.Unit.rb?mine.Unit.rb.GetPointVelocity(tip):Vector3.zero;
            return VcsRangeScale.Mounted(camera,gun,tip,mine.Axis,velocity,true);
        }
    }
}
