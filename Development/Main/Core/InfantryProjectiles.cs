using System;
using System.Linq;
using HarmonyLib;
using Mirage;
using UnityEngine;
namespace NOInfantry.Squads
{
    internal static class InfantryProjectiles
    {
        internal static MissileDefinition GreenPack;
        internal static MissileDefinition Rocket,LightRocket,Mortar,HeavyMortar,Charge,CannonShell,HowitzerShell;
        internal static bool IndirectShell(UnitDefinition definition)=>definition!=null&&(definition==Crockett.Round||definition==Mortar||definition==HeavyMortar||definition==CannonShell||definition==HowitzerShell);
        internal static void Build(Encyclopedia e)
        {
            if(Rocket!=null){foreach(var d in new[]{Crockett.Round,GreenPack,Rocket,LightRocket,Mortar,HeavyMortar,Charge,CannonShell,HowitzerShell})if(d!=null&&!e.missiles.Contains(d))e.missiles.Add(d);return;}
            var rocket=e.missiles.FirstOrDefault(d=>d.jsonKey=="Rocket1");
            var shell=e.missiles.FirstOrDefault(d=>d.jsonKey=="Shell_155mm_guided");
            if(rocket==null||shell==null)throw new InvalidOperationException("Native rocket / guided artillery shell definition unavailable.");
            Rocket=Clone(e,rocket,"RPG",1280198340,4.5f,.47f);
            LightRocket=Clone(e,rocket,"LIGHT_RPG",1280198344,2f,.36f);
            SetupRocket(Rocket,2.5f,800f);
            SetupRocket(LightRocket,1.25f,450f);
            Mortar=Clone(e,shell,"81MM_GUIDED",1280198341,3.5f,.60f);
            HeavyMortar=Clone(e,shell,"120MM_GUIDED",1280198342,14f,.82f);
            Charge=Clone(e,shell,"DEMO",1280198343,6f,1f);
            Charge.unitName=Charge.bogeyName=Charge.code="Planted demolition charge";
            Charge.visibleRange=20f;Charge.radarSize=0;
            var planted=Charge.unitPrefab.GetComponent<Missile>();
            foreach(var seeker in planted.GetComponents<MissileSeeker>())UnityEngine.Object.DestroyImmediate(seeker);
            F.Set(planted,"seeker",planted.gameObject.AddComponent<DemolitionFuse>());
            var auger=e.missiles.FirstOrDefault(d=>d.jsonKey=="bomb_penetrator1"||(d.unitName??"").IndexOf("Auger",StringComparison.OrdinalIgnoreCase)>=0);
            var nativeAuger=auger?.unitPrefab?.GetComponent<Missile>()??e.weaponMounts.FirstOrDefault(m=>m?.info!=null&&(m.info.weaponName??"").IndexOf("Auger",StringComparison.OrdinalIgnoreCase)>=0)?.info.weaponPrefab?.GetComponent<Missile>();
            if(nativeAuger==null)throw new InvalidOperationException("Native GPO-2P Auger damage donor missing.");
            // Copy explosive power only. Keep the artillery-shell warhead FX,
            // not the Auger's weapon/body/effect assets or penetration sequence.
            F.Set(planted,"blastYield",nativeAuger.GetYield());F.Set(planted,"pierceDamage",nativeAuger.GetPierce());
            DemolitionBlastEffects.Build(planted,nativeAuger);
            foreach(var renderer in planted.GetComponentsInChildren<Renderer>(true))renderer.enabled=false;
            ModelAssets.MeshObject("Charge case",planted.transform,Vector3.zero,
                ModelAssets.Get("infantry charge case",SupportEquipmentModels.ChargeCase));
            // Separate replicated game definition. The ordinary charge template keeps its compact effect.
            GreenPack=Clone(e,Charge,"GREEN_LIGHT",1280198359,Charge.mass,1f);
            GreenPack.unitName=GreenPack.bogeyName=GreenPack.code="Green Light SADM";
            GreenPack.description="Single-use nuclear demolition pack. Requires strategic escalation.";
            var pack=GreenPack.unitPrefab.GetComponent<Missile>();
            var packInfo=pack.GetWeaponInfo();
            packInfo.name=packInfo.weaponName=GreenPack.unitName;
            packInfo.shortName="GL-PACK";
            Crockett.Build(e,Clone(e,shell,"DAVY",1280198360,3.5f,1f),pack);
            MortarBombVisual.Attach(Mortar,false,.60f);MortarBombVisual.Attach(HeavyMortar,true,.82f);
            foreach(var d in new[]{Mortar,HeavyMortar})
            {var m=d.unitPrefab.GetComponent<Missile>();ObservedShell.Setup(m,2f);F.Set(m,"finArea",d==Mortar?.0035f:.014f);F.Set(m,"blastYield",(d==Mortar?3.5f:7f)*Plugin.MortarBlastMultiplier.Value);F.Set(m,"pierceDamage",(d==Mortar?400f:800f)*Plugin.MortarBlastMultiplier.Value);}
            // Separate gun-fired artillery round. Keep the native artillery
            // model/contact fuse/impact effects; never install MortarBombVisual.
            CannonShell=Clone(e,shell,"120MM_ARTILLERY",1280198346,15.5f,120f/155f);
            CannonShell.unitName=CannonShell.bogeyName=CannonShell.code="120 mm Gun Artillery Shell";
            CannonShell.description="Gun-fired120mm AT/artillery shell using native artillery collision, impact fuse and effects.";
            var artillery=CannonShell.unitPrefab.GetComponent<Missile>();var artilleryInfo=artillery.GetWeaponInfo();
            artilleryInfo.name=artilleryInfo.weaponName=CannonShell.unitName;artilleryInfo.shortName="120AT";artilleryInfo.muzzleVelocity=SupportTeams.CannonSpeed;artilleryInfo.maxSpeed=SupportTeams.CannonSpeed;artilleryInfo.gravMult=1;artilleryInfo.dragCoef=0;
            // Preserve native control surfaces on the 120 mm shell. The gun
            // still uses the same shell flight model as the firing solution.
            F.Set(artillery,"dragCurve",AnimationCurve.Constant(-180,180,0));ObservedShell.Setup(artillery,1f);
            F.Set(artillery,"blastYield",7f*Plugin.MortarBlastMultiplier.Value);F.Set(artillery,"pierceDamage",800f*Plugin.MortarBlastMultiplier.Value);
            HowitzerShell=Clone(e,shell,"155MM_HOWITZER",1280198347,43.5f,1f);HowitzerShell.unitName=HowitzerShell.bogeyName=HowitzerShell.code="155 mm Guided Howitzer Shell";HowitzerShell.description="Custom155mm guided HE artillery shell:43.5kg, native seeker, collision and impact effects.";
            var howitzer=HowitzerShell.unitPrefab.GetComponent<Missile>();var hi=howitzer.GetWeaponInfo();hi.name=hi.weaponName=HowitzerShell.unitName;hi.shortName="155AT";hi.muzzleVelocity=hi.maxSpeed=FieldHowitzer.Velocity;hi.gravMult=1;hi.dragCoef=0;hi.blastDamage=32;hi.pierceDamage=2400;F.Set(howitzer,"blastYield",16f*Plugin.MortarBlastMultiplier.Value);F.Set(howitzer,"pierceDamage",1200f*Plugin.MortarBlastMultiplier.Value);ObservedShell.Setup(howitzer,2f);

        }
        private static void SetupRocket(MissileDefinition definition,float blast,float pierce)
        {
            var missile=definition.unitPrefab.GetComponent<Missile>();
            foreach(var seeker in missile.GetComponents<MissileSeeker>())
                UnityEngine.Object.DestroyImmediate(seeker);
            missile.gameObject.AddComponent<RPGFlight>();
            RPGPresentation.Build(definition);
            F.Set(missile,"finArea",0f);
            F.Set(missile,"torque",0f);
            F.Set(missile,"dragCurve",AnimationCurve.Constant(-180,180,0));
            F.Set(missile,"liftCurve",AnimationCurve.Constant(-180,180,0));
            F.Set(missile,"blastYield",blast);
            F.Set(missile,"pierceDamage",pierce);
        }

