using System.Collections.Generic;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    // The owned Ibis prefab has mesh-only slidingDoor_L/R objects, not
    // BayDoor components. Animate those actual panels without hiding them.
    internal static class IbisDoors
    {
        private static readonly Dictionary<Aircraft,IbisDoorRig> rigs=new Dictionary<Aircraft,IbisDoorRig>();
        private static IbisDoorRig For(Aircraft a)
        {
            if(a==null||!Transport.Supported(a.definition)||(DoorRouting.RearRampOnly(a.definition)||PrimroseCompatibility.Is(a.definition)))return null;
            IbisDoorRig rig;if(rigs.TryGetValue(a,out rig)&&rig!=null)return rig;
            rig=a.gameObject.AddComponent<IbisDoorRig>();rig.Bind(a);rigs[a]=rig;return rig;
        }
        internal static bool Manual(Aircraft a){var rig=For(a);return rig!=null&&rig.Manual;}
        internal static void SetManual(Aircraft a,bool value){var rig=For(a);if(rig!=null)rig.Manual=value;}
        internal static bool Portal(Aircraft a,int side,out Vector3 point)
        {var rig=For(a);return rig!=null?rig.Portal(side,out point):Missing(out point);}
        private static bool Missing(out Vector3 point){point=Vector3.zero;return false;}
        internal static bool Hold(Aircraft a,int side){var rig=For(a);if(rig==null)return false;rig.SideUntil[side<0?0:1]=Time.time+.5f;return rig.SideOpen(side);}
        internal static bool Hold(Aircraft a){var rig=For(a);if(rig==null)return false;rig.Until=Time.time+.5f;return rig.Open;}
        internal static void Reset(){foreach(var rig in rigs.Values)if(rig!=null)Object.Destroy(rig);rigs.Clear();}
    }
    internal sealed class IbisDoorRig:MonoBehaviour
    {
        private Aircraft aircraft;
        private readonly Transform[] panels=new Transform[2],stairs=new Transform[2];
        private readonly Quaternion[] stairRest=new Quaternion[2];
        private readonly Vector3[] closed=new Vector3[2],delta=new Vector3[2],portal=new Vector3[2];
        private readonly float[] amount=new float[2];internal readonly float[] SideUntil=new float[2];
        private readonly BayDoor[][] nativeSides=new BayDoor[2][];
        private bool compact;
        private Quaternion portClosed;
        private VeprLowerPanel lowerDoor;
        internal float Until;internal bool Manual;
        internal bool Open
        {
            get {
                if(!compact)return SideOpen(-1)&&SideOpen(1);
                int allowed=CargoBayOccupancy.Doors(aircraft);
                return allowed!=0&&((allowed&2)==0||SideOpen(-1))&&((allowed&4)==0||SideOpen(1));
            }
        }
        internal bool SideOpen(int side)
        {
            int i=side<0?0:1;
            if(nativeSides[i]!=null){
                foreach(var door in nativeSides[i])if(door==null||!door.IsOpen())return false;
                return nativeSides[i].Length>0;
            }
            return panels[i]!=null&&amount[i]>=.98f;
        }
        internal void Bind(Aircraft a)
        {
            aircraft=a;
            compact=CompactAirTransport.Is(a.definition);
            if(compact)CompactBench.Attach(a);
            if(compact)
            {
                if(CompactAirTransport.Vepr(a.definition))
                {
                    panels[0]=a.GetComponentsInChildren<Transform>(true).FirstOrDefault(t=>t.name=="HindHinge_door_L_up");
                    if(panels[0]!=null){
                        lowerDoor=VeprLowerPanel.TryCreate(a);
                        portClosed=panels[0].localRotation;
                        closed[0]=panels[0].localPosition;
                        portal[0]=new Vector3(-.91f,Cabin.For(a).Floor+.025f,1f);
                    }
                }
                else for(int i=0;i<2;i++)
                {
                    var set=a.weaponManager.hardpointSets.FirstOrDefault(b=>b.name==(i==0?"Left Bay Cargo":"Right Bay Cargo"));
                    var doors=set?.hardpoints?.FirstOrDefault()?.bayDoors;
                    if(doors==null||doors.Length==0||doors[0]==null)continue;
                    nativeSides[i]=doors;
                    panels[i]=doors[0].transform;
                    portal[i]=new Vector3(i==0?-.92f:.92f,Cabin.For(a).Floor+.025f,1.25f);
                }
                return;
            }
            var nodes=a.GetAllParts().Where(p=>p!=null).SelectMany(p=>p.GetComponentsInChildren<Transform>(true)).Distinct().ToArray();
            for(int i=0;i<2;i++)
            {
                bool ibis=Transport.IsIbis(a.definition);
                var panel=nodes.FirstOrDefault(t=>t.name==(ibis?(i==0?"slidingDoor_L":"slidingDoor_R"):(i==0?"door_L":"door_R")));panels[i]=panel;if(panel==null)continue;
                stairs[i]=ibis?nodes.FirstOrDefault(t=>t.name==(i==0?"stairs_L":"stairs_R")):null;if(stairs[i]!=null)stairRest[i]=stairs[i].localRotation;
                closed[i]=panel.localPosition;var mesh=panel.GetComponent<MeshFilter>();
                portal[i]=a.transform.InverseTransformPoint(!ibis&&mesh!=null?panel.TransformPoint(mesh.sharedMesh.bounds.center):panel.position);portal[i].y=Cabin.For(a).Floor+.025f;
                var renderer=panel.GetComponent<Renderer>();float length=1.9f;
                if(renderer!=null){var bounds=renderer.localBounds;length=Mathf.Clamp(Mathf.Abs(a.transform.InverseTransformVector(panel.TransformVector(Vector3.forward*(bounds.size.z))).z)+.12f,1.5f,2.7f);}
                delta[i]=panel.parent.InverseTransformVector(-a.transform.forward*length+a.transform.right*((i==0?-1:1)*.055f));
            }
        }
        internal bool Portal(int side,out Vector3 point)
        {int i=side<0?0:1;point=aircraft==null?Vector3.zero:aircraft.transform.TransformPoint(portal[i]);return panels[i]!=null&&panels[i].gameObject.activeInHierarchy;}
        private void LateUpdate()
        {
            if(aircraft==null)return;
            for(int i=0;i<2;i++)
            {
                bool opening=Manual||Time.time<Until||Time.time<SideUntil[i]||PhysicalRopes.UsesSide(aircraft,i==0?-1:1);
                if(nativeSides[i]!=null)
                {
                    if(opening && (CargoBayOccupancy.Doors(aircraft)&(i==0?2:4))!=0)
                        foreach(var door in nativeSides[i])if(door!=null)door.OpenDoor(.35f);
                    continue;
                }
                float last=amount[i];
                amount[i]=Mathf.MoveTowards(last,opening?1:0,Time.deltaTime/1.05f);
                float eased=Mathf.SmoothStep(0,1,amount[i]);
                if(panels[i]!=null)
                {
                    if(compact)
                    {
                        panels[i].localRotation=Quaternion.AngleAxis(-109f*eased,panels[i].parent.InverseTransformDirection(aircraft.transform.forward))*portClosed;
                        lowerDoor?.Animate(eased,aircraft.transform.forward);
                    }
                    else panels[i].localPosition=closed[i]+delta[i]*eased;
                    if(last==0&&amount[i]>0)FieldAudio.Play(Recording.HatchOpen,panels[i].position,FieldAudio.Bus.Hardware,.48f,56f,.95f,.11f);
                    if(last>0&&amount[i]==0)FieldAudio.Play(Recording.HatchClose,panels[i].position,FieldAudio.Bus.Hardware,.64f,65f,.91f,.11f);
                }
                if(stairs[i]!=null){var parent=stairs[i].parent;var world=Quaternion.AngleAxis((i==0?95f:-95f)*eased,aircraft.transform.forward)*parent.rotation*stairRest[i];stairs[i].localRotation=Quaternion.Inverse(parent.rotation)*world;}}
        }
        private void OnDestroy(){lowerDoor?.Dispose();for(int i=0;i<2;i++){if(nativeSides[i]!=null)continue;if(compact&&panels[i]!=null)panels[i].localRotation=portClosed;if(panels[i]!=null)panels[i].localPosition=closed[i];if(stairs[i]!=null)stairs[i].localRotation=stairRest[i];}}
    }
}

