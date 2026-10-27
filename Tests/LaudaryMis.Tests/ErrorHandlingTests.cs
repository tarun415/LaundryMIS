using System.Text.Json;
using LaudaryMis.Helpers;
using LaudaryMis.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.ViewFeatures;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Logging.Abstractions;
using Xunit;

namespace LaudaryMis.Tests
{
    public class GlobalExceptionHandlerTests
    {
        private static DefaultHttpContext Http(bool ajax)
        {
            var http = new DefaultHttpContext { TraceIdentifier = "trace-1" };
            http.Request.Method = "GET";
            http.Request.Path = "/Provider/DailyEntryList";
            if (ajax) http.Request.Headers.XRequestedWith = "XMLHttpRequest";
            http.Response.Body = new MemoryStream();
            return http;
        }

        [Fact]
        public async Task Ajax_request_gets_json_with_the_trace_id()
        {
            var http = Http(ajax: true);
            var handled = await new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance)
                .TryHandleAsync(http, new InvalidOperationException("secret detail"), default);

            Assert.True(handled);
            Assert.Equal(500, http.Response.StatusCode);
            http.Response.Body.Position = 0;
            var json = JsonDocument.Parse(http.Response.Body).RootElement;
            Assert.Equal("trace-1", json.GetProperty("traceId").GetString());
            Assert.DoesNotContain("secret", json.GetProperty("error").GetString());
        }

        [Fact]
        public async Task Page_request_is_left_to_the_error_page()
        {
            var handled = await new GlobalExceptionHandler(NullLogger<GlobalExceptionHandler>.Instance)
                .TryHandleAsync(Http(ajax: false), new InvalidOperationException(), default);
            Assert.False(handled);
        }

        [Fact]
        public void Json_accept_header_counts_as_ajax()
        {
            var http = new DefaultHttpContext();
            http.Request.Headers.Accept = "application/json";
            Assert.True(GlobalExceptionHandler.IsAjax(http.Request));
        }
    }

    public class DuplicateKeyExceptionFilterTests
    {
        private static HttpRequest Post(string? referer)
        {
            var http = new DefaultHttpContext();
            http.Request.Method = "POST";
            http.Request.Host = new HostString("portal.local");
            http.Request.Path = "/Admin/SaveAgreement";
            if (referer != null) http.Request.Headers.Referer = referer;
            return http.Request;
        }

        [Fact]
        public void Goes_back_to_the_form_on_the_same_site()
        {
            Assert.Equal("/Admin/EditAgreement?id=5",
                DuplicateKeyExceptionFilter.BackUrl(Post("http://portal.local/Admin/EditAgreement?id=5")));
        }

        [Theory]
        [InlineData("https://evil.example/phish")]
        [InlineData(null)]
        [InlineData("not a url")]
        public void Never_goes_to_another_site(string? referer)
        {
            Assert.Equal("/Admin/SaveAgreement", DuplicateKeyExceptionFilter.BackUrl(Post(referer)));
        }

        [Fact]
        public void Other_errors_are_left_to_the_global_handler()
        {
            var http = new DefaultHttpContext();
            http.Request.Method = "POST";
            var context = new ExceptionContext(
                new ActionContext(http, new RouteData(), new ActionDescriptor()), new List<IFilterMetadata>())
            {
                Exception = new InvalidOperationException()
            };

            new DuplicateKeyExceptionFilter(new NoTempData(), NullLogger<DuplicateKeyExceptionFilter>.Instance)
                .OnException(context);

            Assert.False(context.ExceptionHandled);
            Assert.Null(context.Result);
            Assert.False(DuplicateKeyExceptionFilter.IsDuplicateKey(new Exception("x", new IOException())));
        }

        private class NoTempData : ITempDataDictionaryFactory
        {
            public ITempDataDictionary GetTempData(HttpContext context) => throw new InvalidOperationException("not expected");
        }
    }

    public class UploadCleanupTests
    {
        [Fact]
        public void DeleteQuietly_removes_the_file_and_never_throws()
        {
            var path = Path.GetTempFileName();
            UploadValidator.DeleteQuietly(path);
            Assert.False(File.Exists(path));

            UploadValidator.DeleteQuietly(path);   // already gone
            UploadValidator.DeleteQuietly(null);
        }
    }
}
