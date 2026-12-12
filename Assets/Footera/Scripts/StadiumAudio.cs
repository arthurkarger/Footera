using System;
using UnityEngine;

namespace Footera
{
    // Original synthesized placeholder audio: created once, no streaming, downloads or per-frame DSP.
    internal sealed class StadiumAudio : IDisposable
    {
        const int Rate=22050;
        readonly AudioSource ambience, reactions, effects, referee;
        readonly AudioClip crowd, cheer, gasp, whistle, fullTime, net, post, bounce, step;
        readonly AudioClip[] taps=new AudioClip[3], kicks=new AudioClip[3], shots=new AudioClip[3];
        readonly AudioClip[] recordedPass=new AudioClip[2], recordedShot=new AudioClip[2], recordedReceive=new AudioClip[2], recordedBounce=new AudioClip[2], recordedPost=new AudioClip[2];
        readonly AudioClip[] recordedSave=new AudioClip[2];
        readonly AudioClip recordedCheer, recordedGasp, recordedWhistle;
        readonly uint[] motion=new uint[22];
        readonly System.Random variation=new System.Random(8701);
        Phase phase;
        uint whistles,postSequence,bounceSequence,netSequence;
        int score;
        float excitement, touchCooldown, footDistance, reactionCooldown;
        bool disposed;
        float crowdCheck;
        int crowdSample;
        readonly bool recordedCrowd;

        public StadiumAudio(Transform parent,MatchModel model)
        {
            // Keep the stadium bed audible even when many short effects compete for voices.
            ambience=Source(parent,"Torcida ambiente",true,32);
            reactions=Source(parent,"Reações da torcida",false,115);
            effects=Source(parent,"Bola e campo",false,100);
            referee=Source(parent,"Árbitro",false,60);
            var recording=Resources.Load<AudioClip>("Audio/StadiumCrowd");
            recordedCrowd=recording!=null;
            crowd=recordedCrowd?recording:MakeCrowd("Torcida · ambiente",14,331,false,false);
            // The edited circular recording is the sole crowd source when present.
            // Reactions change its energy rather than introduce synthetic voices.
            if(!recordedCrowd)
            {
                cheer=MakeCrowd("Torcida · gol",4.8f,901,true,false);
                gasp=MakeCrowd("Torcida · oportunidade",2.0f,123,false,true);
            }
            else { cheer=null;gasp=null; }
            recordedCheer=Resources.Load<AudioClip>("Audio/GoalCheer");
            recordedGasp=Resources.Load<AudioClip>("Audio/CrowdGasp");
            recordedWhistle=Resources.Load<AudioClip>("Audio/Whistle");
            whistle=MakeWhistle(false);
            fullTime=MakeWhistle(true);
            net=MakeNetSound();
            post=Impact("Trave",.48f,580,.22f,616,1);
            bounce=Impact("Quique",.14f,100,.31f,907,0);
            step=Impact("Passo na grama",.095f,76,.55f,678,0);
            for(int i=0;i<3;i++)
            {
                taps[i]=Impact("Toque "+i,.09f,135+i*13,.25f,(uint)(41+i),0);
                kicks[i]=Impact("Passe "+i,.14f,112+i*12,.39f,(uint)(72+i),0);
                shots[i]=Impact("Chute "+i,.20f,82+i*11,.43f,(uint)(155+i),0);
            }
            LoadPair(recordedPass,"Pass");
            LoadPair(recordedShot,"Shot");
            LoadPair(recordedReceive,"Receive");
            LoadPair(recordedBounce,"Bounce");
            LoadPair(recordedPost,"Post");
            LoadPair(recordedSave,"Save");
            ambience.clip=crowd;
            ambience.loop=true;
            ambience.volume=recordedCrowd?.48f:.18f;
            ambience.Play();
            Reset(model);
        }

        static AudioSource Source(Transform parent,string name,bool loop,int priority)
        {
            var go=new GameObject(name);
            go.transform.SetParent(parent,false);
            var source=go.AddComponent<AudioSource>();
            source.playOnAwake=false;
            source.loop=loop;
            source.spatialBlend=0;
            source.priority=priority;
            source.dopplerLevel=0;
            return source;
        }

        public void Reset(MatchModel m)
        {
            phase=m.State;
            whistles=m.Whistles;
            score=m.Goals[0]+m.Goals[1];
            postSequence=m.PostSoundSequence;
            bounceSequence=m.BounceSoundSequence;
            netSequence=m.NetImpactSequence;
            for(int i=0;i<22;i++)motion[i]=m.Players[i].Motion.Sequence;
            excitement=touchCooldown=footDistance=reactionCooldown=0;
            reactions.Stop();effects.Stop();referee.Stop();
            // Do not reset or stop the crowd when restarting a match.
        }

