using System;
using System.IO;
using System.Linq;
using Cysharp.Threading.Tasks;
using HarmonyLib;
using UnityEngine;
using Random=UnityEngine.Random;

namespace NOInfantry.Squads
{
    // Private QA only. Verify the actual game callbacks, including unit HP,
    // movement and serialization, rather than only sampling the damage formula.
    internal static class UrbanLossChecks
    {
        private static void Check(bool ok,string reason)
        {
            if(!ok)throw new InvalidOperationException("Building loss: "+reason);
        }

        internal static void Curve(string report)
        {
            foreach(var part in new[]{.01f,.10f,.25f,.50f,.9f})
            {
                int n=0;
                for(int i=0;i<1000;i++)
                {
                    float d=UrbanBuildingHits.Injury(part,(i+.5f)/1000f);
                    if(d==0)continue;
                    n++;
                    Check(Mathf.Abs(d-Mathf.Min(75f,part*100f))<.001f,"incorrect standing hit");
                }
                Check(n==Mathf.RoundToInt(part*1000f),"incorrect standing risk");
            }
            Check(UrbanBuildingHits.Injury(float.NaN,0f)==0f&&UrbanBuildingHits.Injury(0f,0f)==0f&&
                UrbanBuildingHits.Injury(-.4f,0f)==0f,"zero loss affected troops");
            int full=0,light=0,wounded=0;
            for(int i=0;i<3000;i++)
            {
                float loss=UrbanBuildingHits.CollapseDamage((i+.5f)/3000f);
                if(100f>loss)full++;
                if(90f>loss)light++;
                if(75f>loss)wounded++;
            }
            Check(full==1000&&light==600&&wounded==0,"collapse risk changed");
            File.AppendAllText(report,"PASS: deterministic risk curves at 1%, 10%, 25%, 50%, 90% building loss and 100/90/75 occupant HP.\n");
        }

        internal static float BeforeArrival(MapBuilding building,string report)
        {
            Check(!UrbanShelter.HasReservation(building),"previous reservation persisted");
            float initial=F.Get<float>(building,"hitPoints");
            Check(initial>0f,"missing building health");
            building.TakeDamage(0f,0f,0f,0f,initial*.15f,PersistentID.None);
            Check(Mathf.Abs(F.Get<float>(building,"hitPoints")-.85f*initial)<.01f,"initial damage not registered");
            File.AppendAllText(report,$"PASS: building lost 15% of its {initial:F1} HP before the new squad entered.\n");
            return initial;
        }

        internal static void Standing(Squad s,string report,float initial)
        {
            var building=s.ShelterBuilding;
            var armor=building.GetArmorProperties();
            Check(Mathf.Abs(F.Get<float>(building,"hitPoints")-.85f*initial)<.01f,"building health changed while entering");
            int hurt=0;
            var state=Random.state;
            try
            {
                Random.InitState(63095);
                // Repeated fractions are measured against the intact building,
                // even after earlier hits have reduced the remaining health.
                // Feed the native armor calculation with controlled inputs on
                // different channels. Only the resulting HP change should matter.
                foreach(var (kind,loss) in new[]{("pierce",0f),("pierce",.01f),("blast",.1f),("blast",.25f),("impact",.25f)})
                {
                    var before=s.Members.Select(m=>m.Part.hitPoints).ToArray();
                    float start=F.Get<float>(building,"hitPoints");
                    float amount=initial*loss;
                    float pierce=kind=="pierce"?armor.pierceArmor+amount*Mathf.Max(.01f,armor.pierceTolerance):0f;
                    float blast=kind=="blast"?armor.blastArmor+amount*Mathf.Max(.01f,armor.blastTolerance):0f;
                    building.TakeDamage(pierce,blast,1f,0f,kind=="impact"?amount:0f,PersistentID.None);
                    Check(Mathf.Abs(start-F.Get<float>(building,"hitPoints")-initial*loss)<.01f,"game building HP mismatch");
                    int hits=0;
                    for(int i=0;i<before.Length;i++)
                    {
                        float damage=before[i]-s.Members[i].Part.hitPoints;
                        if(damage==0f)continue;
                        Check(UrbanShelter.Inside(s,i)&&loss>0f&&Mathf.Abs(damage-loss*100f)<.01f,
                            $"wrong damage {damage:F3} from {loss:P1} for member {i}");
                        hits++;
                    }
                    File.AppendAllText(report,$"Standing source={kind} loss={100*loss:F0}% people hurt={hits} damage per hit={100*loss:F1}\n");
                    hurt+=hits;
                }
            }
            finally{Random.state=state;}
            Check(hurt>0&&s.ShelterBuilding==building&&s.AliveCount==s.Members.Length,"no standing injuries or premature eviction");
            File.AppendAllText(report,"PASS: native nonfatal hits use original building HP. Outdoor members unchanged.\n");
        }

