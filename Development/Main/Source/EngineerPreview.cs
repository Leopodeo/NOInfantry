using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static partial class VcsTools
    {
        readonly struct Shape
        {
            internal readonly Mesh Mesh;
            internal readonly Matrix4x4 Local;
            internal Shape(Mesh mesh,Matrix4x4 local){Mesh=mesh;Local=local;}
        }
        static readonly List<Shape> shapes=new();
        static Material projection;
        static GameObject template;
        static Squad owner;
        static int selected=-1,shownFrame=-1;
        static float resample;
        static GlobalPosition requested,origin;
        static Quaternion rotation;
        static string problem;
        internal static bool PreviewVisible=>shownFrame==Time.frameCount;
        internal static string PreviewProblem=>problem;
        internal static void ClearPreview()
        {
            VcsRepairs.Clear();
            if(projection)Object.Destroy(projection);
            projection=null;template=null;owner=null;shapes.Clear();selected=shownFrame=-1;
        }
        // Only borrow mesh data. A preview must never instantiate a weapon,
        // register a Unit, intercept the sight ray or reserve a build site.
        static void ReadShapes(GameObject prefab)
        {
            if(template==prefab&&shapes.Count>0)return;
            shapes.Clear();template=prefab;
            if(!prefab)return;
            var skip=new HashSet<Renderer>();
            foreach(var group in prefab.GetComponentsInChildren<LODGroup>(true))
            {
                var levels=group.GetLODs();
                for(int i=1;i<levels.Length;i++)foreach(var r in levels[i].renderers)if(r)skip.Add(r);
                if(levels.Length>0)foreach(var r in levels[0].renderers)if(r)skip.Remove(r);
            }
            var root=prefab.transform;
            var local=Matrix4x4.Scale(root.localScale)*root.worldToLocalMatrix;
            foreach(var filter in prefab.GetComponentsInChildren<MeshFilter>(true))
            {
                if(!filter.sharedMesh||!filter.TryGetComponent<MeshRenderer>(out var r)||!r.enabled||skip.Contains(r))continue;
                var node=filter.transform;
                while(node&&node!=root&&node.gameObject.activeSelf)node=node.parent;
                if(node!=root)continue;
                shapes.Add(new Shape(filter.sharedMesh,local*filter.transform.localToWorldMatrix));
            }
        }
        static UnitDefinition Project(int recipe)
        {
            if(recipe==VcsRecoilless.Recipe)return VcsRecoilless.Emplacement;
            return recipe switch {
                0=>FobPlacement.Definition(),
                1 or 2 or 3=>FieldVariants.Get(recipe-1),
                4 or 5=>FieldStructures.Definitions[recipe-4],
                6=>FieldVariants.Get(3),
                7 or 8=>FieldDefenses.Definitions[recipe-7],
                _=>null};
        }
        static string SamplePlacement(Squad s,int recipe,GlobalPosition mark)
        {
            requested=origin=mark;rotation=s.transform.rotation;
            if(!SquadCommandUI.TryMapGround(mark,out var supported))return "Choose dry, supported land";
            var at=supported.ToLocalPosition()-Vector3.up*Plugin.GroundHeight.Value;
            origin=at.ToGlobalPosition();
            if((at-s.transform.position).sqrMagnitude>500*500)return "Beyond 500 m from engineers";
            if(recipe==0)
            {
                rotation=Quaternion.identity;
                if(!FobPlacement.TryFit(s,at,out var pad,out string error))return error;
                origin=pad.Position.ToGlobalPosition();rotation=pad.Rotation;
            }
            else
            {
                if(!EngineeringWork.ValidGunSite(s,at,out var ground,out var error,recipe))return error;
                if(recipe==7||recipe==8)ground+=Vector3.up*FieldDefenseAccess.Foundation(recipe-7);
                origin=ground.ToGlobalPosition();
            }
            int shortfall=EngineerRecipes.Costs[recipe]-SupportTeams.Materials(s);
            return shortfall>0?"Need "+shortfall+" more supplies":null;
        }
        internal static void Preview(Squad s)
        {
            if(VcsKit.Slot!=5||!s||!VcsKit.Shown||!VcsTransit.OnFoot(s,VcsLink.Index)||
                VcsView.InMenu||DynamicMap.mapMaximized||VcsCommand.Busy||VcsDeployment.Open||
                VcsTransport.Menu||VcsTactical.Open||VcsPad.Wheel||VcsScout.Open||VcsVehicle.Active||VcsDeath.Blocked)return;
            int recipe=VcsKit.Recipe;
            if(!EngineerRecipes.Valid(recipe)||!s.TryGetComponent<EngineeringWork>(out var work)||work.ordered||work.TryProgress(out _))return;
            if(!SightSurface(500,out var mark,out _,out var surface))
            {VcsRepairs.Clear();shownFrame=Time.frameCount;problem="Aim at terrain or a friendly unit within 500 m";resample=0;return;}
            if(VcsRepairs.Preview(s,surface))return;
            shownFrame=Time.frameCount;
            if(owner!=s||selected!=recipe||!template||Time.unscaledTime>=resample||
                (mark-requested).sqrMagnitude>.16f)
            {
                owner=s;selected=recipe;
                var def=Project(recipe);
                ReadShapes(def?def.unitPrefab:null);
                problem=SamplePlacement(s,recipe,mark);
                resample=Time.unscaledTime+(recipe==0?.1f:.05f);
            }
            if(shapes.Count==0)return;
            if(!projection)
            {
                var shader=Shader.Find("Sprites/Default");
                if(!shader)return;
                projection=new Material(shader){name="BattleSpace / Construction preview",hideFlags=HideFlags.HideAndDontSave};
            }
            projection.color=problem==null?new Color(.43f,1f,.42f,.26f):new Color(1f,.29f,.14f,.28f);
            var matrix=Matrix4x4.TRS(origin.ToLocalPosition(),rotation,Vector3.one);
            var eye=VcsView.Camera;
            foreach(var part in shapes)
            {
                if(!part.Mesh)continue;
                var world=matrix*part.Local;
                for(int i=0;i<part.Mesh.subMeshCount;i++)
                    Graphics.DrawMesh(part.Mesh,world,projection,0,eye,i,null,ShadowCastingMode.Off,false,null,LightProbeUsage.Off);
            }
        }
    }
}
