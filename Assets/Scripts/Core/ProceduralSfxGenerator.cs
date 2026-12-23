using System;
using UnityEngine;

namespace SlotMachine.Core
{
    /// <summary>
    /// Synthesizes lightweight, WebGL-safe retro arcade sound effects at runtime as mono PCM
    /// <see cref="AudioClip"/> instances (22050 Hz, non-streaming).
    /// Non-static with zero static fields to comply cleanly with Unity 6.7 lifecycle analyzers.
    /// </summary>
    public sealed class ProceduralSfxGenerator
    {
        private const int SampleRate = 22050;
        private const float TwoPi = Mathf.PI * 2f;

        /// <summary>
        /// Creates a quick rising mechanical blip for spin start.
        /// </summary>
        public AudioClip CreateSpinStartClip()
        {
            const float duration = 0.14f;
            float[] samples = CreateBuffer(duration);
            float phase = 0f;

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float freq = Mathf.Lerp(260f, 760f, t * t);
                phase += TwoPi * freq / SampleRate;

                float wave = 0.65f * Mathf.Sin(phase) + 0.35f * SquareWave(phase);
                float env = SmoothEnvelope(t, 0.06f, 0.25f);
                samples[i] = wave * env * 0.35f;
            }

            return BuildClip("SFX_SpinStart_Proc", samples);
        }

        /// <summary>
        /// Creates a low tactile mechanical clunk for the cabinet lever pull.
        /// </summary>
        public AudioClip CreateLeverPullClip()
        {
            const float duration = 0.15f;
            float[] samples = CreateBuffer(duration);
            float phase = 0f;
            uint noiseState = 0x5A3C91E7u;

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float freq = Mathf.Lerp(155f, 52f, Mathf.Sqrt(t));
                phase += TwoPi * freq / SampleRate;

                float body = Mathf.Sin(phase) * Mathf.Exp(-t * 14f);
                float click = NextNoise(ref noiseState) * Mathf.Exp(-t * 48f) * 0.45f;
                samples[i] = Mathf.Clamp((body + click) * 0.6f, -1f, 1f);
            }

