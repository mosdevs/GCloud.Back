using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;

namespace GovCloud.SharedKernel.Classification;

/// <summary>
/// Host logging entry point for ACC-03 redaction.
/// </summary>
public static class SensitiveFinancialFieldRedactionExtensions
{
    /// <summary>
    /// Wraps logger providers already on <paramref name="builder"/>. Call this after the default providers
    /// and after modules register their own. Request-log scopes and message state are stripped only when
    /// they use a name from <see cref="SensitiveFinancialFields"/>, the compact <c>ContractAmount</c> form,
    /// or a bare <c>Amount</c> property. Matching values are omitted.
    /// </summary>
    public static ILoggingBuilder AddSensitiveFinancialFieldRedaction(this ILoggingBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        var existing = new List<ServiceDescriptor>();
        foreach (var descriptor in builder.Services)
        {
            if (descriptor.ServiceType == typeof(ILoggerProvider))
            {
                existing.Add(descriptor);
            }
        }

        foreach (var descriptor in existing)
        {
            builder.Services.Remove(descriptor);
        }

        foreach (var descriptor in existing)
        {
            var captured = descriptor;
            builder.Services.AddSingleton<ILoggerProvider>(services =>
                new RedactingLoggerProvider(ResolveProvider(services, captured),
                    ownsInner: captured.ImplementationInstance is null));
        }

        return builder;
    }

    private static ILoggerProvider ResolveProvider(IServiceProvider services, ServiceDescriptor descriptor)
    {
        if (descriptor.ImplementationInstance is ILoggerProvider instance)
        {
            return instance;
        }

        if (descriptor.ImplementationFactory is not null)
        {
            return (ILoggerProvider)descriptor.ImplementationFactory(services);
        }

        if (descriptor.ImplementationType is not null)
        {
            return (ILoggerProvider)ActivatorUtilities.CreateInstance(services, descriptor.ImplementationType);
        }

        throw new InvalidOperationException("Logger provider registration has no implementation.");
    }
}
