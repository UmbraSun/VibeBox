using Api.Services;
using Api.HealthChecks;
using Api.Hubs;
using Application.Common.Interfaces;
using Application.Common.Settings;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using System.Text;

namespace Api.Extensions;

public static class DependencyInjectionExtensions
{
    public const string CorsPolicyName = "ReactClient";

    /// <summary>Health checks with this tag gate readiness; liveness runs no checks.</summary>
    public const string ReadinessTag = "ready";

    private const string DevelopmentClientOrigin = "http://localhost:5173";

    public static IServiceCollection AddApiServices(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        services.AddControllers();
        services.AddCorsConfig(configuration, environment);
        services.AddRateLimiting();
        services.AddHealthChecks()
            .AddCheck<PostgreSqlHealthCheck>("postgresql", tags: [ReadinessTag])
            .AddCheck<ObjectStorageHealthCheck>("object-storage", tags: [ReadinessTag]);
        services.AddSwagger();
        services.AddAuthorization(configuration);
        services.AddHttpContextAccessor();
        services.AddServices();
        services.AddSignalRConf();

        return services;
    }

    /// <summary>
    /// In production the client is served from the API's own origin through the reverse proxy,
    /// so cross-origin access is needed only for origins listed in <c>Cors:AllowedOrigins</c>.
    /// </summary>
    private static void AddCorsConfig(
        this IServiceCollection services,
        IConfiguration configuration,
        IHostEnvironment environment)
    {
        var origins = configuration
            .GetSection("Cors:AllowedOrigins")
            .Get<string[]>() ?? [];

        if (origins.Length == 0 && environment.IsDevelopment())
        {
            origins = [DevelopmentClientOrigin];
        }

        services.AddCors(options =>
        {
            options.AddPolicy(CorsPolicyName, policy =>
            {
                policy
                    .WithOrigins(origins)
                    .AllowAnyHeader()
                    .AllowAnyMethod()
                    .AllowCredentials();
            });
        });
    }

    private static void AddSwagger(this IServiceCollection services)
    {
        services.AddEndpointsApiExplorer();

        services.AddSwaggerGen(options =>
        {
            options.SwaggerDoc("v1", new OpenApiInfo
            {
                Title = "VibeBox API",
                Version = "v1",
                Description = "VibeBox backend API"
            });

            options.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
            {
                Name = "Authorization",
                Type = SecuritySchemeType.Http,
                Scheme = "bearer",
                BearerFormat = "JWT",
                In = ParameterLocation.Header,
                Description = "Enter the JWT access token."
            });

            options.AddSecurityRequirement(document =>
                new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = []
                });
        });
    }

    private static void AddAuthorization(this IServiceCollection services, IConfiguration configuration)
    {
        var jwtSettings = configuration
            .GetSection(JwtSettings.SectionName)
            .Get<JwtSettings>()
            ?? throw new InvalidOperationException("JWT settings were not configured.");

        // HMAC-SHA256 needs a key of at least 256 bits; fail at startup rather than on the first login.
        if (Encoding.UTF8.GetByteCount(jwtSettings.SecretKey) < 32)
        {
            throw new InvalidOperationException(
                "Jwt:SecretKey must be at least 32 bytes long.");
        }

        services.AddAuthentication(JwtBearerDefaults.AuthenticationScheme)
            .AddJwtBearer(options =>
            {
                options.TokenValidationParameters = new TokenValidationParameters
                {
                    ValidateIssuer = true,
                    ValidIssuer = jwtSettings.Issuer,

                    ValidateAudience = true,
                    ValidAudience = jwtSettings.Audience,

                    ValidateIssuerSigningKey = true,
                    IssuerSigningKey = new SymmetricSecurityKey(
                        Encoding.UTF8.GetBytes(jwtSettings.SecretKey)),

                    ValidateLifetime = true,
                    ClockSkew = TimeSpan.Zero
                };
            });

        services.AddAuthorization();
    }

    private static void AddServices(this IServiceCollection services)
    {
        services.AddScoped<ICurrentUserService, CurrentUserService>();
        services.AddScoped<IUserNotificationPublisher, SignalRNotificationPublisher>();
        services.AddScoped<MessageHubGroupEvictor>();
        services.AddScoped<IRealtimeEventPublisher, SignalRRealtimeEventPublisher>();
        services.AddSingleton<HubConnectionRegistry>();
    }

    private static void AddSignalRConf(this IServiceCollection services)
    {
        services.AddSignalR(options =>
        {
            options.EnableDetailedErrors = true;
            options.MaximumReceiveMessageSize = 1024 * 1024; // 1 MB
        });

        services.AddSingleton<IUserIdProvider, SignalRUserIdProvider>();

        services.PostConfigure<JwtBearerOptions>(
            JwtBearerDefaults.AuthenticationScheme,
            options =>
            {
                var previousHandler = options.Events.OnMessageReceived;

                options.Events.OnMessageReceived = async context =>
                {
                    if (previousHandler is not null)
                        await previousHandler(context);

                    var path = context.Request.Path;

                    if (path.StartsWithSegments("/hubs/messages"))
                    {
                        var accessToken = context.Request.Query["access_token"];

                        if (!string.IsNullOrEmpty(accessToken))
                            context.Token = accessToken;
                    }
                };
            });
    }
}