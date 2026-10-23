using System.ComponentModel.DataAnnotations;
using System.Security.Claims;
using LaudaryMis.Helpers;
using LaudaryMis.Infrastructure;
using LaudaryMis.Models;
using LaudaryMis.Repositories.Interfaces;
using LaudaryMis.Services;
using LaudaryMis.Services.Interfaces;
using LaudaryMis.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Xunit;

namespace LaudaryMis.Tests
{
    public class SupervisorScopeTests
    {
        internal static ClaimsPrincipal Login(string role, int? hospitalId, int? providerId, int userId = 7) =>
            new(new ClaimsIdentity(new[]
            {
                new Claim(ClaimTypes.NameIdentifier, userId.ToString()),
                new Claim(ClaimTypes.Role, role),
                new Claim("HospitalId", hospitalId?.ToString() ?? ""),
                new Claim("ProviderId", providerId?.ToString() ?? "")
            }, "Test"));

        [Fact]
        public void Supervisor_sees_only_its_vendor_at_its_hospital()
        {
            var sup = Login("Supervisor", hospitalId: 10, providerId: 3);

            Assert.True(sup.CanSee(hospitalId: 10, providerId: 3));
            Assert.False(sup.CanSee(hospitalId: 11, providerId: 3));   // another hospital of the same vendor
            Assert.False(sup.CanSee(hospitalId: 10, providerId: 4));   // another vendor at the same hospital
        }

        [Fact]
        public void Supervisor_without_claims_sees_nothing()
        {
            var sup = Login("Supervisor", hospitalId: null, providerId: null);

            Assert.False(sup.CanSee(0, 0));
            Assert.Equal(-1, sup.SupervisorHospitalId());
        }

        [Fact]
        public void Service_provider_is_not_limited_to_a_hospital()
        {
            var vendor = Login("ServiceProvider", hospitalId: 7, providerId: 3);

            Assert.Null(vendor.SupervisorHospitalId());
            Assert.True(vendor.CanSee(hospitalId: 11, providerId: 3));
            Assert.Equal(10, Login("Supervisor", 10, 3).SupervisorHospitalId());
        }
    }

    public class SupervisorRulesTests
    {
        private static List<ValidationResult> Validate(SupervisorLoginVM vm)
        {
            var results = new List<ValidationResult>();
            Validator.TryValidateObject(vm, new ValidationContext(vm), results, validateAllProperties: true);
            return results;
        }

        [Theory]
        [InlineData("abc12345", true)]
        [InlineData("abcdefgh", false)]   // no digit
        [InlineData("12345678", false)]   // no letter
        [InlineData("ab12", false)]       // too short
        public void Password_needs_8_characters_with_a_letter_and_a_digit(string password, bool ok)
        {
            var vm = new SupervisorLoginVM { FullName = "Ram", Mobile = "9450318726", Password = password, ConfirmPassword = password };
            Assert.Equal(ok, Validate(vm).Count == 0);
        }

        [Fact]
        public void Passwords_must_match()
        {
            var vm = new SupervisorLoginVM { FullName = "Ram", Mobile = "9450318726", Password = "abc12345", ConfirmPassword = "abc12346" };
            Assert.NotEmpty(Validate(vm));
        }

        [Theory]
        [InlineData("+91 94503 18726", "9450318726")]
        [InlineData("09450318726", "9450318726")]
        [InlineData("94503-18726", "9450318726")]
        [InlineData("abc", null)]
        public void Mobile_is_read_as_10_digits(string input, string? expected) =>
            Assert.Equal(expected, ContactRules.MobileDigits(input));

        [Theory]
        [InlineData("9999999999")]
        [InlineData("9876543210")]
        [InlineData("12345")]
        public void Placeholder_or_wrong_mobile_is_refused(string mobile) =>
            Assert.NotNull(ContactRules.MobileProblem(mobile));
    }

    public class SupervisorServiceTests
    {
        private class FakeRepo : ISupervisorRepository
        {
            public List<SupervisorLoginRow> Rows = new();
            public User? User;
            public bool CanSignIn = true;
            public bool MobileTaken;
            public string? Created;

