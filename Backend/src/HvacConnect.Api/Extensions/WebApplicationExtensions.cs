using HvacConnect.Api.Models;
using HvacConnect.Infrastructure.Data;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Extensions;

public static class WebApplicationExtensions
{
    /// <summary>
    /// Middleware order matters: exception handler → CORS → Swagger docs → authentication →
    /// authorization → controllers. The exception handler has to run before CORS: an unhandled
    /// exception thrown inside a controller propagates back up past UseCors() without ever
    /// reaching the code that adds the Access-Control-Allow-Origin header, so the browser
    /// reports a confusing CORS failure instead of the real 500 — catching it here first means
    /// the response it builds still flows back through UseCors() normally.
    /// </summary>
    public static WebApplication UseApiPipeline(this WebApplication app)
    {
        app.UseExceptionHandler(errorApp => errorApp.Run(async context =>
        {
            var error = context.Features.Get<IExceptionHandlerPathFeature>()?.Error;
            app.Logger.LogError(error, "Unhandled exception on {Path}", context.Request.Path);
            context.Response.ContentType = "application/json";
            context.Response.StatusCode = StatusCodes.Status500InternalServerError;
            await context.Response.WriteAsJsonAsync(new MessageResponse("An unexpected error occurred. Please try again or contact support if it persists."));
        }));
        app.UseCors();
        // Served before authentication so the docs page opens without a token (the API calls it makes still need one).
        app.UseSwagger();
        app.UseSwaggerUI(options =>
        {
            options.SwaggerEndpoint("/swagger/v1/swagger.json", "HVAC Connect API v1");
            options.RoutePrefix = "swagger";
        });
        app.UseAuthentication();
        app.UseAuthorization();
        app.MapControllers();
        return app;
    }

    /// <summary>Applies pending EF Core migrations on startup.</summary>
    public static async Task ApplyMigrationsAsync(this WebApplication app)
    {
        await using var scope = app.Services.CreateAsyncScope();
        var db = scope.ServiceProvider.GetRequiredService<HvacDbContext>();
        await db.Database.MigrateAsync();
    }
}
