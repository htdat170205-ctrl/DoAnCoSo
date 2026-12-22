using System.Security.Claims;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using WarehouseDebt.Api.Data;
using WarehouseDebt.Api.DTOs;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class StockInsController : ControllerBase
{
    private readonly AppDbContext _db;
    public StockInsController(AppDbContext db) => _db = db;

    [HttpGet]
    public async Task<IActionResult> GetAll([FromQuery] int? warehouseId, [FromQuery] int? supplierId)
    {
        var query = _db.StockIns
            .Include(s => s.Warehouse)
            .Include(s => s.Supplier)
            .Include(s => s.User)
            .Include(s => s.Details).ThenInclude(d => d.Product)
            .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
            .AsQueryable();

        if (warehouseId.HasValue) query = query.Where(s => s.WarehouseId == warehouseId.Value);
        if (supplierId.HasValue) query = query.Where(s => s.SupplierId == supplierId.Value);

        var list = await query.OrderByDescending(s => s.ImportDate).ThenByDescending(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Status,
                s.WarehouseId,
                WarehouseName = s.Warehouse.Name,
                s.SupplierId,
                SupplierName = s.Supplier.Name,
                CreatedBy = s.User.FullName,
                s.ImportDate,
                s.TotalAmount,
                s.PaidAmount,
                s.ReturnedAmount,
                RemainingDebt = s.Status == VoucherStatus.Cancelled ? 0 : Math.Max(0, s.TotalAmount - s.PaidAmount - s.ReturnedAmount),
                s.DueDate,
                IsOverdue = s.Status == VoucherStatus.Confirmed && s.DueDate.HasValue && s.DueDate.Value < DateTime.UtcNow && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount) > 0,
                s.Note,
                Details = s.Details.Select(d => new
                {
                    d.Id,
                    d.ProductId,
                    d.InventoryBatchId,
                    ProductSku = d.Product.Sku,
                    ProductName = d.Product.Name,
                    BatchCode = d.InventoryBatch.BatchCode,
                    d.Barcode,
                    d.Quantity,
                    d.ImportPrice,
                    d.SalePrice,
                    d.TotalPrice,
                    d.ExpiryDate
                })
            })
            .ToListAsync();

        return Ok(list);
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] CreateStockInRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var warehouse = await _db.Warehouses.FindAsync(request.WarehouseId);
            if (warehouse == null) return BadRequest(new { message = "Kho không tồn tại." });

            var supplier = await _db.Suppliers.FindAsync(request.SupplierId);
            if (supplier == null) return BadRequest(new { message = "Nhà cung cấp không tồn tại." });

            var productIds = request.Details.Select(d => d.ProductId).Distinct().ToList();
            var products = await _db.Products.Where(p => productIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
            if (products.Count != productIds.Count)
                return BadRequest(new { message = "Có sản phẩm không tồn tại trong hệ thống." });

            var totalAmount = request.Details.Sum(d => d.Quantity * d.ImportPrice);
            if (request.PaidAmount > totalAmount)
                return BadRequest(new { message = "Số tiền thanh toán ngay không được vượt quá tổng tiền phiếu nhập." });

            var code = $"PN-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}";
            var importDate = request.ImportDate ?? DateTime.UtcNow;

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, importDate);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            var stockIn = new StockIn
            {
                Code = code,
                WarehouseId = request.WarehouseId,
                SupplierId = request.SupplierId,
                UserId = userId,
                ImportDate = importDate,
                TotalAmount = totalAmount,
                PaidAmount = request.PaidAmount,
                DueDate = request.DueDate,
                Status = VoucherStatus.Confirmed,
                Note = request.Note?.Trim()
            };
            _db.StockIns.Add(stockIn);
            await _db.SaveChangesAsync();

            int idx = 1;
            foreach (var item in request.Details)
            {
                var prod = products[item.ProductId];
                var suffix = Guid.NewGuid().ToString("N")[..4].ToUpperInvariant();
                var batchCode = $"LO-{prod.Sku}-{DateTime.UtcNow:yyMMddHHmmss}-{idx++}-{suffix}";
                var batch = new InventoryBatch
                {
                    BatchCode = batchCode,
                    Barcode = item.Barcode.Trim(),
                    WarehouseId = request.WarehouseId,
                    ProductId = item.ProductId,
                    ImportPrice = item.ImportPrice,
                    SalePrice = item.SalePrice,
                    InitialQuantity = item.Quantity,
                    RemainingQuantity = item.Quantity,
                    ImportDate = importDate,
                    ExpiryDate = item.ExpiryDate
                };
                _db.InventoryBatches.Add(batch);
                await _db.SaveChangesAsync();

                _db.StockInDetails.Add(new StockInDetail
                {
                    StockInId = stockIn.Id,
                    ProductId = item.ProductId,
                    InventoryBatchId = batch.Id,
                    Barcode = batch.Barcode,
                    Quantity = item.Quantity,
                    ImportPrice = item.ImportPrice,
                    SalePrice = item.SalePrice,
                    TotalPrice = item.Quantity * item.ImportPrice,
                    ExpiryDate = item.ExpiryDate
                });

                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = request.WarehouseId,
                    ProductId = item.ProductId,
                    InventoryBatchId = batch.Id,
                    BatchCode = batch.BatchCode,
                    TransactionType = StockCardTransactionTypes.In,
                    ReferenceCode = code,
                    QuantityChange = item.Quantity,
                    BalanceAfter = batch.RemainingQuantity,
                    Note = $"Nhập kho từ {supplier.Name} (Lô {batch.BatchCode})",
                    CreatedByUserId = userId,
                    CreatedAt = importDate
                });
            }

            DebtLedgerService.AppendSupplierEntry(
                _db, supplier, DebtLedgerEntryTypes.InvoiceIn, code,
                debitAmount: totalAmount, creditAmount: 0, entryDate: importDate, userId: userId,
                note: $"Phát sinh công nợ phiếu nhập {code}", stockInId: stockIn.Id);

            if (request.PaidAmount > 0)
            {
                var payment = new Payment
                {
                    Code = $"PC-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Supplier,
                    SupplierId = supplier.Id,
                    StockInId = stockIn.Id,
                    Amount = request.PaidAmount,
                    PaymentDate = importDate,
                    PaymentMethod = "Cash",
                    Note = $"Thanh toán khi nhập kho {code}",
                    UserId = userId
                };
                payment.Allocations.Add(new PaymentAllocation { StockInId = stockIn.Id, Amount = request.PaidAmount });
                _db.Payments.Add(payment);
                await _db.SaveChangesAsync();

                DebtLedgerService.AppendSupplierEntry(
                    _db, supplier, DebtLedgerEntryTypes.PaymentDisbursement, payment.Code,
                    debitAmount: 0, creditAmount: request.PaidAmount, entryDate: importDate, userId: userId,
                    note: $"Thanh toán ngay khi nhập kho {code}", stockInId: stockIn.Id, paymentId: payment.Id);
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { stockIn.Id, stockIn.Code, stockIn.TotalAmount, stockIn.PaidAmount });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return StatusCode(500, new { message = "Lỗi khi tạo phiếu nhập kho.", detail = ex.Message });
        }
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Cancel(int id)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var stockIn = await _db.StockIns
                .Include(s => s.Supplier)
                .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (stockIn == null) return NotFound();
            if (stockIn.Status == VoucherStatus.Cancelled)
                return BadRequest(new { message = "Phiếu nhập này đã bị hủy trước đó." });

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, stockIn.ImportDate);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            foreach (var detail in stockIn.Details)
            {
                if (detail.InventoryBatch.RemainingQuantity < detail.Quantity)
                {
                    return BadRequest(new
                    {
                        message = $"Không thể hủy phiếu vì lô '{detail.InventoryBatch.BatchCode}' đã được xuất/chuyển kho một phần."
                    });
                }
            }

            stockIn.Status = VoucherStatus.Cancelled;
            var unpaid = Math.Max(0, stockIn.TotalAmount - stockIn.PaidAmount - stockIn.ReturnedAmount);
            if (unpaid > 0)
            {
                DebtLedgerService.AppendSupplierEntry(
                    _db, stockIn.Supplier, DebtLedgerEntryTypes.CancelInvoice, stockIn.Code,
                    debitAmount: 0, creditAmount: unpaid, entryDate: DateTime.UtcNow, userId: userId,
                    note: $"Bút toán đối ứng hủy phiếu nhập {stockIn.Code}", stockInId: stockIn.Id);
            }

            foreach (var detail in stockIn.Details)
            {
                detail.InventoryBatch.RemainingQuantity = 0;
                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = stockIn.WarehouseId,
                    ProductId = detail.ProductId,
                    InventoryBatchId = detail.InventoryBatchId,
                    BatchCode = detail.InventoryBatch.BatchCode,
                    TransactionType = StockCardTransactionTypes.CancelIn,
                    ReferenceCode = stockIn.Code,
                    QuantityChange = -detail.Quantity,
                    BalanceAfter = 0,
                    Note = $"Hủy phiếu nhập {stockIn.Code}",
                    CreatedByUserId = userId
                });
            }

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = $"Đã hủy phiếu nhập {stockIn.Code}" });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            return StatusCode(500, new { message = "Lỗi khi hủy phiếu nhập.", detail = ex.Message });
        }
    }

    [HttpGet("{id:int}/pdf")]
    public async Task<IActionResult> ExportPdf(int id)
    {
        var stockIn = await _db.StockIns
            .Include(s => s.Warehouse)
            .Include(s => s.Supplier)
            .Include(s => s.User)
            .Include(s => s.Details).ThenInclude(d => d.Product)
            .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (stockIn == null) return NotFound();

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text("PHIẾU NHẬP KHO").Bold().FontSize(16).AlignCenter();
                    col.Item().Text($"Mã phiếu: {stockIn.Code}  |  Trạng thái: {(stockIn.Status == VoucherStatus.Cancelled ? "ĐÃ HỦY" : "Đã xác nhận")}").AlignCenter();
                    col.Item().PaddingTop(8).Text($"Ngày nhập: {stockIn.ImportDate:dd/MM/yyyy HH:mm}  |  Kho: {stockIn.Warehouse.Name}");
                    col.Item().Text($"Nhà cung cấp: {stockIn.Supplier.Name}  |  Người lập: {stockIn.User.FullName}");
                });

                page.Content().PaddingTop(12).Column(col =>
                {
                    col.Item().Table(table =>
                    {
                        table.ColumnsDefinition(cols =>
                        {
                            cols.RelativeColumn(2.4f);
                            cols.RelativeColumn(1.4f);
                            cols.RelativeColumn(1.4f);
                            cols.RelativeColumn(0.8f);
                            cols.RelativeColumn(1.2f);
                            cols.RelativeColumn(1.4f);
                        });
                        table.Header(h =>
                        {
                            foreach (var t in new[] { "Sản phẩm", "Mã lô", "Mã vạch", "SL", "Giá nhập", "Thành tiền" })
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text(t).Bold();
                        });
                        foreach (var d in stockIn.Details)
                        {
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(d.Product.Name);
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(d.InventoryBatch.BatchCode);
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(d.Barcode);
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(d.Quantity.ToString("N0"));
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(d.ImportPrice.ToString("N0"));
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(d.TotalPrice.ToString("N0"));
                        }
                    });

                    col.Item().PaddingTop(10).AlignRight().Text($"Tổng cộng: {stockIn.TotalAmount:N0} VNĐ").Bold().FontSize(12);
                    col.Item().AlignRight().Text($"Đã thanh toán: {stockIn.PaidAmount:N0} VNĐ  |  Còn nợ: {(stockIn.TotalAmount - stockIn.PaidAmount):N0} VNĐ");

                    col.Item().PaddingTop(30).Row(row =>
                    {
                        row.RelativeItem().AlignCenter().Text("Người lập phiếu\n(Ký, họ tên)");
                        row.RelativeItem().AlignCenter().Text("Người giao hàng\n(Ký, họ tên)");
                        row.RelativeItem().AlignCenter().Text("Thủ kho\n(Ký, họ tên)");
                    });
                });
            });
        }).GeneratePdf();

        return File(pdfBytes, "application/pdf", $"{stockIn.Code}.pdf");
    }
}
