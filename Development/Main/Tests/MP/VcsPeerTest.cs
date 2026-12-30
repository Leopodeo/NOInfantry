using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private NO Agentic loopback fixture. This DLL never goes in the player build.
// Both players begin parked at Sandrift. Replace only the device input sampler
// while controlling a soldier. Keep all entry and return-flight checks active.
[BepInPlugin("leo.vcs.peer", "VCS loopback test", "1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    static VcsPeerTest running;
    ConfigEntry<int> step;
    Squad squad;
    int lastStep, leader, second, errors, startAmmo, shots, displayed, reads, active, drivers;
    bool ready, server, denied, own, switched, sawRoute, held, changedOwner, multiple;
    bool parked,nonLeaderCommand;
    float appeared, began, yaw, walk, distance;
    ulong initialOwner;
    GlobalPosition start, origin;
    string reason = "";
    Harmony harmony;

    void Awake()
    {
        step = Config.Bind("Probe", "Step", 0, "One action per framework step.");
        if (!Environment.GetCommandLineArgs().Contains("-agentic")) return;
        running = this;
        harmony = new Harmony("leo.vcs.peer");
        harmony.Patch(AccessTools.Method(typeof(Vcs), "ReadInput"),
            prefix: new HarmonyMethod(typeof(VcsPeerTest), nameof(Sample)));
        harmony.Patch(AccessTools.Method("NoAgenticFramework.Plugin:Hardpoints"),
            postfix: new HarmonyMethod(typeof(VcsPeerTest), nameof(CountOnly)));
    }

    // Keep the mission loadout and stock spawner. Only trim optional mount
    // lists from the framework's oversized hardpoint-count reply.
    static void CountOnly(string type, Dictionary<string, object> __result)
    {
        if (type != "UtilityHelo1" || !__result.TryGetValue("sets", out var value) ||
            !(value is List<Dictionary<string, object>> rows)) return;
        foreach (var row in rows) row.Remove("mounts");
    }

    void OnDestroy()
    {
        harmony?.UnpatchSelf();
        running = null;
    }

    static bool Sample(ref VcsInput __result)
    {
        var q = running;
        if (!q || !q.ready || VcsLink.Local != q.squad) return true;
        q.reads++;
        float age = Time.unscaledTime - q.began;
        __result = new VcsInput {
            Yaw = q.yaw, Pitch = -28f,
            Y = !q.server && q.lastStep == 2 && age < 1.8f ? 1f : 0f,
            Aim = !q.server && q.lastStep == 3,
            Fire = !q.server && q.lastStep == 3 && VcsLink.Shots < 2 && age < 1.4f
        };
        return false;
    }

    public Dictionary<string, object> AgenticState() => new Dictionary<string, object> {
        { "follow", ready&&VcsFollow.Active(squad) }, { "memberCaller", nonLeaderCommand },
        { "ready", ready }, { "parked", parked }, { "host", server }, { "own", own }, { "active", active },
        { "drivers", drivers }, { "step", lastStep }, { "denied", denied }, { "leader", leader },
        { "second", second }, { "switched", switched }, { "walk", walk }, { "distance", distance },
        { "shots", shots }, { "loaded", displayed }, { "initial", startAmmo },
        { "consumed", startAmmo - displayed }, { "inputs", reads }, { "route", sawRoute }, { "held", held },
        { "changedOwner", changedOwner }, { "multiple", multiple }, { "errors", errors }, { "reason", reason }
    };

    void LateUpdate()
    {
        if (running != this || !MissionManager.IsRunning || !NetworkManagerNuclearOption.IsLoaded || errors != 0) return;
        try { Observe(); }
        catch (Exception ex) { reason = ex.GetBaseException().Message; errors++; Logger.LogError(ex); }
    }

    void Observe()
    {
        parked = GameManager.GetLocalPlayer<Player>(out var player) && player?.HQ != null &&
            player.Aircraft && !player.Aircraft.disabled && !player.Aircraft.HasEjected() &&
            player.Aircraft.IsLanded() && player.Aircraft.rb && player.Aircraft.rb.linearVelocity.sqrMagnitude <= 4f;
        if (!ready)
        {
            if (!parked) { reason="waiting for parked Ibis"; appeared=0; return; }
            if (!squad) squad = Squad.Live.FirstOrDefault(x => x && x.Initialized && x.Vehicle && SquadOwnership.CanCommand(x,player) &&
                x.Spec.Key=="RIFLE_SQUAD" && x.Mode == SquadMode.Ground && VcsRules.Leader(x)>=0);
            if(!squad){reason="no friendly rifle team among "+Squad.Live.Count;return;}
            reason="checking "+squad.Vehicle.persistentID.Id;
            server = squad.Server;
            if (appeared == 0f)
            {
                appeared = Time.unscaledTime;
                if (server) NavigationPolicy.Hold(squad);
            }
            if (Time.unscaledTime - appeared < 2f) return;
            leader = VcsRules.Leader(squad);
            second = -1;
            for (int i = 0; i < squad.Members.Length; i++)
                if (i != leader && VcsRules.Eligible(squad, i)) { second = i; break; }
            if (leader < 0 || second < 0) return;
            var m = squad.Members[leader];
            startAmmo = displayed = ((Gun)m.Weapon).GetAmmoLoaded();
            if (startAmmo < 3) return;
            start = m.Part.transform.position.ToGlobalPosition();
            origin = squad.transform.position.ToGlobalPosition();
            var delta = start - origin;
            yaw = Mathf.Atan2(delta.x, delta.z) * Mathf.Rad2Deg;
            initialOwner = squad.CommandOwner;
            ready = true; reason="";
        }

        if (lastStep != step.Value)
        {
            lastStep = step.Value;
            began = Time.unscaledTime;
            if (server && lastStep == 1)
            {
                bool occupied = VcsLink.Active(squad, leader) && VcsLink.Local == null;
                VcsLink.Take(squad, second);
                denied = occupied && VcsLink.Local == null && VcsLink.Active(squad, leader) &&
                    !VcsLink.Active(squad, second);
            }
            if (server && lastStep == 2 || !server && lastStep == 1) VcsLink.Take(squad, leader);
            if (!server && lastStep == 4) VcsLink.Take(squad, second);
            if (!server && lastStep == 5)
                MapOrderReceipt.Send(MapOrderReceipt.Route(MapOrderReceipt.NextId(), new[]{squad},
                    origin + Vector3.right * 48f, false));
            if (!server && lastStep == 6)
                MapOrderReceipt.Send(MapOrderReceipt.Ground(MapOrderReceipt.NextId(), 0, new[]{squad.Vehicle.persistentID.Id}));
            if (lastStep == 7) VcsLink.Release();
            if (!server && (lastStep==8||lastStep==9||lastStep==10||lastStep==11))
            {
                VcsFollow.Toggle(squad);
                if(lastStep==10)nonLeaderCommand=VcsLink.Local==squad&&VcsLink.Index==second&&
                    VcsLink.Active(squad,second)&&!VcsLink.Active(squad,leader);
            }
        }
        changedOwner |= squad.CommandOwner != initialOwner;
        active = drivers = 0;
        own = VcsLink.Local == squad;
        for (int i = 0; i < squad.Members.Length; i++)
        {
            if (VcsLink.Active(squad, i)) ++active;
            if (VcsMotor.Driver(squad.Members[i]) != null) ++drivers;
        }
        multiple |= active > 1 || drivers > 1;
        switched = VcsLink.Active(squad, second) && !VcsLink.Active(squad, leader);
        if (VcsLink.Active(squad, leader) && !switched)
        {
            var m = squad.Members[leader];
            var travel = m.Part.transform.position.ToGlobalPosition() - start;
            walk = Mathf.Max(walk, new Vector2(travel.x, travel.z).magnitude);
            if (server || own)
            {
                shots = Mathf.Max(shots, server ? VcsMotor.Driver(m)?.Shots ?? 0 : VcsLink.Shots);
                displayed = server ? ((Gun)m.Weapon).GetAmmoLoaded() : VcsLink.Ammo;
            }
        }
        var route = MapRoutes.Pending(squad);
        var moved = squad.transform.position.ToGlobalPosition() - origin;
        distance = new Vector2(moved.x, moved.z).magnitude;
        if (route.Length > 0 && switched && squad.ManualDestination) sawRoute = true;
        held = sawRoute && switched && !squad.ManualDestination && !squad.AutonomousObjectives &&
            !(server ? squad.HasDestination : squad.RemoteHasDestination) && route.Length == 0;
    }
}

