using System.Collections;
using SlotMachine.Data;
using UnityEngine;
using UnityEngine.UI;

namespace SlotMachine.Reels
{
    /// <summary>
    /// Visual controller for a single pooled symbol slot inside a slot machine reel column.
    /// Renders the assigned <see cref="SymbolData"/> sprite and provides a smooth win-highlight pulse.
    /// </summary>
    [DisallowMultipleComponent]
    [RequireComponent(typeof(RectTransform))]
    public sealed class ReelSymbolView : MonoBehaviour
    {
        [Tooltip("UI Image used to render the symbol sprite. Falls back to GetComponent<Image>() if unassigned.")]
        [SerializeField] private Image symbolImage = null;

        [Tooltip("Maximum scale multiplier reached at the peak of the win-highlight pulse.")]
        [Min(1f)]
        [SerializeField] private float pulseScaleMultiplier = 1.12f;

        [Tooltip("Angular speed (radians/sec) of the smooth win-highlight pulse animation.")]
        [Min(0.1f)]
        [SerializeField] private float pulseSpeed = 6f;

        [Tooltip("Subtle tint blended onto the symbol image at the peak of the win-highlight pulse.")]
        [SerializeField] private Color pulseGlowColor = new Color(1f, 0.96f, 0.72f, 1f);

        private RectTransform cachedRectTransform;
        private Vector3 baseScale = Vector3.one;
        private Color baseColor = Color.white;
        private bool baseStateCached;
        private Coroutine winPulseCoroutine;

        /// <summary>
        /// Gets the <see cref="SymbolData"/> currently displayed by this slot, or <c>null</c> if cleared.
        /// </summary>
        public SymbolData CurrentSymbol { get; private set; }

        /// <summary>
        /// Gets the <see cref="UnityEngine.RectTransform"/> attached to this symbol slot.
        /// </summary>
        public RectTransform RectTransform
        {
            get
            {
                if (cachedRectTransform == null)
                {
                    cachedRectTransform = GetComponent<RectTransform>();
                }

                return cachedRectTransform;
            }
        }

        private void Awake()
        {
            EnsureInitialized();
        }

        private void OnDisable()
        {
            // Ensure pooled/disabled slots never remain stuck mid-pulse when deactivated.
            StopPulseAndRestore();
        }

        /// <summary>
        /// Assigns a symbol to this slot, updating its sprite and enabling aspect-ratio preservation.
        /// Safely clears and hides the image when <paramref name="data"/> or its sprite is <c>null</c>.
        /// </summary>
        /// <param name="data">The symbol definition to display, or <c>null</c> to clear the slot.</param>
        public void SetSymbol(SymbolData data)
        {
            EnsureInitialized();
            CurrentSymbol = data;

            if (symbolImage == null)
            {
                return;
            }

            symbolImage.preserveAspect = true;

            if (data != null && data.Sprite != null)
            {
                symbolImage.sprite = data.Sprite;
                symbolImage.enabled = true;
            }
            else
            {
                symbolImage.sprite = null;
                symbolImage.enabled = false;
            }
        }

        /// <summary>
        /// Enables or disables a smooth pulsing scale and brightness glow on this slot.
        /// Restores the original scale and color cleanly when turned off.
        /// </summary>
        /// <param name="active"><c>true</c> to start pulsing; <c>false</c> to stop and reset visual state.</param>
        public void SetWinHighlight(bool active)
        {
            EnsureInitialized();
            StopPulseAndRestore();

            if (!active || !isActiveAndEnabled)
            {
                return;
            }

            winPulseCoroutine = StartCoroutine(WinPulseRoutine());
        }

        private void EnsureInitialized()
        {
            if (cachedRectTransform == null)
            {
                cachedRectTransform = GetComponent<RectTransform>();
            }

            if (symbolImage == null)
            {
                symbolImage = GetComponent<Image>();
            }

            if (!baseStateCached)
            {
                baseScale = cachedRectTransform != null ? cachedRectTransform.localScale : Vector3.one;
                baseColor = symbolImage != null ? symbolImage.color : Color.white;
                baseStateCached = true;
            }
        }

        private void StopPulseAndRestore()
        {
            if (winPulseCoroutine != null)
            {
                StopCoroutine(winPulseCoroutine);
                winPulseCoroutine = null;
            }

            if (!baseStateCached)
            {
                return;
            }

            if (cachedRectTransform != null)
            {
                cachedRectTransform.localScale = baseScale;
            }

            if (symbolImage != null)
            {
                symbolImage.color = baseColor;
            }
        }

        private IEnumerator WinPulseRoutine()
        {
            float elapsed = 0f;

            while (true)
            {
                elapsed += Time.deltaTime;
                // (1 - cos(t)) / 2 starts smoothly at 0 so there is no visual pop on the first frame.
                float t = 0.5f - 0.5f * Mathf.Cos(elapsed * pulseSpeed);

                if (cachedRectTransform != null)
                {
                    float scaleFactor = Mathf.Lerp(1f, pulseScaleMultiplier, t);
                    cachedRectTransform.localScale = baseScale * scaleFactor;
                }

                if (symbolImage != null)
                {
                    symbolImage.color = Color.Lerp(baseColor, pulseGlowColor, t);
                }

                yield return null;
            }
        }
    }
}
