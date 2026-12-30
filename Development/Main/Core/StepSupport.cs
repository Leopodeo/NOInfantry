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
            internal Vector3 Planted,Plane,Normal;
            internal bool Grounded;
            internal Vector3[] Tread;
            internal bool Pinned;
            internal float LastPhase;
            internal int Frame;
            internal void Reset(){Desired=Applied=0;Up=Surface=Vector3.up;Pinned=false;Grounded=false;Frame=0;}
        }

        private Boot left,right;
        private static int frame,budget;
        private float nextFloor,nextAltitude;
        private bool wasInterior;
        private float slope,flare,turnLean;
        private int lastWalk;
        // A low-amplitude weight transfer, evaluated only on the detailed walking rig.
        // Animation.Sample supplies a new absolute pose on each call. There is no
        // accumulated rotation and no change to physical movement or native aim.
        internal void Balance(Transform basis,Transform hips,Transform spine,Transform head,
            float phase,float speed,float turn,string clip,bool raised,bool cabin)
        {
            if(hips==null||spine==null||Time.deltaTime<=0)return;
            int frame=Time.frameCount;
            if(lastWalk+1!=frame)turnLean=0;
            lastWalk=frame;
            float weight=Mathf.SmoothStep(0,1,Mathf.InverseLerp(.08f,1.1f,speed));
            float pace=clip=="Run"?1f:Mathf.InverseLerp(1.8f,3.8f,speed);
            float load=weight*(cabin?.59f:1f);
            float step=phase*Mathf.PI*2;
            // Scale only the walk's lateral hip shift and hip/chest roll.
            float swing=Mathf.Sin(step)*(clip=="Walk" ? .4f : 1f), transfer=Mathf.Cos(step);
            float doubleSupport=Mathf.Cos(step*2);
            float bank=Mathf.Clamp(turn/Mathf.Max(.014f,Time.deltaTime)*-.028f,-4f,4f);
            turnLean=Mathf.Lerp(turnLean,bank,1f-Mathf.Exp(-7*Time.deltaTime));
            var right=basis.right;var up=basis.up;var forward=basis.forward;
            var at=hips.position;
            hips.position=at+right*(-.014f*swing*load)-up*((.006f+.005f*pace)*(1+doubleSupport)*load);
            var pelvic=Quaternion.AngleAxis(transfer*(2.5f+pace)*load,up)*
                        Quaternion.AngleAxis(swing*1.5f*load,forward);
            hips.rotation=pelvic*hips.rotation;
            float settle=raised?.34f:1f;
            float weightShift=load*(turnLean*(.66f+.34f*pace)-swing*.95f)*settle;
            var pitch=Quaternion.AngleAxis((pace*5.4f+4.25f+1.12f*doubleSupport+Mathf.Max(0,slope)*10f)*load*settle,right);
            var chest=Quaternion.AngleAxis(weightShift,forward)*pitch*
                Quaternion.AngleAxis(-transfer*(1.9f+pace)*load*settle,up);
            spine.rotation=chest*Quaternion.Inverse(pelvic)*spine.rotation;
            if(head!=null)head.rotation=Quaternion.Slerp(Quaternion.identity,Quaternion.Inverse(chest),raised?.92f:.72f)*head.rotation;
        }
        internal float Grade=>slope;
        internal StepSupport(){left.Reset();right.Reset();}
        // The FBX joint roll is rig-specific. Record the boot's neutral
        // basis once in the idle stance before the first movement sample.
        internal void Bind(Transform root,Transform lf,Transform rf)
        {
            if(lf!=null)left.SoleAxes=Quaternion.Inverse(lf.rotation)*root.rotation;
            if(rf!=null)right.SoleAxes=Quaternion.Inverse(rf.rotation)*root.rotation;
            BootContactShape.Get(root,lf,rf,out left.Tread,out right.Tread);
        }

        private static bool PairAvailable()
        {
            if(frame!=Time.frameCount){frame=Time.frameCount;budget=18;}
            if(budget<=0)return false;
            --budget;return true;
        }

        // Match the exact offset that the game applied to scene objects.
        // A floating-origin shift is not a new foot contact.
        internal void Rebase(Vector3 offset)
        {
            if(left.Pinned)left.Planted+=offset;
            if(right.Pinned)right.Planted+=offset;
            if(left.Grounded)left.Plane+=offset;
            if(right.Grounded)right.Plane+=offset;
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

        internal void RampContact(JumpMotion motion,Transform root,Transform lt,Transform ls,Transform lf,
                                  Transform rt,Transform rs,Transform rf)
        {
            if(motion==null||!motion.Support(out var floor,out var normal,out var away))return;
            ClearSole(left,lt,ls,lf,floor,normal,away,root.forward-root.right*.14f,motion.Hinge);
            ClearSole(right,rt,rs,rf,floor,normal,away,root.forward+root.right*.14f,motion.Hinge);
        }
        static void ClearSole(in Boot boot,Transform thigh,Transform shin,Transform foot,
                              Vector3 floor,Vector3 normal,Vector3 away,Vector3 forward,RampSurface hinge)
        {
            if(!foot||!shin||!thigh)return;
            var ankle=foot.position;
            var offset=ankle-floor;
            float beyond=Vector3.Dot(offset,away);
            if(beyond>.38f)return;
            var saved=foot.rotation;
            float depth=boot.Tread!=null?BootContactShape.Depth(boot.Tread,saved,normal):.115f;
            // RampSurface's reference is 25 mm above the mesh. Allow
            // a small tread margin for changes in pitch over a boot length.
            float penetration=depth-Vector3.Dot(offset,normal)-.009f;
            // Only a near-contact foot crossing the joint needs a mesh probe.
            // At that joint the leading sole can be on a different panel.
            if(hinge!=null&&penetration>-.09f&&boot.Tread!=null)
            {
                var lowest=ankle;
                foreach(var v in boot.Tread)
                {
                    var at=ankle+saved*v;
                    if(at.y<lowest.y)lowest=at;
                }
                if(hinge.TryFoot(lowest,out var actual))
                    penetration=Mathf.Max(penetration,(actual.y-lowest.y-.009f)/Mathf.Max(.55f,normal.y));
            }
            if(penetration<=0f)return;
            float lift=Mathf.Min(.22f,penetration)*(1f-JumpMotion.Ease(.18f,.38f,beyond));
            var bend=Vector3.ProjectOnPlane(shin.position-thigh.position,ankle-thigh.position);
            RopeGripPose.Solve(thigh,shin,foot,ankle+normal*lift,bend.sqrMagnitude>.0001f?bend:forward);
            foot.rotation=saved;
        }

        private void Floor(ref Boot boot,Vector3 centre,Vector3 ankle,Vector3 forward,bool inside)
        {
            boot.Surface=Vector3.up;boot.Desired=0;boot.Grounded=false;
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
                boot.Grounded=true;boot.Plane=hit.point;boot.Normal=hit.normal;
                boot.Desired=Mathf.Clamp(offset,-.109f,.14f);
                boot.Surface=Vector3.Slerp(Vector3.up,hit.normal,.78f);
            }
        }

        private static void Plant(ref Boot boot,Transform top,Transform knee,Transform ankle,Vector3 pole,float phase,float stance,bool cabin,bool running,float levelStride)
        {
            if(top==null||knee==null||ankle==null)return;
            // Keep each boot over its own contact from heel-strike to toe-off.
            // Never anchor to absolute world space inside a moving aircraft, after
            // an origin shift or across a culled frame or a new walking episode.
            var lockDelta=Vector3.zero;
            if(!cabin&&phase<stance)
            {
                if(!boot.Pinned||boot.Frame+1!=Time.frameCount||phase<boot.LastPhase||
                   (boot.Planted-ankle.position).sqrMagnitude>.16f)
                    boot.Planted=ankle.position;
                boot.Pinned=true;
                float t=phase/stance;
                float pin=Mathf.SmoothStep(0,1,Mathf.Min(t*5f,(1-t)*4.5f));
                lockDelta=boot.Planted-ankle.position;
                lockDelta.y=0;
                lockDelta=Vector3.ClampMagnitude(lockDelta,running?.047f:.077f)*pin;
            }
            else boot.Pinned=false;
            boot.Frame=Time.frameCount;boot.LastPhase=phase;
            float blend=1f-Mathf.Exp(-22f*Time.deltaTime);
            boot.Applied=Mathf.Lerp(boot.Applied,boot.Desired,blend);
            boot.Up=Vector3.Slerp(boot.Up,boot.Surface,blend);
            // Slopes, steps and cabin transfers retain the authored high
            // foot recovery. On the flat, roll the departing heel up and
            // swing the foot through lower instead of lifting both knees
            // into a parade march. Never lower a planted sole.
            float wave=phase<=stance?1:1-Mathf.Sin(Mathf.PI*(phase-stance)/(1-stance));
            float swing=Mathf.InverseLerp(stance,1f,phase);
            float arc=Mathf.Sin(Mathf.PI*swing);
            float lift=arc*(running?.032f:cabin?.026f:.018f);
            var saved=ankle.rotation;
            if(levelStride>0&&arc>0)
            {
                float weight=levelStride*Mathf.Clamp01(1f-Mathf.Abs(boot.Applied)*10f);
                float late=Mathf.SmoothStep(.46f,1.10f,Mathf.InverseLerp(.08f,.64f,swing));
                lift-=weight*arc*arc*late*(running?.115f:.083f);
                var heel=Quaternion.AngleAxis(weight*arc*(running?19f:10f)*(1f-1.6f*swing),Vector3.Cross(Vector3.up,pole));
                saved=heel*saved;
            }
            var final=Quaternion.Slerp(Quaternion.identity,Quaternion.FromToRotation(Vector3.up,boot.Up),wave)*saved;
            Vector3 start=ankle.position;
            Vector3 at=start+lockDelta+Vector3.up*(wave*boot.Applied+lift);
            if(!cabin&&boot.Grounded&&boot.Tread!=null&&(at-boot.Plane).sqrMagnitude<.71f)
            {
                // The plane follows origin shifts and is local to this foot.
                // Keep a few millimetres of sole embedded and leave real
                // airborne strides alone. Never drag a foot down into a gap.
                float clearance=Vector3.Dot(boot.Normal,at-boot.Plane);
                float support=BootContactShape.Depth(boot.Tread,final,boot.Normal);
                float rise=(support-clearance-.004f)/boot.Normal.y;
                at.y+=Mathf.Clamp(rise,0,.184f);
            }
            if((at-start).sqrMagnitude<.000003f&&boot.Up.y>.998f&&Mathf.Abs(lift)<.002f)return;
            RopeGripPose.Solve(top,knee,ankle,at,pole);
            ankle.rotation=final;
        }

        private static void Shade(in Boot boot,Transform ankle,Vector3 forward,float alpha,int layer)
        {
            if(!boot.Grounded||boot.Tread==null)return;
            var at=ankle.position;
            if((at-boot.Plane).sqrMagnitude>.71f)return;
            float height=Vector3.Dot(at-boot.Plane,boot.Normal);
            float gap=height-BootContactShape.Depth(boot.Tread,ankle.rotation,boot.Normal);
            if(gap>.155f||gap<-.095f)return;
            float touch=1f-Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.002f,.155f,gap));
            FootContactShade.Record(at-boot.Normal*height,forward,boot.Normal,touch*alpha,layer);
        }
        internal void Contacts(Transform root,Transform lf,Transform rf,Camera eye,bool walking)
        {
            if(!lf||!rf||eye==null||left.Tread==null)return;
            float d=(eye.transform.position-root.position).sqrMagnitude;
            if(d>=24f*24f)return;
            if(wasInterior){ChangeFrame();wasInterior=false;}
            var forward=root.forward;
            if(!walking&&Time.time>=nextFloor&&PairAvailable())
            {
                // Inactive figures reuse a surface for longer than a step.
                nextFloor=Time.time+.31f;
                Floor(ref left,root.position,lf.position,forward,false);
                Floor(ref right,root.position,rf.position,forward,false);
            }
            float fade=Mathf.InverseLerp(24f*24f,10f*10f,d);
            int layer=root.gameObject.layer;
            Shade(left,lf,forward,fade,layer);
            Shade(right,rf,forward,fade,layer);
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
            if(nextFloor>Time.time+.09f)nextFloor=0;
            var forward=Vector3.ProjectOnPlane(root.forward,Vector3.up).normalized;
            if(Time.time>=nextFloor&&(inside||PairAvailable()))
            {
                nextFloor=Time.time+(inside?.04f:.078f);
                Floor(ref left,root.position,lf.position,forward,inside);
                Floor(ref right,root.position,rf.position,forward,inside);
            }
            float stance=clip=="Run"?.39f:clip=="ClimbIn"?.60f:clip=="StepOut"?.56f:clip=="Board"?.63f:clip=="Dismount"?.57f:.58f;
            float levelStride=!inside&&(clip=="Walk"||clip=="Run")?Mathf.InverseLerp(.26f,.04f,Mathf.Abs(slope)):0;
            Plant(ref left,lt,ls,lf,forward-root.right*.083f,cycle,stance,inside,clip=="Run",levelStride);
            Plant(ref right,rt,rs,rf,forward+root.right*.083f,Mathf.Repeat(cycle+.5f,1f),stance,inside,clip=="Run",levelStride);
            if(hatch!=null&&hatch.Tread(out var frame,out var normal,out var units))
            {
                ClearPanel(left,lt,ls,lf,forward-root.right*.19f,frame,units,normal);
                ClearPanel(right,rt,rs,rf,forward+root.right*.19f,frame,units,normal);
            }
        }
    }
}
