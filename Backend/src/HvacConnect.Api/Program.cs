using HvacConnect.Api.Extensions;

// HVAC Connect Web API — layered MVC:
//   Controllers (HTTP) → Services (business rules) → Repositories / Unit of Work (EF Core) → PostgreSQL.
// See Extensions/ServiceCollectionExtensions.cs for how each layer is registered.
var builder = WebApplication.CreateBuilder(args);

builder.Services
    .AddPersistence(builder.Configuration)
    .AddJwtAuthentication(builder.Configuration)
    .AddApplicationServices()
    .AddApiControllers()
    .AddSwaggerDocumentation();

var app = builder.Build();
app.UseApiPipeline();
await app.ApplyMigrationsAsync();
app.Run();
