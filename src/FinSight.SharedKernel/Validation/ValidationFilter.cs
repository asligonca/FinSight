using FinSight.SharedKernel.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FinSight.SharedKernel.Validation;

// Java @Valid @RequestBody: gövde bağlama + doğrulama. İki giriş noktası aynı mantığı paylaşır:
//  - MVC controller'lar için IAsyncActionFilter (genel filtre olarak eklenir)
//  - minimal endpoint'ler için IEndpointFilter
// ModelState otomatik 400'ü KAPALI (SuppressModelStateInvalidFilter) olduğundan hata gövdesi buradan çıkar.
public sealed class ValidationFilter : IAsyncActionFilter, IEndpointFilter
{
    public const string UnreadableBodyDetail = "Failed to read request";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
        // Gövde okunamadı/eksik/yanlış tipli: Spring HttpMessageNotReadableException -> 400 "Failed to read request"
        if (!context.ModelState.IsValid)
        {
            context.Result = ProblemResult(UnreadableBody());
            return;
        }

        foreach (var argument in context.ActionArguments.Values)
        {
            var errors = ObjectValidator.Validate(argument);
            if (errors.Count > 0)
            {
                context.Result = ProblemResult(ValidationProblem.CreateFromBeanValidation(errors));
                return;
            }
        }
        await next();
    }

    public async ValueTask<object?> InvokeAsync(EndpointFilterInvocationContext context, EndpointFilterDelegate next)
    {
        foreach (var argument in context.Arguments)
        {
            var errors = ObjectValidator.Validate(argument);
            if (errors.Count > 0)
            {
                return new ProblemHttpResult(ValidationProblem.CreateFromBeanValidation(errors));
            }
        }
        return await next(context);
    }

    public static ProblemResponse UnreadableBody() => new(400, null, UnreadableBodyDetail);

    private static IActionResult ProblemResult(ProblemResponse problem) => new ProblemActionResult(problem);
}

// ProblemResponse'u MVC sonucu olarak yazar
public sealed class ProblemActionResult(ProblemResponse problem) : IActionResult
{
    public Task ExecuteResultAsync(ActionContext context) => ProblemDetailWriter.WriteAsync(context.HttpContext, problem);
}

// ProblemResponse'u minimal endpoint sonucu olarak yazar
public sealed class ProblemHttpResult(ProblemResponse problem) : IResult
{
    public Task ExecuteAsync(HttpContext httpContext) => ProblemDetailWriter.WriteAsync(httpContext, problem);
}
