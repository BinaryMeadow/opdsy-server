using Microsoft.EntityFrameworkCore;
using Opdsy.Server.Data.Entities;
using Opdsy.Server.Data.Search;

namespace Opdsy.Server.Data;

public sealed class OpdsyDbContext(DbContextOptions<OpdsyDbContext> options) : DbContext(options)
{
    public DbSet<Library> Libraries => Set<Library>();
    public DbSet<LibraryFile> LibraryFiles => Set<LibraryFile>();
    public DbSet<LibraryScan> LibraryScans => Set<LibraryScan>();
    public DbSet<PublicationMetadataOverride> MetadataOverrides => Set<PublicationMetadataOverride>();
    public DbSet<PublicationMetadataEdit> MetadataEdits => Set<PublicationMetadataEdit>();
    public DbSet<Publication> Publications => Set<Publication>();
    public DbSet<Contributor> Contributors => Set<Contributor>();
    public DbSet<PublicationContributor> PublicationContributors => Set<PublicationContributor>();
    public DbSet<Series> Series => Set<Series>();
    public DbSet<Tag> Tags => Set<Tag>();
    public DbSet<Image> Images => Set<Image>();
    public DbSet<User> Users => Set<User>();
    public DbSet<AppPassword> AppPasswords => Set<AppPassword>();
    public DbSet<LibraryUserAccess> LibraryUserAccess => Set<LibraryUserAccess>();
    public DbSet<AuditEvent> AuditEvents => Set<AuditEvent>();
    public DbSet<Setting> Settings => Set<Setting>();
    public DbSet<ReadingProgress> ReadingProgress => Set<ReadingProgress>();
    public DbSet<Favourite> Favourites => Set<Favourite>();
    public DbSet<FolderFavourite> FolderFavourites => Set<FolderFavourite>();
    public DbSet<Annotation> Annotations => Set<Annotation>();
    public DbSet<PageIndex> PageIndexes => Set<PageIndex>();
    public DbSet<PageEntry> PageEntries => Set<PageEntry>();
    public DbSet<Collection> Collections => Set<Collection>();
    public DbSet<CollectionItem> CollectionItems => Set<CollectionItem>();
    public DbSet<MetadataFieldLock> MetadataFieldLocks => Set<MetadataFieldLock>();
    public DbSet<MetadataCacheEntry> MetadataCache => Set<MetadataCacheEntry>();
    public DbSet<MetadataSuggestion> MetadataSuggestions => Set<MetadataSuggestion>();

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        var pending = SearchIndexTracker.Capture(ChangeTracker);
        if (pending.IsEmpty)
        {
            return base.SaveChanges(acceptAllChangesOnSuccess);
        }

