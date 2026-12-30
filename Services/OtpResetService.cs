using System.Security.Cryptography;
using System.Text;
using Dapper;
using LaudaryMis.Helpers;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.Caching.Memory;

namespace LaudaryMis.Services
{
    // Forgot password by mobile OTP: Hospital (2), Service Provider (3), Supervisor (5).
    // OTPs are kept hashed in server memory (single server only).
    public class OtpResetService
    {
        private readonly IConfiguration _config;
        private readonly IMemoryCache _cache;
        private readonly SmsSender _sms;
        private readonly ILogger<OtpResetService> _log;
        private static readonly object Gate = new();

        public OtpResetService(IConfiguration config, IMemoryCache cache, SmsSender sms,
            ILogger<OtpResetService> log)
        {
            _config = config;
            _cache = cache;
            _sms = sms;
            _log = log;
        }

        private class Entry
        {
            public byte[] Key = Array.Empty<byte>();
            public byte[] Hash = Array.Empty<byte>();
            public int UserId;
            public string OldHash = "";
            public int Wrong;
        }

        private class Row
        {
            public int UserId { get; set; }
            public string PasswordHash { get; set; } = "";
        }

        private class Counter { public int Sent; public DateTime Last; }

        private SqlConnection Open() => new(_config.GetConnectionString("DefaultConnection"));

        // 60 seconds between OTPs and 5 per day for one mobile number
        public bool CanSend(string mobile)
        {
            lock (Gate)
            {
                var c = _cache.GetOrCreate("otp-count:" + mobile, e =>
                {
                    e.AbsoluteExpirationRelativeToNow = TimeSpan.FromHours(24);
                    return new Counter();
                })!;
                if (c.Sent >= 5 || DateTime.UtcNow - c.Last < TimeSpan.FromSeconds(60)) return false;
                c.Sent++;
                c.Last = DateTime.UtcNow;
                return true;
            }
        }

        public async Task SendAsync(int roleId, string mobile)
        {
            try
            {
                var sql = roleId switch
                {
                    2 => @"SELECT u.UserId, u.PasswordHash FROM Tbl_Users u
                           JOIN Tbl_Hospitals h ON h.HospitalId = u.HospitalId
                           WHERE u.RoleId = 2 AND u.IsActive = 1 AND h.Phone = @mobile",
                    3 => @"SELECT u.UserId, u.PasswordHash FROM Tbl_Users u
                           JOIN tbl_Providers p ON p.ProviderId = u.ProviderId
                           WHERE u.RoleId = 3 AND u.IsActive = 1 AND p.Phone = @mobile",
                    5 => @"SELECT UserId, PasswordHash FROM Tbl_Users
                           WHERE RoleId = 5 AND IsActive = 1 AND Mobile = @mobile",
                    _ => null
                };
                if (sql == null) return;

                using var con = Open();
                var users = (await con.QueryAsync<Row>(sql, new { mobile })).ToList();
                if (users.Count != 1) return;   // unknown, or shared by several accounts

                var otp = RandomNumberGenerator.GetInt32(100000, 1000000).ToString();
                if (!await _sms.SendOtpAsync(mobile, otp)) return;

                var key = RandomNumberGenerator.GetBytes(32);
                _cache.Set($"otp:{roleId}:{mobile}", new Entry
                {
                    Key = key,
                    Hash = HMACSHA256.HashData(key, Encoding.UTF8.GetBytes(otp)),
                    UserId = users[0].UserId,
                    OldHash = users[0].PasswordHash
                }, TimeSpan.FromMinutes(5));
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "OTP could not be sent");
            }
        }

        public async Task<bool> ResetAsync(int roleId, string mobile, string otp, string newPassword)
        {
            var cacheKey = $"otp:{roleId}:{mobile}";
            Entry? entry;
            lock (Gate)
            {
                if (!_cache.TryGetValue(cacheKey, out entry) || entry == null) return false;

                var given = HMACSHA256.HashData(entry.Key, Encoding.UTF8.GetBytes(otp));
                if (!CryptographicOperations.FixedTimeEquals(given, entry.Hash))
                {
                    if (++entry.Wrong >= 5) _cache.Remove(cacheKey);
                    return false;
                }
                _cache.Remove(cacheKey);   // single use
            }

            using var con = Open();
            return await con.ExecuteAsync(
                @"UPDATE Tbl_Users SET PasswordHash = @hash, MustChangePassword = 0
                  WHERE UserId = @UserId AND PasswordHash = @OldHash AND IsActive = 1",
                new { hash = PasswordHasher.Hash(newPassword), entry.UserId, entry.OldHash }) == 1;
        }
    }
}
