using GovCloud.Modules.Identity.Application;
using GovCloud.Modules.Identity.Contracts;
using GovCloud.SharedKernel.Results;
using MassTransit;
using Microsoft.Extensions.Logging;

namespace GovCloud.Host;

/// <summary>
/// Thin MassTransit adapter. Business rules live in <see cref="IContractEndedHandler"/>.
/// Registered only when outbox publishing is enabled.
/// </summary>
internal sealed class ContractEndedConsumer(
    IContractEndedHandler handler,
    ILogger<ContractEndedConsumer> logger) : IConsumer<ContractEnded>
{
    public async Task Consume(ConsumeContext<ContractEnded> context)
    {
        ArgumentNullException.ThrowIfNull(context);

        context.Headers.TryGetHeader("traceId", out var traceHeader);
        var traceId = traceHeader as string;

        var result = await handler.HandleAsync(context.Message, traceId, context.CancellationToken);
        if (result.IsSuccess)
        {
            return;
        }

        if (string.Equals(result.Error.Code, CommonErrors.RequiredFieldCode, StringComparison.Ordinal))
        {
            logger.LogError(
                "ContractEnded message rejected. ErrorCode={ErrorCode}",
                result.Error.Code);
            return;
        }

        logger.LogWarning(
            "ContractEnded handling incomplete. ErrorCode={ErrorCode}",
            result.Error.Code);
        throw new InvalidOperationException(result.Error.Code);
    }
}
