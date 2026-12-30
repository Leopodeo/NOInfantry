using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using BepInEx;
using BepInEx.Configuration;
using HarmonyLib;
using NuclearOption.Networking;
using UnityEngine;

// Test-only. The baseline observes the collision without calling AddComponent
// on an occupied object. Only the VCS lane attempts the same-frame wing break.
[BepInPlugin(Guid, "VCS aircraft body handoff proof", "1.0.0")]
public sealed class VcsPeerTest : BaseUnityPlugin
{
    const string Guid = "leo.vcs.aerohandoff";
    static VcsPeerTest live;
    ConfigEntry<int> step;
    Aircraft plane;
    AeroPart wing, child, control;
    Rigidbody oldWing, oldChild, oldControl;
    int phase, begin, applied, updated, controlApplied, detached, errors, jobErrors;
    string reason = "", names = "", hierarchy = "";
    bool baseline, ready, collision, immediate, restored, ordinary;

    public Dictionary<string, object> AgenticState() => new Dictionary<string, object> {
        {"ready", ready}, {"phase", phase}, {"baseline", baseline}, {"parts", names}, {"tree", hierarchy},
        {"collision", collision}, {"deferred", immediate}, {"restored", restored}, {"ordinary", ordinary},
        {"detached", detached}, {"updated", updated}, {"applied", applied}, {"controlApplied", controlApplied},
        {"errors", errors}, {"jobErrors", jobErrors}, {"reason", reason}
    };

    void Awake()
    {
        if (!Environment.GetCommandLineArgs().Contains("-agentic")) return;
        live = this;
        step = Config.Bind("Probe", "Step", 0, "1: production handoff, 2: observe only and run the native control");
        var watch = new Harmony(Guid);
        watch.Patch(AccessTools.Method(typeof(AeroPart), nameof(AeroPart.UpdateJobFields)),
            postfix: new HarmonyMethod(typeof(VcsPeerTest), nameof(Updated)));
        watch.Patch(AccessTools.Method(typeof(AeroPart), nameof(AeroPart.ApplyJobFields)),
            postfix: new HarmonyMethod(typeof(VcsPeerTest), nameof(Applied)));
        Application.logMessageReceived += Observe;
    }

    void OnDestroy()
    {
        Application.logMessageReceived -= Observe;
        if (live == this) live = null;
    }

    static void Updated(AeroPart __instance)
    {
        if (live != null && live.phase >= 2 && live.child == __instance) live.updated++;
    }
    static void Applied(AeroPart __instance)
    {
        if (live == null || live.phase < 2) return;
        if (live.child == __instance) live.applied++;
        if (live.control == __instance) live.controlApplied++;
    }
    void Observe(string message, string stack, LogType type)
    {
        if (phase > 0 && (type == LogType.Exception || type == LogType.Error) &&
           (stack.Contains("AeroPart") || message.Contains("AeroPart") ||
            message.Contains("Can't add component 'Rigidbody'"))) jobErrors++;
    }
    static void Require(bool good, string why)
    {
        if (!good) throw new InvalidOperationException(why);
    }

    static readonly FieldInfo Attachment = AccessTools.Field(typeof(UnitPart), "attachInfo");
    static readonly FieldInfo Parent = AccessTools.Field(Attachment.FieldType, "ParentPart");
    static readonly FieldInfo Valid = AccessTools.Field(Attachment.FieldType, "Valid");
    static UnitPart Up(UnitPart p)
    {
        var info = Attachment.GetValue(p);
        return (bool)Valid.GetValue(info) ? Parent.GetValue(info) as UnitPart : null;
    }
    static bool Below(UnitPart p, UnitPart root)
    {
        for (int i = 0; i < 32 && p; ++i)
        {
            if (p == root) return true;
            p = Up(p);
        }
        return false;
    }
    static bool Independent(AeroPart p) =>
        p && !p.IsDetached() && p.mass > 0f && Up(p) && !p.HasSimplePhysics() &&
        p.rb && p.rb.gameObject == p.gameObject && p.GetComponent<Rigidbody>() == p.rb;
    static bool Rebuilt(AeroPart p, Rigidbody previous) =>
        !previous && p && p.IsDetached() && p.rb && p.rb.gameObject == p.gameObject &&
        p.GetComponents<Rigidbody>().Length == 1 && p.GetComponent<Rigidbody>() == p.rb;
    bool Occupied(AeroPart p, Rigidbody old) =>
        p.HasSimplePhysics() && p.rb == plane.rb && old && old != plane.rb && p.GetComponent<Rigidbody>() == old;

