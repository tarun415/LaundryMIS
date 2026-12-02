using LaudaryMis.Helpers;
using LaudaryMis.Infrastructure;
using LaudaryMis.Models;
using LaudaryMis.Services.Interfaces;
using LaudaryMis.ViewModels;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using System.Security.Claims;

namespace LaudaryMis.Controllers
{
    [SupervisorAllowed]
    public class AccountController : Controller
    {
        private readonly IUserService _service;
        private readonly LoginAttemptTracker _attempts;
        private readonly IActivationCodeService _activation;
        private readonly IContactService _contact;
        private readonly ICmsService _cms;
        private readonly ISupervisorService _supervisors;

        public AccountController(IUserService service, LoginAttemptTracker attempts,
            IActivationCodeService activation, IContactService contact, ICmsService cms,
            ISupervisorService supervisors)
        {
            _cms = cms;
            _supervisors = supervisors;
            _service = service;
            _attempts = attempts;
            _activation = activation;
            _contact = contact;
        }

        [HttpGet]
        public IActionResult Login(int roleId = 0)
        {
            // The home page links straight to the Hospital / Provider / CMS / Supervisor tab (?roleId=2..5)
            return View(roleId is 2 or 3 or 4 or 5 ? new LoginVM { RoleId = roleId } : null);
        }

        [HttpPost]
        public async Task<IActionResult> Login(LoginVM model)
        {
            if (!ModelState.IsValid)
                return View(model);

            // Hospital and vendor sign in with the mobile number or the email they registered with
            string? loginId = null;
            if (model.RoleId is 2 or 3)
            {
                loginId = ContactRules.NormalizeLoginId(model.LoginId, out _);
                if (loginId == null)
                {
                    ModelState.AddModelError("", "Enter the mobile number or the email you registered with.");
                    return View(model);
                }
            }

            // A Supervisor signs in with its mobile number only (no email)
            if (model.RoleId == 5)
            {
                loginId = ContactRules.NormalizeLoginId(model.LoginId, out var isEmail);
                if (loginId == null || isEmail)
                {
                    ModelState.AddModelError("", "Enter the 10-digit molbile number your Service Provider registered for you.");
                    return View(model);
                }
            }

            // CMS signs in by picking the district, then the hospital, and typing the password
            if (model.RoleId == 4 && (model.HospitalId is null or <= 0))
            {
                ModelState.AddModelError("", "Select the district and the hospital.");
                return View(model);
            }

            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var account = model.RoleId switch
            {
                1 => "admin:" + (model.Username ?? "").Trim().ToLowerInvariant(),
                2 => "hospital:" + loginId,
                3 => "provider:" + loginId,
                4 => "cms:" + model.HospitalId,
                5 => "supervisor:" + loginId,
                _ => "other"
            };

            if (_attempts.IsLocked(account, ip, out var remaining))
            {
                ModelState.AddModelError("",
                    $"Too many wrong attempts. Please try again in {Math.Ceiling(remaining.TotalMinutes)} minutes.");
                return View(model);
            }

            User? user = null;
            LoginResult? result = model.RoleId switch
            {
                1 => await _service.Login(model.Username ?? "", model.Password, model.RoleId),
                2 => await _service.LoginHospital(loginId!, model.Password),
                3 => await _service.LoginProvider(loginId!, model.Password),
                4 => await _service.LoginCms(model.HospitalId!.Value, model.Password),
                5 => await _supervisors.LoginAsync(loginId!, model.Password),
                _ => null
            };

            if (result == null)
            {
                ModelState.AddModelError("", "Please select a valid role.");
                return View(model);
            }

            if (!result.Success)
            {
                _attempts.RecordFailure(account, ip);
                ModelState.AddModelError("", result.Message);
                return View(model);
            }
            _attempts.Reset(account);
            user = result.User;

            var roleName = await SignInUser(user!, model.RoleId);

            // A password the admin generated must be changed before anything else
            if (user!.MustChangePassword)
                return RedirectToAction(nameof(ChangePassword));

            return RedirectToAction("Dashboard", DashboardController(roleName));
        }

        // ──────────────────────────────────────────────────────
        // Register with an activation code — for hospitals / vendors that are
        // already on the tender list. Picks the listed record and attaches a login.
        // ──────────────────────────────────────────────────────

