using System.Reflection;

namespace FinSight.SharedKernel.Persistence;

// Tek DbContext SharedKernel'de durur, DbSet'i YOKTUR; her modül kendi assembly'sindeki (internal) IEntityTypeConfiguration
// sınıflarını buraya kaydeder, OnModelCreating ApplyConfigurationsFromAssembly ile toplar. Böylece SharedKernel modülleri tanımaz.
public sealed class ModelAssemblyRegistry
{
    private readonly List<(Assembly Assembly, Func<Type, bool>? Filter)> _entries = [];

    public IReadOnlyList<(Assembly Assembly, Func<Type, bool>? Filter)> Entries => _entries;

    // Aynı assembly iki kez eklenirse (modül kaydı tekrarlanırsa) yok sayılır; filtreli kayıtlar ayrı sayılır
    public void Add(Assembly assembly, Func<Type, bool>? filter = null)
    {
        if (_entries.Any(e => e.Assembly == assembly && ReferenceEquals(e.Filter, filter)))
        {
            return;
        }
        _entries.Add((assembly, filter));
    }

    // EF model önbelleği DbContext TİPİNE göre tutar; farklı assembly kümeleri (özellikle testlerde) aynı modeli paylaşmasın
    public string CacheKey => string.Join('|', _entries.Select(e => $"{e.Assembly.FullName}#{(e.Filter is null ? "" : System.Runtime.CompilerServices.RuntimeHelpers.GetHashCode(e.Filter))}"));
}
