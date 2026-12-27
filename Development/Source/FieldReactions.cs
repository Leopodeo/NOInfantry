using System;
using UnityEngine;

namespace NOInfantry.Squads
{
    // One finite conversation around the listener. A dozen soldiers changing
    // state in the same frame shouldn't sound like twelve different radios.
    internal static class FieldReactions
    {
        private struct Channel { internal float All,Words; internal uint Squad; }
        private static readonly Channel[] Recent=new Channel[32];
        private static readonly float[] After=new float[(int)Reaction.Count];
        private static readonly float[] Rest={5.5f,3.8f,3.6f,3.6f,.67f,1.3f,3.3f,8.5f,7f,9f,8f,1.4f,3.5f};
        private static float last,word,breath;
        internal static int Spoken {get; private set;}

        internal static void Reset()
        {
            last=word=breath=0;
            Array.Clear(Recent,0,Recent.Length);Array.Clear(After,0,After.Length);
        }
        internal static bool Say(Squad squad,int slot,Transform body,Reaction cue,bool cabin=false)
        {
            if(!CharacterRecordings.Finished||Plugin.SoldierGain?.Value<=0||squad==null||
               squad.Vehicle==null||body==null||slot<0||cue>=Reaction.Count)return false;
            float time=Time.time;
            if(time<last)Reset();
            last=time;
            bool effort=cue==Reaction.Groan||cue==Reaction.Hit||cue==Reaction.Land;
            bool pain=cue==Reaction.Groan||cue==Reaction.Hit||cue==Reaction.Hurt;
            if(time<(effort?breath:word)||time<After[(int)cue])return false;
            uint id=squad.Vehicle.persistentID.Id;
            ref var prior=ref Recent[(int)((id^(id>>9))&31u)];
            if(prior.Squad==id&&((!pain&&time<prior.All)||(!effort&&time<prior.Words)))return false;
            float range=effort?28f:cue==Reaction.Contact||cue==Reaction.Exit||cue==Reaction.Jump?59f:44f;
            Vector3 at=body.position+Vector3.up*(cue==Reaction.Land?1.06f:1.41f);
            if(!FieldAudio.Within(at,range))return false;
            var clip=CharacterRecordings.Take(squad.VisualFaction(),id,slot,cue);
            if(clip==null)return false;
            float volume=effort?.47f:cue==Reaction.Ready||cue==Reaction.Cover?.50f:.70f;
            if(!FieldAudio.Play(Recording.Cloth,at,FieldAudio.Bus.Call,volume,range,
               enclosed:cabin,specific:clip,follow:body))return false;
            if(!effort)word=time+Mathf.Max(1.46f,clip.length+.32f);
            breath=time+(effort?.52f:.27f);
            After[(int)cue]=time+Rest[(int)cue];
            if(prior.Squad!=id)prior=default;
            prior.Squad=id;prior.All=time+(effort?.67f:1f);
            if(!effort)prior.Words=time+2.35f;
            Spoken++;
            return true;
        }

        internal static void Rescued(Squad squad)
        {
            if(squad?.Members==null||!CharacterRecordings.Finished)return;
            for(int i=0;i<squad.Members.Length;i++)
            {
                var m=squad.Members[i];
                if(m==null||m.Part==null||m.Part.hitPoints<=0||m.Model.Dead||FieldOperators.Detached(m))continue;
                Say(squad,i,m.Part.transform,Reaction.Rescue);
                break;
            }
        }
    }

    // Lives on the existing soldier view, even when it is off screen. Observe
    // transitions in the actual deployment state, rather than a chain of
    // timers. A camera cut, LOD switch or network correction isn't a jump.
    internal struct SoldierSound
    {
        private enum State:byte { None, Quiet, Seated, Boarding, Inside, Clear, Jump, Rope, Canopy, Touch, Gather }
        private State last;
        private float hp,lastAt,rustle,nextSlide,nextMove,motion;
        private bool walking,contact,cover;
        private int quietFrames;
        internal bool Near {get;private set;}
        internal static int Opened,Touchdowns,Slides,Departed,Steps,Reactions,Uniforms;