        void Effect(AudioClip clip,float volume,float pan=0)
        {
            effects.pitch=.94f+(float)variation.NextDouble()*.12f;
            effects.panStereo=Mathf.Clamp(pan,-.28f,.28f);
            effects.PlayOneShot(clip,volume);
        }

        AudioClip Pick(AudioClip[] clips) => clips[variation.Next(clips.Length)];
        static void LoadPair(AudioClip[] clips,string name)
        {
            for(int i=0;i<clips.Length;i++) clips[i]=Resources.Load<AudioClip>("Audio/"+name+(i+1));
        }
        AudioClip RecordedOr(AudioClip[] clips,AudioClip fallback)
        {
            int i=variation.Next(clips.Length);
            return clips[i]!=null?clips[i]:clips[1-i]!=null?clips[1-i]:fallback;
        }

        void React(AudioClip clip,float volume,float energy)
        {
            excitement=Mathf.Max(excitement,energy);
            if(clip==null || reactionCooldown>0 || reactions.isPlaying)return;
            reactions.PlayOneShot(clip,volume);
            reactionCooldown=Mathf.Max(.8f,clip.length+.15f);
        }

        void Chance(float volume,float energy)
        {
            React(recordedGasp!=null?recordedGasp:gasp,volume,energy);
        }

        void Blow(float volume)
        {
            referee.PlayOneShot(recordedWhistle!=null?recordedWhistle:whistle,volume);
        }

        public void Observe(MatchModel m,float dt)
        {
            touchCooldown=Mathf.Max(0,touchCooldown-dt);
            reactionCooldown=Mathf.Max(0,reactionCooldown-dt);
            excitement=Mathf.Max(0,excitement-dt*.23f);
            int now=m.Goals[0]+m.Goals[1];
            bool goal=now>score;
            if(goal)
            {
                reactionCooldown=0;
                reactions.Stop();
                React(recordedCheer!=null?recordedCheer:cheer,.78f,1);
            }
            bool whistleEvent=whistles!=m.Whistles;
            bool finished=phase!=m.State && m.State==Phase.Finished;
            bool started=phase!=m.State && m.State==Phase.Playing && m.Stage==BoundaryStage.None;
            whistles=m.Whistles;
            if(finished)referee.PlayOneShot(fullTime,.65f);
            else if(whistleEvent || goal || started)
                Blow(whistleEvent?(m.Ready?.51f:.76f):goal?.47f:.57f);
            phase=m.State;
            if(m.NetImpactSequence!=netSequence)
            {
                netSequence=m.NetImpactSequence;
                Effect(net,Mathf.Lerp(.32f,.95f,m.NetImpactStrength),m.NetImpactPoint.Z/18f);
            }
            if(m.PostSoundSequence!=postSequence)
            {
                postSequence=m.PostSoundSequence;
                Effect(RecordedOr(recordedPost,post),.70f);
                Chance(.50f,.85f);
            }
            if(m.BounceSoundSequence!=bounceSequence)
            {
                bounceSequence=m.BounceSoundSequence;
                Effect(RecordedOr(recordedBounce,bounce),.26f);
            }
            for(int i=0;i<22;i++)
            {
                var p=m.Players[i];var action=p.Motion;
                if(action.Sequence==motion[i])continue;
                motion[i]=action.Sequence;
                if(goal || m.State==Phase.Finished)continue;
                float pan=Mathf.Clamp((action.Point.X-m.Ball.X)/40f,-.28f,.28f);
                switch(action.Kind)
                {
                    case MotionKind.Touch:
                        if(touchCooldown<=0){Effect(Pick(taps),.24f,pan);touchCooldown=.08f;}
                        break;
                    case MotionKind.Chest:
                    case MotionKind.Thigh:
                    case MotionKind.HeadControl:
                    case MotionKind.Receive:
                    case MotionKind.Intercept:
                        if(touchCooldown<=0){Effect(RecordedOr(recordedReceive,Pick(taps)),.33f,pan);touchCooldown=.08f;}
                        break;
                    case MotionKind.Header:
                    case MotionKind.Pass:
                    case MotionKind.DrivenPass:
                    case MotionKind.LoftThrough:
                    case MotionKind.LowCross:
                    case MotionKind.FirstPass:
                    case MotionKind.Through:
                    case MotionKind.Loft:
                    case MotionKind.Cross:
                        Effect(RecordedOr(recordedPass,Pick(kicks)),.52f,pan);break;
                    case MotionKind.PowerShot:
                    case MotionKind.Drive:
                    case MotionKind.Inside:
                    case MotionKind.Low:
                    case MotionKind.Chip:
                    case MotionKind.Volley:
                    case MotionKind.FirstShot:
                        Effect(RecordedOr(recordedShot,Pick(shots)),.76f,pan);
                        if(Math.Abs(m.Ball.X)>25)
                        {
                            excitement=Mathf.Max(excitement,.62f);
                            if(recordedGasp==null)Chance(.34f,.62f);
                        }
                        break;
                    case MotionKind.Punch:
                    case MotionKind.Parry:
                    case MotionKind.Catch:
                    case MotionKind.Block:
                        Effect(RecordedOr(recordedSave,Pick(kicks)),.54f,pan);
                        if(Math.Abs(m.Ball.X)>32)Chance(.42f,.72f);
                        break;
                    case MotionKind.Fall:
                    case MotionKind.Bump:
                        Effect(bounce,.24f,pan);break;
                    case MotionKind.Miss:
                        if(Math.Abs(action.Point.X)>30)Chance(.46f,.72f);
                        break;
                }
            }
            if(m.State==Phase.Playing)
            {
                var p=m.Players[m.Selected];
                float speed=p.Velocity.Length();
                if(speed>1.5f)
                {
                    footDistance+=speed*dt;
                    if(footDistance>=1.12f)
                    {
                        footDistance-=1.12f;
                        Effect(step,.08f+Mathf.Min(speed/10,.9f)*.08f);
                    }
                }
                else footDistance=0;
            }
            else footDistance=0;
            score=now;
        }

