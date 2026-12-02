namespace HvacConnect.Api.Config;

/// <summary>Database connection settings ("ConnectionStrings:DefaultConnection").</summary>
public static class DatabaseOptions
{
    public const string ConnectionStringName = "DefaultConnection";

    /// <summary>Used only when no connection string is configured (local development fallback).</summary>
    public const string FallbackConnectionString = "Host=127.0.0.1;Port=5432;Database=hvac;Username=admin;Password=cdac";
}