        private static MissileDefinition Clone(Encyclopedia e,MissileDefinition seed,string suffix,int hash,float mass,float scale)
        {
            var d=UnityEngine.Object.Instantiate(seed);d.name=d.jsonKey="LEO_INF_PROJECTILE_"+suffix;
            bool light=suffix=="LIGHT_RPG";
            bool rocket=light || suffix=="RPG";
            float dollars=light ? 260f : rocket ? 400f : suffix=="81MM_GUIDED" ? 100f : 450f;
            d.value=Economy.Dollars(dollars);
            d.unitName=d.bogeyName=d.code=light ? "Paratrooper Light RPG Rocket" : rocket ? "Infantry RPG Rocket" :
                suffix=="81MM_GUIDED" ? "81 mm Guided Mortar Shell" : "120 mm Guided Mortar Shell";
            d.mass=mass;
            d.unitPrefab=UnityEngine.Object.Instantiate(seed.unitPrefab,Catalog.Templates.transform,false);
            d.unitPrefab.name=d.jsonKey;d.unitPrefab.transform.localScale*=scale;
            var m=d.unitPrefab.GetComponent<Missile>();m.definition=d;F.Set(m,"mass",mass);d.unitPrefab.GetComponentInChildren<Rigidbody>(true).mass=mass;
            var nativeInfo=m.GetWeaponInfo();
            if(nativeInfo!=null)
            {
                var info=UnityEngine.Object.Instantiate(nativeInfo);info.name=info.weaponName=d.unitName;
                info.shortName=light ? "L-AT" : rocket ? "RPG" : suffix=="81MM_GUIDED" ? "81mm" : "120mm";
                info.massPerRound=mass;info.costPerRound=Economy.Dollars(dollars);
                info.muzzleVelocity=rocket?230f:MortarBallistics.MaximumSpeed(suffix!="81MM_GUIDED");info.maxSpeed=info.muzzleVelocity;
                info.blastDamage=rocket?(light?1.25f:2.5f):(suffix=="81MM_GUIDED"?3.5f:7f)*Plugin.MortarBlastMultiplier.Value;
                info.pierceDamage=rocket?(light?450f:800f):(suffix=="81MM_GUIDED"?400f:800f)*Plugin.MortarBlastMultiplier.Value;
                F.Set(m,"info",info);
            }
            d.unitPrefab.GetComponent<NetworkIdentity>().PrefabHash=hash;
            e.missiles.Add(d);return d;
        }
        internal static bool IsLightRocket(WeaponInfo info)=>info!=null && info.shortName=="L-AT";
        internal static bool IsRocket(WeaponInfo info)=>IsLightRocket(info) ||
            info!=null && info.shortName=="RPG" && info.weaponName=="Infantry RPG-600";
    }

