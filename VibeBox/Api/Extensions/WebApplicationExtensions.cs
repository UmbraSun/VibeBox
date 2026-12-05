using Api.HealthChecks;
using Api.Hubs;
using Infrastructure.Persistence;
using Microsoft.AspNetCore.Diagnostics.HealthChecks;
using Microsoft.EntityFrameworkCore;

namespace Api.Extensions;

public static class WebApplicationExtensions
{
    public static WebApplication ConfigurePipeline(
        this WebApplication app)
    {
        app.UseExceptionHandling();

        // In production TLS terminates at the reverse proxy, which also redirects HTTP to HTTPS.
        if (app.Environment.IsDevelopment())
        {
            app.UseSwagger();
            app.UseSwaggerUI();
            app.UseHttpsRedirection();
        }

        app.UseCors(DependencyInjectionExtensions.CorsPolicyName);

        app.UseAuthentication();
        app.UseRateLimiter();
        app.UseAuthorization();

        app.MapControllers();
        // Stateful reconnect replays messages buffered during a short drop (SCALING.md, D8).
        app.MapHub<MessageHub>("/hubs/messages", options => options.AllowStatefulReconnects = true);

        // MapHub creates SignalR's connection manager, which closes all connections when the host starts
        // stopping. Stopping callbacks run in reverse order, so the drain registered after it runs first.
        app.Lifetime.ApplicationStopping.Register(app.Services.GetRequiredService<ShutdownDrain>().Drain);

        app.MapHealthChecks("/health/live", new HealthCheckOptions
        {
            Predicate = _ => false
        });

        app.MapHealthChecks("/health/ready", new HealthCheckOptions
        {
            Predicate = registration =>
                registration.Tags.Contains(DependencyInjectionExtensions.ReadinessTag)
        });

        return app;
    }

    public static async Task ApplyDatabaseMigrationsAsync(
        this WebApplication app)
    {
        using var scope = app.Services.CreateScope();

        var dbContext = scope.ServiceProvider
            .GetRequiredService<ApplicationDbContext>();

        await dbContext.Database.MigrateAsync();
    }
}