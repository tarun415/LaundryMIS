using LaudaryMis.Repositories;
using LaudaryMis.Repositories.Interfaces;
using LaudaryMis.Repository;
using LaudaryMis.Services;
using LaudaryMis.Services.Interfaces;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.Data.SqlClient;
using Rotativa.AspNetCore;
using System.Data;
using QuestPDF.Infrastructure;

var builder = WebApplication.CreateBuilder(args);

// MVC
// Every POST/PUT/DELETE must carry a valid anti-forgery token.
// A Supervisor login may open only the pages marked [SupervisorAllowed], and is signed out
// as soon as it is disabled or its hospital agreement ends.
builder.Services.AddControllersWithViews(o =>
{
    o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
    o.Filters.Add<LaudaryMis.Infrastructure.SupervisorAccessFilter>();
    // A form save that fails on a duplicate goes back to the form with a message
    o.Filters.Add<LaudaryMis.Infrastructure.DuplicateKeyExceptionFilter>();
});

// Any other unhandled error: logged, then the Error page (or JSON for fetch / AJAX)
builder.Services.AddExceptionHandler<LaudaryMis.Infrastructure.GlobalExceptionHandler>();


// Authentication
builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
    .AddCookie(options =>
    {
        options.LoginPath = "/Account/Login";
        options.AccessDeniedPath = "/Account/Login";

        options.Cookie.Name = "LaundryMISAuth";

        options.ExpireTimeSpan = TimeSpan.FromHours(8);

        options.SlidingExpiration = true;

        // A Supervisor that opens a Service Provider-only page (bills, invoices ...) goes back to its
        // dashboard with a message, not to the sign-in page
        var defaultDenied = options.Events.OnRedirectToAccessDenied;
        options.Events.OnRedirectToAccessDenied = context =>
        {
            if (context.HttpContext.User.IsInRole("Supervisor")
                && context.Request.Headers["X-Requested-With"] != "XMLHttpRequest")
            {
                context.Response.Redirect("/Provider/Dashboard?denied=1");
                return Task.CompletedTask;
            }
            return defaultDenied(context);
        };
    });

builder.Services.AddAuthorization();
builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");
builder.Services.AddSingleton<LaudaryMis.Helpers.LoginAttemptTracker>();
builder.Services.AddSingleton<LaudaryMis.Helpers.PortalCalendar>();

// Cap request bodies (uploads are validated to 10 MB individually).
builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o =>
    o.MultipartBodyLengthLimit = 12 * 1024 * 1024);
// DI
builder.Services.AddScoped<IUserRepository, UserRepository>();
builder.Services.AddScoped<IUserService, UserService>();

builder.Services.AddScoped<IProviderRepository, ProviderRepository>();
builder.Services.AddScoped<IProviderService, ProviderService>();

builder.Services.AddScoped<IHospitalRepository, HospitalRepository>();
builder.Services.AddScoped<IHospitalService, HospitalService>();