        public void UpdateMix(MatchModel m,float dt)
        {
            // Native looping plays the circular mix without timing it against match time.
            // Recover from a stopped audio source after mobile audio interruptions.
            crowdCheck+=dt;
            if(crowdCheck>=.5f)
            {
                crowdCheck=0;
                if(Application.isFocused && !AudioListener.pause)
                {
                    if(ambience.isPlaying) crowdSample=ambience.timeSamples;
                    else if(crowd.loadState==AudioDataLoadState.Loaded)
                    {
                        ambience.loop=true;
                        ambience.timeSamples=Mathf.Clamp(crowdSample,0,crowd.samples-1);
                        ambience.Play();
                    }
                }
            }
            float attack=Mathf.Clamp01((Math.Abs(m.Ball.X)-22)/28f);
            float danger=m.State==Phase.Playing?attack*(Math.Abs(m.Ball.Y)<19?1:.55f):0;
            float target=recordedCrowd?(.48f+danger*.20f+excitement*.24f):(.18f+danger*.15f+excitement*.20f);
            // Keep the continuous stadium bed underneath recorded reactions.
            if(reactions.isPlaying)target*=.62f;
            ambience.volume=Mathf.Lerp(ambience.volume,target,1-Mathf.Exp(-3.4f*dt));
        }

        static float Noise(ref uint state)
        {
            state^=state<<13;state^=state>>17;state^=state<<5;
            return (state&0x00ffffffu)/8388608f-1;
        }

        static AudioClip Clip(string name,float[] data)
        {
            var clip=AudioClip.Create(name,data.Length,1,Rate,false);
            clip.SetData(data,0);
            return clip;
        }

        static AudioClip MakeCrowd(string name,float seconds,uint seed,bool celebration,bool chance)
        {
            var data=new float[Mathf.CeilToInt(seconds*Rate)];
            float low=0,mid=0,high=0;
            float phase1=0,phase2=0,phase3=0;
            for(int i=0;i<data.Length;i++)
            {
                float t=i/(float)Rate;
                float n=Noise(ref seed);
                low+=.023f*(n-low);
                mid+=.14f*(n-mid);
                high+=.46f*(n-high);
                float swell=.76f+.14f*Mathf.Sin(t*1.13f)+.10f*Mathf.Sin(t*2.77f+.8f);
                float voice=.60f+.40f*Mathf.Sin(t*4.1f+low*9);
                phase1+=(145+low*75+15*Mathf.Sin(t*4.3f))*2*Mathf.PI/Rate;
                phase2+=(212+mid*48+19*Mathf.Sin(t*2.7f))*2*Mathf.PI/Rate;
                phase3+=(315+low*115+22*Mathf.Sin(t*3.6f))*2*Mathf.PI/Rate;
                float murmur=(mid-low)*1.65f+(high-mid)*.46f+low*1.40f;
                float voices=(Mathf.Sin(phase1)+Mathf.Sin(phase2)*.75f+Mathf.Sin(phase3)*.45f)*.055f*voice;
                float envelope=1;
                if(celebration || chance)
                {
                    envelope=Mathf.Clamp01(t/(celebration?.17f:.25f))*
                        Mathf.Pow(Mathf.Clamp01(1-t/seconds),celebration?.65f:1.6f);
                    murmur*=celebration?1.55f:1.22f;
                    voices*=celebration?2.2f:1.5f;
                }
                data[i]=Mathf.Clamp((murmur+voices)*swell*envelope,-.9f,.9f);
            }
            if(!celebration && !chance)
            {
                // Join the loop using a short equal-weight overlap, with a continuous boundary.
                int overlap=Rate/4;
                var loop=new float[data.Length-overlap];
                for(int i=0;i<loop.Length;i++)loop[i]=data[i];
                for(int i=0;i<overlap;i++)
                {
                    float a=i/(float)(overlap-1);
                    loop[i]=Mathf.Lerp(data[loop.Length+i],data[i],a);
                }
                data=loop;
            }
            return Clip(name,data);
        }

