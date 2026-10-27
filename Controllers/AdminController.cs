using LaudaryMis.Models;
using LaudaryMis.Services;
using LaudaryMis.Services.Interfaces;
using LaudaryMis.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Rendering;

namespace LaudaryMis.Controllers
{
    [Authorize(Roles = "Admin")]
    public class AdminController : Controller
    {
        private readonly IHospitalService _service;
        private readonly IProviderService _providerService;
        private readonly IAgreementService _agreementService;
        private readonly IWardService _wardService;
        private readonly ILocationService _locationService;
        private readonly ICmsService _cmsService;

        public AdminController(
            IHospitalService service,
            IProviderService providerService,
            IAgreementService agreementService,
            IWardService wardService,
            ILocationService locationService,
            ICmsService cmsService)
        {
            _service = service;
            _providerService = providerService;
            _agreementService = agreementService;
            _wardService = wardService;
            _locationService = locationService;
            _cmsService = cmsService;
        }

        public IActionResult Dashboard()
        {
            return View();
        }

        #region CMS accounts
        // Every hospital has one CMS login; the admin generates (or resets) its password
        [HttpGet]
        public async Task<IActionResult> CmsAccounts(int? districtId)
        {
            ViewBag.DistrictId = districtId;
            ViewBag.Districts = await _cmsService.GetDistrictsAsync();
            return View(await _cmsService.GetAccountsAsync(districtId));
        }

