using System;
using System.Collections.Generic;
using System.Linq;
using BepInEx;
using NOInfantry.Squads;
using NuclearOption.Networking;
using UnityEngine;

// Private host-only physical test. Listen to this detector's callbacks, not
// the HQ database, which can legitimately contain other sensors' reports.
[BepInPlugin("leo.vcs.gsr","BattleSpace ground radar check","1.0.0")]
[BepInDependency("leo.vcs.infantry")]
[BepInDependency("com.baanish.nuclearoption.agenticframework")]
[DefaultExecutionOrder(8400)]
public sealed class VcsPeerTest:BaseUnityPlugin
{
    bool active,done,error,clear,thin,gradient,thick,restored;
    string result="Waiting for Sandrift",observations="";
    float settled,since,distance;
    FactionHQ opponent;
    ReconGSR gsr;
    GroundVehicle truck;
    int reports;

    void Awake()=>active=Environment.GetCommandLineArgs().Contains("-agentic");
    public Dictionary<string,object> AgenticState()=>new Dictionary<string,object>{
        {"done",done},{"error",error},{"result",result},{"observations",observations},
        {"distance",distance},{"clear",clear},{"thin",thin},{"gradient",gradient},
        {"thick",thick},{"restored",restored}
    };

    static void Check(bool ok,string reason){if(!ok)throw new InvalidOperationException(reason);}
    void LateUpdate()
    {
        if(!active||done||!MissionManager.IsRunning||!NetworkManagerNuclearOption.IsLoaded||
            !NetworkManagerNuclearOption.i.Server.Active)return;
        try
        {
            if(!gsr)
            {
                if(!GameManager.GetLocalPlayer<Player>(out var player)||!player||!player.HQ||
                    !player.Aircraft||!player.Aircraft.IsLanded())return;
                if(settled==0)settled=Time.unscaledTime;
                if(Time.unscaledTime-settled<2)return;
                opponent=MissionManager.CurrentMission.airbases.Where(b=>b!=null&&b.Airbase)
                    .Select(b=>b.Airbase.CurrentHQ).First(h=>h&&h!=player.HQ);
                var site=Site(player.Aircraft.transform.position,false);
                int index=Array.FindIndex(Catalog.Specs,s=>s.Key=="RECON");
                var body=Spawner.i.SpawnVehicle(Catalog.Definitions[index].unitPrefab,site.ToGlobalPosition(),
                    Quaternion.identity,Vector3.zero,player.HQ,"GSR scout",1f,true,null);
                var squad=body.GetComponent<Squad>();
                squad.Initialize();NavigationPolicy.SetSquad(squad,false);squad.RememberHold();
                gsr=body.GetComponent<ReconGSR>();
                Check(gsr,"No ground radar component on dedicated recon squad");
                since=Time.unscaledTime;result="Waiting for native GSR";
                return;
            }
            Check(Time.unscaledTime-since<18,result+" timed out");
            var sensor=gsr.Sensor;
            if(!sensor||!sensor.IsOperational()||Time.unscaledTime-since<1)return;
            if(!truck)
            {
                var point=Site(sensor.GetScanPoint().position,true);
                var model=Encyclopedia.i.vehicles.First(d=>d&&d.jsonKey=="Truck2-R");
                truck=Spawner.i.SpawnVehicle(model.unitPrefab,point.ToGlobalPosition(),Quaternion.identity,
                    Vector3.zero,opponent,"GSR contact",1f,true,null);
                Check(truck,"Could not spawn opposing truck");
                truck.SetHoldPosition(true);
                since=Time.unscaledTime;result="Waiting for truck registration";
                return;
            }
            if(!truck.persistentID.IsValid||truck.NetworkHQ!=opponent||truck.disabled||
                !BattlefieldGrid.TryGetGridSquare(truck.transform.position.ToGlobalPosition(),out var cell)||
                !cell.units.Contains(truck))return;
            Sample(sensor);
            done=true;
            result=clear&&thin&&gradient&&thick&&restored?"GSR attenuation verified":"Unexpected GSR response";
            Logger.LogInfo(result+" at "+distance+"m "+observations);
        }
        catch(Exception ex)
        {
            done=error=true;result=ex.GetBaseException().Message;
            Logger.LogError("GSR test "+result+" "+observations+" "+ex);
        }
    }

    static Vector3 Site(Vector3 origin,bool target)
    {
        // Prefer a long open desert lane. Shorter lanes still straddle the
        // physical cutoff and work if an airbase building obscures the horizon.
        var distances=target?new[]{4800f,3600f,2200f,1400f,900f,650f}:new[]{70f,130f};
        foreach(float radius in distances)
        for(int i=0;i<32;i++)
        {
            var at=origin+Quaternion.Euler(0,180+i*11.25f,0)*Vector3.forward*radius;
            if(!Physics.Raycast(at+Vector3.up*450,Vector3.down,out var hit,900,
                PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore)||
                hit.normal.y<.978f||hit.point.y<Datum.LocalSeaY+.5f||WalkSurface.Owner(hit.collider))continue;
            var point=hit.point+Vector3.up*.35f;
            if(target&&Physics.Linecast(origin,point+Vector3.up*1.4f,PhysicsLayers.StaticsMask,
                QueryTriggerInteraction.Ignore))continue;
            return point;
        }
        throw new InvalidOperationException(target?"No clear ground radar lane":"No level scout site");
    }

    void Report(Unit u){if(u==truck)reports++;}
    void Sample(Radar sensor)
    {
        var origin=sensor.GetScanPoint().position;
        var end=truck.transform.position+Vector3.up*1.4f;
        distance=Vector3.Distance(origin,truck.transform.position);
        Check(distance>550&&distance<5100&&Mathf.Abs(sensor.GetRadarRange()-6000)<1,"Unexpected clear range or lane length");
        // Every reading runs on the same host frame, with identical poses.
        // No callback injection, synthetic tracking entries or radar overrides.
        var wall=new GameObject("GSR test material");
        sensor.onDetectTarget+=Report;
        try
        {
            wall.layer=PhysicsLayers.Statics;
            wall.transform.SetPositionAndRotation((origin+end)*.5f,Quaternion.LookRotation(end-origin));
            var shape=wall.AddComponent<BoxCollider>();
            bool Measure(float metres,bool expected)
            {
                shape.enabled=metres>0;
                if(shape.enabled)shape.size=new Vector3(12,12,metres);
                Physics.SyncTransforms();
                if(shape.enabled)
                {
                    var dir=(end-origin).normalized;
                    Check(shape.Raycast(new Ray(origin,dir),out var enter,6000),"Missing front surface");
                    Check(shape.Raycast(new Ray(end,-dir),out var exit,6000),"Missing back surface");
                    Check(Mathf.Abs(Vector3.Distance(enter.point,exit.point)-metres)<.08f,"Wrong material thickness");
                }
                reports=0;
                bool visible=sensor.InVisualRange(truck);
                gsr.Scan();
                observations+=$"{metres:0.00}m={visible}/{reports} ";
                return visible==expected&&(reports>0)==expected;
            }
            clear=Measure(0,true);
            thin=Measure(1,true);
            float threshold=30f*(Mathf.Sqrt(6000f/distance)-1f);
            gradient=Measure(.8f*threshold,true)&Measure(1.25f*threshold,false);
            thick=Measure(100,false);
            restored=Measure(0,true);
        }
        finally
        {
            sensor.onDetectTarget-=Report;
            wall.SetActive(false);Destroy(wall);
        }
    }
}
