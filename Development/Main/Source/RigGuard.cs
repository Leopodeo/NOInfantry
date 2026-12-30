using System.Runtime.CompilerServices;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // FieldDetail uses a shared renderer for its two authored skins. Unity
    // can retain the previous skin's vertex stream when the LOD changes
    // while culled, particularly if another camera explicitly requests it.
    // Rebind only that pair. Do not duplicate rigs, rewrite any shared mesh,
    // disable LOD or turn on offscreen animation for the whole formation.
    [HarmonyPatch(typeof(FieldDetail),"Switch")]
    internal static class VcsRigGuard
    {
        sealed class Transition
        {
            internal Mesh Mesh;
            internal int Changed,Visible;
        }
        static readonly ConditionalWeakTable<SkinnedMeshRenderer,Transition> changes=new();

        static bool Prefix(SkinnedMeshRenderer __0,Mesh __1,Mesh __2,bool __3)
        {
            var skin=__0;var source=__3?__1:__2;var next=__3?__2:__1;
            // Keep the original guard against another mod having changed the
            // model, and leave the ordinary same-layout path to the core.
            if(!skin||!source||!next||skin.sharedMesh!=source||
               source.vertexCount==next.vertexCount&&source.GetVertexBufferStride(0)==next.GetVertexBufferStride(0))return true;
            var bounds=skin.localBounds;
            bool enabled=skin.enabled;
            bool motion=skin.skinnedMotionVectors;
            try
            {
                // Invalidate both current and previous geometry before the
                // renderer rejoins culling. All flags are restored synchronously.
                if(enabled)skin.enabled=false;
                if(motion)skin.skinnedMotionVectors=false;
                skin.sharedMesh=null;
                skin.sharedMesh=next;
                var state=changes.GetOrCreateValue(skin);
                state.Mesh=next;state.Changed=Time.frameCount;state.Visible=-1;
            }
            finally
            {
                if(!skin.sharedMesh)skin.sharedMesh=source;
                skin.localBounds=bounds;
                if(motion)skin.skinnedMotionVectors=true;
                if(enabled)skin.enabled=true;
            }
            return false;
        }

        // DrawRenderer bypasses the normal LODGroup decision. Only the extra
        // heat mask waits for one naturally visible frame of the new layout.
        // The scene color, depth, body, shadow and distant LOD render as usual.
        internal static bool Ready(SkinnedMeshRenderer skin,Mesh expected)
        {
            if(skin.sharedMesh!=expected)return false;
            if(!changes.TryGetValue(skin,out var state)||state.Mesh!=expected)return true;
            int frame=Time.frameCount;
            if(frame==state.Changed)return false;
            if(state.Visible<0)state.Visible=frame;
            return frame!=state.Visible;
        }
    }
}
