using System;
using System.Collections.Generic;
using GrannyCoop.Enemies;
using GrannyCoop.Game;
using GrannyCoop.Lobby;
using GrannyCoop.Net;
using GrannyCoop.Players;
using GrannyCoop.UI;
using GrannyCoop.Versus;
using GrannyCoop.World;
using UnityEngine;

namespace GrannyCoop.Voice
{
    public enum VoiceMode { HoldToTalk, OpenMic, Off }

    /// <summary>
    /// Proximity voice chat. In the house a voice comes from its player's position and is affected by distance and
    /// walls. The AI Granny investigates voices she can hear. Players who are out hear everyone, but are only heard
    /// by each other.
    /// </summary>
    internal static class VoiceChat
    {
        // Sent when the microphone opens by itself, so the start of a word is not cut off.
        private const int EarlyFrames = 2;
        private const float StaysOpen = 0.4f;         // In seconds, so the end of a word is not cut off.
        private const float QuietestVoice = 0.012f;
        private const float TalkingSeconds = 0.25f;
        private const float ThinkInterval = 0.15f, LogInterval = 4;
        private const float AlertInterval = 2, HeardStays = 1.5f;
        private const float LineGlide = 0.25f, LineStays = 0.6f;
        private const float HiddenGain = 0.75f, HiddenCutoff = 2200;
        private const float GrannyHeadHeight = 4;
        private const float TryAgainSeconds = 10, NothingSeconds = 6;

        private sealed class Talker
        {
            public VoiceSource Source;
            public readonly VoiceCodec Codec = new VoiceCodec();
            public ushort Last;
            public bool HasLast;
            public float HeardAt = float.NegativeInfinity, Level, NextThought, NextLog;
            public float StartedAt;
            public int Lost, Late;
            public float[] LastSound = new float[VoiceCodec.FrameSamples];
        }

        private static readonly Dictionary<byte, Talker> talkers = new Dictionary<byte, Talker>();
        private static readonly float[] frame = new float[VoiceCodec.FrameSamples];
        private static readonly Queue<float[]> early = new Queue<float[]>();
        private static readonly byte[] packed = new byte[VoiceCodec.FrameBytes];
        private static readonly VoiceCodec codec = new VoiceCodec();
        private static readonly ByteWriter message = new ByteWriter();
        private static Microphone microphone;
        private static int filled;
        private static ushort sequence;
        private static float openUntil, hum;
        private static VoiceLeveller leveller = new VoiceLeveller(0);
        private static readonly VoiceMeter meter = new VoiceMeter();
        private static Heard heard;
        private static float heardVoiceAt, loudestRaw, nextLevelNote;
        private static float wantedLine, nextLine, lineShownUntil, nextAlert, nextGrannyLog;
        private static bool isMuted;
        private static string problem;
        private static float tryAgainAt;

        /// <summary>The local player's current loudness from 0 to 1, whether or not it is sent.</summary>
        public static float OwnLevel => meter.Level;
        /// <summary>The microphone is on, but nothing like a voice has come in for a while.</summary>
        public static bool HearsNothing => microphone != null && Time.unscaledTime - heardVoiceAt > NothingSeconds;
        public static bool IsSending { get; private set; }
        public static bool IsMuted => isMuted && CoopConfig.VoiceMode == VoiceMode.OpenMic;
        public static string Problem => CoopConfig.VoiceMode == VoiceMode.Off ? null : problem;

        /// <summary>
        /// The loudness at which Granny hears the local player. Null if she can't, and while they are silent, because
        /// it would reveal how near she is.
        /// </summary>
        public static float? GrannyLine =>
            IsSending && meter.Line <= 1 && Time.unscaledTime < lineShownUntil ? meter.Line : null;

        public static bool IsOverLine => GrannyLine != null && meter.IsOver;

        /// <summary>Granny has just heard the local player.</summary>
        public static bool WasHeard => Time.unscaledTime < HeardUntil;
        private static float HeardUntil { get; set; }

        public static void Register()
        {
            Session.On(Msg.Voice, Hear);
            Session.PlayerLeft += player => Forget(player.Id);
            Session.Ended += _ =>
            {
                foreach (Talker talker in talkers.Values) talker.Source?.Remove();
                talkers.Clear();
            };
        }