            public Task<List<SupervisorLoginRow>> GetRowsAsync(int providerId) => Task.FromResult(Rows);
            public Task<SupervisorLoginRow?> GetRowAsync(int providerId, int hospitalId) =>
                Task.FromResult(Rows.FirstOrDefault(r => r.HospitalId == hospitalId));
            public Task<bool> MobileTakenAsync(string mobile, int? exceptUserId) => Task.FromResult(MobileTaken);
            public Task CreateAsync(int providerId, int hospitalId, string fullName, string mobile, string passwordHash)
            {
                Created = mobile;
                return Task.CompletedTask;
            }
            public Task UpdateAsync(int userId, string fullName, string mobile, string? passwordHash) => Task.CompletedTask;
            public Task SetActiveAsync(int userId, bool isActive) => Task.CompletedTask;
            public Task<User?> FindByMobileAsync(string mobile) => Task.FromResult(User);
            public Task<bool> CanSignInAsync(int userId, int providerId, int hospitalId) => Task.FromResult(CanSignIn);
        }

        private static User Sup(bool active = true) => new()
        {
            UserId = 5,
            RoleId = 5,
            IsActive = active,
            PasswordHash = PasswordHasher.Hash("abc12345"),
            SupervisorProviderId = 3,
            SupervisorHospitalId = 10
        };

        [Fact]
        public async Task Login_works_with_the_right_password()
        {
            var result = await new SupervisorService(new FakeRepo { User = Sup() }).LoginAsync("9450318726", "abc12345");
            Assert.True(result.Success);
        }

        [Fact]
        public async Task Login_refuses_a_wrong_password_and_an_unknown_mobile()
        {
            Assert.False((await new SupervisorService(new FakeRepo { User = Sup() }).LoginAsync("9450318726", "wrong123")).Success);
            Assert.False((await new SupervisorService(new FakeRepo()).LoginAsync("9450318726", "abc12345")).Success);
        }

        [Fact]
        public async Task Disabled_login_cannot_sign_in()
        {
            var result = await new SupervisorService(new FakeRepo { User = Sup(active: false) }).LoginAsync("9450318726", "abc12345");
            Assert.False(result.Success);
            Assert.Contains("disabled", result.Message);
        }

        [Fact]
        public async Task Login_without_an_active_agreement_cannot_sign_in()
        {
            var result = await new SupervisorService(new FakeRepo { User = Sup(), CanSignIn = false }).LoginAsync("9450318726", "abc12345");
            Assert.False(result.Success);
            Assert.Contains("agreement", result.Message);
        }

        [Fact]
        public async Task Save_refuses_a_hospital_without_an_active_agreement()
        {
            var errors = await new SupervisorService(new FakeRepo()).SaveAsync(3,
                new SupervisorLoginVM { HospitalId = 99, FullName = "Ram", Mobile = "9450318726", Password = "abc12345" });
            Assert.True(errors.ContainsKey(""));
        }

        [Fact]
        public async Task Save_refuses_a_placeholder_or_used_mobile_and_a_missing_password()
        {
            var repo = new FakeRepo { Rows = { new SupervisorLoginRow { HospitalId = 10, HospitalName = "H" } } };
            var service = new SupervisorService(repo);

            var placeholder = await service.SaveAsync(3, new SupervisorLoginVM { HospitalId = 10, FullName = "Ram", Mobile = "9999999999", Password = "abc12345" });
            Assert.True(placeholder.ContainsKey(nameof(SupervisorLoginVM.Mobile)));

            repo.MobileTaken = true;
            var taken = await service.SaveAsync(3, new SupervisorLoginVM { HospitalId = 10, FullName = "Ram", Mobile = "9450318726", Password = "abc12345" });
            Assert.True(taken.ContainsKey(nameof(SupervisorLoginVM.Mobile)));

            repo.MobileTaken = false;
            var noPassword = await service.SaveAsync(3, new SupervisorLoginVM { HospitalId = 10, FullName = "Ram", Mobile = "9450318726" });
            Assert.True(noPassword.ContainsKey(nameof(SupervisorLoginVM.Password)));

            var ok = await service.SaveAsync(3, new SupervisorLoginVM { HospitalId = 10, FullName = "Ram", Mobile = "+91 94503 18726", Password = "abc12345" });
            Assert.Empty(ok);
            Assert.Equal("9450318726", repo.Created);
        }
    }

