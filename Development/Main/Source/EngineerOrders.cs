using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Both the kit ray and the Q list submit the stock repair request. No
    // speculative progress, resource deductions or repair ticks on clients.
    internal static class VcsRepairs
    {
        static int frame=-2;
        static float nextCheck;
        static Squad observer;
        internal static Unit Target {get;private set;}
        internal static string Problem {get;private set;}
        internal static void Clear()
        {
            frame=-2;observer=null;Target=null;Problem=null;nextCheck=0;
        }
        internal static bool Project(Squad s,out EngineeringWork.Project job)
        {
            job=default;
            return s&&s.TryGetComponent<EngineeringWork>(out var work)&&work.TryProgress(out job);
        }
        internal static Unit Friendly(Squad s,Collider surface)
        {
            var u=surface?WalkSurface.Owner(surface):null;
            return s&&s.Vehicle&&u!=s.Vehicle&&EngineeringWork.RepairIcon(u,s.Vehicle.NetworkHQ)?u:null;
        }
        internal static bool Preview(Squad s,Collider surface)
        {
            var target=Friendly(s,surface);
            if(!target){Clear();return false;}
            // Part inspection and ground support checks need not run at the
            // camera rate. Both click and host always validate from scratch.
            if(observer!=s||Target!=target||frame<Time.frameCount-1||Time.unscaledTime>=nextCheck)
            {
                Problem=EngineeringWork.RepairEligible(s,target,out var why)?null:why;
                nextCheck=Time.unscaledTime+.15f;
            }
            frame=Time.frameCount;observer=s;Target=target;
            return true;
        }
        internal static bool Recent(Squad s)=>observer==s&&frame>=Time.frameCount-1;
        internal static string Description(Squad s,Unit target)
        {
            if(!s||!target)return "Field repair";
            var site=target is Building b?b.RepairPosition.ToLocalPosition():target.transform.position;
            var delta=site-(VcsLink.Local==s?VcsLink.Feet:s.transform.position);
            int bearing=Mathf.RoundToInt(Mathf.Atan2(delta.x,delta.z)*Mathf.Rad2Deg+360)%360;
            return VcsDatalink.Identifier(target)+"   /   "+bearing.ToString("000")+"°   "+Mathf.RoundToInt(delta.magnitude)+" m";
        }
        internal static void Start(Squad s,Unit target)
        {
            if(!s||s!=VcsLink.Local||!target){Vcs.Notify("Repair target unavailable");return;}
            if(!EngineeringWork.RepairEligible(s,target,out var reason)){Vcs.Notify(reason);return;}
            EngineeringWork.RequestRepair(s,target);
        }
    }

    internal static partial class VcsCommand
    {
        static readonly List<(Unit target,float distance)> repairSites=new();
        static void EngineerPage()
        {
            var s=team;
            if(VcsRepairs.Project(s,out var job))
            {
                advice=job.Label;
                if(job.Recipe==EngineeringWork.RepairIndex)
                {
                    Key(job.Building?job.Percent+"%":"18 m",VcsRepairs.Description(s,job.Target),
                        job.Building?"Remain near the unit while repairs are in progress.":"Bring your engineers within 18 m of the target.");
                    Add("Cancel repair",VcsKit.Slot==5?"X":"","End this repair order.",()=>EngineeringWork.CancelRepair(s));
                }
                else Key(job.Building?job.Percent+"%":"To site",job.Name,"Complete construction before starting a repair.");
                return;
            }
            advice="Repair a stationary friendly unit within 500 m. Bring the crew within 18 m to work.";
            var m=s.Members[member];
            if(VcsKit.Slot!=5&&VcsKit.Available(m,5))
                Add("Equip engineer kit",VcsKit.KeyLabel(m,5),"Aim at a friendly unit to repair it. Aim at terrain to build.",()=>VcsKit.Equip(5));
            else Key("Wheel","Change building project","Aim at terrain and click to order construction.");
            // This runs only while this submenu is open, at the Q refresh
            // cadence. Keep the pointed unit first, then the nearest jobs.
            Unit aimed=null;
            if(!DynamicMap.mapMaximized&&VcsTools.SightSurface(500,out _,out _,out var surface))
                aimed=VcsRepairs.Friendly(s,surface);
            if(aimed)
            {
                if(EngineeringWork.RepairEligible(s,aimed,out var why))
                    Add("Repair "+VcsDatalink.Identifier(aimed),"Sight",VcsRepairs.Description(s,aimed),()=>VcsRepairs.Start(s,aimed));
                else Key("Sight",VcsDatalink.Identifier(aimed),why);
            }
            repairSites.Clear();
            var hq=s.Vehicle.NetworkHQ;
            var origin=s.transform.position;
            if(hq)foreach(var id in hq.factionUnits)
            {
                if(!id.TryGetUnit(out var unit)||!unit||unit==aimed||unit==s.Vehicle)continue;
                var pos=unit is Building b?b.RepairPosition.ToLocalPosition():unit.transform.position;
                float d=(pos-origin).sqrMagnitude;
                if(d>500*500||repairSites.Count==6&&d>=repairSites[5].distance||!EngineeringWork.RepairEligible(s,unit,out _))continue;
                int i=0;
                while(i<repairSites.Count&&repairSites[i].distance<=d)i++;
                repairSites.Insert(i,(unit,d));
                if(repairSites.Count>6)repairSites.RemoveAt(6);
            }
            foreach(var entry in repairSites)
            {
                var u=entry.target;
                Add("Repair "+VcsDatalink.Identifier(u)+" #"+u.persistentID.Id,Mathf.RoundToInt(Mathf.Sqrt(entry.distance))+" m",
                    "Send the team to this unit. Join them within 18 m.",()=>VcsRepairs.Start(s,u));
            }
            if(repairSites.Count==0&&!aimed)Key("500 m","No nearby repair jobs","Stop damaged vehicles or land friendly aircraft first.");
            repairSites.Clear();
        }
    }
}