        /// <summary>Loudness from 0 to 1, for animations.</summary>
        public static float LevelOf(Player player)
        {
            if (player == null || player == Session.Local) return IsSending ? OwnLevel : 0;
            return talkers.TryGetValue(player.Id, out Talker talker)
                && Time.unscaledTime - talker.HeardAt < TalkingSeconds && CanHear(player) ? talker.Level : 0;
        }

        public static bool IsTalking(Player player) => player == null || player == Session.Local ? IsSending
            : talkers.TryGetValue(player.Id, out Talker talker) && Time.unscaledTime - talker.HeardAt < TalkingSeconds
                && CanHear(player);

        public static void Update()
        {
            bool hasCompany = Session.Players.Count > 1 && Session.State != SessionState.Connecting;
            bool wanted = CoopConfig.VoiceMode != VoiceMode.Off && (hasCompany || CoopMenu.ShowsVoicePage);
            if (microphone?.Problem != null)
            {
                // The device may be plugged in again.
                problem = microphone.Problem;
                microphone.Stop();
                microphone = null;
                tryAgainAt = Time.unscaledTime + TryAgainSeconds;
            }
            if (microphone != null && (!wanted || microphone.Name != CoopConfig.Microphone))
            {
                microphone.Stop();
                microphone = null;
                problem = null;
                tryAgainAt = 0;
            }
            if (microphone == null)
            {
                meter.Add(0, false);
                IsSending = false;
                filled = 0;
                early.Clear();
                if (wanted && Time.unscaledTime >= tryAgainAt)
                {
                    // Every microphone has its own level.
                    leveller = new VoiceLeveller(CoopConfig.VoiceOf(CoopConfig.Microphone));
                    heardVoiceAt = Time.unscaledTime;
                    microphone = new Microphone(CoopConfig.Microphone);
                }
            }
            if (CoopConfig.VoiceMode == VoiceMode.OpenMic && hasCompany && Input.GetKeyDown(CoopConfig.TalkKey)
                && !CoopMenu.IsTyping)
            {
                isMuted = !isMuted;
            }
            if (microphone != null) Record(hasCompany);
            foreach ((byte id, Talker talker) in talkers) Play(Session.Find(id), talker);
        }

        private static void Record(bool hasCompany)
        {
            while (microphone.TryRead(out short[] samples))
            {
                problem = null;
                foreach (short sample in samples)
                {
                    float value = sample / 32768f;
                    hum += (value - hum) * 0.01f; // Removes the DC offset.
                    frame[filled++] = value - hum;
                    if (filled < frame.Length) continue;
                    filled = 0;
                    Judge(hasCompany);
                }
            }
        }

        /// <summary>Processes one packet of 40 ms.</summary>
        private static void Judge(bool hasCompany)
        {
            float loudness = leveller.Apply(frame, CoopConfig.MicLevel, !SceneWatcher.InHouse);
            meter.Add(loudness, leveller.IsVoice);
            if (leveller.IsVoice) heardVoiceAt = Time.unscaledTime;
            NoteLevel();

            float now = Time.unscaledTime;
            bool isOpen;
            if (CoopConfig.VoiceMode == VoiceMode.HoldToTalk)
            {
                isOpen = Application.isFocused && Input.GetKey(CoopConfig.TalkKey) && !CoopMenu.IsTyping;
                if (isOpen) openUntil = now + 0.1f;
                isOpen = now < openUntil;
            }
            else
            {
                if (leveller.IsVoice && loudness > QuietestVoice) openUntil = now + StaysOpen;
                isOpen = !isMuted && now < openUntil;
            }

            if (!isOpen || !hasCompany)
            {
                IsSending = false;
                meter.Silence();
                early.Enqueue((float[])frame.Clone());
                while (early.Count > EarlyFrames) early.Dequeue();
                return;
            }
            if (!IsSending)
            {
                IsSending = true;
                if (CoopConfig.VoiceMode == VoiceMode.OpenMic) while (early.Count > 0) Send(early.Dequeue());
                early.Clear();
            }
            Send(frame);
            AlertGranny();
        }

        /// <summary>Logs the microphone level while testing or talking.</summary>
        private static void NoteLevel()
        {
            loudestRaw = Mathf.Max(loudestRaw, leveller.Raw);
            if (Time.unscaledTime < nextLevelNote || !IsSending && !CoopMenu.ShowsVoicePage) return;
            nextLevelNote = Time.unscaledTime + LogInterval;
            CoopLog.Info(
                $"Microphone level: loudest {VoiceMeter.Decibels(loudestRaw):F0} dB, room noise "
                + $"{VoiceMeter.Decibels(leveller.Noise):F0} dB, made {leveller.Gain:F1} times louder, meter at "
                + $"{OwnLevel:P0}");
            loudestRaw = 0;
            RememberVoice();
        }

