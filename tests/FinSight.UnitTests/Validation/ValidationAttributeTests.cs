using FinSight.SharedKernel.Validation;

namespace FinSight.UnitTests.Validation;

public class ValidationAttributeTests
{
    // ---- @NotBlank ----

    [Theory]
    [InlineData(null, false)]
    [InlineData("", false)]
    [InlineData("   ", false)]
    [InlineData("\t\n", false)]
    [InlineData("\u0001", false)]          // trim() ≤ U+0020 atar
    [InlineData("a", true)]
    [InlineData(" a ", true)]
    [InlineData(" ", true)]           // NBSP trim() ile atılmaz: NotBlank GEÇERLİ sayar (Java'daki gibi)
    [InlineData(" ", true)]
    public void NotBlank_followsJavaTrimSemantics(string? value, bool valid)
    {
        new NotBlankAttribute("m").IsValid(value).Should().Be(valid);
    }

    // ---- @Size ----

    [Theory]
    [InlineData(null, true)]               // null geçerli
    [InlineData("", false)]                // min=1
    [InlineData("a", true)]
    [InlineData("aaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaaa", false)]
    public void Size_minOneMax100_nullIsValid(string? value, bool valid)
    {
        new SizeAttribute("m") { Min = 1, Max = 100 }.IsValid(value).Should().Be(valid);
    }

    [Fact]
    public void Size_boundariesAreInclusive()
    {
        var size = new SizeAttribute("m") { Min = 15, Max = 72 };

        size.IsValid(new string('a', 14)).Should().BeFalse();
        size.IsValid(new string('a', 15)).Should().BeTrue();
        size.IsValid(new string('a', 72)).Should().BeTrue();
        size.IsValid(new string('a', 73)).Should().BeFalse();
    }

    [Fact]
    public void Size_countsUtf16CodeUnitsLikeJavaStringLength()
    {
        // 😀 Java'da length() = 2
        new SizeAttribute("m") { Max = 1 }.IsValid("😀").Should().BeFalse();
        new SizeAttribute("m") { Max = 2 }.IsValid("😀").Should().BeTrue();
    }

    // ---- @AssertTrue ----

    [Theory]
    [InlineData(true, true)]
    [InlineData(false, false)]
    [InlineData(null, true)]
    public void AssertTrue_nullIsValid(bool? value, bool valid)
    {
        new AssertTrueAttribute("m").IsValid(value).Should().Be(valid);
    }

    // ---- @Email (Hibernate Validator) ----

    [Theory]
    [InlineData("ayse@example.com")]
    [InlineData("ayse.yilmaz@example.com")]
    [InlineData("ayse+tag@example.co.uk")]
    [InlineData("a@b")]                                   // TLD zorunlu değil
    [InlineData("user@localhost")]
    [InlineData("o'brien@example.com")]
    [InlineData("a_b-c@sub.example-site.org")]
    [InlineData("\"quoted local\"@example.com")]          // tırnaklı yerel kısım
    [InlineData("\"a@b\"@example.com")]                   // '@' tırnak içinde
    [InlineData("user@[192.168.0.1]")]
    [InlineData("user@[IPv6:2001:db8::1]")]
    [InlineData("üser@example.com")]                      // yerel kısımda \u0080-￿
    [InlineData("ayse@bücher.example")]                   // IDN alan adı
    [InlineData("AYSE@EXAMPLE.COM")]
    [InlineData("1@2.3")]
    [InlineData("")]                                      // boş geçerli (NotBlank ayrı bakar)
    [InlineData(null)]
    public void Email_valid(string? value)
    {
        new EmailAttribute("m").IsValid(value).Should().BeTrue(because: value);
    }

    [Theory]
    [InlineData("plainaddress")]
    [InlineData("@example.com")]
    [InlineData("user@")]
    [InlineData("user@.com")]
    [InlineData("user@example.")]                         // sondaki nokta
    [InlineData("user@example..com")]
    [InlineData(".user@example.com")]
    [InlineData("user.@example.com")]
    [InlineData("us..er@example.com")]
    [InlineData("us er@example.com")]
    [InlineData("user@exa mple.com")]
    [InlineData("user@-example.com")]
    [InlineData("user@example-.com")]
    [InlineData("user@[999.1.1.1]")]
    [InlineData("user@[1.2.3]")]
    [InlineData("user@[IPv6:zzzz]")]
    [InlineData("user@exam_ple.com")]
    [InlineData("user name@example.com")]
    [InlineData("user@@example.com")]
    [InlineData("us(er@example.com")]
    [InlineData("<user>@example.com")]
    public void Email_invalid(string value)
    {
        new EmailAttribute("m").IsValid(value).Should().BeFalse(because: value);
    }

    [Fact]
    public void Email_localPartLongerThan64_isInvalid()
    {
        new EmailAttribute("m").IsValid(new string('a', 64) + "@example.com").Should().BeTrue();
        new EmailAttribute("m").IsValid(new string('a', 65) + "@example.com").Should().BeFalse();
    }

    [Fact]
    public void Email_domainLongerThan255_isInvalid()
    {
        var label = new string('a', 63);
        var ok = $"{label}.{label}.{label}.{new string('a', 61)}";   // 63*3 + 3 nokta + 61 = 253
        var tooLong = ok + ".abc";                                   // 257

        new EmailAttribute("m").IsValid("u@" + ok).Should().BeTrue();
        new EmailAttribute("m").IsValid("u@" + tooLong).Should().BeFalse();
    }

    [Fact]
    public void Email_labelLongerThan63_isInvalid()
    {
        // IDN.toASCII 63 baytı aşan etiketi reddeder
        new EmailAttribute("m").IsValid("u@" + new string('a', 64) + ".com").Should().BeFalse();
    }

    [Fact]
    public void Email_pathologicalDomain_returnsQuicklyWithoutBacktrackingBlowup()
    {
        var evil = "u@" + new string('a', 60) + "-" + new string('-', 3000) + "!";
        var watch = System.Diagnostics.Stopwatch.StartNew();

        new EmailAttribute("m").IsValid(evil).Should().BeFalse();

        watch.Elapsed.Should().BeLessThan(TimeSpan.FromSeconds(2));
    }

    [Fact]
    public void Attributes_exposeMessage()
    {
        new NotBlankAttribute("First name is required").Message.Should().Be("First name is required");
    }
}
