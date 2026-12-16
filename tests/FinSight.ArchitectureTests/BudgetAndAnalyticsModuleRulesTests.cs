using ArchUnitNET.Fluent;
using ArchUnitNET.xUnit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static FinSight.ArchitectureTests.ArchitectureFixture;

namespace FinSight.ArchitectureTests;

public class BudgetAndAnalyticsModuleRulesTests
{
    [Theory]
    [InlineData(BudgetNs)]
    [InlineData(AnalyticsNs)]
    public void Module_dependsOnFinanceOnlyThroughDtosServicesAndExceptions(string module)
    {
        Types().That().ResideInNamespaceMatching(module)
            .Should().NotDependOnAnyTypesThat().Are(
                Types().That().ResideInNamespaceMatching(FinanceNs).And().DoNotResideInNamespaceMatching(FinanceAllowedForOthersNs))
            .Check(Loaded);
    }

    [Theory]
    [InlineData(BudgetNs)]
    [InlineData(AnalyticsNs)]
    public void Module_doesNotDependOnUserOrAuthModules(string module)
    {
        Types().That().ResideInNamespaceMatching(module)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(UserNs)
            .AndShould().NotDependOnAnyTypesThat().ResideInNamespaceMatching(AuthNs)
            .Check(Loaded);
    }

    [Fact]
    public void BudgetAndAnalytics_doNotDependOnEachOther()
    {
        Types().That().ResideInNamespaceMatching(BudgetNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(AnalyticsNs)
            .Check(Loaded);
        Types().That().ResideInNamespaceMatching(AnalyticsNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(BudgetNs)
            .Check(Loaded);
    }

    [Fact]
    public void FinanceModule_doesNotDependOnBudgetOrAnalytics()
    {
        Types().That().ResideInNamespaceMatching(FinanceNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(BudgetNs)
            .AndShould().NotDependOnAnyTypesThat().ResideInNamespaceMatching(AnalyticsNs)
            .Check(Loaded);
    }
}