// DB
builder.Services.AddScoped<IDailyService, DailyService>();
builder.Services.AddScoped<IDailyRepository, DailyRepository>();
builder.Services.AddScoped<IAgreementRepository, AgreementRepository>();
builder.Services.AddScoped<IAgreementService, AgreementService>();
builder.Services.AddScoped<IWPRRepository, WPRRepository>();
builder.Services.AddScoped<IWPRService, WPRService>();
builder.Services.AddScoped<IWardRepository, WardRepository>();
builder.Services.AddScoped<IWardService, WardService>();
builder.Services.AddScoped<ILocationRepository, LocationRepository>();
builder.Services.AddScoped<ILocationService, LocationService>();
builder.Services.AddScoped<IBillRepository, BillRepository>();
builder.Services.AddScoped<IBillService, BillService>();
builder.Services.AddScoped<IDisputeRepository, DisputeRepository>();
builder.Services.AddScoped<IDisputeService, DisputeService>();
builder.Services.AddScoped<ICmsRepository, CmsRepository>();
builder.Services.AddScoped<ICmsService, CmsService>();
builder.Services.AddScoped<IDeliveryRepository, DeliveryRepository>();
builder.Services.AddScoped<IDeliveryService, DeliveryService>();
builder.Services.AddScoped<IPickUpRepository, PickUpRepository>();
builder.Services.AddScoped<IPickUpService, PickUpService>();
builder.Services.AddScoped<ICommonRepository, CommonRepository>();
builder.Services.AddScoped<ICommonService, CommonService>();
builder.Services.AddScoped<IDeliveryChallanRepository, DeliveryChallanRepository>();
builder.Services.AddScoped<IDeliveryChallanService, DeliveryChallanService>();
builder.Services.AddScoped<IReportRepository, ReportRepository>();
builder.Services.AddScoped<IReportService, ReportService>();
builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
builder.Services.AddScoped<IPaymentService, PaymentService>();
builder.Services.AddScoped<IInvoiceRepository, InvoiceRepository>();
builder.Services.AddScoped<IInvoiceService, InvoiceService>();
builder.Services.AddScoped<IWarningLetterRepository, WarningLetterRepository>();
builder.Services.AddScoped<IWarningLetterService, WarningLetterService>();
builder.Services.AddScoped<IProviderProfileRepository, ProviderProfileRepository>();
builder.Services.AddScoped<IProviderProfileService, ProviderProfileService>();
builder.Services.AddScoped<IActivationCodeRepository, ActivationCodeRepository>();
builder.Services.AddScoped<IActivationCodeService, ActivationCodeService>();
builder.Services.AddScoped<ISupervisorRepository, SupervisorRepository>();
builder.Services.AddScoped<ISupervisorService, SupervisorService>();
// Mobile / email checks for registrations (plausible, unique, real email domain)
builder.Services.AddMemoryCache();
builder.Services.AddSingleton<EmailDomainChecker>();
builder.Services.AddScoped<IContactService, ContactService>();
// Owner checks for records opened by id (pickups, deliveries, agreements)
builder.Services.AddScoped<IAccessGuard, AccessGuard>();
builder.Services.AddScoped<LaudaryMis.Services.PasswordResetService>();
builder.Services.AddSingleton<LaudaryMis.Services.SmsSender>();
builder.Services.AddScoped<LaudaryMis.Services.OtpResetService>();
// 🔥 FIX (IMPORTANT)
builder.Services.AddScoped<IDbConnection>(sp =>
{
    var cs = builder.Configuration.GetConnectionString("DefaultConnection");
    return new SqlConnection(cs);
});


// Configure QuestPDF license
QuestPDF.Settings.License = LicenseType.Community;  // This is for PDF a 
var app = builder.Build();

// Development keeps the detailed error page
if (!app.Environment.IsDevelopment())
    app.UseExceptionHandler("/Home/Error");

app.UseHttpsRedirection();
app.UseStaticFiles();
RotativaConfiguration.Setup(
    app.Environment.WebRootPath,
    "Rotativa");
app.UseRouting();

app.UseAuthentication();

// A CMS whose password the admin generated can do nothing but change it (or sign out)
app.Use(async (context, next) =>
{
    var user = context.User;
    if (user.Identity?.IsAuthenticated == true
        && user.FindFirst("MustChangePassword")?.Value == "1")
    {
        var path = context.Request.Path;
        bool allowed = path.StartsWithSegments("/Account/ChangePassword", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/Account/Logout", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/Account/WhoAmI", StringComparison.OrdinalIgnoreCase)
            || path.StartsWithSegments("/css") || path.StartsWithSegments("/js")
            || path.StartsWithSegments("/lib") || path.StartsWithSegments("/Images");

        if (!allowed)
        {
            context.Response.Redirect("/Account/ChangePassword");
            return;
        }
    }

    await next();
});

app.UseAuthorization();

app.MapControllerRoute(
    name: "default",
    pattern: "{controller=Home}/{action=Index}/{id?}");


app.Run();








//using LaudaryMis.Repositories;
//using LaudaryMis.Repositories.Interfaces;
//using LaudaryMis.Repository;
//using LaudaryMis.Services;
//using LaudaryMis.Services.Interfaces;
//using Microsoft.AspNetCore.Authentication.Cookies;
//using Microsoft.Data.SqlClient;
//using Rotativa.AspNetCore;
//using System.Data;
//using QuestPDF.Infrastructure;

