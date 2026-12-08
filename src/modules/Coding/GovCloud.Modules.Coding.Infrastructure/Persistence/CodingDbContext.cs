using GovCloud.Modules.Coding.Domain;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;

namespace GovCloud.Modules.Coding.Infrastructure.Persistence;

public sealed class CodingDbContext : GovCloudDbContext
{
    public CodingDbContext(DbContextOptions<CodingDbContext> options)
        : base(options, "coding")
    {
    }

    public DbSet<WbsLevelDefinition> WbsLevels => Set<WbsLevelDefinition>();

    public DbSet<WbsNode> WbsNodes => Set<WbsNode>();

    public DbSet<ObsUnit> ObsUnits => Set<ObsUnit>();

    public DbSet<RaciMatrix> RaciMatrices => Set<RaciMatrix>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<RaciMatrix>(entity =>
        {
            entity.Ignore(matrix => matrix.ResponsibleRoleCodes);
            entity.Ignore(matrix => matrix.AccountableRoleCodes);
            entity.Ignore(matrix => matrix.ConsultedRoleCodes);
            entity.Ignore(matrix => matrix.InformedRoleCodes);
            entity.Property(matrix => matrix.DecisionType).HasMaxLength(64);
            entity.HasOne<WbsNode>().WithMany().HasForeignKey(matrix => matrix.WbsNodeId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<ObsUnit>(entity =>
        {
            entity.Property(unit => unit.BusinessCode).HasMaxLength(ObsUnit.MaxCodeLength);
            entity.Property(unit => unit.Title).HasMaxLength(ObsUnit.MaxTitleLength);
            entity.Property(unit => unit.TitleNormalized).HasMaxLength(ObsUnit.MaxTitleLength);
            entity.HasOne<ObsUnit>().WithMany().HasForeignKey(unit => unit.ParentId).OnDelete(DeleteBehavior.Restrict);
        });

        modelBuilder.Entity<WbsLevelDefinition>(entity =>
        {
            entity.Ignore(level => level.AllowedParentLevelIds);
            entity.Ignore(level => level.AllowsRoot);
            entity.Ignore(level => level.IsActivityLevel);

            entity.Property(level => level.BusinessCode)
                .HasMaxLength(WbsLevelDefinition.MaxCodeLength);
            entity.Property(level => level.Title)
                .HasMaxLength(WbsLevelDefinition.MaxTitleLength);
            entity.Property(level => level.TitleNormalized)
                .HasMaxLength(WbsLevelDefinition.MaxTitleLength);
        });

        modelBuilder.Entity<WbsNode>(entity =>
        {
            entity.Ignore(node => node.Classification);
            entity.Property(node => node.Description).HasMaxLength(WbsNode.MaxDescriptionLength);
            entity.Property(node => node.Objective).HasMaxLength(WbsNode.MaxDescriptionLength);
            entity.Property(node => node.ScopeDescription).HasMaxLength(WbsNode.MaxDescriptionLength);
            entity.Property(node => node.ProjectType).HasMaxLength(WbsNode.MaxLabelLength);
            entity.Property(node => node.ExecutionStatus).HasMaxLength(WbsNode.MaxLabelLength);

            entity.Property(node => node.BusinessCode)
                .HasMaxLength(WbsNode.MaxCodeLength);
            entity.Property(node => node.Title)
                .HasMaxLength(WbsNode.MaxTitleLength);
            entity.Property(node => node.TitleNormalized)
                .HasMaxLength(WbsNode.MaxTitleLength);
            entity.Property(node => node.Weight)
                .HasColumnType("numeric(9,4)");
            entity.Property(node => node.ClassificationCode)
                .HasMaxLength(32);

            entity.HasOne<WbsLevelDefinition>()
                .WithMany()
                .HasForeignKey(node => node.LevelId)
                .OnDelete(DeleteBehavior.Restrict)
                .IsRequired();

            entity.HasOne<WbsNode>()
                .WithMany()
                .HasForeignKey(node => node.ParentId)
                .OnDelete(DeleteBehavior.Restrict);
        });

        ApplyGovCloudConventions(modelBuilder);

        modelBuilder.Entity<RaciMatrix>(entity =>
        {
            var roleComparer = new ValueComparer<List<string>>(
                (left, right) => RoleListsEqual(left, right),
                list => RoleListHash(list),
                list => list == null ? new List<string>() : list.ToList());
            foreach (var (field, column, comment) in new[]
            {
                ("_responsibleRoleCodes", "responsible_role_codes", "کد نقش‌های مسئول اجرا"),
                ("_accountableRoleCodes", "accountable_role_codes", "کد نقش پاسخگو"),
                ("_consultedRoleCodes", "consulted_role_codes", "کد نقش‌های مشورت‌شونده"),
                ("_informedRoleCodes", "informed_role_codes", "کد نقش‌های مطلع"),
            })
            {
                entity.Property<List<string>>(field).HasField(field).HasColumnName(column).HasColumnType("text[]")
                    .IsRequired().HasComment(comment).Metadata.SetValueComparer(roleComparer);
            }

            entity.HasIndex(matrix => new { matrix.WbsNodeId, matrix.DecisionType })
                .IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_raci_matrix_node_decision");
            entity.ToTable(table =>
            {
                table.HasCheckConstraint("ck_raci_decision_type", "decision_type = '' OR decision_type ~ '^[a-z][a-z0-9_.]{0,63}$'");
                table.HasCheckConstraint("ck_raci_responsible_roles", "coding.raci_roles_valid(responsible_role_codes, 1, 32)");
                table.HasCheckConstraint("ck_raci_accountable_roles", "coding.raci_roles_valid(accountable_role_codes, 0, 1)");
                table.HasCheckConstraint("ck_raci_consulted_roles", "coding.raci_roles_valid(consulted_role_codes, 0, 32)");
                table.HasCheckConstraint("ck_raci_informed_roles", "coding.raci_roles_valid(informed_role_codes, 0, 32)");
            });
        });

        modelBuilder.Entity<ObsUnit>(entity =>
        {
            entity.HasIndex(unit => unit.BusinessCode).IsUnique().HasFilter("deleted_at IS NULL").HasDatabaseName("ux_obs_unit_business_code");
            entity.ToTable(table => table.HasCheckConstraint("ck_obs_unit_no_self_parent", "parent_id IS NULL OR parent_id <> id"));
        });

        modelBuilder.Entity<WbsNode>().HasOne<ObsUnit>().WithMany().HasForeignKey(node => node.ResponsibleUnitId).OnDelete(DeleteBehavior.Restrict).IsRequired();

        var parentIdListComparer = new ValueComparer<List<Guid>>(
            (left, right) => GuidListsEqual(left, right),
            list => GuidListHash(list),
            list => list == null ? new List<Guid>() : list.ToList());

        modelBuilder.Entity<WbsLevelDefinition>(entity =>
        {
            entity.Property<List<Guid>>("_allowedParentLevelIds")
                .HasField("_allowedParentLevelIds")
                .HasColumnName("allowed_parent_level_ids")
                .HasColumnType("uuid[]")
                .IsRequired()
                .HasComment("شناسه‌های سطوح والد مجاز")
                .Metadata.SetValueComparer(parentIdListComparer);

            entity.HasIndex(level => level.BusinessCode)
                .IsUnique()
                .HasFilter("deleted_at IS NULL")
                .HasDatabaseName("ux_wbs_level_definition_business_code");

            entity.HasIndex(level => level.TitleNormalized)
                .IsUnique()
                .HasFilter("deleted_at IS NULL")
                .HasDatabaseName("ux_wbs_level_definition_title_normalized");
        });

        modelBuilder.Entity<WbsNode>(entity =>
        {
            entity.HasIndex(node => node.BusinessCode)
                .IsUnique()
                .HasFilter("deleted_at IS NULL")
                .HasDatabaseName("ux_wbs_node_business_code");

            entity.HasIndex(node => new { node.ParentId, node.TitleNormalized })
                .IsUnique().AreNullsDistinct(false)
                .HasFilter("deleted_at IS NULL")
                .HasDatabaseName("ux_wbs_node_parent_title");

            entity.HasIndex(node => node.SubprojectId)
                .HasDatabaseName("ix_wbs_node_subproject_id");

            entity.HasIndex(node => node.ParentId)
                .HasDatabaseName("ix_wbs_node_parent_id");

            entity.HasIndex(node => node.LevelId)
                .HasDatabaseName("ix_wbs_node_level_id");

            entity.HasIndex(node => node.TitleNormalized)
                .HasDatabaseName("ix_wbs_node_title_normalized");

            entity.ToTable(
                table =>
                {
                    table.HasCheckConstraint(
                        "ck_wbs_node_weight",
                        "weight >= 0");
                    table.HasCheckConstraint(
                        "ck_wbs_node_sort_order",
                        "sort_order >= 0");
                    table.HasCheckConstraint(
                        "ck_wbs_node_classification_code",
                        "classification_code IN ('normal', 'internal', 'confidential')");
                    table.HasCheckConstraint(
                        "ck_wbs_node_no_self_parent",
                        "parent_id IS NULL OR parent_id <> id");
                });
        });
    }

    private static bool GuidListsEqual(List<Guid>? left, List<Guid>? right)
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

    private static bool RoleListsEqual(List<string>? left, List<string>? right) =>
        ReferenceEquals(left, right) || (left is not null && right is not null && left.SequenceEqual(right));

    private static int RoleListHash(List<string>? list)
    {
        var hash = new HashCode();
        if (list is not null)
        {
            foreach (var code in list)
            {
                hash.Add(code, StringComparer.Ordinal);
            }
        }

        return hash.ToHashCode();
    }

    private static int GuidListHash(List<Guid>? list)
    {
        if (list is null)
        {
            return 0;
        }

        var hash = 0;
        foreach (var id in list)
        {
            hash = HashCode.Combine(hash, id);
        }

        return hash;
    }
}
