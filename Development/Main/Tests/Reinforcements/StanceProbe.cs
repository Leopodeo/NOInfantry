using System;
using System.Collections.Generic;
using System.Linq;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;
using Item=NOInfantry.Squads.VcsDeployment.Item;

public sealed partial class VcsPeerTest
{
    // Use ordinary multiplayer orders. The only test-only invocation of the AI
    // scheduler is made after handback to check both drone types are inhibited.
    Squad quad,wing,publicTeam;
    bool stanceMode,rosterReady,droneGuard,observedHold,holdLost;
    int mask=-1,operatorStep=-1;
    uint quadToken,challenge;
    bool releaseRefused,repeatRefused;
    float sinceBoth;
    bool failedLaunch;
    static Squad Lookup(uint key)=>key!=0&&new PersistentID{Id=key}.TryGetUnit(out var unit)&&unit?unit.GetComponent<Squad>():null;
    void StanceAction()
    {
        if(seen==12)
        {
            stanceMode=true;
            if(host)return;
            var cart=Read<List<Item>>("cart");
            cart.Clear();
            Set("site",friendly);Set("compact",false);Set("join",false);
            foreach(string key in new[]{"FPV_TEAM","LANCET_TEAM"})
            {
                int row=Array.FindIndex(Catalog.Specs,s=>s.Key==key);
                Check(row>=0&&row<255,"Missing "+key);
                cart.Add(new Item{Team=(byte)row});
            }
            cost=cart.Sum(e=>e.Cost(local.PlayerRank));
            Call("Send");Check(Read<uint>("pending")!=0,"No drone teams requested");
            return;
        }
        Check(stanceMode&&rosterReady,"Hold fire fixture is not ready");
        if(host)
        {
            if(seen==19)VcsLink.Take(publicTeam,0);
            else if(seen==20)VcsLink.Release();
            else throw new Exception("Unexpected host step");
            return;
        }
        switch(seen)
        {
            case 13:
            case 21:
                VcsLink.Take(quad,0);break;
            case 14:
            case 23:
                MapOrderReceipt.Send(MapOrderReceipt.Ground(MapOrderReceipt.NextId(),seen==14?(byte)15:(byte)16,
                    new[]{quad.Vehicle.persistentID.Id}));break;
            case 15:
            case 22:
                Check(VcsDeployment.PlatoonCommand(local,0,seen==15?VcsDeployment.PlatoonHoldFire:
                    VcsDeployment.PlatoonWeaponsFree),"Group fire order failed: "+Vcs.Notice);break;
            case 16:
                VcsLink.Take(quad,1);break;
            case 17:
                VcsLink.Take(wing,0);break;
            case 19:
            case 20:
                // The host currently holds this public squad on foot. Test
                // both a contrary and an identical fire order via the normal map.
                challenge=MapOrderReceipt.NextId();
                MapOrderReceipt.Send(MapOrderReceipt.Ground(challenge,seen==19?(byte)16:(byte)15,
                    new[]{publicTeam.Vehicle.persistentID.Id}));
                break;
            case 18:
            case 24:
                VcsLink.Release();break;
        }
    }
    void ObserveStance()
    {
        if(!approved||firstId==0||secondId==0)return;
        if(!rosterReady)
        {
            quad=Lookup(firstId);wing=Lookup(secondId);
            publicTeam=Squad.Live.FirstOrDefault(s=>s&&s.Initialized&&s.Vehicle&&s.Mode==SquadMode.Ground&&
                s.Spec.Key=="RIFLE_SQUAD"&&s.CommandOwner==0&&SquadOwnership.CanCommand(s,local));
            if(!quad||!wing||!quad.Initialized||!wing.Initialized||!publicTeam)return;
            Check(quad.Spec.Key=="FPV_TEAM"&&wing.Spec.Key=="LANCET_TEAM","Unexpected drone teams");
            if(!host)
            {
                if(VcsDeployment.TeamCount!=2)return;
                VcsDeployment.Toggle(publicTeam,local);
                Check(VcsDeployment.TeamCount==3,"The unowned squad could not join the command roster");
            }
            rosterReady=true;
        }
        mask=(quad.HoldFire?1:0)+(wing.HoldFire?2:0)+(publicTeam.HoldFire?4:0);
        if(mask==7)observedHold=true;
        // The authorized group release leaves the earlier personal order on
        // the quad. Distinguish it from a dropped hold on a single other team.
        if(observedHold&&(mask!=7&&mask!=1&&mask!=0||!host&&seen<22&&mask!=7))holdLost=true;
        if(mask==7&&host&&quad.Fpv!=null&&wing.Fpv!=null)
        {
            if(VcsLink.Assignment(quad)==0&&VcsLink.Assignment(wing)==0)
            {
                if(sinceBoth==0)sinceBoth=Time.unscaledTime;
                if(!droneGuard&&Time.unscaledTime>sinceBoth+.9f)
                {
                    var consider=AccessTools.Method(typeof(FpvSquad),"Consider");
                    int before=quad.Fpv.Left,prior=wing.Fpv.Left;
                    consider.Invoke(quad.Fpv,null);consider.Invoke(wing.Fpv,null);
                    failedLaunch=quad.Fpv.Left!=before||wing.Fpv.Left!=prior||quad.Fpv.InFlight||wing.Fpv.InFlight;
                    droneGuard=before==4&&prior==2&&!failedLaunch;
                }
            }
        }
        var a=VcsLink.Assignment(quad);var b=VcsLink.Assignment(wing);
        if(a!=0&&quadToken==0)quadToken=a;
        if(a!=0&&b!=0)authorized=false;
        if(host&&a!=0&&!VcsLink.Controls(buyer,quad)||host&&b!=0&&!VcsLink.Controls(buyer,wing))authorized=false;
        operatorStep=a!=0&&VcsFollow.Active(quad)?
            (VcsLink.ControlledMember(quad)==1&&a!=quadToken?2:VcsLink.ControlledMember(quad)==0?1:-1):
            b!=0&&VcsFollow.Active(wing)?3:VcsLink.Local==publicTeam&&VcsFollow.Active(publicTeam)?5:
            a==0&&b==0&&VcsLink.Local==null&&!VcsLink.Pending?4:-1;
        detail="Leases "+a+" / "+b+"  flags "+mask+"  crew "+operatorStep+
            "  control "+(VcsLink.Local?VcsLink.Local.Spec.Key:"AI")+"  drone guard "+droneGuard;
    }
}
