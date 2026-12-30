using System.Collections.Generic;
using HarmonyLib;
using UnityEngine;

namespace NOInfantry.Squads
{
    // Presentation only. Never calls Fire, moves cargo, or assigns an LZ.
    [HarmonyPatch(typeof(CombatHUD), "LateUpdate")]
    internal static class ParachuteImpactHook
    {
        private static void Postfix(CombatHUD __instance, Aircraft ___aircraft, WeaponStation ___currentWeaponStation)
        {
            if (__instance == null) return;
            var marker = __instance.GetComponent<ParachuteImpactHud>();
            if (marker == null && ___aircraft != null && Transport.Supported(___aircraft.definition))
                marker = __instance.gameObject.AddComponent<ParachuteImpactHud>();
            if (marker != null) marker.Refresh(___aircraft, ___currentWeaponStation);
        }
    }

    internal sealed class ParachuteImpactHud : MonoBehaviour
    {
        private readonly RaycastHit[] hits = new RaycastHit[48];
        private Weapon previous;
        private byte previousMode;
        private float refreshAt;
        private int readyFrame = -1;
        private bool hasPoint, unsafePoint;
        private GlobalPosition touchdown;
        private GUIStyle label;

        internal void Refresh(Aircraft a, WeaponStation selected)
        {
            readyFrame = -1;
            if (a == null || a.disabled || a.rb == null || a.IsLanded() || selected == null ||
                !MissionManager.IsRunning || DynamicMap.mapMaximized || SquadCommandUI.IsOpen ||
                !GameManager.GetLocalAircraft(out var local) || local != a) { previous = null; hasPoint = false; return; }
            var plan = ParachutePlan.For(a);
            Weapon cargo = null;
            TeamSpec spec = null;
            Insertion method;
            string reason;
            foreach (var item in selected.Weapons)
            {
                if (item is MountedUnit fresh && fresh.definition != null && Catalog.Is(fresh.definition) &&
                    fresh.ammo > 0 && !F.Get<bool>(fresh,"fired") && ParachuteKit.Available(fresh) &&
                    AutomaticInsertion.Choose(a,fresh,out method,out reason) && method == Insertion.Parachute)
                {
                    if (TeamLandingZones.Has(fresh)) break;
                    cargo=fresh;spec=fresh.definition.unitPrefab.GetComponent<Squad>().Spec;break;
                }
                if (item is RecoveredCargo recovered && recovered.Available && recovered.Carrier == a &&
                    ParachuteKit.Available(recovered.Squad) && AutomaticInsertion.Choose(a,recovered.Squad,out method,out reason) &&
                    method == Insertion.Parachute)
                {
                    if (TeamLandingZones.Has(recovered.Squad)) break;
                    cargo=recovered;spec=recovered.Squad.Spec;break;
                }
            }
            if (cargo == null) { previous = null; hasPoint = false; return; }
            byte mode=TransportPolicy.IndividualAirdrop&&ParachutePlan.Capable(spec)?plan.Mode:(byte)0;
            if (mode > 0 && plan.HasLZ) { previous = null; hasPoint = false; return; }
            if (cargo != previous || mode != previousMode || Time.unscaledTime >= refreshAt)
            {
                previous=cargo;previousMode=mode;refreshAt=Time.unscaledTime+.18f;
                hasPoint=Predict(a,mode,out touchdown,out unsafePoint);
            }
            if(hasPoint)readyFrame=Time.frameCount;
        }

