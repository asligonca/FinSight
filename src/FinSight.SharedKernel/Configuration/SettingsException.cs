namespace FinSight.SharedKernel.Configuration;

// Ayar hatası mesajları ayarın ADINI taşır, DEĞERİNİ asla: JWT_SECRET / DB_PASSWORD loga ve hata çıktısına sızmasın.
public sealed class SettingsException(string message, Exception? inner = null) : Exception(message, inner);
