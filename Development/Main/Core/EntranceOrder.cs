using UnityEngine;

namespace NOInfantry.Squads
{
    // Match paired pavement and room positions before the formation closes
    // up. The walking controller still checks every step. Only destinations
    // move between people, never identities, roles, orders or physical feet.
    internal static class EntranceOrder
    {
        // Used only by the host in the Unity movement tick.
        private static readonly Vector3[] start=new Vector3[Catalog.MaxMembers];
        private static readonly Vector3[] end=new Vector3[Catalog.MaxMembers];

        internal static ushort Assign(Squad s,GlobalPosition[] feet,GlobalPosition[] rooms,ushort candidates)
        {
            if(candidates==0||(candidates&(candidates-1))==0)return 0;
            int n=feet.Length;
            for(int i=0;i<n;i++)
            {
                if((candidates&(1<<i))==0)continue;
                start[i]=s.Members[i].Part.transform.position;
                end[i]=feet[i].ToLocalPosition();
            }

            // Reducing the sum of squared travel distances also removes
            // crossed paths. A tie keeps the old assignment. Stop once a
            // complete pass makes no improvements, even for large teams.
            ushort changed=0;
            for(int pass=0;pass<n;pass++)
            {
                bool improved=false;
                for(int i=0;i<n-1;i++)
                {
                    if((candidates&(1<<i))==0)continue;
                    var a=start[i];
                    for(int j=i+1;j<n;j++)
                    {
                        if((candidates&(1<<j))==0)continue;
                        var b=start[j];
                        var p=end[i];var q=end[j];
                        float d1=(a-q).sqrMagnitude,d2=(b-p).sqrMagnitude;
                        if(d1>24f*24f||d2>24f*24f||d1+d2+.05f>=(a-p).sqrMagnitude+(b-q).sqrMagnitude)continue;
                        if(!WalkSurface.Segment(a,q,s.Vehicle,null)||!WalkSurface.Segment(b,p,s.Vehicle,null))continue;
                        end[i]=q;end[j]=p;
                        (feet[i],feet[j])=(feet[j],feet[i]);
                        (rooms[i],rooms[j])=(rooms[j],rooms[i]);
                        changed|=(ushort)((1<<i)|(1<<j));
                        improved=true;
                    }
                }
                if(!improved)break;
            }
            return changed;
        }
    }
}
