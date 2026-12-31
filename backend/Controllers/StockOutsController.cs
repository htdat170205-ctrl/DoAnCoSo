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
public class StockOutsController : ControllerBase
{
    private readonly AppDbContext _db;
    private readonly ILogger<StockOutsController> _logger;
    public StockOutsController(AppDbContext db, ILogger<StockOutsController> logger)
    {
        _db = db;
        _logger = logger;
    }

    [HttpGet("options")]
    public async Task<IActionResult> GetOptions()
    {
        var list = await _db.StockOuts
            .Include(s => s.Customer)
            .Include(s => s.Details).ThenInclude(d => d.Product)
            .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
            .Where(s => s.Status != VoucherStatus.Cancelled)
            .OrderByDescending(s => s.ExportDate)
            .ThenByDescending(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Status,
                s.CustomerId,
                CustomerName = s.Customer.Name,
                s.ExportDate,
                s.TotalAmount,
                s.PaidAmount,
                s.ReturnedAmount,
                s.RefundedAmount,
                RemainingDebt = Math.Max(0, s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount),
                Details = s.Details.Select(d => new
                {
                    d.Id,
                    d.ProductId,
                    d.InventoryBatchId,
                    ProductSku = d.Product.Sku,
                    ProductName = d.Product.Name,
                    BatchCode = d.InventoryBatch.BatchCode,
                    d.Quantity,
                    d.UnitPrice,
                    d.TotalPrice
                })
            })
            .ToListAsync();
        return Ok(list);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? warehouseId = null,
        [FromQuery] int? customerId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.StockOuts
            .Include(s => s.Warehouse)
            .Include(s => s.Customer)
            .Include(s => s.User)
            .Include(s => s.Details).ThenInclude(d => d.Product)
            .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
            .AsQueryable();

