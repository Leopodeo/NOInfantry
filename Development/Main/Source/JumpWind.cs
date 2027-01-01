using UnityEngine;

namespace NOInfantry.Squads
{
    // Private to the local listener. A short band-limited wind loop follows
    // actual airspeed, with a much quieter canopy bed after opening.
    internal sealed class VcsJumpWind
    {
        readonly AudioSource wind;
        AudioClip own;
        internal VcsJumpWind(GameObject rig)
        {
            if(Application.isBatchMode||GameManager.IsHeadless)return;
            wind=rig.AddComponent<AudioSource>();
            wind.playOnAwake=false;
            wind.loop=true;
            wind.spatialBlend=0;
            wind.priority=102;
        }
        internal void Tick(float speed,float time,bool landed)
        {
            if(!wind)return;
            float mix=VcsSoundPack.JumpMix;
            if(mix<=0||!Application.isFocused||Time.timeScale<=0)
            {
                if(wind.isPlaying)wind.Stop();
                return;
            }
            if(!wind.clip)
            {
                var clip=VcsSoundPack.WindOverride;
                if(!clip)clip=own?own:own=Generate();
                wind.clip=clip;
            }
            float rush=Mathf.SmoothStep(0,1,Mathf.InverseLerp(6,68,speed));
            float gust=1+.09f*Mathf.Sin(3.21f*time)+.07f*Mathf.Sin(4.98f*time);
            float gain=landed?0:Mathf.Lerp(.073f,.41f,rush)*mix*gust;
            wind.volume=Mathf.MoveTowards(wind.isPlaying?wind.volume:0,gain,Mathf.Min(.10f,Time.deltaTime)*1.25f);
            wind.pitch=.76f+.59f*rush+.08f*(gust-1);
            if(!wind.isPlaying&&wind.volume>0)wind.Play();
        }
        static AudioClip Generate()
        {
            const int rate=16000,length=rate*3,fade=rate/8;
            var samples=new float[length];
            float low=0,mid=0,slow=0;
            var rng=new System.Random(39173);
            for(int i=0;i<length+fade;i++)
            {
                float white=(float)(2*rng.NextDouble()-1);
                low+=(white-low)*.115f;
                mid+=(white-mid)*.38f;
                slow+=(low-slow)*.022f;
                float air=(low-slow)*1.43f+(mid-low)*.32f;
                float sample=air/(1+.73f*Mathf.Abs(air));
                if(i<length)samples[i]=sample;
                else samples[i-length]=Mathf.Lerp(sample,samples[i-length],(i-length)/(float)fade);
            }
            var result=AudioClip.Create("BattleSpace / slipstream",length,1,rate,false);
            result.hideFlags=HideFlags.DontSave;
            result.SetData(samples,0);
            return result;
        }
        internal void Clear()
        {
            if(wind){wind.Stop();wind.clip=null;}
            if(own)Object.Destroy(own);
            own=null;
        }
    }
}
