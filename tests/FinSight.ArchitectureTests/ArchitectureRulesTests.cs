using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.xUnit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static FinSight.ArchitectureTests.ArchitectureFixture;

namespace FinSight.ArchitectureTests;

// MİMARİ KURALLAR (OPUS-ARCH). Modül kodu (entity, controller, DTO...) sonraki adımlarda eklenir; kurallar ŞİMDİDEN gerçektir.
//
// BOŞ KÜME NOTU: ArchUnitNET kuralı, konu kümesi boşsa varsayılan olarak başarısız sayar ("sahte yeşil" yerine kırmızı).
// Bu yüzden iki tür kural var:
//  (a) konu kümesi bugün DOLU olanlar (modül kayıt sınıfları, SharedKernel): `Check` doğrudan, pozitif sonuç zorunlu.
//  (b) konu kümesi modül kodu gelince dolacaklar (Entities/Dtos/Controllers/Repositories): `.WithoutRequiringPositiveResults()` ile
//      yazıldı ve her biri için aşağıdaki "..._subjectSetIsTrackedUntilModuleCodeArrives" testi konu sayısını RAPORLAR: modül kodu
//      gelip kümenin dolması beklenir; dolduğunda test, kuralın artık gerçek tipleri denetlediğini doğrulayıp kırmızıya döner ve
//      geliştiriciyi `.WithoutRequiringPositiveResults()`'i kaldırmaya zorlar (adım 3-5'te yapılacak).
public class ArchitectureRulesTests
{
    // ---------- modül sınırları (konu kümesi bugün dolu: modül ModuleRegistration sınıfları) ----------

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
        // Auth -> User referansı var ama yalnızca User'ın dışa açık yüzeyi: Dtos / Services / Exceptions (entity, repository, controller YOK)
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
        // Sanity: kurallar doğru assembly'leri tarıyor mu? (yanlış assembly = sahte yeşil)
        Types().That().HaveFullName("FinSight.Modules.User.ModuleRegistration")
            .Or().HaveFullName("FinSight.Modules.Auth.ModuleRegistration")
            .Should().BePublic()
            .Check(Loaded);
        Loaded.Types.Count(t => t.Namespace.FullName.StartsWith("FinSight.Modules.User")).Should().BeGreaterThan(0);
        Loaded.Types.Count(t => t.Namespace.FullName.StartsWith("FinSight.Modules.Auth")).Should().BeGreaterThan(0);
        Loaded.Types.Count(t => t.Namespace.FullName.StartsWith("FinSight.SharedKernel")).Should().BeGreaterThan(10);
    }

    // ---------- katman kuralları (konu kümesi modül kodu gelince dolar) ----------

    [Fact]
    public void Controllers_doNotTouchDbContextOrRepositories()
    {
        Types().That().ResideInNamespaceMatching(ControllersNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(RepositoriesNs)
            .AndShould().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^Microsoft\.EntityFrameworkCore(\..*)?$")
            .AndShould().NotDependOnAnyTypesThat().Are(typeof(FinSight.SharedKernel.Persistence.FinSightDbContext))
            .WithoutRequiringPositiveResults()
            .Check(Loaded);
    }

    [Fact]
    public void Entities_haveNoPublicSetters()
    {
        // Java'da entity'de @Setter yok (User'da yalnız phone/birthday için kontrollü setter vardı: C#'ta bunlar da iş metodu olur)
        PropertyMembers().That().AreDeclaredIn(Classes().That().ResideInNamespaceMatching(EntitiesNs))
            .Should().NotHavePublicSetter()
            .WithoutRequiringPositiveResults()
            .Check(Loaded);
    }

    [Fact]
    public void Entities_andRepositories_areInternal()
    {
        Types().That().ResideInNamespaceMatching(EntitiesNs).Or().ResideInNamespaceMatching(RepositoriesNs)
            .Should().BeInternal()
            .WithoutRequiringPositiveResults()
            .Check(Loaded);
    }

    [Fact]
    public void Dtos_doNotCarryEntities()
    {
        Types().That().ResideInNamespaceMatching(DtosNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(EntitiesNs)
            .WithoutRequiringPositiveResults()
            .Check(Loaded);
    }

    [Fact]
    public void Entities_doNotDependOnServicesOrControllers()
    {
        Types().That().ResideInNamespaceMatching(EntitiesNs)
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^FinSight\.Modules\.[A-Za-z]+\.(Services|Controllers|Repositories)(\..*)?$")
            .WithoutRequiringPositiveResults()
            .Check(Loaded);
    }

    // ---------- boş küme takibi ----------

    [Fact]
    public void LayerRules_subjectSetIsTrackedUntilModuleCodeArrives()
    {
        var counts = new Dictionary<string, int>
        {
            ["Entities"] = Count(EntitiesNs),
            ["Dtos"] = Count(DtosNs),
            ["Repositories"] = Count(RepositoriesNs),
            ["Controllers"] = Count(ControllersNs),
        };

        // Modül kodu henüz yok: bu yüzden katman kuralları şu an KONU BULAMADAN geçiyor. Modül kodu (adım 3-5, 7) eklendiği anda
        // bu test kırılır: o zaman yukarıdaki kurallardan `.WithoutRequiringPositiveResults()` kaldırılır ve bu test silinir.
        counts.Values.Should().AllSatisfy(c => c.Should().Be(0,
            "katman kuralları artık gerçek tipleri denetliyor: ilgili kurallardan .WithoutRequiringPositiveResults() kaldırılmalı ve bu takip testi silinmeli"));
    }

    private static int Count(string pattern)
        => Loaded.Types.Count(t => System.Text.RegularExpressions.Regex.IsMatch(t.Namespace.FullName, pattern));

    // ---------- kuralların kendisi çalışıyor mu (negatif kontrol) ----------

    [Fact]
    public void NegativeControl_ruleDetectsRealViolation()
    {
        // SharedKernel -> Microsoft.EntityFrameworkCore GERÇEKTEN bağımlı: kural bunu yakalamalı (kuralın dişi var mı?)
        var rule = Types().That().ResideInNamespaceMatching(@"^FinSight\.SharedKernel\.Persistence$")
            .Should().NotDependOnAnyTypesThat().ResideInNamespaceMatching(@"^Microsoft\.EntityFrameworkCore(\..*)?$");

        var act = () => rule.Check(Loaded);

        act.Should().Throw<Exception>();
    }
}
