using System;
using System.Collections.Generic;
using SlotMachine.Data;
using UnityEngine;

namespace SlotMachine.Economy
{
    /// <summary>
    /// Immutable outcome produced by <see cref="PayoutEvaluator.Evaluate(IReadOnlyList{SymbolData}, int)"/>.
    /// Implemented as a readonly struct to avoid per-spin heap allocations.
    /// </summary>
    public readonly struct SpinResult
    {
        /// <summary>
        /// Gets a value indicating whether the 3 landed symbols formed a winning match.
        /// </summary>
        public bool IsWin { get; }

        /// <summary>
        /// Gets a value indicating whether at least one Wild symbol contributed to the win.
        /// </summary>
        public bool IsWildWin { get; }

        /// <summary>
        /// Gets a value indicating whether 2 or more Bonus Scatter symbols landed on the spin.
        /// </summary>
        public bool TriggeredBonus { get; }

        /// <summary>
        /// Gets the resolved winning symbol for a winning spin, or <c>null</c> on a losing spin.
        /// </summary>
        public SymbolData WinningSymbol { get; }

        /// <summary>
        /// Gets a value indicating whether this win came from a Cherry partial-pay rule.
        /// </summary>
        public bool IsPartialPay { get; }

        /// <summary>
        /// Gets a value indicating whether all 3 landed symbols naturally shared <c>IsWild == true</c>.
        /// </summary>
        public bool IsJackpotWin { get; }

        /// <summary>
        /// Gets the line or partial-pay payout before any progressive jackpot bonus is added.
        /// </summary>
        public int BasePayout { get; }

        /// <summary>
        /// Gets the progressive mini-jackpot payout awarded on top of <see cref="BasePayout"/>.
        /// </summary>
        public int JackpotPayout { get; }

        /// <summary>
        /// Gets the total credit payout awarded (<see cref="BasePayout"/> + <see cref="JackpotPayout"/>).
        /// </summary>
        public int PayoutAmount { get; }

        /// <summary>
        /// Alias for <see cref="PayoutAmount"/> returning the total credit payout credited.
        /// </summary>
        public int Payout => PayoutAmount;

        /// <summary>
        /// Gets a human-readable summary describing the spin result.
        /// </summary>
        public string WinDescription { get; }

        /// <summary>
        /// Backward-compatible constructor initializing a standard <see cref="SpinResult"/>.
        /// </summary>
        public SpinResult(
            bool isWin,
            bool isWildWin,
            bool triggeredBonus,
            SymbolData winningSymbol,
            int payoutAmount,
            string winDescription)
            : this(
                isWin,
                isWildWin,
                triggeredBonus,
                winningSymbol,
                payoutAmount,
                winDescription,
                isPartialPay: false,
                isJackpotWin: false,
                basePayout: payoutAmount,
                jackpotPayout: 0)
        {
        }

        /// <summary>
        /// Initializes a new instance of <see cref="SpinResult"/> with partial-pay and jackpot details.
        /// </summary>
        public SpinResult(
            bool isWin,
            bool isWildWin,
            bool triggeredBonus,
            SymbolData winningSymbol,
            int payoutAmount,
            string winDescription,
            bool isPartialPay,
            bool isJackpotWin,
            int basePayout,
            int jackpotPayout)
        {
            IsWin = isWin;
            IsWildWin = isWildWin;
            TriggeredBonus = triggeredBonus;
            WinningSymbol = winningSymbol;
            IsPartialPay = isPartialPay;
            IsJackpotWin = isJackpotWin;
            BasePayout = Math.Max(0, basePayout);
            JackpotPayout = Math.Max(0, jackpotPayout);
            long total = (long)BasePayout + JackpotPayout;
            PayoutAmount = payoutAmount > 0 && JackpotPayout == 0 && BasePayout == payoutAmount
                ? payoutAmount
                : (total > int.MaxValue ? int.MaxValue : (int)total);
            WinDescription = winDescription ?? string.Empty;
        }

        /// <summary>
        /// Returns a copy of this result with the claimed progressive jackpot amount attached.
        /// </summary>
        /// <param name="jackpotAmount">Claimed jackpot credits (clamped to &gt;= 0).</param>
        public SpinResult WithJackpotPayout(int jackpotAmount)
        {
            int safeJackpot = Math.Max(0, jackpotAmount);
            long combined = (long)BasePayout + safeJackpot;
            int total = combined > int.MaxValue ? int.MaxValue : (int)combined;
            string description = safeJackpot > 0
                ? $"{WinDescription} JACKPOT +{safeJackpot:N0}!"
                : WinDescription;

            return new SpinResult(
                isWin: true,
                isWildWin: IsWildWin,
                triggeredBonus: TriggeredBonus,
                winningSymbol: WinningSymbol,
                payoutAmount: total,
                winDescription: description,
                isPartialPay: false,
                isJackpotWin: true,
                basePayout: BasePayout,
                jackpotPayout: safeJackpot);
        }
    }

