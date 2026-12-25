using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Models;

namespace WarehouseDebt.Api.Data;

public class AppDbContext : DbContext
{
    public AppDbContext(DbContextOptions<AppDbContext> options) : base(options) { }

    public DbSet<ProductUnitConversion> ProductUnitConversions => Set<ProductUnitConversion>();
    public DbSet<PurchaseOrder> PurchaseOrders => Set<PurchaseOrder>();
    public DbSet<PurchaseOrderLine> PurchaseOrderLines => Set<PurchaseOrderLine>();
    public DbSet<VoucherDraft> VoucherDrafts => Set<VoucherDraft>();
    public DbSet<User> Users => Set<User>();
    public DbSet<Warehouse> Warehouses => Set<Warehouse>();
    public DbSet<Category> Categories => Set<Category>();
    public DbSet<Unit> Units => Set<Unit>();
    public DbSet<Product> Products => Set<Product>();
    public DbSet<InventoryBatch> InventoryBatches => Set<InventoryBatch>();
    public DbSet<Supplier> Suppliers => Set<Supplier>();
    public DbSet<Customer> Customers => Set<Customer>();
    public DbSet<StockIn> StockIns => Set<StockIn>();
    public DbSet<StockInDetail> StockInDetails => Set<StockInDetail>();
    public DbSet<StockOut> StockOuts => Set<StockOut>();
    public DbSet<StockOutDetail> StockOutDetails => Set<StockOutDetail>();
    public DbSet<StockTransfer> StockTransfers => Set<StockTransfer>();
    public DbSet<StockTransferDetail> StockTransferDetails => Set<StockTransferDetail>();
    public DbSet<StockAdjustment> StockAdjustments => Set<StockAdjustment>();
    public DbSet<StockAdjustmentDetail> StockAdjustmentDetails => Set<StockAdjustmentDetail>();
    public DbSet<StockReturn> StockReturns => Set<StockReturn>();
    public DbSet<StockReturnDetail> StockReturnDetails => Set<StockReturnDetail>();
    public DbSet<ReturnRefund> ReturnRefunds => Set<ReturnRefund>();
    public DbSet<StockReservation> StockReservations => Set<StockReservation>();
    public DbSet<StockReservationDetail> StockReservationDetails => Set<StockReservationDetail>();
    public DbSet<StockCardEntry> StockCardEntries => Set<StockCardEntry>();
    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<PaymentAllocation> PaymentAllocations => Set<PaymentAllocation>();
    public DbSet<DebtLedgerEntry> DebtLedgerEntries => Set<DebtLedgerEntry>();
    public DbSet<AccountingPeriod> AccountingPeriods => Set<AccountingPeriod>();
    public DbSet<AuditLog> AuditLogs => Set<AuditLog>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);

        modelBuilder.Entity<ProductUnitConversion>().HasIndex(c => new { c.ProductId, c.UnitId }).IsUnique();
        modelBuilder.Entity<PurchaseOrder>().HasIndex(o => o.Code).IsUnique();
        modelBuilder.Entity<PurchaseOrder>().Property(o => o.Revision).IsConcurrencyToken();
        modelBuilder.Entity<PurchaseOrder>().Property(o => o.Status).IsConcurrencyToken();
        modelBuilder.Entity<PurchaseOrderLine>().Property(l => l.ReceivedBaseQuantity).IsConcurrencyToken();
        modelBuilder.Entity<PurchaseOrderLine>().HasOne(l => l.PurchaseOrder).WithMany(o => o.Lines)
            .HasForeignKey(l => l.PurchaseOrderId).OnDelete(DeleteBehavior.Cascade);
        modelBuilder.Entity<StockReservation>().Property(r => r.Status).IsConcurrencyToken();
        modelBuilder.Entity<StockIn>().Property(v => v.PaidAmount).IsConcurrencyToken();
        modelBuilder.Entity<StockOut>().Property(v => v.PaidAmount).IsConcurrencyToken();
        modelBuilder.Entity<StockIn>().Property(v => v.Status).IsConcurrencyToken();
        modelBuilder.Entity<StockIn>().Property(v => v.ReturnedAmount).IsConcurrencyToken();
        modelBuilder.Entity<StockIn>().Property(v => v.RefundedAmount).IsConcurrencyToken();
        modelBuilder.Entity<StockOut>().Property(v => v.Status).IsConcurrencyToken();
        modelBuilder.Entity<StockOut>().Property(v => v.ReturnedAmount).IsConcurrencyToken();
        modelBuilder.Entity<StockOut>().Property(v => v.RefundedAmount).IsConcurrencyToken();
        modelBuilder.Entity<StockReturn>().Property(r => r.RefundStatus).IsConcurrencyToken();
        modelBuilder.Entity<ReturnRefund>().HasIndex(r => r.Code).IsUnique();
        modelBuilder.Entity<ReturnRefund>().HasIndex(r => r.StockReturnId).IsUnique();
        modelBuilder.Entity<ReturnRefund>()
            .HasOne(r => r.StockReturn)
            .WithOne(sr => sr.Refund)
            .HasForeignKey<ReturnRefund>(r => r.StockReturnId)
            .OnDelete(DeleteBehavior.Restrict);
        modelBuilder.Entity<VoucherDraft>().HasIndex(d => d.Code).IsUnique();
        modelBuilder.Entity<VoucherDraft>().Property(d => d.Status).IsConcurrencyToken();
        modelBuilder.Entity<User>().HasIndex(u => u.Username).IsUnique();
        modelBuilder.Entity<Warehouse>().HasIndex(w => w.Code).IsUnique();
        modelBuilder.Entity<Category>().HasIndex(c => c.Name).IsUnique();
        modelBuilder.Entity<Unit>().HasIndex(u => u.Name).IsUnique();
        modelBuilder.Entity<Product>().HasIndex(p => p.Sku).IsUnique();
        modelBuilder.Entity<InventoryBatch>().HasIndex(b => b.BatchCode).IsUnique();
        modelBuilder.Entity<InventoryBatch>().HasIndex(b => b.Barcode);
        modelBuilder.Entity<InventoryBatch>().Property(b => b.RemainingQuantity).IsConcurrencyToken();
        modelBuilder.Entity<InventoryBatch>().Property(b => b.ReservedQuantity).IsConcurrencyToken();
        var supplierEntity = modelBuilder.Entity<Supplier>();
        supplierEntity.HasIndex(s => s.Code).IsUnique();
        var customerEntity = modelBuilder.Entity<Customer>();
        customerEntity.HasIndex(c => c.Code).IsUnique();
        if (string.Equals(Database.ProviderName, "Microsoft.EntityFrameworkCore.Sqlite", StringComparison.Ordinal))
        {
            supplierEntity.Property(s => s.CurrentDebt).IsConcurrencyToken();
            supplierEntity.Property(s => s.RowVersion).ValueGeneratedNever();
            customerEntity.Property(c => c.CurrentDebt).IsConcurrencyToken();
            customerEntity.Property(c => c.RowVersion).ValueGeneratedNever();
        }
        else
        {
            supplierEntity.Property(s => s.RowVersion).IsRowVersion();
            customerEntity.Property(c => c.RowVersion).IsRowVersion();
        }
        modelBuilder.Entity<StockIn>().HasIndex(s => s.Code).IsUnique();
        modelBuilder.Entity<StockOut>().HasIndex(s => s.Code).IsUnique();
        modelBuilder.Entity<StockTransfer>().HasIndex(s => s.Code).IsUnique();
        modelBuilder.Entity<StockTransfer>().Property(s => s.Status).IsConcurrencyToken().HasDefaultValue(StockTransferStatus.Received);
        modelBuilder.Entity<StockAdjustment>().HasIndex(s => s.Code).IsUnique();
        modelBuilder.Entity<StockAdjustment>().Property(s => s.Status).IsConcurrencyToken().HasDefaultValue(StockAdjustmentStatus.Approved);
        modelBuilder.Entity<StockReturn>().HasIndex(s => s.Code).IsUnique();
        modelBuilder.Entity<StockReservation>().HasIndex(s => s.Code).IsUnique();
        modelBuilder.Entity<Payment>().HasIndex(p => p.Code).IsUnique();
        modelBuilder.Entity<Payment>().Property(p => p.Status).IsConcurrencyToken().HasDefaultValue(PaymentStatus.Approved);
        modelBuilder.Entity<AccountingPeriod>().HasIndex(p => p.PeriodKey).IsUnique();

        foreach (var relationship in modelBuilder.Model.GetEntityTypes().SelectMany(e => e.GetForeignKeys()))
        {
            relationship.DeleteBehavior = DeleteBehavior.Restrict;
        }

        modelBuilder.Entity<StockInDetail>()
            .HasOne(d => d.StockIn)
            .WithMany(s => s.Details)
            .HasForeignKey(d => d.StockInId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<StockOutDetail>()
            .HasOne(d => d.StockOut)
            .WithMany(s => s.Details)
            .HasForeignKey(d => d.StockOutId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<StockTransferDetail>()
            .HasOne(d => d.StockTransfer)
            .WithMany(s => s.Details)
            .HasForeignKey(d => d.StockTransferId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<StockAdjustmentDetail>()
            .HasOne(d => d.StockAdjustment)
            .WithMany(s => s.Details)
            .HasForeignKey(d => d.StockAdjustmentId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<StockReturnDetail>()
            .HasOne(d => d.StockReturn)
            .WithMany(s => s.Details)
            .HasForeignKey(d => d.StockReturnId)
            .OnDelete(DeleteBehavior.Cascade);

        modelBuilder.Entity<StockReservationDetail>()
            .HasOne(d => d.StockReservation)
            .WithMany(s => s.Details)
            .HasForeignKey(d => d.StockReservationId)
            .OnDelete(DeleteBehavior.Cascade);

        var utcConverter = new Services.UtcDateTimeValueConverter();
        var nullableUtcConverter = new Services.UtcNullableDateTimeValueConverter();
        foreach (var entityType in modelBuilder.Model.GetEntityTypes())
        {
            foreach (var property in entityType.GetProperties())
            {
                if (property.ClrType == typeof(DateTime))
                {
                    property.SetValueConverter(utcConverter);
                }
                else if (property.ClrType == typeof(DateTime?))
                {
                    property.SetValueConverter(nullableUtcConverter);
                }
            }
        }
    }
}
