using FinSight.SharedKernel.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FinSight.SharedKernel.Validation;

public sealed class ValidationFilter : IAsyncActionFilter, IEndpointFilter
{
    public const string UnreadableBodyDetail = "Failed to read request";

    public async Task OnActionExecutionAsync(ActionExecutingContext context, ActionExecutionDelegate next)
    {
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

public sealed class ProblemActionResult(ProblemResponse problem) : IActionResult
{
    public Task ExecuteResultAsync(ActionContext context) => ProblemDetailWriter.WriteAsync(context.HttpContext, problem);
}

public sealed class ProblemHttpResult(ProblemResponse problem) : IResult
{
    public Task ExecuteAsync(HttpContext httpContext) => ProblemDetailWriter.WriteAsync(httpContext, problem);
}