        [HttpGet]
        public IActionResult Claim(int roleId = 2)
        {
            //return View(new ClaimVM { RoleId = roleId == 3 ? 3 : 2 });
            return View(new ClaimVM { RoleId = roleId is 3 or 4 ? roleId : 2 });
        }

        // Dropdown data for the Claim page: only entries that have no login yet.
        [HttpGet]
        public async Task<IActionResult> UnclaimedHospitals(int districtId) =>
            Json(await _activation.GetUnclaimedHospitalsAsync(districtId));

        [HttpGet]
        public async Task<IActionResult> UnclaimedProviders() =>
            Json(await _activation.GetUnclaimedProvidersAsync());

        [HttpPost]
        public async Task<IActionResult> Claim(ClaimVM model)
        {
            // Doosre role ke chhupe hue fields ko na save karo
            // Hospital ke liye activation code nahi lagta
            if (model.RoleId == 4)
                return await RegisterCms(model);
            if (model.RoleId == 3) { model.HospitalId = null; model.DistrictId = null; }
            else { model.ProviderId = null; model.Code = null; }

            if (!ModelState.IsValid)
                return View(model);

            int? entityId = model.RoleId == 2 ? model.HospitalId : model.ProviderId;
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";

            // Wrong codes are counted per hospital / vendor and per IP (same limits as login)
            var account = $"claim:{model.RoleId}:{entityId}";
            if (_attempts.IsLocked(account, "claim-" + ip, out var remaining))
            {
                ModelState.AddModelError("",
                    $"Too many wrong attempts. Please try again in {Math.Ceiling(remaining.TotalMinutes)} minutes.");
                return View(model);
            }

            // Mobile and email must look real, and the mobile must not belong to another hospital / firm
            var contact = await _contact.CheckAsync(model.Phone, model.Email,
                ownHospitalId: model.RoleId == 2 ? entityId : null,
                ownProviderId: model.RoleId == 3 ? entityId : null);
            if (!contact.Ok)
            {
                if (contact.PhoneError != null) ModelState.AddModelError(nameof(model.Phone), contact.PhoneError);
                if (contact.EmailError != null) ModelState.AddModelError(nameof(model.Email), contact.EmailError);
                return View(model);
            }

            var result = await _activation.ClaimAsync(model);

            if (!result.Success || result.User == null)
            {
                if (result.BadCode)
                    _attempts.RecordFailure(account, "claim-" + ip);

                ModelState.AddModelError("", result.Message);
                model.Code = string.Empty;
                return View(model);
            }

            _attempts.Reset(account);

            var roleName = await SignInUser(result.User, model.RoleId);

            TempData["Success"] = "Registration complete. Welcome to Laundry MIS!";
            return RedirectToAction("Dashboard", DashboardController(roleName));
        }

        // ──────────────────────────────────────────────────────
        // Self-registration (Hospital / Vendor) — turant login,
        // Admin approval nahi chahiye
        // ──────────────────────────────────────────────────────

        [HttpGet]
        public IActionResult Register(int roleId = 2)
        {
            return View(new RegisterVM { RoleId = roleId == 3 ? 3 : 2 });
        }

