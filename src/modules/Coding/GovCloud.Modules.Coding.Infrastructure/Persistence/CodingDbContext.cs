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

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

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
