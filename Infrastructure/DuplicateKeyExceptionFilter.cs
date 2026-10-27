using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.Data.SqlClient;

namespace LaudaryMis.Infrastructure
{
    // A form post whose save fails on a unique key / unique index (SQL error 2627 / 2601): instead of
    // the generic Error page, go back to the page the form came from with a message the user can act
    // on. Other errors, and AJAX posts, still reach GlobalExceptionHandler.
    // The message goes under its own TempData key, shown by _Layout on every page: many pages render
    // TempData["Error"] themselves (or not at all), so that key would show twice or not at all.
    public class DuplicateKeyExceptionFilter : IExceptionFilter
    {
        public const string Message = "This entry already exists (duplicate). Check the values and try again.";
        public const string TempDataKey = "DuplicateError";

        private readonly ITempDataDictionaryFactory _tempData;
        private readonly ILogger<DuplicateKeyExceptionFilter> _logger;

        public DuplicateKeyExceptionFilter(ITempDataDictionaryFactory tempData, ILogger<DuplicateKeyExceptionFilter> logger)
        {
            _tempData = tempData;
            _logger = logger;
        }

        public void OnException(ExceptionContext context)
        {
            var request = context.HttpContext.Request;
            if (context.ExceptionHandled || !HttpMethods.IsPost(request.Method) || GlobalExceptionHandler.IsAjax(request)
                || !IsDuplicateKey(context.Exception))
                return;

            _logger.LogWarning(context.Exception, "Duplicate entry on {Path} for user {User} (trace {TraceId})",
                request.Path, context.HttpContext.User.Identity?.Name ?? "(anonymous)", context.HttpContext.TraceIdentifier);

            _tempData.GetTempData(context.HttpContext)[TempDataKey] = Message;
            context.Result = new LocalRedirectResult(BackUrl(request));
            context.ExceptionHandled = true;
        }

        // The SqlException may come wrapped (e.g. by a service that re-throws)
        public static bool IsDuplicateKey(Exception? ex)
        {
            for (; ex != null; ex = ex.InnerException)
                if (ex is SqlException { Number: 2601 or 2627 })
                    return true;
            return false;
        }

        // The page the form was posted from, if it is on this site; else the same URL as a GET.
        public static string BackUrl(HttpRequest request)
        {
            if (Uri.TryCreate(request.Headers.Referer.ToString(), UriKind.Absolute, out var referer)
                && string.Equals(referer.Host, request.Host.Host, StringComparison.OrdinalIgnoreCase)
                && referer.PathAndQuery.StartsWith('/') && !referer.PathAndQuery.StartsWith("//"))
                return referer.PathAndQuery;
            return request.PathBase + request.Path;
        }
    }
}