    [HarmonyPatch(typeof(InertialSeekerShell),"Initialize")]
    internal static class InfantryMortarTargetVelocity
    {
        private static void Postfix(InertialSeekerShell __instance,Unit __0)
        {
            var round=__instance.GetComponent<Missile>();
            if(round==null||!InfantryProjectiles.IndirectShell(round.definition))return;
            if(round.definition==InfantryProjectiles.CannonShell)
                CannonRules.ConfigureFlight(round,__instance,__0);
            if(!__0)return;
            // Retain native seeker/known position. Supply the same measured
            // target motion used at launch when a kinematic target reports zero.
            F.Set(__instance,"knownVel",MortarFireControl.EstimatedTargetVelocity(__0));
        }
    }

    [HarmonyPatch(typeof(InertialSeekerShell),"UpdateTargetPosition")]
    internal static class InfantryMortarDatalinkVelocity
    {
        private static void Postfix(InertialSeekerShell __instance)
        {
            var round=__instance.GetComponent<Missile>();
            if(round==null||!InfantryProjectiles.IndirectShell(round.definition)||!F.Get<bool>(__instance,"useDatalink"))return;
            var target=F.Get<Unit>(__instance,"targetUnit");var hq=round.HQ.Value as FactionHQ;
            // Exactly the native datalink knowledge gate. Do not keep measuring
            // a lost contact or reveal a target the faction no longer tracks.
            if(target!=null&&hq!=null&&hq.IsTargetBeingTracked(target))F.Set(__instance,"knownVel",MortarFireControl.EstimatedTargetVelocity(target));
        }
    }

