using FinSight.Api.Errors;
using FinSight.Api.Security;
using FinSight.Api.Startup;
using FinSight.Modules.Auth;
using FinSight.Modules.User;
using FinSight.SharedKernel;
using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Persistence;
using FinSight.SharedKernel.Web;

var builder = WebApplication.CreateBuilder(args);

// Ayarlar: komut satırı/ortam (WebApplicationFactory.UseSetting dahil) > .env. JWT_SECRET / DB_PASSWORD yoksa açılış burada durur.
// Ayar değerleri ASLA loglanmaz (sır içerebilir).
var settings = FinSightSettings.Load(SettingsReader.FromConfiguration(builder.Configuration));
settings.Jwt.GetSecretBytes(); // zayıf/bozuk JWT_SECRET'ta açılışı durdur

// Spring server.port: tüm arayüzlerde dinle (varsayılan 8080)
builder.WebHost.UseUrls($"http://*:{settings.Server.Port}");

builder.Services.AddFinSightSettings(settings);
builder.Services.AddFinSightPersistence(settings.Database.ConnectionString);
builder.Services.AddUserModule();
builder.Services.AddAuthModule();
builder.Services.AddFinSightControllers();
builder.Services.AddFrameworkErrorMappings();
builder.Services.AddCurrentUser();
builder.Services.AddFinSightAuthentication();

var app = builder.Build();

await app.Services.RunStartupDatabaseTasksAsync(settings.Database);

app.UseFinSightPathFirewall();
app.UseFinSightSecurityHeaders();
app.UseFinSightProblemDetails();
app.UseFinSightJsonRequestCharset();
app.UseFinSightAuthentication();
app.MapControllers();
app.MapHealth();

await app.RunAsync();

// WebApplicationFactory<Program> için
public partial class Program;
