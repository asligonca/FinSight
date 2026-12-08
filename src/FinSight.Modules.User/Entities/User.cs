namespace FinSight.Modules.User.Entities;

// users tablosu. Public setter YOK: her değişiklik iş metodundan geçer (Java'daki @Setter alanları da C#'ta metod oldu, karar #7).
// created_at / updated_at'i SaveChanges interceptor'ı TimeProvider'dan yazar (Java @CreationTimestamp/@UpdateTimestamp).
internal sealed class User
{
    // EF için (Java: protected no-arg ctor)
    private User()
    {
    }

    private User(string firstName, string? lastName, string email)
    {
        FirstName = firstName ?? throw new ArgumentNullException(nameof(firstName), "isim boş olamaz");
        LastName = lastName;
        Email = email ?? throw new ArgumentNullException(nameof(email), "email boş olamaz");
    }

    public long Id { get; private set; }

    public string FirstName { get; private set; } = null!;

    public string? LastName { get; private set; }

    // Giriş adresi
    public string Email { get; private set; } = null!;

    // Doğrulanmayı bekleyen yeni adres; yoksa null
    public string? PendingEmail { get; private set; }

    public string? Phone { get; private set; }

    public DateOnly? Birthday { get; private set; }

    public bool EmailVerified { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    // ---------- Oluşturma ----------

    public static User Create(string firstName, string? lastName, string email) => new(firstName, lastName, email);

    // ---------- Profil alanları (Java @Setter karşılığı; kısmi güncellemede yalnız gönderilenler çağrılır) ----------

    public void ChangeFirstName(string firstName)
        => FirstName = firstName ?? throw new ArgumentNullException(nameof(firstName), "isim boş olamaz");

    public void ChangeLastName(string? lastName) => LastName = lastName;

    public void ChangePhone(string? phone) => Phone = phone;

    public void ChangeBirthday(DateOnly? birthday) => Birthday = birthday;

    // ---------- İş metodları ----------

    public void RequestDeletion(DateTimeOffset now)
    {
        if (DeletedAt is not null)
        {
            return; // zaten talep edilmiş, 30 günlük süre sıfırlanmasın
        }
        // timestamptz'e yalnız UTC ofsetli değer yazılabilir
        DeletedAt = now.ToUniversalTime();
    }

    public void Restore()
    {
        if (DeletedAt is null)
        {
            return; // silinmemiş hesap, geri alınacak bir şey yok
        }
        DeletedAt = null;
    }

    public void VerifyEmail() => EmailVerified = true;

    // Yeni adres doğrulanana kadar email (giriş adresi) DEĞİŞMEZ: yanlış yazılan adres hesabı kilitlemesin
    public void RequestEmailChange(string newEmail)
    {
        if (newEmail is null)
        {
            throw new ArgumentNullException(nameof(newEmail), "newEmail zorunlu");
        }
        if (Email == newEmail)
        {
            throw new ArgumentException("Yeni email mevcut email ile aynı", nameof(newEmail));
        }
        PendingEmail = newEmail;
    }

    // Yeni adresin sahibi olduğu doğrulandı (linke tıkladı): artık giriş adresi odur
    public void ConfirmPendingEmail()
    {
        if (PendingEmail is null)
        {
            throw new InvalidOperationException("Bekleyen email yok");
        }
        Email = PendingEmail;
        PendingEmail = null;
        EmailVerified = true;
    }

    // ---------- eşitlik ----------

    // Java: id null ise (henüz kaydedilmemiş) yalnız aynı nesne eşittir; hashCode sabit (id değişse de bozulmaz)
    public override bool Equals(object? obj)
    {
        if (ReferenceEquals(this, obj))
        {
            return true;
        }
        return obj is User other && Id != 0 && Id == other.Id;
    }

    public override int GetHashCode() => typeof(User).GetHashCode();
}
