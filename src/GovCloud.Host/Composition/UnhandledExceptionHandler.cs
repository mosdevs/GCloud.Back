using System.Diagnostics;
using Microsoft.AspNetCore.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GovCloud.Host;

/// <summary>
/// Turns unhandled exceptions into RFC 9457 JSON. The response never includes
/// <see cref="Exception.Message"/>, which may contain SQL or other internal text.
/// </summary>
internal sealed class UnhandledExceptionHandler(
    IProblemDetailsService problemDetailsService,
    ILogger<UnhandledExceptionHandler> logger) : IExceptionHandler
{
    public async ValueTask<bool> TryHandleAsync(
        HttpContext httpContext,
        Exception exception,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(httpContext);
        ArgumentNullException.ThrowIfNull(exception);

        if (httpContext.Response.HasStarted)
        {
            return true;
        }

        var statusCode = ResolveStatusCode(exception);
        var traceId = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        logger.LogError(
            exception,
            "Unhandled exception while processing {Method} {Path}. TraceId: {TraceId}",
            httpContext.Request.Method,
            httpContext.Request.Path.Value,
            traceId);

        httpContext.Response.StatusCode = statusCode;

        var problem = new ProblemDetails
        {
            Status = statusCode,
            Instance = httpContext.Request.Path.Value,
        };
        var problemContext = new ProblemDetailsContext
        {
            HttpContext = httpContext,
            ProblemDetails = problem,
        };

        // Fill Persian copy before the writer runs so a rejected Accept header
        // still cannot fall back to exception text.
        PersianProblemDetails.Customize(problemContext);

        var written = await problemDetailsService.TryWriteAsync(problemContext).ConfigureAwait(false);

        if (!written && !httpContext.Response.HasStarted)
        {
            await httpContext.Response.WriteAsJsonAsync(
                problem,
                options: null,
                contentType: "application/problem+json",
                cancellationToken).ConfigureAwait(false);
        }

        return true;
    }

    private static int ResolveStatusCode(Exception exception)
    {
        if (exception is BadHttpRequestException badRequest
            && badRequest.StatusCode >= StatusCodes.Status400BadRequest
            && badRequest.StatusCode < StatusCodes.Status500InternalServerError)
        {
            return badRequest.StatusCode;
        }

        return StatusCodes.Status500InternalServerError;
    }
}
