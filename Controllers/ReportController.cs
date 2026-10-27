using LaudaryMis.Helpers;
using LaudaryMis.Infrastructure;
using LaudaryMis.Services;
using LaudaryMis.Services.Interfaces;
using LaudaryMis.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;

namespace LaudaryMis.Controllers
{
    [Authorize]
    [SupervisorAllowed]
    public class ReportController : Controller
    {
        private readonly IReportService _rptservice;
        private readonly IAccessGuard _guard;

        public ReportController(IReportService rptservice, IAccessGuard guard)
        {
            _rptservice = rptservice;
            _guard = guard;
        }

        // What the report pages show: all hospitals for admin, otherwise only the pickups of the
        // signed-in hospital or vendor (a Supervisor: its vendor at its hospital). The report
        // procedures filter by it. A login without its id claim gets an id that matches nothing.
        private (int? HospitalId, int? ProviderId) Scope() =>
            User.IsAdmin() ? (null, null)
            : User.IsInRole("Hospital") ? (User.HospitalId() ?? -1, null)
            : User.IsInRole("ServiceProvider") ? (null, User.ProviderId() ?? -1)
            : User.IsSupervisor() ? (User.HospitalId() ?? -1, User.ProviderId() ?? -1)
            : (-1, null);

        //Delivery Report for both provider and Hospital
        public async Task<IActionResult>DeliverySummaryReport()
        {
            var (hospitalId, providerId) = Scope();
            var model = await _rptservice.GetDeliverySummaryReport(hospitalId, providerId);
            return View(model);
        }
        public async Task<IActionResult>
DeliveryHistory(int id)
        {
            if (!await _guard.CanAccessPickupAsync(User, id)) return Forbid();

            var data =
                await _rptservice
                    .GetDeliveryHistory(id);

            return Json(data);
        }
        public async Task<IActionResult> WeeklyDeliveryReport(DateTime? fromDate, DateTime? toDate)
        {
            fromDate ??= DateTime.Today.AddDays(-7);
            toDate ??= DateTime.Today;
            var (hospitalId, providerId) = Scope();
            var model = await _rptservice.WeeklyDeliveryReport(fromDate.Value, toDate.Value, hospitalId, providerId);
            ViewBag.FromDate = fromDate.Value.ToString("yyyy-MM-dd");
            ViewBag.ToDate = toDate.Value.ToString("yyyy-MM-dd");
            return View(model);
        }

        public async Task<IActionResult> MonthlyReport(int? year, int? month)
        {
            year ??= DateTime.Now.Year;
            month ??= DateTime.Now.Month;

            var (hospitalId, providerId) = Scope();
            var model = await _rptservice.GetMonthlyReport(year.Value, month.Value, hospitalId, providerId);

            ViewBag.Year = year;
            ViewBag.Month = month;

            return View(model);
        }
        [HttpGet]
        public async Task<JsonResult> GetMonthlyPickupDetails(int month, int year)
        {
            var (hospitalId, providerId) = Scope();
            var data = await _rptservice.GetMonthlyPickupDetails(month, year, hospitalId, providerId);
            return Json(data);
        }
        [HttpGet]
        public async Task<IActionResult> GetDeliveryHistory(int id)
        {
            if (!await _guard.CanAccessPickupAsync(User, id)) return Forbid();

            var result = await _rptservice.GetDeliveryHistory(id);

            return Json(result);
        }
        public async Task<IActionResult> PendingLinenReport()
        {
            var (hospitalId, providerId) = Scope();
            var model = await _rptservice.GetPendingLinenReport(hospitalId, providerId);
            return View(model);
        }

        public async Task<IActionResult> DeliveryAgingReport()
        {
            var (hospitalId, providerId) = Scope();
            var model = await _rptservice.GetDeliveryAgingReport(hospitalId, providerId);
            return View(model);
        }

        [HttpGet]
        public async Task<IActionResult> GetDeliveryAgingItems(int id)
        {
            if (!await _guard.CanAccessPickupAsync(User, id)) return Forbid();

            var data = await _rptservice.GetDeliveryAgingDetailItems(id);
            return Json(data);
        }



    }
}
