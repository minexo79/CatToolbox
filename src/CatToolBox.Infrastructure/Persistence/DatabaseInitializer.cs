using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;
using CatToolBox.Core.Abstractions;
using CatToolBox.Core.Entities;
using CatToolBox.Core.Enums;

namespace CatToolBox.Infrastructure.Persistence;

/// <summary>
/// Prepares the database at app start.
///
/// Flow of <see cref="InitializeAsync"/>:
///   1. Make sure the Documents\CatToolBox folders exist.
///   2. If a database file already exists AND there are migrations waiting to be applied,
///      copy the file into data\backups first (keeping the newest <see cref="KeepBackups"/>).
///      A failed upgrade can then be rolled back by hand.
///   3. Apply migrations (creates the schema on a fresh install).
///   4. Switch SQLite to WAL (better behaviour for a UI + background writer).
///   5. Seed defaults once: the default categories and message sources. Seeding only happens into EMPTY tables, so it never
///      overwrites user data and re-running is safe.
///
/// Flowchart:
///
///   InitializeAsync
///     |
///     v
///   [1] create folders
///     |
///     v
///   pending migrations AND db file exists? -- yes --> [2] backup to data\backups (keep 10)
///     | no                                                  |
///     +<----------------------------------------------------+
///     v
///   [3] MigrateAsync  (fresh install: creates the schema)
///     |
///     v
///   [4] WAL mode
///     |
///     v
///   [5] SeedDefaultsAsync  (only into EMPTY tables)
///
/// 啟動流程：建資料夾 → 有待套用的 Migration 且舊檔存在時先備份 → Migrate → WAL → 只對空表播種預設資料。
/// </summary>
public sealed class DatabaseInitializer(
    IDbContextFactory<CatToolBoxDbContext> factory,
    IAppPaths paths,
    TimeProvider clock,
    ILogger<DatabaseInitializer> logger)
{
    private const int KeepBackups = 10;

    // 0.2.0 replaced the migrations up to LastSquashedMigration with one regenerated InitialCreate (same schema).
    private const string LastSquashedMigration = "20261215034709_RemoveMail";
    private const string SquashedInitialCreate = "20261215153853_InitialCreate";

    private static readonly string[] ChineseCategoryNames = ["客戶需求", "客訴/問題", "報價/合約", "內部事務", "其他"];
    private static readonly string[] SimplifiedCategoryNames = ["客户需求", "客诉/问题", "报价/合约", "内部事务", "其他"];
    private static readonly string[] EnglishCategoryNames = ["Customer request", "Complaint / issue", "Quote / contract", "Internal", "Other"];
    private static readonly string[] DefaultColors = ["#5B8DEF", "#E5534B", "#F0A030", "#7D8590", "#57AB5A"];

    /// <param name="language">Language of the seeded names (see <see cref="AppLanguages"/>); null = system default.</param>
    public async Task InitializeAsync(string? language = null, CancellationToken ct = default)
    {
        // 1
        paths.EnsureCreated();
        await using var db = await factory.CreateDbContextAsync(ct);

        // 2
        var pending = (await db.Database.GetPendingMigrationsAsync(ct)).ToList();
        if (pending.Count > 0 && File.Exists(paths.DatabasePath))
            await BackupAsync(db, ct);

        // 3
        await BaselineSquashedMigrationsAsync(db, ct);
        await db.Database.MigrateAsync(ct);

        // 4
        await db.Database.ExecuteSqlRawAsync("PRAGMA journal_mode=WAL;", ct);

        // 5
        await SeedDefaultsAsync(language, ct);
    }

    /// <summary>
    /// A database from 0.1.1 has all the tables but knows them under the old migration ids, so EF would try to create
    /// them again. Record the squashed InitialCreate as applied. Only done for a complete 0.1.1 history: anything
    /// older does not have this schema.
    /// </summary>
    private async Task BaselineSquashedMigrationsAsync(CatToolBoxDbContext db, CancellationToken ct)
    {
        var applied = (await db.Database.GetAppliedMigrationsAsync(ct)).ToList();
        if (!applied.Contains(LastSquashedMigration) || applied.Contains(SquashedInitialCreate))
            return;

        await db.Database.ExecuteSqlAsync(
            $"INSERT INTO __EFMigrationsHistory (MigrationId, ProductVersion) VALUES ({SquashedInitialCreate}, {ProductInfo.GetVersion()})", ct);
        logger.LogInformation("Database from 0.1.1 detected; recorded {Migration} as applied", SquashedInitialCreate);
    }

    private async Task BackupAsync(CatToolBoxDbContext db, CancellationToken ct)
    {
        try
        {
            // Fold any WAL content into the main file so the copy is complete.
            await db.Database.ExecuteSqlRawAsync("PRAGMA wal_checkpoint(TRUNCATE);", ct);
        }
        catch (Exception ex)
        {
            logger.LogWarning(ex, "WAL checkpoint before backup failed; copying the file as is");
        }

        Directory.CreateDirectory(paths.BackupDirectory);
        var target = Path.Combine(paths.BackupDirectory, $"cattoolbox-{clock.GetUtcNow():yyyyMMdd-HHmmss}.db");
        File.Copy(paths.DatabasePath, target, overwrite: true);
        logger.LogInformation("Database backed up to {Backup} before migrating", target);

        foreach (var old in new DirectoryInfo(paths.BackupDirectory).GetFiles("cattoolbox-*.db")
                     .OrderByDescending(f => f.Name).Skip(KeepBackups))
            old.Delete();
    }

    // Same order as DefaultMessageSources: LINE, phone, e-mail, other.
    private static readonly Guid[] DefaultSourceIds =
        [DefaultMessageSources.LineId, DefaultMessageSources.PhoneId, DefaultMessageSources.EmailId, DefaultMessageSources.OtherId];
    private static readonly string[] ChineseSourceNames = ["LINE", "電話", "Email", "其他"];
    private static readonly string[] SimplifiedSourceNames = ["LINE", "电话", "Email", "其他"];
    private static readonly string[] EnglishSourceNames = ["LINE", "Phone", "Email", "Other"];

    /// <summary>The default message source names in the given language (anything but English → Traditional Chinese).</summary>
    public static IReadOnlyList<string> DefaultSourceNames(string language) =>
        language switch
        {
            AppLanguages.English => EnglishSourceNames,
            AppLanguages.SimplifiedChinese => SimplifiedSourceNames,
            _ => ChineseSourceNames,
        };

    /// <summary>The default category names in the given language (anything but English → Traditional Chinese).</summary>
    public static IReadOnlyList<string> DefaultCategoryNames(string language) =>
        language switch
        {
            AppLanguages.English => EnglishCategoryNames,
            AppLanguages.SimplifiedChinese => SimplifiedCategoryNames,
            _ => ChineseCategoryNames,
        };

    /// <summary>Inserts the default categories (named in <paramref name="language"/>), only into an empty table.</summary>
    public async Task SeedDefaultsAsync(string? language = null, CancellationToken ct = default)
    {
        language ??= AppLanguages.Default;
        var names = DefaultCategoryNames(language);
        await using var db = await factory.CreateDbContextAsync(ct);
        if (!await db.Categories.AnyAsync(ct))
        {
            for (var i = 0; i < names.Count; i++)
                db.Categories.Add(new Category { Name = names[i], ColorHex = DefaultColors[i], SortOrder = i, IsDefault = true });
        }

        if (!await db.MessageSources.AnyAsync(ct))
        {
            var sourceNames = DefaultSourceNames(language);
            for (var i = 0; i < sourceNames.Count; i++)
                db.MessageSources.Add(new MessageSource { Id = DefaultSourceIds[i], Name = sourceNames[i], SortOrder = i, IsDefault = true });
        }

        await db.SaveChangesAsync(ct);
    }
}
