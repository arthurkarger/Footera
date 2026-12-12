using System;
using System.Collections.Generic;
using UnityEngine;

namespace Footera
{
    // A single persistent playlist, independent of the stadium and match simulation.
    public sealed class MenuSoundtrack : MonoBehaviour
    {
        const float Crossfade = 4f, MenuFade = .65f, MusicVolume = .55f;
        static readonly string[] Names = {
            "tangled_ribbons", "sound_is_touch", "burning_through_the_haze",
            "asphalt_kickoff", "limitless_blue", "Violet-Drift"
        };
        static MenuSoundtrack instance;
        readonly List<AudioClip> tracks = new List<AudioClip>(6);
        readonly List<int> bag = new List<int>(6);
        readonly System.Random random = new System.Random();
        AudioSource current, incoming;
        int last = -1, cursor;
        bool wanted, sleeping, crossing;
        float level, elapsed, duration;

        internal static MenuSoundtrack Ensure()
        {
            if(instance) return instance;
            var root = new GameObject("Footera - Menu soundtrack");
            instance = root.AddComponent<MenuSoundtrack>();
            DontDestroyOnLoad(root);
            return instance;
        }

        void Awake()
        {
            current = Source("Music A");
            incoming = Source("Music B");
            foreach(string name in Names)
            {
                var clip = Resources.Load<AudioClip>("Audio/MenuMusic/" + name);
                if(clip) tracks.Add(clip);
                else Debug.LogWarning("Footera menu track missing: " + name);
            }
        }

        AudioSource Source(string name)
        {
            var child = new GameObject(name);
            child.transform.SetParent(transform,false);
            var source = child.AddComponent<AudioSource>();
            source.playOnAwake = false;
            source.loop = false;
            source.spatialBlend = 0;
            source.volume = 0;
            source.priority = 96;
            return source;
        }

        int NextTrack()
        {
            if(cursor >= bag.Count)
            {
                bag.Clear();
                for(int i=0;i<tracks.Count;i++) bag.Add(i);
                for(int i=bag.Count-1;i>0;i--)
                {
                    int j=random.Next(i+1);
                    int temp=bag[i];bag[i]=bag[j];bag[j]=temp;
                }
                // Never repeat at the boundary between two shuffled cycles.
                if(bag.Count>1 && bag[0]==last)
                {
                    int j=random.Next(1,bag.Count);
                    int temp=bag[0];bag[0]=bag[j];bag[j]=temp;
                }
                cursor=0;
            }
            last=bag[cursor++];
            return last;
        }

        void PlayNext(AudioSource source)
        {
            source.Stop();
            source.clip=tracks[NextTrack()];
            source.volume=0;
            source.Play();
        }

        internal void SetMenu(bool active)
        {
            wanted=active;
            if(!active || tracks.Count==0) return;
            if(sleeping)
            {
                current.UnPause();
                if(crossing) incoming.UnPause();
                sleeping=false;
            }
            if(!current.clip && !crossing) PlayNext(current);
        }

        void Update()
        {
            if(tracks.Count==0 || sleeping || AudioListener.pause || !Application.isFocused) return;
            float dt=Time.unscaledDeltaTime;
            level=Mathf.MoveTowards(level,wanted?1:0,dt/MenuFade);
            if(!wanted && level<=0)
            {
                current.volume=incoming.volume=0;
                current.Pause();
                if(crossing) incoming.Pause();
                sleeping=true;
                return;
            }
            if(wanted && !crossing)
            {
                if(!current.clip || !current.isPlaying) PlayNext(current);
                else if(tracks.Count>1)
                {
                    float remaining=(current.clip.samples-current.timeSamples)/(float)current.clip.frequency;
                    if(remaining>0 && remaining<=Crossfade)
                    {
                        PlayNext(incoming);
                        crossing=true;
                        duration=Mathf.Max(.05f,remaining);
                        elapsed=0;
                    }
                }
            }

            if(crossing)
            {
                // Use equal-power envelopes so there is no audible dip in the middle.
                elapsed+=dt;
                float t=Mathf.Clamp01(elapsed/duration);
                if(!current.isPlaying) t=1;
                current.volume=MusicVolume*level*Mathf.Cos(t*Mathf.PI*.5f);
                incoming.volume=MusicVolume*level*Mathf.Sin(t*Mathf.PI*.5f);
                if(t>=1)
                {
                    current.Stop();
                    current.clip=null;
                    var swap=current;current=incoming;incoming=swap;
                    crossing=false;
                }
            }
            else current.volume=MusicVolume*level;
        }

        void OnDestroy()
        {
            if(instance==this) instance=null;
        }
    }
}
