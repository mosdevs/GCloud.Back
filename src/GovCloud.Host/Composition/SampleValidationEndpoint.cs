using System.ComponentModel.DataAnnotations;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace GovCloud.Host;

/// <summary>
/// Stage 1 scaffold (P012). Proves Persian validation Problem Details.
/// Not a business module; the host only wires the route.
/// </summary>
internal static class SampleValidationEndpoint
{
    internal const string Route = "/api/v1/samples/validation";

    public static IEndpointRouteBuilder MapSampleValidationEndpoint(this IEndpointRouteBuilder endpoints)
    {
        ArgumentNullException.ThrowIfNull(endpoints);

        endpoints.MapPost(Route, Handle)
            .WithName("ValidateSample")
            .WithTags("نمونه")
            .WithSummary("اعتبارسنجی نمونه")
            .WithDescription(
                "ورودی نمونه را بررسی می‌کند. خطای اعتبارسنجی به‌صورت Problem Details فارسی برمی‌گردد. این مسیر منطق کسب‌وکار نیست.")
            .RequireAuthorization()
            .Produces(StatusCodes.Status204NoContent)
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status401Unauthorized);

        return endpoints;
    }

    private static IResult Handle(SampleValidationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var results = new List<ValidationResult>();
        if (Validator.TryValidateObject(
            request,
            new ValidationContext(request),
            results,
            validateAllProperties: true))
        {
            return Results.NoContent();
        }

        return Results.ValidationProblem(ToErrorDictionary(results));
    }

    private static Dictionary<string, string[]> ToErrorDictionary(List<ValidationResult> results)
    {
        var errors = new Dictionary<string, string[]>(StringComparer.Ordinal);
        foreach (var result in results)
        {
            var message = string.IsNullOrWhiteSpace(result.ErrorMessage)
                ? PersianProblemDetails.InvalidFieldDetail
                : result.ErrorMessage;
            var members = result.MemberNames.ToArray();
            if (members.Length == 0)
            {
                AddError(errors, string.Empty, message);
                continue;
            }

            foreach (var member in members)
            {
                AddError(errors, member, message);
            }
        }

        return errors;
    }

    private static void AddError(Dictionary<string, string[]> errors, string key, string message)
    {
        if (errors.TryGetValue(key, out var existing))
        {
            var grown = new string[existing.Length + 1];
            existing.CopyTo(grown, 0);
            grown[^1] = message;
            errors[key] = grown;
            return;
        }

        errors[key] = [message];
    }
}

internal sealed class SampleValidationRequest
{
    [Required(ErrorMessage = "نام الزامی است.")]
    public string? Name { get; init; }
}