    [HarmonyPatch(typeof(Gun),"FixedUpdate")]
    internal static class QueuedLauncherSafety
    {
        private static void Prefix(Gun __instance)
        {
            if(CannonRules.IsGun(__instance))
            {
                if(F.Get<int>(__instance,"ticksSinceTriggerPull")<2&&__instance.attachedUnit&&
                   __instance.attachedUnit.IsServer&&__instance.attachedUnit.TryGetComponent<Squad>(out var owner))
                {
                    var crew=CannonRules.Crew(owner);
                    if(!CannonRules.AllowedNow(owner,crew)||!owner.CanFire(__instance))CombatSafety.ReleaseTrigger(__instance);
                }
                return;
            }
            if(!InfantryProjectiles.IsRocket(__instance.info)&&__instance.info?.shortName!="40mm")return;
            if(F.Get<int>(__instance,"ticksSinceTriggerPull")>=2||__instance.GetAmmoLoaded()==0)return;
            float queued=F.Get<float>(__instance,"queuedBullets");
            float interval=F.Get<float>(__instance,"fireInterval");
            if(interval>0&&queued+Time.fixedDeltaTime/interval<1f&&
                Time.timeSinceLevelLoad-F.Get<float>(__instance,"lastFired")<=interval)return;

            var member=InfantryTurretIndex.Shooter(__instance);
            if(member==null||member.Secondary!=__instance)return;
            var squad=member.Owner;
            if(squad==null)return;
            var target=F.Get<Unit>(__instance,"currentTarget");
            if(UrbanShelter.Inside(squad,member.RuntimeIndex))
            {
                if(squad.ShelterWindows?.AllowQueued(squad,member,__instance,target)!=true)
                    CombatSafety.ReleaseTrigger(__instance);
                return;
            }
            if(target==null||member.SecondaryTurret.GetTarget()!=target||!squad.CanFire(__instance))
                CombatSafety.ReleaseTrigger(__instance);
        }
    }

