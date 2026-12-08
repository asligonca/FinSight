using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using FinSight.SharedKernel.Persistence;

namespace FinSight.ArchitectureTests;

// Mimari bir kez yüklenir (yavaş). Yüklenen assembly'ler: SharedKernel, iki modül, Api.
public static class ArchitectureFixture
{
    public static readonly System.Reflection.Assembly SharedKernel = typeof(FinSightDbContext).Assembly;
    public static readonly System.Reflection.Assembly UserModule = typeof(FinSight.Modules.User.ModuleRegistration).Assembly;
    public static readonly System.Reflection.Assembly AuthModule = typeof(FinSight.Modules.Auth.ModuleRegistration).Assembly;
    public static readonly System.Reflection.Assembly Api = typeof(FinSight.Api.Startup.StartupDatabase).Assembly;

    public static readonly Architecture Loaded = new ArchLoader()
        .LoadAssemblies(SharedKernel, UserModule, AuthModule, Api)
        .Build();

    // Ad alanı kalıpları (ArchUnitNET regex). Modül içi katman ad alanları: Entities, Dtos, Repositories, Services, Exceptions, Controllers
    public const string UserNs = @"^FinSight\.Modules\.User(\..*)?$";
    public const string AuthNs = @"^FinSight\.Modules\.Auth(\..*)?$";
    public const string UserAllowedForAuthNs = @"^FinSight\.Modules\.User\.(Dtos|Services|Exceptions)(\..*)?$";
    public const string EntitiesNs = @"^FinSight\.Modules\.[A-Za-z]+\.Entities(\..*)?$";
    public const string DtosNs = @"^FinSight\.Modules\.[A-Za-z]+\.Dtos(\..*)?$";
    public const string RepositoriesNs = @"^FinSight\.Modules\.[A-Za-z]+\.Repositories(\..*)?$";
    public const string ControllersNs = @"^FinSight\.Modules\.[A-Za-z]+\.Controllers(\..*)?$";
}
