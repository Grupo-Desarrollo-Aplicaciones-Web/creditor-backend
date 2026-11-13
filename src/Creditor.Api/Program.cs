using System.Globalization;
using System.Reflection;
using System.Text;
using System.Threading.RateLimiting;
using Creditor.Api.Errors;
using Creditor.Api.Documentation;
using Creditor.Api.Security;
using Creditor.Application.AccountsPayable;
using Creditor.Application.Attachments;
using Creditor.Application.Common;
using Creditor.Application.ExchangeRates;
using Creditor.Application.Identity;
using Creditor.Application.Loans;
using Creditor.Application.Treasury;
using Creditor.Domain.Identity;
using Creditor.Infrastructure;
using Creditor.Infrastructure.AccountsPayable;
using Creditor.Infrastructure.Attachments;
using Creditor.Infrastructure.ExchangeRates;
using Creditor.Infrastructure.Identity;
using Creditor.Infrastructure.Loans;
using Creditor.Infrastructure.Persistence;
using Creditor.Infrastructure.Treasury;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Localization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.RateLimiting;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi.Models;
using Scalar.AspNetCore;

var builder = WebApplication.CreateBuilder(args);
if (builder.Environment.IsDevelopment())
    builder.Configuration.AddJsonFile("appsettings.Local.json", optional: true, reloadOnChange: false);
builder.Configuration.AddEnvironmentVariables();
builder.WebHost.ConfigureKestrel(options => options.Limits.MaxRequestBodySize = 3_145_728);
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddScoped<IClock, BusinessClock>();
builder.Services.AddHttpContextAccessor();
builder.Services.AddScoped<ICurrentUser, CurrentUser>();
builder.Services.AddScoped<IIdentityService, IdentityService>();
builder.Services.AddScoped<ITokenIssuer, JwtTokenIssuer>();
builder.Services.AddScoped<IAccountsPayableService, AccountsPayableService>();
builder.Services.AddScoped<IAccountsPayableRepository, EfAccountsPayableRepository>();
builder.Services.AddScoped<IAccountsPayableQueries, AccountsPayableQueries>();
builder.Services.AddScoped<ITreasuryService, TreasuryService>();
builder.Services.AddScoped<ITreasuryRepository, EfTreasuryRepository>();
builder.Services.AddScoped<ILoanRepository, EfLoanRepository>();
builder.Services.AddScoped<LoanService>();
builder.Services.AddOptions<StorageOptions>().BindConfiguration(StorageOptions.SectionName)
    .ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddScoped<IAttachmentService, AttachmentService>();

builder.Services.AddDbContext<CreditorDbContext>((services, options) =>
{
    var configuration = services.GetRequiredService<IConfiguration>();
    var connection = configuration.GetConnectionString("Creditor")
        ?? throw new InvalidOperationException("Configure ConnectionStrings:Creditor. See scripts/Initialize-Local.ps1.");
    switch (configuration["Database:Provider"])
    {
        case "Sqlite":
            if (!(builder.Environment.IsDevelopment() || builder.Environment.IsEnvironment("Testing")))
                throw new InvalidOperationException("SQLite is only supported for local development and tests.");
            options.UseSqlite(connection);
            break;
        case "MySql":
            options.UseMySql(connection, new MySqlServerVersion(new Version(8, 4, 0)),
                mysql => mysql.MigrationsAssembly("Creditor.Migrations.MySql"));
            break;
        case "Postgres":
            options.UseNpgsql(connection, postgres => postgres.MigrationsAssembly("Creditor.Api"));
            break;
        default: throw new InvalidOperationException("Database:Provider must be MySql, Postgres or Sqlite.");
    }
});
builder.Services.AddIdentityCore<ApplicationUser>(options =>
{
    options.User.RequireUniqueEmail = true;
    options.Password.RequiredLength = 12;
    options.Password.RequireUppercase = true;
    options.Password.RequireLowercase = true;
    options.Password.RequireDigit = true;
    options.Password.RequireNonAlphanumeric = true;
    options.Lockout.MaxFailedAccessAttempts = 5;
    options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    options.Lockout.AllowedForNewUsers = true;
}).AddRoles<IdentityRole<Guid>>().AddEntityFrameworkStores<CreditorDbContext>();

