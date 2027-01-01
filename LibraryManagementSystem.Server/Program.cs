using System.Text;
using System.Threading.RateLimiting;
using FluentValidation;
using LibraryManagementSystem.Server.Data;
using LibraryManagementSystem.Server.Filters;
using LibraryManagementSystem.Server.Health;
using LibraryManagementSystem.Server.Hubs;
using LibraryManagementSystem.Server.Logging;
using LibraryManagementSystem.Server.Repositories;
using LibraryManagementSystem.Server.Security;
using LibraryManagementSystem.Server.Services.Announcements;
using LibraryManagementSystem.Server.Services.Announcements.Interfaces;
using LibraryManagementSystem.Server.Services.Audit;
using LibraryManagementSystem.Server.Services.Audit.Interfaces;
using LibraryManagementSystem.Server.Services.Auth;
using LibraryManagementSystem.Server.Services.Auth.Interfaces;
using LibraryManagementSystem.Server.Services.Authors;
using LibraryManagementSystem.Server.Services.Authors.Interfaces;
using LibraryManagementSystem.Server.Services.BookReservations;
using LibraryManagementSystem.Server.Services.BookReservations.Interfaces;
using LibraryManagementSystem.Server.Services.Books;
using LibraryManagementSystem.Server.Services.Books.Interfaces;
using LibraryManagementSystem.Server.Services.Borrowings;
using LibraryManagementSystem.Server.Services.Borrowings.Interfaces;
using LibraryManagementSystem.Server.Services.Dashboard;
using LibraryManagementSystem.Server.Services.Dashboard.Interfaces;
using LibraryManagementSystem.Server.Services.Clock;
using LibraryManagementSystem.Server.Services.Clock.Interfaces;
using LibraryManagementSystem.Server.Services.Contacts;
using LibraryManagementSystem.Server.Services.Contacts.Interfaces;
using LibraryManagementSystem.Server.Services.Email;
using LibraryManagementSystem.Server.Services.Email.Interfaces;
using LibraryManagementSystem.Server.Services.Exports;
using LibraryManagementSystem.Server.Services.Exports.Interfaces;
using LibraryManagementSystem.Server.Services.Floors;
using LibraryManagementSystem.Server.Services.Floors.Interfaces;
using LibraryManagementSystem.Server.Services.Genres;
using LibraryManagementSystem.Server.Services.Genres.Interfaces;
using LibraryManagementSystem.Server.Services.Languages;
using LibraryManagementSystem.Server.Services.Languages.Interfaces;
using LibraryManagementSystem.Server.Services.News;
using LibraryManagementSystem.Server.Services.News.Interfaces;
using LibraryManagementSystem.Server.Services.Penalties;
using LibraryManagementSystem.Server.Services.Penalties.Interfaces;
using LibraryManagementSystem.Server.Services.Notifications;
using LibraryManagementSystem.Server.Services.Notifications.Interfaces;
using LibraryManagementSystem.Server.Services.Reservations;
using LibraryManagementSystem.Server.Services.Reservations.Interfaces;
using LibraryManagementSystem.Server.Services.Roles;
using LibraryManagementSystem.Server.Services.Roles.Interfaces;
using LibraryManagementSystem.Server.Services.Rows;
using LibraryManagementSystem.Server.Services.Rows.Interfaces;
using LibraryManagementSystem.Server.Services.Sections;
using LibraryManagementSystem.Server.Services.Sections.Interfaces;
using LibraryManagementSystem.Server.Services.Shelves;
using LibraryManagementSystem.Server.Services.Shelves.Interfaces;
using LibraryManagementSystem.Server.Settings;
using LibraryManagementSystem.Server.Versioning;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Serilog;

