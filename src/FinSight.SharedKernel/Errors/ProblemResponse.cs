namespace FinSight.SharedKernel.Errors;

public sealed class ProblemResponse
{
    private readonly List<KeyValuePair<string, object?>> _extensions = [];
    private readonly List<KeyValuePair<string, string>> _headers = [];

    public ProblemResponse(int status, string? title, string? detail)
    {
        Status = status;
        Title = title;
        Detail = detail;
    }

    public string Type { get; init; } = "about:blank";

    public string? Title { get; }

    public int Status { get; }

    public string? Detail { get; }

    public string? Instance { get; set; }

    public IReadOnlyList<KeyValuePair<string, object?>> Extensions => _extensions;

    public IReadOnlyList<KeyValuePair<string, string>> Headers => _headers;

    public ProblemResponse WithProperty(string name, object? value)
    {
        var index = _extensions.FindIndex(e => e.Key == name);
        var entry = new KeyValuePair<string, object?>(name, value);
        if (index >= 0)
        {
            _extensions[index] = entry;
        }
        else
        {
            _extensions.Add(entry);
        }
        return this;
    }

    public ProblemResponse WithHeader(string name, string value)
    {
        _headers.Add(new KeyValuePair<string, string>(name, value));
        return this;
    }
}
