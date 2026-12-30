using UnityEngine;

namespace NOInfantry.Squads
{
    // Coordinates in screen pixels. The long axis follows the reload arrow.
    // Preserve the grab offset so a forgiving pickup cannot advance a step.
    internal static class ReloadStroke
    {
        internal static bool CanGrab(Vector2 pointer,Vector2 handle,Vector2 path,float width,float height)
        {
            float length=path.magnitude;
            if(length<4f||height<=0||width<=0)return false;
            var axis=path/length;
            var offset=pointer-handle;
            float scale=Mathf.Min(height,width*.75f);
            float along=(Vector2.Dot(offset,axis)+.045f*scale)/(.32f*scale);
            float across=(offset.x*axis.y-offset.y*axis.x)/(.227f*scale);
            return along*along+across*across<=1f;
        }

        // If picked up near the edge, cap the stroke to the usable distance
        // along the arrow. A tap and movement across the arrow still do nothing.
        internal static Vector2 Reachable(Vector2 pointer,Vector2 path,float progress,float width,float height)
        {
            float length=path.magnitude;
            if(length<4)return path;
            var axis=path/length;
            float room=length;
            if(axis.x>.001f)room=Mathf.Min(room,(width-2-pointer.x)/axis.x);
            if(axis.x<-.001f)room=Mathf.Min(room,(2-pointer.x)/axis.x);
            if(axis.y>.001f)room=Mathf.Min(room,(height-2-pointer.y)/axis.y);
            if(axis.y<-.001f)room=Mathf.Min(room,(2-pointer.y)/axis.y);
            float remaining=Mathf.Max(.08f,1-progress);
            if(room>=length*remaining)return path;
            // Do not turn a tiny movement against an edge into a completed reload.
            return axis*Mathf.Min(length,Mathf.Max(18f,room/remaining));
        }
    }
}
