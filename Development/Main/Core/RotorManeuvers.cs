using UnityEngine;

namespace NOInfantry.Squads
{
    // Stable values. Sent as part of the passenger's choice of LZ.
    internal enum RotorStyle : byte { Auto, Straight, Hook, Tight, Flare, Combat, Confined, Rolling }

    internal static partial class AIAircraftPolicy
    {
        internal static bool RollCapable(Aircraft a) => a && LightRotor(a) &&
            a.GetComponentInChildren<LandingGear>(true)!=null;

        internal static bool ClearStrip(Aircraft a,Vector3 pad,Vector3 along)
        {
            if(!SiteSafe(a,pad,350f))return false;
            var across=Vector3.Cross(Vector3.up,along);
            // Inspect both wheel paths as well as the centre line. Check the
            // runout past the LZ, even though the stop is planned before it.
            for(int j=-1;j<=1;j++)
            {
                var lane=pad+j*5f*across;
                for(int i=-8;i<=6;i++)
                {
                    var p=lane+i*8f*along;
                    if(!TryLandSurface(p,a,out var foot)||Mathf.Abs(foot.y-pad.y)>1f||
                        (j==0&&SiteReserved(a,foot)))return false;
                }
                var head=lane+Vector3.up*6.4f;
                if(Physics.CheckCapsule(head-along*64f,head+along*48f,5f,
                    PhysicsLayers.StaticsMask|PhysicsLayers.ShipsMask,QueryTriggerInteraction.Ignore))return false;
            }
            return true;
        }
    }

    internal sealed partial class InfantryTransportPilotState
    {
        internal RotorStyle SelectedStyle { get; private set; }
        private RotorStyle RequestedStyle=>plan.ArrivalStyle!=RotorStyle.Auto?plan.ArrivalStyle:
            Plugin.DefaultApproach?.Value??RotorStyle.Auto;
        private Vector3 strip;
        private LandingGear[] gear;
        private float obstacleShelf;
        private bool vertical,rollingStop,stripChecked;
        private bool Tight=>SelectedStyle==RotorStyle.Tight;
        private bool Confined=>SelectedStyle==RotorStyle.Confined;
        private bool Rolling=>SelectedStyle==RotorStyle.Rolling;
        private bool LowLevel=>SelectedStyle==RotorStyle.Combat;
        private bool Flare=>SelectedStyle==RotorStyle.Flare;

        private void ResetStyle()
        {
            SelectedStyle=RotorStyle.Auto;
            vertical=rollingStop=stripChecked=false;
            obstacleShelf=0;
        }

        private void SelectStyle(Vector3 delta,float distance)
        {
            var pad=site.ToLocalPosition();
            var style=RequestedStyle;
            // Relative heights, with a ring beyond the rotor disc to catch
            // walls and ridgelines even where the LZ itself is flat.
            float rim=0;
            for(int i=0;i<16;i++)
            {
                float a=i*Mathf.PI/8f;
                var column=pad+new Vector3(Mathf.Cos(a)*26f,150f,Mathf.Sin(a)*26f);
                if(Physics.SphereCast(column,4.7f,Vector3.down,out var hit,151f,PhysicsLayers.StaticsMask,
                    QueryTriggerInteraction.Ignore))rim=Mathf.Max(rim,hit.point.y-pad.y);
            }
            obstacleShelf=Mathf.Max(lightRotor?25f:33f,rim+(lightRotor?13f:19f));
            if(rim>8f)style=RotorStyle.Confined;
            if(style==RotorStyle.Auto)style=CautiousApproach?RotorStyle.Combat:
                lightRotor?RotorStyle.Hook:RotorStyle.Straight;
            if((style==RotorStyle.Hook||style==RotorStyle.Tight)&&(!lightRotor||CautiousApproach))
                style=CautiousApproach?RotorStyle.Combat:RotorStyle.Straight;
            if(style==RotorStyle.Rolling)
            {
                strip=delta.normalized;
                if(method!=Insertion.Ground||CautiousApproach||distance<350f||
                    !TransportHover.Available||!AIAircraftPolicy.RollCapable(aircraft)||
                    !AIAircraftPolicy.ClearStrip(aircraft,pad,strip))style=RotorStyle.Straight;
                else gear=aircraft.GetComponentsInChildren<LandingGear>(true);
            }
            SelectedStyle=style;
        }

