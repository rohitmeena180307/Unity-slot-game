using System;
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

        [Tooltip("Played each time a reel snaps to a stop.")]
        [SerializeField] private AudioClip reelStopClip = null;

        [Tooltip("Played on a standard winning spin.")]
        [SerializeField] private AudioClip winClip = null;

        [Tooltip("Played on a big win (falls back to winClip if unassigned).")]
        [SerializeField] private AudioClip bigWinClip = null;

        [Tooltip("Played when UI buttons such as bet or auto-spin controls are pressed.")]
        [SerializeField] private AudioClip buttonClickClip = null;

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

            if (sfxSource != null)
            {
                sfxSource.mute = IsMuted;
            }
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
        /// Plays the reel-stop sound effect if assigned and unmuted.
        /// </summary>
        public void PlayReelStop()
        {
            PlayOneShotSafe(reelStopClip);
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
        /// Plays the UI button-click sound effect if assigned and unmuted.
        /// </summary>
        public void PlayButtonClick()
        {
            PlayOneShotSafe(buttonClickClip);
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
