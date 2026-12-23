using System;
using System.Collections.Generic;
using System.Text;

namespace SlotMachine.Economy
{
    /// <summary>
    /// Immutable summary of a single resolved spin stored in the recent-history ring.
    /// </summary>
    public readonly struct SpinHistoryEntry
    {
        /// <summary>Gets the credits wagered on the spin (0 for free spins).</summary>
        public int BetPaid { get; }

        /// <summary>Gets the total credits awarded on the spin.</summary>
        public int Payout { get; }

        /// <summary>Gets the short label describing the spin outcome.</summary>
        public string Label { get; }

        /// <summary>Gets whether the spin produced a line or partial-pay win.</summary>
        public bool IsWin { get; }

        /// <summary>Gets whether the win was a Cherry partial pay.</summary>
        public bool IsPartialPay { get; }

        /// <summary>Gets whether the spin triggered the progressive mini-jackpot.</summary>
        public bool IsJackpot { get; }

        /// <summary>Gets whether the spin triggered Bonus Free Spins.</summary>
        public bool IsBonus { get; }

        /// <summary>
        /// Initializes a new instance of <see cref="SpinHistoryEntry"/>.
        /// </summary>
        public SpinHistoryEntry(
            int betPaid,
            int payout,
            string label,
            bool isWin,
            bool isPartialPay,
            bool isJackpot,
            bool isBonus)
        {
            BetPaid = betPaid;
            Payout = payout;
            Label = label ?? string.Empty;
            IsWin = isWin;
            IsPartialPay = isPartialPay;
            IsJackpot = isJackpot;
            IsBonus = isBonus;
        }
    }

    /// <summary>
    /// Pure C# tracker for session KPIs, win streaks, net profit, and the last 5 spins (newest first).
    /// </summary>
    public sealed class SessionStatsTracker
    {
        private const int MaxHistoryCount = 5;

        private readonly List<SpinHistoryEntry> recentHistory = new List<SpinHistoryEntry>(MaxHistoryCount);

        /// <summary>Gets the total number of spins recorded.</summary>
        public int TotalSpins { get; private set; }

        /// <summary>Gets the total number of net-positive winning spins recorded (payout &gt; bet paid).</summary>
        public int TotalWins { get; private set; }

        /// <summary>Gets the total number of partial-pay/refund spins (0 &lt; payout &lt;= bet paid).</summary>
        public int TotalPartialPays { get; private set; }

        /// <summary>Gets the net-positive win percentage in the range [0, 100].</summary>
        public float WinRatePercent => TotalSpins > 0 ? (TotalWins * 100f) / TotalSpins : 0f;

        /// <summary>Gets the single largest spin payout recorded.</summary>
        public int BiggestWin { get; private set; }

        /// <summary>Gets the cumulative credits wagered (excluding free spins).</summary>
        public long TotalWagered { get; private set; }

        /// <summary>Gets the cumulative credits returned as payouts.</summary>
        public long TotalReturned { get; private set; }

        /// <summary>Gets net profit (<see cref="TotalReturned"/> - <see cref="TotalWagered"/>).</summary>
        public long NetProfit => TotalReturned - TotalWagered;

        /// <summary>Gets the current consecutive winning-spin streak.</summary>
        public int CurrentWinStreak { get; private set; }

        /// <summary>Gets the longest consecutive winning-spin streak achieved.</summary>
        public int BestWinStreak { get; private set; }

        /// <summary>Gets the most recent spin entries (bounded to 5, newest first).</summary>
        public IReadOnlyList<SpinHistoryEntry> RecentHistory => recentHistory;

