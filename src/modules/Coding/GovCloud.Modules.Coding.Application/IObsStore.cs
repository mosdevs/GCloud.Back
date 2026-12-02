using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Results;

namespace GovCloud.Modules.Coding.Application;

public interface IObsStore
{
    Task<Result<IReadOnlyList<ObsUnit>>> ListAsync(CancellationToken cancellationToken = default);

    Task<Result<ObsUnit>> CommitAsync(
        Func<IReadOnlyList<ObsUnit>, Result<ObsUnit>> mutate,
        Func<ObsUnit, AuditEventDraft> buildAudit,
        bool add,
        CancellationToken cancellationToken = default);
}
