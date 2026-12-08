namespace FinSight.SharedKernel.Security;

// Java'da controller `@AuthenticationPrincipal Jwt jwt` alır ve Long.valueOf(jwt.getSubject()) ile kullanıcıyı bulur.
// Kim olduğun SADECE imzalı token'dan gelir (URL/gövdeden değil). Controller JWT'yi bilmesin diye bu soyutlama var;
// uygulaması Api'de (JWT 'sub' claim'i), testlerde sahte kimlik doğrulama şemasından beslenir.
public interface ICurrentUser
{
    // Kimliği doğrulanmış kullanıcının id'si. Kimlik yok ya da 'sub' sayı değilse InvalidOperationException (Java: NumberFormatException -> 500)
    long UserId { get; }
}
