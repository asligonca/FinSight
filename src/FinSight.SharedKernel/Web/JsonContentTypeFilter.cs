using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc.Filters;

namespace FinSight.SharedKernel.Web;

// Spring Boot JSON yanıtının Content-Type'ı `application/json` (charset YOK; JSON her zaman UTF-8). ASP.NET `application/json; charset=utf-8` yazar:
// istemciler için anlamca aynı ama başlık harfi harfine Java ile aynı olsun diye yanıt başlamadan hemen önce düzeltilir.
public sealed class JsonContentTypeFilter : IResultFilter
{
    private const string AspNetJson = "application/json; charset=utf-8";
    private const string SpringJson = "application/json";

    public void OnResultExecuting(ResultExecutingContext context)
    {
        var response = context.HttpContext.Response;
        response.OnStarting(static state =>
        {
            var r = (HttpResponse)state;
            if (string.Equals(r.ContentType, AspNetJson, StringComparison.OrdinalIgnoreCase))
            {
                r.ContentType = SpringJson;
            }
            return Task.CompletedTask;
        }, response);
    }

    public void OnResultExecuted(ResultExecutedContext context)
    {
    }
}
