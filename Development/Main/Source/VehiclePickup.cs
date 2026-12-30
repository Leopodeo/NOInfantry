using System.Collections.Generic;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        static bool PickupPage=>systemsTab==2&&DetailTitle=="PICKUP";
        static bool PickupEligible(Station l,Squad s)
        {
            if(!s||!s.Initialized||!s.Vehicle||s.Vehicle.disabled||s.Mode!=SquadMode.Ground||
                !l.Player||!l.Player.HQ||s.Vehicle.NetworkHQ!=l.Player.HQ||
                !SquadOwnership.CanCommand(s,l.Player)||s.GroundPickupCarrier||VcsLink.Assignment(s)!=0||
                s.AliveCount<1||s.AliveCount>GroundTransport.Capacity(l.Ground.definition)||Motorbikes.Is(s.Spec)||
                FieldOperators.Count(s)!=0)return false;
            if(l.Ground.IsServer&&l.Peer!=null&&!SquadNet.VisibleTo(l.Peer,s.Vehicle))return false;
            const float distance=GroundTransport.BoardingRange;
            return (s.transform.position-l.Ground.transform.position).sqrMagnitude<=distance*distance;
        }
        static string PickupOrder(Station l,uint squad,out bool accepted)
        {
            accepted=false;
            var v=l.Ground;
            if(GroundTransport.Capacity(v.definition)==0||Transferring(v)||GroundTransport.Passenger(v))
                return "Troop bay unavailable";
            if(!StoppedAt(v))return "Stop the vehicle first";
            if(squad==0||!new PersistentID{Id=squad}.TryGetUnit(out var unit)||!unit||
                !unit.TryGetComponent<Squad>(out var team)||!PickupEligible(l,team))
                return "Squad unavailable or outside pickup range";
            string result=GroundTransport.ApplyOrder(l.Player,MapOrderReceipt.EmbarkTransport,
                new HashSet<uint>{squad},v.persistentID.Id,out int count);
            accepted=count==1;
            if(accepted)
            {
                var hatch=GroundTransportHatch.Attach(v);
                if(hatch)gates[v]=new RearGate{Hatch=hatch,Manifest=squad,Next=Time.time};
            }
            return accepted?"Pickup ordered   /   keep rear clear":result;
        }
        sealed partial class CabSystems
        {
            internal readonly List<Squad> PickupList=new(12);
            internal uint PickupId;
            internal float ConfirmUntil;
            internal bool ArmedPickup=>PickupId!=0&&Time.unscaledTime<ConfirmUntil;
            internal void SamplePickup(Station l)
            {
                if(Time.unscaledTime<ScanAt)return;
                ScanAt=Time.unscaledTime+.32f;
                PickupList.Clear();
                if(!Section&&!GateBusy)
                {
                    foreach(var s in Squad.Live)if(PickupEligible(l,s))PickupList.Add(s);
                    // Use stable IDs so units walking past each other do not
                    // change the selected nose number between clicks.
                    PickupList.Sort((a,b)=>Manifest(a).CompareTo(Manifest(b)));
                }
                for(int i=0;i<PickupList.Count;i++)
                    if(Manifest(PickupList[i])==PickupId){rosterPage=i;return;}
                ConfirmUntil=0;rosterPage=0;
                PickupId=PickupList.Count>0?Manifest(PickupList[0]):0;
            }
        }
        static bool PickupKey(int i)
        {
            if(i==11)return true;
            if(i==6)return systems.PickupList.Count>1;
            return mine.Helm&&mine.Waiting==0&&!GateBusy&&!systems.Section&&systems.PickupId!=0&&StoppedAt(mine.Ground);
        }
        static void PickupSwitch(int i)
        {
            var s=systems;
            if(i==11)
            {
                missionIndex=0;
                ChooseSystemsTab(2);CabCue();return;
            }
            if(i==6)
            {
                if(s.PickupList.Count==0)return;
                rosterPage=(rosterPage+1)%s.PickupList.Count;
                s.PickupId=Manifest(s.PickupList[rosterPage]);s.ConfirmUntil=0;
                nextPaint=0;CabCue();return;
            }
            if(!s.ArmedPickup)
            {
                s.ConfirmUntil=Time.unscaledTime+4f;nextPaint=0;
                CrewFeedback(true,"Press CONFIRM to call squad #"+s.PickupId);
                return;
            }
            s.ConfirmUntil=0;
            CrewAction(BoardTeam);
        }
        static string PickupHint()
        {
            if(!mine.Helm)return "DRIVER AUTHORITY REQUIRED";
            if(GateBusy)return "PICKUP    /    TRANSFER IN PROGRESS";
            if(systems.Section)return "SQUAD ABOARD    /    SEE MANIFEST";
            if(!StoppedAt(mine.Ground))return "STOP BEFORE CALLING A SQUAD";
            if(systems.PickupId==0)return "NO ELIGIBLE SQUADS WITHIN "+Distance(GroundTransport.BoardingRange);
            return systems.ArmedPickup?"CONFIRM    /    CALL SQUAD TO RAMP":"BOARD    /    REQUEST SELECTED SQUAD";
        }
        static void PickupDisplay()
        {
            var s=systems;var v=mine.Ground;
            TypeAt(139,63,321,"PICKUP    /    "+Distance(GroundTransport.BoardingRange),phosphor,17,TextAnchor.MiddleLeft,true);
            Tile(137,82,323,1,plotLine);
            var team=rosterPage>=0&&rosterPage<s.PickupList.Count?s.PickupList[rosterPage]:null;
            if(!team)
            {
                CenterAt(300,192,314,GateBusy?"TRANSFERRING":s.Section?"OCCUPIED":"NO SQUADS",plotText,23);
                CenterAt(300,226,314,s.Section?"SELECT MANIFEST":"CHECK RANGE AND CAPACITY",deckGrey,14);
            }
            else
            {
                int first=rosterPage/6*6;
                for(int j=first;j<Mathf.Min(s.PickupList.Count,first+6);j++)
                {
                    var q=s.PickupList[j];
                    if(!q||!q.Vehicle)continue;
                    float y=90+43*(j-first);
                    bool chosen=rosterPage==j;
                    if(chosen)
                    {
                        Tile(137,y,323,40,deckTile);
                        Tile(137,y,3,40,s.ArmedPickup?deckOrange:phosphor);
                    }
                    TypeAt(148,y+20,232,"#"+Manifest(q)+"    "+Fit(q.Spec.Name.ToUpperInvariant(),17),
                        chosen?phosphor:plotText,14,TextAnchor.MiddleLeft,true);
                    TypeAt(381,y+20,72,Distance(Vector3.Distance(q.transform.position,v.transform.position)),
                        chosen?phosphor:deckGrey,14,TextAnchor.MiddleRight,true);
                }
                CenterAt(300,370,316,(rosterPage+1)+"   /   "+s.PickupList.Count+"     ELIGIBLE",deckGrey,15);
            }
            DataRow(0,"TROOP BAY",s.Riders+"   /   "+s.Seats,plotText,18);
            DataRow(1,"REAR ACCESS",s.RampText,phosphor,17);
            DataRow(2,"CALL SIGN",team?"#"+s.PickupId:"--",phosphor,18);
            DataRow(3,"STRENGTH",team?team.AliveCount+"   TROOPS":"--",plotText,16);
            DataRow(4,"BEARING",team?Bearing(Heading(team.transform.position-v.transform.position)):"--",plotText,18);
            string state=GateBusy?"IN PROGRESS":s.ArmedPickup?"CONFIRM   "+Mathf.CeilToInt(s.ConfirmUntil-Time.unscaledTime)+" S":
                PickupKey(8)?"READY":"STANDBY";
            DataRow(5,"REQUEST",state,s.ArmedPickup||GateBusy?deckOrange:phosphor,16);
        }
    }
}
