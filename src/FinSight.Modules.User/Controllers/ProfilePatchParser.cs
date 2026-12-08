using System.Globalization;
using System.Text.Json;
using System.Text.RegularExpressions;
using FinSight.Modules.User.Dtos;
using FinSight.Modules.User.Exceptions;
using FinSight.SharedKernel.Text;

namespace FinSight.Modules.User.Controllers;

// PATCH gövdesini (ham JSON nesnesi) doğrular ve ProfileUpdate'e çevirir.
// Kurallar: gönderilmeyen alana dokunulmaz; null / boş metin = alanı temizle (firstName hariç, o zorunlu);
// listede olmayan alan (örn. email) REDDEDİLİR, sessizce yok sayılmaz.
// Java Map<String,Object> (LinkedHashMap) semantiği: alanlar BELGE SIRASIYLA işlenir; aynı anahtar tekrar ederse
// SONUNCU değer geçerlidir ama anahtar ilk göründüğü yerde kalır (hata sırası bundan etkilenir).
public sealed partial class ProfilePatchParser(TimeProvider timeProvider)
{
    internal const int NameMax = 100;
    internal static readonly DateOnly EarliestBirthday = new(1900, 1, 1);

    // E.164: + ve 7-15 rakam, ilk rakam 0 değil (users.phone kolonu 20 karakter).
    // [0-9]: Java \d yalnız ASCII'dir, .NET \d Unicode rakamlarını da kabul ederdi; \z: satır sonu payı yok (Java matches())
    [GeneratedRegex(@"^\+[1-9][0-9]{6,14}\z", RegexOptions.CultureInvariant)]
    private static partial Regex E164();

    // Java LocalDate.parse (ISO_LOCAL_DATE, katı): 4 haneli yıl işaretsiz; 5-10 haneli yıl '+' ister; '-' ile 4-10 hane (-0000 yok); ay/gün 2 hane
    [GeneratedRegex(@"^(?:(?<plus>\+)(?<big>[0-9]{5,10})|(?<minus>-)(?<neg>[0-9]{4,10})|(?<plain>[0-9]{4}))-(?<m>[0-9]{2})-(?<d>[0-9]{2})\z", RegexOptions.CultureInvariant)]
    private static partial Regex IsoLocalDate();

    public ProfileUpdate Parse(JsonElement body)
    {
        // Java: nesne olmayan gövde (dizi, metin, sayı, null) HttpMessageNotReadable -> 400 "Failed to read request".
        // JsonException ProblemDetailsMiddleware'de aynı yanıta çevrilir
        if (body.ValueKind != JsonValueKind.Object)
        {
            throw new JsonException("PATCH body must be a JSON object");
        }

        var errors = new Dictionary<string, List<string>>(StringComparer.Ordinal);
        ProfileUpdate.Change<string?>? firstName = null;
        ProfileUpdate.Change<string?>? lastName = null;
        ProfileUpdate.Change<string?>? phone = null;
        ProfileUpdate.Change<DateOnly?>? birthday = null;

        foreach (var (name, value) in ReadFields(body))
        {
            switch (name)
            {
                case "firstName":
                    firstName = ParseName(name, value, true, errors);
                    break;
                case "lastName":
                    lastName = ParseName(name, value, false, errors);
                    break;
                case "phone":
                    phone = ParsePhone(value, errors);
                    break;
                case "birthday":
                    birthday = ParseBirthday(value, errors);
                    break;
                default:
                    AddError(errors, name, "Field is unknown or cannot be updated here");
                    break;
            }
        }

        if (errors.Count > 0)
        {
            throw new ProfileValidationException(errors);
        }
        return new ProfileUpdate(firstName, lastName, phone, birthday);
    }

    // LinkedHashMap.put: var olan anahtarın değeri değişir, SIRASI değişmez
    private static List<(string Name, JsonElement Value)> ReadFields(JsonElement body)
    {
        var fields = new List<(string Name, JsonElement Value)>();
        var positions = new Dictionary<string, int>(StringComparer.Ordinal);
        foreach (var property in body.EnumerateObject())
        {
            if (positions.TryGetValue(property.Name, out var position))
            {
                fields[position] = (property.Name, property.Value);
            }
            else
            {
                positions[property.Name] = fields.Count;
                fields.Add((property.Name, property.Value));
            }
        }
        return fields;
    }

    private static ProfileUpdate.Change<string?>? ParseName(string field, JsonElement value, bool required, Dictionary<string, List<string>> errors)
    {
        var text = ReadText(field, value, errors);
        if (!text.Valid)
        {
            return null;
        }
        if (text.Value is null)
        {
            if (required)
            {
                AddError(errors, field, "First name is required");
                return null;
            }
            return new ProfileUpdate.Change<string?>(null);
        }
        if (text.Value.Length > NameMax)
        {
            AddError(errors, field, "Must be at most " + NameMax + " characters");
            return null;
        }
        return new ProfileUpdate.Change<string?>(text.Value);
    }

