namespace FinSight.Modules.Auth.Security;

// Java PasswordEncoder (BCryptPasswordEncoder) karşılığı
public interface IPasswordHasher
{
    // BCrypt, work factor 10, `$2a$` biçimi (Spring ile uyumlu). 72 BAYT (UTF-8) üstü şifre ArgumentException
    string Hash(string rawPassword);

    // hash == null: kullanıcı ya da LOCAL kimliği yok. Yine de sahte bir hash'e karşı doğrulama yapılır (aynı süre) ve false döner;
    // böylece "kayıtlı değil" ile "yanlış şifre" cevap SÜRESİNDEN ayırt edilemez (user enumeration)
    bool Verify(string rawPassword, string? hash);
}
