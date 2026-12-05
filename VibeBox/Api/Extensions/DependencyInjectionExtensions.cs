using Api.Services;
using Api.HealthChecks;
using Api.Hubs;
using Application.Common.Interfaces;
using Application.Common.Settings;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.StackExchangeRedis;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using StackExchange.Redis;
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
        services.AddSingleton<ShutdownDrain>();
        services.AddHealthChecks()
            .AddCheck<PostgreSqlHealthCheck>("postgresql", tags: [ReadinessTag])
            .AddCheck<ObjectStorageHealthCheck>("object-storage", tags: [ReadinessTag])
            .AddCheck<ShutdownDrain>("shutdown", tags: [ReadinessTag]);
        services.AddSwagger();
        services.AddAuthorization(configuration);
        services.AddHttpContextAccessor();
        services.AddServices();
        services.AddSignalRConf(configuration);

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
        services.AddSingleton<HubGroupEvictionBus>();
    }

    private static void AddSignalRConf(this IServiceCollection services, IConfiguration configuration)
    {
        var signalR = services.AddSignalR(options =>
        {
            options.MaximumReceiveMessageSize = 1024 * 1024; // 1 MB
        });

        // Several API instances share hub events through Redis (SCALING.md, D12). Without a Redis
        // connection string the API runs as a single instance with the in-memory lifetime manager.
        var redisConnectionString = configuration.GetConnectionString("Redis");

        if (!string.IsNullOrWhiteSpace(redisConnectionString))
        {
            var redisOptions = ConfigurationOptions.Parse(redisConnectionString);
            // Start and keep running while Redis is unreachable; the client reconnects in the background.
            redisOptions.AbortOnConnectFail = false;

            // One multiplexer for the backplane, evictions and restore detection.
            services.AddSingleton<IConnectionMultiplexer>(_ => ConnectionMultiplexer.Connect(redisOptions));

            signalR.AddStackExchangeRedis(options =>
                options.Configuration.ChannelPrefix = RedisChannel.Literal("vibebox"));

            services.AddOptions<RedisOptions>()
                .Configure<IConnectionMultiplexer>((options, redis) =>
                    options.ConnectionFactory = _ => Task.FromResult(redis));

            services.AddHostedService<HubGroupEvictionSubscriber>();
            services.AddHostedService<HubResyncOnRedisRestore>();
        }

        // Exception details reach clients only in Development; KeepAliveInterval (15 s) and
        // ClientTimeoutInterval (30 s) keep their defaults, which match the client's settings.
        services.AddOptions<HubOptions>()
            .Configure<IHostEnvironment>((options, environment) =>
                options.EnableDetailedErrors = environment.IsDevelopment());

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