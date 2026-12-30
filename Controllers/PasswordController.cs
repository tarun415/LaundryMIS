using LaudaryMis.Helpers;
using LaudaryMis.Infrastructure;
using LaudaryMis.Services;
using Microsoft.AspNetCore.Mvc;

namespace LaudaryMis.Controllers
{
    [SupervisorAllowed]
    public class PasswordController : Controller
    {
        private readonly PasswordResetService _reset;
        private readonly LoginAttemptTracker _attempts;

        public PasswordController(PasswordResetService reset, LoginAttemptTracker attempts)
        {
            _reset = reset;
            _attempts = attempts;
        }

        [HttpGet]
        public IActionResult Forgot() => View();

        [HttpPost]
        public IActionResult Forgot(string? email)
        {
            email = (email ?? "").Trim().ToLowerInvariant();
            var ip = "forgot-" + HttpContext.Connection.RemoteIpAddress;
            var key = "forgot:" + email;

            if (email.Length > 0 && !_attempts.IsLocked(key, ip, out _))
            {
                _attempts.RecordFailure(key, ip);
                // Not awaited, so response time does not reveal whether the account exists
                _ = _reset.SendLinkAsync(email);
            }

            ViewBag.Message = "If an account uses this email, a reset link has been sent to it.";
            return View();
        }

        [HttpGet]
        public IActionResult Reset(string token) => View(model: token);

        [HttpPost]
        public async Task<IActionResult> Reset(string token, string? newPassword, string? confirmPassword)
        {
            if (newPassword == null || newPassword.Length < 8 || newPassword != confirmPassword)
                ViewBag.Error = "Enter at least 8 characters, the same in both boxes.";
            else if (!await _reset.ResetAsync(token ?? "", newPassword))
                ViewBag.Error = "This link has expired or was already used. Request a new one.";
            else
                ViewBag.Done = true;

            return View(model: token);
        }
    }
}
