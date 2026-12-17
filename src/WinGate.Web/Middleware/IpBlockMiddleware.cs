using WinGate.Web.Services;

namespace WinGate.Web.Middleware;

public class IpBlockMiddleware
{
    private readonly RequestDelegate _next;

    public IpBlockMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context)
    {
        if (context.Request.Path.StartsWithSegments("/api/auth/login") &&
            context.Request.Method == "POST")
        {
            var ip = context.Connection.RemoteIpAddress?.ToString();
            if (ip != null)
            {
                var securityService = context.RequestServices.GetRequiredService<IpSecurityService>();
                if (await securityService.IsBlockedAsync(ip))
                {
                    context.Response.StatusCode = 403;
                    context.Response.ContentType = "application/json; charset=utf-8";
                    await context.Response.WriteAsync(
                        "{\"error\":\"您的IP已被临时封禁，请稍后再试。\"}");
                    return;
                }
            }
        }

        await _next(context);
    }
}
