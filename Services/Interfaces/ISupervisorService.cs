using LaudaryMis.ViewModels;

namespace LaudaryMis.Services.Interfaces
{
    public interface ISupervisorService
    {
        Task<List<SupervisorLoginRow>> GetRowsAsync(int providerId);

        // Null when the vendor has no active agreement with the hospital
        Task<SupervisorLoginRow?> GetRowAsync(int providerId, int hospitalId);

        // Creates the hospital's Supervisor login or updates it. Returns the errors per field
        // ("" = whole form); empty when saved.
        Task<Dictionary<string, string>> SaveAsync(int providerId, SupervisorLoginVM model);

        // Disables an enabled login or enables a disabled one. Null when there is no login.
        Task<bool?> ToggleAsync(int providerId, int hospitalId);

        Task<LoginResult> LoginAsync(string mobile, string password);

        Task<bool> CanSignInAsync(int userId, int providerId, int hospitalId);
    }
}
