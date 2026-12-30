using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class StreetFooting
    {
        // A mission or depot places the squad centre. The prefab's outer
        // formation slots may be on the wrong side of a wall. Validate those
        // slots once, before the first published position. Never snap existing
        // walkers, crews or passengers to a formation during play.
        internal static void Seed(Squad s)
        {
            if(!s.Server||GameManager.gameState==GameState.Editor||s.Members.Length<2||
                s.DroneTeam!=null||s.BikeRiding||s.MemberMotion!=null||s.Mode!=SquadMode.Ground)return;
            var here=s.transform.position;
            if(!WalkSurface.GroundNear(here,s.Vehicle,null,0f,.65f,.65f,out var floor)||
                !WalkSurface.Free(floor,s.Vehicle,null))return;
            int restored=0;
            for(int i=0;i<s.Members.Length;i++)
            {
                var member=s.Members[i];
                if(member?.Part==null||member.Part.hitPoints<=0||FieldOperators.Detached(member))continue;
                var before=member.Part.transform.position;
                var flat=ParaFlight.Horizontal(before-floor);
                // Large offsets and stacked models have other spawn owners.
                if(flat.sqrMagnitude>16f*16f||Mathf.Abs(before.y-here.y)>1f)continue;
                // Two mission-editor starts or a group of depot spawns may
                // have valid individual slots yet overlap a neighbouring team.
                // Keep fixed weapon mounts at their authored positions.
                if(WalkSurface.Free(before,s.Vehicle,null)&&WalkSurface.Segment(floor,before,s.Vehicle,null)&&
                    (Emplacements.CrewServed(s,member)||StreetSpacing.ClearOfGroups(s,before,before,.62f)))continue;
                if(!Find(s,i,floor,flat,out var spot))continue;
                member.Part.transform.position=spot;
                restored++;
            }
            if(restored>0)InfantryDiagnostics.Event("street_spawn_adjusted",s,"slots="+restored);
        }

        static bool Find(Squad s,int index,Vector3 floor,Vector3 offset,out Vector3 position)
        {
            position=default;
            float radius=offset.magnitude;
            var axis=radius>.01f?offset/radius:Vector3.forward;
            // Keep the intended side of the formation where possible. If a
            // whole row is inside a house, fan the remaining slots inwards.
            for(int k=0;k<36;k++)
            {
                float r=k<9?Mathf.Max(.48f,radius-(k+1)*Mathf.Max(.58f,radius/9f)):1.1f+(k%4)*.85f;
                Vector3 p=floor+Quaternion.AngleAxis(k<9?0f:137.508f*(k-8),Vector3.up)*axis*r;
                if(!Separate(s,index,p)||!StreetSpacing.ClearOfGroups(s,p,p,.72f))continue;
                if(!WalkSurface.Step(floor,p,s.Vehicle,null,0f,out var supported)||
                    !WalkSurface.Free(supported,s.Vehicle,null))continue;
                position=supported;
                return true;
            }
            return false;
        }

        static bool Separate(Squad s,int index,Vector3 p)
        {
            for(int i=0;i<s.Members.Length;i++)
            {
                var other=s.Members[i];
                if(i==index||other?.Part==null||other.Part.hitPoints<=0||FieldOperators.Detached(other))continue;
                if(ParaFlight.Horizontal(other.Part.transform.position-p).sqrMagnitude<.83f*.83f)return false;
            }
            return true;
        }
    }
}
