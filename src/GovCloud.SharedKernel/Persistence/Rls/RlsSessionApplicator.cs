using System.Data.Common;

namespace GovCloud.SharedKernel.Persistence.Rls;

public sealed class RlsSessionApplicator : IRlsSessionApplicator
{
    public static IRlsSessionApplicator Instance { get; } = new RlsSessionApplicator();

    public async Task ApplyAsync(
        DbConnection connection,
        DbTransaction transaction,
        RlsSessionContext session,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(session);

        if (connection.State != System.Data.ConnectionState.Open)
        {
            throw new InvalidOperationException("Connection must be open before applying the RLS session.");
        }

        if (transaction.Connection is null)
        {
            throw new InvalidOperationException("RLS session settings require an open transaction.");
        }

        if (!ReferenceEquals(transaction.Connection, connection))
        {
            throw new InvalidOperationException("The transaction does not belong to this connection.");
        }

        await using var command = connection.CreateCommand();
        command.Transaction = transaction;
        command.CommandText = """
            SELECT set_config(@user_id_guc, @user_id, true),
                   set_config(@allowed_guc, @allowed_subprojects, true),
                   set_config(@programs_guc, @allowed_programs, true),
                   set_config(@classification_guc, @max_classification, true),
                   set_config(@auditor_guc, @is_auditor, true)
            """;
        Add(command, "user_id_guc", RlsGucs.UserId);
        Add(command, "user_id", session.UserIdSetting);
        Add(command, "allowed_guc", RlsGucs.AllowedSubprojects);
        Add(command, "allowed_subprojects", session.AllowedSubprojectsSetting);
        Add(command, "programs_guc", RlsGucs.AllowedPrograms);
        Add(command, "allowed_programs", session.AllowedProgramsSetting);
        Add(command, "classification_guc", RlsGucs.MaxClassification);
        Add(command, "max_classification", session.MaxClassification);
        Add(command, "auditor_guc", RlsGucs.IsAuditor);
        Add(command, "is_auditor", session.IsAuditorSetting);
        _ = await command.ExecuteScalarAsync(cancellationToken);
    }

    private static void Add(DbCommand command, string name, string value)
    {
        var parameter = command.CreateParameter();
        parameter.ParameterName = name;
        parameter.Value = value;
        command.Parameters.Add(parameter);
    }
}
