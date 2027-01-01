public static partial class VcsSimulation {
    static void Reset(bool two=false){
        World.Use(0);H.Clear();
        World.Use(1);if(Manifest.Pending)Manifest.Cancel();C.Clear();
        World.Use(2);R.Clear();
        World.Reset(two);
    }
    static Queue<InfantryPacket> otherUp=>World.Uplinks[2].Inbox;
    static Queue<InfantryPacket> otherDown=>World.OtherPeer.Inbox;
    static void UploadOther(){
        World.Use(0);
        while(otherUp.Count!=0)H.ServerMessage(World.OtherPeer,otherUp.Dequeue());
    }
    static void DownloadOther(){
        World.Use(2);
        while(otherDown.Count!=0)if(!R.ClientMessage(otherDown.Dequeue()))
            throw new Exception("Unrecognized reply to the second client");
    }
    static void VehicleHandoff(){
        Reset(true);
        Claim(0);
        World.Use(1);
        VcsVehicle.Pending=true;
        C.Take(c,1);
        Check(up.Count==0&&!C.Pending&&C.Index==0,"Crew request prevents a second soldier claim, retaining the soldier until receipt");
        VcsVehicle.Pending=false;
        Claim(1);
        Check(C.Index==1&&H.Active(s,1),"After a seat refusal the soldier can still change");
        World.Use(0);H.Handback(World.Peer);
        World.Use(1);C.ReceivedVehicleGrant();
        Check(!C.Local&&!H.Active(s,1)&&up.Count==0,"A vehicle receipt never sends a second unscoped infantry leave");
        TimeStep();
        World.Use(1);C.Take(c,2);C.ReceivedVehicleGrant();
        Check(C.Pending&&up.Count==1,"Duplicate local handback cannot discard a more recent request");
        Upload();Download();
        Check(C.Index==2&&H.Active(s,2),"The later soldier survives a vehicle handback");
    }
    static void CompetingSeats(){
        Reset(true);
        // Both Take calls are issued before either request reaches the server.
        // A losing challenger already controls a soldier in a different squad.
        var prior=World.Extras[0];
        World.Use(2);R.Take(World.Extras[2],2);UploadOther();DownloadOther();
        uint held=H.Assignment(prior);
        Check(held!=0&&R.Assignment(R.Local)==held&&H.Controls(World.Other,prior),
            "Second client starts with an independent prior assignment");
        TimeStep();
        World.Use(1);C.Take(c,0);
        World.Use(2);R.Take(World.Teams[2],1);
        Check(up.Count==1&&otherUp.Count==1&&C.Pending&&R.Pending,
            "Two peers can request different members of one squad in the same frame");
        Upload();UploadOther();
        Check(H.Controls(World.Remote,s)&&!H.Controls(World.Other,s)&&H.ControlledMember(s)==0,
            "The first accepted request wins the entire squad");
        DownloadOther();Download();
        Check(R.Local==World.Extras[2]&&R.Index==2&&H.Assignment(prior)==held&&
              prior.Members[2].Stops==0&&C.Local==c&&!R.Pending,
            "A denied switch preserves the losing player's prior lease and motor");
        // A second race reverses host delivery order, targeting one seat.
        Reset(true);TimeStep();
        World.Use(1);C.Take(c,1);
        World.Use(2);R.Take(World.Teams[2],1);
        UploadOther();Upload();Download();DownloadOther();
        Check(C.Local==null&&R.Local==World.Teams[2]&&H.Controls(World.Other,s)&&H.Active(s,1),
            "The second peer wins the same seat when its request arrives first");
        World.Use(0);H.Take(s,0);
        Check(H.Local==null&&H.Assignment(s)==R.Assignment(R.Local),
            "A racing host cannot displace the winning remote player");
        H.Forget(World.OtherPeer);SquadNet.peers.Remove(World.OtherPeer);
        Claim(1);
        Check(C.Local==c&&H.Controls(World.Remote,s),"A disconnected winner frees the seat for the other client");
    }
    static void ObserverPrivacy(){
        Reset(true);Claim(0);
        var owner=s.Members[0];
        owner.Lock=2;owner.Target=812;owner.Progress=107;owner.Frag=3;owner.Smoke=2;
        var packet=Send(new VcsInput{Lean=-.75f,Prone=true,Crouch=true,Slot=1,Yaw=42});
        Upload();H.Tick(default);
        var mine=down.Peek().Data;var publicPose=otherDown.Peek().Data;
        Check(packet.Data.Length==28&&mine.Length==70&&publicPose.Length==70&&
              VcsMotor.Intent.Crouch&&VcsMotor.Intent.Prone&&VcsMotor.Intent.Slot==1&&
              Math.Abs(VcsMotor.Intent.Lean+.75f)<.015f,"Lean and prone survive the extended movement and pose formats");
        Check(mine[59]==2&&BitConverter.ToUInt32(mine,60)==812&&mine[64]==107&&mine[67]==3&&mine[68]==2,
            "The controlling client receives its seeker identity and grenade inventory");
        Check(Array.TrueForAll(publicPose[59..69],b=>b==0)&&publicPose[69]==mine[69],
            "Observer packet strips private targeting and inventory while retaining lean");
        Download();DownloadOther();
        Check(c.Members[0].Target==812&&c.Members[0].Frag==3&&R.Local==null&&
              R.TryInput(World.Teams[2],0,out var observer)&&observer.Prone&&observer.Lean<-.7f,
            "Observer decodes the stance without taking the soldier or receiving private fields");
        World.Use(0);SquadNet.Visible=false;TimeStep();H.Tick(default);
        Check(down.Count==0&&otherDown.Count==0,"No pose is sent for a unit outside peer visibility");
    }
    static void ContextChanges(){
        Reset();
        var a=World.Remote.Aircraft=new Aircraft{Player=World.Remote};
        Claim(2);uint token=H.Assignment(s);
        a.Landed=false;Send(default);Simulate();
        TimeStep(.25f);a.Landed=true;Send(default);Simulate();
        Check(token!=0&&C.Assignment(c)==token&&H.Assignment(s)==token,
            "Transient gear unloading on deck preserves a parked aircraft lease");
        a.Landed=false;Send(default);Simulate();
        TimeStep(.42f);Send(new VcsInput{Fire=true});Simulate();
        Check(C.Local==null&&!H.AnyLease&&s.Members[2].Shots==0,
            "An airborne pilot loses infantry control despite continuing input");
        a.Landed=true;Claim(0);
        World.Remote.Aircraft=new Aircraft{Player=World.Remote};
        Send(default);Simulate();
        Check(!H.AnyLease&&!C.Local,"A replacement aircraft invalidates the previous parked context");

        Reset();s.Mode=c.Mode=SquadMode.Ejected;Claim(1);
        Check(!C.Local&&!H.AnyLease,"A new applicant cannot take a crash survivor");
        s.Mode=c.Mode=SquadMode.Ground;Claim(1);
        s.Mode=c.Mode=SquadMode.Ejected;Claim(0);
        Check(C.Index==1&&H.Active(s,1),"An ejected passenger cannot manually swap to another survivor");
        s.Members[1].Dead=true;World.Use(0);TimeStep();H.Tick(default);Download();
        Check(C.Index==0&&H.Active(s,0),"The server can promote a survivor after the ejected lease holder dies");
    }
    static void RejectedInput(){
        Reset();Claim(0);
        Send(new VcsInput{Fire=true,Y=1});Simulate();
        Check(s.Members[0].Shots==1,"Initial valid trigger reaches the server");
        TimeStep(.18f);
        var bad=Send(new VcsInput{Handle=2,Breech=101,Stroke=9});
        Check(bad.Data.Length==32,"The client wrote an extended crew control packet");
        Simulate();
        Check(!VcsMotor.Intent.Fire&&VcsMotor.Intent.Y==0&&s.Members[0].Shots==1,
            "An ineligible crew packet cannot keep old fire or throttle alive after input grace");
        Send(new VcsInput{Yaw=17});var delayed=up.Dequeue();
        Send(new VcsInput{Handle=3,Yaw=89});up.Enqueue(delayed);Simulate();
        Check(H.TryInput(s,0,out var intent)&&intent.Yaw==17,
            "An invalid higher sequence cannot suppress a reordered valid input");
    }
    static uint invitation=100;
    static void Cabin(bool privateTeam=true,bool sharedId=false){
        Reset(true);
        var pilot=World.Host;
        if(sharedId)pilot.SteamID=World.Remote.SteamID=World.Other.SteamID=0;
        pilot.Aircraft=World.Air[0];
        foreach(var a in World.Air)a.Player=pilot;
        foreach(var team in World.Teams){
            team.Mode=SquadMode.Carried;
            team.CarrierId=pilot.Aircraft.persistentID.Id;
        }
        if(privateTeam)VcsDeployment.AssignPassenger(s,pilot);
    }
    static void Offer(bool deliver=true){
        World.Use(1);Manifest.BeginPeer(World.Air[1],++invitation);
        World.Use(0);VcsTransport.Invite(s,invitation);
        if(deliver){World.Use(1);VcsTransport.DeliverInvitation();}
    }
    static void Accept(){
        World.Use(1);TimeStep();Manifest.Tick();
        if(up.Count!=1||up.Peek().Kind!=80)throw new Exception("Expected exactly one soldier request");
        Upload();Download();
    }
    static void CabinMotion(){
        Cabin();Offer();Accept();
        int slot=C.Index;var id=C.Assignment(c);
        Send(new VcsInput{Y=1,Fire=true});Upload();H.Tick(default);
        var pose=down.ToArray()[down.Count-1].Data;
        Check(pose.Length==86&&pose[69]==3&&BitConverter.ToUInt32(pose,70)==s.CarrierId&&
            BitConverter.ToSingle(pose,82)>.05f&&!VcsMotor.Intent.Fire,
            "The host builds the local passenger position and gates the infantry trigger");
        Download();DownloadOther();
        Check(Client.VcsTransit.Aisle(c,slot,out var foot,out _)&&foot.z>10&&
            Rival.VcsTransit.Walking(World.Teams[2],slot),"The owner and observer see the same crew walk");
        TimeStep(.56f);
        Check(!Client.VcsTransit.Walking(c,slot)&&H.Assignment(s)==id,"Lost pose packets expire only the passenger preview");
        Send(default);Simulate();
        Check(Client.VcsTransit.Walking(c,slot),"A fresh authoritative pose resumes the cabin walk");
        uint craft=c.CarrierId;c.CarrierId++;
        Check(!Client.VcsTransit.Walking(c,slot),"Cargo cannot move into a different carrier on the old pose");
        c.CarrierId=craft;
        Send(new VcsInput{Reload=true});Simulate();
        Check(C.Assignment(c)==id&&H.Assignment(s)==id&&!Host.VcsTransit.Walking(s,slot)&&!Client.VcsTransit.Walking(c,slot)
            &&!VcsMotor.Intent.Reload,"Sitting consumes the action without reloading or releasing the assignment");
    }
    static void LateReplica(){
        Cabin();var a=World.Air[0];var replica=c;
        World.Teams[1]=null;
        Offer();
        Manifest.Tick();
        Check(Manifest.Pending&&up.Count==0&&H.PassengerReserved(s)&&!H.AnyLease&&
              VcsDeployment.PassengerOwner(s,World.Host),"An approved guest waits for replica creation without taking ownership");
        World.Use(0);H.Take(s,0);
        Check(H.Local==null&&!VcsTransport.PilotOwns(a,s,World.Other),
            "An invitation excludes competing pilot and second-guest claims");
        World.Use(2);R.Take(World.Teams[2],0);UploadOther();DownloadOther();
        Check(R.Local==null&&H.PassengerReserved(s),"A competing peer cannot consume an invitation");
        World.Teams[1]=replica;
        World.Use(1);replica.Vehicle.NetId++;Manifest.Tick();
        Check(Manifest.Pending&&up.Count==0,"A recycled persistent ID with the wrong network ID is ignored");
        replica.Vehicle.NetId--;replica.Initialized=false;Manifest.Tick();
        Check(Manifest.Pending&&up.Count==0,"An uninitialized replica cannot issue a claim");
        replica.Initialized=true;replica.CarrierId++;Manifest.Tick();
        Check(Manifest.Pending&&up.Count==0,"An unrelated replicated aircraft cannot satisfy a seated invitation");
        TimeStep(2f);World.Use(0);H.Tick(default);
        s.Mode=c.Mode=SquadMode.Deploying;s.CarrierId=c.CarrierId=a.persistentID.Id;
        Accept();
        Check(C.Local==c&&H.Controls(World.Remote,s)&&!H.PassengerReserved(s)&&
              VcsDeployment.PassengerOwner(s,World.Remote)&&s.CommandOwner==World.Remote.SteamID&&
              World.Host.Aircraft==a&&a.Player==World.Host,
              "The exact team remains joinable during dismount and its pilot keeps the aircraft");
        uint token=H.Assignment(s);
        s.Mode=c.Mode=SquadMode.Ground;s.CarrierId=c.CarrierId=0;
        Send(default);Simulate();
        Check(C.Assignment(c)==token&&H.Assignment(s)==token&&C.Index==0,
            "The original passenger lease survives the transition from ramp to ground");
        World.Use(0);H.Forget(World.Peer);SquadNet.peers.Remove(World.Peer);VcsTransport.Sweep();
        Check(!H.AnyLease&&s.CommandOwner==0&&SquadOwnership.CanCommand(s,World.Other),
            "Disconnect after dismount releases the surviving infantry to their faction");

        foreach(var mode in new[]{SquadMode.Paradropping,SquadMode.Ground}){
            Cabin();Offer();s.Mode=c.Mode=mode;
            if(mode==SquadMode.Ground)s.CarrierId=c.CarrierId=0;
            Accept();
            Check(C.Local==c&&H.Controls(World.Remote,s)&&!Manifest.Pending,
                "A late invitation still reaches the approved team in "+mode);
        }
    }
    static void AiReceipt(){
        Reset();
        var a=World.Air[0];
        s.Mode=c.Mode=SquadMode.Carried;s.CarrierId=c.CarrierId=a.persistentID.Id;
        H.ReservePassenger(World.Remote,World.Peer,s,++invitation);
        World.Use(1);Manifest.BeginAi(World.Air[1],invitation);
        var receipt=new MapOrderReceipt.Result{Id=invitation-1,Accepted=1,Unit=s.Vehicle.persistentID.Id,Net=s.Vehicle.NetId};
        Check(!Manifest.Receipt(receipt)&&Manifest.WaitingFor(invitation),
            "A late AI receipt for a previous request leaves the current request pending");
        c.Initialized=false;receipt.Id=invitation;
        bool received=Manifest.Receipt(receipt);Manifest.Tick();
        Check(received&&Manifest.Pending&&up.Count==0,"A valid AI receipt waits for initialization on the client");
        s.Mode=c.Mode=SquadMode.Ground;s.CarrierId=c.CarrierId=0;c.Initialized=true;
        Accept();
        Check(C.Local==c&&H.Controls(World.Remote,s)&&!H.PassengerReserved(s)&&s.CommandOwner==0,
            "AI deployment before replica readiness preserves the guest lease and public command ownership");
    }
    static void SharedIdentity(){
        Cabin(false,true);
        s.Mode=c.Mode=SquadMode.Boarding;
        Claim(0);
        Check(!C.Local&&!H.AnyLease,"A public squad walking up a player ramp still needs permission");
        s.Mode=c.Mode=SquadMode.Carried;
        Claim(0);
        Check(!C.Local&&!H.AnyLease,"A public squad on a player aircraft needs permission after boarding");
        Cabin();World.Remote.SteamID=World.Other.SteamID=World.Host.SteamID;Offer();Accept();
        Check(H.Controls(World.Remote,s)&&!SquadOwnership.CanCommand(s,World.Host)&&
              !SquadOwnership.CanCommand(s,World.Other),
            "A shared nonzero platform ID gives no claim to a private passenger team");
        Cabin(true,true);Offer();Accept();
        Check(C.Local==c&&H.Controls(World.Remote,s)&&!SquadOwnership.CanCommand(s,World.Host)&&
              !SquadOwnership.CanCommand(s,World.Other),"Zero platform IDs cannot bypass the actual passenger owner");
        C.Release();Upload();H.Take(s,2);
        Check(!H.Local&&VcsDeployment.PassengerOwner(s,World.Remote),
            "Releasing a confirmed lease retains the granted private team");
        Claim(2);
        Check(C.Index==2&&H.Controls(World.Remote,s),"The guest can reclaim the same cabin without another invitation");
        World.Use(0);
        var a=World.Air[0];
        World.Host.Aircraft=null;a.Player=World.Other;World.Other.Aircraft=a;
        H.Forget(World.Peer);SquadNet.peers.Remove(World.Peer);VcsTransport.Sweep();
        Check(!H.AnyLease&&VcsDeployment.PassengerOwner(s,World.Other)&&
              !SquadOwnership.CanCommand(s,World.Host),"A disconnect returns the cabin to the current pilot after a crew change");
        H.Forget(World.OtherPeer);SquadNet.peers.Remove(World.OtherPeer);VcsTransport.Sweep();
        Check(!VcsDeployment.PassengerOwner(s,World.Other)&&SquadOwnership.CanCommand(s,World.Host),
            "A second disconnect cannot leave the returned cabin privately stranded");
    }
    static void CancelledInvitation(){
        Cabin();Offer(false);
        World.Use(1);Manifest.Cancel();Upload();
        World.Use(1);VcsTransport.DeliverInvitation();Manifest.Tick();
        Check(!Manifest.Pending&&!C.Local&&!H.PassengerReserved(s)&&up.Count==0&&
              VcsDeployment.PassengerOwner(s,World.Host),"F9 before the invitation receipt ignores its delayed arrival");

        Cabin();Offer();
        World.Use(2);R.CancelPassenger(invitation);UploadOther();
        Check(H.PassengerReserved(s),"Another peer cannot revoke a reservation with the same request ID");
        World.Use(1);Manifest.Cancel();Upload();
        Check(!H.PassengerReserved(s)&&!H.AnyLease&&VcsDeployment.PassengerOwner(s,World.Host)&&
              VcsTransport.PilotOwns(World.Air[0],s,World.Other),
            "F9 after approval and before replica readiness leaves the pilot free to offer the team again");
        Offer();TimeStep(H.BoardingWindow+.01f);World.Use(0);H.Tick(default);
        World.Use(1);Manifest.Tick();Upload();
        Check(!Manifest.Pending&&!H.PassengerReserved(s)&&!H.AnyLease&&VcsDeployment.PassengerOwner(s,World.Host),
            "An unclaimed guest invitation expires at both endpoints without transferring ownership");

        Cabin();Offer();World.Use(0);H.Forget(World.Peer);
        Check(!H.PassengerReserved(s)&&VcsTransport.PilotOwns(World.Air[0],s,World.Other),
            "A disconnect before acquisition leaves the unclaimed team with the pilot");
    }
    static void Revoke(string reason,Action change){
        Cabin();Offer();
        // Queue the real client claim, then invalidate the invitation at the
        // host before delivery. No periodic sweep has run yet.
        World.Use(1);TimeStep();Manifest.Tick();
        if(up.Count!=1||up.Peek().Kind!=80)throw new Exception("Missing in-flight guest request");
        World.Use(0);change();Upload();Download();
        World.Use(0);H.Tick(default);
        Check(!H.PassengerReserved(s)&&!H.AnyLease&&!C.Local&&!C.Pending&&
              !VcsDeployment.PassengerOwner(s,World.Remote),"A queued invitation is revoked on "+reason);
    }
    static void Revocations(){
        Revoke("airframe replacement",()=>World.Air[0].NetId++);
        Revoke("squad replacement",()=>s.Vehicle.NetId++);
        Revoke("pilot ejection",()=>World.Air[0].Ejected=true);
        Revoke("pilot seat change to armour",()=>VcsVehicle.Crew=World.Host);
        Revoke("departure to another carrier",()=>s.CarrierId++);
        Revoke("pilot reassignment",()=>{
            World.Host.Aircraft=null;World.Other.Aircraft=World.Air[0];World.Air[0].Player=World.Other;
        });
        Revoke("team reassignment",()=>VcsDeployment.AssignPassenger(s,World.Other));
        Revoke("change of faction",()=>World.Remote.HQ=new Faction());
        Revoke("medical reservation",()=>VcsMedicalEvac.Patient=s);
        Revoke("peer identity replacement",()=>World.Remote=new Player{Owner=World.Peer,SteamID=2});
        Revoke("expiry while request is in transit",()=>TimeStep(H.BoardingWindow+.01f));
    }
    static void StandingFireOrders(){
        Reset(true);Claim(0);
        World.Use(0);
        s.DroneTeam=new SimDroneRail();
        var id=s.Vehicle.persistentID.Id;
        SquadNet.Dirty=false;
        SquadCommands.Execute(World.Remote,id,15,0);
        Check(s.HoldFire&&s.TriggerClears==1&&s.DroneTeam.Cancelled==1&&s.Wakes==1&&SquadNet.Dirty,
              "Hold Fire clears pending pulls, cancels the prepared drone and schedules replication");
        SquadNet.Dirty=false;
        var challenge=SquadCommands.Execute(World.Host,id,16,0);
        var duplicate=SquadCommands.Execute(World.Other,id,15,0);
        Check(s.HoldFire&&s.TriggerClears==1&&!SquadNet.Dirty&&challenge==SquadCommands.Unavailable&&
              duplicate==SquadCommands.Unavailable,"Neither competing host nor rival can alter or reissue the operator’s standing order");
        Claim(1);
        Check(C.Index==1&&H.Active(s,1)&&s.HoldFire&&s.TriggerClears==2&&SquadNet.Dirty,
              "Changing members preserves the order and flushes server triggers exactly once");
        TimeStep();World.Use(1);C.Take(World.Extras[1],0);Upload();Download();
        Check(C.Local==World.Extras[1]&&!H.Active(s,1)&&s.HoldFire&&s.TriggerClears==3&&
              !World.Extras[0].HoldFire&&World.Extras[0].TriggerClears==0,
              "Switching squads leaves Hold Fire on the original team only");
        C.Release();Upload();
        Check(World.Extras[0].TriggerClears==0&&!World.Extras[0].HoldFire,
              "Ordinary AI handback does not impose a new fire order");
        H.Take(s,0);
        Check(H.Local==s&&s.HoldFire&&s.CommandOwner==0,"A second player inherits the shared squad’s Hold Fire order");
        H.Release();
        Check(H.Local==null&&s.HoldFire&&s.TriggerClears==4,"Host release keeps Hold Fire through AI handback");
        Claim(2);
        World.Use(0);H.Forget(World.Peer);
        Check(!H.Active(s,2)&&s.HoldFire&&s.TriggerClears==5,"Disconnect preserves the standing order");
        SquadNet.Dirty=false;
        SquadCommands.Execute(World.Host,id,16,0);
        Check(!s.HoldFire&&s.TriggerClears==6&&s.DroneTeam.Cancelled==1&&s.Wakes==2&&SquadNet.Dirty,
              "Explicit Weapons Free releases the hold without a second drone cancellation");
        SquadNet.Dirty=false;
        SquadCommands.Execute(World.Host,id,16,0);
        Check(!s.HoldFire&&s.TriggerClears==6&&s.Wakes==2&&!SquadNet.Dirty,
              "Repeated Weapons Free never resets active weapons or dirties an unchanged squad");
        var aircraft=World.Air[0];aircraft.Player=World.Host;World.Host.Aircraft=aircraft;
        s.CarrierId=aircraft.persistentID.Id;s.Mode=SquadMode.Carried;
        Check(SquadNet.Controls(World.Host,aircraft)&&SquadCommands.Execute(World.Host,id,15,0)!=SquadCommands.Unavailable&&
              s.HoldFire,"The authorized pilot can still order unclaimed AI passengers to hold fire");
        SquadCommands.Execute(World.Host,id,16,0);
        Check(!s.HoldFire,"The authorized pilot can release the unclaimed AI passengers’ hold");
    }
    static void AdditionalScenarios(){
        StandingFireOrders();
        RejectedInput();
        VehicleHandoff();
        CompetingSeats();
        ObserverPrivacy();
        ContextChanges();
        CabinMotion();
        LateReplica();
        AiReceipt();
        SharedIdentity();
        CancelledInvitation();
        Revocations();
    }
}
