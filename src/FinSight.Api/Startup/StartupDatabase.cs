using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Migrations;
using FinSight.SharedKernel.Persistence;

namespace FinSight.Api.Startup;

public static class StartupDatabase
{
    // Java: Flyway açılışta migrate eder, ardından Hibernate ddl-auto=validate şemayı doğrular.
    // Burada: migration her zaman (FINSIGHT_MIGRATE=false yalnız DB'siz testler için), şema doğrulaması FINSIGHT_SCHEMA_VALIDATE=true ile.
    public static async Task RunStartupDatabaseTasksAsync(this IServiceProvider services, DatabaseOptions options)
    {
        var loggerFactory = services.GetRequiredService<ILoggerFactory>();
        if (options.Migrate)
        {
            var runner = new MigrationRunner(options.ConnectionString, loggerFactory.CreateLogger<MigrationRunner>());
            var report = await runner.MigrateAsync(MigrationScript.LoadEmbedded(typeof(StartupDatabase).Assembly));
            loggerFactory.CreateLogger("FinSight.Startup").LogInformation(
                "Database migration finished: {Applied} applied, {Existing} already applied", report.Applied, report.AlreadyApplied);
        }

        if (options.SchemaValidate)
        {
            await using var scope = services.CreateAsyncScope();
            var db = scope.ServiceProvider.GetRequiredService<FinSightDbContext>();
            await SchemaValidator.ValidateAsync(db);
            loggerFactory.CreateLogger("FinSight.Startup").LogInformation("Schema validation passed");
        }
    }
}