        private bool OnWheels()
        {
            if(gear!=null)foreach(var g in gear)
                if(g&&g.WeightOnWheel(.015f))return true;
            return false;
        }

        private float ProfileHeight(Vector3 delta,float distance,float speed,float end,float clearance)
        {
            if(Confined)
            {
                if(distance<1.6f&&speed<1.2f)vertical=true;
                else if(distance>5f)vertical=false;
                return vertical?end:Mathf.Max(clearance,obstacleShelf);
            }
            if(Rolling&&distance<320f)
            {
                float along=Vector3.Dot(delta,strip);
                var velocity=Flat(aircraft.rb.linearVelocity);
                if(!stripChecked)
                {
                    stripChecked=true;
                    if(!AIAircraftPolicy.ClearStrip(aircraft,site.ToLocalPosition(),strip))
                        SelectedStyle=RotorStyle.Straight;
                }
                if(!Rolling||along< -5f||(delta-strip*along).sqrMagnitude>25f||
                    (speed>6f&&Vector3.Dot(velocity,strip)<.95f*speed)||
                    (distance<70f&&speed>21f)||(distance<120f&&terrainPeak>4f))
                {
                    SelectedStyle=RotorStyle.Straight;
                    return clearance;
                }
                float glide=Mathf.Max(end,(along-26f)*.126f+end);
                return Mathf.Lerp(glide,clearance,Mathf.InverseLerp(155f,265f,distance));
            }
            return clearance;
        }

        private float ProfileSpeed(float demand,float distance)
        {
            if(Confined)
            {
                // Reach the precision leg at 33 m/s without slowing to that
                // speed during the whole transit over open ground.
                float inbound=Mathf.Sqrt(33f*33f+5.25f*Mathf.Max(0f,distance-190f));
                return Mathf.Min(demand,Mathf.Min(inbound,distance*.25f+1.5f));
            }
            if(LowLevel)return Mathf.Min(demand,lightRotor?57f:45f);
            if(Flare)
            {
                float pulse=Mathf.InverseLerp(180f,115f,distance)*Mathf.InverseLerp(38f,85f,distance);
                return demand*(1f-.33f*pulse);
            }
            return demand;
        }

        private Vector3 RollAim(Vector3 delta,float demand)
        {
            float ahead=Vector3.Dot(delta,strip);
            float run=Mathf.Lerp(0f,6.6f,Mathf.InverseLerp(-5f,6f,ahead));
            float cap=Mathf.Max(run,Mathf.Clamp((ahead-38f)*.18f+7f,0f,45f));
            float forward=Mathf.Clamp(demand,run,cap);
            var side=delta-strip*ahead;
            return strip*forward+Vector3.ClampMagnitude(side*.45f,2.4f);
        }

        private void ScoutLowRoute(Vector3 origin,Vector3 toward,float above,float ceiling,float speed)
        {
            // Anticipate rising ground beyond the normal hover probes. A
            // sphere covers the width of the rotor even along a narrow ridge.
            var axis=toward.normalized;
            float limit=toward.magnitude;
            for(int i=1;i<=8;i++)
            {
                float ahead=speed*i*.86f;
                if(ahead>limit)break;
                if(Physics.SphereCast(origin+axis*ahead+Vector3.up*ceiling,lightRotor?10f:15f,Vector3.down,
                    out var hit,ceiling+Mathf.Max(0f,aircraft.radarAlt)+100f,PhysicsLayers.StaticsMask,
                    QueryTriggerInteraction.Ignore))
                    terrainPeak=Mathf.Max(terrainPeak,above+hit.point.y-origin.y-Mathf.Max(0f,ahead-85f)*.065f);
            }
        }
    }
}
