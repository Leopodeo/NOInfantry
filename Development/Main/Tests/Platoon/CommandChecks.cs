// The production platoon command handlers run against the same external
// dependencies as OrderChecks. Test both a local buyer and a remote peer.
public static partial class OrderChecks
{
    static void AssertNativeWings()
    {
        foreach(var p in new[]{local,second})
        {
            D.ResetTest();VcsVehicle.mine=null;VcsTransport.HandedOff=null;
            GameManager.Local=p;SquadNet.Receiver=p==second?peer:null;
            var rows=Enumerable.Range(0,D.Limit+3).Select(_=>Team(p)).ToArray();
            VcsLink.Take(rows[0],0);
            D.BoardTest(p,SquadNet.Receiver,rows);
            D.TickTest(.5f);
            Check(D.AboardRows==rows.Length&&D.WingCount==0&&!VcsTransport.HandedOff,
                "The cabin manifest was lost or assigned before release");
            rows[^1].GroundOrderRevision++; // A fresh player order must win over the old manifest.
            foreach(var s in rows){s.Mode=SquadMode.Ground;s.CarrierId=0;}
            D.TickTest(.5f);
            Check(D.TeamCount==D.Limit&&D.WingCount==rows.Length-2&&VcsTransport.HandedOff==rows[^2],
                "Post-release wings were limited to the purchase roster");
            Check(!rows[^1].Player&&D.WingNumber(rows[^1].Vehicle)==0,"Took a separately ordered squad");
            Check(D.PlatoonCommand(p,0,D.PlatoonHoldFire)&&VcsOrders.Last.Accepted==rows.Length-1&&
                rows.Take(rows.Length-1).All(s=>s.HoldFire)&&!rows[^1].HoldFire,
                "Extended fire order did not reach exactly the released formation");
            var duplicate=(byte[])VcsOrders.Packet.Clone();
            Array.Copy(duplicate,7,duplicate,15,8);
            Check(VcsOrders.Apply(p,SquadNet.Receiver,duplicate).Accepted==0,"Accepted a duplicate extended order row");
            var outsiders=Enumerable.Range(0,D.Limit+1).Select(_=>Team(p).Vehicle).ToArray();
            Select(outsiders);
            Check(D.SendFormation(p,0,default,false)&&VcsOrders.Last.Accepted==0&&
                outsiders.All(v=>v.Team.GroundOrderRevision==0),"Wing membership expanded the regular order limit");
            VcsLink.Release();D.ResetTest();
        }
        GameManager.Local=local;SquadNet.Receiver=null;
    }

    static void AssertDeploymentJoin()
    {
        void Advance(float dt=.4f){Time.time+=dt;VcsDeployment.Tick();}
        var lead=Make(local);var squad=Team(local);
        local.Aircraft=new Aircraft{Landed=true};
        VcsDeployment.DeliveryTest(lead);
        Advance(.15f);
        Check(VcsDeployment.Joining&&!VcsVehicle.Pending,"Joined before the spawn delay");
        // Host accepts while parked. Suspension rebounds on the next step.
        local.Aircraft.Landed=false;Advance();
        Check(VcsDeployment.Joining&&!VcsVehicle.Pending,"Lost an automatic join during a brief landing bounce");
        local.Aircraft.Landed=true;local.Aircraft.linearVelocity=Vector3.forward*3;Advance();
        Check(VcsDeployment.Joining&&!VcsVehicle.Pending,"Joined while taxiing");
        local.Aircraft.linearVelocity=Vector3.zero;Advance();
        Check(!VcsDeployment.Joining&&VcsVehicle.Pending&&VcsVehicle.Selection==lead,"Lead seat not requested after parking");
        VcsVehicle.Pending=false;VcsVehicle.Selection=null;Advance();
        Check(!VcsVehicle.Pending,"Sent an automatic request twice");

        local.Aircraft.Landed=false;
        VcsDeployment.DeliveryTest(lead);Advance(13);
        Check(!VcsDeployment.Joining&&!VcsVehicle.Pending&&Vcs.Notice.Contains("Select it to join"),"Automatic join outlived its deadline");
        VcsDeployment.DeliveryTest(lead);Advance();
        VcsLink.Take(squad,0);Advance();
        Check(!VcsDeployment.Joining&&VcsLink.Local==squad&&!VcsVehicle.Pending,"Changed assignment did not cancel a delayed request");
        VcsLink.Release();

        local.Aircraft=null;
        VcsDeployment.DeliveryTest(lead);Advance();
        Check(VcsVehicle.Pending&&VcsVehicle.Selection==lead&&!VcsDeployment.Joining,"Spectator could not join a vehicle");
        VcsVehicle.Pending=false;VcsVehicle.Selection=null;
        GameManager.IsHeadless=true;
        VcsDeployment.DeliveryTest(squad.Vehicle,2);
        local.AircraftSpawnPending=true;Advance();
        Check(VcsDeployment.Joining&&VcsLink.Local==null,"Joined infantry while aircraft spawn pending");
        local.AircraftSpawnPending=false;Advance();
        Check(!VcsDeployment.Joining&&VcsLink.Local==squad&&VcsLink.Index==2,"Headless spectator lost requested infantry position");
        VcsLink.Release();
        GameManager.IsHeadless=false;
        VcsDeployment.DeliveryTest(lead,join:false);Advance();
        Check(!VcsDeployment.Joining&&!VcsVehicle.Pending,"AI-only deployment entered the lead");
        VcsDeployment.ResetTest();
    }

