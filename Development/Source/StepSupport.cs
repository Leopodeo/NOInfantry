using UnityEngine;

namespace NOInfantry.Squads
{
    // Visual-only constraints. No queries against squad navigation, no additional
    // movement of a member's transform, and no extra network state.
    internal sealed class StepSupport
    {
        private struct Boot
        {
            internal float Desired, Applied;
            internal Vector3 Up, Surface;
            internal Quaternion SoleAxes;
            internal void Reset(){Desired=Applied=0;Up=Surface=Vector3.up;}
        }

        private Boot left,right;
        private static int frame,budget;
        private float nextFloor,nextAltitude;
        private bool wasInterior;
        private float slope,flare;
        internal float Grade=>slope;
        internal StepSupport(){left.Reset();right.Reset();}
        // The FBX joint roll is rig-specific. Record the boot's neutral
        // basis once in the idle stance before the first movement sample.
        internal void Bind(Transform root,Transform lf,Transform rf)
        {
            if(lf!=null)left.SoleAxes=Quaternion.Inverse(lf.rotation)*root.rotation;
            if(rf!=null)right.SoleAxes=Quaternion.Inverse(rf.rotation)*root.rotation;
        }

        private static bool PairAvailable()
        {
            if(frame!=Time.frameCount){frame=Time.frameCount;budget=18;}
            if(budget<=0)return false;
            --budget;return true;
        }

        internal void ChangeFrame(){slope=0;nextFloor=0;left.Reset();right.Reset();}
        internal void GradeFromTravel(Vector3 travel)
        {
            float horizontal=Mathf.Sqrt(travel.x*travel.x+travel.z*travel.z);
            if(horizontal<.002f||horizontal>.65f||Mathf.Abs(travel.y)>.28f)return;
            slope=Mathf.Lerp(slope,Mathf.Clamp(travel.y/horizontal,-.68f,.68f),Mathf.Min(.8f,Time.deltaTime*14f));
        }

        internal static float Advance(string motion,float distance,float dt)
        {
            // A quick aircraft or a network correction must not make the feet
            // cycle five times a second. Only distance in the current frame counts.
            float rate=motion=="Run"?2.06f:motion=="ClimbIn"||motion=="StepOut"?1.43f:1.55f;
            return Mathf.Min(Mathf.Max(0,distance)/SoldierAppearance.GaitCycleDistance(motion),
                Mathf.Max(0,Mathf.Min(.19f,dt))*rate);
        }

        internal float Touchdown(Vector3 feet,Unit vehicle)
        {
            if(Time.time>=nextAltitude&&PairAvailable())
            {
                float agl=ParaFlight.Height(feet,vehicle,null);
                nextAltitude=Time.time+(agl>55f?.47f:agl>18f?.17f:.059f);
                flare=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(6.6f,.63f,agl));
            }
            return flare;
        }
        internal void LeavingCanopy(){nextAltitude=flare=0;}

        private void Floor(ref Boot boot,Vector3 centre,Vector3 ankle,Vector3 forward,bool inside)
        {
            boot.Surface=Vector3.up;boot.Desired=0;
            if(inside)
            {
                // Transport ramps can be animated render meshes without colliders.
                // Estimate the local plane from the actual walk on that mesh.
                boot.Surface=(Vector3.up-forward*slope).normalized;
                boot.Desired=Mathf.Clamp(Vector3.Dot(ankle-centre,forward)*slope,-.116f,.129f);
                return;
            }
            var p=ankle;p.y=centre.y+.39f;
            if(Physics.Raycast(p,Vector3.down,out var hit,.8f,PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,
                QueryTriggerInteraction.Ignore)&&hit.normal.y>.65f)
            {
                float offset=hit.point.y-centre.y;
                // Don't pull a foot over an adjacent wall or into a gap.
                if(Mathf.Abs(offset)>.188f)return;
                boot.Desired=Mathf.Clamp(offset,-.109f,.14f);
                boot.Surface=Vector3.Slerp(Vector3.up,hit.normal,.78f);
            }
        }

