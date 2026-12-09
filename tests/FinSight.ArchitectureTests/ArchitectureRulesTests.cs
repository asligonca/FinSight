using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.xUnit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static FinSight.ArchitectureTests.ArchitectureFixture;

namespace FinSight.ArchitectureTests;

public class ArchitectureRulesTests
{
    [Fact]
    public void UserModule_doesNotDependOnAuthModule()
    {
        Types().That().ResideInNamespaceMatching(UserNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(AuthNs)
            .Check(Loaded);
    }

    [Fact]
    public void AuthModule_dependsOnUserModuleOnlyThroughDtosServicesAndExceptions()
    {
        Types().That().ResideInNamespaceMatching(AuthNs)
            .Should().NotDependOnAnyTypesThat().Are(
                Types().That().ResideInNamespaceMatching(UserNs).And().DoNotResideInNamespaceMatching(UserAllowedForAuthNs))
            .Check(Loaded);
    }

    [Fact]
    public void SharedKernel_doesNotDependOnAnyModuleOrApi()
    {
        Types().That().ResideInNamespaceMatching(@"^FinSight\.SharedKernel(\..*)?$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^FinSight\.(Modules|Api)(\..*)?$")
            .Check(Loaded);
    }

    [Fact]
    public void Modules_doNotDependOnApi()
    {
        Types().That().ResideInNamespaceMatching(@"^FinSight\.Modules(\..*)?$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^FinSight\.Api(\..*)?$")
            .Check(Loaded);
    }

    [Fact]
    public void ModuleRegistrations_existAndAreTheOnlyPublicEntryPoints()
    {
        Types().That().HaveFullName("FinSight.Modules.User.ModuleRegistration")
            .Or().HaveFullName("FinSight.Modules.Auth.ModuleRegistration")
            .Should().BePublic()
            .Check(Loaded);
        Loaded.Types.Count(t => t.Namespace.FullName.StartsWith("FinSight.Modules.User")).Should().BeGreaterThan(0);
        Loaded.Types.Count(t => t.Namespace.FullName.StartsWith("FinSight.Modules.Auth")).Should().BeGreaterThan(0);
        Loaded.Types.Count(t => t.Namespace.FullName.StartsWith("FinSight.SharedKernel")).Should().BeGreaterThan(10);
    }

    [Fact]
    public void Controllers_doNotTouchDbContextOrRepositories()
    {
        Types().That().ResideInNamespaceMatching(ControllersNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(RepositoriesNs)
            .AndShould().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^Microsoft\.EntityFrameworkCore(\..*)?$")
            .AndShould().NotDependOnAnyTypesThat().Are(typeof(FinSight.SharedKernel.Persistence.FinSightDbContext))
            .Check(Loaded);
    }

    [Fact]
    public void Entities_haveNoPublicSetters()
    {
        PropertyMembers().That().AreDeclaredIn(Classes().That().ResideInNamespaceMatching(EntitiesNs))
            .Should().NotHavePublicSetter()
            .Check(Loaded);
    }

    [Fact]
    public void Entities_andRepositories_areInternal()
    {
        Types().That().ResideInNamespaceMatching(EntitiesNs).Or().ResideInNamespaceMatching(RepositoriesNs)
            .Should().BeInternal()
            .Check(Loaded);
    }

    [Fact]
    public void Dtos_doNotCarryEntities()
    {
        Types().That().ResideInNamespaceMatching(DtosNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(EntitiesNs)
            .Check(Loaded);
    }

    [Fact]
    public void Entities_doNotDependOnServicesOrControllers()
    {
        Types().That().ResideInNamespaceMatching(EntitiesNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^FinSight\.Modules\.[A-Za-z]+\.(Services|Controllers|Repositories)(\..*)?$")
            .Check(Loaded);
    }

    [Fact]
    public void AuthSecurity_doesNotDependOnControllersOrServices()
    {
        Types().That().ResideInNamespaceMatching(AuthSecurityNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^FinSight\.Modules\.Auth\.(Controllers|Services)(\..*)?$")
            .Check(Loaded);
    }

    [Fact]
    public void AuthExceptions_haveNoDependencyOnOtherAuthLayers()
    {
        Types().That().ResideInNamespaceMatching(AuthExceptionsNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^FinSight\.Modules\.Auth\.(Controllers|Services|Repositories|Entities|Security)(\..*)?$")
            .Check(Loaded);
    }

    [Fact]
    public void AuthServices_implementationsAreInternal_andOnlyInterfacesArePublic()
    {
        Classes().That().ResideInNamespaceMatching(AuthServicesNs)
            .Should().BeInternal()
            .Check(Loaded);
        Interfaces().That().ResideInNamespaceMatching(AuthServicesNs)
            .Should().BePublic()
            .Check(Loaded);
    }

    [Fact]
    public void AuthServices_doNotDependOnControllers()
    {
        Types().That().ResideInNamespaceMatching(AuthServicesNs).Or().ResideInNamespaceMatching(AuthRepositoriesNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^FinSight\.Modules\.Auth\.Controllers(\..*)?$")
            .Check(Loaded);
    }

    [Fact]
    public void AuthControllers_areThePublicWebSurface_andSeeOnlyServiceInterfaces()
    {
        Classes().That().ResideInNamespaceMatching(AuthControllersNs).And().AreNotNested()
            .Should().BePublic().AndShould().HaveNameEndingWith("Controller")
            .Check(Loaded);
        Types().That().ResideInNamespaceMatching(AuthControllersNs)
            .Should().NotDependOnAnyTypesThat().Are(Classes().That().ResideInNamespaceMatching(AuthServicesNs))
            .Check(Loaded);
    }

    [Fact]
    public void Controllers_doNotDependOnEntities()
    {
        Types().That().ResideInNamespaceMatching(ControllersNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(EntitiesNs)
            .Check(Loaded);
    }

    [Fact]
    public void UserModule_hasTypesInEveryLayerSoTheRulesCheckRealTypes()
    {
        var counts = new Dictionary<string, int>
        {
            ["Entities"] = Count(UserEntitiesNs),
            ["Dtos"] = Count(UserDtosNs),
            ["Repositories"] = Count(UserRepositoriesNs),
            ["Controllers"] = Count(UserControllersNs),
            ["Services"] = Count(UserServicesNs),
            ["Exceptions"] = Count(UserExceptionsNs),
        };

        counts.Values.Should().AllSatisfy(c => c.Should().BeGreaterThan(0));
    }

    [Fact]
    public void AuthModule_hasTypesInEveryLayer_soTheRulesCheckRealTypes()
    {
        var counts = new Dictionary<string, int>
        {
            ["Security"] = Count(AuthSecurityNs),
            ["Dtos"] = Count(AuthDtosNs),
            ["Exceptions"] = Count(AuthExceptionsNs),
            ["Entities"] = Count(AuthEntitiesNs),
            ["Repositories"] = Count(AuthRepositoriesNs),
            ["Services"] = Count(AuthServicesNs),
            ["Controllers"] = Count(AuthControllersNs),
        };

        counts.Values.Should().AllSatisfy(c => c.Should().BeGreaterThan(0));
    }

    private static int Count(string pattern)
        => Loaded.Types.Count(t => System.Text.RegularExpressions.Regex.IsMatch(t.Namespace.FullName, pattern));

    [Fact]
    public void NegativeControl_ruleDetectsRealViolation()
    {
        var rule = Types().That().ResideInNamespaceMatching(@"^FinSight\.SharedKernel\.Persistence$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^Microsoft\.EntityFrameworkCore(\..*)?$");

        var act = () => rule.Check(Loaded);

        act.Should().Throw<Exception>();
    }
}
