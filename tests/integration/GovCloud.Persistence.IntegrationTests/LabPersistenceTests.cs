using GovCloud.Persistence.IntegrationTests.Lab;
using GovCloud.SharedKernel.Persistence;
using GovCloud.SharedKernel.Persistence.EntityFramework;
using GovCloud.SharedKernel.Persistence.Rls;
using GovCloud.SharedKernel.Time;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace GovCloud.Persistence.IntegrationTests;

[Collection(PersistenceCollection.Name)]
public sealed class LabPersistenceTests(PersistencePostgresFixture fixture)
{
    private static readonly Guid ActorId = Guid.Parse("f47ac10b-58cc-4372-a567-0e02b2c3d479");

    [Fact]
    public async Task Publish_correct_as_of_and_soft_delete_behaviour()
    {
        var day0 = Instant.FromUtc(new DateTime(2026, 3, 1, 12, 0, 0, DateTimeKind.Utc));
        var day1 = Instant.FromUtc(new DateTime(2026, 3, 2, 12, 0, 0, DateTimeKind.Utc));
        var yesterday = Instant.FromUtc(new DateTime(2026, 3, 1, 23, 59, 0, DateTimeKind.Utc));
        var today = Instant.FromUtc(new DateTime(2026, 3, 2, 18, 0, 0, DateTimeKind.Utc));
        var clock0 = new FixedClock(day0);
        var clock1 = new FixedClock(day1);

        await using var context = CreateContext();
        var original = LabNote.Draft(clock0, ActorId, "LAB-001", "بدنه قدیم", day0).Value;
        Assert.True(original.Publish(day0).IsSuccess);

        context.Notes.Add(original);
        await context.SaveChangesAsync();

        var correction = LabNote.CreateCorrectionDraft(
            original,
            clock1,
            ActorId,
            "LAB-001-C1",
            "بدنه جدید",
            day0).Value;
        Assert.True(correction.PublishAsCorrectionOf(original, day1).IsSuccess);

        context.Notes.Update(original);
        context.Notes.Add(correction);
        await context.SaveChangesAsync();

        var bodyYesterday = await context.Notes
            .Where(n => n.CreatedBy == ActorId)
            .AsOf(yesterday)
            .Select(n => n.Body)
            .SingleAsync();
        Assert.Equal("بدنه قدیم", bodyYesterday);

        var bodyToday = await context.Notes
            .Where(n => n.CreatedBy == ActorId)
            .AsOf(today)
            .Select(n => n.Body)
            .SingleAsync();
        Assert.Equal("بدنه جدید", bodyToday);

        var tracked = await context.Notes.AsTracking().SingleAsync(n => n.Id == correction.Id);
        Assert.True(tracked.SoftDelete(day1, ActorId).IsSuccess);
        Assert.Null(tracked.RecordedTo);
        context.Notes.Update(tracked);
        await context.SaveChangesAsync();

        Assert.Empty(await context.Notes.Where(n => n.CreatedBy == ActorId).AsOf(today).ToListAsync());
        var withDeleted = await context.Notes.IncludeDeleted().Where(n => n.Id == correction.Id).ToListAsync();
        Assert.Single(withDeleted);

        await using var verifyContext = CreateContext();
        var reloaded = await verifyContext.Notes.IncludeDeleted().AsTracking().SingleAsync(n => n.Id == correction.Id);
        Assert.Null(reloaded.RecordedTo);
    }

    [Fact]
    public void Data_dictionary_contains_persian_descriptions()
    {
        using var context = CreateContext();
        var markdown = DataDictionaryWriter.WriteMarkdown(context);
        Assert.Contains("یادداشت آزمایشی", markdown, StringComparison.Ordinal);
        Assert.Contains("متن یادداشت", markdown, StringComparison.Ordinal);

        var repoRoot = LocateRepoRoot();
        var outputPath = Path.Combine(repoRoot, "docs", "data-dictionary", "lab.md");
        Directory.CreateDirectory(Path.GetDirectoryName(outputPath)!);
        File.WriteAllText(outputPath, markdown);
    }