//var builder = WebApplication.CreateBuilder(args);

//// MVC
//// Every POST/PUT/DELETE must carry a valid anti-forgery token.
//// A Supervisor login may open only the pages marked [SupervisorAllowed], and is signed out
//// as soon as it is disabled or its hospital agreement ends.
//builder.Services.AddControllersWithViews(o =>
//{
//    o.Filters.Add(new Microsoft.AspNetCore.Mvc.AutoValidateAntiforgeryTokenAttribute());
//    o.Filters.Add<LaudaryMis.Infrastructure.SupervisorAccessFilter>();
//    // A form save that fails on a duplicate goes back to the form with a message
//    o.Filters.Add<LaudaryMis.Infrastructure.DuplicateKeyExceptionFilter>();
//});

//// Any other unhandled error: logged, then the Error page (or JSON for fetch / AJAX)
//builder.Services.AddExceptionHandler<LaudaryMis.Infrastructure.GlobalExceptionHandler>();


//// Authentication
//builder.Services.AddAuthentication(CookieAuthenticationDefaults.AuthenticationScheme)
//    .AddCookie(options =>
//    {
//        options.LoginPath = "/Account/Login";
//        options.AccessDeniedPath = "/Account/Login";

//        options.Cookie.Name = "LaundryMISAuth";

//        options.ExpireTimeSpan = TimeSpan.FromHours(8);

//        options.SlidingExpiration = true;

//        // A Supervisor that opens a Service Provider-only page (bills, invoices ...) goes back to its
//        // dashboard with a message, not to the sign-in page
//        var defaultDenied = options.Events.OnRedirectToAccessDenied;
//        options.Events.OnRedirectToAccessDenied = context =>
//        {
//            if (context.HttpContext.User.IsInRole("Supervisor")
//                && context.Request.Headers["X-Requested-With"] != "XMLHttpRequest")
//            {
//                context.Response.Redirect("/Provider/Dashboard?denied=1");
//                return Task.CompletedTask;
//            }
//            return defaultDenied(context);
//        };
//    });

//builder.Services.AddAuthorization();
//builder.Services.AddAntiforgery(o => o.HeaderName = "RequestVerificationToken");
//builder.Services.AddSingleton<LaudaryMis.Helpers.LoginAttemptTracker>();
//builder.Services.AddSingleton<LaudaryMis.Helpers.PortalCalendar>();

//// Cap request bodies (uploads are validated to 10 MB individually).
//builder.Services.Configure<Microsoft.AspNetCore.Http.Features.FormOptions>(o =>
//    o.MultipartBodyLengthLimit = 12 * 1024 * 1024);
//// DI
//builder.Services.AddScoped<IUserRepository, UserRepository>();
//builder.Services.AddScoped<IUserService, UserService>();

//builder.Services.AddScoped<IProviderRepository, ProviderRepository>();
//builder.Services.AddScoped<IProviderService, ProviderService>();

//builder.Services.AddScoped<IHospitalRepository, HospitalRepository>();
//builder.Services.AddScoped<IHospitalService, HospitalService>();

