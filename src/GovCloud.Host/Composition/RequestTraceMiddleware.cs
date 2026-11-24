using System.Diagnostics;

namespace GovCloud.Host;

internal sealed class RequestTraceMiddleware(RequestDelegate next)
{
    public async Task InvokeAsync(HttpContext context, RequestTrace requestTrace)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(requestTrace);

        requestTrace.TraceId = Activity.Current?.Id ?? context.TraceIdentifier;
        await next(context);
    }
}
