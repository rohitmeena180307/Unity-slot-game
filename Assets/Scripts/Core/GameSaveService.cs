using System;
using System.Globalization;
using UnityEngine;

namespace SlotMachine.Core
{
    /// <summary>
    /// Value payload persisted across sessions via <see cref="GameSaveService"/>.
    /// </summary>
    public struct SaveData
    {
        /// <summary>Saved player credit balance.</summary>
        public int Balance;

        /// <summary>Saved zero-based index into the bet-steps array.</summary>
        public int BetIndex;

        /// <summary>Saved double-precision progressive mini-jackpot pool.</summary>
        public double JackpotPool;

        /// <summary>Saved audio mute preference.</summary>
        public bool IsMuted;

        /// <summary>Saved cumulative spins count.</summary>
        public int TotalSpins;

        /// <summary>Saved cumulative net-positive winning spins count.</summary>
        public int TotalWins;

        /// <summary>Saved cumulative partial-pay/refund spins count.</summary>
        public int TotalPartialPays;

        /// <summary>Saved single largest payout.</summary>
        public int BiggestWin;

        /// <summary>Saved cumulative credits wagered.</summary>
        public long TotalWagered;

        /// <summary>Saved cumulative credits returned.</summary>
        public long TotalReturned;

        /// <summary>Saved best consecutive win streak.</summary>
        public int BestWinStreak;
    }

    /// <summary>
    /// WebGL-safe <see cref="PlayerPrefs"/> persistence service using versioned keys.
    /// Always calls <see cref="PlayerPrefs.Save"/> on writes so IndexedDB flushes reliably in WebGL.
    /// Implemented as an instance class with zero static fields for Unity 6.7 analyzer compliance.
    /// </summary>
    public sealed class GameSaveService
    {
        private const string KeyPrefix = "SlotMachine_v1_";
        private const string KeyHasSave = KeyPrefix + "HasSave";
        private const string KeyBalance = KeyPrefix + "Balance";
        private const string KeyBetIndex = KeyPrefix + "BetIndex";
        private const string KeyJackpotPool = KeyPrefix + "JackpotPool";
        private const string KeyIsMuted = KeyPrefix + "IsMuted";
        private const string KeyTotalSpins = KeyPrefix + "TotalSpins";
        private const string KeyTotalWins = KeyPrefix + "TotalWins";
        private const string KeyTotalPartialPays = KeyPrefix + "TotalPartialPays";
        private const string KeyBiggestWin = KeyPrefix + "BiggestWin";
        private const string KeyTotalWagered = KeyPrefix + "TotalWagered";
        private const string KeyTotalReturned = KeyPrefix + "TotalReturned";
        private const string KeyBestWinStreak = KeyPrefix + "BestWinStreak";

        /// <summary>
        /// Attempts to load saved game state from <see cref="PlayerPrefs"/>, validating and
        /// clamping all fields to safe ranges.
        /// </summary>
        /// <param name="data">Populated save payload when this method returns <c>true</c>.</param>
        /// <returns><c>true</c> if a save exists; otherwise <c>false</c>.</returns>
        public bool TryLoad(out SaveData data)
        {
            data = default;
            if (PlayerPrefs.GetInt(KeyHasSave, 0) != 1)
            {
                return false;
            }

            data.Balance = Math.Max(0, PlayerPrefs.GetInt(KeyBalance, 0));
            data.BetIndex = Math.Max(0, PlayerPrefs.GetInt(KeyBetIndex, 0));
            data.JackpotPool = ReadSafeDouble(KeyJackpotPool, 0d);
            data.IsMuted = PlayerPrefs.GetInt(KeyIsMuted, 0) == 1;
            data.TotalSpins = Math.Max(0, PlayerPrefs.GetInt(KeyTotalSpins, 0));
            data.TotalWins = Math.Max(0, Math.Min(PlayerPrefs.GetInt(KeyTotalWins, 0), data.TotalSpins));
            data.TotalPartialPays = Math.Max(0, Math.Min(PlayerPrefs.GetInt(KeyTotalPartialPays, 0), data.TotalSpins - data.TotalWins));
            data.BiggestWin = Math.Max(0, PlayerPrefs.GetInt(KeyBiggestWin, 0));
            data.TotalWagered = ReadSafeLong(KeyTotalWagered, 0L);
            data.TotalReturned = ReadSafeLong(KeyTotalReturned, 0L);
            data.BestWinStreak = Math.Max(0, PlayerPrefs.GetInt(KeyBestWinStreak, 0));
            return true;
        }

