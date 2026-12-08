namespace FinSight.SharedKernel.Web;

public static class RequestLimits
{
    // Kestrel MaxRequestBodySize: JSON ve verify-email form gövdeleri için fazlasıyla yeterli
    public const long MaxBodyBytes = 1024 * 1024;
}
