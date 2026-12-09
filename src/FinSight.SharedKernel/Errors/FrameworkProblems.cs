namespace FinSight.SharedKernel.Errors;

public static class FrameworkProblems
{
    public const string SupportedMediaTypes = "application/json, application/*+json";

    public static ProblemResponse UnreadableBody() => new(400, null, "Failed to read request");

    public static ProblemResponse MethodNotAllowed(string method, string? allow)
    {
        var problem = new ProblemResponse(405, null, $"Method '{method}' is not supported.");
        var methods = (allow ?? string.Empty)
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(m => !m.Equals("HEAD", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        return methods.Count == 0 ? problem : problem.WithHeader("Allow", string.Join(", ", methods.Order(StringComparer.Ordinal)));
    }

    public static void WriteOptionsResponse(Microsoft.AspNetCore.Http.HttpResponse response)
    {
        var methods = response.Headers.Allow.ToString()
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Where(m => !m.Equals("HEAD", StringComparison.OrdinalIgnoreCase) && !m.Equals("OPTIONS", StringComparison.OrdinalIgnoreCase))
            .Distinct(StringComparer.Ordinal)
            .ToList();
        var ordered = new List<string>();
        foreach (var method in methods.Order(StringComparer.Ordinal))
        {
            ordered.Add(method);
            if (method == "GET")
            {
                ordered.Add("HEAD");
            }
        }
        ordered.Add("OPTIONS");

        response.StatusCode = 200;
        response.Headers.Allow = string.Join(",", ordered);
        response.Headers["Accept-Patch"] = string.Empty;
        response.Headers["Accept-Query"] = string.Empty;
        response.ContentLength = 0;
    }

    public static ProblemResponse UnsupportedMediaType(
        string? contentType, string method = "POST", string supported = SupportedMediaTypes, bool appendCharset = true,
        string missingContentType = "application/octet-stream")
    {
        string detail;
        if (string.IsNullOrWhiteSpace(contentType))
        {
            detail = $"Content-Type '{missingContentType}' is not supported.";
        }
        else if (TryNormalizeContentType(contentType, appendCharset, out var normalized))
        {
            detail = $"Content-Type '{normalized}' is not supported.";
        }
        else
        {
            detail = "Could not parse Content-Type.";
        }

        var problem = new ProblemResponse(415, null, detail).WithHeader("Accept", supported);
        return string.Equals(method, "PATCH", StringComparison.OrdinalIgnoreCase) ? problem.WithHeader("Accept-Patch", supported) : problem;
    }

    public static bool TryNormalizeContentType(string contentType, bool appendCharset, out string normalized)
    {
        normalized = string.Empty;
        if (!Microsoft.Net.Http.Headers.MediaTypeHeaderValue.TryParse(contentType, out var parsed) || parsed.MediaType.Value is not { Length: > 0 } mediaType)
        {
            return false;
        }
        if (parsed.Charset.HasValue && !Web.JsonRequestCharset.TryGetEncoding(parsed.Charset.Value, out _))
        {
            return false;
        }

        var builder = new System.Text.StringBuilder(mediaType.ToLowerInvariant());
        var hasCharset = false;
        foreach (var parameter in parsed.Parameters)
        {
            hasCharset |= parameter.Name.Equals("charset", StringComparison.OrdinalIgnoreCase);
            builder.Append(';').Append(parameter.Name.Value).Append('=').Append(parameter.Value.Value);
        }
        if (!hasCharset && appendCharset)
        {
            builder.Append(";charset=UTF-8");
        }
        normalized = builder.ToString();
        return true;
    }

    public static ProblemResponse NotFound(string path)
        => new(404, null, $"No static resource {path.TrimStart('/')}.");
}
