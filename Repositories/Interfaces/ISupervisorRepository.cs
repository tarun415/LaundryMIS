using LaudaryMis.Models;
using LaudaryMis.ViewModels;

namespace LaudaryMis.Repositories.Interfaces
{
    public interface ISupervisorRepository
    {
        // Every hospital the vendor has an active agreement with, and its Supervisor login (if any)
        Task<List<SupervisorLoginRow>> GetRowsAsync(int providerId);

        Task<SupervisorLoginRow?> GetRowAsync(int providerId, int hospitalId);

        // True when another login (or a hospital / firm) already uses this mobile number
        Task<bool> MobileTakenAsync(string mobile, int? exceptUserId);

        Task CreateAsync(int providerId, int hospitalId, string fullName, string mobile, string passwordHash);

        // passwordHash null = keep the current password
        Task UpdateAsync(int userId, string fullName, string mobile, string? passwordHash);

        Task SetActiveAsync(int userId, bool isActive);

        // Sign-in: the Supervisor login with this mobile number (active or not)
        Task<User?> FindByMobileAsync(string mobile);

        // Whether the login may still be used: enabled, and its vendor, hospital and agreement active
        Task<bool> CanSignInAsync(int userId, int providerId, int hospitalId);
    }
}