        if (warehouseId.HasValue) query = query.Where(s => s.WarehouseId == warehouseId.Value);
        if (customerId.HasValue) query = query.Where(s => s.CustomerId == customerId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(s => s.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(s =>
                s.Code.ToLower().Contains(term) ||
                s.Customer.Name.ToLower().Contains(term) ||
                (s.Note != null && s.Note.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var list = await query
            .OrderByDescending(s => s.ExportDate)
            .ThenByDescending(s => s.Id)
            .Skip((pNum - 1) * pSize)
            .Take(pSize)
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Status,
                s.WarehouseId,
                WarehouseName = s.Warehouse.Name,
                s.CustomerId,
                CustomerName = s.Customer.Name,
                CreatedBy = s.User.FullName,
                s.ExportDate,
                s.TotalAmount,
                s.PaidAmount,
                s.ReturnedAmount,
                s.RefundedAmount,
                RemainingDebt = s.Status == VoucherStatus.Cancelled ? 0 : Math.Max(0, s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount),
                s.DueDate,
                IsOverdue = s.Status == VoucherStatus.Confirmed && s.DueDate.HasValue && s.DueDate.Value < DateTime.UtcNow && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0,
                s.Note,
                Details = s.Details.Select(d => new
                {
                    d.Id,
                    d.ProductId,
                    d.InventoryBatchId,
                    ProductSku = d.Product.Sku,
                    ProductName = d.Product.Name,
                    BatchCode = d.InventoryBatch.BatchCode,
                    Barcode = d.InventoryBatch.Barcode,
                    ManufactureDate = d.InventoryBatch.ManufactureDate,
                    ExpiryDate = d.InventoryBatch.ExpiryDate,
                    d.Quantity,
                    d.UnitPrice,
                    d.TotalPrice
                })
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(list.Cast<object>().ToList(), totalCount, pNum, pSize));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] CreateStockOutRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (request.ReservationId.HasValue) return BadRequest(new { message = "Hãy lập phiếu từ đơn giữ chỗ." });
        if (User.IsInRole(UserRoles.Warehouse) && request.PaidAmount > 0)
            return StatusCode(403, new { message = "Thủ kho không được phép ghi nhận thanh toán khi lập phiếu." });
        var draft = await VoucherDraftService.CreateAsync(_db, "PX", userId, request);
        return Ok(new { draft.Id, draft.Code, draft.Status });
    }

    [HttpPost("drafts/{id:int}/approve")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Approve(int id)
    {
        var draft = await _db.VoucherDrafts.FirstOrDefaultAsync(d => d.Id == id && d.Kind == "PX");
        if (draft == null) return NotFound();
        if (draft.Status != "Pending") return BadRequest(new { message = "Phiếu không còn chờ duyệt." });
        var request = VoucherDraftService.Read<CreateStockOutRequest>(draft);
        return await Confirm(request, draft);
    }

    private async Task<IActionResult> Confirm(CreateStockOutRequest request, VoucherDraft draft)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var warehouse = await _db.Warehouses.FindAsync(request.WarehouseId);
            if (warehouse == null) return BadRequest(new { message = "Kho không tồn tại." });

            var customer = await _db.Customers.FindAsync(request.CustomerId);
            if (customer == null) return BadRequest(new { message = "Khách hàng không tồn tại." });

            var modeInput = (request.ExportMode ?? "MANUAL").ToUpperInvariant();
            if (modeInput is not ("MANUAL" or "FIFO" or "FEFO") ||
                request.Details.Any(d => modeInput == "MANUAL" ? !d.InventoryBatchId.HasValue : !d.ProductId.HasValue))
                return BadRequest(new { message = "Chế độ xuất hoặc dòng hàng không hợp lệ." });
            if (request.Details.Select(d => modeInput == "MANUAL" ? d.InventoryBatchId : d.ProductId).Distinct().Count() != request.Details.Count)
                return BadRequest(new { message = "Mỗi lô hoặc sản phẩm chỉ được xuất hiện một lần theo chế độ xuất." });
            StockReservation? reservation = null;
            if (request.ReservationId.HasValue)
            {
                reservation = await _db.StockReservations.Include(r => r.Details).ThenInclude(d => d.InventoryBatch)
                    .FirstOrDefaultAsync(r => r.Id == request.ReservationId.Value);
                if (reservation == null || reservation.Status != ReservationStatus.AwaitingApproval ||
                    reservation.ExpiresAt <= DateTime.UtcNow || reservation.WarehouseId != request.WarehouseId ||
                    reservation.CustomerId != request.CustomerId || modeInput != "MANUAL")
                    return BadRequest(new { message = "Đơn giữ chỗ không còn hợp lệ để duyệt." });
                foreach (var group in reservation.Details.GroupBy(d => d.InventoryBatchId))
                {
                    var batch = group.First().InventoryBatch;
                    var qty = group.Sum(d => d.Quantity);
                    if (batch.ReservedQuantity < qty || batch.RemainingQuantity < qty)
                        return BadRequest(new { message = "Tồn giữ chỗ không đủ." });
                    batch.ReservedQuantity -= qty;
                }
            }
            var allocatedLines = new List<(InventoryBatch batch, decimal qty, decimal unitPrice)>();
            var mode = (request.ExportMode ?? "MANUAL").ToUpperInvariant();
            if (User.IsInRole(UserRoles.Warehouse) && request.PaidAmount > 0)
                return StatusCode(403, new { message = "Thủ kho không được phép ghi nhận thanh toán khi lập phiếu." });

            if (mode is "FIFO" or "FEFO")
            {
                var prodIds = request.Details.Where(d => d.ProductId.HasValue).Select(d => d.ProductId!.Value).Distinct().ToList();
                var products = await _db.Products.Where(p => prodIds.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
                if (prodIds.Count == 0 || products.Count != prodIds.Count)
                    return BadRequest(new { message = "Chế độ FIFO/FEFO yêu cầu chọn sản phẩm hợp lệ." });

                var now = DateTime.UtcNow;
                var warehouseBatches = await _db.InventoryBatches
                    .Where(b => b.WarehouseId == request.WarehouseId
                        && prodIds.Contains(b.ProductId)
                        && (b.RemainingQuantity - b.ReservedQuantity) > 0
                        && (!b.ExpiryDate.HasValue || b.ExpiryDate.Value >= now))
                    .ToListAsync();

                foreach (var item in request.Details)
                {
                    var pid = item.ProductId!.Value;
                    var ordered = mode == "FEFO"
                        ? warehouseBatches.Where(b => b.ProductId == pid && (b.RemainingQuantity - b.ReservedQuantity) > 0)
                            .OrderBy(b => b.ExpiryDate ?? DateTime.MaxValue).ThenBy(b => b.ImportDate).ToList()
                        : warehouseBatches.Where(b => b.ProductId == pid && (b.RemainingQuantity - b.ReservedQuantity) > 0)
                            .OrderBy(b => b.ImportDate).ToList();

                    var totalAvail = ordered.Sum(b => b.RemainingQuantity - b.ReservedQuantity);
                    if (totalAvail < item.Quantity)
                        return BadRequest(new { message = $"Sản phẩm '{products[pid].Name}' tại '{warehouse.Name}' không đủ tồn khả dụng (Khả dụng: {totalAvail}, Xuất: {item.Quantity})." });

                    var need = item.Quantity;
                    foreach (var b in ordered)
                    {
                        if (need <= 0) break;
                        var take = Math.Min(need, b.RemainingQuantity - b.ReservedQuantity);
                        b.RemainingQuantity -= take;
                        need -= take;
                        var price = item.UnitPrice.HasValue && item.UnitPrice.Value > 0 ? item.UnitPrice.Value : b.SalePrice;
                        allocatedLines.Add((b, take, price));
                    }
                }
            }
            else
            {
                var batchIds = request.Details.Where(d => d.InventoryBatchId.HasValue).Select(d => d.InventoryBatchId!.Value).Distinct().ToList();
                var batches = await _db.InventoryBatches
                    .Include(b => b.Product)
                    .Where(b => batchIds.Contains(b.Id) && b.WarehouseId == request.WarehouseId)
                    .ToDictionaryAsync(b => b.Id);

                if (batchIds.Count == 0 || batches.Count != batchIds.Count)
                    return BadRequest(new { message = "Có lô hàng không tồn tại hoặc không thuộc kho đã chọn." });

                var now = DateTime.UtcNow;
                foreach (var item in request.Details)
                {
                    var b = batches[item.InventoryBatchId!.Value];
                    if (b.ExpiryDate.HasValue && b.ExpiryDate.Value < now)
                        return BadRequest(new { message = $"Lô '{b.BatchCode}' ({b.Product.Name}) đã hết hạn sử dụng, không thể xuất bán." });
                    if (b.AvailableQuantity < item.Quantity)
                        return BadRequest(new { message = $"Lô '{b.BatchCode}' ({b.Product.Name}) không đủ tồn khả dụng (Khả dụng: {b.AvailableQuantity}, Xuất: {item.Quantity})." });

                    b.RemainingQuantity -= item.Quantity;
                    var price = item.UnitPrice.HasValue && item.UnitPrice.Value > 0 ? item.UnitPrice.Value : b.SalePrice;
                    allocatedLines.Add((b, item.Quantity, price));
                }
            }

            var totalAmount = allocatedLines.Sum(l => l.qty * l.unitPrice);
            if (request.PaidAmount > totalAmount)
                return BadRequest(new { message = "Số tiền thanh toán ngay không được vượt quá tổng tiền phiếu xuất." });

            var unpaid = totalAmount - request.PaidAmount;
            if (customer.DebtLimit > 0 && customer.CurrentDebt + unpaid > customer.DebtLimit)
                return BadRequest(new { message = $"Khách hàng '{customer.Name}' vượt hạn mức công nợ ({customer.CurrentDebt + unpaid:N0} > {customer.DebtLimit:N0})." });

            var code = draft.Code;
            var exportDate = request.ExportDate ?? DateTime.UtcNow;

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, exportDate);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            var stockOut = new StockOut
            {
                Code = code,
                WarehouseId = request.WarehouseId,
                CustomerId = request.CustomerId,
                UserId = userId,
                ExportDate = exportDate,
                TotalAmount = totalAmount,
                PaidAmount = request.PaidAmount,
                DueDate = request.DueDate,
                Status = VoucherStatus.Confirmed,
                Note = string.IsNullOrWhiteSpace(request.Note) ? $"Xuất kho ({mode})" : request.Note.Trim()
            };

            foreach (var (batch, qty, unitPrice) in allocatedLines)
            {
                stockOut.Details.Add(new StockOutDetail
                {
                    ProductId = batch.ProductId,
                    InventoryBatchId = batch.Id,
                    Quantity = qty,
                    UnitPrice = unitPrice,
                    TotalPrice = qty * unitPrice
                });

                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = request.WarehouseId,
                    ProductId = batch.ProductId,
                    InventoryBatchId = batch.Id,
                    BatchCode = batch.BatchCode,
                    TransactionType = StockCardTransactionTypes.Out,
                    ReferenceCode = code,
                    QuantityChange = -qty,
                    BalanceAfter = batch.RemainingQuantity,
                    Note = $"Xuất kho cho {customer.Name} ({mode} - {batch.BatchCode})",
                    CreatedByUserId = userId,
                    CreatedAt = exportDate
                });
            }

