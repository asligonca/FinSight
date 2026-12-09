using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FinSight.SharedKernel.Web;

public sealed class JsonContentTypeFilter : IResultFilter
{
    private const string AspNetJson = "application/json; charset=utf-8";
    private const string JsonMediaType = "application/json";

    public void OnResultExecuting(ResultExecutingContext context)
    {
        var response = context.HttpContext.Response;
        response.OnStarting(static state =>
        {
            var r = (HttpResponse)state;
            if (string.Equals(r.ContentType, AspNetJson, StringComparison.OrdinalIgnoreCase))
            {
                r.ContentType = JsonMediaType;
            }
            return Task.CompletedTask;
        }, response);
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
