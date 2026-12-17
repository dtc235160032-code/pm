using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using OPMS.Models;

namespace OPMS.Data;

public class ApplicationDbContext : IdentityDbContext<ApplicationUser>
{
    public ApplicationDbContext(DbContextOptions<ApplicationDbContext> options) : base(options) { }

    // 10 bảng nghiệp vụ chính
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Medicine> Medicines => Set<Medicine>();
    public DbSet<Inventory> Inventories => Set<Inventory>();
    public DbSet<Order> Orders => Set<Order>();
    public DbSet<OrderItem> OrderItems => Set<OrderItem>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();
    public DbSet<StockMovement> StockMovements => Set<StockMovement>();
    public DbSet<Invoice> Invoices => Set<Invoice>();
    public DbSet<Shipment> Shipments => Set<Shipment>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder b)
    {
        base.OnModelCreating(b);

        b.Entity<Medicine>().Property(m => m.Price).HasPrecision(18, 2);
        b.Entity<Medicine>().HasIndex(m => m.Name);
        b.Entity<Medicine>().HasOne(m => m.Category).WithMany(c => c.Medicines)
            .HasForeignKey(m => m.CategoryId).OnDelete(DeleteBehavior.Restrict);

        // Inventory: PK = FK = MedicineId (1-1) + CHECK constraint (lớp bảo vệ ở tầng CSDL)
        b.Entity<Inventory>().HasKey(i => i.MedicineId);
        b.Entity<Medicine>().HasOne(m => m.Inventory).WithOne(i => i.Medicine)
            .HasForeignKey<Inventory>(i => i.MedicineId);
        b.Entity<Inventory>().ToTable("Inventories", t => t.HasCheckConstraint(
            "CK_Inventory_Quantity",
            "\"QuantityOnHand\" >= 0 AND \"QuantityReserved\" >= 0 AND \"QuantityReserved\" <= \"QuantityOnHand\""));

        // Chống tạo đơn lặp: duy nhất theo (CustomerId, IdempotencyKey)
        b.Entity<Order>().HasIndex(o => new { o.CustomerId, o.IdempotencyKey }).IsUnique();
        b.Entity<Order>().HasIndex(o => o.Status);

        b.Entity<OrderItem>().Property(i => i.UnitPrice).HasPrecision(18, 2);
        b.Entity<OrderItem>().HasOne(i => i.Order).WithMany(o => o.Items).HasForeignKey(i => i.OrderId);
        b.Entity<OrderItem>().HasOne(i => i.Medicine).WithMany().HasForeignKey(i => i.MedicineId)
            .OnDelete(DeleteBehavior.Restrict);

        // Mỗi (đơn, thuốc) chỉ có 1 bản ghi giữ hàng
        b.Entity<StockReservation>().HasIndex(r => new { r.OrderId, r.MedicineId }).IsUnique();
        b.Entity<StockReservation>().HasOne(r => r.Order).WithMany(o => o.Reservations)
            .HasForeignKey(r => r.OrderId);

        b.Entity<StockMovement>().HasIndex(m => m.MedicineId);

        b.Entity<Invoice>().Property(i => i.Total).HasPrecision(18, 2);
        b.Entity<Invoice>().HasIndex(i => i.OrderId).IsUnique();
        b.Entity<Order>().HasOne(o => o.Invoice).WithOne(i => i.Order).HasForeignKey<Invoice>(i => i.OrderId);

        b.Entity<Shipment>().HasIndex(s => s.OrderId).IsUnique();
        b.Entity<Order>().HasOne(o => o.Shipment).WithOne(s => s.Order).HasForeignKey<Shipment>(s => s.OrderId);

        b.Entity<AuditLog>().HasIndex(a => a.At);
    }
}