    static void AssertTerrainOrders()
    {
        VcsDeployment.ResetTest();
        var lead=Make(local);var wing=Make(local);
        VcsVehicle.owners[lead]=VcsVehicle.owners[wing]=local;
        Select(lead,wing);
        // A projected destination is still the accepted station. Do not retry
        // it continuously while the leader is stationary.
        wing.Projection=new Vector3(11,-.15f,0);
        VcsDeployment.StartTest(local,null,123,lead,wing);
        VcsDeployment.TickTest(.5f);
        wing.transform.position=wing.GetDestination().ToLocalPosition();
        for(int i=0;i<10;i++)VcsDeployment.TickTest(1);
        Check(wing.UnitCommand.Issued==1&&VcsDeployment.WingLabel(wing)=="SET","Reissued projected station");
        lead.transform.position+=Vector3.forward*18;
        VcsDeployment.TickTest(1);
        Check(wing.UnitCommand.Issued==2&&VcsDeployment.WingLabel(wing)=="MOVE","Lead motion did not update projected station");
        VcsDeployment.ResetTest();

        // All four cardinal neighbours are obstructed. A diagonal neighbour
        // is the only supported approach.
        var vehicle=Make(local);
        Select(vehicle);vehicle.DiagonalOnly=true;
        VcsDeployment.SendFormation(local,2,default,false);
        Check(VcsOrders.Last.Accepted==1&&vehicle.UnitCommand.Issued==1,"Missed a clear diagonal approach");
        var at=vehicle.GetDestination().ToLocalPosition();
        Check(Mathf.Abs(at.x)>1&&Mathf.Abs(at.z)>1&&at.sqrMagnitude<=50.1f,"Unduly displaced a formation slot");
    }

