namespace FleetDesk.Api.Security;

public static class SecurityMiddleware
{
    public const string CsrfHeader = "X-FleetDesk-Request";

    /// <summary>Adds browser security headers to every response.</summary>
    public static IApplicationBuilder UseSecurityHeaders(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var h = ctx.Response.Headers;
        // Swagger UI needs inline styles and data: icons; everything else keeps the strict policy.
        h["Content-Security-Policy"] = ctx.Request.Path.StartsWithSegments("/swagger")
            ? "default-src 'self'; style-src 'self' 'unsafe-inline'; img-src 'self' data:; frame-ancestors 'none'; form-action 'self'"
            : "default-src 'self'; frame-ancestors 'none'; form-action 'self'";
        h["X-Frame-Options"] = "DENY";
        h["X-Content-Type-Options"] = "nosniff";
        h["Referrer-Policy"] = "no-referrer";
        await next();
    });

    /// <summary>
    /// CSRF defence for the cookie-authenticated API: state-changing requests must carry a custom header.
    /// Browsers will not send custom headers cross-site without a CORS preflight, which this API never allows.
    /// </summary>
    public static IApplicationBuilder UseCsrfHeaderCheck(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        bool unsafeMethod = !HttpMethods.IsGet(ctx.Request.Method) && !HttpMethods.IsHead(ctx.Request.Method)
                            && !HttpMethods.IsOptions(ctx.Request.Method);
        if (unsafeMethod && ctx.Request.Path.StartsWithSegments("/api") && !ctx.Request.Headers.ContainsKey(CsrfHeader))
        {
            ctx.Response.StatusCode = StatusCodes.Status400BadRequest;
            await ctx.Response.WriteAsJsonAsync(new { error = $"Missing {CsrfHeader} header." });
            return;
        }
        await next();
    });
}
