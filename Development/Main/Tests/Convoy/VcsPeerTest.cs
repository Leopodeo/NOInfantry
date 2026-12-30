using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Local test plugin only. All travel uses the real driver and passengers.
[BepInPlugin("leo.vcs.convoy","VCS passenger destination test","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    ConfigEntry<int> run;
    Squad team;
    GroundVehicle carrier;
    Player player;
    Member original;
    ulong owner;
    uint id, transportId;
    int step, leader, errors, settled;
    bool ready, inherit, riding, verified, deployed, returned, uninterrupted = true;
    bool invalidRejected, holdRejected, occupiedOnly, protectedRoute, completed;
    bool retake, fixedRoute, released, selected, rejoined, mapOpened, trackingAgain;
    bool originalStop, observedNative, followedNative, nativeNavigation;
    float releaseTravel, releasedAt, selectAt, nativeRange, nativeProgress, approach;
    float commandTime;
    uint firstAssignment;
    int laterCommands;
    string changedBy = "", outcome = "";
    GlobalPosition alternate, nativeStart, actual;
    UnitCommand watched;
    GlobalPosition start, target;
    float moved, remaining, eyeRange, exitDistance, next, arrivedAt = -1;
    string status = "", message = "";

    void Awake()
    {
        if (Environment.GetCommandLineArgs().Contains("-agentic"))
            run = Config.Bind("Probe", "Run", 0, "1 passenger order, 2 inherited AI route, 3 release and rejoin, 4 fixed transit fixture.");
    }

    public Dictionary<string,object> AgenticState() => new Dictionary<string,object>{
        {"ready",ready},{"step",step},{"inherited",inherit},{"riding",riding},{"accepted",verified},
        {"invalid_rejected",invalidRejected},{"hold_rejected",holdRejected},{"occupied_only",occupiedOnly},
        {"protected_route",protectedRoute},{"moved_m",moved},{"remaining_m",remaining},{"eye_m",eyeRange},
        {"origin_x",start.x},{"origin_z",start.z},{"destination_x",target.x},{"destination_z",target.z},
        {"deployed",deployed},{"exit_distance_m",exitDistance},{"returned",returned},
        {"same_soldier",uninterrupted},{"completed",completed},{"errors",errors},
        {"navigation",nativeNavigation},{"subsequent_commands",laterCommands},{"changed_by",changedBy},
        {"destination_now_x",actual.x},{"destination_now_z",actual.z},{"original_progress_m",approach},
        {"native_changed",observedNative},{"native_progress_m",nativeProgress},{"native_followed",followedNative},
        {"original_stop",originalStop},{"outcome",outcome},{"map_selected",selected},
        {"released",released},{"distance_without_control_m",releaseTravel},{"rejoined",rejoined},
        {"tracking_again",trackingAgain},{"control",VcsLink.Local==team && team && VcsLink.Index==leader},
        {"message",message},{"status",status},{"mode",team ? team.Mode.ToString() : "Waiting"}
    };

    static float Distance(GlobalPosition a, GlobalPosition b)
    {
        var d = a-b;
        return Mathf.Sqrt(d.x*d.x+d.z*d.z);
    }
    static void Check(bool success, string failure)
    {
        if (!success) throw new InvalidOperationException(failure);
    }
    // Observe the game's synchronous, by-ref command notification. Never
    // alter it. Position alone cannot distinguish a detour from a new order.
    void ObserveCommand(ref UnitCommand.Command command)
    {
        if (!verified || !carrier || !team || team.Mode != SquadMode.Carried || completed) return;
        laterCommands++;
        string source = command.FromPlayer ? "player" : "unknown";
        if (!command.FromPlayer)
        {
            foreach (var frame in new System.Diagnostics.StackTrace(false).GetFrames() ??
                Array.Empty<System.Diagnostics.StackFrame>())
            {
                var method = frame.GetMethod();
                if (method == null) continue;
                if (method.DeclaringType == typeof(GroundVehicle) &&
                    (method.Name == "CheckObstacles" || method.Name == "Vehicle_OnObjectiveStarted"))
                { source = method.Name; break; }
                if (method.DeclaringType?.Assembly == typeof(Vcs).Assembly)
                { source = "mod/" + method.Name; break; }
            }
        }
        changedBy = source;
        if (!inherit || fixedRoute || (source != "CheckObstacles" && source != "Vehicle_OnObjectiveStarted"))
        {
            message = "Unexpected new route while aboard from " + source;
            errors++;
            return;
        }
        if (Distance(command.position, target) < 5f) return;
        nativeStart = carrier.transform.position.ToGlobalPosition();
        alternate = command.position;
        nativeRange = Distance(nativeStart, alternate);
        observedNative = true;
    }
    void OnDestroy()
    {
        if (watched) watched.ProcessSetDestination -= ObserveCommand;
    }
    void FindPair()
    {
        if (Time.unscaledTime < next) return;
        next = Time.unscaledTime + .25f;
        if (!GameManager.GetLocalPlayer<Player>(out player) || player?.HQ == null ||
            !GameManager.GetLocalAircraft(out var parked) || !parked || !parked.IsLanded() ||
            !parked.rb || parked.rb.linearVelocity.sqrMagnitude > 4f) return;
        carrier = UnityEngine.Object.FindObjectsOfType<GroundVehicle>().FirstOrDefault(v =>
            !v.disabled && v.IsServer && v.definition?.jsonKey == "6x6_1_APC" && v.HQ.Value == player.HQ);
        if (!carrier || !carrier.rb || carrier.rb.linearVelocity.sqrMagnitude > .3f ||
            GroundTransport.Passenger(carrier) != null) return;
        team = Squad.Live.FirstOrDefault(s => s && s.Initialized && s.Server && s.Mode == SquadMode.Ground &&
            s.Spec.Key == "RIFLE_SQUAD" && SquadOwnership.CanCommand(s, player) &&
            Vector3.Distance(s.transform.position, carrier.transform.position) < 25f);
        if (!team || team.AliveCount != 6 || (leader = VcsRules.Leader(team)) < 0) return;
        original = team.Members[leader];
        owner = team.CommandOwner;
        id = team.Vehicle.persistentID.Id;
        transportId = carrier.persistentID.Id;
        ready = id != 0 && transportId != 0;
    }
    void Board()
    {
        var position = carrier.transform.position;
        start = position.ToGlobalPosition();
        var mark = (position + Vector3.ProjectOnPlane(carrier.transform.forward, Vector3.up).normalized*70f).ToGlobalPosition();
        Check(SquadCommandUI.TryMapGround(mark, out target), "No dry land 70 metres ahead of the APC.");
        VcsGroundTransport.PassengerLz(player, team, carrier, target, out bool early);
        Check(occupiedOnly = !early, "A soldier on foot commanded the driver.");
        // The driver starts with an AI through-route or our own pre-existing
        // map move. In either case boarding is a pause, never a reassignment.
        // A separate control run disables only this fixture's autonomous
        // objective search. Inherit always leaves the real AI enabled.
        if (fixedRoute) F.Set(carrier, "navigateToObjectives", false);
        nativeNavigation = F.Get<bool>(carrier, "navigateToObjectives");
        if (!retake)
        {
            carrier.SetHoldPosition(false);
            Check(NativeDestinationApi.TrySend(carrier.UnitCommand, target, inherit ? null : player),
                "Native command unavailable.");
            target = carrier.GetDestination();
        }
        Check(Distance(start, target) > 55f, "Original destination not assigned.");
        message = GroundTransport.Board(carrier, team, out var accepted);
        Check(accepted, message);
        step = 2;
    }
    void Request()
    {
        var previous = carrier.GetDestination();
        VcsGroundTransport.PassengerLz(null, team, carrier, target, out var noOwner);
        VcsGroundTransport.PassengerLz(player, team, carrier, new GlobalPosition(float.NaN, 0, 0), out var invalid);
        Check(invalidRejected = !noOwner && !invalid && previous == carrier.GetDestination(),
            "Missing player or invalid coordinate changed the route.");
        if (inherit)
        {
            var other = (carrier.transform.position + Vector3.back*45f).ToGlobalPosition();
            message = VcsGroundTransport.PassengerLz(player, team, carrier, other, out var changed);
            Check(protectedRoute = !changed && VcsGroundTransport.PassengerPlan(team, out var inherited, out status)
                && status == "EXISTING ROUTE" && Distance(inherited, target) < 5f && previous == carrier.GetDestination(),
                "Inherited route disappeared or could be redirected.");
        }
        else if (retake)
        {
            // Exercise the actual authenticated journey packet and receipt.
            firstAssignment = VcsLink.Assignment(team);
            VcsJourney.Order(target);
            message = Vcs.Notice ?? "";
            Check(firstAssignment != 0 && VcsGroundTransport.PassengerPlan(team, out var point, out status) &&
                status != "EXISTING ROUTE" && Distance(point, target) < 5f, "Passenger order rejected. " + message);
            target = carrier.GetDestination();
        }
        else
        {
            Check(carrier.UnitCommand.GetCommandCached().player == player &&
                Distance(carrier.GetDestination(), target) < 5f, "Original player route was lost.");
            // Retask our map move, then replace our own passenger LZ.
            var first = (target.ToLocalPosition() + carrier.transform.forward*15f).ToGlobalPosition();
            message = VcsGroundTransport.PassengerLz(player, team, carrier, first, out bool replaced);
            Check(replaced && Distance(carrier.GetDestination(), first) < 5f, message);
            carrier.SetHoldPosition(true, true);
            VcsGroundTransport.PassengerLz(player, team, carrier, target, out bool stoleHold);
            Check(holdRejected = !stoleHold && carrier.GetHoldOrderedByPlayer(), "A player hold was overwritten.");
            carrier.SetHoldPosition(false);
            message = VcsGroundTransport.PassengerLz(player, team, carrier, target, out var accepted);
            Check(accepted, message);
            Check(VcsGroundTransport.PassengerPlan(team, out var real, out status) && Distance(real, target) < 5f,
                "No confirmed APC destination.");
            target = real;
        }
        Check(carrier.UnitCommand.GetCommandCached().player == (inherit ? null : player) && Distance(carrier.GetDestination(), target) < 5f,
            "The authenticated sender or destination changed.");
        watched = carrier.UnitCommand;
        commandTime = watched.GetCommandCached().time;
        watched.ProcessSetDestination += ObserveCommand;
        verified = true;
        step = 3;
    }
    void Rejoin()
    {
        Check(team.Mode == SquadMode.Carried && team.CarrierId == transportId &&
            GroundTransport.Passenger(carrier) == team && VcsGroundTransport.PassengerPlan(team, out var assigned, out _) &&
            Distance(target, assigned) < 5f && commandTime == watched.GetCommandCached().time && laterCommands == 0,
            "The original passenger trip was interrupted or reissued.");
        if (!released)
        {
            if (VcsLink.Local) return; // Real F9 is delivered by NO Agentic.
            if (VcsView.Active) return;
            Check(!VcsLink.Active(team, leader) && !VcsLink.Controls(player, team) && VcsMotor.Driver(original) == null &&
                !MenuFlightSafety.Blocked && GameManager.GetLocalAircraft(out var parked) &&
                parked == player.Aircraft && parked.IsLanded(), "The cockpit or pilot controls were not restored.");
            releasedAt = moved;
            released = true;
            step = 4;
        }
        if (!mapOpened)
        {
            releaseTravel = moved - releasedAt;
            if (releaseTravel < 2f || !DynamicMap.i) return;
            DynamicMap.i.Maximize();
            mapOpened = true;
            selectAt = Time.unscaledTime + .3f;
            return;
        }
        if (!selected)
        {
            if (Time.unscaledTime < selectAt || !DynamicMap.mapMaximized) return;
            DynamicMap.i.UnselectAll();
            DynamicMap.i.SelectIcon(carrier);
            VcsManifest.Scan();
            selected = VcsManifest.Carrier == carrier && VcsManifest.Current?.Live == team && VcsManifest.Count == 1;
            if (selected) step = 5;
            return;
        }
        if (!VcsLink.Local || !VcsView.Seated || DynamicMap.mapMaximized) return;
        Check(VcsLink.Local == team && VcsLink.Index == leader && VcsLink.Assignment(team) != firstAssignment &&
            VcsLink.Controls(player, team), "F8 failed to reacquire the original passenger.");
        rejoined = true;
        step = 6;
    }
    void Update()
    {
        if (run == null || errors != 0 || completed || !NetworkManagerNuclearOption.IsLoaded || !MissionManager.IsRunning) return;
        try
        {
            if (!ready) { FindPair(); return; }
            if (step == 0)
            {
                if (run.Value < 1) return;
                fixedRoute = run.Value == 4;
                inherit = run.Value == 2 || fixedRoute;
                retake = run.Value == 3;
                VcsLink.Take(team, leader);
                step = 1;
                return;
            }
            bool handoff = retake && verified && !rejoined && !VcsLink.Local;
            uninterrupted &= (handoff || VcsLink.Local == team && VcsLink.Index == leader) && team.Members[leader] == original &&
                team.Vehicle.persistentID.Id == id && team.CommandOwner == owner && team.AliveCount == 6 &&
                carrier.persistentID.Id == transportId;
            Check(uninterrupted, "Control, identity or owner changed.");
            if (step == 1) { if (VcsMotor.Driver(original) != null && VcsView.Active) Board(); return; }
            if (team.Mode == SquadMode.Carried && VcsView.Seated && VcsView.Camera)
            {
                eyeRange = Vector3.Distance(VcsView.Camera.transform.position, carrier.transform.position);
                riding = team.CarrierId == transportId && GroundTransport.Passenger(carrier) == team &&
                    VcsMotor.Driver(original) == null && eyeRange < 5f;
                Check(riding, "Passenger identity or camera escaped the APC.");
                if (step == 2) Request();
            }
            if (step < 3) return;
            var at = carrier.transform.position.ToGlobalPosition();
            moved = Distance(start, at);
            remaining = Distance(target, at);
            actual = carrier.GetDestination();
            approach = Mathf.Max(approach, Distance(start, target) - remaining);
            if (retake && !rejoined) { Rejoin(); return; }
            if (retake && team.Mode == SquadMode.Carried && VcsJourney.Tracking &&
                VcsJourney.Carrier == carrier && Distance(VcsJourney.Point, target) < 5f) trackingAgain = true;
            if (team.Mode == SquadMode.Carried && VcsGroundTransport.PassengerPlan(team, out _, out var current))
                status = current;
            if (inherit)
            {
                Check(team.Mode == SquadMode.Carried, "An ordinary transit route triggered dismount.");
                if (observedNative)
                {
                    nativeProgress = nativeRange - Distance(at, alternate);
                    followedNative = Distance(actual, alternate) < 5f &&
                        VcsGroundTransport.PassengerPlan(team, out var live, out var phase) &&
                        phase == "EXISTING ROUTE" && Distance(live, alternate) < 5f;
                    if (followedNative && nativeProgress > 15f && Distance(at, nativeStart) > 15f && riding)
                    {
                        outcome = "Native AI retasked the driver. Passenger followed the changed route.";
                        completed = true;
                    }
                }
                else if (remaining < 12f && moved > 50f && carrier.rb.linearVelocity.sqrMagnitude < 1f)
                {
                    if (arrivedAt < 0) arrivedAt = Time.time;
                    originalStop = completed = Time.time - arrivedAt > 3f && riding;
                    if (completed) outcome = "Arrived at the original stop with the team still aboard.";
                }
                else arrivedAt = -1;
                return;
            }
            if (team.Mode == SquadMode.Deploying && !deployed)
            {
                exitDistance = remaining;
                Check(exitDistance <= 13f && moved > 50f && VcsMotor.Driver(original) == null,
                    "Deployment began away from the destination.");
                deployed = true;
            }
            bool foot = deployed && team.Mode == SquadMode.Ground && team.CarrierId == 0 && VcsMotor.Driver(original) != null &&
                VcsView.Active && !VcsView.Seated && GroundTransport.Passenger(carrier) == null && original.Hitbox.enabled &&
                !VcsGroundTransport.PassengerPlan(team, out _, out _);
            settled = foot ? settled+1 : 0;
            returned = completed = settled >= 12;
        }
        catch (Exception ex) { errors++; message = ex.Message; Logger.LogError(ex); }
    }
}
