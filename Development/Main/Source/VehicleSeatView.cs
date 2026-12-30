using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // The hull is authoritative. View and head movement are seat-local.
        // Never send a head turn as a turret, driver or network command.
        static bool inside,seatVisible,peeking;
        static Vector2 head;
        static Vector3 cabinEye;
        static readonly List<Renderer> hullParts=new(),hullCache=new();
        static GroundVehicle cachedShell;
        static float nextHullScan;
        static readonly List<ShadowCastingMode> hullShadows=new();
        static bool IsArmored(Station station)=>Series(station.Unit.definition as VehicleDefinition) switch
        {
            CabSeries.Truck or CabSeries.HeavyTruck or CabSeries.Patrol or CabSeries.Utility=>false,
            _=>true
        };

        static void SetInterior(bool on)
        {
            SetPerspective(on?SeatViewMode:Roof);
        }

        static void CenterHead(Station l)
        {
            head=new Vector2(0,l.Role==VehicleSeat.Driver?9.5f:9f);
        }

        static void PrepareCab(Station l)
        {
            bool driver=l.Role==VehicleSeat.Driver;
            CenterHead(l);
            cabinEye=hatch;
            float offset=driver?.47f:.65f;
            // Put the seated eye below the local roof line. The gunner and
            // commander stay close to the turret ring. A driver's window sits
            // in the forward compartment. Short UGVs get a remote workstation.
            cabinEye.y-=offset+(IsArmored(l)?.235f:.30f);
            var v=l.Ground;
            if(v.TryGetComponent<MeshCollider>(out var shell)&&shell.sharedMesh)
            {
                var bounds=shell.sharedMesh.bounds;
                cabinEye.y=Mathf.Clamp(cabinEye.y,bounds.min.y+Mathf.Min(.89f,bounds.size.y*.61f),bounds.max.y);
                if(driver)cabinEye.z=Mathf.Min(cabinEye.z,bounds.max.z-Mathf.Min(.83f,bounds.size.z*.19f));
            }
            inside=true;peeking=false;
            lamp=new GameObject("Crew light").AddComponent<Light>();
            lamp.transform.SetParent(desk.transform,false);
            lamp.transform.localPosition=new Vector3(-.14f,.22f,.01f);
            lamp.shadows=LightShadows.None;
            lamp.range=1.36f;
            ApplyCabLight();
            lamp.color=new Color(.91f,.97f,1f);
            systems=new CabSystems(l);
            if(!driver)monitor=new CabMonitor(l);
            CreateInstruments();
        }

        static void CloseCab()
        {
            UnmaskCab();hullCache.Clear();cachedShell=null;
            monitor?.Close();monitor=null;
            CloseInstruments();cabCamera=null;
            lamp=null;systems=null;systemsPage=rearView=false;systemsTab=0;CloseReverseVideo();
            inside=seatVisible=peeking=false;
        }

        // Hide opaque exterior geometry only for the local seat render. Preserve
        // physical colliders, shadows, sensor state, LOD and all other cameras.
        internal static void MaskCab()
        {
            // Only the internal crew room needs the exterior shell clipped.
            // Every optical head, including V01, sees the actual upper hull.
            if(!seatVisible||!Active||!mine.Ground||hullParts.Count!=0)return;
            if(Time.unscaledTime>=nextHullScan||cachedShell!=mine.Ground)
            {
                cachedShell=mine.Ground;
                cachedShell.GetComponentsInChildren(true,hullCache);
                // Only classify renderer types on cache refresh. Revalidate
                // live flags for each pass so LOD changes remain immediate.
                for(int i=hullCache.Count-1;i>=0;i--)
                    if(!(hullCache[i] is MeshRenderer||hullCache[i] is SkinnedMeshRenderer))
                        hullCache.RemoveAt(i);
                nextHullScan=Time.unscaledTime+1.25f;
            }
            foreach(var r in hullCache)
            {
                if(!r||!r.enabled||!r.gameObject.activeInHierarchy)continue;
                var mode=r.shadowCastingMode;
                if(mode==ShadowCastingMode.ShadowsOnly)continue;
                hullParts.Add(r);hullShadows.Add(mode);
                r.shadowCastingMode=ShadowCastingMode.ShadowsOnly;
            }
        }
        internal static void UnmaskCab()
        {
            int n=Mathf.Min(hullParts.Count,hullShadows.Count);
            for(int i=0;i<n;i++)
            {
                var r=hullParts[i];
                if(r)r.shadowCastingMode=hullShadows[i];
            }
            hullParts.Clear();hullShadows.Clear();
        }
        static void SeatView(Station l,CameraStateManager manager,ref Vector3 position,ref Quaternion rotation,ref float fov,float zoom)
        {
            var frame=l.Unit.transform;
            bool driver=l.Role==VehicleSeat.Driver;
            // No camera travel through the exterior model. F always brings the
            // physical station into view, then eases along the panel's normal.
            seatVisible=desk&&(inside&&!peeking||console||transition>.002f);
            if(desk&&desk.activeSelf!=seatVisible)desk.SetActive(seatVisible);
            if(!seatVisible){monitor?.Suspend();return;}
            var origin=frame.TransformPoint(cabinEye);
            desk.transform.SetPositionAndRotation(origin,frame.rotation);
            if(wheel)wheel.localRotation=Quaternion.Euler(0,0,-94*l.Input.Turn);
            CabIndicators();
            UseCabCamera(manager.mainCamera);
            UpdateInstruments(l);
            monitor?.Update(l,manager.mainCamera);
            var blend=Mathf.SmoothStep(0,1,transition);
            var shake=Mathf.Clamp01(Mathf.Abs(l.Unit.speed)*.06f)*(.002f+.002f*(1-zoom));
            position=origin+frame.up*(shake*Mathf.Sin(Time.time*26f));
            rotation=frame.rotation*Quaternion.Euler(head.y,head.x,0);
            fov=Mathf.Min(cabinFov,driver?Mathf.Lerp(68f,38f,zoom):68f);
            // The outboard function keys subtend +/-46.5 degrees horizontally.
            // Widen a narrow operator view at rest, blending out the correction
            // as the user zooms. Leave driver glazing and focused MFD untouched.
            if(!driver&&manager.mainCamera.aspect<1.6f)
            {
                float seated=2*Mathf.Atan(1.065f/Mathf.Max(1.20f,manager.mainCamera.aspect))*Mathf.Rad2Deg;
                fov+=Mathf.Max(0,seated-68f)*Mathf.InverseLerp(26f,68f,fov);
            }
            if(blend<=0f)return;
            var panel=frame.rotation*faceTilt;
            position=Vector3.Lerp(position,origin+frame.rotation*faceOrigin-panel*Vector3.forward*.465f,blend);
            rotation=Quaternion.Slerp(rotation,panel,blend);
            // Include both dimmer caps and all six switch rows at the
            // closest hardware depth. Keep the same centre as the glass.
            float focused=Mathf.Max(38.6f,2*Mathf.Atan(.343f/(.435f*Mathf.Max(.55f,manager.mainCamera.aspect)))*Mathf.Rad2Deg);
            fov=Mathf.Lerp(fov,focused,blend);
        }
    }
}
