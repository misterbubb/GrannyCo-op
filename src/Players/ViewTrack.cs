using System.Collections.Generic;
using GrannyCoop.Net;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Players
{
    /// <summary>A snapshot of a player's view: which of the game's cameras, and its position and rotation.</summary>
    internal struct ViewSample
    {
        public float Time;
        public byte Camera;
        public Vector3 Position;
        public Quaternion Rotation;
    }

    /// <summary>
    /// The recent views of a teammate. They arrive in steps and are played back with a small delay, so there is
    /// always a next one to interpolate to.
    /// </summary>
    internal sealed class ViewTrack
    {
        private const float Delay = 0.1f;
        private const float MaxDrift = 0.4f;
        private const float CutDistance = 3;
        private const int Capacity = 40;

        private readonly List<ViewSample> samples = new List<ViewSample>();
        private float arrived, playhead;

        public static void Write(ByteWriter writer)
        {
            byte camera = GameCameras.Active;
            Transform view = GameCameras.Find(camera)?.transform;
            writer.Float(Time.unscaledTime).Byte(camera);
            writer.Vector(view == null ? Vector3.zero : view.position).Rotation(view == null ? Quaternion.identity
                : view.rotation);
        }

        public void Read(ByteReader reader)
        {
            ViewSample sample = new ViewSample { Time = reader.Float(), Camera = reader.Byte(),
                Position = reader.Vector(), Rotation = reader.Rotation() };
            if (sample.Camera == GameCameras.None
                || (samples.Count > 0 && sample.Time <= samples[samples.Count - 1].Time))
            {
                return;
            }
            samples.Add(sample);
            if (samples.Count > Capacity) samples.RemoveAt(0);
            arrived = Time.unscaledTime;
        }

        /// <summary>The latest camera reported by this teammate's machine.</summary>
        public byte Camera => samples.Count == 0 ? GameCameras.None : samples[samples.Count - 1].Camera;

        /// <summary>The position of that camera, or null before the first update.</summary>
        public Vector3? Place => samples.Count == 0 ? null : samples[samples.Count - 1].Position;

        /// <summary>
        /// Advances playback and returns the current view. Returns false until the first one has arrived.
        /// </summary>
        public bool Advance(float seconds, out ViewSample view)
        {
            view = default;
            if (samples.Count == 0) return false;
            float wanted = samples[samples.Count - 1].Time + (Time.unscaledTime - arrived) - Delay;
            float drift = wanted - playhead;
            playhead = Mathf.Abs(drift) > MaxDrift ? wanted
                : playhead + seconds * (1 + Mathf.Clamp(drift, -0.2f, 0.2f));

            while (samples.Count > 2 && samples[1].Time <= playhead) samples.RemoveAt(0);
            view = samples[0];
            if (samples.Count == 1) return true;
            ViewSample next = samples[1];
            float part = Mathf.Clamp01((playhead - view.Time) / (next.Time - view.Time));
            if (view.Camera != next.Camera || Vector3.Distance(view.Position, next.Position) > CutDistance)
            {
                if (part >= 1) view = next;
                return true;
            }
            view.Position = Vector3.Lerp(view.Position, next.Position, part);
            view.Rotation = Quaternion.Slerp(view.Rotation, next.Rotation, part);
            return true;
        }
    }
}
