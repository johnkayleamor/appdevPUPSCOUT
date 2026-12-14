using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using appdevPUPSCOUT.Models;

namespace appdevPUPSCOUT.Data;

public class ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : IdentityDbContext<ApplicationUser>(options)
{
    public DbSet<Building> Buildings => Set<Building>();
    public DbSet<Floor> Floors => Set<Floor>();
    public DbSet<Room> Rooms => Set<Room>();
    public DbSet<Equipment> Equipment => Set<Equipment>();
    public DbSet<Ticket> Tickets => Set<Ticket>();
    public DbSet<TicketNote> TicketNotes => Set<TicketNote>();
    public DbSet<TicketComment> TicketComments => Set<TicketComment>();
    public DbSet<TicketStatusHistory> TicketStatusHistories => Set<TicketStatusHistory>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();
    public DbSet<Notification> Notifications => Set<Notification>();
    public DbSet<OtpCode> OtpCodes => Set<OtpCode>();
    public DbSet<ReportSubmissionToken> ReportSubmissionTokens => Set<ReportSubmissionToken>();

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Ticket>().HasOne(t => t.Room).WithMany()
            .HasForeignKey(t => t.RoomId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Ticket>().HasOne(t => t.Equipment).WithMany()
            .HasForeignKey(t => t.EquipmentId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Ticket>().HasOne(t => t.Reporter).WithMany()
            .HasForeignKey(t => t.ReporterId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<Ticket>().HasOne(t => t.Assignee).WithMany()
            .HasForeignKey(t => t.AssigneeId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Ticket>().HasIndex(t => t.TrackingNumber).IsUnique();
        builder.Entity<Ticket>().HasIndex(t => t.Status);
        builder.Entity<Ticket>().HasIndex(t => t.CreatedAt);
        builder.Entity<Ticket>().HasIndex(t => t.NeedsAssignment);
        builder.Entity<Ticket>().HasIndex(t => t.RoomId);
        builder.Entity<Ticket>().HasIndex(t => t.EquipmentId);
        builder.Entity<Ticket>().HasIndex(t => new { t.RoomId, t.OtherEquipmentNameNormalized });
        builder.Entity<Ticket>().ToTable(t => t.HasCheckConstraint(
            "CK_Tickets_EquipmentOrOther",
            "((EquipmentId IS NOT NULL AND OtherEquipmentName IS NULL AND OtherEquipmentNameNormalized IS NULL) " +
            "OR (EquipmentId IS NULL AND OtherEquipmentName IS NOT NULL AND OtherEquipmentNameNormalized IS NOT NULL))"));

        builder.Entity<ReportSubmissionToken>().HasIndex(t => new { t.UserId, t.Token }).IsUnique();

        builder.Entity<TicketNote>().HasOne(n => n.Ticket).WithMany(t => t.Notes)
            .HasForeignKey(n => n.TicketId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TicketNote>().HasOne(n => n.Author).WithMany()
            .HasForeignKey(n => n.AuthorId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<TicketComment>().HasOne(c => c.Ticket).WithMany(t => t.Comments)
            .HasForeignKey(c => c.TicketId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TicketComment>().HasOne(c => c.Author).WithMany()
            .HasForeignKey(c => c.AuthorId).OnDelete(DeleteBehavior.Restrict);
        builder.Entity<TicketStatusHistory>().HasOne(h => h.Ticket).WithMany(t => t.StatusHistory)
            .HasForeignKey(h => h.TicketId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<TicketStatusHistory>().HasOne(h => h.ChangedBy).WithMany()
            .HasForeignKey(h => h.ChangedByUserId).OnDelete(DeleteBehavior.Restrict);

        builder.Entity<Notification>().HasOne(n => n.User).WithMany()
            .HasForeignKey(n => n.UserId).OnDelete(DeleteBehavior.Cascade);
        builder.Entity<Notification>().HasOne(n => n.Ticket).WithMany()
            .HasForeignKey(n => n.TicketId).OnDelete(DeleteBehavior.Cascade);

        builder.Entity<Building>().HasData(new Building { Id = 1, Name = "Main Building" });
        builder.Entity<Floor>().HasData(new Floor { Id = 1, Name = "1st Floor", BuildingId = 1 });
        builder.Entity<Room>().HasData(new Room { Id = 1, Name = "Room 101", IsActive = true, FloorId = 1 });
        builder.Entity<Equipment>().HasData(new Equipment { Id = 1, Name = "Projector", RoomId = 1 });
    }
}
