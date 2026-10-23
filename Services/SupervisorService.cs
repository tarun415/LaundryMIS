using LaudaryMis.Helpers;
using LaudaryMis.Repositories.Interfaces;
using LaudaryMis.Services.Interfaces;
using LaudaryMis.ViewModels;

namespace LaudaryMis.Services
{
    // One Supervisor login per hospital the Service Provider has an active agreement with. The
    // Service Provider creates it with the Supervisor's name, mobile and a password it sets; the
    // Supervisor signs in with "Supervisor" + mobile + password and works on that hospital only.
    // Disable blocks the login (and signs it out on its next request) without deleting it.
    public class SupervisorService : ISupervisorService
    {
        private const string LoginFailed = "Incorrect mobile number or password.";

        // A bcrypt hash that no password matches: an unknown mobile takes as long to refuse as a wrong password
        private static readonly string UnknownAccountHash = PasswordHasher.Hash("no-supervisor-has-this-password");

        private readonly ISupervisorRepository _repo;

        public SupervisorService(ISupervisorRepository repo) => _repo = repo;

        public Task<List<SupervisorLoginRow>> GetRowsAsync(int providerId) => _repo.GetRowsAsync(providerId);

        public Task<SupervisorLoginRow?> GetRowAsync(int providerId, int hospitalId) => _repo.GetRowAsync(providerId, hospitalId);

        public async Task<Dictionary<string, string>> SaveAsync(int providerId, SupervisorLoginVM model)
        {
            var errors = new Dictionary<string, string>();

            var row = await _repo.GetRowAsync(providerId, model.HospitalId);
            if (row == null)
            {
                errors[""] = "Your firm has no active agreement with this hospital.";
                return errors;
            }

            var mobile = ContactRules.MobileDigits(model.Mobile) ?? "";
            var mobileProblem = ContactRules.MobileProblem(mobile);
            if (mobileProblem != null)
                errors[nameof(model.Mobile)] = mobileProblem;
            else if (await _repo.MobileTakenAsync(mobile, row.UserId))
                errors[nameof(model.Mobile)] = "This mobile number is already used by another login, hospital or firm. Use another number.";

            if (!row.HasLogin && string.IsNullOrEmpty(model.Password))
                errors[nameof(model.Password)] = "Enter the password.";

            if (errors.Count > 0)
                return errors;

            var fullName = model.FullName.Trim();
            var hash = string.IsNullOrEmpty(model.Password) ? null : PasswordHasher.Hash(model.Password);

            if (row.UserId is int userId)
                await _repo.UpdateAsync(userId, fullName, mobile, hash);
            else
                await _repo.CreateAsync(providerId, model.HospitalId, fullName, mobile, hash!);

            model.Mobile = mobile;
            return errors;
        }

        public async Task<bool?> ToggleAsync(int providerId, int hospitalId)
        {
            var row = await _repo.GetRowAsync(providerId, hospitalId);
            if (row?.UserId is not int userId)
                return null;

            await _repo.SetActiveAsync(userId, !row.IsActive);
            return !row.IsActive;
        }

        public async Task<LoginResult> LoginAsync(string mobile, string password)
        {
            var user = await _repo.FindByMobileAsync(mobile);
            if (user == null)
            {
                PasswordHasher.Verify(password, UnknownAccountHash);
                return new LoginResult { Message = LoginFailed };
            }

            if (!PasswordHasher.Verify(password, user.PasswordHash))
                return new LoginResult { Message = LoginFailed };

            if (!user.IsActive)
                return new LoginResult { Message = "Your Supervisor login has been disabled. Please contact your Service Provider." };

            if (user.SupervisorProviderId is not int providerId || user.SupervisorHospitalId is not int hospitalId
                || !await _repo.CanSignInAsync(user.UserId, providerId, hospitalId))
                return new LoginResult { Message = "Your Supervisor login cannot be used now: the agreement for your hospital is not active. Please contact your Service Provider." };

            return new LoginResult { Success = true, User = user };
        }

        public Task<bool> CanSignInAsync(int userId, int providerId, int hospitalId) =>
            _repo.CanSignInAsync(userId, providerId, hospitalId);
    }
}
