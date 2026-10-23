using LaudaryMis.Helpers;
using LaudaryMis.Services.Interfaces;
using LaudaryMis.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LaudaryMis.Controllers
{
    // Service Provider > Supervisor Logins: one Supervisor login per hospital the vendor has an
    // active agreement with. Create, edit / change password, disable / enable. Not for Supervisors.
    [Authorize(Roles = "ServiceProvider")]
    public class SupervisorLoginsController : Controller
    {
        private readonly ISupervisorService _supervisors;

        public SupervisorLoginsController(ISupervisorService supervisors) => _supervisors = supervisors;

        private int ProviderId => User.ProviderId() ?? throw new UnauthorizedAccessException();

        public async Task<IActionResult> Index() =>
            View(await _supervisors.GetRowsAsync(ProviderId));

        [HttpGet]
        public async Task<IActionResult> Edit(int hospitalId)
        {
            var row = await _supervisors.GetRowAsync(ProviderId, hospitalId);
            if (row == null)
                return NotFound();

            return View(new SupervisorLoginVM
            {
                HospitalId = hospitalId,
                HospitalName = row.HospitalName,
                IsNew = !row.HasLogin,
                FullName = row.SupervisorName ?? "",
                Mobile = row.Mobile ?? ""
            });
        }

        [HttpPost]
        public async Task<IActionResult> Edit(SupervisorLoginVM model)
        {
            var row = await _supervisors.GetRowAsync(ProviderId, model.HospitalId);
            if (row == null)
                return NotFound();

            model.HospitalName = row.HospitalName;
            model.IsNew = !row.HasLogin;

            if (!ModelState.IsValid)
                return View(model);

            foreach (var (field, message) in await _supervisors.SaveAsync(ProviderId, model))
                ModelState.AddModelError(field, message);

            if (!ModelState.IsValid)
                return View(model);

            TempData["Success"] = model.IsNew
                ? $"Supervisor login created for {row.HospitalName}. {model.FullName.Trim()} can now sign in with \"Supervisor\", mobile {model.Mobile} and the password you set."
                : $"Supervisor login of {row.HospitalName} updated.";
            return RedirectToAction(nameof(Index));
        }

        [HttpPost]
        public async Task<IActionResult> ToggleStatus(int hospitalId)
        {
            var enabled = await _supervisors.ToggleAsync(ProviderId, hospitalId);
            if (enabled == null)
                return NotFound();

            TempData["Success"] = enabled.Value
                ? "The Supervisor login is enabled again."
                : "The Supervisor login is disabled. The Supervisor is signed out and cannot sign in until you enable it.";
            return RedirectToAction(nameof(Index));
        }
    }
}
