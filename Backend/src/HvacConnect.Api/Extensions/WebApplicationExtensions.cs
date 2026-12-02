using HvacConnect.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace HvacConnect.Api.Extensions;

public static class WebApplicationExtensions
{
    /// <summary>Middleware order matters: CORS → Swagger docs → authentication → authorization → controllers.</summary>
    public static WebApplication UseApiPipeline(this WebApplication app)
    {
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
