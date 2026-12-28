using HRMS.Application.Attendance;
using HRMS.Application.Attendance.Contracts;
using HRMS.Application.Audit.Contracts;
using HRMS.Application.Common;
using HRMS.Application.Employees;
using HRMS.Application.Employees.Contracts;
using HRMS.Application.Identity;
using HRMS.Application.Identity.Contracts;
using HRMS.Application.LeaveManagement;
using HRMS.Application.Notifications;
using HRMS.Application.Notifications.Contracts;
using HRMS.Application.Organization;
using HRMS.Application.Reporting;
using HRMS.Domain.Audit;
using HRMS.Infrastructure.Attendance;
using HRMS.Infrastructure.Audit;
using HRMS.Infrastructure.Employees;
using HRMS.Infrastructure.Identity;
using HRMS.Infrastructure.LeaveManagement;
using HRMS.Infrastructure.Notifications;
using HRMS.Infrastructure.Organization;
using HRMS.Infrastructure.Persistence;
using HRMS.Infrastructure.Persistence.Interceptors;
using HRMS.Infrastructure.Persistence.Seeding;
using HRMS.Infrastructure.Reporting;

using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace HRMS.Infrastructure;

public static class DependencyInjection
{
    /// <summary>
    /// Registers the database. The host must also register ICurrentUser and IAuditContext
    /// (the Web project does this), because the auditing interceptor needs them.
    /// </summary>
    public static IServiceCollection AddInfrastructure(this IServiceCollection services, IConfiguration configuration)
    {
        var connectionString = configuration.GetConnectionString("Hrms")
            ?? throw new InvalidOperationException("Connection string 'Hrms' is missing from configuration.");

        var timeZoneId = configuration["Hrms:TimeZoneId"]
            ?? throw new InvalidOperationException("Setting 'Hrms:TimeZoneId' is missing from configuration.");

        // Inside the project folder, or anywhere else when the setting is a full path.
        var photoFolder = configuration["Hrms:PhotoFolder"]
            ?? throw new InvalidOperationException("Setting 'Hrms:PhotoFolder' is missing from configuration.");

        var deleteWindowHours = configuration.GetValue<int?>("Hrms:EmployeeDeleteWindowHours")
            ?? throw new InvalidOperationException("Setting 'Hrms:EmployeeDeleteWindowHours' is missing from configuration.");

        var scanMinutes = configuration.GetValue<int?>("Hrms:MissingCheckOutScanMinutes")
            ?? throw new InvalidOperationException("Setting 'Hrms:MissingCheckOutScanMinutes' is missing from configuration.");

        var suspensionScanMinutes = configuration.GetValue<int?>("Hrms:SuspensionEndScanMinutes")
            ?? throw new InvalidOperationException("Setting 'Hrms:SuspensionEndScanMinutes' is missing from configuration.");

        var contractScanMinutes = configuration.GetValue<int?>("Hrms:ContractEndScanMinutes")
            ?? throw new InvalidOperationException("Setting 'Hrms:ContractEndScanMinutes' is missing from configuration.");

        var holidayApi = configuration.GetSection("Hrms:HolidayApi").Get<HolidayApiSettings>()
            ?? throw new InvalidOperationException("Section 'Hrms:HolidayApi' is missing from configuration.");

        services.AddSingleton(TimeProvider.System);
        services.AddSingleton(provider => new CompanyClock(
            provider.GetRequiredService<TimeProvider>(), TimeZoneInfo.FindSystemTimeZoneById(timeZoneId)));
        services.AddSingleton<IExceptionTranslator, ExceptionTranslator>();
        services.AddScoped<IAuditLogger, AuditLogger>();
        services.AddScoped<EmployeeAccess>();
        services.AddScoped<IEmployeeAccess>(provider => provider.GetRequiredService<EmployeeAccess>());
        services.AddScoped<IEmployeeSummaries, EmployeeSummaries>();
        services.AddScoped<IEmployeeDirectory, EmployeeDirectory>();
        services.AddScoped<AssignmentRules>();
        services.AddScoped<IEmployeeService, EmployeeService>();
        services.AddScoped<DepartmentHandover>();
        services.AddScoped<EmployeeChangeSaver>();
        services.AddScoped<IEmployeeAssignments, EmployeeAssignments>();
        services.AddScoped<IEmployeeStatusChanges, EmployeeStatusChanges>();
        services.AddScoped<SuspensionEnds>();
        services.AddSingleton(new SuspensionEndSettings(suspensionScanMinutes));
        services.AddHostedService<SuspensionEndWorker>();
        services.AddScoped<ContractEnds>();
        services.AddSingleton(new ContractEndSettings(contractScanMinutes));
        services.AddHostedService<ContractEndWorker>();
        services.AddSingleton(new EmployeeDeletionSettings(deleteWindowHours));
        services.AddScoped<IEmployeeDeletion, EmployeeDeletion>();
        services.AddScoped<IEmployeePhotos, EmployeePhotos>();
        services.AddSingleton(provider => new PhotoStore(
            Path.Combine(provider.GetRequiredService<IHostEnvironment>().ContentRootPath, photoFolder)));
        services.AddScoped<IDepartmentService, DepartmentService>();
        services.AddScoped<IPositionService, PositionService>();
        services.AddScoped<INotificationSender, NotificationSender>();
        services.AddScoped<IMyNotifications, MyNotifications>();
        services.AddScoped<IMyAttendance, MyAttendance>();
        services.AddScoped<MissingCheckOuts>();
        services.AddScoped<IEmployeeChangeHandler, CheckOutWhenWorkStops>();
        services.AddScoped<CorrectionScope>();
        services.AddScoped<IAttendanceRecords, AttendanceRecords>();
        services.AddScoped<IAttendanceCorrections, AttendanceCorrections>();
        services.AddSingleton(new MissingCheckOutSettings(scanMinutes));
        services.AddHostedService<MissingCheckOutWorker>();
        services.AddScoped<IWorkSettingsService, WorkSettingsService>();
        services.AddScoped<IPublicHolidayService, PublicHolidayService>();
        services.AddSingleton(holidayApi);
        services.AddHttpClient<IHolidaySuggestions, CalendarificHolidays>(client =>
        {
            client.BaseAddress = holidayApi.BaseAddress;
            client.Timeout = TimeSpan.FromSeconds(holidayApi.TimeoutSeconds);
            client.MaxResponseContentBufferSize = 1024 * 1024; // One year of holidays is far smaller.
        });
        services.AddScoped<IWorkCalendar, WorkCalendar>();
        services.AddScoped<ILeaveTypeService, LeaveTypeService>();
        services.AddScoped<ILeaveBalances, LeaveBalances>();
        services.AddScoped<LeaveCalendar>();
        services.AddScoped<LeaveRequestRules>();
        services.AddScoped<LeaveApprovers>();
        services.AddScoped<LeaveNotifications>();
        services.AddScoped<LeaveServiceEnd>();
        services.AddScoped<ILeaveAtServiceEnd>(provider => provider.GetRequiredService<LeaveServiceEnd>());
        services.AddScoped<IEmployeeChangeHandler, LeaveAfterEmployeeChange>();
        services.AddScoped<IEmployeeChangeHandler, LeaveAfterSuspension>();
        services.AddScoped<IHolidayChangeHandler, LeaveAfterHolidayChange>();
        services.AddScoped<ILeaveApprovals, LeaveApprovals>();
        services.AddScoped<IMyLeaveRequests, MyLeaveRequests>();
        services.AddScoped<ILeaveBalanceGeneration, LeaveBalanceGeneration>();
        services.AddScoped<ReportScope>();
        services.AddScoped<AttendanceSummary>();
        services.AddScoped<IDashboard, Dashboard>();
        services.AddScoped<IAuditLogReader, AuditLogReader>();
        services.AddScoped<IEmployeeReports, EmployeeReports>();
        services.AddScoped<IAttendanceReport, AttendanceReports>();
        services.AddScoped<ILeaveReports, LeaveReports>();
        services.AddScoped<AuditingSaveChangesInterceptor>();
        services.AddScoped<BaseData>();
        services.AddScoped<FirstSetup>();

        services.AddDbContext<HrmsDbContext>((serviceProvider, options) => options
            .UseSqlServer(connectionString)
            .AddInterceptors(serviceProvider.GetRequiredService<AuditingSaveChangesInterceptor>()));

        AddIdentity(services);

        return services;
    }

