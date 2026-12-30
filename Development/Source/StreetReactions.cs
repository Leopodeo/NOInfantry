using UnityEngine;

namespace NOInfantry.Squads
{
    // One flinch belongs to one exposed person. It is not a map contact,
    // a damage effect or an alternative means of detecting the shooter.
    internal struct StreetReaction
    {
        internal float Until;
        private float start,strength,side;
        internal void Notice(Member member,Vector3 where,bool direct)
        {
            if(member==null||!member.Part||member.Model==null||member.Model.Dead)return;
            var at=member.Part.transform;
            var to=where-at.position;
            float weight=direct?1f:Mathf.Lerp(.96f,.32f,Mathf.InverseLerp(.12f,3.2f,to.magnitude));
            float now=Time.time;
            bool ongoing=Until>now;
            Until=now+Mathf.Lerp(.8f,1.8f,weight);
            if(ongoing&&now-start<.25f)
            {
                strength=Mathf.Max(strength,weight);
                return;
            }
            side=Mathf.Clamp(Vector3.Dot(to.normalized,at.right)*1.25f,-1,1);
            start=now;strength=weight;
        }
        // Selection happens in the hit callback, before the first visual
        // frame has eased in. Rank the actual hit, not the pose's blend.
        internal float Priority(float now)=>now<Until?strength*Mathf.Clamp01((Until-now)/.65f):0f;
        internal float Weight(float now)
        {
            if(now>=Until||strength<=0)return 0;
            float t=now-start;
            float reflex=Mathf.SmoothStep(0,1,t/.095f)*(1f-Mathf.SmoothStep(0,1,(t-.12f)/.46f));
            float hold=Mathf.SmoothStep(0,1,t/.21f)*Mathf.SmoothStep(0,1,(Until-now)/.55f);
            return strength*(.75f*reflex+.25f*hold);
        }
        internal void Flinch(Transform rig,Transform chest,Transform head,float multiplier)
        {
            float weight=Weight(Time.time)*multiplier;
            if(weight<.001f)return;
            if(chest)chest.rotation=Quaternion.AngleAxis(12f*weight,rig.right)*
                Quaternion.AngleAxis(7f*side*weight,rig.forward)*chest.rotation;
            if(head)head.rotation=Quaternion.AngleAxis(10f*weight,rig.right)*head.rotation;
        }
    }

    // One quiet pair at a time. The closer soldier glances over and taps
    // their headset, the other glances back and nods. A busy hand wins
    // immediately over this local animation.
    internal struct IdleExchange
    {
        internal float Glance,Tap,Nod;
        int peerIndex;
        internal struct Pair
        {
            internal int Cycle,Lead,Reply;
            internal bool Chosen;
        }

        // One choice per quiet window, shared by every member. A pair must
        // actually be close and able to see each other across the pavement.
        private static Pair Choose(Squad squad,int cycle)
        {
            var result=new Pair{Chosen=true,Cycle=cycle,Lead=-1,Reply=-1};
            var members=squad.Members;
            for(int offset=0;offset<members.Length;offset++)
            {
                int i=(cycle+offset)%members.Length;
                if(!Free(members[i])||BinocularLookout.Scan(squad,members[i],i))continue;
                var at=members[i].Part.transform.position+Vector3.up*1.12f;
                float closest=7*7;
                for(int j=0;j<members.Length;j++)
                {
                    if(i==j||!Free(members[j])||BinocularLookout.Scan(squad,members[j],j))continue;
                    var point=members[j].Part.transform.position+Vector3.up*1.12f;
                    var d=(point-at).sqrMagnitude;
                    if(d>=closest||d<.36f||Mathf.Abs(at.y-point.y)>1.25f||
                        Physics.Linecast(at,point,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))continue;
                    closest=d;
                    result.Lead=i;result.Reply=j;
                }
                if(result.Lead>=0)break;
            }
            return result;
        }
        internal bool Active=>Glance!=0||Tap!=0||Nod!=0;
        internal static IdleExchange Sample(Squad squad,int index)
        {
            int n=squad.Members.Length;
            if(n<2||squad.DroneTeam!=null||squad.ShelterSlots!=null||
                !InfantryViewCache.Near(squad.transform.position,175))return default;
            float clock=Time.time+squad.Vehicle.persistentID.Id%37;
            float t=Mathf.Repeat(clock,13.8f);
            if(t>3.1f)return default;
            int cycle=Mathf.FloorToInt(clock/13.8f);
            if(!squad.Exchange.Chosen||squad.Exchange.Cycle!=cycle)squad.Exchange=Choose(squad,cycle);
            int first=squad.Exchange.Lead,second=squad.Exchange.Reply;
            if(first<0||second<0||first>=n||second>=n||(index!=first&&index!=second))return default;
            var lead=squad.Members[first];var reply=squad.Members[second];
            if(!Free(lead)||!Free(reply)||BinocularLookout.Scan(squad,lead,first)||BinocularLookout.Scan(squad,reply,second))return default;
            var direction=reply.Part.transform.position-lead.Part.transform.position;
            if(direction.sqrMagnitude>7f*7f||direction.sqrMagnitude<.36f)return default;
            bool answer=index==second;
            float time=t-(answer?.64f:0);
            float blend=Mathf.SmoothStep(0,1,time/.5f)*Mathf.SmoothStep(0,1,(2.25f-time)/.62f);
            float nod=answer?Mathf.Sin(Mathf.Clamp01((time-.54f)/.48f)*Mathf.PI):0;
            return new IdleExchange{Glance=blend,Tap=answer?0:blend,Nod=nod,peerIndex=answer?first:second};
        }
        static bool Free(Member m)=>m!=null&&m.Part&&m.Part.hitPoints>0&&m.Model!=null&&!m.Model.Dead&&!FieldOperators.Detached(m)&&
            !m.CombatProne&&!LauncherLoadout.SecondaryActive(m)&&m.Weapon is Gun&&
            (m.Role==Role.Rifle||m.Role==Role.Recon||m.Role==Role.Demolition||m.Role==Role.Grenadier)&&
            m.Turret&&m.Turret.GetTarget()==null&&(!m.SecondaryTurret||m.SecondaryTurret.GetTarget()==null);
        internal void Look(Squad s,Transform rig,Transform head)
        {
            if(!head||!Active)return;
            var peer=s.Members[peerIndex].Part;
            var flat=ParaFlight.Horizontal(peer.transform.position-rig.position);
            float angle=Mathf.Clamp(Vector3.SignedAngle(rig.forward,flat,rig.up),-52f,52f);
            head.rotation=Quaternion.AngleAxis(angle*Glance,rig.up)*Quaternion.AngleAxis(13f*Nod,rig.right)*head.rotation;
        }
    }
}
