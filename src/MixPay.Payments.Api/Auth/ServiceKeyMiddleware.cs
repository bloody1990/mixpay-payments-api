namespace MixPay.Payments.Api.Auth;

/// <summary>
/// Validates X-MixPay-Service-Key on internal routes invoked by admin-api.
/// </summary>
public class ServiceKeyMiddleware
{
    private readonly RequestDelegate _next;
    private readonly string _expectedKey;

    public ServiceKeyMiddleware(RequestDelegate next, IConfiguration config)
    {
        _next = next;
        _expectedKey = config["MixPay:ServiceKey"] ?? "";
    }

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/internal"))
        {
            var key = context.Request.Headers["X-MixPay-Service-Key"].FirstOrDefault();
            if (key != _expectedKey)
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                await context.Response.WriteAsJsonAsync(new { error = "Invalid service key" });
                return;
            }
        }

        await _next(context);
    }
}