        // Returns the new password once; it is stored hashed and cannot be shown again
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> GenerateCmsPassword(int hospitalId)
        {
            var (ok, passwordOrMessage) = await _cmsService.GeneratePasswordAsync(hospitalId);
            return ok
                ? Json(new { success = true, password = passwordOrMessage })
                : Json(new { success = false, message = passwordOrMessage });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> SetCmsActive(int hospitalId, bool isActive)
        {
            var ok = await _cmsService.SetActiveAsync(hospitalId, isActive);
            return Json(new { success = ok });
        }
        #endregion

        #region Hospital
        // LIST
        public async Task<IActionResult> Hospitals()
        {
            var data = await _service.GetAllAsync();
            return View(data);
        }
        // CREATE Hospital
        public IActionResult CreateHospital()
        {
            return View();
        }
      
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateHospital(HospitalVM model)
        {
            if (!ModelState.IsValid)
            {
                var errors = ModelState.Values
           .SelectMany(v => v.Errors)
           .Select(e => e.ErrorMessage)
           .ToList();
                return View(model);
            }

            try
            {
                await _service.CreateHospitalWithLogin(model);

                TempData["SuccessMessage"] = "Hospital saved successfully.";

                return RedirectToAction("Hospitals");
            }
            catch (Microsoft.Data.SqlClient.SqlException ex)
                when (ex.Number == 2601 || ex.Number == 2627)
            {
                // Handle SQL UNIQUE constraint / duplicate key
                var message = GetDuplicateKeyMessage(ex);

                ModelState.AddModelError("", message);

                return View(model);
            }
            catch (Microsoft.Data.SqlClient.SqlException)
            {
                // Any other SQL exception
                ModelState.AddModelError(
                    "",
                    "Unable to save the hospital due to a database error. Please try again."
                );

                return View(model);
            }
            catch (Exception)
            {
                // Any unexpected exception
                ModelState.AddModelError(
                    "",
                    "Something went wrong while saving the hospital. Please try again."
                );

                return View(model);
            }
        }
        //Edit
        public async Task<IActionResult> EditHospital(int id)
        {
            var data = await _service.GetHospitalByIdAsync(id);

            return View("CreateHospital", data);
        }

        //Delete
        [HttpPost]
        public async Task<JsonResult> DeleteHospital(int id)
        {
            try
            {
                var result = await _service.DeleteAsync(id);

                if (!result)
                    return Json(new { success = false, message = "Hospital not found" });

                return Json(new { success = true, message = "Deleted successfully" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
       

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<JsonResult> ApproveHospital(int id)
        {
            var ok = await _service.SetApprovalStatusAsync(id, "Approved", null, GetAdminUserId());
            return Json(new { success = ok, message = ok ? "Hospital approved." : "Hospital is already approved or was not found." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<JsonResult> RejectHospital(int id, string? remarks)
        {
            if (string.IsNullOrWhiteSpace(remarks))
                return Json(new { success = false, message = "Please enter a reason for rejection." });

            var ok = await _service.SetApprovalStatusAsync(id, "Rejected", remarks.Trim(), GetAdminUserId());
            return Json(new { success = ok, message = ok ? "Hospital rejected." : "Only pending hospitals can be rejected." });
        }

        #endregion

        #region Provider
        // CREATE Provider
        public IActionResult CreateProvider()
        {
            // Must pass a model: the view posts ProviderId from a hidden field,
            // and with a null model that renders value="" which cannot bind to a
            // non-nullable int, failing the post with "The value '' is invalid."
            return View(new ProvidersVM());
        }
        //// SAVE Provider
        //[HttpPost]
        //public async Task<IActionResult> CreateProvider(ProvidersVM model)
        //{
        //   // await _providerService.SaveAsync(model);
        //    await _providerService.CreateProviderWithLogin(model);
        //    return RedirectToAction("Providers");
        //}
        // SAVE Provider
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<IActionResult> CreateProvider(ProvidersVM model)
        {
            bool isEdit = model.ProviderId > 0;

            if (!isEdit && string.IsNullOrWhiteSpace(model.Password))
            {
                ModelState.AddModelError(
                    nameof(model.Password),
                    "Password is required."
                );

                return View(model);
            }

            // On edit a blank password means "keep the current one", so it must
            // not trip the policy validation.
            if (isEdit && string.IsNullOrWhiteSpace(model.Password))
                ModelState.Remove(nameof(model.Password));

            if (!ModelState.IsValid)
            {
                return View(model);
            }

            try
            {
                await _providerService.CreateProviderWithLogin(model);

                TempData["SuccessMessage"] = isEdit
                    ? "Provider updated successfully."
                    : "Provider saved successfully.";

                return RedirectToAction("Providers");
            }
            catch (Microsoft.Data.SqlClient.SqlException ex)
                when (ex.Number == 2601 || ex.Number == 2627)
            {
                var message = GetDuplicateKeyMessage(ex);

                TempData["ErrorMessage"] = message;

                return View(model);
            }
            catch (Microsoft.Data.SqlClient.SqlException)
            {
                TempData["ErrorMessage"] =
                    "Unable to save the provider due to a database error. Please try again.";

                return View(model);
            }
            catch (Exception)
            {
                TempData["ErrorMessage"] =
                    "Something went wrong while saving the provider. Please try again.";

                return View(model);
            }
        }
        //Edit
        public async Task<IActionResult> EditProvider(int id)
        {
            var data = await _providerService.GetProviderByIdAsync(id);

            if (data == null)
            {
                TempData["ErrorMessage"] = "Provider not found.";
                return RedirectToAction("Providers");
            }

            // Never send the stored password back to the browser. A blank field
            // on edit keeps the existing password.
            data.Password = null;

            return View("CreateProvider", data);
        }
        //Delete
        [HttpPost]
        public async Task<JsonResult> DeleteProvider(int id)
        {
            try
            {
                var result = await _providerService.DeleteAsync(id);

                if (!result)
                    return Json(new { success = false, message = "Provider not found" });

                return Json(new { success = true, message = "Deleted successfully" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<JsonResult> ApproveProvider(int id)
        {
            var ok = await _providerService.SetApprovalStatusAsync(id, "Approved", null, GetAdminUserId());
            return Json(new { success = ok, message = ok ? "Provider approved." : "Provider is already approved or was not found." });
        }

        [HttpPost]
        [ValidateAntiForgeryToken]
        public async Task<JsonResult> RejectProvider(int id, string? remarks)
        {
            if (string.IsNullOrWhiteSpace(remarks))
                return Json(new { success = false, message = "Please enter a reason for rejection." });

            var ok = await _providerService.SetApprovalStatusAsync(id, "Rejected", remarks.Trim(), GetAdminUserId());
            return Json(new { success = ok, message = ok ? "Provider rejected." : "Only pending providers can be rejected." });
        }

        private int GetAdminUserId()
        {
            return int.TryParse(User.FindFirst(System.Security.Claims.ClaimTypes.NameIdentifier)?.Value, out var id) ? id : 0;
        }

        // LIST of Provider
        public async Task<IActionResult> Providers()
        {
            var data = await _providerService.GetProviderAsync();
            return View(data);
        }

        #endregion

        #region Agreement
        [HttpGet]
        public async Task<IActionResult> CreateAgreement()
        {
            var vm = new AgreementVM();

            vm.Providers = (await _providerService.GetAll()).ToList();
            vm.Hospitals = (await _service.GetAllAsync()).Where(h => h.ApprovalStatus == "Approved").ToList();

            vm.StartDate = DateTime.Now;

            return View(vm);
        }


        [HttpPost]
        public async Task<IActionResult> CreateAgreement(AgreementVM model)
        {
            // Agreements can only be made between approved parties.
            var agrProvider = await _providerService.GetProviderByIdAsync(model.ProviderId);
            var agrHospital = await _service.GetHospitalByIdAsync(model.HospitalId);
            if (agrProvider?.ApprovalStatus != "Approved" || agrHospital?.ApprovalStatus != "Approved")
            {
                TempData["Error"] = "Both the provider and the hospital must be approved before creating an agreement.";
                return model.Id > 0
                    ? RedirectToAction("EditAgreement", new { id = model.Id })
                    : RedirectToAction("CreateAgreement");
            }

            string? filePath = model.FilePath; //  OLD FILE HOLD
            string? savedFile = null;          // the new file on disk, removed again if the save fails

            if (model.AgreementFile != null)
            {
                var uploadError = await LaudaryMis.Helpers.UploadValidator.ValidateAsync(
                    model.AgreementFile, new[] { ".pdf" });
                if (uploadError != null)
                {
                    TempData["Error"] = uploadError;
                    return model.Id > 0
                        ? RedirectToAction("EditAgreement", new { id = model.Id })
                        : RedirectToAction("CreateAgreement");
                }

                var fileName = Guid.NewGuid() + Path.GetExtension(model.AgreementFile.FileName).ToLowerInvariant();

                var folderPath = Path.Combine(Directory.GetCurrentDirectory(),
                    "wwwroot/uploads/agreements");

                if (!Directory.Exists(folderPath))
                    Directory.CreateDirectory(folderPath);

                var fullPath = Path.Combine(folderPath, fileName);

                try
                {
                    using (var stream = new FileStream(fullPath, FileMode.Create))
                    {
                        await model.AgreementFile.CopyToAsync(stream);
                    }
                }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    LaudaryMis.Helpers.UploadValidator.DeleteQuietly(fullPath);
                    TempData["Error"] = LaudaryMis.Helpers.UploadValidator.SaveFailedMessage;
                    return model.Id > 0
                        ? RedirectToAction("EditAgreement", new { id = model.Id })
                        : RedirectToAction("CreateAgreement");
                }
                savedFile = fullPath;

                filePath = "/uploads/agreements/" + fileName; // 👈 NEW FILE
            }

            try
            {
                await _agreementService.SaveAsync(model, filePath);
            }
            catch
            {
                LaudaryMis.Helpers.UploadValidator.DeleteQuietly(savedFile);
                throw;
            }

            return RedirectToAction("Agreements");
        }
        public async Task<IActionResult> EditAgreement(int id)
        {
            var data = await _agreementService.GetAgreementByIdAsync(id);

            data.Providers = (await _providerService.GetAll()).ToList();
            data.Hospitals = (await _service.GetAllAsync()).Where(h => h.ApprovalStatus == "Approved").ToList();

            return View("CreateAgreement", data);
        }
        [HttpPost]
        public async Task<JsonResult> DeleteAgreement(int id)
        {
            try
            {
                var result = await _agreementService.DeleteAsync(id);

                if (!result)
                    return Json(new { success = false, message = "Not found" });

                return Json(new { success = true, message = "Deleted successfully" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }
        public async Task<IActionResult> Agreements()
        {
            var data = await _agreementService.GetAllAsync();
            return View(data);
        }
        #endregion

        #region Ward

        // LIST
        public async Task<IActionResult> Wards()
        {
            var data = await _wardService.GetWardAsync();
            return View(data);
        }

        // CREATE PAGE
        public IActionResult CreateWard()
        {
            var model = new WardVM
            {
                IsActive = true
            };
            return View(model);
        }

        // SAVE
        [HttpPost]
        public async Task<IActionResult> CreateWard(WardVM model)
        {
            // A newly created ward must be active so it appears in the
            // Hospital/Provider ward dropdowns (which filter on IsActive = 1).
            // This prevents a new ward from silently disappearing if the
            // Active toggle was left unchecked on the create form.
            if (model.WardId == 0)
            {
                model.IsActive = true;
            }

            await _wardService.SaveAsync(model);
            return RedirectToAction("Wards");
        }

        // EDIT
        public async Task<IActionResult> EditWard(int id)
        {
            var data = await _wardService.GetWardByIdAsync(id);
            return View("CreateWard", data);
        }

        // DELETE
        [HttpPost]
        public async Task<JsonResult> DeleteWard(int id)
        {
            try
            {
                var result = await _wardService.DeleteAsync(id);

                if (!result)
                    return Json(new { success = false, message = "Ward not found" });

                return Json(new { success = true, message = "Deleted successfully" });
            }
            catch (Exception ex)
            {
                return Json(new { success = false, message = ex.Message });
            }
        }

        #endregion

        #region Location 
        [HttpGet]
        public async Task<JsonResult> GetStates()
        {
            var data = await _locationService.GetStates();
            return Json(data);
        }
        [HttpGet]
        public async Task<JsonResult> GetDistricts(int stateId)
        {
            var data = await _locationService.GetDistrictsByState(stateId);
            return Json(data);
        }

        #endregion

        private string GetDuplicateKeyMessage(
    Microsoft.Data.SqlClient.SqlException ex)
        {
            var message = ex.Message.ToLowerInvariant();

            if (message.Contains("email"))
            {
                return "This email address is already registered. Please use a different email address.";
            }

            if (message.Contains("phone") ||
                message.Contains("mobile"))
            {
                return "This mobile number is already registered. Please use a different mobile number.";
            }

            return "The information you entered already exists. Please use different details.";
        }

    }
}
