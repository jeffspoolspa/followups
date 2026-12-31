using System.Text.Json;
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
            e.Property(i => i.DetailsId).HasColumnName("details_template_id");
            e.Property(i => i.Retired).HasColumnName("retired");
            e.HasOne<Subtype>().WithMany().HasForeignKey(i => i.SubtypeId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<DetailsTemplateRow>().WithMany().HasForeignKey(i => i.DetailsId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<DetailsTemplateRow>(e =>
        {
            e.ToTable("details_template");
            e.Property(d => d.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(d => d.Name).HasColumnName("name");
            e.Property(d => d.Sections).HasColumnName("sections").HasColumnType("jsonb");
            e.Property(d => d.Retired).HasColumnName("retired");
        });
        model.Entity<DetailsPhotoRow>(e =>
        {
            e.ToTable("details_photo");
            e.Property(p => p.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(p => p.Jpeg).HasColumnName("jpeg");
            e.Property(p => p.At).HasColumnName("at");
            e.Property(p => p.By).HasColumnName("by");
        });
        model.Entity<CatalogActionRow>(e =>
        {
            e.ToTable("catalog_action");
            e.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(a => a.Name).HasColumnName("name");
            e.Property(a => a.Tool).HasColumnName("tool").HasConversion<string>();
            e.Property(a => a.TemplateId).HasColumnName("template_id");
            e.Property(a => a.Retired).HasColumnName("retired");
            e.HasOne<EstimateTemplateRow>().WithMany().HasForeignKey(a => a.TemplateId).OnDelete(DeleteBehavior.Restrict);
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
            e.Property(l => l.Taxed).HasColumnName("taxed");
            e.Property(l => l.Listed).HasColumnName("listed").HasColumnType("jsonb");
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
        model.Entity<FollowUpRow>(e =>
        {
            e.ToTable("follow_up");
            e.Property(f => f.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(f => f.Version).HasColumnName("version");
            e.Property(f => f.CustomerId).HasColumnName("customer_id");
            e.Property(f => f.CustomerName).HasColumnName("customer_name");
            e.Property(f => f.VisitId).HasColumnName("visit_id");
            e.Property(f => f.VisitDate).HasColumnName("visit_date");
            e.Property(f => f.VisitSystem).HasColumnName("visit_system");
            e.Property(f => f.VisitKind).HasColumnName("visit_kind");
            e.Property(f => f.VisitTechnician).HasColumnName("visit_technician");
            e.Property(f => f.Technician).HasColumnName("technician");
            e.Property(f => f.EquipmentOff).HasColumnName("equipment_off");
            e.Property(f => f.SplitFrom).HasColumnName("split_from");
            e.Property(f => f.LinkKey).HasColumnName("link_key");
            e.HasIndex(f => f.LinkKey).IsUnique();
            e.HasOne<FollowUpRow>().WithMany().HasForeignKey(f => f.SplitFrom).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<EstimateRow>(e =>
        {
            e.ToTable("estimate");
            e.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(x => x.Lines).HasColumnName("lines").HasColumnType("jsonb");
            e.Property(x => x.Edited).HasColumnName("edited");
            e.Property(x => x.Outcome).HasColumnName("outcome").HasColumnType("jsonb");
        });
        model.Entity<ActionRow>(e =>
        {
            e.ToTable("action");
            e.Property(a => a.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(a => a.Chosen).HasColumnName("chosen").HasColumnType("jsonb");
            e.Property(a => a.Status).HasColumnName("status");
            e.Property(a => a.EstimateId).HasColumnName("estimate_id");
            e.Property(a => a.Link).HasColumnName("link").HasColumnType("jsonb");
            e.HasOne<EstimateRow>().WithMany().HasForeignKey(a => a.EstimateId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<IssueRow>(e =>
        {
            e.ToTable("issue");
            e.Property(i => i.Id).HasColumnName("id").ValueGeneratedNever();
            e.Property(i => i.FollowUpId).HasColumnName("follow_up_id");
            e.Property(i => i.Position).HasColumnName("position");
            e.Property(i => i.CatalogIssueId).HasColumnName("catalog_issue_id");
            e.Property(i => i.Other).HasColumnName("other").HasColumnType("jsonb");
            e.Property(i => i.Note).HasColumnName("note");
            e.Property(i => i.Photos).HasColumnName("photos").HasColumnType("jsonb");
            e.Property(i => i.Status).HasColumnName("status");
            e.Property(i => i.Resolution).HasColumnName("resolution");
            e.Property(i => i.ActionId).HasColumnName("action_id");
            e.Property(i => i.Matched).HasColumnName("matched").HasColumnType("jsonb");
            e.HasOne<FollowUpRow>().WithMany().HasForeignKey(i => i.FollowUpId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<CatalogIssue>().WithMany().HasForeignKey(i => i.CatalogIssueId).OnDelete(DeleteBehavior.Restrict);
            e.HasOne<ActionRow>().WithMany().HasForeignKey(i => i.ActionId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<HistoryRow>(e =>
        {
            e.ToTable("history");
            e.HasKey(h => new { h.SubjectId, h.EventId });
            e.Property(h => h.SubjectId).HasColumnName("subject_id");
            e.Property(h => h.EventId).HasColumnName("event_id");
            e.HasOne<EventRow>().WithMany().HasForeignKey(h => h.EventId).OnDelete(DeleteBehavior.Restrict);
        });
        model.Entity<ConversationRow>(e =>
        {
            e.ToTable("conversation");
            e.HasKey(c => new { c.FollowUpId, c.Way });
            e.Property(c => c.FollowUpId).HasColumnName("follow_up_id");
            e.Property(c => c.Way).HasColumnName("way");
            e.Property(c => c.HeardAt).HasColumnName("heard_at");
            e.Property(c => c.SeenAt).HasColumnName("seen_at");
            e.HasOne<FollowUpRow>().WithMany().HasForeignKey(c => c.FollowUpId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}

internal sealed record DetailsTemplateRow(Guid Id, string Name, string Sections, bool Retired);
internal sealed record DetailsPhotoRow(Guid Id, byte[] Jpeg, DateTimeOffset At, string By);
internal sealed record CatalogActionRow(
    Guid Id, string Name, Tool Tool, Guid? TemplateId, bool Retired);
internal sealed record EstimateTemplateRow(Guid Id, string Name, bool Retired);
internal sealed record EstimateTemplateLineRow(Guid TemplateId, int Position, string Item, int Quantity, decimal Price, bool Taxed, string? Listed);
internal sealed record CatalogVersionRow(int Id, int Version);

internal sealed record FollowUpRow(Guid Id, int Version, string CustomerId, string CustomerName, string? VisitSystem, string? VisitKind, string? VisitId, DateOnly? VisitDate,
    string? VisitTechnician, string? Technician, bool EquipmentOff, Guid? SplitFrom, string? LinkKey);

/// <param name="Matched">The catalog actions as they were when the lookup ran, so a sent follow-up keeps them.</param>
internal sealed record IssueRow(Guid Id, Guid FollowUpId, int Position, Guid? CatalogIssueId, string? Other, string Note, string Photos, string Status, string? Resolution,
    Guid? ActionId, string Matched);

/// <param name="Chosen">The catalog action as it was, for the same reason.</param>
internal sealed record ActionRow(Guid Id, string Chosen, string Status, Guid? EstimateId, string? Link);
internal sealed record EstimateRow(Guid Id, string Lines, bool Edited, string? Outcome);

/// <summary>When the customer last replied one way, and how far the office has looked.</summary>
internal sealed record ConversationRow(Guid FollowUpId, string Way, DateTimeOffset? HeardAt, DateTimeOffset? SeenAt);

/// <summary>Puts an event in the history of a follow-up or an issue.</summary>
internal sealed record HistoryRow(Guid SubjectId, Guid EventId);

/// <summary>Only for <c>dotnet ef</c>, which never connects to write a migration.</summary>
internal sealed class DesignTime : IDesignTimeDbContextFactory<FollowUpsDb>
{
    public FollowUpsDb CreateDbContext(string[] args) => new(FollowUpsDb.Options("Host=localhost"));
}
