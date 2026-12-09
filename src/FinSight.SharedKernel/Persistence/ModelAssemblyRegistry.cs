using System.Reflection;

namespace FinSight.SharedKernel.Persistence;

public sealed class ModelAssemblyRegistry
{
    private readonly List<(Assembly Assembly, Func<Type, bool>? Filter)> _entries = [];

    public IReadOnlyList<(Assembly Assembly, Func<Type, bool>? Filter)> Entries => _entries;

    public void Add(Assembly assembly, Func<Type, bool>? filter = null)
    {
        if (_entries.Any(e => e.Assembly == assembly && ReferenceEquals(e.Filter, filter)))
        {
            return;
        }
        _entries.Add((assembly, filter));
    }

    public string CacheKey => string.Join('|', _entries.Select(e => $"{e.Assembly.FullName}#{(e.Filter is null ? "" : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(e.Filter))}"));
}
