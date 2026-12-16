using ArchUnitNET.Fluent;
using ArchUnitNET.xUnit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static FinSight.ArchitectureTests.ArchitectureFixture;

namespace FinSight.ArchitectureTests;

public class FinanceModuleRulesTests
{
    [Fact]
    public void FinanceModule_doesNotDependOnUserOrAuthModules()
    {
        Types().That().ResideInNamespaceMatching(FinanceNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(UserNs)
            .AndShould().NotDependOnAnyTypesThat().ResideInNamespaceMatching(AuthNs)
            .Check(Loaded);
    }

    [Fact]
    public void UserAndAuthModules_doNotDependOnFinanceModule()
    {
        Types().That().ResideInNamespaceMatching(UserNs).Or().ResideInNamespaceMatching(AuthNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(FinanceNs)
            .Check(Loaded);
    }

    [Fact]
    public void FinanceModuleRegistration_isPublic()
    {
        Types().That().HaveFullName("FinSight.Modules.Finance.ModuleRegistration")
            .Should().BePublic()
            .Check(Loaded);
    }
}