        static AudioClip Impact(string name,float duration,float frequency,float noiseMix,uint seed,int metallic)
        {
            var data=new float[Mathf.CeilToInt(duration*Rate)];
            float low=0;
            for(int i=0;i<data.Length;i++)
            {
                float t=i/(float)Rate;
                float n=Noise(ref seed);
                low+=.20f*(n-low);
                float attack=Mathf.Clamp01(t/.002f);
                float envelope=attack*Mathf.Exp(-t/(duration*.19f));
                float body=Mathf.Sin(2*Mathf.PI*frequency*t*(1-.30f*t/duration));
                float click=(n*.35f+low*.65f)*noiseMix;
                if(metallic!=0)
                    body=.60f*Mathf.Sin(2*Mathf.PI*frequency*t)+.29f*Mathf.Sin(2*Mathf.PI*frequency*2.43f*t)+.11f*Mathf.Sin(2*Mathf.PI*frequency*4.18f*t);
                data[i]=Mathf.Clamp((body*(1-noiseMix)+click)*envelope,-1,1);
            }
            return Clip(name,data);
        }

        static AudioClip MakeNetSound()
        {
            // Short fabric snap, low ball thump and decaying mesh rustle.
            const float duration=.64f;
            var data=new float[Mathf.CeilToInt(duration*Rate)];
            uint seed=318;
            float low=0,mid=0,slow=0;
            for(int i=0;i<data.Length;i++)
            {
                float t=i/(float)Rate;
                float n=Noise(ref seed);
                low+=.045f*(n-low);
                mid+=.32f*(n-mid);
                slow+=.012f*(n-slow);
                float attack=Mathf.Clamp01(t/.004f);
                float snap=(mid-low)*1.30f*Mathf.Exp(-t*37f);
                float thump=.47f*Mathf.Sin(2*Mathf.PI*(83*t-27*t*t))*Mathf.Exp(-t*29f);
                float flutter=.58f+.42f*Mathf.Sin(t*87f+slow*6);
                float rustle=((mid-low)*.8f+(n-mid)*.20f)*flutter*Mathf.Exp(-t*7.8f);
                float tail=Mathf.Clamp01((duration-t)/.045f);
                data[i]=Mathf.Clamp((snap+thump+rustle)*attack*tail,-.95f,.95f);
            }
            return Clip("Rede · impacto e tecido",data);
        }

        static AudioClip MakeWhistle(bool ending)
        {
            float duration=ending?1.15f:.27f;
            var data=new float[Mathf.CeilToInt(duration*Rate)];
            float phase=0;
            uint seed=905;
            for(int i=0;i<data.Length;i++)
            {
                float t=i/(float)Rate;
                float local=ending?t%.38f:t;
                float length=ending?.23f:.27f;
                float envelope=Mathf.Clamp01(local/.013f)*Mathf.Clamp01((length-local)/.035f);
                phase+=2*Mathf.PI*(2630+110*Mathf.Sin(t*77)+55*Noise(ref seed))/Rate;
                data[i]=(Mathf.Sin(phase)*.65f+Mathf.Sin(phase*1.48f)*.20f)*envelope;
            }
            return Clip(ending?"Apito final":"Apito",data);
        }

        public void Dispose()
        {
            if(disposed)return;
            disposed=true;
            ambience.Stop();reactions.Stop();effects.Stop();referee.Stop();
            ambience.clip=null;
            if(!recordedCrowd) UnityEngine.Object.Destroy(crowd);
            else Resources.UnloadAsset(crowd);
            foreach(var clip in new[]{cheer,gasp,whistle,fullTime,net,post,bounce,step})
                if(clip!=null) UnityEngine.Object.Destroy(clip);
            foreach(var list in new[]{taps,kicks,shots})foreach(var clip in list)UnityEngine.Object.Destroy(clip);
            foreach(var list in new[]{recordedPass,recordedShot,recordedReceive,recordedBounce,recordedPost,recordedSave})
                foreach(var clip in list) if(clip!=null) Resources.UnloadAsset(clip);
            foreach(var clip in new[]{recordedCheer,recordedGasp,recordedWhistle})
                if(clip!=null) Resources.UnloadAsset(clip);
        }
    }
}
