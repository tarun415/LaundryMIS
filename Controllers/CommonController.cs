using LaudaryMis.Helpers;
using LaudaryMis.Services.Interfaces;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LaudaryMis.Controllers
{
    [Authorize]
    public class CommonController : Controller
    {
        private readonly ICommonService _comservice;

        public CommonController(ICommonService comservice)
        {
            _comservice = comservice;
        }

        // =========================
        // WARDS
        // =========================

        [HttpGet]
        [LaudaryMis.Infrastructure.SupervisorAllowed]
        public async Task<JsonResult> GetWards()
        {
            var data = await _comservice.GetWards();

            return Json(data.Select(x => new
            {
                id = x.Id,
                name = x.Name
            }));
        }

        // =========================
        // PROVIDERS BY HOSPITAL
        // =========================

        [HttpGet]
        public async Task<IActionResult> GetProviders(int hospitalId)
        {
            // A hospital may list only its own vendors
            if (!User.IsAdmin() && !(User.IsInRole("Hospital") && User.HospitalId() == hospitalId))
                return Forbid();

            var data =
                await _comservice
                    .GetProviderByHospital(hospitalId);

            return Json(data);
        }

        // =========================
        // HOSPITALS BY PROVIDER
        // =========================

        [HttpGet]
        public async Task<IActionResult> GetHospitals(int providerId)
        {
            // A vendor may list only its own hospitals
            if (!User.IsAdmin() && !(User.IsInRole("ServiceProvider") && User.ProviderId() == providerId))
                return Forbid();

            var data =
                await _comservice
                    .GetHospitalsByProvider(providerId);

            return Json(data);
        }
       
    }
}