            _db.StockOuts.Add(stockOut);
            if (reservation != null)
                reservation.Status = ReservationStatus.Fulfilled;
            await _db.SaveChangesAsync();

            DebtLedgerService.AppendCustomerEntry(
                _db, customer, DebtLedgerEntryTypes.InvoiceOut, code,
                debitAmount: totalAmount, creditAmount: 0, entryDate: exportDate, userId: userId,
                note: $"Phát sinh công nợ phiếu xuất {code}", stockOutId: stockOut.Id);

            if (request.PaidAmount > 0)
            {
                var payment = new Payment
                {
                    Code = $"PT-{DateTime.UtcNow:yyyyMMddHHmmss}-{Random.Shared.Next(100, 999)}",
                    TargetType = PaymentTargetTypes.Customer,
                    CustomerId = customer.Id,
                    StockOutId = stockOut.Id,
                    Amount = request.PaidAmount,
                    PaymentDate = exportDate,
                    PaymentMethod = "Cash",
                    Note = $"Thanh toán khi xuất kho {code}",
                    UserId = userId,
                    Status = PaymentStatus.Approved,
                    ApprovedByUserId = userId,
                    ApprovedAt = exportDate
                };
                payment.Allocations.Add(new PaymentAllocation { StockOutId = stockOut.Id, Amount = request.PaidAmount });
                _db.Payments.Add(payment);
                await _db.SaveChangesAsync();

                DebtLedgerService.AppendCustomerEntry(
                    _db, customer, DebtLedgerEntryTypes.PaymentReceipt, payment.Code,
                    debitAmount: 0, creditAmount: request.PaidAmount, entryDate: exportDate, userId: userId,
                    note: $"Thanh toán ngay khi xuất kho {code}", stockOutId: stockOut.Id, paymentId: payment.Id);
            }

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CREATE_STOCK_OUT",
                EntityType = "StockOut",
                EntityId = stockOut.Id.ToString(),
                Details = $"Lập phiếu xuất {stockOut.Code}, tổng tiền {stockOut.TotalAmount:N0}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            draft.Status = VoucherDraftStatus.Confirmed;
            draft.VoucherId = stockOut.Id;
            draft.ProcessedByUserId = userId;
            draft.ProcessedAt = DateTime.UtcNow;
            if (reservation != null) reservation.FulfilledStockOutId = stockOut.Id;
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { stockOut.Id, stockOut.Code, stockOut.TotalAmount, stockOut.PaidAmount });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi tạo phiếu xuất kho (DraftId={DraftId}, WarehouseId={WarehouseId}, CustomerId={CustomerId})",
                draft.Id, request.WarehouseId, request.CustomerId);
            return StatusCode(500, new { message = "Lỗi khi tạo phiếu xuất kho. Vui lòng thử lại sau." });
        }
    }

    [HttpPost("{id:int}/cancel")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Cancel(int id)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var stockOut = await _db.StockOuts
                .Include(s => s.Customer)
                .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (stockOut == null) return NotFound();
            if (stockOut.ReturnedAmount > 0 || await _db.StockReturns.AnyAsync(r => r.StockOutId == id))
                return BadRequest(new { message = "Không thể hủy phiếu xuất đã có hàng trả. Tồn kho của hàng trả đã được cập nhật." });
            if (stockOut.PaidAmount > 0)
                return BadRequest(new { message = "Không thể hủy phiếu xuất đã ghi nhận thanh toán." });
            if (stockOut.Status == VoucherStatus.Cancelled)
                return BadRequest(new { message = "Phiếu xuất này đã bị hủy trước đó." });

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, stockOut.ExportDate);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            stockOut.Status = VoucherStatus.Cancelled;
            var unpaid = Math.Max(0, stockOut.TotalAmount - stockOut.PaidAmount - stockOut.ReturnedAmount);
            if (unpaid > 0)
            {
                DebtLedgerService.AppendCustomerEntry(
                    _db, stockOut.Customer, DebtLedgerEntryTypes.CancelInvoice, stockOut.Code,
                    debitAmount: 0, creditAmount: unpaid, entryDate: DateTime.UtcNow, userId: userId,
                    note: $"Bút toán đối ứng hủy phiếu xuất {stockOut.Code}", stockOutId: stockOut.Id);
            }

            foreach (var detail in stockOut.Details)
            {
                detail.InventoryBatch.RemainingQuantity += detail.Quantity;
                _db.StockCardEntries.Add(new StockCardEntry
                {
                    WarehouseId = stockOut.WarehouseId,
                    ProductId = detail.ProductId,
                    InventoryBatchId = detail.InventoryBatchId,
                    BatchCode = detail.InventoryBatch.BatchCode,
                    TransactionType = StockCardTransactionTypes.CancelOut,
                    ReferenceCode = stockOut.Code,
                    QuantityChange = detail.Quantity,
                    BalanceAfter = detail.InventoryBatch.RemainingQuantity,
                    Note = $"Hủy phiếu xuất {stockOut.Code}",
                    CreatedByUserId = userId
                });
            }

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CANCEL_STOCK_OUT",
                EntityType = "StockOut",
                EntityId = stockOut.Id.ToString(),
                Details = $"Hủy phiếu xuất {stockOut.Code}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = $"Đã hủy phiếu xuất {stockOut.Code} và hoàn trả tồn kho." });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi hủy phiếu xuất (StockOutId={StockOutId})", id);
            return StatusCode(500, new { message = "Lỗi khi hủy phiếu xuất. Vui lòng thử lại sau." });
        }
    }

    [HttpGet("{id:int}/pdf")]
    public async Task<IActionResult> ExportPdf(int id)
    {
        var stockOut = await _db.StockOuts
            .Include(s => s.Warehouse)
            .Include(s => s.Customer)
            .Include(s => s.User)
            .Include(s => s.Details).ThenInclude(d => d.Product)
            .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
            .FirstOrDefaultAsync(s => s.Id == id);

        if (stockOut == null) return NotFound();

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4);
                page.Margin(28);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Column(col =>
                {
                    col.Item().Text("PHIẾU XUẤT KHO").Bold().FontSize(16).AlignCenter();
                    col.Item().Text($"Mã phiếu: {stockOut.Code}  |  Trạng thái: {(stockOut.Status == VoucherStatus.Cancelled ? "ĐÃ HỦY" : "Đã xác nhận")}").AlignCenter();
                    col.Item().PaddingTop(8).Text($"Ngày xuất: {DebtLedgerService.ToBusinessTime(stockOut.ExportDate):dd/MM/yyyy HH:mm}  |  Kho: {stockOut.Warehouse.Name}");
                    col.Item().Text($"Khách hàng: {stockOut.Customer.Name}  |  Người lập: {stockOut.User.FullName}");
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
                            foreach (var t in new[] { "Sản phẩm", "Mã lô", "Mã vạch", "SL", "Đơn giá", "Thành tiền" })
                                h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text(t).Bold();
                        });
                        foreach (var d in stockOut.Details)
                        {
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(d.Product.Name);
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(d.InventoryBatch.BatchCode);
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(d.InventoryBatch.Barcode);
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(d.Quantity.ToString("N0"));
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(d.UnitPrice.ToString("N0"));
                            table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(d.TotalPrice.ToString("N0"));
                        }
                    });

                    col.Item().PaddingTop(10).AlignRight().Text($"Tổng cộng: {stockOut.TotalAmount:N0} VNĐ").Bold().FontSize(12);
                    col.Item().AlignRight().Text($"Đã thu: {stockOut.PaidAmount:N0} VNĐ  |  Còn nợ: {(stockOut.TotalAmount - stockOut.PaidAmount):N0} VNĐ");

                    col.Item().PaddingTop(30).Row(row =>
                    {
                        row.RelativeItem().AlignCenter().Text("Người lập phiếu\n(Ký, họ tên)");
                        row.RelativeItem().AlignCenter().Text("Người nhận hàng\n(Ký, họ tên)");
                        row.RelativeItem().AlignCenter().Text("Thủ kho\n(Ký, họ tên)");
                    });
                });
            });
        }).GeneratePdf();

        return File(pdfBytes, "application/pdf", $"{stockOut.Code}.pdf");
    }
}
