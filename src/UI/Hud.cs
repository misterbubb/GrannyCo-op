using GrannyCoop.Game;
using GrannyCoop.Net;
using GrannyCoop.Voice;
using UnityEngine;
using UnityEngine.UI;

namespace GrannyCoop.UI
{
    /// <summary>On-screen messages during a round, in the style of the game's own hints.</summary>
    public static class Hud
    {
        private const float ShowSeconds = 4;
        private const float FadeSeconds = 1.5f;
        private const float ThinkSeconds = 3.2f, ThoughtFades = 0.4f;

        private static Text announcement, watching, give, take, traps, thought, time, voice;
        private static Image voiceBack, voiceBar, voiceLine;
        private const float VoiceBarWidth = 240, VoiceBarHeight = 8;
        private static float announcedAt = float.NegativeInfinity, thoughtAt = float.NegativeInfinity;

        public static void Build()
        {
            GameObject canvas = Style.CreateCanvas("CoopHud", 60);
            announcement = CreateLine(canvas.transform, new Vector2(0.5f, 1), new Vector2(0, -130), 54);
            time = CreateLine(canvas.transform, new Vector2(0.5f, 1), new Vector2(0, -62), 60);
            watching = CreateLine(canvas.transform, new Vector2(0.5f, 0), new Vector2(0, 90), 46);
            // Right below the game's "Space to drop".
            give = CreateLine(canvas.transform, new Vector2(0.5f, 0), new Vector2(0, 82), 40);
            // Below the name of the item.
            take = CreateLine(canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -265), 40);
            // Where the game shows "I have to leave this house".
            thought = CreateLine(canvas.transform, new Vector2(0.5f, 0.5f), new Vector2(0, -229), 38);
            thoughtAt = float.NegativeInfinity;
            traps = CreateLine(canvas.transform, new Vector2(1, 0), new Vector2(-440, 60), 36);
            traps.alignment = TextAnchor.MiddleRight;
            traps.rectTransform.sizeDelta = new Vector2(800, 60);
            traps.color = Style.Dim;
            announcedAt = float.NegativeInfinity;
            voice = CreateLine(canvas.transform, Vector2.zero, new Vector2(460, 84), 36);
            voice.alignment = TextAnchor.MiddleLeft;
            voice.rectTransform.sizeDelta = new Vector2(800, 60);
            voiceBack = CreateBar(canvas.transform, new Color(1, 1, 1, 0.15f),
                new Vector2(VoiceBarWidth, VoiceBarHeight));
            voiceBar = CreateBar(canvas.transform, Style.Bright, Vector2.zero);
            voiceLine = CreateBar(canvas.transform, Style.Danger, new Vector2(4, 24));
        }

        private static Image CreateBar(Transform parent, Color color, Vector2 size)
        {
            Image bar = Style.CreateImage(parent, null);
            bar.color = color;
            bar.enabled = false;
            Style.Place(bar.rectTransform, Vector2.zero, new Vector2(60, 46), size);
            bar.rectTransform.pivot = new Vector2(0, 0.5f);
            return bar;
        }

        /// <summary>
        /// The voice bar, with a red line where Granny starts to hear the player. Players who are out also see who
        /// else is talking.
        /// </summary>
        private static void ShowVoice()
        {
            bool isSending = VoiceChat.IsSending;
            bool wasHeard = VoiceChat.WasHeard;
            float? line = VoiceChat.GrannyLine;
            voiceBack.enabled = voiceBar.enabled = isSending;
            voiceBar.color = VoiceChat.IsOverLine ? Style.Danger : Style.Bright;
            voiceBar.rectTransform.sizeDelta = new Vector2(VoiceBarWidth * VoiceChat.OwnLevel, VoiceBarHeight);
            voiceLine.enabled = line != null;
            if (line != null)
                voiceLine.rectTransform.anchoredPosition = new Vector2(60 + VoiceBarWidth * line.Value, 46);
            string text = wasHeard ? "She heard that"
                : isSending ? "Talking" : VoiceChat.IsMuted ? "Microphone off"
                : Input.GetKey(CoopConfig.TalkKey) ? VoiceChat.Problem ?? string.Empty : string.Empty;
            if (Spectator.IsActive)
            {
                foreach (Player player in Session.Players)
                {
                    if (player != Session.Local && player.Status != PlayerStatus.Alive
                        && player.Status != PlayerStatus.Granny && VoiceChat.IsTalking(player))
                    {
                        text += (text.Length > 0 ? ",  " : string.Empty) + player.Name;
                    }
                }
            }
            if (voice.text != text) voice.text = text;
            voice.color =
                wasHeard ? Style.Danger : isSending ? Style.Bright : Spectator.IsActive ? Style.Talking : Style.Dim;
        }

        /// <summary>What the player Granny can do with her bear traps right now.</summary>
        public static void ShowTraps(string text)
        {
            if (traps != null && traps.text != text) traps.text = text;
        }

        /// <summary>The time left to escape.</summary>
        public static void ShowTime(string text, bool isUrgent)
        {
            if (time == null || time.text == text) return;
            time.text = text;
            time.color = isUrgent ? Style.Danger : Style.Bright;
        }

        public static void ShowGive(string text) => give.text = text;
        public static void ShowTake(string text) => take.text = text;

        /// <summary>A thought of the player, like the game's "I need a hammer".</summary>
        public static void Think(string text)
        {
            if (thought == null) return;
            thought.text = text;
            thoughtAt = Time.unscaledTime;
        }

        /// <summary>A message about the round.</summary>
        public static void Announce(string text)
        {
            if (announcement == null) return;
            announcement.text = text;
            announcedAt = Time.unscaledTime;
        }

        public static void ShowWatching(string name, bool canSwitch)
        {
            if (watching != null)
                watching.text = canSwitch ? $"Watching {name}   -   click to switch" : $"Watching {name}";
        }

        public static void Update()
        {
            if (announcement == null) return;
            float age = Time.unscaledTime - announcedAt;
            Color color = Style.Bright;
            color.a = Mathf.Clamp01((ShowSeconds + FadeSeconds - age) / FadeSeconds);
            announcement.color = color;
            float thinking = Time.unscaledTime - thoughtAt;
            thought.color = new Color(1, 1, 1,
                Mathf.Clamp01(thinking / 0.15f)
                * Mathf.Clamp01((ThinkSeconds + ThoughtFades - thinking) / ThoughtFades));
            watching.enabled = Spectator.IsActive;
            ShowVoice();
        }

        private static Text CreateLine(Transform canvas, Vector2 anchor, Vector2 position, int size)
        {
            Text text = Style.CreateText(canvas, string.Empty, size, TextAnchor.MiddleCenter);
            Style.Place(text.rectTransform, anchor, position, new Vector2(1600, 90));
            return text;
        }
    }
}
