using System;
using System.Collections;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SlotMachine.UI
{
    /// <summary>
    /// Reusable modal popup controller supporting confirmation dialogs (Yes/No)
    /// and informational modals (single OK button) with smooth fade and scale transitions.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PopupController : MonoBehaviour
    {
        [Header("Popup References")]
        [Tooltip("Root GameObject toggled active/inactive when showing or hiding the popup overlay.")]
        [SerializeField] private GameObject popupRoot = null;

        [Tooltip("CanvasGroup used for alpha fading and blocking input while animating.")]
        [SerializeField] private CanvasGroup canvasGroup = null;

        [Tooltip("Inner modal panel Transform animated with a subtle scale transition.")]
        [SerializeField] private RectTransform panelTransform = null;

        [Tooltip("Heading text displayed at the top of the popup.")]
        [SerializeField] private TMP_Text titleText = null;

        [Tooltip("Body message text displayed inside the popup.")]
        [SerializeField] private TMP_Text messageText = null;

        [Header("Buttons")]
        [Tooltip("Primary confirmation/close button (YES or OK).")]
        [SerializeField] private Button yesButton = null;

        [Tooltip("Secondary cancel button (NO), hidden for informational modals.")]
        [SerializeField] private Button noButton = null;

        [Tooltip("Optional label inside the primary button.")]
        [SerializeField] private TMP_Text yesButtonLabel = null;

        [Tooltip("Optional label inside the secondary button.")]
        [SerializeField] private TMP_Text noButtonLabel = null;

        [Header("Animation")]
        [Tooltip("Duration in seconds of the fade and scale transition.")]
        [Min(0f)]
        [SerializeField] private float animDuration = 0.18f;

        private Vector3 basePanelScale = Vector3.one;
        private bool baseScaleCached;
        private Vector2 yesButtonBasePos;
        private bool yesButtonPosCached;
        private Coroutine animCoroutine;

        /// <summary>
        /// Gets a value indicating whether the popup is currently open.
        /// </summary>
        public bool IsOpen { get; private set; }

        /// <summary>
        /// Raised whenever popup visibility transitions between open (<c>true</c>) and closed (<c>false</c>).
        /// </summary>
        public event Action<bool> OnVisibilityChanged;

        private void Awake()
        {
            if (canvasGroup == null && popupRoot != null)
            {
                canvasGroup = popupRoot.GetComponent<CanvasGroup>();
            }

            CacheBaseScale();
            CacheYesButtonPosition();

            if (!IsOpen)
            {
                ApplyHiddenStateImmediate();
            }
        }

        private void OnDisable()
        {
            StopAnimCoroutine();
        }

        private void OnDestroy()
        {
            ClearButtonListeners();
        }

        private void OnValidate()
        {
            if (animDuration < 0f)
            {
                animDuration = 0f;
            }
        }

        /// <summary>
        /// Displays a two-button confirmation modal with smooth fade and scale-in animation.
        /// Closes the popup before invoking either callback so chained actions see consistent state.
        /// </summary>
        /// <param name="title">Heading text shown on the dialog.</param>
        /// <param name="message">Body message describing the action.</param>
        /// <param name="onYes">Callback invoked after the popup closes when the primary button is clicked.</param>
        /// <param name="onNo">Optional callback invoked after the popup closes when the secondary button is clicked.</param>
        /// <param name="yesLabel">Text displayed on the primary button.</param>
        /// <param name="noLabel">Text displayed on the secondary button.</param>
        public void ShowConfirmation(
            string title,
            string message,
            Action onYes,
            Action onNo = null,
            string yesLabel = "YES",
            string noLabel = "NO")
        {
            SetTexts(title, message);
            ClearButtonListeners();

            if (yesButton != null)
            {
                CacheYesButtonPosition();
                yesButton.gameObject.SetActive(true);
                RectTransform yesRect = yesButton.GetComponent<RectTransform>();
                if (yesRect != null && yesButtonPosCached)
                {
                    yesRect.anchoredPosition = yesButtonBasePos;
                }

                SetLabel(yesButtonLabel, yesLabel);
                yesButton.onClick.AddListener(() =>
                {
                    Hide();
                    onYes?.Invoke();
                });
            }

            if (noButton != null)
            {
                noButton.gameObject.SetActive(true);
                SetLabel(noButtonLabel, noLabel);
                noButton.onClick.AddListener(() =>
                {
                    Hide();
                    onNo?.Invoke();
                });
            }

            OpenOverlay();
        }

        /// <summary>
        /// Displays a single-button informational modal (such as the Paytable), hiding the secondary button.
        /// Closes the popup before invoking <paramref name="onClose"/>.
        /// </summary>
        /// <param name="title">Heading text shown on the modal.</param>
        /// <param name="message">Body content displayed inside the modal.</param>
        /// <param name="onClose">Optional callback invoked after the modal closes.</param>
        /// <param name="closeLabel">Text displayed on the dismiss button.</param>
        public void ShowInfo(
            string title,
            string message,
            Action onClose = null,
            string closeLabel = "OK")
        {
            SetTexts(title, message);
            ClearButtonListeners();

            if (yesButton != null)
            {
                CacheYesButtonPosition();
                yesButton.gameObject.SetActive(true);
                RectTransform yesRect = yesButton.GetComponent<RectTransform>();
                if (yesRect != null && yesButtonPosCached)
                {
                    // Center the sole dismiss button horizontally when the secondary button is hidden.
                    yesRect.anchoredPosition = new Vector2(0f, yesButtonBasePos.y);
                }

                SetLabel(yesButtonLabel, closeLabel);
                yesButton.onClick.AddListener(() =>
                {
                    Hide();
                    onClose?.Invoke();
                });
            }

            if (noButton != null)
            {
                noButton.gameObject.SetActive(false);
            }

            OpenOverlay();
        }

        /// <summary>
        /// Closes the popup, animating it out when active (or hiding immediately if inactive),
        /// and raises <see cref="OnVisibilityChanged"/> with <c>false</c>.
        /// </summary>
        public void Hide()
        {
            if (!IsOpen)
            {
                return;
            }

            IsOpen = false;
            StopAnimCoroutine();

            // Immediately stop intercepting clicks so double-clicks cannot fire button callbacks twice.
            if (canvasGroup != null)
            {
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }

            OnVisibilityChanged?.Invoke(false);

            if (popupRoot != null && popupRoot.activeInHierarchy && isActiveAndEnabled && animDuration > 0f)
            {
                animCoroutine = StartCoroutine(AnimateRoutine(
                    fromAlpha: canvasGroup != null ? canvasGroup.alpha : 1f,
                    toAlpha: 0f,
                    fromScale: panelTransform != null ? panelTransform.localScale : basePanelScale,
                    toScale: basePanelScale * 0.92f,
                    deactivateOnComplete: true));
            }
            else
            {
                ApplyHiddenStateImmediate();
            }
        }

        private void OpenOverlay()
        {
            CacheBaseScale();
            StopAnimCoroutine();

            if (popupRoot != null)
            {
                popupRoot.SetActive(true);
            }

            bool wasOpen = IsOpen;
            IsOpen = true;

            if (canvasGroup != null)
            {
                canvasGroup.interactable = true;
                canvasGroup.blocksRaycasts = true;
            }

            if (!wasOpen)
            {
                OnVisibilityChanged?.Invoke(true);
            }

            if (isActiveAndEnabled && animDuration > 0f)
            {
                Vector3 startScale = basePanelScale * 0.88f;
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = 0f;
                }

                if (panelTransform != null)
                {
                    panelTransform.localScale = startScale;
                }

                animCoroutine = StartCoroutine(AnimateRoutine(
                    fromAlpha: 0f,
                    toAlpha: 1f,
                    fromScale: startScale,
                    toScale: basePanelScale,
                    deactivateOnComplete: false));
            }
            else
            {
                if (canvasGroup != null)
                {
                    canvasGroup.alpha = 1f;
                }

                if (panelTransform != null)
                {
                    panelTransform.localScale = basePanelScale;
                }
            }
        }

        private IEnumerator AnimateRoutine(
            float fromAlpha,
            float toAlpha,
            Vector3 fromScale,
            Vector3 toScale,
            bool deactivateOnComplete)
        {
            float elapsed = 0f;

            while (elapsed < animDuration)
            {
                // Use unscaled delta time so modals animate smoothly even if Time.timeScale is 0.
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / animDuration);
                float eased = 1f - (1f - u) * (1f - u);

                if (canvasGroup != null)
                {
                    canvasGroup.alpha = Mathf.Lerp(fromAlpha, toAlpha, eased);
                }

                if (panelTransform != null)
                {
                    panelTransform.localScale = Vector3.LerpUnclamped(fromScale, toScale, eased);
                }

                yield return null;
            }

            if (canvasGroup != null)
            {
                canvasGroup.alpha = toAlpha;
            }

            if (panelTransform != null)
            {
                panelTransform.localScale = toScale;
            }

            animCoroutine = null;

            if (deactivateOnComplete && popupRoot != null)
            {
                popupRoot.SetActive(false);
            }
        }

        private void ApplyHiddenStateImmediate()
        {
            if (canvasGroup != null)
            {
                canvasGroup.alpha = 0f;
                canvasGroup.interactable = false;
                canvasGroup.blocksRaycasts = false;
            }

            if (panelTransform != null)
            {
                panelTransform.localScale = basePanelScale;
            }

            if (popupRoot != null)
            {
                popupRoot.SetActive(false);
            }
        }

        private void CacheBaseScale()
        {
            if (baseScaleCached)
            {
                return;
            }

            basePanelScale = panelTransform != null ? panelTransform.localScale : Vector3.one;
            baseScaleCached = true;
        }

        private void CacheYesButtonPosition()
        {
            if (yesButtonPosCached || yesButton == null)
            {
                return;
            }

            RectTransform yesRect = yesButton.GetComponent<RectTransform>();
            if (yesRect != null)
            {
                yesButtonBasePos = yesRect.anchoredPosition;
                yesButtonPosCached = true;
            }
        }

        private void SetTexts(string title, string message)
        {
            if (titleText != null)
            {
                titleText.text = title ?? string.Empty;
            }

            if (messageText != null)
            {
                messageText.text = message ?? string.Empty;
            }
        }

        private static void SetLabel(TMP_Text label, string text)
        {
            if (label != null)
            {
                label.text = text ?? string.Empty;
            }
        }

        private void ClearButtonListeners()
        {
            if (yesButton != null)
            {
                yesButton.onClick.RemoveAllListeners();
            }

            if (noButton != null)
            {
                noButton.onClick.RemoveAllListeners();
            }
        }

        private void StopAnimCoroutine()
        {
            if (animCoroutine != null)
            {
                StopCoroutine(animCoroutine);
                animCoroutine = null;
            }
        }
    }
}
