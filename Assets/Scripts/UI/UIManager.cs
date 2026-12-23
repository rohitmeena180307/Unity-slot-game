using System.Collections;
using System.Collections.Generic;
using System.Text;
using SlotMachine.Core;
using SlotMachine.Data;
using SlotMachine.Economy;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace SlotMachine.UI
{
    /// <summary>
    /// Event-driven HUD controller connecting <see cref="SlotMachineManager"/>,
    /// <see cref="AudioManager"/>, and <see cref="PopupController"/> to UI labels,
    /// buttons, animated balance counters, payline win highlights, and modal dialogs.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class UIManager : MonoBehaviour
    {
        [Header("Core References")]
        [Tooltip("Central slot machine manager driving game state and economy.")]
        [SerializeField] private SlotMachineManager slotMachineManager = null;

        [Tooltip("Optional sound-effects manager for button clicks and mute state.")]
        [SerializeField] private AudioManager audioManager = null;

        [Tooltip("Reusable modal popup controller for Out-of-Credits and Paytable dialogs.")]
        [SerializeField] private PopupController popupController = null;

        [Tooltip("Dedicated celebration popup for Jackpot, Free Spins Unlocked, and Big Win spins.")]
        [SerializeField] private CelebrationPopupController celebrationPopup = null;

        [Header("HUD Text Fields")]
        [Tooltip("Displays the player's current credit balance.")]
        [SerializeField] private TMP_Text balanceText = null;

        [Tooltip("Displays the active wager per spin.")]
        [SerializeField] private TMP_Text betText = null;

        [Tooltip("Displays the payout amount won on the most recent spin.")]
        [SerializeField] private TMP_Text winText = null;

        [Tooltip("Displays current status or win/bonus descriptions.")]
        [SerializeField] private TMP_Text statusText = null;

        [Tooltip("Displays remaining free spins (hidden when zero).")]
        [SerializeField] private TMP_Text freeSpinsText = null;

        [Tooltip("Label inside the Auto-Spin toggle button.")]
        [SerializeField] private TMP_Text autoSpinButtonLabel = null;

        [Tooltip("Label inside the Mute toggle button.")]
        [SerializeField] private TMP_Text muteButtonLabel = null;

        [Tooltip("Displays the live progressive mini-jackpot pool value.")]
        [SerializeField] private TMP_Text jackpotValueText = null;

        [Tooltip("Optional floating '+X' text that rises and fades above the center payline on wins.")]
        [SerializeField] private TMP_Text floatingWinText = null;

        [Header("HUD Buttons")]
        [SerializeField] private Button spinButton = null;
        [SerializeField] private Button betUpButton = null;
        [SerializeField] private Button betDownButton = null;
        [SerializeField] private Button autoSpinButton = null;
        [SerializeField] private Button paytableButton = null;
        [SerializeField] private Button muteButton = null;
        [SerializeField] private Button leverButton = null;
        [SerializeField] private Button statsButton = null;

        [Header("Visual Feedback & Tuning")]
        [Tooltip("Optional Image highlighting the center payline on wins (e.g., slot_machine_Middle_box).")]
        [SerializeField] private Image middlePaylineHighlight = null;

        [Tooltip("Optional Transform of the Jackpot banner punched subtly when the pool increases.")]
        [SerializeField] private RectTransform jackpotBannerTransform = null;

        [Tooltip("Optional hollow glowing border shown around Reel 2 during near-miss anticipation.")]
        [SerializeField] private GameObject reel2AnticipationGlow = null;

        [Tooltip("Optional CanvasGroup on reel2AnticipationGlow used to pulse alpha aggressively.")]
        [SerializeField] private CanvasGroup reel2AnticipationCanvasGroup = null;

        [Tooltip("Free spins reward count shown on the Bonus celebration popup.")]
        [Min(0)]
        [SerializeField] private int freeSpinsRewardCountDisplay = 3;

        [Tooltip("Pulse speed (radians/sec) used when flashing middlePaylineHighlight on wins.")]
        [Min(0.1f)]
        [SerializeField] private float paylinePulseSpeed = 7f;

        [Tooltip("Number of free credits offered when the Out-of-Credits popup is accepted.")]
        [Min(1)]
        [SerializeField] private int refillAmount = 500;

        [Tooltip("Duration in seconds over which balanceText rolls upward when credits increase.")]
        [Min(0f)]
        [SerializeField] private float balanceRollDuration = 0.45f;

        private int displayedBalance;
        private int targetBalance;
        private Coroutine balanceRollCoroutine;

        private Color paylineBaseColor = Color.white;
        private Color paylineGlowColor = new Color(1f, 0.94f, 0.58f, 1f);
        private bool paylineColorCached;
        private Coroutine paylinePulseCoroutine;

        private int displayedJackpot;
        private Vector3 jackpotBaseScale = Vector3.one;
        private bool jackpotScaleCached;
        private Coroutine jackpotPunchCoroutine;

        private Coroutine anticipationPulseCoroutine;

        private Vector2 floatingWinBasePos;
        private Color floatingWinBaseColor = Color.white;
        private bool floatingWinCached;
        private Coroutine floatingWinCoroutine;

        private void Awake()
        {
            CachePaylineColors();
            CacheJackpotScale();
            CacheFloatingWinState();

            if (reel2AnticipationCanvasGroup == null && reel2AnticipationGlow != null)
            {
                reel2AnticipationCanvasGroup = reel2AnticipationGlow.GetComponent<CanvasGroup>();
            }
        }

        private void Update()
        {
            HandleKeyboardShortcuts();
        }

        private void OnEnable()
        {
            RegisterButtonListeners();
            SubscribeToEvents();
        }

        private void Start()
        {
            SyncInitialHudState();
        }

        private void OnDisable()
        {
            UnregisterButtonListeners();
            UnsubscribeFromEvents();
            StopBalanceRollAndSnap();
            StopPaylinePulseAndRestore();
            StopJackpotPunchAndRestore();
            StopAnticipationGlowImmediate();
            StopFloatingWinImmediate();
        }

        private void OnValidate()
        {
            if (refillAmount < 1)
            {
                refillAmount = 1;
            }

            if (balanceRollDuration < 0f)
            {
                balanceRollDuration = 0f;
            }

            if (paylinePulseSpeed < 0.1f)
            {
                paylinePulseSpeed = 0.1f;
            }
        }

        private void RegisterButtonListeners()
        {
            if (spinButton != null)
            {
                spinButton.onClick.AddListener(HandleSpinClicked);
            }

            if (betUpButton != null)
            {
                betUpButton.onClick.AddListener(HandleBetUpClicked);
            }

            if (betDownButton != null)
            {
                betDownButton.onClick.AddListener(HandleBetDownClicked);
            }

            if (autoSpinButton != null)
            {
                autoSpinButton.onClick.AddListener(HandleAutoSpinClicked);
            }

            if (paytableButton != null)
            {
                paytableButton.onClick.AddListener(HandlePaytableClicked);
            }

            if (muteButton != null)
            {
                muteButton.onClick.AddListener(HandleMuteClicked);
            }

            if (leverButton != null)
            {
                leverButton.onClick.AddListener(HandleLeverClicked);
            }

            if (statsButton != null)
            {
                statsButton.onClick.AddListener(HandleStatsClicked);
            }
        }

        private void UnregisterButtonListeners()
        {
            if (spinButton != null)
            {
                spinButton.onClick.RemoveListener(HandleSpinClicked);
            }

            if (betUpButton != null)
            {
                betUpButton.onClick.RemoveListener(HandleBetUpClicked);
            }

            if (betDownButton != null)
            {
                betDownButton.onClick.RemoveListener(HandleBetDownClicked);
            }

            if (autoSpinButton != null)
            {
                autoSpinButton.onClick.RemoveListener(HandleAutoSpinClicked);
            }

            if (paytableButton != null)
            {
                paytableButton.onClick.RemoveListener(HandlePaytableClicked);
            }

            if (muteButton != null)
            {
                muteButton.onClick.RemoveListener(HandleMuteClicked);
            }

            if (leverButton != null)
            {
                leverButton.onClick.RemoveListener(HandleLeverClicked);
            }

            if (statsButton != null)
            {
                statsButton.onClick.RemoveListener(HandleStatsClicked);
            }
        }

        private void SubscribeToEvents()
        {
            if (slotMachineManager != null)
            {
                slotMachineManager.OnStateChanged += HandleStateChanged;
                slotMachineManager.OnBalanceChanged += HandleBalanceChanged;
                slotMachineManager.OnBetChanged += HandleBetChanged;
                slotMachineManager.OnSpinEvaluated += HandleSpinEvaluated;
                slotMachineManager.OnFreeSpinsChanged += HandleFreeSpinsChanged;
                slotMachineManager.OnAutoSpinChanged += HandleAutoSpinChanged;
                slotMachineManager.OnInsufficientFunds += HandleInsufficientFunds;
                slotMachineManager.OnJackpotChanged += HandleJackpotChanged;
                slotMachineManager.OnAnticipationChanged += HandleAnticipationChanged;
                slotMachineManager.OnCelebrationTriggered += HandleCelebrationTriggered;
            }

            if (audioManager != null)
            {
                audioManager.OnMuteChanged += HandleMuteChanged;
            }

            if (popupController != null)
            {
                popupController.OnVisibilityChanged += HandlePopupVisibilityChanged;
            }

            if (celebrationPopup != null)
            {
                celebrationPopup.OnVisibilityChanged += HandlePopupVisibilityChanged;
            }
        }

        private void UnsubscribeFromEvents()
        {
            if (slotMachineManager != null)
            {
                slotMachineManager.OnStateChanged -= HandleStateChanged;
                slotMachineManager.OnBalanceChanged -= HandleBalanceChanged;
                slotMachineManager.OnBetChanged -= HandleBetChanged;
                slotMachineManager.OnSpinEvaluated -= HandleSpinEvaluated;
                slotMachineManager.OnFreeSpinsChanged -= HandleFreeSpinsChanged;
                slotMachineManager.OnAutoSpinChanged -= HandleAutoSpinChanged;
                slotMachineManager.OnInsufficientFunds -= HandleInsufficientFunds;
                slotMachineManager.OnJackpotChanged -= HandleJackpotChanged;
                slotMachineManager.OnAnticipationChanged -= HandleAnticipationChanged;
                slotMachineManager.OnCelebrationTriggered -= HandleCelebrationTriggered;
            }

            if (audioManager != null)
            {
                audioManager.OnMuteChanged -= HandleMuteChanged;
            }

            if (popupController != null)
            {
                popupController.OnVisibilityChanged -= HandlePopupVisibilityChanged;
            }

            if (celebrationPopup != null)
            {
                celebrationPopup.OnVisibilityChanged -= HandlePopupVisibilityChanged;
            }
        }

        private void SyncInitialHudState()
        {
            if (slotMachineManager != null)
            {
                displayedBalance = slotMachineManager.Balance;
                targetBalance = displayedBalance;
                SetBalanceText(displayedBalance);
                SetBetText(slotMachineManager.CurrentBet);
                displayedJackpot = slotMachineManager.JackpotPool;
                SetJackpotText(displayedJackpot);
                HandleFreeSpinsChanged(slotMachineManager.FreeSpinsRemaining);
                HandleAutoSpinChanged(slotMachineManager.IsAutoSpinActive);
                UpdateButtonInteractability(slotMachineManager.CurrentState);
            }

            if (winText != null)
            {
                winText.text = "0";
            }

            if (statusText != null)
            {
                statusText.text = "READY";
            }

            HandleMuteChanged(audioManager != null && audioManager.IsMuted);
            SetPaylineHighlightActive(false);
            StopAnticipationGlowImmediate();
            StopFloatingWinImmediate();
        }

        // --- Button Handlers ---

        private void HandleSpinClicked()
        {
            if (audioManager != null)
            {
                audioManager.PlayButtonClick();
            }

            if (slotMachineManager != null)
            {
                slotMachineManager.RequestSpin();
            }
        }

        private void HandleBetUpClicked()
        {
            // SlotMachineManager.IncreaseBet() already triggers audioManager.PlayButtonClick().
            if (slotMachineManager != null)
            {
                slotMachineManager.IncreaseBet();
            }
        }

        private void HandleBetDownClicked()
        {
            // SlotMachineManager.DecreaseBet() already triggers audioManager.PlayButtonClick().
            if (slotMachineManager != null)
            {
                slotMachineManager.DecreaseBet();
            }
        }

        private void HandleAutoSpinClicked()
        {
            // SlotMachineManager.ToggleAutoSpin() already triggers audioManager.PlayButtonClick().
            if (slotMachineManager != null)
            {
                slotMachineManager.ToggleAutoSpin();
            }
        }

        private void HandlePaytableClicked()
        {
            if (audioManager != null)
            {
                audioManager.PlayButtonClick();
            }

            if (popupController == null || slotMachineManager == null)
            {
                return;
            }

            string paytableBody = BuildPaytableText(slotMachineManager);
            popupController.ShowInfo("Paytable", paytableBody);
        }

        private void HandleLeverClicked()
        {
            // Do not play button click here; SlotMachineManager already triggers audioManager.PlayLeverPull().
            if (slotMachineManager != null)
            {
                slotMachineManager.RequestSpin();
            }
        }

        private void HandleStatsClicked()
        {
            if (audioManager != null)
            {
                audioManager.PlayButtonClick();
            }

            if (popupController == null || slotMachineManager == null || slotMachineManager.SessionStats == null)
            {
                return;
            }

            string summary = slotMachineManager.SessionStats.FormatSummaryReport();
            popupController.ShowConfirmation(
                "SESSION STATS",
                summary,
                onYes: null,
                onNo: OpenResetConfirmPopup,
                yesLabel: "CLOSE",
                noLabel: "RESET");
        }

        private void OpenResetConfirmPopup()
        {
            if (popupController == null || slotMachineManager == null)
            {
                return;
            }

            popupController.ShowConfirmation(
                "RESET PROGRESS",
                "Reset balance, jackpot, and saved stats back to default?",
                onYes: () =>
                {
                    slotMachineManager.ResetProgress();
                    if (statusText != null)
                    {
                        statusText.text = "PROGRESS RESET";
                    }
                },
                onNo: null,
                yesLabel: "RESET",
                noLabel: "CANCEL");
        }

        private void HandleMuteClicked()
        {
            if (audioManager == null)
            {
                return;
            }

            bool wasMuted = audioManager.IsMuted;
            audioManager.ToggleMute();

            // Play confirmation click only when unmuting so audio feedback is audible.
            if (wasMuted)
            {
                audioManager.PlayButtonClick();
            }
        }

        // --- Event Handlers ---

        private void HandleStateChanged(GameState newState)
        {
            UpdateButtonInteractability(newState);

            if (newState == GameState.Spinning)
            {
                SetPaylineHighlightActive(false);
                StopFloatingWinImmediate();

                if (winText != null)
                {
                    winText.text = "0";
                }

                if (statusText != null)
                {
                    statusText.text = "SPINNING...";
                }
            }
        }

        private void HandleBalanceChanged(int newBalance)
        {
            targetBalance = newBalance;

            if (balanceRollCoroutine != null)
            {
                StopCoroutine(balanceRollCoroutine);
                balanceRollCoroutine = null;
            }

            // Smoothly animate upward for wins/refills; snap immediately for wager deductions.
            if (newBalance > displayedBalance && balanceRollDuration > 0f && isActiveAndEnabled)
            {
                balanceRollCoroutine = StartCoroutine(RollBalanceRoutine(displayedBalance, newBalance));
            }
            else
            {
                displayedBalance = newBalance;
                SetBalanceText(displayedBalance);
            }

            if (slotMachineManager != null)
            {
                UpdateButtonInteractability(slotMachineManager.CurrentState);
            }
        }

        private void HandleBetChanged(int newBet)
        {
            SetBetText(newBet);

            if (slotMachineManager != null)
            {
                UpdateButtonInteractability(slotMachineManager.CurrentState);
            }
        }

        private void HandleSpinEvaluated(SpinResult result)
        {
            if (winText != null)
            {
                winText.text = result.IsWin ? result.Payout.ToString("N0") : "0";
            }

            if (statusText != null)
            {
                string message = result.WinDescription;
                if (result.TriggeredBonus)
                {
                    message = $"{message} Free Spins Awarded!";
                }

                statusText.text = message;
            }

            SetPaylineHighlightActive(result.IsWin);

            if (result.IsWin && result.Payout > 0)
            {
                ShowFloatingWin(result.Payout, result.IsPartialPay);
            }
        }

        private void HandleJackpotChanged(int newPool)
        {
            bool increased = newPool > displayedJackpot;
            displayedJackpot = newPool;
            SetJackpotText(newPool);

            if (increased && jackpotBannerTransform != null && isActiveAndEnabled)
            {
                if (jackpotPunchCoroutine != null)
                {
                    StopCoroutine(jackpotPunchCoroutine);
                }

                jackpotPunchCoroutine = StartCoroutine(JackpotPunchRoutine());
            }
        }

        private void HandleAnticipationChanged(bool active)
        {
            if (anticipationPulseCoroutine != null)
            {
                StopCoroutine(anticipationPulseCoroutine);
                anticipationPulseCoroutine = null;
            }

            if (reel2AnticipationGlow == null)
            {
                return;
            }

            reel2AnticipationGlow.SetActive(active);
            if (active)
            {
                if (reel2AnticipationCanvasGroup == null)
                {
                    reel2AnticipationCanvasGroup = reel2AnticipationGlow.GetComponent<CanvasGroup>();
                }

                if (reel2AnticipationCanvasGroup != null)
                {
                    float intensity = slotMachineManager != null ? slotMachineManager.CurrentAnticipationIntensity : 0.7f;
                    reel2AnticipationCanvasGroup.alpha = Mathf.Lerp(0.62f, 1f, intensity);
                }

                if (isActiveAndEnabled)
                {
                    float intensity = slotMachineManager != null ? slotMachineManager.CurrentAnticipationIntensity : 0.7f;
                    anticipationPulseCoroutine = StartCoroutine(AnticipationPulseRoutine(intensity));
                }
            }
            else if (reel2AnticipationCanvasGroup != null)
            {
                reel2AnticipationCanvasGroup.alpha = 0f;
            }
        }

        private void HandleCelebrationTriggered(SpinResult result)
        {
            if (statusText != null)
            {
                if (result.IsJackpotWin)
                {
                    statusText.text = $"JACKPOT! WON {result.Payout:N0}!";
                }
                else if (result.TriggeredBonus)
                {
                    statusText.text = $"FREE SPINS UNLOCKED! (+{freeSpinsRewardCountDisplay})";
                }
            }

            if (celebrationPopup != null)
            {
                celebrationPopup.ShowCelebration(result, freeSpinsRewardCountDisplay);
            }
        }

        private void HandleFreeSpinsChanged(int remaining)
        {
            if (freeSpinsText == null)
            {
                return;
            }

            bool hasFreeSpins = remaining > 0;
            freeSpinsText.gameObject.SetActive(hasFreeSpins);
            freeSpinsText.text = hasFreeSpins ? $"FREE SPINS: {remaining}" : string.Empty;
        }

        private void HandleAutoSpinChanged(bool isActive)
        {
            if (autoSpinButtonLabel != null)
            {
                autoSpinButtonLabel.text = isActive ? "AUTO: ON" : "AUTO";
            }
        }

        private void HandleMuteChanged(bool isMuted)
        {
            if (muteButtonLabel != null)
            {
                muteButtonLabel.text = isMuted ? "MUTED" : "SFX";
            }
        }

        private void HandleInsufficientFunds()
        {
            if (popupController == null || slotMachineManager == null)
            {
                return;
            }

            popupController.ShowConfirmation(
                "Out of Credits",
                $"You don't have enough credits for a {slotMachineManager.CurrentBet} bet.\nRefill {refillAmount} free credits?",
                () => slotMachineManager.RefillCredits(refillAmount));
        }

        private void HandlePopupVisibilityChanged(bool isOpen)
        {
            // Combine both modal overlays so closing one never clears the pause state of the other.
            if (slotMachineManager != null)
            {
                bool isAnyModalOpen = (popupController != null && popupController.IsOpen) ||
                                      (celebrationPopup != null && celebrationPopup.IsOpen);
                slotMachineManager.SetPopupOpen(isAnyModalOpen);
            }
        }

        private void HandleKeyboardShortcuts()
        {
            if (slotMachineManager == null)
            {
                return;
            }

            bool celebrationOpen = celebrationPopup != null && celebrationPopup.IsOpen;
            bool infoOpen = popupController != null && popupController.IsOpen;

            if (Input.GetKeyDown(KeyCode.Space))
            {
                if (celebrationOpen)
                {
                    if (celebrationPopup.CanDismiss)
                    {
                        celebrationPopup.Hide();
                    }
                }
                else if (!infoOpen && slotMachineManager.IsAnticipationActive)
                {
                    slotMachineManager.RequestSkipAnticipation();
                }
                else if (!infoOpen && slotMachineManager.CurrentState == GameState.Idle)
                {
                    slotMachineManager.RequestSpin();
                }
            }
            else if (Input.GetKeyDown(KeyCode.Escape))
            {
                if (celebrationOpen)
                {
                    if (celebrationPopup.CanDismiss)
                    {
                        celebrationPopup.Hide();
                    }
                }
                else if (infoOpen)
                {
                    popupController.Hide();
                }
            }
        }

        // --- Helpers ---

        private void UpdateButtonInteractability(GameState state)
        {
            bool isIdle = state == GameState.Idle;
            bool canIncrease = slotMachineManager != null && slotMachineManager.CanIncreaseBet;
            bool canDecrease = slotMachineManager != null && slotMachineManager.CanDecreaseBet;

            if (spinButton != null)
            {
                spinButton.interactable = isIdle;
            }

            if (leverButton != null)
            {
                leverButton.interactable = isIdle;
            }

            if (betUpButton != null)
            {
                betUpButton.interactable = isIdle && canIncrease;
            }

            if (betDownButton != null)
            {
                betDownButton.interactable = isIdle && canDecrease;
            }

            if (paytableButton != null)
            {
                paytableButton.interactable = isIdle;
            }

            if (statsButton != null)
            {
                statsButton.interactable = isIdle;
            }

            // Keep Auto-Spin clickable during spins so players can cancel mid-spin; Mute is always available.
            if (autoSpinButton != null)
            {
                autoSpinButton.interactable = true;
            }

            if (muteButton != null)
            {
                muteButton.interactable = true;
            }
        }

        private IEnumerator RollBalanceRoutine(int startValue, int endValue)
        {
            float elapsed = 0f;
            int lastShown = startValue;

            while (elapsed < balanceRollDuration)
            {
                // Use unscaledDeltaTime so balance rolls visibly even behind celebration/modal popups.
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / balanceRollDuration);
                // Cubic ease-out makes the rolling counter decelerate crisply into the final total.
                float eased = 1f - Mathf.Pow(1f - u, 3f);
                int current = Mathf.RoundToInt(Mathf.Lerp(startValue, endValue, eased));

                if (current != lastShown)
                {
                    lastShown = current;
                    displayedBalance = current;
                    SetBalanceText(current);
                }

                yield return null;
            }

            displayedBalance = endValue;
            SetBalanceText(endValue);
            balanceRollCoroutine = null;
        }

        private void StopBalanceRollAndSnap()
        {
            if (balanceRollCoroutine != null)
            {
                StopCoroutine(balanceRollCoroutine);
                balanceRollCoroutine = null;
            }

            displayedBalance = targetBalance;
            SetBalanceText(displayedBalance);
        }

        private void SetPaylineHighlightActive(bool active)
        {
            CachePaylineColors();
            StopPaylinePulseAndRestore();

            if (!active || middlePaylineHighlight == null || !isActiveAndEnabled)
            {
                return;
            }

            paylinePulseCoroutine = StartCoroutine(PaylinePulseRoutine());
        }

        private IEnumerator PaylinePulseRoutine()
        {
            float elapsed = 0f;

            while (true)
            {
                elapsed += Time.deltaTime;
                float t = 0.5f - 0.5f * Mathf.Cos(elapsed * paylinePulseSpeed);
                middlePaylineHighlight.color = Color.Lerp(paylineBaseColor, paylineGlowColor, t);
                yield return null;
            }
        }

        private void StopPaylinePulseAndRestore()
        {
            if (paylinePulseCoroutine != null)
            {
                StopCoroutine(paylinePulseCoroutine);
                paylinePulseCoroutine = null;
            }

            if (paylineColorCached && middlePaylineHighlight != null)
            {
                middlePaylineHighlight.color = paylineBaseColor;
            }
        }

        private void CachePaylineColors()
        {
            if (paylineColorCached || middlePaylineHighlight == null)
            {
                return;
            }

            paylineBaseColor = middlePaylineHighlight.color;
            // Ensure the glow peak is visible even if the highlight starts fully transparent.
            paylineGlowColor = new Color(1f, 0.94f, 0.58f, Mathf.Max(paylineBaseColor.a, 0.85f));
            paylineColorCached = true;
        }

        private void SetBalanceText(int value)
        {
            if (balanceText != null)
            {
                balanceText.text = value.ToString("N0");
            }
        }

        private void SetBetText(int value)
        {
            if (betText != null)
            {
                betText.text = value.ToString("N0");
            }
        }

        private void SetJackpotText(int value)
        {
            if (jackpotValueText != null)
            {
                jackpotValueText.text = value.ToString("N0");
            }
        }

        private void CacheJackpotScale()
        {
            if (!jackpotScaleCached && jackpotBannerTransform != null)
            {
                jackpotBaseScale = jackpotBannerTransform.localScale;
                jackpotScaleCached = true;
            }
        }

        private IEnumerator JackpotPunchRoutine()
        {
            CacheJackpotScale();
            const float duration = 0.22f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.unscaledDeltaTime;
                float u = Mathf.Clamp01(elapsed / duration);
                float bump = Mathf.Sin(u * Mathf.PI) * 0.08f;
                if (jackpotBannerTransform != null)
                {
                    jackpotBannerTransform.localScale = jackpotBaseScale * (1f + bump);
                }

                yield return null;
            }

            if (jackpotBannerTransform != null)
            {
                jackpotBannerTransform.localScale = jackpotBaseScale;
            }

            jackpotPunchCoroutine = null;
        }

        private void StopJackpotPunchAndRestore()
        {
            if (jackpotPunchCoroutine != null)
            {
                StopCoroutine(jackpotPunchCoroutine);
                jackpotPunchCoroutine = null;
            }

            if (jackpotScaleCached && jackpotBannerTransform != null)
            {
                jackpotBannerTransform.localScale = jackpotBaseScale;
            }
        }

        private IEnumerator AnticipationPulseRoutine(float intensity)
        {
            float clamped = Mathf.Clamp01(intensity);
            float pulseSpeed = Mathf.Lerp(9f, 22f, clamped);
            float minAlpha = Mathf.Lerp(0.18f, 0.38f, clamped);
            float peakAlpha = Mathf.Lerp(0.62f, 1f, clamped);
            float elapsed = 0f;

            while (true)
            {
                elapsed += Time.unscaledDeltaTime;
                float t = 0.5f - 0.5f * Mathf.Cos(elapsed * pulseSpeed);
                if (reel2AnticipationCanvasGroup != null)
                {
                    reel2AnticipationCanvasGroup.alpha = Mathf.Lerp(minAlpha, peakAlpha, t);
                }

                yield return null;
            }
        }

        private void StopAnticipationGlowImmediate()
        {
            if (anticipationPulseCoroutine != null)
            {
                StopCoroutine(anticipationPulseCoroutine);
                anticipationPulseCoroutine = null;
            }

            if (reel2AnticipationCanvasGroup != null)
            {
                reel2AnticipationCanvasGroup.alpha = 0f;
            }

            if (reel2AnticipationGlow != null)
            {
                reel2AnticipationGlow.SetActive(false);
            }
        }

        private void CacheFloatingWinState()
        {
            if (!floatingWinCached && floatingWinText != null)
            {
                floatingWinBasePos = floatingWinText.rectTransform.anchoredPosition;
                floatingWinBaseColor = floatingWinText.color;
                floatingWinCached = true;
            }
        }

        private void ShowFloatingWin(int payout, bool isPartialPay)
        {
            if (floatingWinText == null || !isActiveAndEnabled)
            {
                return;
            }

            CacheFloatingWinState();
            if (floatingWinCoroutine != null)
            {
                StopCoroutine(floatingWinCoroutine);
            }

            floatingWinText.text = $"+{payout:N0}";
            floatingWinText.color = isPartialPay
                ? new Color(1f, 0.86f, 0.45f, 1f)
                : new Color(0.5f, 1f, 0.62f, 1f);
            floatingWinText.rectTransform.anchoredPosition = floatingWinBasePos;
            floatingWinText.gameObject.SetActive(true);
            floatingWinCoroutine = StartCoroutine(FloatingWinRoutine(floatingWinText.color));
        }

        private IEnumerator FloatingWinRoutine(Color startColor)
        {
            const float duration = 0.95f;
            float elapsed = 0f;

            while (elapsed < duration)
            {
                elapsed += Time.deltaTime;
                float u = Mathf.Clamp01(elapsed / duration);
                float rise = (1f - (1f - u) * (1f - u)) * 58f;
                float alpha = u > 0.55f ? Mathf.Clamp01(1f - (u - 0.55f) / 0.45f) : 1f;

                floatingWinText.rectTransform.anchoredPosition = floatingWinBasePos + new Vector2(0f, rise);
                Color c = startColor;
                c.a = alpha;
                floatingWinText.color = c;
                yield return null;
            }

            StopFloatingWinImmediate();
        }

        private void StopFloatingWinImmediate()
        {
            if (floatingWinCoroutine != null)
            {
                StopCoroutine(floatingWinCoroutine);
                floatingWinCoroutine = null;
            }

            if (floatingWinText != null)
            {
                if (floatingWinCached)
                {
                    floatingWinText.rectTransform.anchoredPosition = floatingWinBasePos;
                    floatingWinText.color = floatingWinBaseColor;
                }

                floatingWinText.gameObject.SetActive(false);
            }
        }

        private static string BuildPaytableText(SlotMachineManager manager)
        {
            IReadOnlyList<SymbolData> symbolList = manager != null ? manager.Symbols : null;
            if (symbolList == null || symbolList.Count == 0)
            {
                return "No symbols configured.";
            }

            StringBuilder sb = new StringBuilder();
            for (int i = 0; i < symbolList.Count; i++)
            {
                SymbolData symbol = symbolList[i];
                if (symbol == null)
                {
                    continue;
                }

                string label = !string.IsNullOrEmpty(symbol.DisplayName)
                    ? symbol.DisplayName
                    : (!string.IsNullOrEmpty(symbol.SymbolId) ? symbol.SymbolId : symbol.name);

                sb.Append(label);
                sb.Append("  —  3x: ");
                sb.Append(symbol.ThreeOfAKindMultiplier);
                sb.Append("x Bet");

                if (symbol.IsWild)
                {
                    sb.Append(" [WILD]");
                }

                if (symbol.IsBonusScatter)
                {
                    sb.Append(" [BONUS]");
                }

                if (i < symbolList.Count - 1)
                {
                    sb.AppendLine();
                }
            }

            if (manager.EnableCherryPartialPay)
            {
                if (manager.TwoCherryMultiplier > 0f)
                {
                    sb.AppendLine();
                    sb.Append($"2x Cherry (center line): {manager.TwoCherryMultiplier:0.#}x Bet (partial refund)");
                }

                if (manager.OneCherryLeftReelMultiplier > 0f)
                {
                    sb.AppendLine();
                    sb.Append($"Left-Reel Cherry: {manager.OneCherryLeftReelMultiplier:0.#}x Bet (partial refund)");
                }
            }

            sb.AppendLine();
            sb.Append($"3x Lucky 7: {manager.CurrentJackpotSharePercent:0.#}% of Jackpot ({manager.JackpotPool:N0}) (Max Bet = 100%)\n");
            sb.Append("CENTER PAYLINE ONLY — 3 matching symbols required to win.\n");
            sb.Append("3x Triple BAR (center line): +3 Free Spins.");
            return sb.ToString();
        }
    }
}
