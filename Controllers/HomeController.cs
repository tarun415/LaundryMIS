using System.Security.Claims;
using LaudaryMis.Models;
using Microsoft.AspNetCore.Mvc;

namespace LaudaryMis.Controllers
{
    [LaudaryMis.Infrastructure.SupervisorAllowed]
    public class HomeController : Controller
    {
        private readonly ILogger<HomeController> _logger;

        public HomeController(ILogger<HomeController> logger)
        {
            _logger = logger;
        }

        // The welcome page for visitors; someone who is already signed in goes straight to their dashboard
        public IActionResult Index()
        {
            if (User.Identity?.IsAuthenticated == true)
            {
                var role = User.FindFirst(ClaimTypes.Role)?.Value;

                if (role is "Admin" or "Hospital" or "ServiceProvider" or "CMS" or "Supervisor")
                    return RedirectToAction("Dashboard", role is "ServiceProvider" or "Supervisor" ? "Provider" : role);
            }

            return View();
        }

        public IActionResult Privacy()
        {
            return View();
        }

        // Shown by UseExceptionHandler, also when the failed request was a POST (so no anti-forgery check).
        // The reference is the trace id that GlobalExceptionHandler wrote to the log.
        [ResponseCache(Duration = 0, Location = ResponseCacheLocation.None, NoStore = true)]
        [IgnoreAntiforgeryToken]
        public IActionResult Error()
        {
            return View(new ErrorViewModel { RequestId = HttpContext.TraceIdentifier });
        }
    }
}
