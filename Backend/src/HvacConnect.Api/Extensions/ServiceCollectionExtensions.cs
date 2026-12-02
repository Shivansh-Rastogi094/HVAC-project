using System.Text.Json.Serialization;
using HvacConnect.Api.Config;
using HvacConnect.Api.Filters;
using HvacConnect.Api.Security;
using HvacConnect.Api.Services;
using HvacConnect.Api.Services.Interfaces;
using HvacConnect.Infrastructure.Data;
using HvacConnect.Infrastructure.Repositories;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Authorization;
using Microsoft.EntityFrameworkCore;
using Microsoft.OpenApi.Models;

namespace HvacConnect.Api.Extensions;

/// <summary>Dependency-injection setup, one method per concern, called from Program.cs.</summary>
public static class ServiceCollectionExtensions
{
    /// <summary>PostgreSQL DbContext (snake_case naming, migrations in the Staging schema) plus repositories / unit of work.</summary>
    public static IServiceCollection AddPersistence(this IServiceCollection services, IConfiguration configuration)
    {
        var connection = configuration.GetConnectionString(DatabaseOptions.ConnectionStringName) ?? DatabaseOptions.FallbackConnectionString;
        services.AddDbContext<HvacDbContext>(o => o.UseNpgsql(connection,
            x => x.MigrationsHistoryTable("__EFMigrationsHistory", HvacDbContext.SchemaName)).UseSnakeCaseNamingConvention());
        services.AddScoped<IUnitOfWork, UnitOfWork>();
        return services;
    }

    /// <summary>Business services (one per area) used by the controllers.</summary>
    public static IServiceCollection AddApplicationServices(this IServiceCollection services)
    {
        services.AddScoped<IAuthService, AuthService>();
        services.AddScoped<IVendorService, VendorService>();
        services.AddScoped<IOnboardingService, OnboardingService>();
        services.AddScoped<ICustomerService, CustomerService>();
        services.AddScoped<ILocationService, LocationService>();
        services.AddScoped<IAssetService, AssetService>();
        services.AddScoped<ITicketService, TicketService>();
        services.AddScoped<ICommentService, CommentService>();
        services.AddScoped<IStaffService, StaffService>();
        services.AddScoped<ITechnicianAvailabilityService, TechnicianAvailabilityService>();
        services.AddScoped<IImportService, ImportService>();
        services.AddScoped<IDuplicateService, DuplicateService>();
        services.AddScoped<IReportingService, ReportingService>();
        return services;
    }

    /// <summary>
    /// JWT bearer authentication (15-minute access tokens, rotating 7-day refresh tokens) and role policies.
    /// Every endpoint requires a valid access token unless it is marked [AllowAnonymous].
    /// </summary>
    public static IServiceCollection AddJwtAuthentication(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtOptions = configuration.GetSection(JwtOptions.SectionName).Get<JwtOptions>() ?? new JwtOptions();
        services.AddSingleton(jwtOptions);
        using (var loggerFactory = LoggerFactory.Create(l => l.AddConsole()))
        {
            var signingKey = JwtTokenService.ResolveSigningKey(jwtOptions, loggerFactory.CreateLogger("HvacConnect.Api.Jwt"));
            services.AddSingleton<IJwtTokenService>(new JwtTokenService(jwtOptions, signingKey));
        }
        services.AddScoped<IRefreshTokenService, RefreshTokenService>();

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme).AddJwtBearer();
        services.AddOptions<JwtBearerOptions>(JwtBearerDefaults.AuthenticationScheme).Configure<IJwtTokenService>((o, tokens) =>
        {
            o.MapInboundClaims = false;
            o.TokenValidationParameters = tokens.ValidationParameters;
        });
        services.AddAuthorization(o =>
        {
            o.FallbackPolicy = new AuthorizationPolicyBuilder().RequireAuthenticatedUser().Build();
            RolePolicies.Register(o);
        });
        return services;
    }

    /// <summary>MVC controllers with the API's JSON conventions and the actor-binding filter.</summary>
    public static IServiceCollection AddApiControllers(this IServiceCollection services)
    {
        services.AddControllers(o =>
            {
                // Ties actingUserId-style request fields to the signed-in user on every protected action.
                o.Filters.Add<ActorBindingFilter>();
                // Services validate request content themselves and return friendly messages, so a missing
                // non-nullable string must not be rejected by MVC before it reaches them.
                o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            })
            .AddJsonOptions(o => o.JsonSerializerOptions.Converters.Add(new JsonStringEnumConverter()))
            .ConfigureApiBehaviorOptions(o =>
            {
                // 401/404 responses stay body-less, as clients expect.
                o.SuppressMapClientErrors = true;
            });
        services.AddCors(o => o.AddDefaultPolicy(p => p.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));
        return services;
    }

    public static IServiceCollection AddSwaggerDocumentation(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();
        services.AddSwaggerGen(o =>
        {
            o.SwaggerDoc("v1", new OpenApiInfo { Title = "HVAC Connect API", Version = "v1" });
            o.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Type = SecuritySchemeType.Http, Scheme = "bearer", BearerFormat = "JWT",
                Description = "Paste the accessToken returned by POST /api/auth/login."
            });
            o.AddSecurityRequirement(new OpenApiSecurityRequirement
            {
                [new OpenApiSecurityScheme { Reference = new OpenApiReference { Type = ReferenceType.SecurityScheme, Id = "Bearer" } }] = []
            });
            var xml = Path.Combine(AppContext.BaseDirectory, "HvacConnect.Api.xml");
            if (File.Exists(xml)) o.IncludeXmlComments(xml);
        });
        return services;
    }
}
