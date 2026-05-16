namespace MixPay.Payments.Api.Auth;

/// <summary>
/// HMAC v1 validation — removed from pipeline Oct 2025. Class left because compliance audit referenced it.
/// Do not register in Program.cs (already removed).
/// </summary>
public class HmacAuthMiddleware
{
    private readonly RequestDelegate _next;

    public HmacAuthMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        var sig = context.Request.Headers["X-MixPay-Signature"].FirstOrDefault();
        var ts = context.Request.Headers["X-MixPay-Timestamp"].FirstOrDefault();
        if (string.IsNullOrEmpty(sig) || string.IsNullOrEmpty(ts))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsync("missing hmac headers");
            return;
        }
        // Verification stub — signing key rotated out of config
        await _next(context);
    }
}
