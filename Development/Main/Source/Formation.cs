using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static partial class VcsDeployment
    {
        // Group membership is a local selection aid. Adding an icon never
        // changes its HQ, its commander, its passenger state or its driver.
        static int focus=-1;
        static readonly Dictionary<Squad,Player> deployed=new();
        static bool Reserved(Squad s,Player p)
        {
            if(!s||!s.Server||!deployed.TryGetValue(s,out var creator))return false;
            if(!creator||!s.Vehicle||creator.HQ!=s.Vehicle.HQ.Value)
            {deployed.Remove(s);return false;}
            return p!=creator;
        }
        // Keep local loopback peers with zero or shared platform IDs distinct.
        // Never allow a failed command check to become a grant.
        [HarmonyPostfix,HarmonyPatch(typeof(SquadOwnership),"CanCommand")]
        static void CheckOwner(Squad __0,Player __1,ref bool __result)
        {if(__result&&Reserved(__0,__1))__result=false;}
        [HarmonyPostfix,HarmonyPatch(typeof(SquadOwnership),"CanCollect")]
        static void CheckPickup(Squad __0,Player __1,ref bool __result)
        {if(__result&&Reserved(__0,__1))__result=false;}

        static Unit ResolveAt(int i,Player p)=>i>=0&&i<group.Count?ResolveId(group[i],p):null;
        static Unit ResolveId(uint id,Player p)
        {
            if(!p||!p.HQ||!new PersistentID{Id=id}.TryGetUnit(out var unit)||!unit||unit.disabled||unit.HQ.Value!=p.HQ)return null;
            return unit;
        }
        static Unit MapUnit(Unit u)
        {
            if(u&&u.TryGetComponent<Squad>(out var s)&&s.Mode==SquadMode.Carried&&
                new PersistentID{Id=s.CarrierId}.TryGetUnit(out var carrier)&&carrier)return carrier;
            return u;
        }
        // Keep the old roster intact while the host considers an attachment,
        // including a lost slot that would otherwise be evicted on rejection.
        static bool AddElement(uint id,Player p,bool commit)
        {
            if(group.Contains(id))return true;
            if(group.Count>=Limit)
            {
                int lost=-1;
                for(int i=0;i<group.Count;i++)if(!ResolveAt(i,p)){lost=i;break;}
                if(lost<0)return false;
                if(commit)group.RemoveAt(lost);
            }
            if(commit){focus=group.Count;group.Add(id);}
            return true;
        }
        internal static bool ContainsUnit(Unit entry)=>entry&&(group.Contains(entry.persistentID.Id)||WingNumber(entry)>0);
        internal static void RemoveElement(Player p,uint id)
        {
            if(AwaitingPlatoon()||!p||group.IndexOf(id)<0)return;
            joiningInfantry=0;
            var u=ResolveId(id,p);var wing=u?MapUnit(u) as GroundVehicle:null;
            if(wing&&WingNumber(wing)>0)
            {
                bool shared=false;
                for(int i=0;i<group.Count;i++)if(group[i]!=id&&GroupUnit(i,p)==wing){shared=true;break;}
                if(!shared){SendPlatoon(PlatoonOp.Detach,wing,id);return;}
            }
            group.Remove(id);focus=-1;Vcs.Notify("Removed from formation");
        }
        internal static void Toggle(Squad selected,Player p)
        {
            if(AwaitingPlatoon())return;
            joiningInfantry=0;
            Unit unit=selected?selected.Vehicle:VcsVehicle.Selected();
            if(!unit||selected&&!SquadOwnership.CanCommand(selected,p))
            {Vcs.Notify("Select one available friendly squad or vehicle");return;}
            uint id=unit.persistentID.Id;
            var wing=MapUnit(unit) as GroundVehicle;
            int index=group.IndexOf(id);
            if(WingNumber(wing)>0)
            {
                // A passenger and its carrier may share an icon. Removing one
                // alias leaves the other intact. A linked hull missing from
                // the roster can always be detached directly, even at capacity.
                bool shared=false;
                for(int i=0;i<group.Count;i++)if(i!=index&&GroupUnit(i,p)==wing){shared=true;break;}
                if(!shared||index<0&&unit==wing){SendPlatoon(PlatoonOp.Detach,wing,id);return;}
            }
            if(index>=0)
            {
                group.RemoveAt(index);focus=-1;
                Vcs.Notify("Removed from formation");return;
            }
            bool attach=Linked&&wing&&wing!=PlatoonLead&&wing.TryGetComponent<Squad>(out _)==FootMode&&WingNumber(wing)==0;
            if(!AddElement(id,p,!attach))
            {Vcs.Notify("Four elements assigned. Use Platoon / Organize to free a slot.");return;}
            if(attach)SendPlatoon(PlatoonOp.Attach,wing,id);
            else Vcs.Notify("Assigned to "+labels[focus]);
        }
        static void Switch(Player p,int step,bool map)
        {
            if(VcsVehicle.Pending||VcsLink.Pending||VcsManifest.Pending||pending!=0)return;
            int index=focus;
            if(!map)
            {
                var current=VcsLink.Local?VcsLink.Local.Vehicle:VcsVehicle.Local;
                if(current)index=group.IndexOf(current.persistentID.Id);
            }
            if(index<0&&step<0)index=0;
            for(int j=0;j<group.Count;j++)
            {
                index=(index+step+group.Count)%group.Count;
                var unit=ResolveAt(index,p);
                if(!unit)continue;
                if(map)
                {
                    var icon=MapUnit(unit);
                    if(!icon)continue;
                    DynamicMap.i.UnselectAll();DynamicMap.i.SelectIcon(icon);
                    VcsManifest.ClearSelection();
                    Vcs.Notify(labels[index]+"    /    "+unit.definition.unitName);
                }
                else if(unit.TryGetComponent<Squad>(out var next))
                {
                    int i=VcsRules.Leader(next);
                    if(i<0||!VcsRules.Eligible(next,i)||next==VcsLink.Local)continue;
                    VcsLink.Take(next,i);
                    Vcs.Roster=false;
                }
                else
                {
                    if(!VcsVehicle.Eligible(unit)||unit==VcsVehicle.Local)continue;
                    VcsVehicle.Take(unit);Vcs.Roster=false;
                }
                focus=index;return;
            }
            Vcs.Notify("No other available element");
        }
        internal static bool GroupInput(Squad selected,bool map)
        {
            if(Open||!map&&!Vcs.Roster||!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ)return false;
            if(!map&&(VcsPad.Left||VcsPad.Right)&&(group.Count>0||Linked))
            {Switch(p,VcsPad.Left?-1:1,false);return true;}
            return false;
        }

        static string CrewState(Unit unit)
        {
            if(!(unit is GroundVehicle v))return "CREW";
            if(WingNumber(v)>0)return WingLabel(v);
            if(VcsVehicle.Driving(v))return "DRIVER";
            if(v.GetHoldOrderedByPlayer())return "HOLD";
            if(v.rb&&v.rb.linearVelocity.sqrMagnitude>1)return "MOVE";
            return "AI";
        }
        internal static void GroupCard(float width,float height,bool map)
        {
            if(group.Count==0||Open||!GameManager.GetLocalPlayer<Player>(out var p)||!p||!p.HQ)return;
            if(!map&&!VcsPad.Last||!map&&width<1350)return;
            if(!VcsInterface.Section&&!PlatoonPending)
            {
                // All controls live in Q. The map only needs one way back to them.
                if(!map||VcsInterface.Quiet)return;
                Fill(new Rect(25,139,227,23),Glass);
                Caption(new Rect(35,139,207,23),VcsInterface.KeyText+"  Platoon    "+group.Count+
                    (Linked?"   /   "+ShapeName:""),Heading,12,true);
                return;
            }
            float x=map?25:width-277,y=map?139:height*.5f-112;
            Rect R(float a,float b,float c,float d)=>new Rect(x+a,y+b,c,d);
            Fill(R(0,0,252,31+group.Count*23),Glass);
            Caption(R(9,1,152,24),PlatoonPending?"Sending…":Linked?ShapeName+"   "+Spacing+" m":"Platoon",Sea,13,true);
            Caption(R(161,1,81,24),map?VcsInterface.KeyText+"   Platoon":"D-pad   ‹  ›",Faint,12,true,TextAnchor.MiddleRight);
            float top=26;
            for(int j=0;j<group.Count;j++,top+=23)
            {
                Unit u=ResolveAt(j,p);
                Squad squad=u?u.GetComponent<Squad>():null;
                bool here=u&&(u==VcsVehicle.Local||squad&&squad==VcsLink.Local);
                if(here)Fill(R(0,top,2,21),Sea);
                Caption(R(10,top,47,21),labels[j],here?Sea:Faint,11,true);
                string name=squad?squad.Spec.Name.Replace("Infantry ",""):u?u.definition.unitName:"Unavailable";
                Caption(R(59,top,128,21),name,Heading,name.Length>18?10:12,true);
                string state=!u?"LOST":here?"YOU":!squad?CrewState(u):squad.Mode==SquadMode.Carried?"RIDING":
                    squad.Combat.UnderFire?"FIRE":squad.AliveCount+"/"+squad.Members.Length;
                Caption(R(186,top,54,21),state,!u||state=="FIRE"?Mark:Sea,11,true,TextAnchor.MiddleRight);
            }
        }
    }
}
