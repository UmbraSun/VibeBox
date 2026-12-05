using Application.Common.Behaviors;
using Application.Features.Messages.Common;
using Application.Features.Notifications.Common;
using Application.Features.Spaces.Common;
using Application.Features.Users.Common;
using FluentValidation;
using Microsoft.Extensions.DependencyInjection;

namespace Application.Extensions;

public static class DependencyInjectionExtensions
{
    public static IServiceCollection AddApplication(
        this IServiceCollection services)
    {
        var assembly = typeof(DependencyInjectionExtensions).Assembly;

        services.AddMediatR(configuration =>
        {
            configuration.RegisterServicesFromAssembly(assembly);

            configuration.AddOpenBehavior(
                typeof(ValidationBehavior<,>));
        });

        services.AddValidatorsFromAssembly(assembly);

        services.AddScoped<OwnMessageAccessor>();
        services.AddScoped<MessageSendDeduplicator>();
        services.AddScoped<MessageNotificationFactory>();
        services.AddScoped<AuthTokenIssuer>();
        services.AddScoped<SpaceAccessGuard>();

        return services;
    }
}
