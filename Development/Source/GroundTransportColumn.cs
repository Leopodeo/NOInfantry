using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class GroundTransport
    {
        private const float FootLead = 16f;

        // The native driver still owns the route. Wait behind the dismounted
        // formation until it has walked past the hull, then ease up to its pace.
        private static float FollowInfantry(GroundVehicle carrier, Escort pair, Vector3 forward)
        {
            var foot = pair.Squad;
            var offset = Flat(foot.transform.position - carrier.transform.position);
            var toward = foot.HasDestination ? Flat(foot.Destination.ToLocalPosition() - foot.transform.position) :
                pair.Assault ? Flat(pair.Goal.ToLocalPosition() - foot.transform.position) : forward;
            var direction = toward.sqrMagnitude > 1f ? toward.normalized : forward;
            float lead = Vector3.Dot(offset,direction);
            float moving = foot.HasDestination ? Mathf.Clamp(foot.WalkingSpeed,0f,Motorbikes.Speed(foot)) : 0f;
            pair.WalkRate = Mathf.Lerp(pair.WalkRate,moving,.38f);
            // Measure progress along the squad route even while the hull
            // turns. A returning carrier is handled before this controller.
            pair.WaitingForFoot = lead < 9f;
            if (lead <= 8f) return 0f;
            float limit = Mathf.Clamp(pair.WalkRate+(lead-FootLead)*.24f,0f,pair.WalkRate+3f);
            return Mathf.Min(limit,(lead-8f)*.7f);
        }

        // Braking starts at the back of a reserved exit lane rather than the
        // bumper. At a crossing only the later arrival yields. Break ties with
        // a persistent vehicle ID so both drivers cannot yield to each other.
        private static void ConsiderTraffic(GroundVehicle carrier, GroundVehicle other, Vector3 forward,
            bool loading, ref float limit)
        {
            if (other == null || other == carrier || other.disabled || other.HQ.Value != carrier.HQ.Value ||
                other.rb == null || other.IsSlung()) return;
            var offset = other.transform.position - carrier.transform.position;
            if(offset.sqrMagnitude>120f*120f)return;
            float ahead = Vector3.Dot(offset, forward);
            if(ahead<=0f || !SameRoadHeight(carrier.transform.forward,offset.y,ahead))return;
            offset.y = 0f;
            float speed = Mathf.Max(0f, Vector3.Dot(carrier.rb.velocity,forward));
            var otherMotion = Flat(other.rb.velocity);
            float frontSpeed = Vector3.Dot(otherMotion, forward);
            float alignment=Mathf.Abs(Vector3.Dot(other.transform.forward,forward));
            float projected=other.definition.length*alignment+other.definition.width*Mathf.Sqrt(Mathf.Max(0,1f-alignment*alignment));
            float clearance = ahead - .5f * (carrier.definition.length + projected);
            float lateralSq = (offset-forward*ahead).sqrMagnitude;
            if(lateralSq < 3.8f*3.8f)
            {
                // Leave native steering in charge of opposing lanes.
                if(!loading && Vector3.Dot(other.transform.forward,forward)<-.4f)return;
                // Propagate braking through the queue before the next refresh.
                // A lead transport can still be rolling when its lane is reserved.
                float pace=loading?0f:Mathf.Max(0f,frontSpeed);
                if(!loading && speeds.TryGetValue(other,out var next) && Time.time<=next.Until)
                    pace=Mathf.Min(pace,next.Limit);
                // A native driver can stop much faster than the normal pace
                // cap. Keep the difference in stopping distance in reserve
                // before a ramp request reaches the back of a moving column.
                // Count only a conservative fraction of the lead's stopping run.
                float gap=loading?15f:9f;
                float available=Mathf.Max(0f,clearance-gap-speed*.32f);
                float stoppingRoom=clearance-gap-speed*.32f+pace*pace/32f;
                float ceiling=Mathf.Sqrt(Mathf.Max(0f,12f*stoppingRoom));
                // Leave room to coast at normal convoy speed. A stopped queue
                // closes slowly instead of moving up by a hull length at a time.
                if(clearance>gap+10f && speed+1f<ceiling)return;
                float target=Mathf.Min(ceiling,pace+available*.45f);
                if(clearance<gap)target=Mathf.Min(target,Mathf.Max(0f,pace-(gap-clearance)*.8f));
                limit=Mathf.Min(limit,target);
                return;
            }
            if(ahead>38f || otherMotion.sqrMagnitude<1f)return;
            var cross = otherMotion-forward*frontSpeed;
            if(cross.sqrMagnitude<.5f)return;
            float crossing = -Vector3.Dot(offset,cross)/cross.sqrMagnitude;
            if(crossing<=0f || crossing>2.8f)return;
            float distance = ahead + frontSpeed*crossing;
            if(distance<3f)return;
            float arrival = distance/Mathf.Max(1f,speed);
            if(arrival>crossing+1.6f || arrival<crossing-.25f)return;
            if(Mathf.Abs(arrival-crossing)<=.25f && carrier.persistentID.Id<other.persistentID.Id)return;
            limit=Mathf.Min(limit,Mathf.Max(0f,(distance-7f)/(crossing+.75f)));
        }

        // A transport parked beside the road can have a diagonal ramp lane
        // across the road. Clip the actual lane segment against the width of
        // this driver. There is no reservation once the transfer is over.
        // A stopped AI driver may try to reverse out of a presumed jam.
        // Leave that maneuver available only for the free space behind it.
        private static void RearRoom(GroundVehicle carrier, GroundVehicle other, Vector3 forward, ref float reverse)
        {
            if(other==null||other==carrier||other.disabled||other.HQ.Value!=carrier.HQ.Value||
                other.rb==null||other.IsSlung())return;
            var d=other.transform.position-carrier.transform.position;
            if(d.sqrMagnitude>38f*38f)return;
            float along=Vector3.Dot(d,forward);
            if(along>=0f||Vector3.Dot(forward,other.transform.forward)<.66f||
               !SameRoadHeight(carrier.transform.forward,d.y,along))return;
            float width=.5f*(carrier.definition.width+other.definition.width)+.6f;
            if((Flat(d)-forward*along).sqrMagnitude>width*width)return;
            float closing=Mathf.Max(0,Vector3.Dot(other.rb.velocity,forward));
            float room=-along-.5f*(carrier.definition.length+other.definition.length)-8f-closing*.32f-closing*closing/12f;
            reverse=Mathf.Min(reverse,Mathf.Max(0f,room*.68f));
        }

        private static void ConsiderRampLane(GroundVehicle carrier,Transfer other,Vector3 forward,ref float limit)
        {
            if(!other.ReservedExit || other.Vehicle==null || other.Vehicle==carrier ||
               other.Vehicle.disabled || other.Vehicle.HQ.Value!=carrier.HQ.Value ||
               other.Squad==null || other.Squad.Mode!=SquadMode.Deploying && other.Squad.Mode!=SquadMode.Boarding)return;
            var gate=other.Gate.ToLocalPosition()-carrier.transform.position;
            if(gate.sqrMagnitude>100f*100f)return;
            var end=other.Rally.ToLocalPosition()-carrier.transform.position;
            LimitForRampSegment(carrier,forward,gate,end,ref limit);
        }

        private static void LimitForRampSegment(GroundVehicle carrier,Vector3 forward,Vector3 gate,Vector3 end,ref float limit)
        {
            if((end-gate).sqrMagnitude>16f*16f)return;
            var side=Vector3.Cross(Vector3.up,forward);
            float a=Vector3.Dot(gate,side), b=Vector3.Dot(end,side);
            float width=carrier.definition.width*.5f+1.3f;
            if(Mathf.Min(a,b)>width || Mathf.Max(a,b)<-width)return;
            float enter=0f,leave=1f;
            if(Mathf.Abs(b-a)>.001f)
            {
                float left=(-width-a)/(b-a),right=(width-a)/(b-a);
                enter=Mathf.Clamp01(Mathf.Min(left,right));
                leave=Mathf.Clamp01(Mathf.Max(left,right));
            }
            var p=Vector3.Lerp(gate,end,enter);
            var q=Vector3.Lerp(gate,end,leave);
            float front=Vector3.Dot(p,forward),back=Vector3.Dot(q,forward);
            if(Mathf.Max(front,back)<=0f)return;
            // Ignore traffic underneath a bridge or on another level.
            if(!SameRoadHeight(carrier.transform.forward,p.y,front) &&
               !SameRoadHeight(carrier.transform.forward,q.y,back))return;
            float speed=Mathf.Max(0f,Vector3.Dot(carrier.rb.velocity,forward));
            float room=Mathf.Max(0f,Mathf.Min(front,back)-carrier.definition.length*.5f-3f-speed*.30f);
            limit=Mathf.Min(limit,Mathf.Min(Mathf.Sqrt(7f*room),room*.65f));
        }

        private static bool SameRoadHeight(Vector3 heading,float rise,float ahead)
        {
            if(Mathf.Abs(rise)<=3.5f)return true;
            // Compare against the local grade on sloping roads. A fixed world
            // height cutoff had hidden queues uphill until the last few metres.
            float flat=Mathf.Sqrt(heading.x*heading.x+heading.z*heading.z);
            return flat>.5f && Mathf.Abs(rise-ahead*heading.y/flat)<=2.5f;
        }

        private static void ConsiderFootTraffic(GroundVehicle carrier,Squad foot,Vector3 forward,ref float limit)
        {
            if(foot==null || foot.Vehicle==null || foot.Vehicle.disabled ||
                foot.Mode!=SquadMode.Ground && foot.Mode!=SquadMode.Deploying && foot.Mode!=SquadMode.Boarding)return;
            var offset=foot.transform.position-carrier.transform.position;
            if(Mathf.Abs(offset.y)>4f || offset.sqrMagnitude>45f*45f)return;
            offset.y=0f;
            float ahead=Vector3.Dot(offset,forward);
            if(ahead<=0f || (offset-forward*ahead).sqrMagnitude>10f*10f)return;
            // Do not block a whole lane for a center point between soldiers.
            foreach(var member in foot.Members)
            {
                if(member.Part==null || member.Part.hitPoints<=0f || FieldOperators.Detached(member))continue;
                var gap=member.Part.transform.position-carrier.transform.position;
                if(Mathf.Abs(gap.y)>3.5f)continue;
                gap.y=0f;
                float along=Vector3.Dot(gap,forward);
                if(along<=0f || (gap-forward*along).sqrMagnitude>2.45f*2.45f)continue;
                float free=along-carrier.definition.length*.5f-2f;
                limit=Mathf.Min(limit,Mathf.Max(0f,Mathf.Min(free*.72f,Mathf.Sqrt(Mathf.Max(0f,free)*9f))));
            }
        }
    }
}
