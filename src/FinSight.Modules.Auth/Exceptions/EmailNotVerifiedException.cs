namespace FinSight.Modules.Auth.Exceptions;

// Doğrulanmış email gerektiren işlem, doğrulanmamış kullanıcıdan geldi
public sealed class EmailNotVerifiedException() : Exception("Bu işlem için email doğrulaması gerekli");
