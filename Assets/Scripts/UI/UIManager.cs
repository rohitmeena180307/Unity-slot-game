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

        [Header("HUD Buttons")]
        [SerializeField] private Button spinButton = null;
        [SerializeField] private Button betUpButton = null;
        [SerializeField] private Button betDownButton = null;
        [SerializeField] private Button autoSpinButton = null;
        [SerializeField] private Button paytableButton = null;
        [SerializeField] private Button muteButton = null;

        [Header("Visual Feedback & Tuning")]
        [Tooltip("Optional Image highlighting the center payline on wins (e.g., slot_machine_Middle_box).")]
        [SerializeField] private Image middlePaylineHighlight = null;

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

        private void Awake()
        {
            CachePaylineColors();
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
            }

            if (audioManager != null)
            {
                audioManager.OnMuteChanged += HandleMuteChanged;
            }

            if (popupController != null)
            {
                popupController.OnVisibilityChanged += HandlePopupVisibilityChanged;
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
            }

            if (audioManager != null)
            {
                audioManager.OnMuteChanged -= HandleMuteChanged;
            }

            if (popupController != null)
            {
                popupController.OnVisibilityChanged -= HandlePopupVisibilityChanged;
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

            string paytableBody = BuildPaytableText(slotMachineManager.Symbols);
            popupController.ShowInfo("Paytable", paytableBody);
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
                winText.text = result.IsWin ? result.PayoutAmount.ToString("N0") : "0";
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
            if (slotMachineManager != null)
            {
                slotMachineManager.SetPopupOpen(isOpen);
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
                elapsed += Time.deltaTime;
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

        private static string BuildPaytableText(IReadOnlyList<SymbolData> symbolList)
        {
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

            sb.AppendLine();
            sb.AppendLine();
            sb.Append("Match all 3 symbols to win.\n");
            sb.Append("WILD substitutes for any symbol.\n");
            sb.Append("2+ BONUS symbols award Free Spins.");
            return sb.ToString();
        }
    }
}
