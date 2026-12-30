using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class SymmetricPixels
    {
        // For even, square masks invariant under both reflections and X/Y swap.
        // Generate one octant, then copy whole rows for the lower half.
        internal static Color32[] Bake(int n,Func<int,int,Color32> sample)
        {
            if(n<=0||(n&1)!=0)throw new ArgumentOutOfRangeException(nameof(n));
            var pixels=new Color32[n*n];
            for(int y=0;y<n/2;y++)
            {
                int row=y*n;
                for(int x=0;x<=y;x++)
                {
                    var color=sample(x,y);
                    pixels[row+x]=pixels[row+n-1-x]=color;
                    if(x!=y)pixels[x*n+y]=pixels[x*n+n-1-y]=color;
                }
                // Subsequent rows populate the upper triangle of this row.
            }
            for(int y=0;y<n/2;y++)
                Array.Copy(pixels,y*n,pixels,(n-1-y)*n,n);
            return pixels;
        }
    }
}
