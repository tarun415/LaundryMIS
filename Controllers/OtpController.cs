using LaudaryMis.Helpers;
using LaudaryMis.Infrastructure;
using LaudaryMis.Services;
using Microsoft.AspNetCore.Mvc;

namespace LaudaryMis.Controllers
{
    [SupervisorAllowed]
    public class OtpController : Controller
    {
        private readonly OtpResetService _otp;
        private readonly LoginAttemptTracker _attempts;

        public OtpController(OtpResetService otp, LoginAttemptTracker attempts)
        {
            _otp = otp;
            _attempts = attempts;
        }

        [HttpGet]
        public IActionResult Forgot() => View();

        [HttpPost]
        public IActionResult Send(int roleId, string? mobile)
        {
            mobile = (mobile ?? "").Trim();
            if (roleId is not (2 or 3 or 5) || mobile.Length != 10 || !mobile.All(char.IsAsciiDigit))
            {
                ViewBag.Error = "Select the account type and enter a 10-digit mobile number.";
                return View("Forgot");
            }

            var ip = "otp-" + HttpContext.Connection.RemoteIpAddress;
            if (!_attempts.IsLocked("otp:" + mobile, ip, out _) && _otp.CanSend(mobile))
            {
                _attempts.RecordFailure("otp:" + mobile, ip);
                _ = _otp.SendAsync(roleId, mobile);   // same response time for any number
            }

            ViewBag.RoleId = roleId;
            ViewBag.Mobile = mobile;
            ViewBag.Message = "If this number is registered, an OTP has been sent. It is valid for 5 minutes. You can ask again after 60 seconds.";
            return View("Forgot");
        }

        [HttpPost]
        public async Task<IActionResult> Reset(int roleId, string? mobile, string? otp,
            string? newPassword, string? confirmPassword)
        {
            ViewBag.RoleId = roleId;
            ViewBag.Mobile = mobile;

            if (newPassword == null || newPassword.Length < 8 || newPassword != confirmPassword)
                ViewBag.Error = "Enter at least 8 characters, the same in both boxes.";
            else if (!await _otp.ResetAsync(roleId, mobile ?? "", (otp ?? "").Trim(), newPassword))
                ViewBag.Error = "The OTP is wrong or has expired.";
            else
                ViewBag.Done = true;

            return View("Forgot");
        }
    }
}