    void Choose()
    {
        var parts = plane.GetAllParts().OfType<AeroPart>().Where(p => p).ToArray();
        hierarchy = string.Join(" ", parts.Select(p => p.name + ">" + (Up(p)?.name ?? "-") +
            (Independent(p) ? "*" : "")));
        foreach (var p in parts.Where(Independent)
            .OrderByDescending(x => x.name.Equals("pylon_L", StringComparison.OrdinalIgnoreCase) ? 2 :
                x.name.ToLowerInvariant().Contains("pylon") ? 1 : 0))
        {
            if (!(Up(p) is AeroPart root) || !Independent(root)) continue;
            var other = parts.Where(q => Independent(q) && !Below(q, root) && !Below(root, q))
                .OrderByDescending(q => q.name.ToLowerInvariant().Contains("pylon")).FirstOrDefault();
            if (!other) continue;
            wing = root;
            child = p;
            control = other;
            names = plane.name + " / " + wing.name + " -> " + child.name + " / " + control.name;
            return;
        }
        throw new InvalidOperationException("No independent nested wing and separate control. " + hierarchy);
    }

    void Break(AeroPart p) => p.Break(plane.rb.GetPointVelocity(p.transform.position),
        p.transform.position - plane.transform.position);

    void Begin()
    {
        baseline = step.Value == 2;
        Require(baseline || BepInEx.Bootstrap.Chainloader.PluginInfos.ContainsKey("leo.vcs.infantry"),
            "The same-frame lane requires the candidate VCS plugin.");
        Choose();
        oldWing = wing.rb;
        oldChild = child.rb;
        oldControl = control.rb;
        wing.OnDetach += _ => detached++;
        begin = Time.frameCount;
        phase = 1;
        plane.SetSimplePhysics();
        collision = Occupied(wing, oldWing) && Occupied(child, oldChild) && Occupied(control, oldControl);
        Require(collision, "Did not observe all three live local bodies awaiting destruction: " + names);
        if (!baseline)
        {
            Break(wing);
            immediate = !wing.IsDetached() && !child.IsDetached() && detached == 0 &&
                        wing.rb == plane.rb && child.rb == plane.rb;
            Require(immediate, "Native damage split did not defer while these components were occupied.");
        }
    }

    void Update()
    {
        if (step == null || errors != 0 || phase == 3 || !MissionManager.IsRunning || !NetworkManagerNuclearOption.IsLoaded) return;
        try
        {
            if (phase == 0)
            {
                if (!GameManager.GetLocalPlayer<Player>(out var player) || !player.Aircraft || !player.Aircraft.rb) return;
                plane = player.Aircraft;
                ready = plane.GetAllParts().OfType<AeroPart>().Count(Independent) >= 3;
                if (ready && step.Value > 0) Begin();
                return;
            }
            if (phase == 1 && Time.frameCount > begin)
            {
                Require(!oldWing && !oldChild && !oldControl, "Unity did not retire the previous components.");
                if (baseline) Break(wing);
                restored = detached == 1 && Rebuilt(wing, oldWing) && Rebuilt(child, oldChild);
                Require(restored, "Wing or child did not regain an independent, single body after destruction: " + names);
                Require(control.HasSimplePhysics() && control.rb == plane.rb && !control.GetComponent<Rigidbody>(),
                    "The control part did not remain merged until the late break.");
                Break(control);
                ordinary = Rebuilt(control, oldControl);
                Require(ordinary, "Ordinary late break did not complete synchronously.");
                phase = 2;
                return;
            }
            if (phase == 2 && updated >= 3 && applied >= 3 && controlApplied >= 3)
            {
                Require(jobErrors == 0 && detached == 1 && Rebuilt(wing, oldWing) && Rebuilt(child, oldChild)
                    && Rebuilt(control, oldControl), "Fault or changed body during subsequent physics jobs.");
                phase = 3;
            }
        }
        catch (Exception ex) { errors++; reason = ex.Message; Logger.LogError(ex); }
    }
}
