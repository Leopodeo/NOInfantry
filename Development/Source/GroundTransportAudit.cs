using System.IO;
using System.Linq;
using UnityEngine;

namespace NOInfantry.Squads
{
    internal static class GroundTransportAudit
    {
        internal static void Record()
        {
            using (var report = File.CreateText(Path.Combine(BepInEx.Paths.GameRootPath, "ground-transport-audit.txt")))
            {
                foreach (var def in Encyclopedia.i.vehicles.Where(d => d != null && d.unitPrefab != null))
                {
                    report.WriteLine($"{def.jsonKey} | {def.unitName} | {def.vehicleType} | {def.typeIdentity} | {def.length:F2}/{def.width:F2}/{def.height:F2} | crew={def.manpower}");
                    string identity = $"{def.unitName} {def.description} {def.vehicleType}".ToLowerInvariant();
                    if (!new[] { "ifv", "apc", "infantry", "personnel", "troop" }.Any(identity.Contains)) continue;
                    report.WriteLine(def.description);
                    var root = def.unitPrefab.transform;
                    foreach (var t in root.GetComponentsInChildren<Transform>(true))
                    {
                        if (t.name.StartsWith("audio", System.StringComparison.OrdinalIgnoreCase)) continue;
                        var pos = root.InverseTransformPoint(t.position);
                        var components = string.Join(",", t.GetComponents<Component>().Select(c => c?.GetType().Name ?? "?"));
                        report.WriteLine($"  {t.name} parent={t.parent?.name} at={pos.ToString("F2")} {components}");
                    }
                }
            }
        }
    }
}
