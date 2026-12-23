using System;
using System.Collections.Generic;
using UnityEngine;

namespace SlotMachine.Core
{
    /// <summary>
    /// Optional sound-effects controller for slot machine events.
    /// Safely no-ops whenever the <see cref="AudioSource"/> or any <see cref="AudioClip"/> is unassigned.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class AudioManager : MonoBehaviour
    {
        [Tooltip("Optional AudioSource used to play one-shot sound effects. Falls back to GetComponent<AudioSource>().")]
        [SerializeField] private AudioSource sfxSource = null;

        [Header("Optional Sound Clips")]
        [Tooltip("Played when a spin begins.")]
        [SerializeField] private AudioClip spinStartClip = null;

        [Tooltip("Played when the cabinet lever is pulled.")]
        [SerializeField] private AudioClip leverPullClip = null;

        [Tooltip("Played each time a reel snaps to a stop.")]
        [SerializeField] private AudioClip reelStopClip = null;

        [Tooltip("Played rhythmically while waiting on the final reel during near-miss anticipation.")]
        [SerializeField] private AudioClip anticipationClip = null;

        [Tooltip("Played on a standard winning spin.")]
        [SerializeField] private AudioClip winClip = null;

        [Tooltip("Played on a big win (falls back to winClip if unassigned).")]
        [SerializeField] private AudioClip bigWinClip = null;

        [Tooltip("Played when 2 or more Bonus Scatter symbols unlock Free Spins.")]
        [SerializeField] private AudioClip bonusClip = null;

        [Tooltip("Played when the progressive mini-jackpot is won.")]
        [SerializeField] private AudioClip jackpotClip = null;

        [Tooltip("Played when UI buttons such as bet or auto-spin controls are pressed.")]
        [SerializeField] private AudioClip buttonClickClip = null;

        [Header("Procedural Fallback")]
        [Tooltip("When true, synthesizes lightweight retro arcade AudioClips for any unassigned clip slots.")]
        [SerializeField] private bool useProceduralFallback = true;

        private readonly List<AudioClip> generatedClips = new List<AudioClip>();

        /// <summary>
        /// Raised whenever <see cref="IsMuted"/> changes.
        /// </summary>
        public event Action<bool> OnMuteChanged;

        /// <summary>
        /// Gets a value indicating whether sound effects are currently muted.
        /// </summary>
        public bool IsMuted { get; private set; }

        private void Awake()
        {
            if (sfxSource == null)
            {
                sfxSource = GetComponent<AudioSource>();
            }

            if (useProceduralFallback)
            {
                GenerateMissingClips();
            }

            if (sfxSource != null)
            {
                sfxSource.mute = IsMuted;
            }
        }

        private void OnDestroy()
        {
            // Destroy only clips synthesized at runtime; never touch imported asset clips.
            for (int i = 0; i < generatedClips.Count; i++)
            {
                if (generatedClips[i] != null)
                {
                    Destroy(generatedClips[i]);
                }
            }

            generatedClips.Clear();
        }

        /// <summary>
        /// Explicitly sets mute state (for example, when restoring saved preferences)
        /// and raises <see cref="OnMuteChanged"/> if the state changed.
        /// </summary>
        /// <param name="muted"><c>true</c> to mute SFX; <c>false</c> to unmute.</param>
        public void SetMuted(bool muted)
        {
            if (IsMuted == muted)
            {
                return;
            }

            IsMuted = muted;

            if (sfxSource != null)
            {
                sfxSource.mute = IsMuted;
            }

            OnMuteChanged?.Invoke(IsMuted);
        }

        /// <summary>
        /// Toggles mute state for all slot machine sound effects and raises <see cref="OnMuteChanged"/>.
        /// </summary>
        public void ToggleMute()
        {
            IsMuted = !IsMuted;

            if (sfxSource != null)
            {
                sfxSource.mute = IsMuted;
            }

            OnMuteChanged?.Invoke(IsMuted);
        }

        /// <summary>
        /// Plays the spin-start sound effect if assigned and unmuted.
        /// </summary>
        public void PlaySpinStart()
        {
            PlayOneShotSafe(spinStartClip);
        }

        /// <summary>
        /// Plays the cabinet lever-pull sound effect if assigned and unmuted.
        /// </summary>
        public void PlayLeverPull()
        {
            PlayOneShotSafe(leverPullClip);
        }

        /// <summary>
        /// Plays the reel-stop sound effect if assigned and unmuted.
        /// </summary>
        public void PlayReelStop()
        {
            PlayOneShotSafe(reelStopClip);
        }

        /// <summary>
        /// Plays the anticipation tick sound effect if assigned and unmuted.
        /// </summary>
        public void PlayAnticipationTick()
        {
            PlayOneShotSafe(anticipationClip);
        }

        /// <summary>
        /// Plays the win sound effect if assigned and unmuted.
        /// </summary>
        /// <param name="isBigWin">If <c>true</c>, prefers <c>bigWinClip</c> and falls back to <c>winClip</c>.</param>
        public void PlayWin(bool isBigWin)
        {
            AudioClip clip = isBigWin && bigWinClip != null ? bigWinClip : winClip;
            PlayOneShotSafe(clip);
        }

        /// <summary>
        /// Plays the bonus free-spins unlock sound effect if assigned and unmuted.
        /// </summary>
        public void PlayBonusUnlock()
        {
            AudioClip clip = bonusClip != null ? bonusClip : winClip;
            PlayOneShotSafe(clip);
        }

        /// <summary>
        /// Plays the progressive mini-jackpot fanfare if assigned and unmuted.
        /// </summary>
        public void PlayJackpot()
        {
            AudioClip clip = jackpotClip != null ? jackpotClip : (bigWinClip != null ? bigWinClip : winClip);
            PlayOneShotSafe(clip);
        }

        /// <summary>
        /// Plays the UI button-click sound effect if assigned and unmuted.
        /// </summary>
        public void PlayButtonClick()
        {
            PlayOneShotSafe(buttonClickClip);
        }

        private void GenerateMissingClips()
        {
            ProceduralSfxGenerator generator = new ProceduralSfxGenerator();
            spinStartClip = EnsureClip(spinStartClip, generator.CreateSpinStartClip);
            leverPullClip = EnsureClip(leverPullClip, generator.CreateLeverPullClip);
            reelStopClip = EnsureClip(reelStopClip, generator.CreateReelStopClip);
            anticipationClip = EnsureClip(anticipationClip, generator.CreateAnticipationTickClip);
            winClip = EnsureClip(winClip, generator.CreateWinClip);
            bigWinClip = EnsureClip(bigWinClip, generator.CreateBigWinClip);
            bonusClip = EnsureClip(bonusClip, generator.CreateBonusUnlockClip);
            jackpotClip = EnsureClip(jackpotClip, generator.CreateJackpotClip);
            buttonClickClip = EnsureClip(buttonClickClip, generator.CreateButtonClickClip);
        }

        private AudioClip EnsureClip(AudioClip existing, Func<AudioClip> factory)
        {
            if (existing != null)
            {
                return existing;
            }

            AudioClip created = factory();
            if (created != null)
            {
                generatedClips.Add(created);
            }

            return created;
        }

        private void PlayOneShotSafe(AudioClip clip)
        {
            if (IsMuted || sfxSource == null || clip == null)
            {
                return;
            }

            sfxSource.PlayOneShot(clip);
        }
    }
}
