using UnityEngine;

namespace NOInfantry.Squads
{
    // Geometry for visible poses. Eye probes only steer idle visuals. No changes
    // to the unit transform, native target, weapon, sight, or ballistic solver.
    internal static class CityPosture
    {
        private static readonly float[] offsets={0f,38f,-38f,76f,-76f,113f,-113f,156f,-156f,180f};
        private static readonly RaycastHit[] hits=new RaycastHit[12];

        private static float Open(Squad squad,Vector3 eye,float yaw)
        {
            var dir=Quaternion.Euler(0f,yaw,0f)*Vector3.forward;
            int count=Physics.SphereCastNonAlloc(eye,.15f,dir,hits,3.8f,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            float best=3.8f;
            for(int i=0;i<count;i++)
            {
                ref var hit=ref hits[i];
                if(hit.distance<best&&hit.collider!=null&&!WalkSurface.Ignore(hit.collider,squad.Vehicle,null))
                    best=hit.distance;
            }
            return best;
        }

        internal static float View(Squad squad,Vector3 at,float preferred,int index,bool low,out float sweep)
        {
            var eye=at+Vector3.up*(low?1.12f:1.55f);
            float yaw=preferred,clear=0,best=-1f;
            foreach(float offset in offsets)
            {
                float candidate=preferred+((index&1)==0?offset:-offset);
                float space=Open(squad,eye,candidate);
                float score=space-.003f*Mathf.Abs(offset);
                if(score>best){best=score;yaw=candidate;clear=space;}
                if(space>=3.65f)break;
            }
            sweep=Mathf.Clamp01((clear-.85f)*.60f);
            return yaw;
        }

        // Compare both bodies in the ground plane. A standing character counts as
        // a point, a prone one as a segment. Parallel and crossing poses both matter.
        private static float Near(Vector3 point,Vector3 a,Vector3 extent)
        {
            Vector3 offset=point-a;
            float t=Mathf.Clamp01(Vector3.Dot(offset,extent)/Mathf.Max(.001f,extent.sqrMagnitude));
            return (offset-t*extent).sqrMagnitude;
        }

        internal static bool Room(Squad s,int index,Vector3 start,Vector3 forward,ushort planned)
        {
            Vector3 body=forward*1.63f;
            if(!StreetSpacing.ClearOfGroups(s,start,start+body,.50f))return false;
            for(int j=0;j<s.Members.Length;j++)
            {
                if(j==index)continue;
                var m=s.Members[j];
                if(m.Part==null||m.Part.hitPoints<=0||m.Model.Dead||FieldOperators.Detached(m))continue;
                var pos=m.Part.transform.position;
                if(Mathf.Abs(pos.y-start.y)>.68f)continue;
                pos.y=start.y;
                if((pos-start).sqrMagnitude>16f)continue;
                if(Near(pos,start,body)<.50f*.50f)return false;
                if((planned&(1<<j))==0&&(!m.CombatProne||j<index))continue;
                Vector3 other=ParaFlight.Horizontal(m.Part.transform.forward).normalized*1.63f;
                if(Near(pos+other,start,body)<.48f*.48f||Near(start,pos,other)<.48f*.48f||
                   Near(start+body,pos,other)<.48f*.48f)return false;
                float cross=body.x*other.z-body.z*other.x;
                if(Mathf.Abs(cross)<.0001f)continue;
                var delta=pos-start;
                float t=(delta.x*other.z-delta.z*other.x)/cross;
                float u=(delta.x*body.z-delta.z*body.x)/cross;
                if(t>0&&t<1&&u>0&&u<1)return false;
            }
            return true;
        }
    }
}
