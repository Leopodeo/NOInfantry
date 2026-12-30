using UnityEngine;

namespace NOInfantry.Squads
{
    internal static partial class VcsVehicle
    {
        // Hull-space observation station and independent sensor head. Dimensions
        // sampled on the deployed chassis in Tests/Fleet/Rig. Use the ring for
        // azimuth, never the recoiling or elevating barrel, missile tube or laser.
        readonly struct CameraRig
        {
            internal readonly Vector3 Look,Sensor;
            internal readonly bool Fixed;
            internal CameraRig(float ox,float oy,float oz,float x,float y,float z,bool fixedHead=false)
            {Look=new(ox,oy,oz);Sensor=new(x,y,z);Fixed=fixedHead;}
        }
        static CameraRig rig;
        static CameraRig Profile(string key,Vector3 original)=>key switch
        {
            "MBT1"             =>new(.32f,2.24f,.28f,-.41f,1.56f,.92f),
            "MBT"              =>new(-.38f,2.02f,.08f,-.48f,1.23f,.84f),
            "Linebreaker_APC"  =>new(-.40f,2.49f,.95f,.56f,2.04f,.28f),
            "Linebreaker_IFV"  =>new(-.24f,2.51f,.18f,.58f,1.94f,-.12f),
            "Linebreaker_SAM"  =>new(.02f,3.16f,.48f,.29f,2.64f,.03f),
            "AFV8_APC"         =>new(-.45f,2.37f,1.05f,.32f,1.87f,-.12f),
            "AFV8_IFV"         =>new(-.45f,2.41f,.15f,.46f,1.91f,-.63f),
            "AFV8_SAM"         =>new(.04f,3.20f,.24f,.05f,2.84f,-.32f),
            "6x6_1_APC"        =>new(-.37f,2.43f,.55f,-.29f,1.94f,-.51f),
            "6x6_1_IFV"        =>new(.21f,2.34f,.23f,.38f,1.87f,-.26f),
            "6x6_1_AA"         =>new(.13f,2.68f,.44f,.24f,2.26f,-.59f),
            "6x6_1_AT"         =>new(.20f,2.34f,.56f,-.10f,1.97f,-.43f),
            "RadarSAM1"        =>new(-.08f,3.59f,.61f,.83f,3.10f,1.12f),
            "SPAAG1"           =>new(.12f,2.72f,.06f,0f,2.27f,.12f),
            "SPAAG2"           =>new(-.27f,2.90f,.44f,-.48f,2.21f,.31f),
            "HLT-MART"         =>new(-.57f,3.26f,2.65f,-.74f,2.65f,-1.77f),
            "Truck2-MLRS"      =>new(-.68f,2.78f,2.63f,-.42f,2.14f,3.14f,true),
            "Truck2-RSAM"      =>new(-.54f,2.70f,2.62f,-.48f,2.09f,3.07f,true),
            "Truck2-TBM"       =>new(.41f,2.70f,3.12f,.33f,2.22f,3.98f,true),
            "HLT-TBM"          =>new(-.43f,2.98f,3.63f,-.35f,2.45f,4.05f,true),
            "Truck2-CRAM"      =>new(.22f,3.82f,.42f,.42f,2.87f,-.06f),
            "Truck2-LADS"      =>new(-.25f,4.27f,.22f,.72f,3.23f,.08f),
            "LCV45"            =>new(-.35f,2.48f,1.01f,-.24f,2.14f,.38f),
            "Truck2-MRAP"      =>new(-.31f,2.37f,1.02f,-.25f,1.99f,.88f),
            "LightTruck1_AA"   =>new(.10f,2.43f,-.89f,.05f,1.86f,-1.69f),
            "LightTruck1_AT"   =>new(.22f,2.41f,-.90f,.36f,1.96f,-1.68f),
            "UGV1_SAM"         =>new(.06f,1.52f,.28f,0,1.10f,.24f),
            "UGV1_grenade"     =>new(.05f,1.31f,.18f,-.14f,.82f,.22f),
            _=>new(original.x,original.y,original.z,original.x,original.y,original.z,true)
        };

        static void MountCameras(Station l)
        {
            string key=l.Unit.definition.jsonKey??"";
            rig=Profile(key,hatch);
            if(l.Role!=VehicleSeat.Driver){hatch=rig.Look;return;}
            // Driver's eye stays forward, clear of the weapon, extending masts,
            // cargo and air defence assemblies behind the cab.
            hatch=key switch
            {
                "MBT" or "MBT1"=>new(-.42f,1.12f,2.27f),
                "UGV1_grenade" or "UGV1_SAM" or "UGVDozer1"=>new(0,1.17f,.75f),
                "Truck2-MRAP" or "LCV45"=>new(-.48f,1.66f,1.21f),
                "RadarSAM1" or "SPAAG1"=>new(-.48f,1.46f,2.18f),
                "SPAAG2"=>new(-.52f,1.90f,2.29f),
                _ when key.StartsWith("Truck2-")=>new(-.56f,2.04f,3.88f),
                _ when key.StartsWith("HLT-")=>new(-.56f,2.41f,4.07f),
                _ when key.StartsWith("6x6_")=>new(-.51f,1.62f,2.03f),
                _ when key.StartsWith("AFV8_")=>new(-.56f,1.68f,2.26f),
                _ when key.StartsWith("Linebreaker_")=>new(-.56f,1.88f,2.17f),
                _ when key.StartsWith("LightTruck1_")=>new(-.43f,1.31f,.54f),
                _=>hatch
            };
        }
        static Vector3 SensorEye(Station l)
        {
            var frame=l.Unit.transform;
            var at=rig.Sensor;
            // Keep the main gunner head when cycling to a secondary station.
            var ring=l.Mounts.Length>0?l.Mounts[0].Turret:null;
            if(!rig.Fixed&&ring)
            {
                var pivot=frame.InverseTransformPoint(ring.transform.position);
                var front=frame.InverseTransformDirection(ring.transform.forward);
                at=pivot+Quaternion.Euler(0,Heading(front),0)*(at-pivot);
            }
            var eye=frame.TransformPoint(at);
            var roof=frame.TransformPoint(hatch);
            if(Physics.Linecast(roof,eye,out var hit,PhysicsLayers.StaticsMask,QueryTriggerInteraction.Ignore))
                eye=Vector3.MoveTowards(hit.point,roof,.055f);
            return eye;
        }
    }
}
