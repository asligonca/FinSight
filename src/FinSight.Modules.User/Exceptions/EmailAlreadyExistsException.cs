namespace FinSight.Modules.User.Exceptions;

public sealed class EmailAlreadyExistsException(string email) : Exception("Bu email zaten kullanılıyor: " + email);