            return BuildClip("SFX_LeverPull_Proc", samples);
        }

        /// <summary>
        /// Creates a short percussive thud for each reel locking into place.
        /// </summary>
        public AudioClip CreateReelStopClip()
        {
            const float duration = 0.09f;
            float[] samples = CreateBuffer(duration);
            float phase = 0f;
            uint noiseState = 0x2F6E1B4Du;

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float freq = Mathf.Lerp(190f, 65f, t);
                phase += TwoPi * freq / SampleRate;

                float thud = Mathf.Sin(phase) * Mathf.Exp(-t * 18f);
                float snap = NextNoise(ref noiseState) * Mathf.Exp(-t * 60f) * 0.35f;
                samples[i] = Mathf.Clamp((thud + snap) * 0.55f, -1f, 1f);
            }

            return BuildClip("SFX_ReelStop_Proc", samples);
        }

        /// <summary>
        /// Creates a tense high-pitched arcade tick played during final-reel anticipation.
        /// </summary>
        public AudioClip CreateAnticipationTickClip()
        {
            const float duration = 0.055f;
            float[] samples = CreateBuffer(duration);
            float phase = 0f;

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float freq = Mathf.Lerp(980f, 1240f, t);
                phase += TwoPi * freq / SampleRate;

                float wave = 0.7f * TriangleWave(phase) + 0.3f * Mathf.Sin(phase * 2f);
                float env = Mathf.Exp(-t * 22f) * SmoothEnvelope(t, 0.08f, 0.2f);
                samples[i] = wave * env * 0.32f;
            }

            return BuildClip("SFX_AnticipationTick_Proc", samples);
        }

        /// <summary>
        /// Creates a bright ascending chime arpeggio for standard winning spins.
        /// </summary>
        public AudioClip CreateWinClip()
        {
            float[] notes = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C5, E5, G5, C6
            return BuildArpeggioClip("SFX_Win_Proc", notes, noteDuration: 0.11f, overlap: 0.03f, volume: 0.32f);
        }

        /// <summary>
        /// Creates a celebratory chord fanfare for big wins.
        /// </summary>
        public AudioClip CreateBigWinClip()
        {
            const float duration = 0.85f;
            float[] samples = CreateBuffer(duration);
            float[] chord = { 523.25f, 659.25f, 783.99f, 1046.50f }; // C major triad + octave

            for (int i = 0; i < samples.Length; i++)
            {
                float timeSec = (float)i / SampleRate;
                float norm = (float)i / samples.Length;
                float sum = 0f;

                for (int n = 0; n < chord.Length; n++)
                {
                    float noteStart = n * 0.06f;
                    if (timeSec < noteStart)
                    {
                        continue;
                    }

                    float localT = timeSec - noteStart;
                    float env = Mathf.Exp(-localT * 3.1f) * Mathf.Clamp01(localT / 0.015f);
                    float shimmer = 1f + 0.004f * Mathf.Sin(TwoPi * 6.5f * localT);
                    float phase = TwoPi * chord[n] * shimmer * localT;
                    sum += (0.7f * Mathf.Sin(phase) + 0.3f * TriangleWave(phase)) * env;
                }

                float tailFade = SmoothEnvelope(norm, 0.01f, 0.18f);
                samples[i] = Mathf.Clamp(sum * 0.24f * tailFade, -1f, 1f);
            }

            return BuildClip("SFX_BigWin_Proc", samples);
        }

        /// <summary>
        /// Creates a sparkly rising sweep for Bonus Free Spins unlocks.
        /// </summary>
        public AudioClip CreateBonusUnlockClip()
        {
            const float duration = 0.72f;
            float[] samples = CreateBuffer(duration);
            float phase = 0f;
            float sparklePhase = 0f;

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float baseFreq = Mathf.Lerp(420f, 1480f, t);
                float sparkleStep = Mathf.Floor(t * 10f) * 110f;
                phase += TwoPi * baseFreq / SampleRate;
                sparklePhase += TwoPi * (880f + sparkleStep) / SampleRate;

                float env = SmoothEnvelope(t, 0.05f, 0.2f);
                float tone = 0.55f * Mathf.Sin(phase) + 0.45f * TriangleWave(sparklePhase);
                samples[i] = Mathf.Clamp(tone * env * 0.28f, -1f, 1f);
            }

            return BuildClip("SFX_BonusUnlock_Proc", samples);
        }

        /// <summary>
        /// Creates an extended retro fanfare for Progressive Mini-Jackpot wins.
        /// </summary>
        public AudioClip CreateJackpotClip()
        {
            float[] fanfareNotes =
            {
                523.25f, // C5
                659.25f, // E5
                783.99f, // G5
                1046.50f, // C6
                987.77f, // B5
                1046.50f, // C6
                1318.51f, // E6
                1567.98f  // G6
            };

            const float duration = 1.45f;
            float[] samples = CreateBuffer(duration);
            const float noteStep = 0.115f;

            for (int i = 0; i < samples.Length; i++)
            {
                float timeSec = (float)i / SampleRate;
                float norm = (float)i / samples.Length;
                float sum = 0f;

                for (int n = 0; n < fanfareNotes.Length; n++)
                {
                    float start = n * noteStep;
                    if (timeSec < start)
                    {
                        continue;
                    }

                    float localT = timeSec - start;
                    float decay = n == fanfareNotes.Length - 1 ? 2.2f : 6.2f;
                    float env = Mathf.Exp(-localT * decay) * Mathf.Clamp01(localT / 0.01f);
                    float phase = TwoPi * fanfareNotes[n] * localT;
                    sum += (0.55f * SquareWave(phase) + 0.45f * Mathf.Sin(phase * 0.5f)) * env;
                }

                // Add a bright final octave chord sustain.
                if (timeSec >= 0.78f)
                {
                    float ct = timeSec - 0.78f;
                    float cEnv = Mathf.Exp(-ct * 2.5f) * Mathf.Clamp01(ct / 0.02f);
                    sum += (Mathf.Sin(TwoPi * 523.25f * ct) +
                            Mathf.Sin(TwoPi * 659.25f * ct) +
                            Mathf.Sin(TwoPi * 783.99f * ct)) * 0.25f * cEnv;
                }

                float endFade = SmoothEnvelope(norm, 0.01f, 0.15f);
                samples[i] = Mathf.Clamp(sum * 0.22f * endFade, -1f, 1f);
            }

            return BuildClip("SFX_Jackpot_Proc", samples);
        }

        /// <summary>
        /// Creates a crisp, short click sound for UI buttons.
        /// </summary>
        public AudioClip CreateButtonClickClip()
        {
            const float duration = 0.045f;
            float[] samples = CreateBuffer(duration);
            float phase = 0f;

            for (int i = 0; i < samples.Length; i++)
            {
                float t = (float)i / samples.Length;
                float freq = Mathf.Lerp(1100f, 680f, t);
                phase += TwoPi * freq / SampleRate;

                float env = Mathf.Exp(-t * 28f) * SmoothEnvelope(t, 0.05f, 0.15f);
                samples[i] = Mathf.Sin(phase) * env * 0.26f;
            }

            return BuildClip("SFX_ButtonClick_Proc", samples);
        }

        private static float[] CreateBuffer(float durationSeconds)
        {
            int count = Mathf.Max(1, Mathf.RoundToInt(durationSeconds * SampleRate));
            return new float[count];
        }

        private static AudioClip BuildArpeggioClip(string clipName, float[] frequencies, float noteDuration, float overlap, float volume)
        {
            float step = Mathf.Max(0.02f, noteDuration - overlap);
            float totalDuration = (frequencies.Length - 1) * step + noteDuration + 0.08f;
            float[] samples = CreateBuffer(totalDuration);

            for (int i = 0; i < samples.Length; i++)
            {
                float timeSec = (float)i / SampleRate;
                float norm = (float)i / samples.Length;
                float sum = 0f;

                for (int n = 0; n < frequencies.Length; n++)
                {
                    float start = n * step;
                    if (timeSec < start)
                    {
                        continue;
                    }

                    float localT = timeSec - start;
                    float env = Mathf.Exp(-localT * 7.5f) * Mathf.Clamp01(localT / 0.01f);
                    float phase = TwoPi * frequencies[n] * localT;
                    sum += (0.75f * Mathf.Sin(phase) + 0.25f * TriangleWave(phase)) * env;
                }

                samples[i] = Mathf.Clamp(sum * volume * SmoothEnvelope(norm, 0.01f, 0.15f), -1f, 1f);
            }

            return BuildClip(clipName, samples);
        }

        private static AudioClip BuildClip(string clipName, float[] samples)
        {
            AudioClip clip = AudioClip.Create(clipName, samples.Length, 1, SampleRate, stream: false);
            clip.SetData(samples, 0);
            return clip;
        }

        private static float SmoothEnvelope(float normalizedTime, float attackFraction, float releaseFraction)
        {
            float env = 1f;
            if (attackFraction > 0f && normalizedTime < attackFraction)
            {
                env *= normalizedTime / attackFraction;
            }

            if (releaseFraction > 0f && normalizedTime > 1f - releaseFraction)
            {
                env *= Mathf.Clamp01((1f - normalizedTime) / releaseFraction);
            }

            return env;
        }

        private static float SquareWave(float phase)
        {
            return Mathf.Sin(phase) >= 0f ? 1f : -1f;
        }

        private static float TriangleWave(float phase)
        {
            float frac = (phase / TwoPi) % 1f;
            if (frac < 0f)
            {
                frac += 1f;
            }

            return 4f * Mathf.Abs(frac - 0.5f) - 1f;
        }

        private static float NextNoise(ref uint state)
        {
            // Lightweight xorshift32 PRNG purely for tactile noise bursts inside audio envelopes.
            state ^= state << 13;
            state ^= state >> 17;
            state ^= state << 5;
            return (state & 0xFFFFu) / 32767.5f - 1f;
        }
    }
}
