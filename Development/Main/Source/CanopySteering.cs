using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Glide returns squad-local velocity. The native AirDrop tick still moves
    // the jumper, resolves collisions and replicates the result to all peers.
    [HarmonyPatch(typeof(ParaFlight),nameof(ParaFlight.Glide))]
    internal static class VcsCanopySteering
    {
        [HarmonyPostfix]
        static void Steer(AirDrop __0,Squad __1,FlightMember __2,int __3,float __4,Aircraft __5,ref Vector3 __result)
        {
            var flight=__0;
            var squad=__1;
            var member=__2;
            int index=__3;
            float dt=__4;
            if(!squad||!squad.Server||squad.Mode!=SquadMode.Paradropping||flight==null||squad.Flight!=flight||
                flight.RopeMode||flight.VerticalSpawnDescent||(flight.JumpMode!=1&&flight.JumpMode!=2)||
                flight.Members==null||(uint)index>=flight.Members.Length||flight.Members[index]!=member||
                member==null||member.Phase!=FlightPhase.Chute||member.Landed||!member.HasGlideAim||
                member.GlideFinal||member.Age<1.8f||member.AvoidHeading.sqrMagnitude>.1f||
                !(dt>0&&dt<=.25f)||!VcsLink.CanopyInput(squad,index,out var input))return;

            var stick=new Vector2(input.X,input.Y);
            if(!(stick.sqrMagnitude>.12f*.12f&&stick.sqrMagnitude<=2.001f&&Mathf.Abs(input.Yaw)<=360000f))return;
            stick=stick.normalized*Mathf.InverseLerp(.12f,1f,stick.magnitude);
            var root=squad.transform;
            var world=root.TransformPoint(member.Position);
            var landing=member.GlideAim.ToLocalPosition();
            float remaining=world.y-landing.y;
            float height=Mathf.Min(remaining,world.ToGlobalPosition().y-member.GlideGroundY);
            // Yield early on rising terrain and when a long glide needs all
            // available airspeed to make its assigned landing slot.
            if(!(height>32f))return;
            var route=ParaFlight.Horizontal((member.HasApproachGate?member.ApproachGate.ToLocalPosition():landing)-world);
            float distance=route.magnitude;
            if(!(distance>18f))return;
            float ratio=ParaFlight.Horizontal(landing-world).magnitude/remaining;
            float room=Mathf.InverseLerp(32f,64f,height)*Mathf.InverseLerp(7f,4f,ratio)*
                Mathf.InverseLerp(18f,46f,distance);
            if(!(room>.001f))return;

            // Work from the pre-tick velocity, not the already turned result.
            // Adding a second turn after Glide would either double the turn
            // rate or let the autopilot cancel the stick on every frame.
            var before=ParaFlight.Horizontal(root.TransformDirection(member.Velocity));
            var native=root.TransformDirection(__result);
            float speed=ParaFlight.Horizontal(native).magnitude;
            if(!(speed>2f&&speed<=ParaFlight.CruiseSpeed+.05f&&before.sqrMagnitude>4f&&native.y<0f))return;
            var course=route/distance;
            var previous=before.normalized;
            if(Vector3.Dot(course,previous)<.50f)return; // Let the native approach reversal finish.

            // A/D bank about the planned course. W guides toward the view,
            // S applies symmetric brake. No reverse, extra thrust or lift.
            float bearing=Mathf.Atan2(course.x,course.z)*Mathf.Rad2Deg;
            float look=Mathf.DeltaAngle(bearing,input.Yaw);
            float guide=Mathf.Clamp(look,-40f,40f)*Mathf.InverseLerp(180f,120f,Mathf.Abs(look));
            float bias=Mathf.Clamp(40f*stick.x+guide*Mathf.Max(0f,stick.y),-40f,40f)*room;
            var heading=member.GlideHeading;
            if(Mathf.Abs(bias)>.02f)
            {
                var wanted=Quaternion.AngleAxis(bias,Vector3.up)*course;
                heading=Vector3.RotateTowards(previous,wanted,36f*Mathf.Deg2Rad*dt,0f).normalized;
            }
            if(stick.y<0f)
            {
                float cap=ParaFlight.CruiseSpeed*(1f+.45f*stick.y*room);
                speed=Mathf.Min(speed,Mathf.MoveTowards(before.magnitude,cap,8f*dt));
            }
            var adjusted=heading*speed+Vector3.up*native.y;
            if((adjusted-native).sqrMagnitude<.000001f)return;

            // The core surveyed its own course. Check this alternate segment
            // as well, including a little margin below the jumper's feet.
            float ahead=Mathf.Min(2f,(height-12f)/Mathf.Max(1f,-native.y));
            if(!WalkSurface.Segment(world,world+adjusted*ahead-Vector3.up*2f,squad.Vehicle,__5))return;
            var local=root.InverseTransformDirection(adjusted);
            for(int i=0;i<flight.Members.Length;i++)
            {
                var other=flight.Members[i];
                if(i==index||other==null||other.Phase!=FlightPhase.Chute&&other.Phase!=FlightPhase.Falling)continue;
                var gap=other.Position-member.Position;
                var relative=other.Velocity-local;
                float t=Mathf.Clamp(-Vector3.Dot(gap,relative)/Mathf.Max(.001f,relative.sqrMagnitude),0f,ahead);
                if(t<=0f)continue;
                float closest=(gap+relative*t).sqrMagnitude;
                if(closest<16f&&closest<(gap+(other.Velocity-__result)*t).sqrMagnitude)return;
            }
            // Never replace a landing slot, gate, probe time or vertical
            // velocity. Releasing input leaves the next native solve intact.
            member.GlideHeading=heading;
            __result=local;
        }
    }
}
