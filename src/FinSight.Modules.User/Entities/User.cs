namespace FinSight.Modules.User.Entities;

internal sealed class User
{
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

    public string Email { get; private set; } = null!;

    public string? PendingEmail { get; private set; }

    public string? Phone { get; private set; }

    public DateOnly? Birthday { get; private set; }

    public bool EmailVerified { get; private set; }

    public DateTimeOffset? DeletedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static User Create(string firstName, string? lastName, string email) => new(firstName, lastName, email);

    public void ChangeFirstName(string firstName)
        => FirstName = firstName ?? throw new ArgumentNullException(nameof(firstName), "isim boş olamaz");

    public void ChangeLastName(string? lastName) => LastName = lastName;

    public void ChangePhone(string? phone) => Phone = phone;

    public void ChangeBirthday(DateOnly? birthday) => Birthday = birthday;

    public void RequestDeletion(DateTimeOffset now)
    {
        if (DeletedAt is not null)
        {
            return;
        }
        DeletedAt = now.ToUniversalTime();
    }

    public void Restore()
    {
        if (DeletedAt is null)
        {
            return;
        }
        DeletedAt = null;
    }

    public void VerifyEmail() => EmailVerified = true;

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