        /// <summary>
        /// Persists <paramref name="data"/> using invariant-culture formatting for floating-point
        /// and 64-bit integer values, then flushes with <see cref="PlayerPrefs.Save"/>.
        /// </summary>
        /// <param name="data">Snapshot to persist.</param>
        public void Save(SaveData data)
        {
            double safeJackpot = !double.IsNaN(data.JackpotPool) && !double.IsInfinity(data.JackpotPool)
                ? Math.Max(0d, data.JackpotPool)
                : 0d;

            PlayerPrefs.SetInt(KeyHasSave, 1);
            PlayerPrefs.SetInt(KeyBalance, Math.Max(0, data.Balance));
            PlayerPrefs.SetInt(KeyBetIndex, Math.Max(0, data.BetIndex));
            PlayerPrefs.SetString(KeyJackpotPool, safeJackpot.ToString("R", CultureInfo.InvariantCulture));
            PlayerPrefs.SetInt(KeyIsMuted, data.IsMuted ? 1 : 0);
            PlayerPrefs.SetInt(KeyTotalSpins, Math.Max(0, data.TotalSpins));
            PlayerPrefs.SetInt(KeyTotalWins, Math.Max(0, data.TotalWins));
            PlayerPrefs.SetInt(KeyTotalPartialPays, Math.Max(0, data.TotalPartialPays));
            PlayerPrefs.SetInt(KeyBiggestWin, Math.Max(0, data.BiggestWin));
            PlayerPrefs.SetString(KeyTotalWagered, Math.Max(0L, data.TotalWagered).ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.SetString(KeyTotalReturned, Math.Max(0L, data.TotalReturned).ToString(CultureInfo.InvariantCulture));
            PlayerPrefs.SetInt(KeyBestWinStreak, Math.Max(0, data.BestWinStreak));
            PlayerPrefs.Save();
        }

        /// <summary>
        /// Deletes all versioned slot machine keys from <see cref="PlayerPrefs"/> and flushes storage.
        /// </summary>
        public void ClearSave()
        {
            PlayerPrefs.DeleteKey(KeyHasSave);
            PlayerPrefs.DeleteKey(KeyBalance);
            PlayerPrefs.DeleteKey(KeyBetIndex);
            PlayerPrefs.DeleteKey(KeyJackpotPool);
            PlayerPrefs.DeleteKey(KeyIsMuted);
            PlayerPrefs.DeleteKey(KeyTotalSpins);
            PlayerPrefs.DeleteKey(KeyTotalWins);
            PlayerPrefs.DeleteKey(KeyTotalPartialPays);
            PlayerPrefs.DeleteKey(KeyBiggestWin);
            PlayerPrefs.DeleteKey(KeyTotalWagered);
            PlayerPrefs.DeleteKey(KeyTotalReturned);
            PlayerPrefs.DeleteKey(KeyBestWinStreak);
            PlayerPrefs.Save();
        }

        private static double ReadSafeDouble(string key, double fallback)
        {
            string raw = PlayerPrefs.GetString(key, string.Empty);
            if (!string.IsNullOrEmpty(raw) &&
                double.TryParse(raw, NumberStyles.Float, CultureInfo.InvariantCulture, out double parsed) &&
                !double.IsNaN(parsed) &&
                !double.IsInfinity(parsed) &&
                parsed >= 0d)
            {
                return parsed;
            }

            return fallback;
        }

        private static long ReadSafeLong(string key, long fallback)
        {
            string raw = PlayerPrefs.GetString(key, string.Empty);
            if (!string.IsNullOrEmpty(raw) &&
                long.TryParse(raw, NumberStyles.Integer, CultureInfo.InvariantCulture, out long parsed) &&
                parsed >= 0L)
            {
                return parsed;
            }

            return fallback;
        }
    }
}