        /// <summary>Saves the learned level, so the next game starts with it.</summary>
        private static void RememberVoice()
        {
            float known = CoopConfig.VoiceOf(CoopConfig.Microphone), now = leveller.Usual;
            if (now > 0 && Mathf.Abs(now - known) > known * 0.1f) CoopConfig.RememberVoice(CoopConfig.Microphone, now);
        }

        private static void Send(float[] samples)
        {
            (short value, byte place) = codec.Start;
            codec.Encode(samples, packed);
            message.Clear().UShort(sequence++).UShort((ushort)value).Byte(place).Byte((byte)(meter.Level * 255))
                .Bytes(packed, 0, packed.Length);
            Session.Broadcast(Msg.Voice, message, false);
        }

        /// <summary>
        /// Alerts the AI Granny if enough of a voice reaches her. Her hearing depends on the difficulty. A player
        /// Granny just listens.
        /// </summary>
        private static void AlertGranny()
        {
            Granny her = EnemySync.Granny;
            float now = Time.unscaledTime;
            if (!SceneWatcher.InHouse || GrannyMode.IsOn || Session.Local.Status != PlayerStatus.Alive
                || !Round.HasBegun || Round.DayIsEnding || her == null || !her.IsPresent || her.IsKnockedOut)
            {
                meter.Silence();
                meter.MoveLine(VoiceMeter.OutOfReach, 1);
                return;
            }

            Vector3 mouth = Ears.position;
            if (now >= nextLine)
            {
                bool isFirst = now - nextLine > 1;
                nextLine = now + ThinkInterval;
                heard = Acoustics.Between(mouth, her.Body.position + Vector3.up * GrannyHeadHeight);
                // Below 1, because Granny hears better than a player.
                float gain = Mathf.Pow(heard.Gain * (LocalPlayer.IsVisible ? 1 : HiddenGain), 0.8f);
                wantedLine = gain < 0.001f ? VoiceMeter.OutOfReach
                    : VoiceMeter.PlaceOf(Mathf.Max(QuietestVoice, LobbyRules.GrannyHearing / gain));
                if (isFirst) meter.MoveLine(wantedLine, 1);
            }
            meter.MoveLine(wantedLine, LineGlide);
            if (leveller.IsVoice) lineShownUntil = now + LineStays;

            bool isNoticed = meter.IsNoticed();
            if (now > nextGrannyLog)
            {
                nextGrannyLog = now + LogInterval;
                CoopLog.Info(
                    $"This player's voice is at {meter.Level:P0}, Granny hears it from {meter.Line:P0} on "
                    + $"({heard.Gain:P0} gets to her {heard.How}, {Vector3.Distance(mouth, her.Body.position):F1} "
                    + "away)");
            }
            if (!isNoticed) return;
            HeardUntil = now + HeardStays;
            if (now < nextAlert) return;
            nextAlert = now + AlertInterval;
            if (!Acoustics.FindFloor(mouth, out Vector3 floor)) floor = LocalPlayer.Feet;
            CoopLog.Info(
                $"Granny hears this player talking at {floor}: {meter.Level:P0}, from {meter.Line:P0} on "
                + $"({heard.How})");
            Session.SendTo(her.Owner, Msg.Noise, new ByteWriter().Vector(floor));
        }