//// DB
//builder.Services.AddScoped<IDailyService, DailyService>();
//builder.Services.AddScoped<IDailyRepository, DailyRepository>();
//builder.Services.AddScoped<IAgreementRepository, AgreementRepository>();
//builder.Services.AddScoped<IAgreementService, AgreementService>();
//builder.Services.AddScoped<IWPRRepository, WPRRepository>();
//builder.Services.AddScoped<IWPRService, WPRService>();
//builder.Services.AddScoped<IWardRepository, WardRepository>();
//builder.Services.AddScoped<IWardService, WardService>();
//builder.Services.AddScoped<ILocationRepository, LocationRepository>();
//builder.Services.AddScoped<ILocationService, LocationService>();
//builder.Services.AddScoped<IBillRepository, BillRepository>();
//builder.Services.AddScoped<IBillService, BillService>();
//builder.Services.AddScoped<IDisputeRepository, DisputeRepository>();
//builder.Services.AddScoped<IDisputeService, DisputeService>();
//builder.Services.AddScoped<ICmsRepository, CmsRepository>();
//builder.Services.AddScoped<ICmsService, CmsService>();
//builder.Services.AddScoped<IDeliveryRepository, DeliveryRepository>();
//builder.Services.AddScoped<IDeliveryService, DeliveryService>();
//builder.Services.AddScoped<IPickUpRepository, PickUpRepository>();
//builder.Services.AddScoped<IPickUpService, PickUpService>();
//builder.Services.AddScoped<ICommonRepository, CommonRepository>();
//builder.Services.AddScoped<ICommonService, CommonService>();
//builder.Services.AddScoped<IDeliveryChallanRepository, DeliveryChallanRepository>();
//builder.Services.AddScoped<IDeliveryChallanService, DeliveryChallanService>();
//builder.Services.AddScoped<IReportRepository, ReportRepository>();
//builder.Services.AddScoped<IReportService, ReportService>();
//builder.Services.AddScoped<IPaymentRepository, PaymentRepository>();
//builder.Services.AddScoped<IPaymentService, PaymentService>();
//builder.Services.AddScoped<IInvoiceRepository, InvoiceRepository>();
//builder.Services.AddScoped<IInvoiceService, InvoiceService>();
//builder.Services.AddScoped<IWarningLetterRepository, WarningLetterRepository>();
//builder.Services.AddScoped<IWarningLetterService, WarningLetterService>();
//builder.Services.AddScoped<IProviderProfileRepository, ProviderProfileRepository>();
//builder.Services.AddScoped<IProviderProfileService, ProviderProfileService>();
//builder.Services.AddScoped<IActivationCodeRepository, ActivationCodeRepository>();
//builder.Services.AddScoped<IActivationCodeService, ActivationCodeService>();
//builder.Services.AddScoped<ISupervisorRepository, SupervisorRepository>();
//builder.Services.AddScoped<ISupervisorService, SupervisorService>();
//// Mobile / email checks for registrations (plausible, unique, real email domain)
//builder.Services.AddMemoryCache();
//builder.Services.AddSingleton<EmailDomainChecker>();
//builder.Services.AddScoped<IContactService, ContactService>();
//// Owner checks for records opened by id (pickups, deliveries, agreements)
//builder.Services.AddScoped<IAccessGuard, AccessGuard>();
//// 🔥 FIX (IMPORTANT)
//builder.Services.AddScoped<IDbConnection>(sp =>
//{
//    var cs = builder.Configuration.GetConnectionString("DefaultConnection");
//    return new SqlConnection(cs);
//});


//// Configure QuestPDF license
//QuestPDF.Settings.License = LicenseType.Community;  // This is for PDF a 
//var app = builder.Build();

//// Development keeps the detailed error page
//if (!app.Environment.IsDevelopment())
//    app.UseExceptionHandler("/Home/Error");

//app.UseHttpsRedirection();
//app.UseStaticFiles(); 
//RotativaConfiguration.Setup(
//    app.Environment.WebRootPath,
//    "Rotativa");
//app.UseRouting();

//app.UseAuthentication();

//// A CMS whose password the admin generated can do nothing but change it (or sign out)
//app.Use(async (context, next) =>
//{
//    var user = context.User;
//    if (user.Identity?.IsAuthenticated == true
//        && user.FindFirst("MustChangePassword")?.Value == "1")
//    {
//        var path = context.Request.Path;
//        bool allowed = path.StartsWithSegments("/Account/ChangePassword", StringComparison.OrdinalIgnoreCase)
//            || path.StartsWithSegments("/Account/Logout", StringComparison.OrdinalIgnoreCase)
//            || path.StartsWithSegments("/Account/WhoAmI", StringComparison.OrdinalIgnoreCase)
//            || path.StartsWithSegments("/css") || path.StartsWithSegments("/js")
//            || path.StartsWithSegments("/lib") || path.StartsWithSegments("/Images");

//        if (!allowed)
//        {
//            context.Response.Redirect("/Account/ChangePassword");
//            return;
//        }
//    }

//    await next();
//});

//app.UseAuthorization();

//app.MapControllerRoute(
//    name: "default",
//    pattern: "{controller=Home}/{action=Index}/{id?}");


//app.Run();