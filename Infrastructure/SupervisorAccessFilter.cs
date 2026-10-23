using LaudaryMis.Helpers;
using LaudaryMis.Services.Interfaces;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using System.Security.Claims;

namespace LaudaryMis.Infrastructure
{
    // Marks a controller or action a Supervisor login may open. Everything else is closed to it,
    // so a new page stays Service Provider / Admin only unless it is marked here on purpose.
    [AttributeUsage(AttributeTargets.Class | AttributeTargets.Method)]
    public sealed class SupervisorAllowedAttribute : Attribute { }

    // Global filter, the one place that limits a Supervisor login:
    //  - on every request it checks the login can still be used (enabled by its Service Provider,
    //    vendor and hospital active, agreement active); otherwise it signs it out at once
    //  - it lets the Supervisor open only pages marked [SupervisorAllowed]
    // Which hospital's records it sees is decided by UserScope / AccessGuard (its HospitalId claim).
    public class SupervisorAccessFilter : IAsyncAuthorizationFilter
    {
        private readonly ISupervisorService _supervisors;

        public SupervisorAccessFilter(ISupervisorService supervisors) => _supervisors = supervisors;

        public async Task OnAuthorizationAsync(AuthorizationFilterContext context)
        {
            var user = context.HttpContext.User;
            if (user.Identity?.IsAuthenticated != true || !user.IsSupervisor())
                return;

            var allowed = context.ActionDescriptor.EndpointMetadata.OfType<SupervisorAllowedAttribute>().Any();
            var isLogout = context.RouteData.Values["action"] is string a && a.Equals("Logout", StringComparison.OrdinalIgnoreCase);

            bool valid = int.TryParse(user.FindFirst(ClaimTypes.NameIdentifier)?.Value, out var userId)
                && user.ProviderId() is int providerId && user.HospitalId() is int hospitalId
                && await _supervisors.CanSignInAsync(userId, providerId, hospitalId);

            if (!valid && !isLogout)
            {
                await context.HttpContext.SignOutAsync(CookieAuthenticationDefaults.AuthenticationScheme);
                context.Result = IsAjax(context.HttpContext.Request)
                    ? new UnauthorizedResult()
                    : new RedirectToActionResult("Login", "Account", new { roleId = 5, reason = "supervisor-blocked" });
                return;
            }

            if (allowed)
                return;

            if (IsAjax(context.HttpContext.Request) || !HttpMethods.IsGet(context.HttpContext.Request.Method))
            {
                context.Result = new StatusCodeResult(StatusCodes.Status403Forbidden);
                return;
            }

            var tempData = context.HttpContext.RequestServices
                .GetRequiredService<ITempDataDictionaryFactory>().GetTempData(context.HttpContext);
            tempData["Error"] = "This page is not available for a Supervisor login.";
            context.Result = new RedirectToActionResult("Dashboard", "Provider", null);
        }

        private static bool IsAjax(HttpRequest request) =>
            request.Headers["X-Requested-With"] == "XMLHttpRequest"
            || request.Headers.Accept.ToString().Contains("application/json", StringComparison.OrdinalIgnoreCase);
    }
}
