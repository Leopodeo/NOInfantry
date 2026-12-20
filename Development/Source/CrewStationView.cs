using UnityEngine;

namespace NOInfantry.Squads
{
    // Attach to live standalone field guns, never the source prefabs. All
    // motion below is local presentation. Slots, part transforms and native
    // elevation, reload, hitboxes and safeties remain owned by the game.
    internal sealed class CrewStationView:MonoBehaviour
    {
        private FieldWeapon field;
        private Transform[] frames;
        private Transform recoil,rotor,round;
        private Vector3 rest;
        private Quaternion rotorRest;
        private float angle,spin,fired=-30f,motion,quietUntil,loaded;
        private bool wasLoading;
        private Vector3 direction;
        internal float Reach {get; private set;}
        internal float Kick {get; private set;}

        internal static CrewStationView Attach(FieldWeapon owner)
        {
            if(owner==null||owner.Kind<0||owner.Kind>3||owner.Vehicle==null||owner.Vehicle is Building||
               owner.Turret==null||Application.isBatchMode&&SystemInfo.graphicsDeviceType==UnityEngine.Rendering.GraphicsDeviceType.Null)
                return null;
            var view=owner.gameObject.AddComponent<CrewStationView>();
            view.Build(owner);return view;
        }

        private void Build(FieldWeapon owner)
        {
            field=owner;
            frames=new Transform[FieldWeapon.CrewRequirement(owner.Kind)];
            direction=owner.Turret.transform.forward;
            var elevation=F.Get<Transform>(owner.Turret,"elevationTransform");
            if(elevation!=null&&field.Kind==3)
            {
                recoil=elevation.Find("155mm breech and barrel");
                if(recoil!=null)rest=recoil.localPosition;
            }
            if(elevation!=null&&field.Kind==1)
            {
                rotor=elevation.Find("PIVADS rotor");
                if(rotor!=null)rotorRest=rotor.localRotation;
            }
            for(int i=0;i<frames.Length;i++)
            {
                var stage=new GameObject("Crew station "+(i+1)).transform;
                stage.SetParent(transform,false);frames[i]=stage;
                if(field.Kind<3)ModelAssets.MeshObject("Gunner pan and footplates",stage,Vector3.zero,
                    ModelAssets.Get("Low pan and twin treads",StationFurniture.TractorSeat));
                if(field.Kind==3&&i==2)
                {
                    ModelAssets.MeshObject("Loading tray",stage,Vector3.zero,ModelAssets.Get("Sliding loading tray",StationFurniture.Cradle));
                    round=ModelAssets.MeshObject("Loading cycle projectile",stage,Vector3.zero,
                        ModelAssets.Get("Training projectile on tray",StationFurniture.DummyRound)).transform;
                    round.gameObject.SetActive(false);
                    continue;
                }
                bool feed=i==1,large=field.Kind==3;
                ModelAssets.MeshObject(feed?"Feed table":"Sight and control yoke",stage,Vector3.zero,
                    ModelAssets.Get("Crew yoke "+feed+" "+large,b=>StationFurniture.Yoke(b,feed,large)));
            }
            Align();
        }

        private Quaternion Facing(int i)
        {
            Vector3 up=transform.up;
            if(field.CannonCrew!=null&&field.CannonCrew.Elevation!=null)
                return Quaternion.LookRotation(field.CannonCrew.Facing(i),up);
            float inward=i==2?0f:field.Kind==3?(i==0?65f:-52f):(i==0?22f:-56f);
            return transform.rotation*Quaternion.Euler(0,inward,0);
        }

        private void Align()
        {
            for(int i=0;i<frames.Length;i++)
            {
                var place=field.Slot(i);
                if(field.CannonCrew!=null)place=field.CannonCrew.Seat(i);
                else if(field.Kind==3)
                    place+=transform.rotation*(i==0?new Vector3(-.172f,0,-.183f):i==1?new Vector3(.105f,0,-.115f):Vector3.zero);
                else
                    place+=transform.rotation*(i==0?new Vector3(.26f,.054f,-.175f):new Vector3(-.097f,.054f,0));
                frames[i].SetPositionAndRotation(place,Facing(i));
            }
        }