builder.Services.AddOptions<JwtOptions>().BindConfiguration("Jwt").ValidateDataAnnotations().ValidateOnStart();
builder.Services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
builder.Services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme)
    .Configure<IOptions<JwtOptions>>((options, configured) =>
    {
        var settings = configured.Value;
        options.MapInboundClaims = false;
        options.TokenValidationParameters = new TokenValidationParameters
        {
            ValidateIssuer = true, ValidIssuer = settings.Issuer,
            ValidateAudience = true, ValidAudience = settings.Audience,
            ValidateLifetime = true, RequireExpirationTime = true,
            ValidateIssuerSigningKey = true, RequireSignedTokens = true,
            IssuerSigningKey = new SymmetricSecurityKey(Encoding.UTF8.GetBytes(settings.SigningKey)),
            ValidAlgorithms = [SecurityAlgorithms.HmacSha256],
            ClockSkew = TimeSpan.FromSeconds(10), NameClaimType = "sub", RoleClaimType = "role"
        };
        options.Events = new JwtBearerEvents
        {
            OnChallenge = context =>
            {
                context.HandleResponse();
                context.Response.Headers.WWWAuthenticate = "Bearer";
                return ApiProblem.WriteAsync(context.HttpContext, 401, "unauthorized");
            },
            OnForbidden = context => ApiProblem.WriteAsync(context.HttpContext, 403, "forbidden")
        };
    });
builder.Services.AddAuthorization(options =>
    options.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build());

builder.Services.AddCors(options => options.AddPolicy("frontend", policy =>
{
    var origins = builder.Configuration.GetSection("Cors:AllowedOrigins").Get<string[]>() ?? [];
    if (origins.Any(origin => !Uri.TryCreate(origin, UriKind.Absolute, out var uri)
        || uri.Scheme is not ("https" or "http") || uri.AbsolutePath != "/" || origin.Contains('*')))
        throw new InvalidOperationException("Cors:AllowedOrigins must contain exact HTTP(S) origins.");
    if (origins.Length > 0) policy.WithOrigins(origins).AllowAnyHeader().AllowAnyMethod();
}));
builder.Services.AddRateLimiter(options =>
{
    options.RejectionStatusCode = 429;
    options.OnRejected = (context, _) => new ValueTask(ApiProblem.WriteAsync(context.HttpContext, 429, "rate_limited"));
    options.AddPolicy("authentication", context => RateLimitPartition.GetFixedWindowLimiter(
        context.Connection.RemoteIpAddress?.ToString() ?? "unknown", _ => new FixedWindowRateLimiterOptions
        {
            PermitLimit = builder.Environment.IsEnvironment("Testing") ? 10000 : 20,
            Window = TimeSpan.FromMinutes(1), QueueLimit = 0
        }));
});
builder.Services.Configure<RequestLocalizationOptions>(options =>
{
    var cultures = new[] { new CultureInfo("en-US"), new CultureInfo("es-419"), new CultureInfo("es") };
    options.DefaultRequestCulture = new RequestCulture("en-US");
    options.SupportedCultures = cultures;
    options.SupportedUICultures = cultures;
    options.ApplyCurrentCultureToResponseHeaders = true;
    options.RequestCultureProviders = [new AcceptLanguageHeaderRequestCultureProvider()];
});
builder.Services.AddControllers().ConfigureApiBehaviorOptions(options =>
{
    options.InvalidModelStateResponseFactory = context =>
    {
        var fields = context.ModelState.Where(x => x.Value?.Errors.Count > 0)
            .ToDictionary(x => x.Key, x => new[] { "A valid value is required." });
        return new BadRequestObjectResult(ApiProblem.Create(context.HttpContext, 400, "validation_failed", fields))
        { ContentTypes = { "application/problem+json" } };
    };
});
builder.Services.AddMemoryCache();
builder.Services.AddOptions<ExchangeRateOptions>().BindConfiguration(ExchangeRateOptions.SectionName)
    .ValidateDataAnnotations().Validate(options => ExchangeRateOptions.IsValidBaseUrl(options.BaseUrl),
        "The BCRP base URL must be its official HTTPS origin.").ValidateOnStart();
