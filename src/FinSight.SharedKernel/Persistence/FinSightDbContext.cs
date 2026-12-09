using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;

namespace FinSight.SharedKernel.Persistence;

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

internal sealed class FinSightModelCacheKeyFactory : IModelCacheKeyFactory
{
    public object Create(DbContext context, bool designTime)
        => (context is FinSightDbContext fs ? fs.Registry.CacheKey : string.Empty, designTime);
}
