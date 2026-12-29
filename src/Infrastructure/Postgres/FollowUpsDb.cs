using Domain.Catalogs;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace Infrastructure.Postgres;

/// <summary>This app's own tables, in their own schema.</summary>
public sealed class FollowUpsDb(DbContextOptions<FollowUpsDb> options) : DbContext(options)
{
    public const string Schema = "followups";

    public static DbContextOptions<FollowUpsDb> Options(string connection) => new DbContextOptionsBuilder<FollowUpsDb>()
        .UseNpgsql(connection, npgsql => npgsql.MigrationsHistoryTable("migrations", Schema)).Options;

    protected override void OnModelCreating(ModelBuilder model)
    {
        model.HasDefaultSchema(Schema);

        model.Entity<IssueType>(e =>
        {
            e.ToTable("issue_type");
            e.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(t => t.Name).HasColumnName("name");
            e.Property(t => t.Retired).HasColumnName("retired");
        });
        model.Entity<Subtype>(e =>
        {
            e.ToTable("subtype");
            e.Property(s => s.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(s => s.TypeId).HasColumnName("type_id");
            e.Property(s => s.Name).HasColumnName("name");
            e.Property(s => s.Retired).HasColumnName("retired");
            e.HasOne<IssueType>().WithMany().HasForeignKey(s => s.TypeId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CatalogIssue>(e =>
        {
            e.ToTable("catalog_issue");
            e.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(i => i.SubtypeId).HasColumnName("subtype_id");
            e.Property(i => i.Name).HasColumnName("name");
            e.Property(i => i.NeedsAction).HasColumnName("needs_action");
            e.Property(i => i.Retired).HasColumnName("retired");
            e.HasOne<Subtype>().WithMany().HasForeignKey(i => i.SubtypeId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<CatalogActionRow>(e =>
        {
            e.ToTable("catalog_action");
            e.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(a => a.Name).HasColumnName("name");
            e.Property(a => a.Pricing).HasColumnName("pricing").HasConversion<string>();
            e.Property(a => a.ApprovedBy).HasColumnName("approved_by").HasConversion<string>();
            e.Property(a => a.Procedure).HasColumnName("procedure");
            e.Property(a => a.OwnWorkOrder).HasColumnName("own_work_order");
            e.Property(a => a.WhenDone).HasColumnName("when_done").HasConversion<string>();
            e.Property(a => a.Retired).HasColumnName("retired");
        });
        model.Entity<CatalogActionLineRow>(e =>
        {
            e.ToTable("catalog_action_line");
            e.HasKey(l => new { l.ActionId, l.Position });
            e.Property(l => l.ActionId).HasColumnName("catalog_action_id");
            e.Property(l => l.Position).HasColumnName("position");
            e.Property(l => l.Item).HasColumnName("item");
            e.Property(l => l.Quantity).HasColumnName("quantity");
            e.Property(l => l.Price).HasColumnName("price").HasColumnType("numeric(10,2)");
            e.HasOne<CatalogActionRow>().WithMany().HasForeignKey(l => l.ActionId);
        });
        model.Entity<Match>(e =>
        {
            e.ToTable("match");
            e.HasKey(m => new { m.IssueId, m.ActionId });
            e.Property(m => m.IssueId).HasColumnName("catalog_issue_id");
            e.Property(m => m.ActionId).HasColumnName("catalog_action_id");
            e.Property(m => m.Rank).HasColumnName("rank");
            e.HasOne<CatalogIssue>().WithMany().HasForeignKey(m => m.IssueId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CatalogActionRow>().WithMany().HasForeignKey(m => m.ActionId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EstimateTemplateRow>(e =>
        {
            e.ToTable("estimate_template");
            e.Property(t => t.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(t => t.Name).HasColumnName("name");
            e.Property(t => t.Retired).HasColumnName("retired");
        });
        model.Entity<EstimateTemplateLineRow>(e =>
        {
            e.ToTable("estimate_template_line");
            e.HasKey(l => new { l.TemplateId, l.Position });
            e.Property(l => l.TemplateId).HasColumnName("template_id");
            e.Property(l => l.Position).HasColumnName("position");
            e.Property(l => l.Item).HasColumnName("item");
            e.Property(l => l.Quantity).HasColumnName("quantity");
            e.Property(l => l.Price).HasColumnName("price").HasColumnType("numeric(10,2)");
            e.HasOne<EstimateTemplateRow>().WithMany().HasForeignKey(l => l.TemplateId);
        });
        model.Entity<CatalogVersionRow>(e =>
        {
            e.ToTable("catalog_version", t => t.HasCheckConstraint("one_row", "id = 1"));
            e.Property(v => v.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(v => v.Version).HasColumnName("version");
            e.HasData(new CatalogVersionRow(1, 0));
        });
        model.Entity<EventRow>(e =>
        {
            e.ToTable("event");
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.Kind).HasColumnName("kind");
            e.Property(x => x.At).HasColumnName("at");
            e.Property(x => x.By).HasColumnName("by");
            e.Property(x => x.Data).HasColumnName("data").HasColumnType("jsonb");
            e.Property(x => x.HandledAt).HasColumnName("handled_at");
            e.HasIndex(x => x.Id).HasDatabaseName("event_to_handle").HasFilter("handled_at is null");
        });
    }
}

internal sealed record CatalogActionRow(
    Guid Id, string Name, Pricing Pricing, Approver ApprovedBy, string Procedure, bool OwnWorkOrder, WhenDone WhenDone, bool Retired);
internal sealed record CatalogActionLineRow(Guid ActionId, int Position, string Item, int Quantity, decimal Price);
internal sealed record EstimateTemplateRow(Guid Id, string Name, bool Retired);
internal sealed record EstimateTemplateLineRow(Guid TemplateId, int Position, string Item, int Quantity, decimal Price);
internal sealed record CatalogVersionRow(int Id, int Version);

/// <summary>A domain event, saved with what it happened to. The worker starts what follows from it, then marks it handled.</summary>
internal sealed record EventRow(Guid Id, string Kind, DateTimeOffset At, string By, string Data, DateTimeOffset? HandledAt = null);

/// <summary>Only for <c>dotnet ef</c>, which never connects to write a migration.</summary>
internal sealed class DesignTime : IDesignTimeDbContextFactory<FollowUpsDb>
{
    public FollowUpsDb CreateDbContext(string[] args) => new(FollowUpsDb.Options("Host=localhost"));
}