    /// <summary>
    /// Pure C# evaluator that determines wins, Wild substitutions, bonus triggers, and payouts for 3-reel spins.
    /// </summary>
    public sealed class PayoutEvaluator
    {
        private const int RequiredReelCount = 3;
        private const int BonusScatterThreshold = 3;
        private const string Lucky7SymbolId = "sym_lucky7";

        /// <summary>
        /// Evaluates the 3 landed reel symbols. Only an exact 3-of-a-kind match awards a payout.
        /// </summary>
        public SpinResult Evaluate(IReadOnlyList<SymbolData> landedSymbols, int currentBet)
        {
            return Evaluate(
                landedSymbols,
                currentBet,
                enableCherryPartialPay: false,
                twoCherryMultiplier: 0f,
                oneCherryLeftReelMultiplier: 0f);
        }

        /// <summary>
        /// Evaluates the 3 landed reel symbols. Only an exact 3-of-a-kind match awards a payout.
        /// Partial-pay parameters are kept only for signature compatibility and are ignored.
        /// </summary>
        public SpinResult Evaluate(
            IReadOnlyList<SymbolData> landedSymbols,
            int currentBet,
            bool enableCherryPartialPay,
            float twoCherryMultiplier = 0f,
            float oneCherryLeftReelMultiplier = 0f)
        {
            if (landedSymbols == null)
            {
                throw new ArgumentNullException(nameof(landedSymbols));
            }

            if (landedSymbols.Count != RequiredReelCount)
            {
                throw new ArgumentException(
                    $"Expected exactly {RequiredReelCount} landed symbols, but received {landedSymbols.Count}.",
                    nameof(landedSymbols));
            }

            if (currentBet < 0)
            {
                throw new ArgumentOutOfRangeException(nameof(currentBet), currentBet, "Current bet cannot be negative.");
            }

            for (int i = 0; i < RequiredReelCount; i++)
            {
                if (landedSymbols[i] == null)
                {
                    throw new ArgumentException($"Landed symbol at index {i} is null.", nameof(landedSymbols));
                }
            }

            SymbolData first = landedSymbols[0];
            bool allMatch = AreSameSymbol(first, landedSymbols[1]) && AreSameSymbol(first, landedSymbols[2]);

            if (!allMatch)
            {
                return new SpinResult(
                    isWin: false,
                    isWildWin: false,
                    triggeredBonus: false,
                    winningSymbol: null,
                    payoutAmount: 0,
                    winDescription: "No win. Try again!",
                    isPartialPay: false,
                    isJackpotWin: false,
                    basePayout: 0,
                    jackpotPayout: 0);
            }

            int payout = CalculatePayout(currentBet, first.ThreeOfAKindMultiplier);
            bool triggeredBonus = first.IsBonusScatter;
            bool isJackpot = first.IsWild ||
                string.Equals(first.SymbolId, Lucky7SymbolId, StringComparison.OrdinalIgnoreCase);

            string symbolLabel = GetSymbolLabel(first);
            string description = isJackpot
                ? $"JACKPOT! 3x {symbolLabel} pays {payout}."
                : $"3-of-a-Kind! {symbolLabel} pays {payout}.";

            if (triggeredBonus)
            {
                description += $" Bonus Triggered! ({BonusScatterThreshold}x Bonus)";
            }

            return new SpinResult(
                isWin: true,
                isWildWin: false,
                triggeredBonus: triggeredBonus,
                winningSymbol: first,
                payoutAmount: payout,
                winDescription: description,
                isPartialPay: false,
                isJackpotWin: isJackpot,
                basePayout: payout,
                jackpotPayout: 0);
        }

        private static bool AreSameSymbol(SymbolData first, SymbolData second)
        {
            if (ReferenceEquals(first, second))
            {
                return true;
            }

            if (!string.IsNullOrEmpty(first.SymbolId) && !string.IsNullOrEmpty(second.SymbolId))
            {
                return string.Equals(first.SymbolId, second.SymbolId, StringComparison.Ordinal);
            }

            return false;
        }

        private static int CalculatePayout(int currentBet, int multiplier)
        {
            if (multiplier <= 0 || currentBet <= 0)
            {
                return 0;
            }

            long total = (long)currentBet * multiplier;
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        private static string GetSymbolLabel(SymbolData symbol)
        {
            if (!string.IsNullOrEmpty(symbol.DisplayName))
            {
                return symbol.DisplayName;
            }

            if (!string.IsNullOrEmpty(symbol.SymbolId))
            {
                return symbol.SymbolId;
            }

            return symbol.name;
        }
    }
}