builder.Services.AddHttpClient<IExchangeRateService, BcrpExchangeRateService>((services, client) =>
{
    client.BaseAddress = new Uri(services.GetRequiredService<IOptions<ExchangeRateOptions>>().Value.BaseUrl);
    client.Timeout = TimeSpan.FromSeconds(5);
    client.MaxResponseContentBufferSize = 1_048_576;
});
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(options =>
{
    options.OperationFilter<SwaggerAuthorizationFilter>();
    options.SchemaFilter<FinancialSchemaFilter>();
    options.SchemaFilter<TreasurySchemaFilter>();
    options.SchemaFilter<LoanSchemaFilter>();
    options.SwaggerDoc("v1", new OpenApiInfo
    {
        Title = "CREDITOR API", Version = "v1",
        Description = "Business-scoped accounts payable, abonos, agreed monthly loan schedules and manual treasury. MySQL-backed local AV2 increment.",
        Contact = new OpenApiContact { Name = "Miguel Angel Egocheaga Suyo" }
    });
    options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
    { Name = "Authorization", Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT", In = ParameterLocation.Header });
    var xml = Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(xml)) options.IncludeXmlComments(xml);
});

var app = builder.Build();
if (app.Configuration.GetValue<bool>("Database:MigrateOnStartup") || args.Contains("--migrate-only"))
    await DatabaseInitializer.InitializeAsync(app.Services);
if (args.Contains("--migrate-only")) return;

app.UseRequestLocalization();
app.UseMiddleware<ApiExceptionMiddleware>();
app.Use(async (context, next) =>
{
    context.Response.Headers.XContentTypeOptions = "nosniff";
    if (context.Request.Path.StartsWithSegments("/api/v1/auth")) context.Response.Headers.CacheControl = "no-store";
    await next(context);
});
if (!(app.Environment.IsDevelopment() || app.Environment.IsEnvironment("Testing"))) app.UseHttpsRedirection();
app.UseSwagger();
app.MapScalarApiReference(options => options
    .WithTitle("CREDITOR API")
    .WithOpenApiRoutePattern("/swagger/{documentName}/swagger.json")
    .DisableAgent()).AllowAnonymous();
app.UseRouting();
app.UseCors("frontend");
app.UseAuthentication();
app.UseAuthorization();
app.UseRateLimiter();
app.UseStatusCodePages(async context =>
{
    var status = context.HttpContext.Response.StatusCode;
    await ApiProblem.WriteAsync(context.HttpContext, status, status == 404 ? "not_found" : "validation_failed");
});
app.MapGet("/health/live", () => Results.Ok(new { status = "healthy" })).AllowAnonymous();
app.MapGet("/health/ready", async (CreditorDbContext db, CancellationToken cancellationToken) =>
{
    try
    {
        if (!await db.Database.CanConnectAsync(cancellationToken)) return Results.StatusCode(503);
        _ = await db.Businesses.AsNoTracking().AnyAsync(cancellationToken);
        _ = await db.CashAccounts.AsNoTracking().AnyAsync(cancellationToken);
        _ = await db.CashMovements.AsNoTracking().AnyAsync(cancellationToken);
        _ = await db.FundAllocations.AsNoTracking().AnyAsync(cancellationToken);
        _ = await db.CashOperations.AsNoTracking().AnyAsync(cancellationToken);
        _ = await db.TreasuryParties.AsNoTracking().AnyAsync(cancellationToken);
        _ = await db.TreasuryProjects.AsNoTracking().AnyAsync(cancellationToken);
        _ = await db.Loans.AsNoTracking().AnyAsync(cancellationToken);
        _ = await db.LoanInstallments.AsNoTracking().AnyAsync(cancellationToken);
        if (!db.Database.IsSqlite() && (await db.Database.GetPendingMigrationsAsync(cancellationToken)).Any())
            return Results.StatusCode(503);
        return Results.Ok(new { status = "ready" });
    }
    catch (Exception) when (!cancellationToken.IsCancellationRequested) { return Results.StatusCode(503); }
}).AllowAnonymous();
app.MapControllers();
app.Run();

public partial class Program;
