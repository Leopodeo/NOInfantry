using UnityEngine;

namespace NOInfantry.Squads
{
    // One voice per group of bikes. A nearer rider can take over the emitter
    // without restarting the sound. Wheel animation uses independent travel.
    [DefaultExecutionOrder(900)]
    internal sealed class BikeSound031 : MonoBehaviour
    {
        private AudioSource engine;
        private int frame=-1;
        private float nearest,speed,rate,nextRev;
        private Vector3 point;
        private bool moving;

        internal void Roll(Squad owner,Vector3 position,float travel)
        {
            if(owner==null||owner.Mode==SquadMode.Carried||Plugin.EquipmentGain.Value<=0)return;
            if(!FieldAudio.TryListenerPosition(out var listenerPosition))return;
            float sq=(listenerPosition-position).sqrMagnitude;
            if(sq>350f*350f)return;
            if(frame!=Time.frameCount){nearest=float.PositiveInfinity;frame=Time.frameCount;}
            if(sq>=nearest)return;
            nearest=sq;speed=Mathf.Min(travel,Motorbikes.MaxSpeed);point=position;
        }

        private void LateUpdate()
        {
            if(frame<0||frame<Time.frameCount-1||Plugin.EquipmentGain.Value<=0)
            {
                if(engine!=null&&engine.isPlaying)engine.Stop();
                moving=false;rate=0;return;
            }
            if(engine==null)
            {
                var clip=RecordingBank.Pick(Recording.Motorcycle);
                if(clip==null)return;
                var go=new GameObject("Mounted scout engine");
                go.transform.SetParent(transform,false);
                engine=go.AddComponent<AudioSource>();engine.playOnAwake=false;
                engine.outputAudioMixerGroup=FieldAudio.Effects();
                engine.loop=true;engine.clip=clip;engine.spatialBlend=1;
                engine.minDistance=12f;engine.maxDistance=350f;
                engine.dopplerLevel=.49f;engine.priority=135;
                engine.rolloffMode=AudioRolloffMode.Logarithmic;
            }
            if(engine.outputAudioMixerGroup==null)engine.outputAudioMixerGroup=FieldAudio.Effects();
            engine.transform.position=point+Vector3.up*.39f;
            float before=rate;
            rate=Mathf.Lerp(rate,speed,1f-Mathf.Exp(-Time.deltaTime*4.2f));
            float rpm=Mathf.InverseLerp(0,Motorbikes.MaxSpeed,rate);
            if(!moving&&speed>.65f&&Time.time>=nextRev)
            {
                moving=true;
                if(speed<7.5f&&nearest<54*54)
                    FieldAudio.Play(Recording.StartBike,point,FieldAudio.Bus.Hardware,.28f,55f,.98f,.7f);
                nextRev=Time.time+1.25f;
            }
            if(rate>7f&&before<rate-.12f&&Time.time>=nextRev)
            {
                nextRev=Time.time+5.25f;
                FieldAudio.Play(Recording.RollOn,point,FieldAudio.Bus.Hardware,.34f,91f,1f,1f);
            }
            engine.pitch=.94f+rpm*.83f;
            engine.volume=Mathf.Clamp01((.27f+rpm*.29f)*Plugin.EquipmentGain.Value);
            if(!engine.isPlaying)
            {
                engine.time=engine.clip.length*.9f*RecordingBank.Variation();
                engine.Play();
            }
        }

        private void OnDisable(){if(engine!=null)engine.Stop();moving=false;rate=0;}
    }
}