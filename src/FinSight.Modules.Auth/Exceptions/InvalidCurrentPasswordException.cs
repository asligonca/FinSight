namespace FinSight.Modules.Auth.Exceptions;

// Giriş yapmış kullanıcı, hassas işlem için mevcut şifresini yanlış girdi.
// 401 DEĞİL (400): 401 "token geçersiz" demektir, frontend oturumu kapatır/yenilemeye çalışır
public sealed class InvalidCurrentPasswordException() : Exception("Mevcut şifre yanlış");
