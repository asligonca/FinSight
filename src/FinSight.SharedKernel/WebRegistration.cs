using FinSight.SharedKernel.Configuration;
using FinSight.SharedKernel.Errors;
using FinSight.SharedKernel.Validation;
using FinSight.SharedKernel.Web;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Options;

namespace FinSight.SharedKernel;

public static class WebRegistration
{
    // Tüm Options sınıflarını singleton olarak ve IOptions<T> olarak kaydeder
    public static IServiceCollection AddFinSightSettings(this IServiceCollection services, FinSightSettings settings)
    {
        services.AddSingleton(settings);
        AddOptions(services, settings.Server);
        AddOptions(services, settings.Database);
        AddOptions(services, settings.Jwt);
        AddOptions(services, settings.EmailVerification);
        AddOptions(services, settings.Mail);
        AddOptions(services, settings.App);
        AddOptions(services, settings.Account);
        AddOptions(services, settings.RefreshToken);
        AddOptions(services, settings.RefreshCookie);
        AddOptions(services, settings.Google);
        return services;
    }

    private static void AddOptions<T>(IServiceCollection services, T options)
        where T : class
    {
        services.AddSingleton(options);
        services.AddSingleton<IOptions<T>>(Options.Create(options));
    }

    // MVC: Jackson uyumlu JSON, modül controller'ları için genel doğrulama filtresi, ModelState otomatik 400'ü KAPALI
    public static IMvcBuilder AddFinSightControllers(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(o => FinSightJson.Configure(o.SerializerOptions));
        services.TryAddSingleton(TimeProvider.System);
        if (!services.Any(d => d.ServiceType == typeof(ExceptionProblemRegistry)))
        {
            services.AddSingleton(new ExceptionProblemRegistry());
        }

        return services.AddControllers(o =>
            {
                o.Filters.Add(new ValidationFilter());
                o.Filters.Add(new JsonContentTypeFilter());
                // Eksik/null alan "okunamayan gövde" DEĞİL, Bean Validation hatasıdır (@NotBlank): MVC'nin örtük [Required]'ı ModelState'i bozmasın
                o.SuppressImplicitRequiredAttributeForNonNullableReferenceTypes = true;
            })
            .AddJsonOptions(o => FinSightJson.Configure(o.JsonSerializerOptions))
            .ConfigureApiBehaviorOptions(o =>
            {
                o.SuppressModelStateInvalidFilter = true;
                // [ApiController] boş 4xx yanıtlara kendi ProblemDetails'ini (rfc type + traceId) ekler; gövdeyi ProblemDetailsMiddleware üretir
                o.SuppressMapClientErrors = true;
            });
    }

    // En dışa yakın konuma konur: sonrasındaki her şeyin hatasını ve gövdesiz 404/405/415 yanıtını yakalar
    public static IApplicationBuilder UseFinSightProblemDetails(this IApplicationBuilder app)
        => app.UseMiddleware<ProblemDetailsMiddleware>();
}