        internal Transform Station(int index)=>frames!=null && index>=0&&index<frames.Length?frames[index]:null;
        internal static Vector3 Contact(int hand,float height,float distance,int slot,float reach)
        {
            var rest=new Vector3(hand==0?-.137f:.137f,height,distance);
            if(slot!=1)return rest;
            var touch=new Vector3(hand==0?-.084f:.083f,height+.04f,distance+.064f);
            return Vector3.Lerp(rest,touch,reach);
        }
        internal Vector3 Handle(int slot,int finger)
        {
            var station=frames[slot];
            if(field.Kind==3&&slot==2)
            {
                var load=new Vector3(finger==0?-.08f:.08f,1.122f,.372f+.125f*Reach);
                return station.TransformPoint(load);
            }
            return station.TransformPoint(Contact(finger,field.Kind==3?1.154f:1.034f,field.Kind==3?.418f:.405f,slot,Reach));
        }

        internal void Fired(Gun gun)
        {
            if(field!=null&&field.Gun==gun)fired=Time.time;
        }

        private void LateUpdate()
        {
            if(field==null||field.Vehicle==null||field.Turret==null||field.Vehicle.disabled||
               field.CannonCrew!=null&&field.CannonCrew.Elevation==null)return;
            if(field.Kind==0)Align();
            float dt=Time.deltaTime,now=Time.time,age=now-fired;
            Kick=Mathf.Clamp01(age/.047f)*Mathf.Exp(-Mathf.Max(0,age-.047f)*6.7f);
            if(recoil!=null)recoil.localPosition=rest-recoil.localRotation*Vector3.forward*(.21f*Kick);
            if(rotor!=null)
            {
                spin=Mathf.MoveTowards(spin,age<=.105f?1f:0f,dt*(age<=.105f?13f:1.8f));
                angle=Mathf.Repeat(angle+spin*dt*1050f,360f);
                rotor.localRotation=rotorRest*Quaternion.AngleAxis(angle,Vector3.forward);
            }
            bool loading=field.Operating&&field.Gun!=null&&field.Gun.GetAmmoLoaded()<=0&&field.Gun.GetReloadProgress()>0f;
            float progress=loading?Mathf.Clamp01(1-field.Gun.GetReloadProgress()):0;
            Reach=Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.08f,.42f,progress))*
                Mathf.SmoothStep(0f,1f,Mathf.InverseLerp(.98f,.67f,progress));
            if(round!=null)
            {
                bool feed=loading&&progress>.09f&&progress<.88f;
                if(round.gameObject.activeSelf!=feed)round.gameObject.SetActive(feed);
                if(feed)round.localPosition=new Vector3(0,1.113f+.027f*Reach,.391f+Mathf.SmoothStep(0,.39f,Mathf.InverseLerp(.32f,.85f,progress)));
            }
            if(loading && (!wasLoading || progress>.67f&&loaded<=.67f))
                FieldAudio.Play(wasLoading?Recording.Bolt:Recording.Latch,transform.position+transform.up,FieldAudio.Bus.Hardware,.41f,68f,.81f,.19f);
            wasLoading=loading;loaded=progress;
            var next=field.Turret.transform.forward;
            if(field.Operating && dt>.00001f)
            {
                motion+=Vector3.Angle(direction,next);
                if(motion>16f&&now>quietUntil)
                {
                    FieldAudio.Play(Recording.Traverse,transform.position+transform.up,FieldAudio.Bus.Hardware,.21f,33f,.92f,.33f);
                    motion=0f;quietUntil=now+1.15f;
                }
            }
            direction=next;
        }
    }
}