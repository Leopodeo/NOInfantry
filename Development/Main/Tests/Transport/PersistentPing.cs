// Private two-player check. Compile only with Build.ps1 -PersistentPing.
using System;
using System.Collections;
using HarmonyLib;
using NOInfantry.Squads;
using UnityEngine;

public sealed partial class VcsPeerTest
{
    // Both positions are distinct from the passenger and aircraft landing zones.
    static readonly GlobalPosition PingA=new GlobalPosition(28012f,139f,-19346f);
    static readonly GlobalPosition PingB=new GlobalPosition(28061f,139f,-19270f);
    static int WhichPing(GlobalPosition p)
    {
        if(Mathf.Abs(p.x-PingA.x)<1&&Mathf.Abs(p.z-PingA.z)<1)return 1;
        if(Mathf.Abs(p.x-PingB.x)<1&&Mathf.Abs(p.z-PingB.z)<1)return 2;
        return 0; // the server snaps height to terrain
    }

    // Only count an actual on-screen pin in a map repaint. The position
    // overload can be called for a marker whose projection fails.
    static void HookPingPins(Harmony h)
    {
        h.Patch(AccessTools.Method(typeof(VcsOrders),nameof(VcsOrders.Send)),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(ObserveOwnerClear)));
        h.Patch(AccessTools.Method(typeof(VcsTransport),"Marker",new[]{typeof(GlobalPosition),typeof(string),typeof(Color)}),
            prefix:new HarmonyMethod(typeof(VcsPeerTest),nameof(BeginPin)),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(EndPin)));
        h.Patch(AccessTools.Method(typeof(VcsTransport),"Marker",new[]{typeof(Vector2),typeof(string),typeof(Color),typeof(Vector2?)}),
            postfix:new HarmonyMethod(typeof(VcsPeerTest),nameof(PaintedPin)));
    }
    static int drawing;
    static void BeginPin(GlobalPosition __0)=>drawing=WhichPing(__0);
    static void EndPin()=>drawing=0;
    static void PaintedPin()
    {
        if(!probe||drawing==0||!DynamicMap.mapMaximized||Event.current?.type!=EventType.Repaint)return;
        float now=Time.unscaledTime;
        if(drawing==1)
        {
            if(probe.firstPaint<0)probe.firstPaint=now;
            probe.lastPaint=now;
        }
        else
        {
            if(probe.movePaint<0)probe.movePaint=now;
            probe.lastMove=now;
        }
    }

    bool pingMap,pingVisible,pingHeld,pingMoved,pingGone,pingComplete;
    int pingCount,position;
    string sender;
    float openedAt=-1,firstPaint=-1,lastPaint=-1,movePaint=-1,lastMove=-1,emptySince=-1;
    string PingDetail=>$"point {position}, count {pingCount}, drawn {lastPaint-firstPaint:F1}s / {lastMove-movePaint:F1}s";

    bool clearing,clearSent;
    uint pingRequest,senderNet;
    static void ObserveOwnerClear(byte[] __0)
    {
        if(!probe||!probe.clearing)return;
        if(__0?.Length!=38||__0[4]!=VcsJourney.Destination||__0[37]!=6||
           BitConverter.ToUInt32(__0,9)!=probe.team.Vehicle.persistentID.Id||
           BitConverter.ToUInt32(__0,17)!=probe.helo.persistentID.Id||
           BitConverter.ToUInt32(__0,21)!=probe.helo.NetId)return;
        probe.pingRequest=BitConverter.ToUInt32(__0,0);
        probe.clearSent=probe.pingRequest!=0;
    }
    int pingAccepted;
    float deniedAt=-1;
    void PingReceipt(MapOrderReceipt.Result receipt)
    {
        if(pingRequest==0||receipt.Id!=pingRequest)return;
        pingRequest=0;
        if(receipt.Requested==1&&receipt.Accepted==(host?1:0))
        {
            if(host)pingAccepted++;
            else deniedAt=Time.unscaledTime;
            return;
        }
        errors++;
        reason="Unexpected ping receipt for step "+action+" / "+receipt.Text;
        Logger.LogError(reason);
    }
    void PingAction(int n)
    {
        // The pilot tries the same clear request before the passenger moves the pin.
        bool pilotAttempt=n==204;
        if(!held||!pingMap||pingRequest!=0||host==pilotAttempt||captain!=pilotAttempt||
           VcsLink.Controls(player,team)==pilotAttempt||!pilotAttempt&&!VcsJourney.OtherPilot)
            throw new InvalidOperationException("Unexpected crew roles or pending ping");
        if(n==201?position!=0:n==203?!pingMoved:!pingHeld||position!=1)
            throw new InvalidOperationException("Unexpected ping phase. "+PingDetail);
        if(n==203)
        {
            clearing=true;
            try{VcsTransport.RemoveMyPing();}finally{clearing=false;}
            if(!clearSent)throw new InvalidOperationException("Owner action did not send the matching 38-byte clear");
            return;
        }
        byte[] b=VcsJourney.Packet(team,helo,n==201||pilotAttempt?PingA:PingB);
        Array.Resize(ref b,38);
        b[37]=pilotAttempt?(byte)6:VcsJourney.PilotPing;
        pingRequest=BitConverter.ToUInt32(b,0);
        VcsOrders.Send(b,pilotAttempt?"Clear pilot ping":"Pilot ping");
    }

    void WatchPings()
    {
        // The runner disconnects the pilot before stopping the host. End only
        // after both peers' assertions and this peer's final live-state check.
        if(pingComplete)return;
        float now=Time.unscaledTime;
        if(!pingMap)
        {
            if(!held||!teamZone||!flightZone||!DynamicMap.i)return;
            if(openedAt<0)
            {
                if(!DynamicMap.mapMaximized)DynamicMap.i.Maximize();
                openedAt=now;
            }
            if(!DynamicMap.mapMaximized||now<openedAt+.6f)return;
            DynamicMap.i.SetZoomLevel(16f);
            DynamicMap.i.SetMapTarget(PingA);
            pingMap=true;
        }
        if(!held||!teamZone||!flightZone||!DynamicMap.mapMaximized)
            throw new InvalidOperationException("Lost crew, landing zone or map during the ping test");
        var marks=Field<IList>("pings");
        pingCount=marks.Count;
        if(pingCount==0)
        {
            if(position==0)return;
            if(!pingMoved||(host&&!clearSent))throw new InvalidOperationException("Ping vanished before clear. "+PingDetail);
            if(emptySince<0)emptySince=now;
            if(lastMove>emptySince||lastPaint>emptySince)throw new InvalidOperationException("Cleared marker was redrawn");
            pingGone=now-emptySince>1.5f;
            if(action==205)
            {
                if(!pingGone||!pingHeld||pingRequest!=0||errors!=0||(host?pingAccepted!=3:deniedAt<0))
                    throw new InvalidOperationException("Incomplete final ping state. "+PingDetail);
                pingComplete=true;
            }
            return;
        }
        if(pingCount!=1||emptySince>=0)throw new InvalidOperationException("Duplicate or revived ping. "+PingDetail);
        object ping=marks[0];
        string label=Data<string>(ping,"Name");
        uint owner=Data<uint>(ping,"Owner");
        if(owner==0||(owner==player.NetId)!=host||Data<bool>(ping,"Mine")!=host||
           VcsTransport.HasMyPing!=host||senderNet!=0&&owner!=senderNet||
           Data<uint>(ping,"Unit")!=helo.persistentID.Id||Data<uint>(ping,"Net")!=helo.NetId||
           Data<uint>(ping,"Team")!=team.Vehicle.persistentID.Id||string.IsNullOrWhiteSpace(label)||
           sender!=null&&label!=sender)throw new InvalidOperationException("Ping crew or sender mismatch");
        sender=label;senderNet=owner;
        int mark=WhichPing(Data<GlobalPosition>(ping,"Point"));
        if(mark==0||mark<position||mark==2&&(!pingHeld||host&&action<202))
            throw new InvalidOperationException("Unexpected ping location or replacement. "+PingDetail);
        position=mark;
        if(mark==1)
        {
            pingVisible=firstPaint>=0;
            pingHeld=pingVisible&&lastPaint-firstPaint>=13.5f;
        }
        else
        {
            if(movePaint>=0&&lastPaint>=movePaint)throw new InvalidOperationException("Old pin remained after replacement");
            pingMoved=movePaint>=0&&lastMove-movePaint>=1.5f;
        }
    }
}
