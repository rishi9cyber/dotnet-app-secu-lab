using System.Security.Claims;

namespace SecurityLab.Api;

public sealed record DocumentScope(string Subject, string TenantId)
{
    public static DocumentScope? FromClaims(ClaimsPrincipal principal)
    {
        // Only validated bearer-token claims are accepted in the API.
        var subject = principal.FindFirst("sub")?.Value;
        var tenantId = principal.FindFirst("tenant_id")?.Value;
        if (string.IsNullOrWhiteSpace(subject) || string.IsNullOrWhiteSpace(tenantId))
            return null;
        return new DocumentScope(subject, tenantId);
    }
}
