using System.Net;
using System.Net.Mail;
using System.Security.Cryptography;
using Dapper;
using LaudaryMis.Helpers;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Data.SqlClient;

namespace LaudaryMis.Services
{
    // Emailed reset link for Admin (1), Hospital (2) and Service Provider (3).
    // No new table: the token is encrypted, expires in 30 minutes and carries a
    // fingerprint of the old password hash, so it stops working once used.
    public class PasswordResetService
    {
        private readonly IConfiguration _config;
        private readonly ITimeLimitedDataProtector _protector;
        private readonly ILogger<PasswordResetService> _log;

        public PasswordResetService(IConfiguration config, IDataProtectionProvider dp,
            ILogger<PasswordResetService> log)
        {
            _config = config;
            _log = log;
            _protector = dp.CreateProtector("password-reset").ToTimeLimitedDataProtector();
        }

        private SqlConnection Open() => new(_config.GetConnectionString("DefaultConnection"));

        private static string Stamp(string hash) =>
            Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(hash)));

        private class Row
        {
            public int UserId { get; set; }
            public string PasswordHash { get; set; } = "";
        }

        public async Task SendLinkAsync(string email)
        {
            try
            {
                using var con = Open();
                var user = await con.QueryFirstOrDefaultAsync<Row>(
                    @"SELECT UserId, PasswordHash FROM Tbl_Users
                      WHERE Email = @email AND IsActive = 1 AND RoleId IN (1, 2, 3)",
                    new { email });
                if (user == null) return;

                var token = _protector.Protect($"{user.UserId}|{Stamp(user.PasswordHash)}",
                    TimeSpan.FromMinutes(30));

                // Base address comes from config, never from the request's Host header
                var link = $"{_config["App:BaseUrl"]!.TrimEnd('/')}/Password/Reset?token={Uri.EscapeDataString(token)}";

                var s = _config.GetSection("Smtp");
                using var client = new SmtpClient(s["Host"], int.Parse(s["Port"] ?? "587"))
                {
                    EnableSsl = true,
                    Credentials = new NetworkCredential(s["User"], s["Password"])
                };
                using var mail = new MailMessage(s["From"]!, email,
                    "Laundry MIS password reset",
                    $"Open this link within 30 minutes to set a new password:\n\n{link}\n\nIf you did not ask for this, ignore this email.");
                await client.SendMailAsync(mail);
            }
            catch (Exception ex)
            {
                _log.LogError(ex, "Password reset email could not be sent");
            }
        }

        public async Task<bool> ResetAsync(string token, string newPassword)
        {
            string[] parts;
            try { parts = _protector.Unprotect(token).Split('|'); }
            catch (CryptographicException) { return false; }

            using var con = Open();
            var userId = int.Parse(parts[0]);
            var oldHash = await con.ExecuteScalarAsync<string?>(
                "SELECT PasswordHash FROM Tbl_Users WHERE UserId = @userId AND IsActive = 1",
                new { userId });
            if (oldHash == null || Stamp(oldHash) != parts[1]) return false;

            return await con.ExecuteAsync(
                @"UPDATE Tbl_Users SET PasswordHash = @hash, MustChangePassword = 0
                  WHERE UserId = @userId AND PasswordHash = @oldHash",
                new { hash = PasswordHasher.Hash(newPassword), userId, oldHash }) == 1;
        }
    }
}