    [Fact]
    public async Task Migrator_against_empty_database_exits_zero()
    {
        var process = new System.Diagnostics.ProcessStartInfo
        {
            FileName = Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet",
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        process.ArgumentList.Add(GetMigratorPath());
        process.Environment["ConnectionStrings__Migrator"] = fixture.MigratorConnectionString;
        process.Environment["ConnectionStrings__Primary"] = fixture.AppConnectionString;

        using var child = System.Diagnostics.Process.Start(process)
            ?? throw new InvalidOperationException("Failed to start migrator.");
        var stdoutTask = child.StandardOutput.ReadToEndAsync();
        var stderrTask = child.StandardError.ReadToEndAsync();
        using var timeout = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        try
        {
            await child.WaitForExitAsync(timeout.Token);
        }
        catch (OperationCanceledException)
        {
            child.Kill(entireProcessTree: true);
            throw;
        }
        var stdout = await stdoutTask;
        var stderr = await stderrTask;
        Assert.True(
            child.ExitCode == 0,
            $"Migrator exit {child.ExitCode}. stdout: {stdout} stderr: {stderr}");
        Assert.Contains("identity", stdout, StringComparison.OrdinalIgnoreCase);
        var identityAt = stdout.IndexOf("identity", StringComparison.OrdinalIgnoreCase);
        var auditAt = stdout.IndexOf("audit", StringComparison.OrdinalIgnoreCase);
        Assert.True(auditAt > identityAt, stdout);
        Assert.Contains("SELECT, INSERT", stdout, StringComparison.Ordinal);

        await using var superuser = new NpgsqlConnection(fixture.SuperuserConnectionString);
        await superuser.OpenAsync();
        await using var privilege = new NpgsqlCommand(
            $"""
            SELECT has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'UPDATE'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'DELETE'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'INSERT'),
                   has_table_privilege('{DatabaseRoles.App}', 'audit.events', 'SELECT')
            """,
            superuser);
        await using var reader = await privilege.ExecuteReaderAsync();
        Assert.True(await reader.ReadAsync());
        Assert.False(reader.GetBoolean(0));
        Assert.False(reader.GetBoolean(1));
        Assert.True(reader.GetBoolean(2));
        Assert.True(reader.GetBoolean(3));
    }

    [Fact]
    public void Lab_assembly_passes_entity_description_rules()
    {
        var violations = EntityDescriptionRules.MissingPersianDescriptions(typeof(LabNote).Assembly);
        Assert.Empty(violations);
    }

    private LabDbContext CreateContext()
    {
        var options = new DbContextOptionsBuilder<LabDbContext>()
            .UseNpgsql(
                fixture.ConnectionString,
                npgsql => npgsql.MigrationsAssembly(typeof(LabModuleMigrations).Assembly.GetName().Name))
            .Options;
        return new LabDbContext(options);
    }

    private static string LocateRepoRoot()
    {
        var dir = new DirectoryInfo(AppContext.BaseDirectory);
        while (dir is not null)
        {
            if (File.Exists(Path.Combine(dir.FullName, "GovCloud.slnx")))
            {
                return dir.FullName;
            }

            dir = dir.Parent;
        }

        throw new InvalidOperationException("Could not locate repository root.");
    }

    private static string GetMigratorPath()
    {
        var configuration = System.Reflection.CustomAttributeExtensions
            .GetCustomAttribute<System.Reflection.AssemblyConfigurationAttribute>(typeof(LabPersistenceTests).Assembly)
            ?.Configuration ?? throw new InvalidOperationException("Test build configuration is missing.");
        var framework = new DirectoryInfo(AppContext.BaseDirectory).Name;
        var assembly = Path.Combine(
            LocateRepoRoot(), "src", "GovCloud.Migrator", "bin", configuration, framework, "GovCloud.Migrator.dll");
        return File.Exists(assembly)
            ? assembly
            : throw new InvalidOperationException("GovCloud.Migrator assembly was not found. Build the solution first.");
    }
}
