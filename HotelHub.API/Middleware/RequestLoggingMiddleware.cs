using System.Diagnostics;

namespace HotelHub.API.Middleware;

// The "reception log book": one line in, one line out (status + time + user).
public class RequestLoggingMiddleware
{
    private readonly RequestDelegate _next;
    private readonly ILogger<RequestLoggingMiddleware> _logger;

    public RequestLoggingMiddleware(RequestDelegate next, ILogger<RequestLoggingMiddleware> logger)
    {
        _next = next;
        _logger = logger;
    }

    public async Task InvokeAsync(HttpContext context)
    {
        var stopwatch = Stopwatch.StartNew();
        _logger.LogInformation("--> {Method} {Path}", context.Request.Method, context.Request.Path);

        await _next(context);

        stopwatch.Stop();
        string user = context.User.Identity?.IsAuthenticated == true
            ? context.User.Identity.Name ?? "unknown"
            : "anonymous";

        _logger.LogInformation("<-- {Method} {Path} | {StatusCode} | user: {User} | {Elapsed} ms",
            context.Request.Method, context.Request.Path,
            context.Response.StatusCode, user, stopwatch.ElapsedMilliseconds);
    }
}