        private bool Predict(Aircraft a,byte mode,out GlobalPosition point,out bool warning)
        {
            point=default(GlobalPosition);warning=false;
            Vector3 from=Vector3.zero;
            Vector3 stride=Vector3.zero;
            int ramps=0;
            int[] portals=DoorRouting.Options(a,DoorOperation.Air);
            int count=0;
            foreach(int portal in portals)
                if(DoorRouting.Geometry(a,portal,false,out _,out var exit,out _)){
                    var outward=PrimroseCompatibility.Is(a.definition)?-a.transform.up:portal==0?-a.transform.forward:a.transform.right*portal;
                    bool ramp=portal==0&&!PrimroseCompatibility.Is(a.definition)&&!CompactAirTransport.Vandal(a.definition);
                    if(ramp)ramps++;
                    stride+=ParaFlight.ExitStride(outward,ramp);
                    from+=exit+outward*.35f;count++;
                }
            if(count==0)return false;
            from/=count;
            var bodyHeading=ParaFlight.Horizontal(a.transform.forward).normalized;
            var vel=a.rb.GetPointVelocity(from)+stride/count;
            float age=0;
            float floorClearance=mode==0?0:ParaFlight.Height(from,null,a);
            bool open=false;
            for(int i=0;i<420;i++){
                // Once the standard canopy has lost nearly all horizontal motion,
                // the rest is a vertical descent. Avoid hundreds of terrain queries.
                if(mode==0&&open&&ParaFlight.Horizontal(vel).sqrMagnitude<.02f&&vel.y<0f){
                    if(Surface(a,from,Vector3.down,Mathf.Max(1f,from.y-Datum.LocalSeaY+1f),out var floor)){
                        point=floor.point.ToGlobalPosition();warning=BadSurface(floor);
                    }else{point=new Vector3(from.x,Datum.LocalSeaY,from.z).ToGlobalPosition();warning=true;}
                    return true;
                }
                float dt=age<2f?.05f:.25f;
                age+=dt;
                if(!open){
                    if(mode==1 || mode==2 && age<ParaFlight.HahoBodyTime)
                        floorClearance=ParaFlight.Height(from,null,a);
                    open=ParaFlight.Opens(mode,age,floorClearance);
                }
                if(open&&mode>0) {
                    var heading=ParaFlight.Horizontal(vel);
                    heading=heading.sqrMagnitude>.01f?heading.normalized:bodyHeading;
                    float height=ParaFlight.Height(from,null,a);
                    var aim=ParaFlight.UnmarkedAim(from,heading,height,Vector3.zero);
                    var rayStart=new Vector3(aim.x,from.y+5f,aim.z);
                    if(!Surface(a,rayStart,Vector3.down,Mathf.Max(6f,rayStart.y-Datum.LocalSeaY+1f),out var terrain)){
                        point=new Vector3(aim.x,Datum.LocalSeaY,aim.z).ToGlobalPosition();warning=true;
                    }else{
                        point=terrain.point.ToGlobalPosition();warning=BadSurface(terrain);
                    }
                    return true;
                }
                if(mode==0)vel=ParaFlight.StandardVelocity(vel,dt,open,TransportPolicy.ChuteSpeed);
                else
                {
                    var glide=ParaFlight.UnmarkedBodyVelocity(vel,bodyHeading,mode,dt);
                    vel=age<=ParaFlight.ExitClearTime&&ramps>0?
                        Vector3.Lerp(glide,ParaFlight.StandardVelocity(vel,dt,false,TransportPolicy.ChuteSpeed),ramps/(float)count):glide;
                }
                var motion=vel*dt;
                if(motion.sqrMagnitude>0.000001f && Surface(a,from,motion.normalized,motion.magnitude,out var hit)){
                    point=hit.point.ToGlobalPosition();warning=!open||vel.y< -9f||BadSurface(hit);return true;
                }
                var next=from+motion;
                if(next.y<=Datum.LocalSeaY&&from.y>=Datum.LocalSeaY){
                    float t=(from.y-Datum.LocalSeaY)/Mathf.Max(.001f,from.y-next.y);
                    point=Vector3.Lerp(from,next,t).ToGlobalPosition();warning=true;return true;
                }
                from=next;
            }
            return false;
        }
        private bool Surface(Aircraft a,Vector3 origin,Vector3 direction,float distance,out RaycastHit nearest)
        {
            nearest=default(RaycastHit);
            float best=float.MaxValue;
            int found=Physics.RaycastNonAlloc(origin,direction,hits,distance,WalkSurface.Mask,QueryTriggerInteraction.Ignore);
            for(int i=0;i<found;i++){
                var h=hits[i];
                if(h.distance>=best||WalkSurface.Ignore(h.collider,null,a))continue;
                best=h.distance;nearest=h;
            }
            return best<float.MaxValue;
        }
        private static bool BadSurface(RaycastHit h) =>
            h.point.y<Datum.LocalSeaY-.05f||h.normal.y<Mathf.Cos(Plugin.InfantrySlopeLimit.Value*Mathf.Deg2Rad)||
            WalkSurface.Owner(h.collider) is Aircraft||WalkSurface.Owner(h.collider) is Building;

        private void OnGUI()
        {
            if(readyFrame!=Time.frameCount||Event.current.type!=EventType.Repaint||Time.timeScale<=0f)return;
            var camera=Camera.main;if(camera==null)return;
            var screen=camera.WorldToScreenPoint(touchdown.ToLocalPosition());
            if(screen.z<=0||screen.x<19||screen.x>Screen.width-19||screen.y<34||screen.y>Screen.height-19)return;
            float y=Screen.height-screen.y,x=screen.x;
            var previousColor=GUI.color;
            Color tone=unsafePoint?FlightStyle.Signal:FlightStyle.Accent;
            GUI.color=tone;
            var pixel=Texture2D.whiteTexture;
            GUI.DrawTexture(new Rect(x-8,y-1,5,2),pixel);
            GUI.DrawTexture(new Rect(x+3,y-1,5,2),pixel);
            GUI.DrawTexture(new Rect(x-1,y-8,2,5),pixel);
            GUI.DrawTexture(new Rect(x-1,y+3,2,5),pixel);
            // Preserve a clear view through the crosshair. Only shade the text.
            float w=unsafePoint?84:42;
            GUI.color=FlightStyle.WithAlpha(FlightStyle.Panel,.22f);
            GUI.DrawTexture(new Rect(x-w*.5f-2,y+7,w+4,20),pixel);
            GUI.color=FlightStyle.WithAlpha(FlightStyle.Panel,.81f);
            GUI.DrawTexture(new Rect(x-w*.5f,y+8,w,18),pixel);
            GUI.color=tone;
            if(label==null)
            {
                label=new GUIStyle(GUI.skin.label){alignment=TextAnchor.MiddleCenter,fontSize=11,fontStyle=FontStyle.Bold};
                label.normal.textColor=Color.white;
            }
            GUI.Label(new Rect(x-40,y+8,80,18),unsafePoint?"PARA UNSAFE":"PARA",label);
            GUI.color=previousColor;
        }
    }
}
