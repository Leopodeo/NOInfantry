using UnityEngine;

namespace NOInfantry.Squads
{
    // Per-foot snapshot taken before anyone moves. The last collision check still
    // uses live feet so a later member cannot step into space just taken by another.
    internal struct StrideSteering
    {
        internal Vector3 Foot,Velocity;
        internal bool Active;
        private int passing;
        private float side,until;

        internal static int Snapshot(Squad squad,float dt)
        {
            int count=0;
            for(int i=0;i<squad.MemberMotion.Length;i++)
            {
                var state=squad.MemberMotion[i];
                if(state==null)continue;
                var member=squad.Members[i];
                ref var stride=ref state.Stride;
                stride.Active=member!=null&&member.Part!=null&&member.Part.hitPoints>0&&
                    member.Model!=null&&!member.Model.Dead&&!FieldOperators.Detached(member);
                if(!stride.Active)continue;
                count++;
                stride.Foot=state.GlobalWorld.ToLocalPosition();
                stride.Velocity=ParaFlight.Horizontal(state.GlobalWorld-state.PreviousGlobalWorld)/dt;
            }
            return count;
        }

        // A formation slot is travelling with the squad. Match that motion and
        // correct the remaining error progressively. A runner ahead of their slot
        // eases off while the formation catches up instead of turning back to it.
        internal static Vector3 Follow(Vector3 error,Vector3 advance,float dt,float pace,float ceiling)
        {
            float step=advance.magnitude;
            var forward=advance/step;
            float speed=step/dt;
            float lead=Vector3.Dot(error,forward);
            var lateral=error-forward*lead;
            float along=Mathf.Max(speed*.27f,speed*pace+(lead-step)*1.45f);
            return Vector3.ClampMagnitude(forward*along+lateral*1.65f,ceiling);
        }

        // Predict a shared path over the next fraction of a stride. Steering in
        // relative velocity space lets crossing walkers make complementary moves.
        // Colleagues walking abreast at the same pace need no correction.
        internal Vector3 Pass(Squad squad,int index,Vector3 wish,Vector3 forward)
        {
            float soonest=.62f,clearance=0f,limit=wish.magnitude;
            var across=Vector3.Cross(Vector3.up,forward);
            int peer=-1;
            Vector3 tangent=default;
            for(int i=0;i<squad.MemberMotion.Length;i++)
            {
                var other=squad.MemberMotion[i];
                if(i==index||other==null||!other.Stride.Active)continue;
                var d=other.Stride.Foot-Foot;
                if(Mathf.Abs(d.y)>.9f)continue;
                d.y=0f;
                if(d.sqrMagnitude>3.5f*3.5f)continue;
                var relative=wish-other.Stride.Velocity;
                // Two people can be abreast at full speed yet need to cross
                // to opposite sides of the formation. Let one pass ahead. Use
                // roster order only to break ties while shoulders are level.
                float depth=Vector3.Dot(d,forward);
                if(depth>-.20f&&depth<1.15f&&(depth>.20f||index>i))
                {
                    float lateral=Vector3.Dot(d,across);
                    if(Mathf.Abs(lateral)<1.5f&&lateral*Vector3.Dot(wish,across)>.24f&&
                        lateral*Vector3.Dot(relative,across)>.24f)
                    {
                        float lead=Vector3.Dot(other.Stride.Velocity,forward);
                        if(lead>.7f)limit=Mathf.Min(limit,lead*Mathf.Lerp(.62f,1f,depth/1.15f));
                    }
                }
                float v2=relative.sqrMagnitude;
                if(v2<.025f)continue;
                float closing=Vector3.Dot(d,relative);
                if(closing<=0f||closing>v2*soonest)continue;
                float time=closing/v2;
                if((d-time*relative).sqrMagnitude>=.94f*.94f)continue;
                var right=Vector3.Cross(Vector3.up,relative)/Mathf.Sqrt(v2);
                float offset=Vector3.Dot(right,d);
                float sign=passing==i+1&&Time.time<until?side:offset>.08f?-1f:1f;
                // Once the preferred side is clearly behind the other walker,
                // keep separating on the side that is already open.
                if(offset*sign>.28f)sign=-sign;
                tangent=right*sign;
                clearance=.94f+offset*sign;
                soonest=time;
                peer=i;
            }
            if(peer<0)return Vector3.ClampMagnitude(wish,limit);
            var relativeMotion=wish-squad.MemberMotion[peer].Stride.Velocity;
            passing=peer+1;
            side=Vector3.Dot(Vector3.Cross(Vector3.up,relativeMotion),tangent)<0f?-1f:1f;
            until=Time.time+.32f;
            float correction=Mathf.Min(2.6f,.63f*clearance/Mathf.Max(.12f,soonest));
            return Vector3.ClampMagnitude(wish+tangent*correction,limit);
        }

        // Account for momentum after turning. Bleed off the component aimed
        // into a close neighbour, leaving the usable sliding component intact.
        // Both members share the braking distance in a head-on encounter.
        internal Vector3 Separate(Squad squad,int index,Vector3 velocity)
        {
            for(int i=0;i<squad.MemberMotion.Length;i++)
            {
                var other=squad.MemberMotion[i];
                if(i==index||other==null||!other.Stride.Active)continue;
                var delta=other.Stride.Foot-Foot;
                if(Mathf.Abs(delta.y)>.9f)continue;
                delta.y=0f;
                if(delta.sqrMagnitude>1.65f*1.65f||delta.sqrMagnitude<.00001f)continue;
                float gap=delta.magnitude;
                var normal=delta/gap;
                float closing=Vector3.Dot(velocity,normal);
                if(closing<=0f)continue;
                float allowed=Mathf.Max(0f,Vector3.Dot(other.Stride.Velocity,normal))+
                    Mathf.Max(0f,gap-.66f)*2.9f;
                if(closing>allowed)velocity-=normal*(closing-allowed);
            }
            return velocity;
        }

        // Retain a continuous travel heading through a corner even when a new
        // map order changes the direction of the squad proxy in one fixed step.
        internal Vector3 Turn(Vector3 direction,float dt)
        {
            if(Velocity.sqrMagnitude<.04f)return direction;
            var old=Velocity.normalized;
            float max=dt*190f;
            float dot=Vector3.Dot(old,direction);
            if(dot>=Mathf.Cos(max*Mathf.Deg2Rad))return direction;
            float sign=Vector3.Cross(old,direction).y<0f?-1f:1f;
            return Quaternion.AngleAxis(sign*max,Vector3.up)*old;
        }
    }
}
