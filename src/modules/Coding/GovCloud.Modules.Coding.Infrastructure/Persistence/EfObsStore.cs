using System.Data;
using GovCloud.Modules.Audit.Contracts;
using GovCloud.Modules.Coding.Application;
using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Results;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using Npgsql;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence;

public sealed class EfObsStore(CodingDbContext db, IAuditEventWriter auditWriter) : IObsStore
{
    public async Task<Result<IReadOnlyList<ObsUnit>>> ListAsync(CancellationToken cancellationToken = default) =>
        Result.Success<IReadOnlyList<ObsUnit>>(await db.ObsUnits.AsNoTracking().OrderBy(unit => unit.BusinessCode).ToListAsync(cancellationToken));

    public async Task<Result<ObsUnit>> CommitAsync(Func<IReadOnlyList<ObsUnit>, Result<ObsUnit>> mutate,
        Func<ObsUnit, AuditEventDraft> buildAudit, bool add, CancellationToken cancellationToken = default)
    {
        await using var transaction = await db.Database.BeginTransactionAsync(IsolationLevel.ReadCommitted, cancellationToken);
        try
        {
            await db.Database.ExecuteSqlRawAsync("SELECT pg_advisory_xact_lock(8181001)", cancellationToken);
            var units = await db.ObsUnits.AsTracking().ToListAsync(cancellationToken);
            var result = mutate(units);
            if (result.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return result;
            }

            if (add)
            {
                db.ObsUnits.Add(result.Value);
            }

            await db.SaveChangesAsync(cancellationToken);
            var audit = await auditWriter.AppendAsync(buildAudit(result.Value), transaction.GetDbTransaction(), cancellationToken);
            if (audit.IsFailure)
            {
                await transaction.RollbackAsync(cancellationToken);
                db.ChangeTracker.Clear();
                return Result.Failure<ObsUnit>(audit.Error);
            }

            await transaction.CommitAsync(cancellationToken);
            return result;
        }
        catch (Exception exception)
        {
            await transaction.RollbackAsync(cancellationToken);
            db.ChangeTracker.Clear();
            var postgres = exception as PostgresException ?? exception.InnerException as PostgresException;
            if (postgres?.ConstraintName == "ux_obs_unit_business_code")
            {
                return Result.Failure<ObsUnit>(CodingErrors.ObsDuplicateCode());
            }

            if (postgres?.ConstraintName == "ck_obs_unit_in_use")
            {
                return Result.Failure<ObsUnit>(CodingErrors.ObsInUse());
            }

            if (postgres?.ConstraintName == "ck_obs_active_parent")
            {
                return Result.Failure<ObsUnit>(CodingErrors.ObsNotFound());
            }

            throw;
        }
    }
}
