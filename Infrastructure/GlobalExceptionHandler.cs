using Microsoft.AspNetCore.Diagnostics;

namespace LaudaryMis.Infrastructure
{
    // Last line of defence for any error no controller handled: logs it with the user, URL and
    // trace id, then shows the friendly Error page (with the trace id as "Reference"). A fetch / AJAX
    // call gets a small JSON error instead of the HTML page, so the page's script can show a message.
    public class GlobalExceptionHandler : IExceptionHandler
    {
        private readonly ILogger<GlobalExceptionHandler> _logger;

        public GlobalExceptionHandler(ILogger<GlobalExceptionHandler> logger) => _logger = logger;

        public async ValueTask<bool> TryHandleAsync(HttpContext context, Exception exception, CancellationToken cancellationToken)
        {
            if (exception is OperationCanceledException && context.RequestAborted.IsCancellationRequested)
                return true; // the browser went away; nothing to show or log

            // UseExceptionHandler has already pointed Request.Path at /Home/Error; the feature keeps the original
            var path = context.Features.Get<IExceptionHandlerPathFeature>()?.Path ?? context.Request.Path.Value;

            _logger.LogError(exception, "Unhandled error on {Method} {Path}{Query} for user {User} (trace {TraceId})",
                context.Request.Method, path, context.Request.QueryString,
                context.User.Identity?.Name ?? "(anonymous)", context.TraceIdentifier);

            if (!IsAjax(context.Request))
                return false; // UseExceptionHandler re-executes /Home/Error

            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(new
            {
                error = "Something went wrong. Please try again.",
                traceId = context.TraceIdentifier
            }, cancellationToken);
            return true;
        }

        public static bool IsAjax(HttpRequest request) =>
            request.Headers.XRequestedWith == "XMLHttpRequest"
            || request.Headers.Accept.Any(a => a?.Contains("application/json", StringComparison.OrdinalIgnoreCase) == true);
    }
}
