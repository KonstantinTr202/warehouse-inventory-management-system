using Microsoft.EntityFrameworkCore;
using WarehouseInventory.Data.Entities;

namespace WarehouseInventory.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options)
    {
    }

    public DbSet<User> Users => Set<User>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Cell> Cells => Set<Cell>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<StockBalance> StockBalances => Set<StockBalance>();
    public DbSet<Counterparty> Counterparties => Set<Counterparty>();
    public DbSet<MovementDocument> MovementDocuments => Set<MovementDocument>();
    public DbSet<MovementLine> MovementLines => Set<MovementLine>();

    public const string ReceiptSequence = "seq_receipt_number";
    public const string ShipmentSequence = "seq_shipment_number";

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasSequence<int>(ReceiptSequence).StartsAt(1);
        modelBuilder.HasSequence<int>(ShipmentSequence).StartsAt(1);

        modelBuilder.Entity<User>(e =>
        {
            e.HasIndex(x => x.Login).IsUnique();
            e.Property(x => x.Login).HasMaxLength(50);
            e.Property(x => x.FullName).HasMaxLength(120);
            e.Property(x => x.Role).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<Category>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.HasIndex(x => x.Name).IsUnique();
        });

        modelBuilder.Entity<Warehouse>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(100);
            e.Property(x => x.Address).HasMaxLength(200);
        });

        modelBuilder.Entity<Cell>(e =>
        {
            e.Property(x => x.Code).HasMaxLength(10);
            e.Property(x => x.Capacity).HasPrecision(12, 3);
            e.HasIndex(x => new { x.WarehouseId, x.Code }).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_Cells_Capacity", "\"Capacity\" > 0"));
            e.HasOne(x => x.Warehouse).WithMany(x => x.Cells).HasForeignKey(x => x.WarehouseId);
        });

        modelBuilder.Entity<Product>(e =>
        {
            e.Property(x => x.Sku).HasMaxLength(20);
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.Unit).HasMaxLength(10);
            e.Property(x => x.Barcode).HasMaxLength(20);
            e.Property(x => x.MinQuantity).HasPrecision(12, 3);
            e.HasIndex(x => x.Sku).IsUnique();
            // Одна ячейка — один товар (несколько NULL допустимы)
            e.HasIndex(x => x.CellId).IsUnique();
            e.ToTable(t => t.HasCheckConstraint("CK_Products_MinQuantity", "\"MinQuantity\" >= 0"));
            e.HasOne(x => x.Category).WithMany(x => x.Products).HasForeignKey(x => x.CategoryId);
            e.HasOne(x => x.Cell).WithMany().HasForeignKey(x => x.CellId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.Balance).WithOne(x => x.Product).HasForeignKey<StockBalance>(x => x.ProductId);
        });

        modelBuilder.Entity<StockBalance>(e =>
        {
            e.HasKey(x => x.ProductId);
            e.Property(x => x.Quantity).HasPrecision(12, 3);
            e.Property(x => x.Reserved).HasPrecision(12, 3).HasDefaultValue(0m);
            e.ToTable(t =>
            {
                t.HasCheckConstraint("CK_StockBalances_Quantity", "\"Quantity\" >= 0");
                t.HasCheckConstraint("CK_StockBalances_Reserved", "\"Reserved\" >= 0 AND \"Reserved\" <= \"Quantity\"");
            });
        });

        modelBuilder.Entity<Counterparty>(e =>
        {
            e.Property(x => x.Name).HasMaxLength(150);
            e.Property(x => x.Phone).HasMaxLength(30);
            e.Property(x => x.Kind).HasConversion<string>().HasMaxLength(20);
        });

        modelBuilder.Entity<MovementDocument>(e =>
        {
            e.Property(x => x.Number).HasMaxLength(20);
            e.Property(x => x.Comment).HasMaxLength(300);
            e.Property(x => x.CancelReason).HasMaxLength(300);
            e.Property(x => x.Type).HasConversion<string>().HasMaxLength(20);
            e.HasIndex(x => x.Number).IsUnique();
            e.HasOne(x => x.Counterparty).WithMany().HasForeignKey(x => x.CounterpartyId).OnDelete(DeleteBehavior.SetNull);
            e.HasOne(x => x.User).WithMany().HasForeignKey(x => x.UserId).OnDelete(DeleteBehavior.SetNull);
        });

        modelBuilder.Entity<MovementLine>(e =>
        {
            e.Property(x => x.Quantity).HasPrecision(12, 3);
            e.ToTable(t => t.HasCheckConstraint("CK_MovementLines_Quantity", "\"Quantity\" > 0"));
            e.HasOne(x => x.Document).WithMany(x => x.Lines).HasForeignKey(x => x.DocumentId);
            e.HasOne(x => x.Product).WithMany().HasForeignKey(x => x.ProductId).OnDelete(DeleteBehavior.Restrict);
        });
    }
}