        private static void Plant(ref Boot boot,Transform top,Transform knee,Transform ankle,Vector3 pole,float phase,float stance)
        {
            float blend=1f-Mathf.Exp(-22f*Time.deltaTime);
            boot.Applied=Mathf.Lerp(boot.Applied,boot.Desired,blend);
            boot.Up=Vector3.Slerp(boot.Up,boot.Surface,blend);
            // Filter in and out across swing. Keep the authored heel lift intact.
            float wave=phase<=stance?1:1-Mathf.Sin(Mathf.PI*(phase-stance)/(1-stance));
            if(wave<.015f||Mathf.Abs(boot.Applied)<.004f&&boot.Up.y>.998f)return;
            var saved=ankle.rotation;
            Vector3 at=ankle.position+Vector3.up*(wave*boot.Applied);
            RopeGripPose.Solve(top,knee,ankle,at,pole);
            ankle.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,boot.Up),wave)*saved;
        }

        // A sole can cross the edge while every sampled corner misses it.
        // Test the footprint bounds first and take the support point of that
        // footprint in the normal direction, including the edge of the tread.
        private static float Sole(in Matrix4x4 toRamp,float scale,Vector3 centre,Vector3 side,Vector3 toe)
        {
            Vector3 at=toRamp.MultiplyPoint3x4(centre+toe*.042f);
            Vector3 x=toRamp.MultiplyVector(side*.052f);
            Vector3 z=toRamp.MultiplyVector(toe*.121f);
            float width=Mathf.Abs(x.x)+Mathf.Abs(z.x);
            float length=Mathf.Abs(x.y)+Mathf.Abs(z.y);
            float widthGap=Mathf.Abs(at.x)-width-.455f;
            float endGap=Mathf.Abs(at.y-.48f)-length-.46f;
            float gap=Mathf.Max(widthGap,endGap);
            if(gap>.09f)return -10;
            float top=Mathf.Abs(at.x)+width>.38f?.078f:.048f;
            float above=(top-at.z+Mathf.Abs(x.z)+Mathf.Abs(z.z))*scale;
            return above-Mathf.SmoothStep(0f,.52f,Mathf.Max(0,gap-.018f)/.072f);
        }

        // The toe often meets a steep rear hatch before the member's centre.
        // Test the footprint against the live painted face on every step, even
        // during swing. Only the legs rotate. There is no physics query here.
        private static void ClearPanel(in Boot boot,Transform top,Transform knee,Transform ankle,
            Vector3 pole,in Matrix4x4 frame,float scale,Vector3 normal)
        {
            if(top==null||knee==null||ankle==null)return;
            var basis=ankle.rotation*boot.SoleAxes;
            var up=basis*Vector3.up;var side=basis*Vector3.right;var toe=basis*Vector3.forward;
            var sole=ankle.position-up*.084f;
            float depth=Sole(frame,scale,sole,side,toe);
            if(depth<-.038f)return;
            float proximity=Mathf.InverseLerp(-.038f,.032f,depth);
            var tilt=Quaternion.RotateTowards(Quaternion.identity,Quaternion.FromToRotation(up,normal),33f*proximity);
            var saved=tilt*ankle.rotation;
            depth=Sole(frame,scale,ankle.position-tilt*up*.084f,tilt*side,tilt*toe);
            // The tread ribs, toe cap and outside bevel extend beyond the
            // abbreviated sample outline. Allow for them in the final lift.
            if(depth>-.019f)
            {
                // Constraint in the moving panel's frame. On a steep ramp a
                // purely vertical lift jams the knee against the chest. Let
                // the step slide a little outwards instead of stretching it.
                var sweep=Vector3.Lerp(normal,Vector3.up,.36f);
                var push=sweep*Mathf.Min(.48f,(depth+.019f)/Vector3.Dot(normal,sweep));
                var target=ankle.position+push;
                RopeGripPose.Solve(top,knee,ankle,target,pole);
            }
            ankle.rotation=saved;
        }

        internal void Adjust(Transform root,Transform lt,Transform ls,Transform lf,Transform rt,Transform rs,Transform rf,
            float cycle,string clip,bool inside,Camera eye,GroundTransportHatch hatch)
        {
            if(lf==null||rf==null||eye==null||(eye.transform.position-root.position).sqrMagnitude>38f*38f)return;
            if(wasInterior!=inside){ChangeFrame();wasInterior=inside;}
            var forward=Vector3.ProjectOnPlane(root.forward,Vector3.up).normalized;
            if(Time.time>=nextFloor&&(inside||PairAvailable()))
            {
                nextFloor=Time.time+(inside?.04f:.078f);
                Floor(ref left,root.position,lf.position,forward,inside);
                Floor(ref right,root.position,rf.position,forward,inside);
            }
            float stance=clip=="Run"?.39f:clip=="ClimbIn"?.60f:clip=="StepOut"?.56f:clip=="Board"?.63f:clip=="Dismount"?.57f:.58f;
            Plant(ref left,lt,ls,lf,forward-root.right*.083f,cycle,stance);
            Plant(ref right,rt,rs,rf,forward+root.right*.083f,Mathf.Repeat(cycle+.5f,1f),stance);
            if(hatch!=null&&hatch.Tread(out var frame,out var normal,out var units))
            {
                ClearPanel(left,lt,ls,lf,forward-root.right*.19f,frame,units,normal);
                ClearPanel(right,rt,rs,rf,forward+root.right*.19f,frame,units,normal);
            }
        }
    }
}
