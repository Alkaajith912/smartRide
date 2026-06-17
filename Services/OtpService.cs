using System;
using System.Collections.Concurrent;
using System.Security.Cryptography;
using System.Text;

namespace SmartRide.Services
{
    /// <summary>
    /// Manages ride OTPs entirely in memory — no database column needed.
    /// Key: Trip_ID  |  Value: (SHA-256 hash, expiry)
    /// The plain-text OTP is returned once and never persisted anywhere.
    /// </summary>
    public static class OtpService
    {
        private const int OtpValidMinutes = 10;

        // Thread-safe in-memory store: tripId → (hash, expiry)
        private static readonly ConcurrentDictionary<int, (string Hash, DateTime Expiry)>
            _store = new();

        /// <summary>
        /// Generates a 4-digit OTP, stores its hash in memory, and returns
        /// the plain-text code to send to the passenger via SignalR.
        /// </summary>
        public static string Generate(int tripId)
        {
            string plain = new Random().Next(1000, 9999).ToString();
            _store[tripId] = (Hash(plain), DateTime.UtcNow.AddMinutes(OtpValidMinutes));
            return plain;
        }

        /// <summary>
        /// Returns true if <paramref name="plainOtp"/> matches the stored hash
        /// and has not expired.
        /// </summary>
        public static bool Verify(int tripId, string plainOtp)
        {
            if (!_store.TryGetValue(tripId, out var entry)) return false;
            if (DateTime.UtcNow > entry.Expiry) { _store.TryRemove(tripId, out _); return false; }
            return entry.Hash == Hash(plainOtp);
        }

        /// <summary>Removes the OTP after it has been used.</summary>
        public static void Invalidate(int tripId) => _store.TryRemove(tripId, out _);

        // ── helpers ──────────────────────────────────────────────────────────

        private static string Hash(string input)
            => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(input)));
    }
}
