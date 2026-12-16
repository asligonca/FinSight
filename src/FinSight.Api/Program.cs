using FinSight.Api.Errors;
using FinSight.Api.Security;
using FinSight.Api.Startup;
using FinSight.Modules.Analytics;
using FinSight.Modules.Auth;
using FinSight.Modules.Budget;
using FinSight.Modules.Finance;
using FinSight.Modules.User;
using FinSight.SharedKernel;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Web;

var builder = WebApplication.CreateBuilder(args);

var settings = FinSightSettings.Load(SettingsReader.FromConfiguration(builder.Configuration));
settings.Jwt.GetSecretBytes();

builder.WebHost.UseUrls($"http://*:{settings.Server.Port}");
builder.WebHost.ConfigureKestrel(o => o.Limits.MaxRequestBodySize = RequestLimits.MaxBodyBytes);

builder.Logging.AddFinSightLogFilters();

builder.Services.AddFinSightSettings(settings);
builder.Services.AddFinSightPersistence(settings.Database.ConnectionString);
builder.Services.AddUserModule();
builder.Services.AddAuthModule();
builder.Services.AddFinanceModule();
builder.Services.AddBudgetModule();
builder.Services.AddAnalyticsModule();
builder.Services.AddFinSightControllers();
builder.Services.AddFrameworkErrorMappings();
builder.Services.AddCurrentUser();
builder.Services.AddFinSightAuthentication();

var app = builder.Build();

await app.Services.RunStartupDatabaseTasksAsync(settings.Database);

app.UseFinSightPathFirewall();
app.UseFinSightSecurityHeaders();
app.UseFinSightProblemDetails();
app.UseFinSightAuthentication();
app.UseFinSightJsonRequestCharset();
app.MapControllers();
app.MapHealth();

await app.RunAsync();

public partial class Program;
