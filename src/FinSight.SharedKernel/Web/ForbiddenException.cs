namespace FinSight.SharedKernel.Web;

// Spring AccessDeniedException karşılığı: kimlik belli, yetki yok -> 403 "Forbidden" / "You do not have permission to access this resource".
// Örn. X-Requested-With başlığı olmayan istek (controller'da fırlatılır).
public sealed class ForbiddenException : Exception
{
    public ForbiddenException()
        : base("Access denied")
    {
    }

    public ForbiddenException(string message)
        : base(message)
    {
    }
}