        /// <summary>
        /// Records a completed spin outcome, updating totals, streaks, and recent history.
        /// Pass <paramref name="betPaid"/> as <c>0</c> for free spins.
        /// </summary>
        /// <param name="betPaid">Credits deducted for this spin (0 on free spins).</param>
        /// <param name="result">Evaluated spin outcome.</param>
        public void RecordSpin(int betPaid, SpinResult result)
        {
            int safeBet = Math.Max(0, betPaid);
            int safePayout = Math.Max(0, result.PayoutAmount);

            TotalSpins++;
            TotalWagered += safeBet;
            TotalReturned += safePayout;

            // Separate genuine net-positive wins (payout > betPaid) from partial refunds (0 < payout <= betPaid).
            // On Free Spins (betPaid == 0), any positive payout is strictly net-positive.
            bool isNetPositiveWin = safePayout > safeBet;
            bool isPartialRefund = safePayout > 0 && safePayout <= safeBet;

            if (isNetPositiveWin)
            {
                TotalWins++;
                CurrentWinStreak++;
                if (CurrentWinStreak > BestWinStreak)
                {
                    BestWinStreak = CurrentWinStreak;
                }

                if (safePayout > BiggestWin)
                {
                    BiggestWin = safePayout;
                }
            }
            else if (isPartialRefund)
            {
                TotalPartialPays++;
                CurrentWinStreak = 0;
            }
            else
            {
                CurrentWinStreak = 0;
            }

            string label = BuildHistoryLabel(result);
            SpinHistoryEntry entry = new SpinHistoryEntry(
                safeBet,
                safePayout,
                label,
                result.IsWin,
                result.IsPartialPay,
                result.IsJackpotWin,
                result.TriggeredBonus);

            recentHistory.Insert(0, entry);
            if (recentHistory.Count > MaxHistoryCount)
            {
                recentHistory.RemoveAt(recentHistory.Count - 1);
            }
        }

        /// <summary>
        /// Restores persisted cumulative statistics from save storage.
        /// </summary>
        public void RestoreTotals(
            int totalSpins,
            int totalWins,
            int biggestWin,
            long totalWagered,
            long totalReturned,
            int bestWinStreak,
            int totalPartialPays = 0)
        {
            TotalSpins = Math.Max(0, totalSpins);
            TotalWins = Math.Max(0, Math.Min(totalWins, TotalSpins));
            TotalPartialPays = Math.Max(0, Math.Min(totalPartialPays, TotalSpins - TotalWins));
            BiggestWin = Math.Max(0, biggestWin);
            TotalWagered = Math.Max(0L, totalWagered);
            TotalReturned = Math.Max(0L, totalReturned);
            BestWinStreak = Math.Max(0, bestWinStreak);
            CurrentWinStreak = 0;
        }

        /// <summary>
        /// Clears all session statistics and recent spin history.
        /// </summary>
        public void ResetStats()
        {
            TotalSpins = 0;
            TotalWins = 0;
            TotalPartialPays = 0;
            BiggestWin = 0;
            TotalWagered = 0L;
            TotalReturned = 0L;
            CurrentWinStreak = 0;
            BestWinStreak = 0;
            recentHistory.Clear();
        }

        /// <summary>
        /// Formats a clean, TMP-friendly summary report of session stats and recent spin history.
        /// </summary>
        public string FormatSummaryReport()
        {
            StringBuilder sb = new StringBuilder();
            sb.AppendLine($"Spins: {TotalSpins:N0}   Wins (Net+): {TotalWins:N0}   Partial Pays: {TotalPartialPays:N0}");
            sb.AppendLine($"Win Rate: {WinRatePercent:0.0}%   Biggest Win: {BiggestWin:N0}   Best Streak: {BestWinStreak}");
            sb.AppendLine($"Wagered: {TotalWagered:N0}   Returned: {TotalReturned:N0}");

            string profitSign = NetProfit > 0 ? "+" : string.Empty;
            sb.AppendLine($"Net Profit: {profitSign}{NetProfit:N0}");

            if (recentHistory.Count > 0)
            {
                sb.AppendLine();
                sb.AppendLine("Recent Spins:");
                for (int i = 0; i < recentHistory.Count; i++)
                {
                    SpinHistoryEntry e = recentHistory[i];
                    string betLabel = e.BetPaid == 0 ? "FREE" : e.BetPaid.ToString("N0");
                    sb.AppendLine($"• {e.Label} (Bet: {betLabel} → Won: {e.Payout:N0})");
                }
            }

            return sb.ToString().TrimEnd();
        }

        private static string BuildHistoryLabel(SpinResult result)
        {
            if (result.IsJackpotWin)
            {
                return "JACKPOT";
            }

            if (result.TriggeredBonus && !result.IsWin)
            {
                return "BONUS";
            }

            if (result.IsPartialPay)
            {
                return "Cherry Pay";
            }

            if (result.IsWin && result.WinningSymbol != null)
            {
                string symName = !string.IsNullOrEmpty(result.WinningSymbol.DisplayName)
                    ? result.WinningSymbol.DisplayName
                    : result.WinningSymbol.SymbolId;
                return result.TriggeredBonus ? $"3x {symName} + BONUS" : $"3x {symName}";
            }

            return result.IsWin ? "Win" : "No Win";
        }
    }
}