    static void AssertMenus(Player p,INetworkPlayer connection)
    {
        VcsDeployment.ResetTest();VcsVehicle.mine=null;VcsVehicle.Pending=false;VcsVehicle.active.Clear();
        GameManager.Local=p;SquadNet.Receiver=connection;
        var grp=new[]{Make(p),Make(p),Make(p),Make(p)};
        var lead=grp[0];var a=grp[1];var b=grp[2];var c=grp[3];
        string prefix=connection==null?"host":"peer";
        void Pass(bool ok,string msg)=>Check(ok,prefix+" "+msg);
        uint ID(GroundVehicle v)=>v==null?0:v.persistentID.Id;
        bool Send(GroundVehicle v,byte op,GlobalPosition mark=default)=>VcsDeployment.PlatoonCommand(p,ID(v),op,mark);
        bool Ready(GroundVehicle v,byte op)=>VcsDeployment.PlatoonBlock(p,ID(v),op)==null;
        foreach(var v in grp)VcsVehicle.owners[v]=p;
        Select(grp);
        b.Path=null;
        if(connection!=null)c.Visible=false;
        VcsDeployment.StartTest(p,connection,200,grp);
        Pass(VcsDeployment.Linked&&VcsDeployment.WingCount==3&&VcsDeployment.PlatoonLead==lead,"no automatic follow on purchase");
        VcsDeployment.TickTest(.4f);
        Pass(a.UnitCommand.Issued>0&&b.UnitCommand.Issued==0&&VcsDeployment.WingCount==3,"deferred initialization lost wing");
        if(connection!=null)Pass(c.UnitCommand.Issued==0&&VcsDeployment.WingLabel(c)=="JOIN","command before visibility");
        b.Path=new PathfindingAgent();c.Visible=true;
        VcsDeployment.TickTest(.5f);
        Pass(grp.Skip(1).All(v=>v.UnitCommand.Issued==1&&v.UnitCommand.player==p),"native driver activation");
        Pass(VcsDeployment.PlatoonId(2)==ID(b)&&VcsDeployment.TeamName(2)=="CHARLIE","stable row lookup");
        DynamicMap.i=new DynamicMap{selected=a};
        var priorSeat=VcsVehicle.Selection;
        var oldClears=VcsManifest.clears;
        int previousOrders=b.UnitCommand.Issued;
        VcsDeployment.SelectElementOnMap(p,ID(b));
        Pass(DynamicMap.mapMaximized&&DynamicMap.i.selected==b&&VcsManifest.clears==oldClears+1,"map selection should replace the old contact");
        Pass(VcsVehicle.Selection==priorSeat&&b.UnitCommand.Issued==previousOrders,"select on map must not take a crew station or issue a route");
        VcsDeployment.SelectElementOnMap(p,0);
        Pass(DynamicMap.i.selected==b&&VcsManifest.clears==oldClears+1,"missing ID changed the current contact");
        DynamicMap.i.Minimize(); DynamicMap.i=null;
        Pass(!Ready(null,VcsDeployment.PlatoonControl)&&Ready(a,VcsDeployment.PlatoonControl),"pick a single seat to control");
        Pass(!Ready(lead,VcsDeployment.PlatoonDetach)&&Ready(a,VcsDeployment.PlatoonDetach),"detach state");
        Pass(Ready(null,VcsDeployment.PlatoonStop)&&Ready(null,VcsDeployment.PlatoonForm),"staged command unavailable");
        VcsDeployment.SetShape(4);VcsDeployment.SetGap(2);
        Pass(VcsDeployment.ShapeIndex==4&&VcsDeployment.GapIndex==2&&VcsDeployment.ShapeLabel(4)=="RIGHT ECHELON"&&VcsDeployment.GapLabel(2)=="70 M","explicit staged selectors");
        var staged=VcsOrders.Packet;
        Pass((staged[17]&128)!=0,"no staged token discriminator");
        var impostor=connection==null?second:local;
        Pass(VcsOrders.Apply(impostor,connection,staged).Accepted==0,"wrong buyer accepted");
        var wrong=(byte[])staged.Clone();wrong[5]++;
        Pass(VcsOrders.Apply(p,connection,wrong).Accepted==0,"stale purchase accepted");
        var original=VcsDeployment.group.ToArray();
        var mark=new GlobalPosition(900,0,800);
        var other=Make(p);
        Pass(!Send(other,VcsDeployment.PlatoonMove,mark)&&VcsDeployment.WingCount==3,"stale selection dispatched the whole platoon");
        Pass(!Send(a,VcsDeployment.PlatoonMove,new GlobalPosition(float.NaN,0,0))&&VcsDeployment.WingCount==3,"nonfinite route lost a wing");
        Pass(!Send(a,VcsDeployment.PlatoonMove,new GlobalPosition(-6000,0,0))&&VcsDeployment.WingCount==3,"invalid terrain lost a wing");
        a.Booked=true;
        Pass(!Ready(a,VcsDeployment.PlatoonMove)&&!Ready(a,VcsDeployment.PlatoonHold),"assigned driver shown as available");
        a.Booked=false;
        VcsManifest.Pending=true;
        Pass(!Ready(null,VcsDeployment.PlatoonForm)&&!Ready(a,VcsDeployment.PlatoonControl),"ignored passenger handoff");
        VcsManifest.Pending=false;
        VcsDeployment.SetShape(-1);VcsDeployment.SetGap(3);
        Pass(VcsDeployment.ShapeIndex==4&&VcsDeployment.GapIndex==2,"invalid selector changed the formation");
        Pass(Send(a,VcsDeployment.PlatoonMove,mark)&&a.GetDestination()==mark&&VcsDeployment.WingCount==2,"single move");
        Pass(VcsDeployment.Escorting(b)&&VcsDeployment.Escorting(c)&&!VcsDeployment.Escorting(a),"single move affected other wings");
        VcsDeployment.SetGap(0);VcsDeployment.SetShape(0);
        Pass(!VcsDeployment.Escorting(a)&&a.GetDestination()==mark,"shape recalled a moved wing");
        Pass(Send(b,VcsDeployment.PlatoonHold)&&b.Held&&VcsDeployment.WingCount==1,"hold one");
        Pass(Send(b,VcsDeployment.PlatoonAI)&&!b.Held&&!VcsDeployment.Escorting(b),"AI one");
        Pass(Send(a,VcsDeployment.PlatoonForm)&&VcsDeployment.Escorting(a)&&VcsDeployment.WingCount==2,"selective join");
        Pass(Send(a,VcsDeployment.PlatoonDetach)&&a.Held&&!VcsDeployment.Escorting(a)&&VcsDeployment.group.SequenceEqual(original),"menu detach erased local entry");
        Pass(Send(null,VcsDeployment.PlatoonForm)&&VcsDeployment.WingCount==3&&VcsOrders.Last.Accepted==3&&VcsOrders.Last.Requested==3,"rejoin missing wings");
        Pass(Send(null,VcsDeployment.PlatoonStop)&&!VcsDeployment.Linked&&grp.Skip(1).All(v=>v.Held),"stop all");
        Pass(Ready(null,VcsDeployment.PlatoonForm)&&Send(null,VcsDeployment.PlatoonForm)&&VcsDeployment.WingCount==3,"start after stop without seat");
        Pass(Send(null,VcsDeployment.PlatoonHold)&&grp.All(v=>v.Held)&&!VcsDeployment.Linked,"hold all");
        Pass(Send(null,VcsDeployment.PlatoonAI)&&grp.All(v=>!v.Held),"AI all");
        Pass(Send(null,VcsDeployment.PlatoonMove,mark)&&VcsOrders.Last.Accepted==4&&!VcsDeployment.Linked,"move all");
        Pass(Send(null,VcsDeployment.PlatoonForm)&&VcsDeployment.WingCount==3,"restart after independent routes");
        var l=VcsVehicle.mine=new Lease{Peer=connection,Player=p,Ground=lead,Role=VehicleSeat.Commander,Token=443};
        VcsVehicle.active.Add(l);
        VcsDeployment.ChangeSeat(p,connection,lead,0,l.Token);
        Pass(VcsDeployment.Linked&&VcsDeployment.WingCount==3&&VcsDeployment.PlatoonLead==lead,"seat grant lost staged link");
        Pass(VcsOrders.Apply(p,connection,staged).Accepted==0&&VcsDeployment.Linked,"old purchase changed a live seat");
        VcsDeployment.SetGap(1);
        Pass((VcsOrders.Packet[17]&128)==0&&VcsDeployment.GapIndex==1,"active seat sent staged key");
        var old=l.Token;l.Token++;l.Role=VehicleSeat.Driver;
        VcsDeployment.ChangeSeat(p,connection,lead,old,l.Token,lead);
        Pass(VcsDeployment.Linked&&VcsDeployment.WingCount==3,"role change lost escort");
        l.ParkBrake=true;
        Pass(!Ready(lead,VcsDeployment.PlatoonMove),"offered move while parked");
        l.ParkBrake=false;l.Brake=true;
        Pass(!Ready(lead,VcsDeployment.PlatoonMove),"offered move against brake");
        VcsVehicle.ConsoleRouteBrake=true;
        Pass(Ready(lead,VcsDeployment.PlatoonMove),"temporary console brake blocked route");
        l.Brake=VcsVehicle.ConsoleRouteBrake=false;
        Pass(Send(lead,VcsDeployment.PlatoonHold)&&lead.Held,"local seat hold");
        Pass(Send(lead,VcsDeployment.PlatoonMove,mark)&&!lead.Held&&lead.GetDestination()==mark,"local seat move");
        Pass(!Ready(lead,VcsDeployment.PlatoonControl)&&Send(a,VcsDeployment.PlatoonControl)&&VcsVehicle.Selection==a,"control selected");
        VcsVehicle.Pending=false;
        old=l.Token;l.Token++;l.Ground=a;
        VcsDeployment.ChangeSeat(p,connection,a,old,l.Token,lead);
        Pass(VcsDeployment.PlatoonLead==a&&VcsDeployment.WingCount==2&&VcsDeployment.Escorting(b)&&VcsDeployment.Escorting(c),"direct takeover lost active followers");
        Pass(!VcsDeployment.Escorting(lead)&&lead.GetDestination()==mark,"takeover clobbered leader route");
        old=l.Token;l.Token++;l.Ground=b;
        VcsDeployment.ChangeSeat(p,connection,b,old,l.Token,a);
        Pass(VcsDeployment.PlatoonLead==b&&VcsDeployment.WingCount==2&&VcsDeployment.Escorting(a),"old lead failed to return");
        Pass(Send(b,VcsDeployment.PlatoonAI)&&!VcsVehicle.Active,"AI does not release selected seat");
        VcsDeployment.TickTest(.5f);
        Pass(!VcsDeployment.Linked&&!VcsDeployment.Escorting(c),"release retained old assignment");

        foreach(var v in grp){v.Held=false;v.UnitCommand.player=null;v.UnitCommand.Issued=0;}
        VcsDeployment.StartTest(p,connection,201,grp);
        NativeDestinationApi.TrySend(c.UnitCommand,mark,p);
        b.Held=true;
        VcsDeployment.TickTest(.4f);
        Pass(!VcsDeployment.Escorting(b)&&b.Held&&!VcsDeployment.Escorting(c)&&c.GetDestination()==mark&&VcsDeployment.WingCount==1,"fresh spawn overrode manual order");
        VcsDeployment.TickTest(11);
        Pass(VcsDeployment.WingCount==1&&VcsDeployment.Escorting(a),"late retry recalled cancelled wing");
        VcsVehicle.owners.Remove(lead);VcsDeployment.TickTest(.6f);
        Pass(!VcsDeployment.Linked&&!VcsDeployment.Escorting(a),"ownership loss retained staged order");
        VcsVehicle.owners[lead]=p;
        VcsDeployment.StartTest(p,connection,202,lead);
        Pass(!VcsDeployment.Linked&&VcsDeployment.CountTest==0,"single vehicle created an escort");
        VcsDeployment.StartTest(p,connection,203,lead,a);
        Pass(VcsDeployment.Linked&&VcsDeployment.WingCount==1,"two vehicles failed to form a section");
        Pass(!Send(null,VcsDeployment.PlatoonControl),"control accepted entire platoon");
        Pass(Send(null,VcsDeployment.PlatoonStop)&&!VcsDeployment.Linked,"early stop ignored");
        VcsDeployment.TickTest(15);
        Pass(!VcsDeployment.Linked&&!VcsDeployment.Escorting(a),"deferred startup ignored a stop");
        Pass(Send(a,VcsDeployment.PlatoonForm)&&VcsDeployment.WingCount==1,"individual form could not restart stopped pair");
        var replacement=new[]{Make(p),Make(p)};
        foreach(var v in replacement)VcsVehicle.owners[v]=p;
        Select(replacement);
        VcsDeployment.StartTest(p,connection,204,replacement);
        Pass(!VcsDeployment.Escorting(a)&&VcsDeployment.Escorting(replacement[1])&&VcsDeployment.CountTest==1,
            "new reinforcement order kept an unlisted prior escort");
        if(connection!=null)
        {
            SquadNet.peers.Remove(connection);VcsDeployment.TickTest(.5f);
            Pass(!VcsDeployment.Escorting(replacement[1])&&VcsDeployment.CountTest==0,"disconnect retained purchase authority");
            SquadNet.peers.Add(connection);
        }
        VcsDeployment.ResetTest();GameManager.Local=local;SquadNet.Receiver=null;
    }
}
