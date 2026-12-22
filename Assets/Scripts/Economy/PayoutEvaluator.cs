using System;
using System.Collections.Generic;
using SlotMachine.Data;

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
        /// Gets the total credit payout awarded for the line win.
        /// </summary>
        public int PayoutAmount { get; }

        /// <summary>
        /// Gets a human-readable summary describing the spin result.
        /// </summary>
        public string WinDescription { get; }

        /// <summary>
        /// Initializes a new instance of <see cref="SpinResult"/>.
        /// </summary>
        public SpinResult(
            bool isWin,
            bool isWildWin,
            bool triggeredBonus,
            SymbolData winningSymbol,
            int payoutAmount,
            string winDescription)
        {
            IsWin = isWin;
            IsWildWin = isWildWin;
            TriggeredBonus = triggeredBonus;
            WinningSymbol = winningSymbol;
            PayoutAmount = payoutAmount;
            WinDescription = winDescription ?? string.Empty;
        }
    }

    /// <summary>
    /// Pure C# evaluator that determines wins, Wild substitutions, bonus triggers, and payouts for 3-reel spins.
    /// </summary>
    public sealed class PayoutEvaluator
    {
        private const int RequiredReelCount = 3;
        private const int BonusScatterThreshold = 2;

        /// <summary>
        /// Evaluates the 3 landed reel symbols against the wagered bet.
        /// </summary>
        /// <param name="landedSymbols">Exactly 3 non-null symbols representing the landed payline.</param>
        /// <param name="currentBet">The wager placed on the spin. Must be non-negative.</param>
        /// <returns>A <see cref="SpinResult"/> describing line wins, Wild usage, bonus triggers, and payout.</returns>
        public SpinResult Evaluate(IReadOnlyList<SymbolData> landedSymbols, int currentBet)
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

            int scatterCount = 0;
            int wildCount = 0;
            SymbolData targetNonWild = null;
            SymbolData bestWild = null;
            bool allNonWildsMatch = true;

            for (int i = 0; i < RequiredReelCount; i++)
            {
                SymbolData symbol = landedSymbols[i];
                if (symbol == null)
                {
                    throw new ArgumentException($"Landed symbol at index {i} is null.", nameof(landedSymbols));
                }

                // Bonus scatter detection runs independently of line-match evaluation.
                if (symbol.IsBonusScatter)
                {
                    scatterCount++;
                }

                if (symbol.IsWild)
                {
                    wildCount++;
                    if (bestWild == null || symbol.ThreeOfAKindMultiplier > bestWild.ThreeOfAKindMultiplier)
                    {
                        bestWild = symbol;
                    }
                }
                else if (targetNonWild == null)
                {
                    targetNonWild = symbol;
                }
                else if (!AreSameSymbol(targetNonWild, symbol))
                {
                    allNonWildsMatch = false;
                }
            }

            bool triggeredBonus = scatterCount >= BonusScatterThreshold;

            // Case 1: All 3 symbols are Wild -> pay using the Wild symbol's own multiplier.
            if (targetNonWild == null)
            {
                int payout = CalculatePayout(currentBet, bestWild.ThreeOfAKindMultiplier);
                string description = $"Triple WILD! 3x {GetSymbolLabel(bestWild)} pays {payout}.";
                if (triggeredBonus)
                {
                    description += $" Bonus Triggered! ({scatterCount} Scatters)";
                }

                return new SpinResult(
                    isWin: true,
                    isWildWin: true,
                    triggeredBonus: triggeredBonus,
                    winningSymbol: bestWild,
                    payoutAmount: payout,
                    winDescription: description);
            }

            // Case 2: All non-Wild symbols match; any Wilds substitute to complete the 3-of-a-kind.
            if (allNonWildsMatch)
            {
                bool isWildWin = wildCount > 0;
                int payout = CalculatePayout(currentBet, targetNonWild.ThreeOfAKindMultiplier);
                string symbolLabel = GetSymbolLabel(targetNonWild);
                string description = isWildWin
                    ? $"WILD 3-of-a-Kind! {symbolLabel} pays {payout}."
                    : $"3-of-a-Kind! {symbolLabel} pays {payout}.";

                if (triggeredBonus)
                {
                    description += $" Bonus Triggered! ({scatterCount} Scatters)";
                }

                return new SpinResult(
                    isWin: true,
                    isWildWin: isWildWin,
                    triggeredBonus: triggeredBonus,
                    winningSymbol: targetNonWild,
                    payoutAmount: payout,
                    winDescription: description);
            }

            // Case 3: No 3-of-a-kind match (a bonus scatter can still be triggered).
            string lossDescription = triggeredBonus
                ? $"Bonus Triggered! ({scatterCount} Scatters)"
                : "No win. Try again!";

            return new SpinResult(
                isWin: false,
                isWildWin: false,
                triggeredBonus: triggeredBonus,
                winningSymbol: null,
                payoutAmount: 0,
                winDescription: lossDescription);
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
