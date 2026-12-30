using System;
using Cysharp.Threading.Tasks;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class InfantryFootsteps
    {
        private struct Surface
        {
            internal Collider Shape;
            internal Recording Type;
        }
        // Cache classification, never the sample point. A long mesh can have
        // level grass and a loose slope. Contacts still follow actual footsteps.
        private static readonly Surface[] surfaces=new Surface[64];
        internal static bool Ready => RecordingBank.Ready;
        internal static UniTask Load()=>RecordingBank.Load();

        private static bool Has(string haystack,string part)=>
            haystack!=null&&haystack.IndexOf(part,StringComparison.OrdinalIgnoreCase)>=0;

        private static Recording MaterialAt(Collider shape)
        {
            if(shape.gameObject.layer==PhysicsLayers.Ships)return Recording.Deck;
            var surface=shape.sharedMaterial;
            var mesh=shape as MeshCollider;
            var text=shape.name+" "+(surface!=null?surface.name:"")+" "+
                (mesh!=null&&mesh.sharedMesh!=null?mesh.sharedMesh.name:"");
            if(Has(text,"tarmac")||Has(text,"concrete")||Has(text,"pavement")||Has(text,"building")||
               Has(text,"asphalt")||Has(text,"runway")||Has(text,"helipad")||Has(text,"road"))return Recording.Hard;
            if(Has(text,"metal")||Has(text,"steel")||Has(text,"deck")||Has(text,"grate"))return Recording.Deck;
            if(Has(text,"wood")||Has(text,"plank")||Has(text,"timber"))return Recording.Plank;
            if(Has(text,"gravel")||Has(text,"rock")||Has(text,"sand")||Has(text,"rubble")||
               Has(text,"shingle")||Has(text,"desert"))return Recording.Gravel;
            if(shape is TerrainCollider||Has(text,"terrain")||Has(text,"grass")||Has(text,"soil")||
               Has(text,"landscape")||Has(text,"ground tile")||Has(text,"dirt"))return Recording.Turf;
            return Recording.Hard;
        }

        internal static Recording Classify(Collider shape,float normalY)
        {
            Recording surface=Recording.Turf;
            if(shape!=null)
            {
                int slot=(shape.GetInstanceID()>>1)&63;
                if(surfaces[slot].Shape!=shape)
                    surfaces[slot]=new Surface{Shape=shape,Type=MaterialAt(shape)};
                surface=surfaces[slot].Type;
            }
            return surface==Recording.Turf&&normalY<.875f?Recording.Gravel:surface;
        }

        internal static Recording Ground(Vector3 foot)
        {
            if(Physics.Raycast(foot+Vector3.up*.39f,Vector3.down,out var hit,1.05f,
                PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore))
                return Classify(hit.collider,hit.normal.y);
            return Recording.Turf;
        }

        internal static void Plant(Vector3 foot, Camera listener, bool cabin, bool running,bool inside,bool aircraft=false,Transform body=null)
        {
            float range=running?39f:30f;
            if(!FieldAudio.Within(foot,range)||Plugin.StepsGain.Value<=0)return;
            bool bay=cabin&&aircraft&&RecordingBank.Has(Recording.CabinBoot);
            var sound=bay?Recording.CabinBoot:cabin?Recording.Deck:inside?Recording.Hard:Ground(foot);
            if(FieldAudio.Play(sound,foot,FieldAudio.Bus.Foot,bay?.30f:running?.31f:.225f,range,
                running?1.037f:.981f,.022f,cabin||inside,follow:cabin?body:null))SoldierSound.Steps++;
        }
    }
}