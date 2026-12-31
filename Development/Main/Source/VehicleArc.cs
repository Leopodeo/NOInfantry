using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static bool ArcAllowed(Mount m,Vector3 direction)
        {
            if(!(direction.sqrMagnitude>0))return false;
            var gate=Alignment(m,direction.normalized,.999996f);
            return gate==VehicleSignal.Ready||gate==VehicleSignal.Aligning;
        }

        // Test the actual curved path instead of a straight sight line. Integrate
        // in local coordinates so a floating origin change never shifts a sample.
        static float TraceArc(Station l,Mount m,Vector3 from,Vector3 axis,float range,bool clearance,out float time)
        {
            var info=m.Weapon.info;
            var v=axis.normalized*info.muzzleVelocity;
            if(l.Unit.rb)v+=l.Unit.rb.linearVelocity;
            var forward=new Vector3(v.x,0,v.z).normalized;
            var last=Vector3.zero;
            var pos=last;
            time=0;
            float dt=.08f;
            for(int i=0;i<620;i++)
            {
                var loss=(Vector3.up*(9.81f*info.gravMult)+v*(v.magnitude*info.dragCoef/info.muzzleVelocity))*dt;
                var step=(v-loss*.3f)*dt;
                float advance=Vector3.Dot(forward,step);
                if(!(advance>0))return float.NegativeInfinity;
                float fraction=(range-Vector3.Dot(forward,pos))/advance;
                bool end=fraction<=1;
                pos+=step*Mathf.Min(1,fraction);
                time+=dt*Mathf.Min(1,fraction);
                if(clearance&&(end||i==0||i%5==0))
                {
                    var stop=pos;
                    if(end)stop-=step.normalized*Mathf.Min(10,(pos-last).magnitude*.9f);
                    if(!ShotPath.Segment(from+last,from+stop,l.Unit,l.Order.Track))return float.NaN;
                    last=pos;
                }
                if(end)return pos.y;
                v-=loss;
                dt=Mathf.Min(.4f,dt+.02f);
                if(pos.y< -12000f&&v.y<0)break;
            }
            return float.NegativeInfinity;
        }
        // The native predictor corrects its endpoint for drag and guidance.
        // Match its initial slope and endpoint for obstacle checks. Keep the
        // small terminal region clear of the intended ground impact.
        static bool LowClear(Station l,Vector3 start,Vector3 axis,Vector3 delta,float range)
        {
            float horizontal=new Vector2(axis.x,axis.z).magnitude;
            if(horizontal<.001f)return false;
            float rise=range*axis.y/horizontal-delta.y;
            int samples=Mathf.Clamp(Mathf.CeilToInt(range/140),12,100);
            var prior=start;
            float end=1-Mathf.Min(.05f,12/range);
            for(int i=1;i<=samples;i++)
            {
                float t=end*i/samples;
                var next=start+delta*t+Vector3.up*(rise*t*(1-t));
                if(!ShotPath.Segment(prior,next,l.Unit,l.Order.Track))return false;
                prior=next;
            }
            return true;
        }
        static void ResolveArtilleryArc(Station l,Mount m,OperatorOrder op,Vector3 from,Vector3 point)
        {
            var delta=point-from;
            var flat=new Vector3(delta.x,0,delta.z);
            float range=flat.magnitude;
            if(!(range>1))return;
            if(m.Missile)
            {
                // A guided rack owns its trajectory. Only change the launch
                // bearing on loft-capable stores, never impose shell physics.
                if(!CanLoft(m))return;
                if(op.HasVector&&ArcAllowed(m,op.Axis)&&ShotPath.Segment(from,point,l.Unit,op.Track))return;
                for(int angle=60;angle>=30;angle-=10)
                {
                    var axis=flat+Vector3.up*(range*Mathf.Tan(angle*Mathf.Deg2Rad));
                    if(!ArcAllowed(m,axis)||!ShotPath.Segment(from,from+axis.normalized*30,l.Unit,op.Track))continue;
                    op.Axis=axis;op.HasVector=true;return;
                }
                op.HasVector=false;return;
            }
            var info=m.Weapon.info;
            if(!(m.Weapon is Gun)||!(info.muzzleVelocity>1&&info.gravMult>0))return;
            if(op.HasVector&&ArcAllowed(m,op.Axis)&&
                LowClear(l,from,op.Axis,delta,range))return;
            // HLT rounds use a native inertial seeker. A higher departure
            // can clear the ridge without requiring a second unguided root
            // above the mount's elevation stop. Prefer the least correction.
            if(F.Get<MissileDefinition>(m.Weapon,"guidedProjectile"))
            {
                var baseAxis=op.HasVector?op.Axis:delta;
                var bearing=new Vector3(baseAxis.x,0,baseAxis.z);
                float horizontal=bearing.magnitude;
                if(horizontal>1)
                {
                    float low=Mathf.Atan2(baseAxis.y,horizontal)*Mathf.Rad2Deg;
                    for(float a=Mathf.Max(1,low+2);a<=85;a+=3)
                    {
                        var elevated=bearing+Vector3.up*(horizontal*Mathf.Tan(a*Mathf.Deg2Rad));
                        if(!ArcAllowed(m,elevated)||!LowClear(l,from,elevated,delta,range))continue;
                        op.Axis=elevated;op.HasVector=true;return;
                    }
                }
            }
            op.HasVector=false;
            var motion=op.Track&&op.Track.rb?op.Track.rb.linearVelocity:Vector3.zero;
            float life=F.Get<float>(m.Weapon,"bulletSelfDestruct");
            float duration=0;
            Vector3 trial=default;
            for(int pass=0;pass<4;pass++)
            {
                var goal=delta+motion*duration;
                flat=new Vector3(goal.x,0,goal.z);
                range=flat.magnitude;
                if(!(range>1))return;
                // Scan down from the steep end for the descending branch.
                float upper=85f,lower=0;
                for(float a=85;a>=15;a-=2)
                {
                    trial=flat+Vector3.up*(range*Mathf.Tan(a*Mathf.Deg2Rad));
                    if(TraceArc(l,m,from,trial,range,false,out _)>=goal.y){lower=a;break;}
                    upper=a;
                }
                if(lower==0||upper<=lower)return;
                for(int k=0;k<14;k++)
                {
                    float mid=(lower+upper)*.5f;
                    trial=flat+Vector3.up*(range*Mathf.Tan(mid*Mathf.Deg2Rad));
                    if(TraceArc(l,m,from,trial,range,false,out _)>goal.y)lower=mid;
                    else upper=mid;
                }
                if(!ArcAllowed(m,trial))return;
                float height=TraceArc(l,m,from,trial,range,true,out float flight);
                if(!(Mathf.Abs(height-goal.y)<4)||life>0&&flight>life)return;
                if((motion*(flight-duration)).sqrMagnitude<9)
                {
                    op.Axis=trial;op.HasVector=true;return;
                }
                duration=flight;
            }
        }
    }
}