    private static ProfileUpdate.Change<string?>? ParsePhone(JsonElement value, Dictionary<string, List<string>> errors)
    {
        var text = ReadText("phone", value, errors);
        if (!text.Valid)
        {
            return null;
        }
        if (text.Value is null)
        {
            return new ProfileUpdate.Change<string?>(null);
        }
        if (!E164().IsMatch(text.Value))
        {
            AddError(errors, "phone", "Phone must be in E.164 format, e.g. +905551234567");
            return null;
        }
        return new ProfileUpdate.Change<string?>(text.Value);
    }

    private ProfileUpdate.Change<DateOnly?>? ParseBirthday(JsonElement value, Dictionary<string, List<string>> errors)
    {
        var text = ReadText("birthday", value, errors);
        if (!text.Valid)
        {
            return null;
        }
        if (text.Value is null)
        {
            return new ProfileUpdate.Change<DateOnly?>(null);
        }
        if (!TryParseIsoDate(text.Value, out var date))
        {
            AddError(errors, "birthday", "Birthday must be a date in YYYY-MM-DD format");
            return null;
        }

        var now = timeProvider.GetUtcNow().UtcDateTime;
        var today = new IsoDate(now.Year, now.Month, now.Day);
        if (date.CompareTo(today) >= 0)
        {
            AddError(errors, "birthday", "Birthday must be in the past");
            return null;
        }
        if (date.CompareTo(new IsoDate(1900, 1, 1)) < 0)
        {
            AddError(errors, "birthday", "Birthday is too far in the past");
            return null;
        }
        // Buraya yalnız 1900-01-01 <= tarih < bugün gelir: DateOnly aralığında
        return new ProfileUpdate.Change<DateOnly?>(new DateOnly((int)date.Year, date.Month, date.Day));
    }

    // Java'da LocalDate yıl aralığı çok geniş (±999999999); DateOnly 1-9999. Karşılaştırma için yıl long tutulur
    private readonly record struct IsoDate(long Year, int Month, int Day) : IComparable<IsoDate>
    {
        public int CompareTo(IsoDate other)
        {
            var byYear = Year.CompareTo(other.Year);
            if (byYear != 0)
            {
                return byYear;
            }
            var byMonth = Month.CompareTo(other.Month);
            return byMonth != 0 ? byMonth : Day.CompareTo(other.Day);
        }
    }

    private static bool TryParseIsoDate(string text, out IsoDate date)
    {
        date = default;
        var match = IsoLocalDate().Match(text);
        if (!match.Success)
        {
            return false;
        }

        long year;
        if (match.Groups["plus"].Success)
        {
            year = long.Parse(match.Groups["big"].Value, CultureInfo.InvariantCulture);
        }
        else if (match.Groups["minus"].Success)
        {
            year = -long.Parse(match.Groups["neg"].Value, CultureInfo.InvariantCulture);
            if (year == 0)
            {
                return false; // "-0000": eksi sıfır katı modda reddedilir
            }
        }
        else
        {
            year = long.Parse(match.Groups["plain"].Value, CultureInfo.InvariantCulture);
        }

        // Year alanı aralığı (LocalDate): ±999_999_999
        if (year is < -999_999_999 or > 999_999_999)
        {
            return false;
        }
        var month = int.Parse(match.Groups["m"].Value, CultureInfo.InvariantCulture);
        var day = int.Parse(match.Groups["d"].Value, CultureInfo.InvariantCulture);
        if (month is < 1 or > 12 || day < 1 || day > DaysInMonth(year, month))
        {
            return false; // 1995-02-30 gibi olmayan gün
        }
        date = new IsoDate(year, month, day);
        return true;
    }

    // Proleptik Gregoryen takvim (Java IsoChronology)
    private static int DaysInMonth(long year, int month) => month switch
    {
        2 => IsLeap(year) ? 29 : 28,
        4 or 6 or 9 or 11 => 30,
        _ => 31,
    };

    private static bool IsLeap(long year) => year % 4 == 0 && (year % 100 != 0 || year % 400 == 0);

    // Valid=false: metin değil (sayı, nesne, liste...), hata zaten yazıldı. Value=null: null ya da boş metin = temizle
    private readonly record struct Text(bool Valid, string? Value);

    private static Text ReadText(string field, JsonElement value, Dictionary<string, List<string>> errors)
    {
        if (value.ValueKind == JsonValueKind.Null)
        {
            return new Text(true, null);
        }
        if (value.ValueKind != JsonValueKind.String)
        {
            AddError(errors, field, "Must be a string");
            return new Text(false, null);
        }
        // Java String.trim(): U+0020 ve altındaki kontrol karakterleri
        var trimmed = JavaString.Trim(value.GetString()!);
        return new Text(true, trimmed.Length == 0 ? null : trimmed);
    }

    private static void AddError(Dictionary<string, List<string>> errors, string field, string message)
    {
        if (!errors.TryGetValue(field, out var messages))
        {
            messages = [];
            errors.Add(field, messages);
        }
        messages.Add(message);
    }
}
