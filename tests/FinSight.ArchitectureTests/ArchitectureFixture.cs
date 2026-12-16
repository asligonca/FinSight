using ArchUnitNET.Domain;
using ArchUnitNET.Loader;
using FinSight.SharedKernel.Persistence;

namespace FinSight.ArchitectureTests;

public static class ArchitectureFixture
{
    public static readonly System.Reflection.Assembly SharedKernel = typeof(FinSightDbContext).Assembly;
    public static readonly System.Reflection.Assembly UserModule = typeof(FinSight.Modules.User.ModuleRegistration).Assembly;
    public static readonly System.Reflection.Assembly AuthModule = typeof(FinSight.Modules.Auth.ModuleRegistration).Assembly;
    public static readonly System.Reflection.Assembly FinanceModule = typeof(FinSight.Modules.Finance.ModuleRegistration).Assembly;
    public static readonly System.Reflection.Assembly BudgetModule = typeof(FinSight.Modules.Budget.ModuleRegistration).Assembly;
    public static readonly System.Reflection.Assembly AnalyticsModule = typeof(FinSight.Modules.Analytics.ModuleRegistration).Assembly;
    public static readonly System.Reflection.Assembly Api = typeof(FinSight.Api.Startup.StartupDatabase).Assembly;

    public static readonly Architecture Loaded = new ArchLoader()
        .LoadAssemblies(SharedKernel, UserModule, AuthModule, FinanceModule, BudgetModule, AnalyticsModule, Api)
        .Build();

    public const string UserNs = @"^FinSight\.Modules\.User(\..*)?$";
    public const string AuthNs = @"^FinSight\.Modules\.Auth(\..*)?$";
    public const string FinanceNs = @"^FinSight\.Modules\.Finance(\..*)?$";
    public const string BudgetNs = @"^FinSight\.Modules\.Budget(\..*)?$";
    public const string AnalyticsNs = @"^FinSight\.Modules\.Analytics(\..*)?$";
    public const string FinanceAllowedForOthersNs = @"^FinSight\.Modules\.Finance\.(Dtos|Services|Exceptions)(\..*)?$";
    public const string UserAllowedForAuthNs = @"^FinSight\.Modules\.User\.(Dtos|Services|Exceptions)(\..*)?$";
    public const string EntitiesNs = @"^FinSight\.Modules\.[A-Za-z]+\.Entities(\..*)?$";
    public const string DtosNs = @"^FinSight\.Modules\.[A-Za-z]+\.Dtos(\..*)?$";
    public const string RepositoriesNs = @"^FinSight\.Modules\.[A-Za-z]+\.Repositories(\..*)?$";
    public const string ControllersNs = @"^FinSight\.Modules\.[A-Za-z]+\.Controllers(\..*)?$";

    public const string UserEntitiesNs = @"^FinSight\.Modules\.User\.Entities(\..*)?$";
    public const string UserDtosNs = @"^FinSight\.Modules\.User\.Dtos(\..*)?$";
    public const string UserRepositoriesNs = @"^FinSight\.Modules\.User\.Repositories(\..*)?$";
    public const string UserControllersNs = @"^FinSight\.Modules\.User\.Controllers(\..*)?$";
    public const string UserServicesNs = @"^FinSight\.Modules\.User\.Services(\..*)?$";
    public const string UserExceptionsNs = @"^FinSight\.Modules\.User\.Exceptions(\..*)?$";
    public const string AuthEntitiesNs = @"^FinSight\.Modules\.Auth\.Entities(\..*)?$";
    public const string AuthDtosNs = @"^FinSight\.Modules\.Auth\.Dtos(\..*)?$";
    public const string AuthRepositoriesNs = @"^FinSight\.Modules\.Auth\.Repositories(\..*)?$";
    public const string AuthControllersNs = @"^FinSight\.Modules\.Auth\.Controllers(\..*)?$";
    public const string AuthServicesNs = @"^FinSight\.Modules\.Auth\.Services(\..*)?$";
    public const string AuthExceptionsNs = @"^FinSight\.Modules\.Auth\.Exceptions(\..*)?$";
    public const string AuthSecurityNs = @"^FinSight\.Modules\.Auth\.Security(\..*)?$";
}
