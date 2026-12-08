using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace FinSight.SharedKernel.Persistence;

// Modül entity'leri DbSet yerine Set<T>() ile kullanılır (repository'ler modüllerde, internal).
public sealed class FinSightDbContext(DbContextOptions<FinSightDbContext> options, ModelAssemblyRegistry registry) : DbContext(options)
{
    internal ModelAssemblyRegistry Registry { get; } = registry;

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        foreach (var (assembly, filter) in Registry.Entries)
        {
            if (filter is null)
            {
                modelBuilder.ApplyConfigurationsFromAssembly(assembly);
            }
            else
            {
                modelBuilder.ApplyConfigurationsFromAssembly(assembly, filter);
            }
        }
    }
}

// Model önbellek anahtarına kayıtlı assembly kümesini ekler
internal sealed class FinSightModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => (context is FinSightDbContext fs ? fs.Registry.CacheKey : string.Empty, designTime);
}
