using System;
using GrannyCoop.World;
using UnityEngine;
using UnityEngine.Bindings;

namespace GrannyCoop.Voice
{
    /// <summary>Plays the voice of one teammate, either at a position in the world or in 2D.</summary>
    internal sealed class VoiceSource
    {
        private const float GlideRate = 8;
        private const int TailFrames = 12; // Lets the reverb fade out after the last word.

        private readonly GameObject holder;
        private readonly AudioSource source;
        private readonly AudioClip clip;
        private readonly VoiceRing ring;
        private readonly VoiceFilter filter = new VoiceFilter();
        private readonly float[] silence = new float[VoiceCodec.FrameSamples];
        private Vector3 wantedPlace;
        private float wantedVolume;
        private int tail;

        /// <summary>Returns null if the clip could not be created.</summary>
        public static VoiceSource Create(string name)
        {
            AudioClip clip = OwnSound.Create("Voice of " + name, VoiceRing.Length, VoiceCodec.Rate);
            return clip == null ? null : new VoiceSource(name, clip);
        }

        private unsafe VoiceSource(string name, AudioClip clip)
        {
            this.clip = clip;
            ring = new VoiceRing((samples, at) =>
            {
                fixed (float* start = samples)
                {
                    ManagedSpanWrapper span = new ManagedSpanWrapper(start, samples.Length);
                    AudioClip.SetData_Injected(clip.m_CachedPtr, ref span, at);
                }
            });
            holder = new GameObject("Voice of " + name);
            UnityEngine.Object.DontDestroyOnLoad(holder);
            source = holder.AddComponent<AudioSource>();
            source.clip = clip;
            source.loop = true;
            IntPtr own = source.m_CachedPtr;
            AudioSource.set_ignoreListenerPause_Injected(own, true);
            AudioSource.set_bypassReverbZones_Injected(own, true);
            AudioSource.set_dopplerLevel_Injected(own, 0);
            AudioSource.set_spread_Injected(own, 30);
            AudioSource.set_priority_Injected(own, 16);
            // The volume already includes the distance, so Unity's own falloff is disabled.
            AudioSource.set_minDistance_Injected(own, 1000);
            AudioSource.set_maxDistance_Injected(own, 1001);
            source.volume = 0;
            source.Play();
        }

        public bool Exists => holder != null;
        public int Waiting => ring.Waiting;

        public void Say(float[] samples)
        {
            filter.Apply(samples);
            ring.Add(samples);
            tail = TailFrames;
        }

        /// <param name="place">Null plays the voice in 2D.</param>
        public void Put(Vector3? place, float volume, float cutoff, float room, bool atOnce)
        {
            source.spatialBlend = place == null ? 0 : 1;
            wantedPlace = place ?? Vector3.zero;
            wantedVolume = volume;
            filter.Cutoff = cutoff;
            filter.Room = room;
            if (!atOnce) return;
            holder.transform.position = wantedPlace;
            source.volume = volume;
        }

        public void Update()
        {
            ring.Advance(AudioSource.get_timeSamples_Injected(source.m_CachedPtr));
            if (tail > 0 && ring.Waiting < VoiceCodec.FrameSamples)
            {
                tail--;
                Array.Clear(silence, 0, silence.Length);
                filter.Apply(silence);
                if (ring.Waiting > 0) ring.Add(silence);
            }
            // Moves smoothly when the path changes, for example when a door opens.
            float share = 1 - Mathf.Exp(-GlideRate * Time.unscaledDeltaTime);
            holder.transform.position = Vector3.Lerp(holder.transform.position, wantedPlace, share);
            source.volume = Mathf.Lerp(source.volume, wantedVolume, share);
        }

        public void Remove()
        {
            if (holder != null) UnityEngine.Object.Destroy(holder);
            if (clip != null) UnityEngine.Object.Destroy(clip);
        }
    }
}