        using var transaction = Database.CurrentTransaction is null ? Database.BeginTransaction() : null;
        var result = base.SaveChanges(acceptAllChangesOnSuccess);
        SearchIndex.RefreshAsync(this, pending.Resolve(), CancellationToken.None).GetAwaiter().GetResult();
        transaction?.Commit();
        return result;
    }

    public override async Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken cancellationToken = default)
    {
        var pending = SearchIndexTracker.Capture(ChangeTracker);
        if (pending.IsEmpty)
        {
            return await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        }

        await using var transaction = Database.CurrentTransaction is null ? await Database.BeginTransactionAsync(cancellationToken) : null;
        var result = await base.SaveChangesAsync(acceptAllChangesOnSuccess, cancellationToken);
        await SearchIndex.RefreshAsync(this, pending.Resolve(), cancellationToken);
        if (transaction is not null)
        {
            await transaction.CommitAsync(cancellationToken);
        }

        return result;
    }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        ArgumentNullException.ThrowIfNull(modelBuilder);

        ConfigureLibraries(modelBuilder);
        ConfigurePublications(modelBuilder);
        ConfigureUsers(modelBuilder);
        ConfigureProgress(modelBuilder);
        ConfigurePages(modelBuilder);
        ConfigureCollections(modelBuilder);
        ConfigureOnlineMetadata(modelBuilder);
        modelBuilder.Entity<Setting>(e => e.HasKey(x => x.Key));
    }

    private static void ConfigureLibraries(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Library>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200);
            e.HasIndex(x => x.Name).IsUnique();
            e.HasIndex(x => x.RootPath).IsUnique();
        });

        modelBuilder.Entity<LibraryFile>(e =>
        {
            e.HasIndex(x => new { x.LibraryId, x.RelativePath }).IsUnique();
            e.HasIndex(x => x.ContentHash);
            e.HasIndex(x => new { x.IsMissing, x.MissingSince });
            e.HasIndex(x => new { x.PublicationId, x.IsMissing, x.LibraryId, x.MediaType });
            e.Property(x => x.ScanError).HasMaxLength(500);
            e.Property(x => x.TrackTitle).HasMaxLength(500);
            e.HasIndex(x => new { x.LibraryId, x.FolderPath });
            e.HasOne(x => x.Library).WithMany(x => x.Files).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Publication).WithMany(x => x.Files).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<LibraryScan>(e =>
        {
            e.HasIndex(x => new { x.LibraryId, x.CompletedAt });
            e.HasOne(x => x.Library).WithMany(x => x.Scans).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigurePublications(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PublicationMetadataEdit>(e =>
        {
            e.ToTable("MetadataEdits");
            e.Property(x => x.Kind).HasMaxLength(16);
            e.Property(x => x.EditedBy).HasMaxLength(64);
            e.HasIndex(x => new { x.PublicationId, x.Id });
            e.HasOne(x => x.Publication).WithMany().HasForeignKey(x => x.PublicationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PublicationMetadataOverride>(e =>
        {
            e.ToTable("MetadataOverrides");
            e.HasKey(x => x.PublicationId);
            e.HasOne(x => x.Publication).WithOne(x => x.MetadataOverride)
                .HasForeignKey<PublicationMetadataOverride>(x => x.PublicationId)
                .OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Publication>(e =>
        {
            e.HasIndex(x => x.Identifier).IsUnique();
            e.HasIndex(x => x.SortTitle);
            e.HasIndex(x => x.Modified);
            e.HasIndex(x => x.Added);
            e.HasIndex(x => x.UnavailableSince);
            e.HasIndex(x => x.Language);
            e.Property(x => x.SeriesPosition).HasPrecision(9, 3);
            e.Property(x => x.ReadingProgression).HasMaxLength(8);
            e.Property(x => x.RatingSource).HasMaxLength(64);
            e.HasIndex(x => x.Rating);
            e.Property(x => x.MetadataProvider).HasMaxLength(32);
            e.Property(x => x.MetadataCandidateId).HasMaxLength(256);
            e.OwnsOne(x => x.Accessibility, a => a.ToJson());
            e.OwnsMany(x => x.Groups, g => g.ToJson());
            e.HasOne(x => x.Series).WithMany(x => x.Publications).OnDelete(DeleteBehavior.SetNull);
            e.HasMany(x => x.Tags).WithMany(x => x.Publications).UsingEntity("PublicationTag");
        });

        modelBuilder.Entity<Contributor>(e =>
        {
            e.HasIndex(x => x.Name).IsUnique();
            e.Property(x => x.Biography).HasMaxLength(20000);
            e.Property(x => x.PhotoMediaType).HasMaxLength(32);
            e.Property(x => x.MetadataSource).HasMaxLength(32);
        });

        modelBuilder.Entity<PublicationContributor>(e =>
        {
            e.HasKey(x => new { x.PublicationId, x.ContributorId, x.Role });
            e.Property(x => x.Role).HasMaxLength(50);
        });

        modelBuilder.Entity<Series>(e => e.HasIndex(x => x.Name).IsUnique());
        modelBuilder.Entity<Tag>(e => e.HasIndex(x => new { x.Scheme, x.Name }).IsUnique());
        modelBuilder.Entity<Image>(e => e.HasIndex(x => new { x.PublicationId, x.Rel }).IsUnique());
    }

    private static void ConfigurePages(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<PageIndex>(e =>
        {
            e.HasKey(x => x.LibraryFileId);
            e.Property(x => x.Signature).HasMaxLength(128);
            e.HasOne(x => x.LibraryFile).WithOne().HasForeignKey<PageIndex>(x => x.LibraryFileId).OnDelete(DeleteBehavior.Cascade);
            e.HasMany(x => x.Pages).WithOne().HasForeignKey(x => x.LibraryFileId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<PageEntry>(e =>
        {
            e.HasKey(x => new { x.LibraryFileId, x.Index });
            e.Property(x => x.EntryName).HasMaxLength(1024);
            e.Property(x => x.MediaType).HasMaxLength(64);
        });
    }

    private static void ConfigureCollections(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<Collection>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(200).UseCollation("NOCASE");
            e.Property(x => x.Description).HasMaxLength(2000);
            e.HasIndex(x => x.Uid).IsUnique();
            e.HasIndex(x => new { x.OwnerUserId, x.DeletedAt });
            e.HasOne(x => x.Owner).WithMany().HasForeignKey(x => x.OwnerUserId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<CollectionItem>(e =>
        {
            e.HasKey(x => new { x.CollectionId, x.PublicationId });
            e.HasIndex(x => x.PublicationId);
            e.HasIndex(x => new { x.CollectionId, x.Position });
            e.HasOne(x => x.Collection).WithMany(x => x.Items).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Publication).WithMany(x => x.CollectionItems).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureOnlineMetadata(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<MetadataFieldLock>(e =>
        {
            e.HasKey(x => new { x.PublicationId, x.Field });
            e.Property(x => x.Field).HasMaxLength(32);
            e.Property(x => x.LockedBy).HasMaxLength(64);
            e.HasOne(x => x.Publication).WithMany().HasForeignKey(x => x.PublicationId).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<MetadataCacheEntry>(e =>
        {
            e.ToTable("MetadataCache");
            e.HasKey(x => x.Key);
            e.Property(x => x.Key).HasMaxLength(128);
            e.Property(x => x.Provider).HasMaxLength(32);
            e.Property(x => x.CreatedAt).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            e.Property(x => x.ExpiresAt).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            e.HasIndex(x => x.ExpiresAt);
        });

        modelBuilder.Entity<MetadataSuggestion>(e =>
        {
            e.Property(x => x.Provider).HasMaxLength(32);
            e.Property(x => x.CandidateId).HasMaxLength(256);
            e.Property(x => x.Fields).HasMaxLength(256);
            e.Property(x => x.Status).HasMaxLength(16);
            e.Property(x => x.ResolvedBy).HasMaxLength(64);
            e.Property(x => x.CreatedAt).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            e.HasIndex(x => x.PublicationId).IsUnique();
            e.HasIndex(x => new { x.Status, x.Score });
            e.HasOne(x => x.Publication).WithMany().HasForeignKey(x => x.PublicationId).OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureProgress(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<ReadingProgress>(e =>
        {
            e.ToTable("ReadingProgress");
            e.HasKey(x => new { x.UserId, x.PublicationId });
            e.Property(x => x.Modified).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            e.HasIndex(x => new { x.UserId, x.UpdatedAt });
            e.HasIndex(x => new { x.UserId, x.IsFinished, x.UpdatedAt });
            e.HasIndex(x => x.PublicationId);
            e.HasOne(x => x.User).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Publication).WithMany().OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Favourite>(e =>
        {
            e.HasKey(x => new { x.UserId, x.PublicationId });
            e.Property(x => x.AddedAt).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            e.HasIndex(x => new { x.UserId, x.AddedAt });
            e.HasIndex(x => x.PublicationId);
            e.HasOne(x => x.User).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Publication).WithMany().OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<FolderFavourite>(e =>
        {
            e.HasKey(x => new { x.UserId, x.LibraryId, x.Path });
            e.Property(x => x.Path).HasMaxLength(1024);
            e.Property(x => x.AddedAt).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            e.HasIndex(x => x.LibraryId);
            e.HasOne(x => x.User).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Library).WithMany().OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<Annotation>(e =>
        {
            e.HasKey(x => new { x.UserId, x.Id });
            e.Property(x => x.Id).HasMaxLength(45);
            e.Property(x => x.Motivation).HasMaxLength(16);
            e.Property(x => x.Created).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            e.Property(x => x.Modified).HasConversion(v => v.UtcTicks, v => new DateTimeOffset(v, TimeSpan.Zero));
            e.HasIndex(x => new { x.UserId, x.PublicationId });
            e.HasIndex(x => x.PublicationId);
            e.HasOne(x => x.User).WithMany().OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.Publication).WithMany().OnDelete(DeleteBehavior.Cascade);
        });
    }

    private static void ConfigureUsers(ModelBuilder modelBuilder)
    {
        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(x => x.UserName).IsUnique();
            e.Property(x => x.UserName).HasMaxLength(64).UseCollation("NOCASE");
            e.Property(x => x.DisplayName).HasMaxLength(64);
            e.Property(x => x.Avatar).HasMaxLength(32);
        });

        modelBuilder.Entity<AppPassword>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Prefix).HasMaxLength(16);
            e.HasIndex(x => new { x.UserId, x.Prefix });
            e.HasOne(x => x.User).WithMany(x => x.AppPasswords).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<LibraryUserAccess>(e =>
        {
            e.HasKey(x => new { x.LibraryId, x.UserId });
            e.HasOne(x => x.Library).WithMany(x => x.UserAccess).OnDelete(DeleteBehavior.Cascade);
            e.HasOne(x => x.User).WithMany(x => x.LibraryAccess).OnDelete(DeleteBehavior.Cascade);
        });

        modelBuilder.Entity<AuditEvent>(e =>
        {
            e.Property(x => x.Type).HasMaxLength(64);
            e.Property(x => x.UserName).HasMaxLength(64);
            e.Property(x => x.RemoteAddress).HasMaxLength(64);
            e.Property(x => x.Detail).HasMaxLength(500);
            e.HasIndex(x => x.OccurredAt);
        });
    }
}