    // Native Gun.Fire defers emission until FixedUpdate. Resolve the launch
    // vector at the actual emission point, after native turret updates, rather
    // than leaving a world rotation on a moving child muzzle between frames.
    [HarmonyPatch(typeof(Gun),"SpawnBullet")]
    internal static class InfantryLaunchAlignment
    {
        private static void Prefix(Gun __instance)
        {
            bool rocket=InfantryProjectiles.IsRocket(__instance.info);
            bool grenade=__instance.info!=null&&__instance.info.shortName=="40mm";
            var shooter=InfantryTurretIndex.Shooter(__instance);
            var s=shooter?.Owner;
            if(s==null||!rocket&&!grenade&&(shooter.Role!=Role.Mortar||shooter.Weapon!=__instance))return;
            var target=F.Get<Unit>(__instance,"currentTarget");
            GlobalPosition point=default(GlobalPosition);bool pointMission=!rocket&&!grenade&&MortarOrders.TryPoint(s,out point);
            if(target==null&&!pointMission)return;
            var muzzles=F.Get<Transform[]>(__instance,"muzzles");if(muzzles==null||muzzles.Length==0)return;
            Vector3 aim;var muzzle=muzzles[0];
            float shotSpeed=__instance.info.muzzleVelocity;
            F.Set(__instance,"muzzleVelocity",shotSpeed);
            bool solved=rocket?RocketFireControl.DirectLead(RocketFireControl.TargetPoint(target)-muzzle.position,MortarFireControl.EstimatedTargetVelocity(target),__instance.info.muzzleVelocity,out aim):
                grenade?ParatrooperKits.GrenadeAim(__instance,target,muzzle.position,out aim):pointMission?MortarTrajectory.Try(__instance,point,Vector3.zero,null,out shotSpeed,out aim):MortarTrajectory.Try(__instance,target,out shotSpeed,out aim);
            if(solved){SupportTeams.PlaceCannonMuzzle(__instance,aim);
                if(SupportTeams.Cannon(__instance.info)){for(int i=0;i<2;i++){bool refined=pointMission?MortarTrajectory.Try(__instance,point,Vector3.zero,null,out shotSpeed,out aim):MortarTrajectory.Try(__instance,target,out shotSpeed,out aim);if(refined)SupportTeams.PlaceCannonMuzzle(__instance,aim);}}
                if(!rocket&&!grenade&&F.Get<MissileDefinition>(__instance,"guidedProjectile")!=null)
                {
                    // Unity advances Rigidbody velocity before position. Add
                    // native shell startup plus half an integration tick to the solved arc;
                    // otherwise the gun undershoots vertically(~12m at30km).
                    var launch=aim*shotSpeed+Vector3.up*(1.5f*9.81f*__instance.info.gravMult*Time.fixedDeltaTime);
                    shotSpeed=launch.magnitude;aim=launch.normalized;SupportTeams.PlaceCannonMuzzle(__instance,aim);
                }
                F.Set(__instance,"muzzleVelocity",shotSpeed);muzzle.rotation=Quaternion.LookRotation(aim);}
            // An RPG has no target-following behavior, including native fusing.
            if(rocket)F.Set(__instance,"proximityFuseTarget",null);
        }
    }
}


namespace NOInfantry.Squads
{
    // Use the game's per-shell error sample. Scatter returns when an
    // observer leaves, without disturbing another player's designation.
    [HarmonyPatch(typeof(InertialSeekerShell),"SlowChecks")]
    internal static class ObservedShell
    {
        internal static void Setup(Missile round,float spread)
        {
            var seeker=round.GetComponent<InertialSeekerShell>();
            if(!seeker)return;
            F.Set(seeker,"CEP",spread);
            F.Set(seeker,"useDatalink",true);
            F.Set(seeker,"useLaser",true);
        }

        internal static bool Corrected(FactionHQ hq,Unit target,GlobalPosition point)
        {
            if(!hq)return false;
            if(target)return hq.IsTargetLased(target)||FieldSpotter.Observed(hq,target,point);
            return FieldSpotter.Observed(hq,null,point);
        }

        private static void Postfix(InertialSeekerShell __instance)
        {
            var round=__instance.GetComponent<Missile>();
            if(!round||!round.IsServer||round.disabled||!InfantryProjectiles.IndirectShell(round.definition))return;
            var target=F.Get<Unit>(__instance,"targetUnit");
            var point=F.Get<GlobalPosition>(__instance,"knownPos");
            if(Corrected(round.HQ.Value as FactionHQ,target,point))
                F.Set(__instance,"errorAccumulation",0f);
            else if(round.definition!=InfantryProjectiles.CannonShell)
                F.Set(__instance,"errorAccumulation",Mathf.Max(.55f,F.Get<float>(__instance,"errorAccumulation")));
        }
    }
}