        internal static async UniTask Wounded(Squad s,string report)
        {
            var building=s.ShelterBuilding;
            foreach(var m in s.Members)m.Part.hitPoints=55f;
            building.TakeDamage(0f,0f,0f,0f,F.Get<float>(building,"hitPoints")+1f,PersistentID.None);
            Check(s.Members.All(m=>m.Part.hitPoints<=0f&&m.Model.Dead&&!m.Hitbox.enabled)&&
                s.Vehicle.disabled&&s.AliveCount==0&&s.ShelterSlots==null&&s.ShelterWindows==null&&
                s.Passage==null&&!UrbanShelter.HasReservation(building),"a dead garrison retained units or reservations");
            await UniTask.Delay(900);
            Check(!UrbanShelter.HasReservation(building),"destroyed building occupied after wipe");
            File.AppendAllText(report,"PASS: all eight wounded occupants lost, native squad disabled, hitboxes off, reservation clear.\n");
        }

        internal static async UniTask Crossing(Squad s,string report)
        {
            UrbanShelter.Exit(s);
            float limit=Time.time+4;
            while(s.Passage!=null&&Time.time<limit)
            {
                await UniTask.Yield(PlayerLoopTiming.LastFixedUpdate);
                var passage=s.Passage;
                if(passage==null)break;
                // This is the ordinary exit through the original frontage.
                int count=s.Members.Count(m=>Vector3.Dot(m.Part.transform.position-passage.Center.ToLocalPosition(),
                    passage.Windows.Outward)<-.01f);
                if(count<=0||count>=s.Members.Length||s.Members.Any(m=>Mathf.Abs(Vector3.Dot(
                    m.Part.transform.position-passage.Center.ToLocalPosition(),passage.Windows.Outward))<.01f))continue;
                Check(count==Enumerable.Range(0,s.Members.Length).Count(i=>UrbanShelter.UnderRoof(s,i)),
                    "exit-plane mismatch");
                await Collapse(s,report,false,true);
                return;
            }
            throw new InvalidOperationException("No split doorway crossing observed");
        }

        internal static async UniTask Collapse(Squad s,string report,bool full,bool direct=false)
        {
            var building=s.ShelterBuilding??s.Passage?.Building;
            Check(building&&UrbanShelter.HasReservation(building),"no occupied building");
            bool[] inside=Enumerable.Range(0,s.Members.Length).Select(i=>UrbanShelter.UnderRoof(s,i)).ToArray();
            int risk=inside.Count(x=>x);
            Check(risk>0&&(full?risk==s.Members.Length:risk<s.Members.Length),"unexpected occupancy");
            var roster=s.Members.Select(m=>m.Part).ToArray();
            var feet=roster.Select(p=>p.transform.position).ToArray();
            var id=s.Vehicle.persistentID;
            int wounded=Array.FindIndex(inside,v=>v);
            roster[wounded].hitPoints=Mathf.Min(roster[wounded].hitPoints,74f);
            var before=roster.Select(p=>p.hitPoints).ToArray();
            var state=Random.state;
            try
            {
                Random.InitState(29401);
                if(direct)AccessTools.Method(typeof(MapBuilding),"Destruct").Invoke(building,null);
                else building.TakeDamage(0,0,0,0,F.Get<float>(building,"hitPoints")+1f,PersistentID.None);
            }
            finally{Random.state=state;}
            Check(!UrbanShelter.HasReservation(building)&&s.ShelterBuilding==null&&s.ShelterSlots==null&&
                s.ShelterWindows==null&&s.ShelterInsideMask==0&&s.Passage==null&&id==s.Vehicle.persistentID&&
                roster.SequenceEqual(s.Members.Select(m=>m.Part)),"reservation or roster incorrect after destruction");
            int survivors=0;
            var remaining=roster.Select(p=>p.hitPoints).ToArray();
            for(int i=0;i<roster.Length;i++)
            {
                float hp=remaining[i];
                if(inside[i])
                {
                    Check(hp<=0||before[i]-hp>=74.99f,$"insufficient damage for member {i}: {before[i]} to {hp}");
                    if(hp>0)survivors++;
                }
                else Check(hp==before[i],"outdoor member injured");
                if(hp>0)Check(Vector3.Distance(feet[i],roster[i].transform.position)<.01f,"survivor displaced");
            }
            Check(remaining[wounded]<=0&&(!full||survivors>0),"wound or survival check failed "+string.Join(",",remaining));
            // A repeated callback must not apply a second hit.
            UrbanBuildingHits.Collapse(building,-1f);
            Check(remaining.SequenceEqual(roster.Select(p=>p.hitPoints)),"collapse applied twice");
            await UniTask.Yield(PlayerLoopTiming.LastFixedUpdate);
            var packet=SquadState.Capture(s);
            Check(packet.ShelterInsideMask==0&&packet.ShelterSlots==null&&
                Enumerable.Range(0,roster.Length).All(i=>Mathf.Abs(packet.Health[i]/100f-Mathf.Max(0f,remaining[i]))<.011f),
                "health or shelter snapshot after destruction");
            File.AppendAllText(report,$"PASS: collapse inside={risk}, indoor survivors={survivors}, outside safe={roster.Length-risk}, no displaced survivors. Wounded member lost. Cleared once and checked snapshot.\n");
        }
    }
}
