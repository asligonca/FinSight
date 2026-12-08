namespace FinSight.Modules.User.Dtos;

// Kısmi güncelleme (PATCH): alan null = "hiç gönderilmedi, dokunma". Gönderildiyse Change içinde değer taşınır;
// Change.Value == null "alanı temizle" demektir. (Düz null iki durumu ayıramazdı.)
public sealed record ProfileUpdate(
    ProfileUpdate.Change<string?>? FirstName,
    ProfileUpdate.Change<string?>? LastName,
    ProfileUpdate.Change<string?>? Phone,
    ProfileUpdate.Change<DateOnly?>? Birthday)
{
    public sealed record Change<T>(T Value);

    public bool IsEmpty => FirstName is null && LastName is null && Phone is null && Birthday is null;
}
