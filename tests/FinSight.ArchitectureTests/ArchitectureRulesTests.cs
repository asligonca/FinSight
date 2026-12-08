using ArchUnitNET.Domain;
using ArchUnitNET.Fluent;
using ArchUnitNET.xUnit;
using static ArchUnitNET.Fluent.ArchRuleDefinition;
using static FinSight.ArchitectureTests.ArchitectureFixture;

namespace FinSight.ArchitectureTests;

// MİMARİ KURALLAR (OPUS-ARCH). User modülü dolu olduğundan katman kuralları (Entities/Dtos/Repositories/Controllers) GERÇEK tipleri denetler:
// ArchUnitNET'te konu kümesi boşsa kural başarısız sayılır (sahte yeşil yok), bu yüzden `.WithoutRequiringPositiveResults()` kullanılmaz.
// Auth modülünde Security, Dtos, Exceptions, Entities, Repositories, Services artık dolu (adım 4-5): kurallar bu tipleri GERÇEKTEN denetler.
// Yalnız Controllers henüz boş (adım 7): kural o katmanda kod geldiğinde kendiliğinden uygulanır; `AuthModule_emptyLayersAreTracked...`
// hangi Auth katmanının hâlâ boş olduğunu izler ve katman dolunca kırılıp listeden çıkarılmasını hatırlatır.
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
            .Check(Loaded);
    }

    [Fact]
    public void Entities_haveNoPublicSetters()
    {
        // Java'da entity'de @Setter yok (User'da yalnız phone/birthday için kontrollü setter vardı: C#'ta bunlar da iş metodu olur)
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

    // ---------- Auth katmanları: Security gerçek denetim ----------

    [Fact]
    public void AuthSecurity_doesNotDependOnControllersOrServices()
    {
        // Güvenlik parçaları (JWT, cookie, hash, Google doğrulama) servis ve controller'ın ALTINDA kalır: bağımlılık yalnız tersi yönde olur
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
        // Controller (adım 7) yalnız IAuthService/IRefreshTokenService/IEmailVerificationService/IGoogleAuthService arayüzlerini görür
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

    // ---------- User dolu mu (kurallar sahte yeşil değil) + Auth takibi ----------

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
    public void AuthModule_hasTypesInTheLayersImplementedSoFar_soTheRulesCheckRealTypes()
    {
        var counts = new Dictionary<string, int>
        {
            ["Security"] = Count(AuthSecurityNs),
            ["Dtos"] = Count(AuthDtosNs),
            ["Exceptions"] = Count(AuthExceptionsNs),
            ["Entities"] = Count(AuthEntitiesNs),
            ["Repositories"] = Count(AuthRepositoriesNs),
            ["Services"] = Count(AuthServicesNs),
        };

        counts.Values.Should().AllSatisfy(c => c.Should().BeGreaterThan(0));
    }

    [Fact]
    public void AuthModule_emptyLayersAreTrackedUntilTheirCodeArrives()
    {
        // Auth'un henüz boş katmanı: Controllers (adım 7). Katman dolduğu anda bu test kırılır: o katmanı buradan çıkarıp
        // yukarıdaki "hasTypes" testine taşı (katman kuralları zaten Auth'a da uygulanıyor).
        var counts = new Dictionary<string, int>
        {
            ["Controllers"] = Count(AuthControllersNs),
        };

        counts.Values.Should().AllSatisfy(c => c.Should().Be(0,
            "bu Auth katmanı artık dolu: takip listesinden çıkarılıp AuthModule_hasTypes... testine taşınmalı"));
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
