using GovCloud.Modules.Identity.Domain;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace GovCloud.Modules.Identity.Infrastructure.Persistence;

public sealed class IdentityDbContext : GovCloudDbContext
{
    public IdentityDbContext(DbContextOptions<IdentityDbContext> options)
        : base(options, "identity")
    {
    }

    public DbSet<UserAccount> UserAccounts => Set<UserAccount>();

    public DbSet<RoleDefinition> RoleDefinitions => Set<RoleDefinition>();

    public DbSet<PermissionDefinition> PermissionDefinitions => Set<PermissionDefinition>();

    public DbSet<RolePermission> RolePermissions => Set<RolePermission>();

    public DbSet<AuthorizationPolicyRule> AuthorizationPolicies => Set<AuthorizationPolicyRule>();

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    public DbSet<ContractorInvitation> ContractorInvitations => Set<ContractorInvitation>();

    public DbSet<RoleDelegation> RoleDelegations => Set<RoleDelegation>();

    public DbSet<AdditionalAccessGrant> AdditionalAccessGrants => Set<AdditionalAccessGrant>();

    public DbSet<AuditorMission> AuditorMissions => Set<AuditorMission>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<UserAccount>(entity =>
        {
            entity.Property(account => account.DisplayName).IsConcurrencyToken();
            entity.Property(account => account.Status).IsConcurrencyToken();
            entity.HasIndex(account => account.KeycloakSubjectId).IsUnique();
            entity.HasIndex(account => account.BusinessCode).IsUnique();
            entity.HasMany(account => account.Assignments)
                .WithOne()
                .HasForeignKey(assignment => assignment.UserAccountId)
                .OnDelete(DeleteBehavior.Cascade);
            entity.Navigation(account => account.Assignments).UsePropertyAccessMode(PropertyAccessMode.Field);
        });

        modelBuilder.Entity<RoleDefinition>(entity =>
        {
            entity.Property(role => role.Version).IsConcurrencyToken();
            entity.HasIndex(role => role.BusinessCode).IsUnique();
            entity.Ignore(role => role.Code);
            entity.Ignore(role => role.AllowedScopeKinds);
        });

