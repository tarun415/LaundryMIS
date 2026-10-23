using Dapper;
using LaudaryMis.Models;
using LaudaryMis.Repositories.Interfaces;
using LaudaryMis.ViewModels;
using Microsoft.Data.SqlClient;

namespace LaudaryMis.Repositories
{
    // Supervisor logins (RoleId 5). A Supervisor row keeps HospitalId = 0 and ProviderId = NULL so the
    // hospital / vendor lookups on Tbl_Users never pick it up; its vendor and hospital are in
    // SupervisorProviderId / SupervisorHospitalId (see Sql Scripts/Add_Supervisor_Logins.sql).
    public class SupervisorRepository : ISupervisorRepository
    {
        public const int RoleId = 5;

        private readonly string _connStr;

        public SupervisorRepository(IConfiguration config)
        {
            _connStr = config.GetConnectionString("DefaultConnection")
                       ?? throw new InvalidOperationException(
                              "Connection string 'DefaultConnection' not found.");
        }

        private SqlConnection Conn() => new(_connStr);

        // Hospitals with an active agreement, the same rule as DailyRepository.GetHospitalsByProvider
        private const string AgreedHospitalsSql = @"
            SELECT DISTINCT h.HospitalId, h.HospitalName, d.DistrictName
            FROM ProviderHospitalAgreements a
            JOIN tbl_Hospitals h ON h.HospitalId = a.HospitalId
            LEFT JOIN DistrictMaster d ON d.DistrictID = h.DistrictId
            WHERE a.ProviderId = @providerId AND a.IsActive = 1";

        public async Task<List<SupervisorLoginRow>> GetRowsAsync(int providerId)
        {
            using var con = Conn();
            return (await con.QueryAsync<SupervisorLoginRow>($@"
                SELECT x.HospitalId, x.HospitalName, x.DistrictName,
                       u.UserId, u.FullName AS SupervisorName, u.Mobile, ISNULL(u.IsActive, 0) AS IsActive
                FROM ({AgreedHospitalsSql}) x
                LEFT JOIN Tbl_Users u
                       ON u.RoleId = {RoleId} AND u.SupervisorProviderId = @providerId AND u.SupervisorHospitalId = x.HospitalId
                ORDER BY x.DistrictName, x.HospitalName", new { providerId })).ToList();
        }

        public async Task<SupervisorLoginRow?> GetRowAsync(int providerId, int hospitalId) =>
            (await GetRowsAsync(providerId)).FirstOrDefault(r => r.HospitalId == hospitalId);

        public async Task<bool> MobileTakenAsync(string mobile, int? exceptUserId)
        {
            using var con = Conn();
            return await con.ExecuteScalarAsync<int>(@"
                SELECT (SELECT COUNT(*) FROM Tbl_Users WHERE Mobile = @mobile AND (@exceptUserId IS NULL OR UserId <> @exceptUserId))
                     + (SELECT COUNT(*) FROM tbl_Hospitals WHERE Phone = @mobile)
                     + (SELECT COUNT(*) FROM tbl_Providers WHERE Phone = @mobile)",
                new { mobile, exceptUserId }) > 0;
        }

        public async Task CreateAsync(int providerId, int hospitalId, string fullName, string mobile, string passwordHash)
        {
            using var con = Conn();
            // Email is NOT NULL and unique on Tbl_Users; the Supervisor never uses it to sign in
            await con.ExecuteAsync($@"
                INSERT INTO Tbl_Users
                    (ProviderId, FullName, Email, PasswordHash, RoleId, HospitalId, IsActive, Username,
                     MustChangePassword, Mobile, SupervisorProviderId, SupervisorHospitalId)
                VALUES
                    (NULL, @fullName, @email, @passwordHash, {RoleId}, 0, 1, @username,
                     0, @mobile, @providerId, @hospitalId)",
                new
                {
                    fullName,
                    email = $"sup-p{providerId}-h{hospitalId}@supervisor.laundrymis.local",
                    passwordHash,
                    username = $"sup-p{providerId}-h{hospitalId}",
                    mobile,
                    providerId,
                    hospitalId
                });
        }

        public async Task UpdateAsync(int userId, string fullName, string mobile, string? passwordHash)
        {
            using var con = Conn();
            await con.ExecuteAsync($@"
                UPDATE Tbl_Users
                SET FullName = @fullName, Mobile = @mobile,
                    PasswordHash = ISNULL(@passwordHash, PasswordHash)
                WHERE UserId = @userId AND RoleId = {RoleId}",
                new { userId, fullName, mobile, passwordHash });
        }

        public async Task SetActiveAsync(int userId, bool isActive)
        {
            using var con = Conn();
            await con.ExecuteAsync(
                $"UPDATE Tbl_Users SET IsActive = @isActive WHERE UserId = @userId AND RoleId = {RoleId}",
                new { userId, isActive });
        }

        public async Task<User?> FindByMobileAsync(string mobile)
        {
            using var con = Conn();
            return await con.QueryFirstOrDefaultAsync<User>($@"
                SELECT u.*, r.RoleName, h.HospitalName AS SupervisorHospitalName
                FROM Tbl_Users u
                JOIN Tbl_Roles r ON r.RoleId = u.RoleId
                LEFT JOIN tbl_Hospitals h ON h.HospitalId = u.SupervisorHospitalId
                WHERE u.RoleId = {RoleId} AND u.Mobile = @mobile", new { mobile });
        }

        public async Task<bool> CanSignInAsync(int userId, int providerId, int hospitalId)
        {
            using var con = Conn();
            return await con.ExecuteScalarAsync<int>($@"
                SELECT CASE WHEN EXISTS (
                    SELECT 1
                    FROM Tbl_Users u
                    JOIN tbl_Providers p ON p.ProviderId = u.SupervisorProviderId
                    JOIN tbl_Hospitals h ON h.HospitalId = u.SupervisorHospitalId
                    WHERE u.UserId = @userId AND u.RoleId = {RoleId} AND u.IsActive = 1
                      AND u.SupervisorProviderId = @providerId AND u.SupervisorHospitalId = @hospitalId
                      AND ISNULL(p.IsActive, 1) = 1 AND p.ApprovalStatus = 'Approved'
                      AND ISNULL(h.IsActive, 1) = 1
                      AND EXISTS (SELECT 1 FROM ProviderHospitalAgreements a
                                  WHERE a.ProviderId = @providerId AND a.HospitalId = @hospitalId AND a.IsActive = 1)
                ) THEN 1 ELSE 0 END",
                new { userId, providerId, hospitalId }) == 1;
        }
    }
}