        [HttpPost]
        public async Task<IActionResult> Register(RegisterVM model)
        {
            // Doosre role ke chhupe hue fields ko na save karo, na validate
            string[] otherRoleFields = model.RoleId == 3
                ? new[] { nameof(model.HospitalName), nameof(model.DistrictId), nameof(model.ContactPerson), nameof(model.Address) }
                : new[] { nameof(model.ProviderName), nameof(model.FirmName) };

            foreach (var field in otherRoleFields)
                ModelState.Remove(field);

            if (model.RoleId == 3)
            {
                model.HospitalName = model.ContactPerson = model.Address = null;
                model.DistrictId = null;
            }
            else
            {
                model.ProviderName = model.FirmName = null;
            }

            if (model.RoleId == 2)
            {
                if (string.IsNullOrWhiteSpace(model.HospitalName))
                    ModelState.AddModelError(nameof(model.HospitalName), "Enter the hospital name.");
                if (model.DistrictId is null or <= 0)
                    ModelState.AddModelError(nameof(model.DistrictId), "Select a district.");
                if (string.IsNullOrWhiteSpace(model.ContactPerson))
                    ModelState.AddModelError(nameof(model.ContactPerson), "Enter the contact person's name.");
            }
            else if (model.RoleId == 3)
            {
                if (string.IsNullOrWhiteSpace(model.FirmName))
                    ModelState.AddModelError(nameof(model.FirmName), "Enter the firm / company name.");
                if (string.IsNullOrWhiteSpace(model.ProviderName))
                    ModelState.AddModelError(nameof(model.ProviderName), "Enter the contact person's name.");
            }

            if (!ModelState.IsValid)
                return View(model);

            // Ek IP se 15 minute mein 5 se zyada registration nahi
            // (login lockout wala tracker hi, alag key ke saath).
            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var throttleKey = "register:" + ip;
            if (_attempts.IsLocked(throttleKey, "register-" + ip, out var remaining))
            {
                ModelState.AddModelError("",
                    $"Too many registrations. Please try again in {Math.Ceiling(remaining.TotalMinutes)} minutes.");
                return View(model);
            }

            // Mobile and email must look real, and the mobile must not belong to another hospital / firm
            var contact = await _contact.CheckAsync(model.Phone, model.Email);
            if (!contact.Ok)
            {
                if (contact.PhoneError != null) ModelState.AddModelError(nameof(model.Phone), contact.PhoneError);
                if (contact.EmailError != null) ModelState.AddModelError(nameof(model.Email), contact.EmailError);
                return View(model);
            }

            var result = model.RoleId == 2
                ? await _service.RegisterHospital(model)
                : await _service.RegisterProvider(model);

            if (!result.Success || result.User == null)
            {
                ModelState.AddModelError("", result.Message);
                return View(model);
            }

            _attempts.RecordFailure(throttleKey, "register-" + ip);

            var roleName = await SignInUser(result.User, model.RoleId);

            TempData["Success"] = "Registration complete. Welcome to Laundry MIS!";
            return RedirectToAction("Dashboard", DashboardController(roleName));
        }

        // Derive a canonical role from the RoleId that was actually used to
        // authenticate. Relying on the free-text RoleName coming back from the
        // database is fragile (casing / whitespace / stale values) and was
        // causing Hospital and Provider users to occasionally land on the
        // wrong dashboard. RoleId is authoritative here: 1 = Admin,
        // 2 = Hospital, 3 = Provider, 4 = CMS, 5 = Supervisor.
        private async Task<string> SignInUser(User user, int roleId)
        {
            var roleName = roleId switch
            {
                1 => "Admin",
                2 => "Hospital",
                3 => "ServiceProvider",
                4 => "CMS",
                5 => "Supervisor",
                _ => user.RoleName ?? ""
            };

            // A Supervisor works for its Service Provider on one hospital
            var hospitalId = roleId == 5 ? user.SupervisorHospitalId : user.HospitalId;
            var providerId = roleId == 5 ? user.SupervisorProviderId : user.ProviderId;

            var claims = new List<Claim>
            {
                new Claim(ClaimTypes.NameIdentifier, user.UserId.ToString()),
                new Claim(ClaimTypes.Name, user.FullName ?? ""),
                new Claim(ClaimTypes.Role, roleName),
                new Claim("HospitalId", hospitalId?.ToString() ?? ""),
                new Claim("ProviderId", providerId?.ToString() ?? ""),
                new Claim("MustChangePassword", user.MustChangePassword ? "1" : "0")
            };

            // Shown in the Supervisor's top bar
            if (roleId == 5)
                claims.Add(new Claim("HospitalName", user.SupervisorHospitalName ?? ""));

            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);

            await HttpContext.SignInAsync(
                CookieAuthenticationDefaults.AuthenticationScheme,
                new ClaimsPrincipal(identity));

            return roleName;
        }

        // The vendor's (and its Supervisors') dashboard lives in ProviderController
        private static string DashboardController(string roleName) =>
            roleName is "ServiceProvider" or "Supervisor" ? "Provider" : roleName;

        // CMS sign-in dropdowns: only districts / hospitals that have a CMS login
        [HttpGet]
        public async Task<IActionResult> CmsDistricts() =>
            Json(await _cms.GetLoginDistrictsAsync());

