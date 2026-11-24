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

    public DbSet<RoleAssignment> RoleAssignments => Set<RoleAssignment>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<UserAccount>(entity =>
        {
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
            entity.HasIndex(role => role.BusinessCode).IsUnique();
            entity.Ignore(role => role.Code);
            entity.Ignore(role => role.AllowedScopeKinds);
        });

        modelBuilder.Entity<RoleAssignment>(entity =>
        {
            entity.HasIndex(assignment => new { assignment.UserAccountId, assignment.RoleDefinitionId }).IsUnique();

            entity.Ignore(assignment => assignment.GrantsDetailedDataAccess);
            entity.Ignore(assignment => assignment.ScopeIds);

            entity.Property(assignment => assignment.ScopeKind)
                .HasConversion<string>()
                .HasMaxLength(32);

            entity.HasIndex(assignment => assignment.UserAccountId);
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