        private static State Phase(Squad s,int index,bool inside)
        {
            if(s.Mode==SquadMode.Paradropping&&s.Flight!=null)
            {
                switch(s.Flight.Members[index].Phase)
                {
                    case FlightPhase.Waiting:return State.Inside;
                    case FlightPhase.Roping:return State.Rope;
                    case FlightPhase.Falling:return State.Jump;
                    case FlightPhase.Chute:return State.Canopy;
                    case FlightPhase.Landing:return State.Touch;
                    case FlightPhase.Assembling:return State.Gather;
                    default:return State.Quiet;
                }
            }
            if(s.Mode==SquadMode.Airborne)return State.Canopy;
            if(s.Mode==SquadMode.ExternalLift)return State.Rope;
            if(s.Mode==SquadMode.Deploying)return inside?State.Inside:State.Clear;
            if(s.Mode==SquadMode.Boarding)return inside?State.Boarding:State.Quiet;
            return s.Mode==SquadMode.Carried?State.Seated:State.Quiet;
        }
        private static bool Sound(Recording cue,Transform body,float volume,float range,
           bool cabin=false,float delay=0,float height=.91f,FieldAudio.Bus bus=FieldAudio.Bus.Hardware)
        {
            return FieldAudio.Play(cue,body.position+Vector3.up*height,bus,volume,range,
               1,.061f,cabin,delay,follow:body);
        }
        private static void Land(Squad owner,int slot,Transform body,bool fromChute)
        {
            Vector3 p=body.position;
            var terrain=InfantryFootsteps.Ground(p);
            bool soft=terrain==Recording.Turf||terrain==Recording.Gravel;
            if(FieldAudio.Play(soft?Recording.TouchEarth:Recording.TouchHard,p,FieldAudio.Bus.Hardware,.58f,49f,1,.082f))
            {
                Touchdowns++;
                FieldAudio.Play(terrain,p,FieldAudio.Bus.Foot,.235f,29f,.92f,.053f,false,.084f);
                FieldAudio.Play(Recording.Webbing,p+Vector3.up*.76f,FieldAudio.Bus.Clothing,.26f,20f,1f,.12f,false,.105f);
            }
            FieldReactions.Say(owner,slot,body,Reaction.Land);
            if(fromChute)FieldAudio.Play(Recording.Collapse,p+Vector3.up*1.6f,
                 FieldAudio.Bus.Air,.25f,40f,1f,.28f,false,.50f);
            else Sound(Recording.Unclip,body,.18f,18f,false,.14f);
        }
        internal void Track(Squad s,Member member,int i,Transform body,Vector3 travelled,
            float turn,bool interior,bool airframe)
        {
            Near=false;
            if(member.Model.Dead||member.Part==null||!RecordingBank.Finished)return;
            // Do the cheap listener test first. No additional rays for the
            // other 590+ members of a long-distance encounter.
            float now=Time.time;
            if(!FieldAudio.Within(body.position,s.Mode==SquadMode.Paradropping||s.Mode==SquadMode.Airborne?118f:61f))
            {last=State.None;return;}
            Near=true;
            var state=Phase(s,i,interior);
            bool fresh=last==State.None||now<lastAt||now-lastAt>.67f;
            lastAt=now;
            float health=member.Part.hitPoints;
            if(!fresh&&health>0&&hp-health>.001f&&state!=State.Seated)
            {
                if(FieldReactions.Say(s,i,body,hp-health>hp*.38f?Reaction.Hurt:Reaction.Hit,interior))Reactions++;
                Sound(Recording.Webbing,body,.225f,28f,interior);
            }
            hp=health;
            bool inside=state==State.Seated||state==State.Inside||state==State.Boarding;
            if(!fresh&&state!=last)
            {
                if(state==State.Jump||state==State.Rope||state==State.Clear)
                {
                    Departed++;
                    bool rope=state==State.Rope,free=state==State.Jump;
                    if(!rope||s.Mode!=SquadMode.ExternalLift)
                    {
                        Sound(Recording.StepOff,body,free?.48f:.28f,free?64:32,airframe||last==State.Inside,0,.24f);
                        FieldReactions.Say(s,i,body,free?Reaction.Jump:rope?Reaction.Rope:Reaction.Exit);
                    }
                    if(rope)
                    {
                        Sound(Recording.Latch,body,.26f,29,false,0,1.43f);
                        nextSlide=now+.10f;
                    }
                }
                else if(state==State.Canopy)
                {
                    if(Sound(Recording.Chute,body,.60f,116f,false,0,1.95f,FieldAudio.Bus.Air))
                    {
                        Opened++;
                        if(s.Flight?.JumpMode>0)Sound(Recording.CellInflate,body,.29f,68f,false,.21f,2.4f,FieldAudio.Bus.Air);
                    }
                }
                else if(state==State.Touch||((state==State.Gather||state==State.Quiet)&&
                   (last==State.Canopy||last==State.Rope)))
                    Land(s,i,body,last==State.Canopy);
                else if(state==State.Seated&&last==State.Boarding)
                    Sound(Recording.Buckle,body,.28f,20f,true);
                else if(state==State.Boarding)
                    Sound(Recording.Webbing,body,.22f,18f,true);
            }
            if(state==State.Rope&&s.Mode!=SquadMode.ExternalLift&&now>=nextSlide)
            {
                if(Sound(Recording.LineSlide,body,.28f,34f,false,0,1.31f,FieldAudio.Bus.Air))Slides++;
                nextSlide=now+1.12f+.21f*RecordingBank.Variation();
            }
            if(fresh){walking=false;motion=0;contact=false;cover=false;nextMove=now+2.25f;rustle=now+.1f;}
            last=state;
            if(state!=State.Seated&&state!=State.Jump&&state!=State.Canopy&&state!=State.Rope&&state!=State.Touch&&
                !Motorbikes.Riding(s)&&!FieldOperators.Detached(member))
            {
                float distance=travelled.magnitude;
                bool moving=distance>.33f*Time.deltaTime&&distance<.59f;
                bool onFoot=state==State.Quiet&&s.Mode==SquadMode.Ground;
                if(moving)
                {
                    if(!walking&&onFoot&&now>=nextMove&&s.HasDestination&&i<2)
                    {FieldReactions.Say(s,i,body,Reaction.Moving);nextMove=now+13f;}
                    quietFrames=0;walking=true;
                }
                else if(walking&&++quietFrames>=8){walking=false;nextMove=Mathf.Max(nextMove,now+1.5f);}
                bool seeing=onFoot&&s.Combat.UnderFire;
                bool sheltered=onFoot&&member.CoverPose!=null&&!moving;
                if(!fresh&&seeing&&!contact)FieldReactions.Say(s,i,body,Reaction.Contact);
                if(!fresh&&sheltered&&!cover)FieldReactions.Say(s,i,body,Reaction.Cover);
                contact=seeing;cover=sheltered;
                if(Plugin.ClothGain.Value>0&&FieldAudio.Within(body.position,18f))
                {
                    // Ignore engine motion, tiny residual foot drift, and
                    // sudden heading corrections. Quiet gestures cost less.
                    float rotation=Mathf.Abs(turn);
                    float d=(moving?distance:0f)+(inside||rotation>32f?0f:rotation*.003f);
                    motion=Mathf.Min(.84f,motion+d);
                    if(motion>.32f&&now>=rustle&&d>.001f)
                    {
                        float amount=Mathf.Clamp01(d/Mathf.Max(.001f,Time.deltaTime*3.1f));
                        float volume=.031f+.126f*amount;
                        if(Sound(Recording.Fabric,body,volume,17f,inside,0,.88f,FieldAudio.Bus.Clothing))Uniforms++;
                        motion=0;
                        rustle=now+Mathf.Lerp(.91f,.38f,amount)+RecordingBank.Variation()*.12f;
                    }
                    else if(!moving&&rotation<.1f)motion=Mathf.Max(0,motion-.25f*Time.deltaTime);
                }
            }
        }
    }
}