    public class SupervisorAccessFilterTests
    {
        private class FakeSupervisors : ISupervisorService
        {
            public bool Valid = true;
            public Task<bool> CanSignInAsync(int userId, int providerId, int hospitalId) => Task.FromResult(Valid);
            public Task<List<SupervisorLoginRow>> GetRowsAsync(int providerId) => throw new NotImplementedException();
            public Task<SupervisorLoginRow?> GetRowAsync(int providerId, int hospitalId) => throw new NotImplementedException();
            public Task<Dictionary<string, string>> SaveAsync(int providerId, SupervisorLoginVM model) => throw new NotImplementedException();
            public Task<bool?> ToggleAsync(int providerId, int hospitalId) => throw new NotImplementedException();
            public Task<LoginResult> LoginAsync(string mobile, string password) => throw new NotImplementedException();
        }

        private class FakeAuth : IAuthenticationService
        {
            public bool SignedOut;
            public Task<AuthenticateResult> AuthenticateAsync(HttpContext context, string? scheme) => Task.FromResult(AuthenticateResult.NoResult());
            public Task ChallengeAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
            public Task ForbidAsync(HttpContext context, string? scheme, AuthenticationProperties? properties) => Task.CompletedTask;
            public Task SignInAsync(HttpContext context, string? scheme, ClaimsPrincipal principal, AuthenticationProperties? properties) => Task.CompletedTask;
            public Task SignOutAsync(HttpContext context, string? scheme, AuthenticationProperties? properties)
            {
                SignedOut = true;
                return Task.CompletedTask;
            }
        }

        private class FakeTempDataFactory : ITempDataDictionaryFactory
        {
            public ITempDataDictionary GetTempData(HttpContext context) =>
                new TempDataDictionary(context, new NullProvider());

            private class NullProvider : ITempDataProvider
            {
                public IDictionary<string, object> LoadTempData(HttpContext context) => new Dictionary<string, object>();
                public void SaveTempData(HttpContext context, IDictionary<string, object> values) { }
            }
        }

        private static (AuthorizationFilterContext Context, FakeAuth Auth) Context(ClaimsPrincipal user, bool allowed, string action = "Index")
        {
            var auth = new FakeAuth();
            var services = new ServiceCollection()
                .AddSingleton<IAuthenticationService>(auth)
                .AddSingleton<ITempDataDictionaryFactory, FakeTempDataFactory>()
                .BuildServiceProvider();
            var http = new DefaultHttpContext { User = user, RequestServices = services };
            http.Request.Method = "GET";
            var descriptor = new ActionDescriptor
            {
                EndpointMetadata = allowed ? new List<object> { new SupervisorAllowedAttribute() } : new List<object>()
            };
            var routeData = new RouteData();
            routeData.Values["action"] = action;
            var context = new AuthorizationFilterContext(new ActionContext(http, routeData, descriptor), new List<IFilterMetadata>());
            return (context, auth);
        }

        private static ClaimsPrincipal Supervisor => SupervisorScopeTests.Login("Supervisor", 10, 3);

        [Fact]
        public async Task Supervisor_may_open_a_marked_page()
        {
            var (context, _) = Context(Supervisor, allowed: true);
            await new SupervisorAccessFilter(new FakeSupervisors()).OnAuthorizationAsync(context);
            Assert.Null(context.Result);
        }

        [Fact]
        public async Task Supervisor_is_sent_away_from_an_unmarked_page()
        {
            var (context, _) = Context(Supervisor, allowed: false);
            await new SupervisorAccessFilter(new FakeSupervisors()).OnAuthorizationAsync(context);
            var redirect = Assert.IsType<RedirectToActionResult>(context.Result);
            Assert.Equal("Provider", redirect.ControllerName);
        }

        [Fact]
        public async Task Disabled_supervisor_is_signed_out_on_the_next_request()
        {
            var (context, auth) = Context(Supervisor, allowed: true);
            await new SupervisorAccessFilter(new FakeSupervisors { Valid = false }).OnAuthorizationAsync(context);
            Assert.True(auth.SignedOut);
            var redirect = Assert.IsType<RedirectToActionResult>(context.Result);
            Assert.Equal("Login", redirect.ActionName);
        }

        [Fact]
        public async Task Other_logins_are_not_touched()
        {
            var (context, auth) = Context(SupervisorScopeTests.Login("ServiceProvider", 0, 3), allowed: false);
            await new SupervisorAccessFilter(new FakeSupervisors { Valid = false }).OnAuthorizationAsync(context);
            Assert.Null(context.Result);
            Assert.False(auth.SignedOut);
        }
    }
}