    private static void AddIdentity(IServiceCollection services)
    {
        services
            .AddIdentity<ApplicationUser, IdentityRole>(options =>
            {
                options.User.RequireUniqueEmail = true;

                // Default rules (upper, lower, digit, symbol) with a longer minimum length.
                options.Password.RequiredLength = 8;

                // Lock the account for 15 minutes after 5 wrong passwords in a row.
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
                options.Lockout.AllowedForNewUsers = true;

                // Accounts are created by the Admin, so there is no email confirmation step.
                options.SignIn.RequireConfirmedAccount = false;
            })
            .AddEntityFrameworkStores<HrmsDbContext>()
            .AddClaimsPrincipalFactory<ApplicationUserClaimsFactory>()
            .AddSignInManager<ApplicationSignInManager>()
            .AddDefaultTokenProviders();

        // How long someone who was suspended, disabled or given another role can keep working with the old cookie.
        services.Configure<SecurityStampValidatorOptions>(options => options.ValidationInterval = TimeSpan.FromMinutes(5));

        services.AddScoped<IAccountService, AccountService>();
        services.AddScoped<IUserAccounts, UserAccounts.UserAccounts>();
        services.AddScoped<IUserDirectory, UserAccounts.UserDirectory>();

        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.HttpOnly = true; // JavaScript cannot read the cookie.
            options.Cookie.SecurePolicy = CookieSecurePolicy.Always; // Sent over HTTPS only.
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.ExpireTimeSpan = TimeSpan.FromHours(8); // One working day.
            options.SlidingExpiration = true;
            options.LoginPath = "/Account/Login";

            // Answer with a real 403 instead of a redirect; the error page explains it to the user.
            options.Events.OnRedirectToAccessDenied = async context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                await RecordAccessDeniedAsync(context.HttpContext);
            };
        });
    }

    private static Task RecordAccessDeniedAsync(HttpContext context)
    {
        var path = context.Request.Path.ToString();
        var services = context.RequestServices;

        return services.GetRequiredService<IAuditLogger>().RecordAsync(
            "Auth.AccessDenied",
            "Page",
            path.Length <= AuditLog.EntityIdMaxLength ? path : path[..AuditLog.EntityIdMaxLength],
            services.GetRequiredService<ICurrentUser>().UserId,
            AuditOutcome.Failure,
            cancellationToken: context.RequestAborted);
    }
}
