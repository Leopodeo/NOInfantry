using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Use the common field-artillery shader, mesh cache, castings and etched
    // lettering. The 155 has a larger yaw ring and a separate swinging block.
    internal sealed partial class CannonModel
    {
        internal sealed partial class HowitzerBody
        {
            internal Transform Root{get;private set;}
            internal Transform Assembly=>assembly;
            internal List<(Renderer renderer,bool prior)> Stock=>stock;
            internal Transform Display{get;private set;}
            internal FieldWeapon Field{get;private set;}
            internal bool Offered=>bearer>0;
            internal bool Working=>assembly&&Root&&native&&Field;
            Transform assembly,native,elevating,slide,door,lever,projectile,charge,seal,caseFrame;
            readonly List<(Renderer renderer,bool prior)> stock=new();
            static readonly Vector3 hinge=P(-.177f,-.008f,-.71f);
            static readonly Vector3 grip=P(.119f,.011f,-.127f);
            static readonly Vector3 handleCenter=P(.174f,0,-.034f);
            static Quaternion Swing(float amount)=>Quaternion.AngleAxis(117f*amount,Y);
            static Quaternion Arc(float u)=>Swing(Mathf.SmoothStep(0,1,Mathf.InverseLerp(.17f,1,u)));
            static Quaternion HandleRoll(float amount)=>Quaternion.AngleAxis(-47f*Mathf.Clamp01(3*amount),Z);
            const float Lip=-.671f;
            float lastStroke,sinceEject=-100;
            bool fetching,armedCase,previouslyWorking;
            int bearer;
            Vector3 offer;
            internal float Height=>Root?assembly.InverseTransformPoint(Root.position).y:1;
            internal Vector3 Handle=>lever.TransformPoint(grip);
            internal Vector3 Cord=>door.TransformPoint(P(.04f,.092f,-.044f));
            internal Quaternion HandleRotation=>lever.rotation;
            internal Vector3 HandleAt(float u)=>slide.TransformPoint(hinge+Arc(u)*(handleCenter+HandleRoll(u)*grip));
            internal Vector3 Chamber=>slide.TransformPoint(P(0,0,Lip));
            internal Vector3 Rest=>Root.TransformPoint(offer);
            internal Vector3 Align(bool bag)=>slide.TransformPoint(P(0,0,bag?-.897f:-1.076f));
            internal Vector3 Round(bool bag)=>(bag?charge:projectile).position;
            internal Quaternion Orientation(bool bag)=>(bag?charge:projectile).rotation;
            internal Vector3 Base(bool bag)
            {
                var t=bag?charge:projectile;
                var p=slide.InverseTransformPoint(t.TransformPoint(-Z*(bag?.144f:.336f)));
                p.z=Mathf.Min(p.z,Lip-.022f);
                return slide.TransformPoint(p);
            }
            internal Vector3 StartBase(bool bag)=>Align(bag)-slide.forward*(bag?.144f:.336f);

            void Hide(Transform t)
            {
                if(!t)return;
                foreach(var renderer in t.GetComponentsInChildren<Renderer>(true))
                {
                    stock.Add((renderer,renderer.forceRenderingOff));
                    renderer.forceRenderingOff=true;
                }
            }
            static Transform Piece(Transform parent,string name,System.Action<MeshBuild> build,Vector3 at=default)
            {
                var child=Part(parent,"155 / "+name,build,at);
                child.name="VCS / 155 / "+name;
                return child;
            }
            internal bool Bind(FieldWeapon field)
            {
                if(Field==field&&Working)return true;
                Clear();
                if(!field||field.Kind!=3||!field.Turret||!field.Vehicle)return false;
                var pivot=F.Get<Transform>(field.Turret,"elevationTransform");
                if(!pivot||!pivot.Find("155mm breech and barrel"))return false;
                native=pivot;Field=field;
                try
                {
                    Hide(field.transform.Find("155mm carriage and split trails"));
                    Hide(field.Turret.transform.Find("155mm rotating shield"));
                    Hide(pivot.Find("155mm breech and barrel"));
                    // Suppress only the local duplicating hardware, including
                    // the stock automatic loading prop. All assigned operators,
                    // feet, hands, hitboxes and native transforms remain active.
                    for(int i=0;i<3;i++)Hide(field.transform.Find("Crew station "+(i+1)));
                    assembly=new GameObject("VCS / 155 / Emplacement"){hideFlags=HideFlags.DontSave}.transform;
                    assembly.SetParent(field.transform,false);
                    var baseRig=Piece(assembly,"Split trails",Carriage);
                    baseRig.localScale=P(1.34f,1.04f,1.48f);
                    Piece(baseRig,"Transport wheels",WheelSet);
                    Root=Piece(assembly,"Traverse frame",Platform);
                    Display=Piece(Root,"Fire terminal",Console,P(-.643f,.182f,-.373f));
                    Display.localRotation=Quaternion.Euler(23f,-9f,0);
                    elevating=Piece(Root,"Double buffer",Jacket);
                    slide=Piece(elevating,"Ordnance and breech",Ordnance);
                    door=Piece(slide,"Swing block",Plug,hinge);
                    lever=Piece(door,"Lock handle",HandleMesh,handleCenter);
                    seal=Piece(slide,"Spent seal",Seal);
                    projectile=Piece(Root,"Projectile",ShellMesh);
                    charge=Piece(Root,"Charge",ChargeMesh);
                    caseFrame=Piece(Root,"Open supply case",OpenCase);
                    StationDetail.Attach(assembly,Root,0,stock);
                    Pose(0,0,0,false,false);
                    return true;
                }
                catch{Clear();throw;}
            }
            internal void Clear()
            {
                StationDetail.Drop(assembly);
                foreach(var p in stock)if(p.renderer)p.renderer.forceRenderingOff=p.prior;
                stock.Clear();
                if(assembly)
                {
                    assembly.gameObject.SetActive(false);
                    Object.Destroy(assembly.gameObject);
                }
                Field=null;
                Root=Display=native=assembly=elevating=slide=door=lever=seal=projectile=charge=caseFrame=null;
                fetching=armedCase=previouslyWorking=false;bearer=0;lastStroke=0;sinceEject=-100;
            }
            static void Visible(Transform t,bool on)
            {if(t.gameObject.activeSelf!=on)t.gameObject.SetActive(on);}

            void Source()
            {
                bearer=0;
                // The native crew stands on the carriage, independent of the
                // traverse angle. Use a handoff only within reach of the open
                // gun. A side-on or reversed mount draws from its ground case.
                var view=Field.StationView;
                if(view)
                {
                    for(int i=1;i<=2;i++)
                    {
                        var frame=view.Station(i);
                        if(!frame)continue;
                        var pos=Root.InverseTransformPoint(frame.TransformPoint(P(0,1.11f,.436f)));
                        if(pos.x<.34f||pos.x>.941f||pos.z>-.30f||pos.z< -1.57f||Mathf.Abs(pos.y)>.61f)continue;
                        offer=pos;bearer=i;break;
                    }
                }
                if(!Offered)
                {
                    // Lay the open carrier beside the trail, between its
                    // spade and the yoke. No folding tray or extra inventory.
                    offer=P(.56f,.344f-Height,-1.174f);
                    caseFrame.localPosition=offer;
                }
            }
            internal bool Hand(CrewStationView view,int slot,int finger,out Vector3 goal)
            {
                goal=default;
                if(!Working||Field.StationView!=view||!Offered||slot!=bearer||!fetching)return false;
                bool bag=lastStroke>=3;
                float t=Mathf.Clamp01(lastStroke-(bag?3:1));
                var station=view.Station(slot);
                if(!station)return false;
                var offset=Z*((finger==0?-1:1)*(bag?.109f:.219f));
                var at=Round(bag)+Orientation(bag)*(offset+P(.044f,-.038f,0));
                var back=station.TransformPoint(P(finger==0?-.127f:.127f,1.061f,.31f));
                goal=Vector3.Lerp(at,back,Mathf.SmoothStep(0,1,Mathf.InverseLerp(.03f,.25f,t)));
                return true;
            }
            void Carry(Transform item,bool bag,float u)
            {
                float move=Mathf.Clamp01(u),push=Mathf.Clamp01(u-1);
                var target=Align(bag);
                var lift=Mathf.Sin(Mathf.PI*move);
                var center=Vector3.Lerp(Rest,target,move)+Root.rotation*P(0,lift*(Offered?.084f:.159f),-(Offered?.252f:.088f)*lift);
                var rot=Quaternion.Slerp(Root.rotation,slide.rotation,move)*Quaternion.Euler(-6*lift,0,12*lift);
                var last=slide.TransformPoint(P(0,0,bag?-.502f:-.014f));
                item.SetPositionAndRotation(Vector3.Lerp(center,last,push),rot);
            }
            internal void Pose(float phase,float recoil,float load,bool working,bool spent)
            {
                if(!Working)return;
                Root.SetPositionAndRotation(native.position,Field.Turret.transform.rotation);
                // The simulated muzzle keeps tracking the mission while the
                // local cradle levels to make the loading interaction legible.
                elevating.localRotation=Quaternion.Slerp(Quaternion.Inverse(Root.rotation)*native.rotation,
                    Quaternion.identity,load);
                slide.localPosition=-Z*(.205f*recoil);
                if(!working)
                {
                    phase=0;bearer=0;armedCase=false;
                }
                else if(!previouslyWorking||phase<.66f||lastStroke<3&&phase>=3)
                {
                    // Re-evaluate the helper's reach after the carriage turns
                    // to the chosen mission, before presenting each item.
                    Source();
                    if(!previouslyWorking)armedCase=spent;
                }
                previouslyWorking=working;
                float open=Mathf.Clamp01(phase)-Mathf.Clamp01(phase-5);
                door.localRotation=Arc(open);
                lever.localRotation=HandleRoll(open);
                if(armedCase&&open>.77f){sinceEject=Time.time;armedCase=false;}
                float empty=Mathf.Clamp01((Time.time-sinceEject)/.44f);
                Visible(seal,empty<1||(armedCase&&working));
                if(empty<1)
                {
                    seal.localPosition=P(.193f*empty,.135f*empty-.57f*empty*empty,Lip-.48f*empty);
                    seal.localRotation=Quaternion.Euler(320*empty,25*empty,52*empty);
                }
                else if(armedCase)seal.SetLocalPositionAndRotation(Z*(Lip+.002f),Quaternion.identity);
                fetching=working&&((phase>=.66f&&phase<1.38f)||(phase>=3&&phase<3.38f));
                Visible(caseFrame,working&&!Offered&&phase<4.96f);
                Visible(projectile,working&&phase>=.66f&&phase<4.38f);
                Visible(charge,working&&phase>=3&&phase<5.94f);
                if(projectile.gameObject.activeSelf)Carry(projectile,false,phase-1);
                if(charge.gameObject.activeSelf)Carry(charge,true,phase-3);
                lastStroke=phase;
            }
        }
    }

    [HarmonyPatch(typeof(CrewStationView),nameof(CrewStationView.Handle))]
    static class HowitzerHandoff
    {
        static void Postfix(CrewStationView __instance,int __0,int __1,ref Vector3 __result)
        {
            if(VcsHowitzer.Active&&VcsHowitzer.Body.Hand(__instance,__0,__1,out var point))__result=point;
        }
    }
}