        [HttpGet]
        public async Task<IActionResult> CmsHospitals(int districtId) =>
            Json(await _cms.GetLoginHospitalsAsync(districtId));

        // Change password (forced for a CMS whose password the admin generated)
        [Authorize]
        [HttpGet]
        public IActionResult ChangePassword() => View(new ChangePasswordVM());

        [Authorize]
        [HttpPost]
        public async Task<IActionResult> ChangePassword(ChangePasswordVM model)
        {
            if (!ModelState.IsValid)
                return View(model);

            if (!int.TryParse(User.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId))
                return RedirectToAction(nameof(Login));

            var (ok, message) = await _service.ChangePasswordAsync(userId, model.CurrentPassword, model.NewPassword);
            if (!ok)
            {
                ModelState.AddModelError("", message);
                return View(model);
            }

            // Re-issue the sign-in without the "must change" flag
            var claims = User.Claims.Where(c => c.Type != "MustChangePassword").ToList();
            claims.Add(new Claim("MustChangePassword", "0"));
            var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
            await HttpContext.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity));

            TempData["Success"] = "Your password has been changed.";
            var role = User.FindFirst(ClaimTypes.Role)?.Value ?? "";
            return RedirectToAction("Dashboard", DashboardController(role));
        }

        // Lets an already-rendered page detect that the auth cookie now belongs
        // to a different user, which happens when someone signs in as another
        // role in a second tab of the same browser (the cookie is shared).
        [AllowAnonymous]
        [HttpGet]
        public IActionResult WhoAmI()
        {
            if (User?.Identity?.IsAuthenticated != true)
                return Json(new { authenticated = false, id = "", role = "", name = "" });

            return Json(new
            {
                authenticated = true,
                id = User.FindFirst(ClaimTypes.NameIdentifier)?.Value ?? "",
                role = User.FindFirst(ClaimTypes.Role)?.Value ?? "",
                name = User.Identity?.Name ?? ""
            });
        }

        [HttpGet]
        public async Task<IActionResult> Logout()
        {
            await HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);

            return RedirectToAction("Login", "Account");
        }

        [HttpGet]
        public async Task<IActionResult> UnclaimedCmsHospitals(int districtId) =>
    Json(await _cms.GetUnclaimedHospitalsAsync(districtId));

        private async Task<IActionResult> RegisterCms(ClaimVM model)
        {
            // CMS uses only: HospitalId + Password + ConfirmPassword.
            // Blank fields of other roles must not block the form.
            foreach (var key in new[]
            {
        nameof(model.ProviderId),
        nameof(model.Code),
        nameof(model.Phone),
        nameof(model.Email),
        nameof(model.DistrictId)      // only used to filter the dropdown
    })
                ModelState.Remove(key);

            model.ProviderId = null;
            model.Code = null;



            if (model.HospitalId is null or <= 0)
                ModelState.AddModelError(nameof(model.HospitalId), "Select the district and the hospital.");
            

            //if (!ModelState.IsValid)
            //    return View(model);

            var ip = HttpContext.Connection.RemoteIpAddress?.ToString() ?? "unknown";
            var throttleKey = "register-cms:" + ip;
            if (_attempts.IsLocked(throttleKey, "register-" + ip, out var remaining))
            {
                ModelState.AddModelError("", $"Too many registrations. Please try again in {Math.Ceiling(remaining.TotalMinutes)} minutes.");
                return View(model);
            }

            var result = await _cms.RegisterAsync(model.HospitalId!.Value, model.Password);
            if (!result.Success)
            {
                ModelState.AddModelError("", result.Message);
                return View(model);
            }

            _attempts.RecordFailure(throttleKey, "register-" + ip);

            // Same login the CMS would use later, so the User object and claims match
            var login = await _service.LoginCms(model.HospitalId.Value, model.Password);
            if (!login.Success || login.User == null)
            {
                TempData["Success"] = "Registration complete. Please sign in.";
                return RedirectToAction(nameof(Login), new { roleId = 4 });
            }

            var roleName = await SignInUser(login.User, 4);
            TempData["Success"] = "Registration complete. Welcome to Laundry MIS!";
            return RedirectToAction("Dashboard", DashboardController(roleName));
        }
    }
}