// Before the host exists: JSON lines unless this is a development run (see ConsoleLogging).
Log.Logger = new LoggerConfiguration()
    .WriteToConsole(json: !string.Equals(Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT"), "Development", StringComparison.OrdinalIgnoreCase))
    .CreateBootstrapLogger();

try
{
    // Local settings such as the database connection string; must run before the configuration is read.
    DotEnvFile.Load(Path.Combine(Directory.GetCurrentDirectory(), ".env"));

    var builder = WebApplication.CreateBuilder(args);

    builder.AddApiLogging();

    // Add services to the container.

    builder.Services.AddControllers(options => options.Filters.Add<ValidationFilter>());
    // Every controller is served under /api/v1 (see ApiVersioning).
    builder.Services.AddUrlApiVersioning();
    // Error bodies carry the request's id, so a user can quote it and it can be found in the logs.
    builder.Services.AddProblemDetails(options =>
        options.CustomizeProblemDetails = context => context.ProblemDetails.Extensions["requestId"] = context.HttpContext.TraceIdentifier);
    builder.Services.AddApiHealthChecks();
    builder.Services.AddOptions<DatabaseKeepAliveSettings>()
        .BindConfiguration(DatabaseKeepAliveSettings.SectionName)
        .Validate(settings => settings.Seconds is 0 or (>= 30 and <= 3600), "DatabaseKeepAlive:Seconds must be 0 (off) or 30 to 3600.")
        .ValidateOnStart();
    builder.Services.AddHostedService<DatabaseKeepAliveService>();
    builder.Services.AddExceptionHandler<UniqueConstraintExceptionHandler>();
    builder.Services.AddExceptionHandler<ConflictExceptionHandler>();
    builder.Services.AddExceptionHandler<IdentityExceptionHandler>();
    builder.Services.AddHttpContextAccessor();

    // Entity Framework Core + Identity
    builder.Services.AddSingleton<AuditSaveChangesInterceptor>();
    builder.Services.AddDbContext<ApplicationDbContext>((services, options) =>
        options
            .UseNpgsql(
                // Accepts the postgresql:// address a hosted database shows, too.
                PostgresConnectionString.Normalize(
                    builder.Configuration.GetConnectionString("DefaultConnection")
                        ?? throw new InvalidOperationException("Connection string 'DefaultConnection' not found.")),
                // A hosted database can drop a connection, or still be waking up (Neon pauses when idle).
                npgsql => npgsql.EnableRetryOnFailure())
            .AddInterceptors(services.GetRequiredService<AuditSaveChangesInterceptor>()));

    builder.Services
        .AddIdentityCore<ApplicationUser>(options =>
        {
            options.User.RequireUniqueEmail = true;
            options.Password.RequiredLength = 8;
            options.Lockout.MaxFailedAccessAttempts = 5;
            options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
        })
        .AddRoles<IdentityRole>()
        .AddEntityFrameworkStores<ApplicationDbContext>()
        .AddDefaultTokenProviders();

    // JWT authentication
    builder.Services.AddOptions<JwtSettings>()
        .BindConfiguration(JwtSettings.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();

    builder.Services
        .AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
        .AddJwtBearer();

    builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
        .Configure<IOptions<JwtSettings>>((options, jwt) =>
        {
            options.TokenValidationParameters = new TokenValidationParameters
            {
                ValidateIssuer = true,
                ValidIssuer = jwt.Value.Issuer,
                ValidateAudience = true,
                ValidAudience = jwt.Value.Audience,
                ValidateIssuerSigningKey = true,
                IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(jwt.Value.SigningKey)),
                ValidateLifetime = true,
                ClockSkew = TimeSpan.FromMinutes(1)
            };

            // The website sends its access token as a cookie, on ordinary requests and on the SignalR connection alike.
            // Other clients may still send an Authorization header, which wins.
            options.Events = new JwtBearerEvents
            {
                // A signed token is not enough: its session must not have been revoked (sign-out, "sign out other
                // devices", token reuse). Tokens issued before sessions existed have no session claim and pass until they expire.
                OnTokenValidated = async context =>
                {
                    var claim = context.Principal?.FindFirst(SessionClaim.Name)?.Value;
                    if (claim is null)
                    {
                        return;
                    }

                    var sessions = context.HttpContext.RequestServices.GetRequiredService<ISessionService>();
                    if (!Guid.TryParse(claim, out var sessionId) || !await sessions.IsActiveAsync(sessionId, context.HttpContext.RequestAborted))
                    {
                        context.Fail("The session has ended.");
                    }
                },

                OnMessageReceived = context =>
                {
                    if (string.IsNullOrEmpty(context.Request.Headers.Authorization))
                    {
                        context.Token = context.Request.Cookies[SessionCookies.Access];
                    }

                    return Task.CompletedTask;
                }
            };
        });

    // Social sign-in: Firebase proves who the person is, this app keeps the account. Off while Firebase:ProjectId is empty.
    builder.Services.AddOptions<FirebaseSettings>().BindConfiguration(FirebaseSettings.SectionName);
    builder.Services.AddSingleton<IFirebaseTokenValidator>(services =>
        new FirebaseTokenValidator(services.GetRequiredService<IOptions<FirebaseSettings>>().Value.ProjectId));
    builder.Services.AddScoped<IExternalSignInService, ExternalSignInService>();
    // Deactivated accounts are removed from Firebase too, which needs Firebase:ServiceAccount.
    builder.Services.AddSingleton<IFirebaseUsers>(services =>
        new FirebaseUsers(services.GetRequiredService<IOptions<FirebaseSettings>>().Value));
    builder.Services.AddScoped<IAccountDeactivationService, AccountDeactivationService>();

    builder.Services.AddSingleton<ITokenService, TokenService>();
    builder.Services.AddScoped<ISessionService, SessionService>();
    builder.Services.AddScoped<ITwoFactorService, TwoFactorService>();

    // Email goes out through SMTP when Email:Host is set; otherwise it is only logged.
    builder.Services.AddOptions<EmailSettings>()
        .BindConfiguration(EmailSettings.SectionName)
        .Validate(settings => !settings.IsConfigured || !string.IsNullOrWhiteSpace(settings.FromAddress),
            "Email:FromAddress is required when Email:Host is set.")
        .ValidateOnStart();
    builder.Services.AddSingleton<IEmailSender>(services =>
        services.GetRequiredService<IOptions<EmailSettings>>().Value.IsConfigured
            ? ActivatorUtilities.CreateInstance<SmtpEmailSender>(services)
            : ActivatorUtilities.CreateInstance<LogEmailSender>(services));
    builder.Services.AddSingleton<EmailQueue>();
    builder.Services.AddSingleton<IEmailQueue>(services => services.GetRequiredService<EmailQueue>());
    builder.Services.AddHostedService(services => services.GetRequiredService<EmailQueue>());

    // Password-reset links are signed with these keys. Kept in the database, they survive the restarts and redeploys
    // that would otherwise throw them away along with the container.
    builder.Services.AddDataProtection()
        .SetApplicationName("LibraryManagementSystem")
        .PersistKeysToDbContext<ApplicationDbContext>();

    // Forgot password: a one-time link by email.
    builder.Services.AddOptions<PasswordResetSettings>()
        .BindConfiguration(PasswordResetSettings.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();
    builder.Services.AddOptions<DataProtectionTokenProviderOptions>()
        .Configure<IOptions<PasswordResetSettings>>((options, reset) =>
            options.TokenLifespan = TimeSpan.FromMinutes(reset.Value.TokenLifetimeMinutes));
    builder.Services.AddMemoryCache();
    builder.Services.AddScoped<IPasswordResetService, PasswordResetService>();

    // Generic repository + unit of work (both share the request-scoped DbContext).
    builder.Services.AddScoped(typeof(IRepository<>), typeof(Repository<>));
    builder.Services.AddScoped<IUnitOfWork, UnitOfWork>();

    // Domain services: each one runs its CRUD through the unit of work.
    builder.Services.AddScoped<IBookService, BookService>();
    // Book export: the factory is handed every registered exporter and picks one by format.
    builder.Services.AddSingleton<IBookExporter, CsvBookExporter>();
    builder.Services.AddSingleton<IBookExporter, PdfBookExporter>();
    builder.Services.AddSingleton<IBookExporterFactory, BookExporterFactory>();
    builder.Services.AddScoped<IGenreService, GenreService>();
    builder.Services.AddScoped<IGenrePopularityService, GenrePopularityService>();
    builder.Services.AddScoped<IAuthorService, AuthorService>();
    builder.Services.AddScoped<ILanguageService, LanguageService>();
    builder.Services.AddScoped<IFloorService, FloorService>();
    builder.Services.AddScoped<IShelfService, ShelfService>();
    builder.Services.AddScoped<IAnnouncementService, AnnouncementService>();
    builder.Services.AddScoped<IContactService, ContactService>();
    builder.Services.AddScoped<INewsService, NewsService>();
    builder.Services.AddScoped<IFaqService, FaqService>();
    builder.Services.AddSingleton<INewsImageStore, NewsImageStore>();
    builder.Services.AddScoped<IRowService, RowService>();
    builder.Services.AddScoped<ISectionService, SectionService>();
    builder.Services.AddScoped<IRoleService, RoleService>();
    builder.Services.AddScoped<IUserRoleService, UserRoleService>();
    builder.Services.AddScoped<IAuditService, AuditService>();
    builder.Services.AddScoped<IClockService, ClockService>();

    // Borrowing: loans, plus a SignalR hub and a background monitor that push overdue penalties in real time.
    builder.Services.AddOptions<BorrowingSettings>()
        .BindConfiguration(BorrowingSettings.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();
    builder.Services.AddSignalR();
    builder.Services.AddSingleton<IHubConnections, HubConnections>();
    builder.Services.AddScoped<IBorrowingService, BorrowingService>();
    builder.Services.AddScoped<IPenaltyFeeService, PenaltyFeeService>();
    builder.Services.AddScoped<IRegistrationEmailCheck, RegistrationEmailCheck>();
    builder.Services.AddScoped<ILoanInsightsService, LoanInsightsService>();
    builder.Services.AddScoped<IDashboardService, DashboardService>();
    builder.Services.AddScoped<IBookReservationService, BookReservationService>();
    builder.Services.AddSingleton<IBorrowingNotifier, SignalRBorrowingNotifier>();
    builder.Services.AddHostedService<OverdueBorrowingMonitor>();

    // Due-books reminders: a daily job that writes in-app notifications for students.
    builder.Services.AddOptions<ReminderSettings>()
        .BindConfiguration(ReminderSettings.SectionName)
        .ValidateDataAnnotations()
        .Validate(settings =>
        {
            try
            {
                settings.ResolveTimeZone();
                return true;
            }
            catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
            {
                return false;
            }
        }, "Reminders:TimeZoneId is not a known time zone.")
        .ValidateOnStart();
    builder.Services.AddScoped<INotificationService, NotificationService>();

    // Tables: students file reservation requests, librarians approve or reject them.
    builder.Services.AddScoped<IStudyTableService, StudyTableService>();
    builder.Services.AddScoped<ITableReservationService, TableReservationService>();
    builder.Services.AddScoped<IRoomReservationService, RoomReservationService>();
    builder.Services.AddHostedService<DueRemindersJob>();

    builder.Services.AddAuthorization();

    // Behind a proxy (see DEPLOY.md) the visitor's address and scheme arrive in forwarded headers.
    builder.Services.AddOptions<ReverseProxySettings>()
        .BindConfiguration(ReverseProxySettings.SectionName)
        .ValidateDataAnnotations()
        .ValidateOnStart();
    builder.Services.AddOptions<ForwardedHeadersOptions>()
        .Configure<IOptions<ReverseProxySettings>>((options, proxy) => proxy.Value.Apply(options));

    // Rate limiting: a global per-client cap, plus a stricter "auth" policy for sign-in, registration and password endpoints.
    builder.Services.AddRateLimiter(options =>
    {
        static string ClientKey(HttpContext context) =>
            context.Connection.RemoteIpAddress?.ToString() ?? "unknown";

        options.RejectionStatusCode = StatusCodes.Status429TooManyRequests;

        options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
            RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 100,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));

        options.AddPolicy(RateLimitPolicies.Auth, context =>
            RateLimitPartition.GetFixedWindowLimiter(ClientKey(context), _ => new FixedWindowRateLimiterOptions
            {
                PermitLimit = 10,
                Window = TimeSpan.FromMinutes(1),
                QueueLimit = 0
            }));
    });

    // FluentValidation: registers every public AbstractValidator<T> in this assembly.
    builder.Services.AddValidatorsFromAssemblyContaining<Program>();

    // Tells browsers to use HTTPS only for this address, for a year (see UseHsts below).
    builder.Services.AddHsts(options => options.MaxAge = TimeSpan.FromDays(365));

    var app = builder.Build();

    // Needs the latest migration applied (dotnet ef database update).
    await IdentitySeeder.SeedAsync(app.Services, app.Configuration);

    // Development sample data: 150 shelved books. Opt in with "Seed": { "SampleCatalogue": true }.
    if (app.Configuration.GetValue<bool>("Seed:SampleCatalogue"))
    {
        await CatalogueSeeder.SeedAsync(app.Services);
    }

    // First, so that logging, the HTTPS redirect and rate limiting all see the visitor rather than the proxy.
    if (app.Services.GetRequiredService<IOptions<ReverseProxySettings>>().Value.IsEnabled)
    {
        app.UseForwardedHeaders();
        app.Use((context, next) =>
        {
            // Shown only at Debug level; used to check ReverseProxy:Hops after deploying.
            app.Logger.LogDebug("Client address {ClientAddress}; unread X-Forwarded-For: {Unread}",
                context.Connection.RemoteIpAddress, context.Request.Headers["X-Forwarded-For"].ToString());
            return next(context);
        });
    }

    // Before anything that answers, so that pages, files, API answers and errors all carry them.
    app.UseSecurityHeaders();
    if (!app.Environment.IsDevelopment())
    {
        app.UseHsts();
    }

    app.UseMiddleware<RequestIdMiddleware>();

    app.UseExceptionHandler();

    app.UseSerilogRequestLogging(options =>
    {
        options.GetLevel = ConsoleLogging.RequestLevel;
        options.EnrichDiagnosticContext = ConsoleLogging.EnrichRequest;
    });

    // Routing is placed by hand so that an unversioned address is rewritten before an endpoint is chosen.
    app.UseUnversionedApiAsV1();
    app.UseRouting();

    app.UseDefaultFiles();
    app.MapStaticAssets();

    // Configure the HTTP request pipeline.
    if (app.Environment.IsDevelopment())
    {
        // One document for each API version: /openapi/v1.json.
        app.MapOpenApi().WithDocumentPerVersion();
    }

    app.UseHttpsRedirection();

    app.UseRateLimiter();

    app.UseAuthentication();
    app.UseAuthorization();

    app.MapControllers();
    app.MapApiHealthChecks();
    app.MapHub<BorrowingHub>(BorrowingHub.Path);

    app.MapUnknownApiAsNotFound();
    app.MapFallbackToFile("/index.html");

    app.Run();
}
catch (Exception ex) when (ex is not HostAbortedException)
{
    Log.Fatal(ex, "Host terminated unexpectedly");
}
finally
{
    Log.CloseAndFlush();
}
