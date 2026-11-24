using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Mvc.ApiExplorer;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.OpenApi;

namespace GovCloud.Host;

/// <summary>
/// Publishes an OpenAPI 3 document generated from the mapped HTTP endpoints.
/// The document route itself stays anonymous; included API operations declare bearer JWT.
/// </summary>
internal static class GovCloudOpenApiExtensions
{
    internal const string DocumentName = "v1";
    internal const string DocumentPath = "/openapi/v1.json";
    internal const string DocumentTitle = "GovCloud";
    internal const string DocumentDescription =
        "قرارداد HTTP نسخه ۱. این سند از endpointهای ثبت‌شده تولید می‌شود و منطق کسب‌وکار میزبان را شرح نمی‌دهد.";
    internal const string BearerSchemeId = "bearer";

    public static IServiceCollection AddGovCloudOpenApi(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddOpenApi(DocumentName, options =>
        {
            // OpenAPI 3.1. The document's patch (3.1.x) is whatever Microsoft.OpenApi serializes.
            options.OpenApiVersion = OpenApiSpecVersion.OpenApi3_1;
            options.ShouldInclude = IncludeVersionedApi;
            options.AddDocumentTransformer(DescribeDocument);
        });

        return services;
    }

    public static WebApplication MapGovCloudOpenApi(this WebApplication app)
    {
        ArgumentNullException.ThrowIfNull(app);

        app.MapOpenApi().AllowAnonymous().ExcludeFromDescription();

        return app;
    }

    private static bool IncludeVersionedApi(ApiDescription description)
    {
        ArgumentNullException.ThrowIfNull(description);

        var path = description.RelativePath;
        if (string.IsNullOrEmpty(path))
        {
            return false;
        }

        if (path[0] == '/')
        {
            path = path[1..];
        }

        return path.StartsWith("api/", StringComparison.OrdinalIgnoreCase);
    }

    private static Task DescribeDocument(
        OpenApiDocument document,
        OpenApiDocumentTransformerContext context,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);
        ArgumentNullException.ThrowIfNull(context);
        cancellationToken.ThrowIfCancellationRequested();

        document.Info ??= new OpenApiInfo();
        document.Info.Title = DocumentTitle;
        document.Info.Version = DocumentName;
        document.Info.Description = DocumentDescription;

        document.Components ??= new OpenApiComponents();
        document.Components.SecuritySchemes ??= new Dictionary<string, IOpenApiSecurityScheme>();
        document.Components.SecuritySchemes[BearerSchemeId] = new OpenApiSecurityScheme
        {
            Type = SecuritySchemeType.Http,
            Scheme = "bearer",
            BearerFormat = "JWT",
            Description = "JWT صادرشده توسط Keycloak. نقش کسب‌وکار از پایگاه محلی خوانده می‌شود.",
        };

        // Document-scoped requirement: every included API operation needs bearer JWT.
        // OpenApiSecuritySchemeReference must be anchored to this document or serialization emits {}.
        document.Security ??= [];
        document.Security.Add(new OpenApiSecurityRequirement
        {
            [new OpenApiSecuritySchemeReference(BearerSchemeId, document)] = [],
        });

        return Task.CompletedTask;
    }
}
