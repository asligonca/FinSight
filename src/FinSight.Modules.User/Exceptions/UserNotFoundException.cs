namespace FinSight.Modules.User.Exceptions;

public sealed class UserNotFoundException(long userId) : Exception("kullanıcı bulunamadı:" + userId);