        private static void Hear(Player sender, ByteReader reader)
        {
            ushort number = reader.UShort();
            short value = (short)reader.UShort();
            byte place = reader.Byte();
            float level = reader.Byte() / 255f;
            if (reader.Remaining != VoiceCodec.FrameBytes || sender == Session.Local) return;
            byte[] content = new byte[VoiceCodec.FrameBytes];
            for (int i = 0; i < content.Length; i++) content[i] = reader.Byte();

            if (!talkers.TryGetValue(sender.Id, out Talker talker))
            {
                talkers[sender.Id] = talker = new Talker { Source = VoiceSource.Create(sender.Name) };
                CoopLog.Info($"First words from {sender.Name}");
            }
            if (talker.Source == null || CoopConfig.VoiceMode == VoiceMode.Off) return;

            float now = Time.unscaledTime;
            bool starts = now - talker.HeardAt > TalkingSeconds;
            int step = talker.HasLast ? (short)(number - talker.Last) : 1;
            // Arrived out of order.
            if (step <= 0 && !starts)
            {
                talker.Late++;
                return;
            }
            talker.Last = number;
            talker.HasLast = true;
            if (!starts && step > 1) talker.Lost += step - 1;
            if (starts)
            {
                talker.StartedAt = now;
                talker.NextThought = 0;
            }
            talker.HeardAt = now;
            talker.Level = Mathf.Max(level, talker.Level * 0.7f);
            if (starts) PlaceVoice(sender, talker, true);
            // Fill in up to three lost packets to keep the timing.
            for (int missing = Math.Min(step - 1, 3), i = 0; i < missing && !starts; i++)
            {
                talker.LastSound = VoiceCodec.FillIn(talker.LastSound, i == 0 ? 1 : 0.5f);
                talker.Source.Say((float[])talker.LastSound.Clone());
            }
            float[] samples = new float[VoiceCodec.FrameSamples];
            talker.Codec.Decode(value, place, content, samples);
            Array.Copy(samples, talker.LastSound, samples.Length); // Keep the sound before the filters are applied.
            talker.Source.Say(samples);
        }

        private static void Play(Player player, Talker talker)
        {
            if (talker.Source == null) return;
            if (!talker.Source.Exists)
            {
                talker.Source = null;
                return;
            }
            if (player != null && Time.unscaledTime - talker.HeardAt < 1 && Time.unscaledTime > talker.NextThought)
                PlaceVoice(player, talker, false);
            talker.Source.Update();
        }

        /// <summary>Players who are out can't be heard by those still in the house.</summary>
        private static bool CanHear(Player speaker) =>
            !SceneWatcher.InHouse || !IsGone(speaker) || IsGone(Session.Local);

        private static bool IsGone(Player player) =>
            player.Status == PlayerStatus.Out || player.Status == PlayerStatus.Escaped;

        private static void PlaceVoice(Player speaker, Talker talker, bool atOnce)
        {
            talker.NextThought = Time.unscaledTime + ThinkInterval;
            float volume = CoopConfig.VoiceVolume;
            Puppet puppet = SceneWatcher.InHouse ? PlayerSync.PuppetOf(speaker.Id) : null;
            bool isGranny = SceneWatcher.InHouse && speaker.Status == PlayerStatus.Granny
                && EnemySync.Granny is { IsPresent: true };
            if (puppet == null || !puppet.HasPosition || IsGone(speaker) || Round.IsWon)
            {
                // In the lobby, while loading, and among players who are out.
                talker.Source.Put(null, CanHear(speaker) ? volume : 0, VoiceFilter.Clear, 0, atOnce);
                return;
            }
            Vector3 mouth = isGranny ? EnemySync.Granny.Body.position + Vector3.up * GrannyHeadHeight : puppet.Hideout,
                ears = Ears.position;
            Heard heard = Acoustics.Between(mouth, ears);
            if (!puppet.IsShown && !isGranny)
            {
                // Under a bed or in a cupboard.
                heard.Gain *= HiddenGain;
                heard.Cutoff = Mathf.Min(heard.Cutoff, HiddenCutoff);
            }
            // The listener is spectating this player.
            bool isOwnHead = Vector3.Distance(mouth, ears) < 0.6f;
            talker.Source.Put(isOwnHead ? null : heard.From, volume * heard.Gain, heard.Cutoff, Acoustics.Ring(mouth),
                atOnce);
            if (Time.unscaledTime < talker.NextLog) return;
            talker.NextLog = Time.unscaledTime + LogInterval;
            CoopLog.Info(
                $"{speaker.Name} talks {Vector3.Distance(mouth, ears):F1} away: {heard.Gain:P0} {heard.How}, up to "
                + $"{heard.Cutoff:F0} Hz, {talker.Source.Waiting * 1000 / VoiceCodec.Rate} ms waiting, {talker.Lost} "
                + $"lost, {talker.Late} late");
        }

        /// <summary>The camera currently in use, which has the audio listener.</summary>
        private static Transform Ears
        {
            get
            {
                if (Spectator.IsActive) return Spectator.View.transform;
                Camera shown = GameCameras.Find(GameCameras.Active);
                return shown != null ? shown.transform : LocalPlayer.View.transform;
            }
        }

        private static void Forget(byte player)
        {
            if (talkers.Remove(player, out Talker talker)) talker.Source?.Remove();
        }
    }
}
