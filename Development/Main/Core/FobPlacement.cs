using System;
using System.Linq;
using System.Runtime.CompilerServices;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class FobPlacement
    {
        private const float MaximumSlope = 10f;
        private const float LiftStep = .10f;
        private const int LiftSteps = 20;
        private const float SurfaceClearance = .05f;
        private const float OverheadClearance = 6f;
        private const float GroundSearchHeight = 12f;
        private const float SampleSpacing = 1.5f;
        private static readonly RaycastHit[] surfaceHits = new RaycastHit[24];
        private static readonly ConditionalWeakTable<BuildingDefinition, Deck> decks =
            new ConditionalWeakTable<BuildingDefinition, Deck>();

        private sealed class Deck
        {
            internal Bounds Bounds;
            internal float Height, FoundationDepth;
        }

        internal readonly struct Site
        {
            internal readonly BuildingDefinition Definition;
            internal readonly Vector3 Ground, Position;
            internal readonly Quaternion Rotation;
            internal readonly float DeckHeight;

            internal Site(BuildingDefinition definition, Vector3 ground, Vector3 position,
                Quaternion rotation, float height)
            { Definition=definition; Ground=ground; Position=position; Rotation=rotation; DeckHeight=height; }
        }

        private static BuildingDefinition Definition()
        {
            return Encyclopedia.i?.buildings.FirstOrDefault(d=>d?.unitPrefab!=null&&
                (d.unitName.IndexOf("helipad",StringComparison.OrdinalIgnoreCase)>=0||
                    d.name.IndexOf("helipad",StringComparison.OrdinalIgnoreCase)>=0)&&
                d.unitPrefab.GetComponentInChildren<Hangar>(true)!=null);
        }

        private static Deck ReadDeck(BuildingDefinition definition)
        {
            var prefab=definition.unitPrefab;
            var collider=prefab.GetComponent<MeshCollider>();
            var spawn=prefab.GetComponentInChildren<Hangar>(true)?.GetSpawnTransform();
            if(collider?.sharedMesh==null||spawn==null)return new Deck();

            var mesh=collider.sharedMesh;
            var native=mesh.bounds;
            float height=prefab.transform.InverseTransformPoint(spawn.position).y;
            // Read horizontal deck vertices where the native collider is readable.
            // Full collision bounds give a conservative footprint otherwise.
            Bounds bounds=native;
            if(mesh.isReadable)
            {
                bool started=false;
                foreach(var vertex in mesh.vertices)
                {
                    if(Mathf.Abs(vertex.y-height)>.05f)continue;
                    if(started)bounds.Encapsulate(vertex);
                    else{bounds=new Bounds(vertex,Vector3.zero);started=true;}
                }
            }
            return new Deck{Bounds=bounds,Height=height,FoundationDepth=height-native.min.y};
        }

        private static bool Surface(Vector3 position,out RaycastHit surface)
        {
            var ray=new Ray(position+Vector3.up*GroundSearchHeight,Vector3.down);
            int count=Physics.RaycastNonAlloc(ray,surfaceHits,2f*GroundSearchHeight,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
            var hits=surfaceHits;
            if(count==hits.Length)
            {
                hits=Physics.RaycastAll(ray,2f*GroundSearchHeight,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore);
                count=hits.Length;
            }
            surface=default(RaycastHit);
            float closest=float.MaxValue;
            for(int i=0;i<count;i++)
            {
                var hit=hits[i];
                if(hit.distance>=closest||WalkSurface.Owner(hit.collider)!=null)continue;
                surface=hit;closest=hit.distance;
            }
            return surface.collider!=null&&surface.point.y>=Datum.LocalSeaY-.02f;
        }

        internal static bool TryFit(Squad squad,Vector3 requested,out Site site,out string reason)
        {
            site=default(Site);
            var definition=Definition();
            if(definition==null){reason="Native helipad template unavailable.";return false;}
            var deck=decks.GetValue(definition,ReadDeck);
            if(deck.FoundationDepth<=0||deck.Bounds.size.x<1||deck.Bounds.size.z<1)
            {reason="Native helipad deck geometry unavailable.";return false;}
            if(!Surface(requested,out var center))
            {reason="FOB site needs dry supported ground.";return false;}
            if(Vector3.Angle(center.normal,Vector3.up)>MaximumSlope)
            {reason="FOB site slope exceeds "+MaximumSlope+"°.";return false;}

            // UnitSelection.MoveCursorTransforms uses this LookRotation with
            // the clicked normal and camera right. Use a fixed north heading
            // so the host places the same pad regardless of the player's view.
            var rotation=Quaternion.LookRotation(Vector3.Cross(Vector3.right,center.normal),center.normal);
            var position=center.point-rotation*(Vector3.up*deck.Height);
            var bounds=deck.Bounds;
            int samplesX=Mathf.CeilToInt(bounds.size.x/SampleSpacing);
            int samplesZ=Mathf.CeilToInt(bounds.size.z/SampleSpacing);
            float highest=0f,deepest=0f;
            for(int z=0;z<=samplesZ;z++)for(int x=0;x<=samplesX;x++)
            {
                var point=position+rotation*new Vector3(Mathf.Lerp(bounds.min.x,bounds.max.x,(float)x/samplesX),
                    deck.Height,Mathf.Lerp(bounds.min.z,bounds.max.z,(float)z/samplesZ));
                if(!Surface(point,out var ground))
                {reason="Part of the helipad footprint has no dry support.";return false;}
                float height=ground.point.y-point.y;
                highest=Mathf.Max(highest,height);
                deepest=Mathf.Max(deepest,-height);
            }

            var half=new Vector3(bounds.extents.x,OverheadClearance*.5f,bounds.extents.z);
            var clearance=rotation*new Vector3(bounds.center.x,
                deck.Height+half.y,bounds.center.z);
            for(int step=0;step<=LiftSteps;step++)
            {
                float lift=step*LiftStep;
                if(lift+deepest>deck.FoundationDepth*center.normal.y)break;
                if(lift<highest+SurfaceClearance)continue;
                var raised=position+Vector3.up*lift;
                bool blocked=false;
                foreach(var hit in Physics.OverlapBox(raised+clearance,half,rotation,
                    ShotPath.PhysicalMask,QueryTriggerInteraction.Ignore))
                {
                    var unit=WalkSurface.Owner(hit);
                    if(unit!=null)
                    {
                        if(unit==squad.Vehicle||unit is Missile||unit.GetComponent<Squad>()!=null)continue;
                        reason="Helipad deck occupied by "+unit.unitName+".";
                        return false;
                    }
                    blocked=true;
                }
                if(blocked)continue;
                site=new Site(definition,center.point,raised,rotation,deck.Height);
                reason=null;
                return true;
            }
            reason="Terrain or a solid obstacle blocks the helipad deck. Choose ground with less height variation.";
            return false;
        }
    }
}