        modelBuilder.Entity<AuthorizationPolicyRule>(entity =>
        {
            entity.HasIndex(rule => new { rule.RoleDefinitionId, rule.ResourceType, rule.Action }).IsUnique().HasFilter("deleted_at IS NULL");
            entity.HasOne<RoleDefinition>().WithMany().HasForeignKey(rule => rule.RoleDefinitionId).OnDelete(DeleteBehavior.Restrict);
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("ck_policy_resource_action", "resource_type BETWEEN 1 AND 10 AND action BETWEEN 1 AND 7");
                table.HasCheckConstraint("ck_policy_own_result", "NOT requires_own_result OR (resource_type = 7 AND action = 1)");
            });
        });

        modelBuilder.Entity<PermissionDefinition>(entity =>
        {
            entity.HasIndex(permission => permission.BusinessCode).IsUnique();
            entity.Ignore(permission => permission.Code);
        });

        modelBuilder.Entity<RolePermission>(entity =>
        {
            entity.HasIndex(grant => grant.BusinessCode).IsUnique();
            entity.HasIndex(grant => new { grant.RoleDefinitionId, grant.PermissionDefinitionId }).IsUnique();

            entity.HasOne<RoleDefinition>()
                .WithMany()
                .HasForeignKey(grant => grant.RoleDefinitionId)
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            entity.HasOne<PermissionDefinition>()
                .WithMany()
                .HasForeignKey(grant => grant.PermissionDefinitionId)
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();
        });

        modelBuilder.Entity<RoleAssignment>(entity =>
        {
            entity.Property(assignment => assignment.Version).IsConcurrencyToken();
            entity.HasIndex(assignment => new { assignment.UserAccountId, assignment.RoleDefinitionId }).IsUnique().HasFilter("deleted_at IS NULL");

            entity.Ignore(assignment => assignment.GrantsDetailedDataAccess);
            entity.Ignore(assignment => assignment.ScopeIds);

            entity.Property(assignment => assignment.ScopeKind)
                .HasConversion<string>()
                .HasMaxLength(32);

            entity.HasIndex(assignment => assignment.UserAccountId);
        });

        modelBuilder.Entity<RoleDelegation>(entity =>
        {
            entity.HasIndex(delegation => delegation.BusinessCode).IsUnique();
            entity.HasIndex(delegation => new
            {
                delegation.DelegatorUserAccountId,
                delegation.DelegateeUserAccountId,
                delegation.RoleDefinitionId,
                delegation.StartsAt,
            });

            entity.Property(delegation => delegation.RoleCode).HasMaxLength(100);
            entity.Property(delegation => delegation.Reason).HasMaxLength(RoleDelegation.MaxReasonLength);

            entity.HasOne<UserAccount>()
                .WithMany()
                .HasForeignKey(delegation => delegation.DelegatorUserAccountId)
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            entity.HasOne<UserAccount>()
                .WithMany()
                .HasForeignKey(delegation => delegation.DelegateeUserAccountId)
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            entity.HasOne<RoleDefinition>()
                .WithMany()
                .HasForeignKey(delegation => delegation.RoleDefinitionId)
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            entity.ToTable(
                table =>
                {
                    table.HasCheckConstraint(
                        "ck_role_delegation_range",
                        "ends_at > starts_at");

                    table.HasCheckConstraint(
                        "ck_role_delegation_parties",
                        "delegator_user_account_id <> delegatee_user_account_id");

                    table.HasCheckConstraint(
                        "ck_role_delegation_reason",
                        "char_length(btrim(reason)) > 0 AND char_length(reason) <= 500");
                });
        });

        modelBuilder.Entity<AdditionalAccessGrant>(entity =>
        {
            entity.HasIndex(grant => grant.BusinessCode).IsUnique();
            entity.HasIndex(grant => new { grant.UserAccountId, grant.RoleDefinitionId, grant.StartsAt });

            entity.Ignore(grant => grant.GrantsDetailedDataAccess);
            entity.Ignore(grant => grant.ScopeIds);

            entity.Property(grant => grant.ScopeKind)
                .HasConversion<string>()
                .HasMaxLength(32);
            entity.Property(grant => grant.RoleCode).HasMaxLength(100);
            entity.Property(grant => grant.Reason).HasMaxLength(AdditionalAccessGrant.MaxReasonLength);

            entity.HasOne<UserAccount>()
                .WithMany()
                .HasForeignKey(grant => grant.UserAccountId)
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            entity.HasOne<RoleDefinition>()
                .WithMany()
                .HasForeignKey(grant => grant.RoleDefinitionId)
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            entity.ToTable(
                table =>
                {
                    table.HasCheckConstraint(
                        "ck_additional_access_grant_range",
                        "expires_at > starts_at");
                    table.HasCheckConstraint(
                        "ck_additional_access_grant_reason",
                        $"char_length(btrim(reason)) > 0 AND char_length(reason) <= {AdditionalAccessGrant.MaxReasonLength}");
                });
        });

        modelBuilder.Entity<AuditorMission>(entity =>
        {
            entity.HasIndex(mission => mission.BusinessCode).IsUnique();
            entity.HasIndex(mission => new { mission.UserAccountId, mission.StartsAt });

            entity.Property(mission => mission.Reason).HasMaxLength(AuditorMission.MaxReasonLength);

            entity.HasOne<UserAccount>()
                .WithMany()
                .HasForeignKey(mission => mission.UserAccountId)
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            entity.ToTable(
                table =>
                {
                    table.HasCheckConstraint(
                        "ck_auditor_mission_range",
                        "ends_at > starts_at");
                    table.HasCheckConstraint(
                        "ck_auditor_mission_reason",
                        $"char_length(btrim(reason)) > 0 AND char_length(reason) <= {AuditorMission.MaxReasonLength}");
                });
        });

        modelBuilder.Entity<ContractorInvitation>(entity =>
        {
            entity.Property(invitation => invitation.Status)
                .HasConversion<string>()
                .HasMaxLength(32);

            var tokenHashComparer = new ValueComparer<byte[]>(
                (left, right) => left != null && right != null && left.SequenceEqual(right),
                hash => hash.Aggregate(0, (current, value) => HashCode.Combine(current, value)),
                hash => hash.ToArray());

            entity.Property(invitation => invitation.TokenHash)
                .IsRequired();

            entity.Property(invitation => invitation.TokenHash)
                .Metadata.SetValueComparer(tokenHashComparer);
        });

        modelBuilder.Entity<UserAccount>()
            .Property(account => account.Kind)
            .HasConversion<string>()
            .HasMaxLength(32);

        modelBuilder.Entity<UserAccount>()
            .Property(account => account.Status)
            .HasConversion<string>()
            .HasMaxLength(32);

        ApplyGovCloudConventions(modelBuilder);

        // Conventions snake_case the CLR field name; force the public column name after that.
        modelBuilder.Entity<RoleAssignment>()
            .Property<List<Guid>>("_scopeIds")
            .HasField("_scopeIds")
            .HasColumnName("scope_ids")
            .HasColumnType("uuid[]")
            .IsRequired()
            .HasComment("شناسه‌های محدوده");

        modelBuilder.Entity<AdditionalAccessGrant>()
            .Property<List<Guid>>("_scopeIds")
            .HasField("_scopeIds")
            .HasColumnName("scope_ids")
            .HasColumnType("uuid[]")
            .IsRequired()
            .HasComment("شناسه‌های محدوده");

        var scopeKindConverter = new ValueConverter<List<ScopeKind>, string[]>(
            kinds => kinds.Select(kind => kind.ToString()).ToArray(),
            values => values.Select(Enum.Parse<ScopeKind>).ToList());

        var scopeKindComparer = new ValueComparer<List<ScopeKind>>(
            (left, right) => ScopeKindListsEqual(left, right),
            list => ScopeKindListHash(list),
            list => list == null ? new List<ScopeKind>() : list.ToList());

        modelBuilder.Entity<RoleDefinition>()
            .Property<List<ScopeKind>>("_allowedScopeKinds")
            .HasField("_allowedScopeKinds")
            .HasColumnName("allowed_scope_kinds")
            .HasColumnType("text[]")
            .HasConversion(scopeKindConverter, scopeKindComparer)
            .IsRequired()
            .HasComment("گونه‌های محدوده مجاز");

        modelBuilder.Entity<ContractorInvitation>()
            .Property(invitation => invitation.TokenHash)
            .HasColumnName("token_hash")
            .HasColumnType("bytea")
            .IsRequired();

        modelBuilder.Entity<ContractorInvitation>(entity =>
        {
            entity.HasIndex(invitation => invitation.BusinessCode)
                .IsUnique()
                .HasDatabaseName("ux_contractor_invitation_business_code");

            entity.HasIndex(invitation => invitation.TokenHash)
                .IsUnique()
                .HasDatabaseName("ux_contractor_invitation_token_hash");

            entity.HasIndex(invitation => new { invitation.ContractId, invitation.LetterReferenceNormalized })
                .IsUnique()
                .HasFilter("deleted_at IS NULL")
                .HasDatabaseName("ux_contractor_invitation_letter");

            entity.HasIndex(invitation => new { invitation.ContractId, invitation.KeycloakSubjectId })
                .IsUnique()
                .HasFilter("status = 'Pending' AND deleted_at IS NULL")
                .HasDatabaseName("ux_contractor_invitation_pending_subject");

            entity.HasIndex(invitation => invitation.ContractId)
                .HasDatabaseName("ix_contractor_invitation_contract_id");

            entity.HasIndex(invitation => invitation.UserAccountId);

            entity.HasOne<UserAccount>()
                .WithMany()
                .HasForeignKey(invitation => invitation.UserAccountId)
                .OnDelete(DeleteBehavior.Restrict);

            entity.ToTable(
                table =>
                {
                    table.HasCheckConstraint(
                        "ck_contractor_invitation_token_hash_len",
                        "octet_length(token_hash) = 32");

                    table.HasCheckConstraint(
                        "ck_contractor_invitation_grace",
                        "grace_days_applied >= 0 AND grace_days_applied <= 90");

                    table.HasCheckConstraint(
                        "ck_contractor_invitation_expiry",
                        "expires_at >= contract_ends_at");

                    table.HasCheckConstraint(
                        "ck_contractor_invitation_status",
                        "status IN ('Pending', 'Accepted', 'Revoked')");

                    table.HasCheckConstraint(
                        "ck_contractor_invitation_status_login",
                        """
                        (
                            status = 'Accepted'
                            AND user_account_id IS NOT NULL
                            AND accepted_at IS NOT NULL
                        )
                        OR (
                            status = 'Pending'
                            AND user_account_id IS NULL
                            AND accepted_at IS NULL
                            AND revoked_at IS NULL
                            AND revoked_by IS NULL
                        )
                        OR (
                            status = 'Revoked'
                            AND user_account_id IS NULL
                            AND accepted_at IS NULL
                            AND revoked_at IS NOT NULL
                            AND revoked_by IS NOT NULL
                        )
                        """);
                });
        });
    }

    private static bool ScopeKindListsEqual(List<ScopeKind>? left, List<ScopeKind>? right)
    {
        if (ReferenceEquals(left, right))
        {
            return true;
        }

        if (left is null || right is null)
        {
            return false;
        }

        return left.SequenceEqual(right);
    }

    private static int ScopeKindListHash(List<ScopeKind>? list)
    {
        if (list is null)
        {
            return 0;
        }

        var hash = 0;
        foreach (var kind in list)
        {
            hash = HashCode.Combine(hash, kind);
        }

        return hash;
    }
}
