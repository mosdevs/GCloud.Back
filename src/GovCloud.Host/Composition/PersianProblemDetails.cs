using System.Diagnostics;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;

namespace GovCloud.Host;

/// <summary>
/// Rewrites RFC 9457 problem documents into safe Persian copy.
/// Server failures never keep exception text. Client messages that are already Persian are kept.
/// </summary>
internal static class PersianProblemDetails
{
    internal const string ValidationTitle = "درخواست نامعتبر است";
    internal const string ValidationDetail = "یک یا چند فیلد ورودی معتبر نیست.";
    internal const string InvalidFieldDetail = "مقدار این فیلد معتبر نیست.";
    internal const string InternalServerErrorTitle = "خطای داخلی سرور";
    internal const string InternalServerErrorDetail = "خطای غیرمنتظره رخ داد. شناسه پیگیری را به پشتیبانی بدهید.";

    private const string GenericClientTitle = "درخواست نامعتبر است";
    private const string GenericClientDetail = "درخواست قابل پردازش نیست.";
    private const string AboutBlank = "about:blank";

    private static readonly IReadOnlyDictionary<int, ClientErrorCopy> ClientErrors =
        new Dictionary<int, ClientErrorCopy>
        {
            [StatusCodes.Status400BadRequest] = new("درخواست نامعتبر است", "درخواست قابل پردازش نیست."),
            [StatusCodes.Status401Unauthorized] = new("احراز هویت انجام نشده است", "برای ادامه باید وارد شوید."),
            [StatusCodes.Status403Forbidden] = new("دسترسی مجاز نیست", "اجازه انجام این عملیات را ندارید."),
            [StatusCodes.Status404NotFound] = new("منبع پیدا نشد", "منبع درخواستی پیدا نشد."),
            [StatusCodes.Status405MethodNotAllowed] = new("روش درخواست مجاز نیست", "روش HTTP این درخواست پشتیبانی نمی‌شود."),
            [StatusCodes.Status409Conflict] = new("تعارض در درخواست", "درخواست با وضعیت فعلی در تعارض است."),
            [StatusCodes.Status415UnsupportedMediaType] = new("نوع محتوا پشتیبانی نمی‌شود", "نوع محتوای درخواست پشتیبانی نمی‌شود."),
            [StatusCodes.Status422UnprocessableEntity] = new("داده قابل پردازش نیست", "داده ارسالی قابل پردازش نیست."),
        };

    private static readonly string[] SensitiveExtensionKeys =
    [
        "exception",
        "exceptionDetails",
        "stackTrace",
        "stack",
        "innerException",
        "detail",
    ];

    internal static void Customize(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        ArgumentNullException.ThrowIfNull(context.ProblemDetails);
        ArgumentNullException.ThrowIfNull(context.HttpContext);

        var problem = context.ProblemDetails;
        var httpContext = context.HttpContext;
        var status = problem.Status ?? httpContext.Response.StatusCode;

        RemoveSensitiveExtensions(problem);
        RemoveExceptionText(problem, context.Exception);

        problem.Status = status;
        problem.Instance ??= httpContext.Request.Path.Value;
        problem.Extensions["traceId"] = Activity.Current?.Id ?? httpContext.TraceIdentifier;

        if (status >= StatusCodes.Status500InternalServerError)
        {
            problem.Title = InternalServerErrorTitle;
            problem.Detail = InternalServerErrorDetail;
            problem.Type ??= AboutBlank;
            return;
        }

        if (problem is HttpValidationProblemDetails validation)
        {
            ApplyCopy(problem, ValidationTitle, ValidationDetail);
            SanitizeValidationErrors(validation);
            problem.Type ??= AboutBlank;
            return;
        }

        if (ClientErrors.TryGetValue(status, out var copy))
        {
            ApplyCopy(problem, copy.Title, copy.Detail);
        }
        else
        {
            ApplyCopy(problem, GenericClientTitle, GenericClientDetail);
        }

        problem.Type ??= AboutBlank;
    }

    private static void ApplyCopy(ProblemDetails problem, string title, string detail)
    {
        if (!IsSafePersian(problem.Title))
        {
            problem.Title = title;
        }

        if (!IsSafePersian(problem.Detail))
        {
            problem.Detail = detail;
        }
    }

    private static void SanitizeValidationErrors(HttpValidationProblemDetails problem)
    {
        if (problem.Errors.Count == 0)
        {
            return;
        }

        var sanitized = new Dictionary<string, string[]>(problem.Errors.Count, StringComparer.Ordinal);
        foreach (var (key, messages) in problem.Errors)
        {
            var next = new string[messages.Length];
            for (var index = 0; index < messages.Length; index++)
            {
                var message = messages[index];
                next[index] = IsSafePersian(message) ? message : InvalidFieldDetail;
            }

            sanitized[key] = next;
        }

        problem.Errors = sanitized;
    }

    private static void RemoveSensitiveExtensions(ProblemDetails problem)
    {
        foreach (var key in problem.Extensions.Keys.ToArray())
        {
            if (IsSensitiveExtensionKey(key) || problem.Extensions[key] is Exception)
            {
                problem.Extensions.Remove(key);
            }
        }
    }

    private static void RemoveExceptionText(ProblemDetails problem, Exception? exception)
    {
        if (exception is null || string.IsNullOrEmpty(exception.Message))
        {
            return;
        }

        if (string.Equals(problem.Detail, exception.Message, StringComparison.Ordinal)
            || problem.Detail?.Contains(exception.Message, StringComparison.Ordinal) == true)
        {
            problem.Detail = null;
        }

        foreach (var key in problem.Extensions.Keys.ToArray())
        {
            if (problem.Extensions[key] is string text
                && text.Contains(exception.Message, StringComparison.Ordinal))
            {
                problem.Extensions.Remove(key);
            }
        }
    }

    private static bool IsSensitiveExtensionKey(string key)
    {
        foreach (var sensitiveKey in SensitiveExtensionKeys)
        {
            if (string.Equals(key, sensitiveKey, StringComparison.OrdinalIgnoreCase))
            {
                return true;
            }
        }

        return false;
    }

    private static bool IsSafePersian(string? value)
    {
        if (string.IsNullOrWhiteSpace(value) || ContainsSensitiveText(value))
        {
            return false;
        }

        foreach (var character in value)
        {
            if (character is >= '\u0600' and <= '\u06FF')
            {
                return true;
            }
        }

        return false;
    }

    private static bool ContainsSensitiveText(string value)
    {
        return value.Contains("Exception", StringComparison.Ordinal)
            || value.Contains("stack", StringComparison.OrdinalIgnoreCase)
            || value.Contains("Sql", StringComparison.OrdinalIgnoreCase)
            || value.Contains("Npgsql", StringComparison.OrdinalIgnoreCase)
            || value.Contains("SELECT", StringComparison.OrdinalIgnoreCase)
            || value.Contains("INSERT", StringComparison.OrdinalIgnoreCase)
            || value.Contains("UPDATE", StringComparison.OrdinalIgnoreCase)
            || value.Contains("DELETE", StringComparison.OrdinalIgnoreCase)
            || value.Contains("syntax error", StringComparison.OrdinalIgnoreCase)
            || value.Contains(" at ", StringComparison.Ordinal)
            || value.Contains("System.", StringComparison.Ordinal)
            || value.Contains("Microsoft.", StringComparison.Ordinal);
    }

    private readonly record struct ClientErrorCopy(string Title, string Detail);
}
