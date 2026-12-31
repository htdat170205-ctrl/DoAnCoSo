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
    private readonly ILogger<StockInsController> _logger;
    public StockInsController(AppDbContext db, ILogger<StockInsController> logger)
    {
        _db = db;
        _logger = logger;
    }

    [HttpGet("options")]
    public async Task<IActionResult> GetOptions()
    {
        var list = await _db.StockIns
            .Include(s => s.Supplier)
            .Include(s => s.Details).ThenInclude(d => d.Product)
            .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
            .Where(s => s.Status != VoucherStatus.Cancelled)
            .OrderByDescending(s => s.ImportDate)
            .ThenByDescending(s => s.Id)
            .Select(s => new
            {
                s.Id,
                s.Code,
                s.Status,
                s.SupplierId,
                SupplierName = s.Supplier.Name,
                s.ImportDate,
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
                    d.ImportPrice,
                    d.TotalPrice
                })
            })
            .ToListAsync();
        return Ok(list);
    }

    [HttpGet]
    public async Task<IActionResult> GetAll(
        [FromQuery] int? warehouseId = null,
        [FromQuery] int? supplierId = null,
        [FromQuery] string? status = null,
        [FromQuery] string? search = null,
        [FromQuery] int? page = null,
        [FromQuery] int? pageSize = null)
    {
        var (pNum, pSize) = PaginationHelper.Normalize(page, pageSize);
        var query = _db.StockIns
            .Include(s => s.Warehouse)
            .Include(s => s.Supplier)
            .Include(s => s.User)
            .Include(s => s.Details).ThenInclude(d => d.Product)
            .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
            .AsQueryable();

        if (warehouseId.HasValue) query = query.Where(s => s.WarehouseId == warehouseId.Value);
        if (supplierId.HasValue) query = query.Where(s => s.SupplierId == supplierId.Value);
        if (!string.IsNullOrWhiteSpace(status)) query = query.Where(s => s.Status == status);
        if (!string.IsNullOrWhiteSpace(search))
        {
            var term = search.Trim().ToLower();
            query = query.Where(s =>
                s.Code.ToLower().Contains(term) ||
                s.Supplier.Name.ToLower().Contains(term) ||
                (s.Note != null && s.Note.ToLower().Contains(term)));
        }

        var totalCount = await query.CountAsync();
        var list = await query
            .OrderByDescending(s => s.ImportDate)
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
                s.SupplierId,
                SupplierName = s.Supplier.Name,
                CreatedBy = s.User.FullName,
                s.ImportDate,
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
                    d.Barcode,
                    d.Quantity,
                    d.ImportPrice,
                    d.SalePrice,
                    d.TotalPrice,
                    d.ManufactureDate,
                    d.ExpiryDate
                })
            })
            .ToListAsync();

        return Ok(new PagedResult<object>(list.Cast<object>().ToList(), totalCount, pNum, pSize));
    }

    [HttpPost]
    [Authorize(Roles = $"{UserRoles.Admin},{UserRoles.Warehouse}")]
    public async Task<IActionResult> Create([FromBody] CreateStockInRequest request)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);
        if (User.IsInRole(UserRoles.Warehouse) && request.PaidAmount > 0)
            return StatusCode(403, new { message = "Thủ kho không được phép ghi nhận thanh toán khi lập phiếu." });
        if (request.PurchaseOrderId.HasValue)
        {
            var order = await _db.PurchaseOrders.FindAsync(request.PurchaseOrderId.Value);
            if (order == null || (order.Status != PurchaseOrderStatus.Open && order.Status != PurchaseOrderStatus.Partial))
                return BadRequest(new { message = "Đơn mua hàng không tồn tại hoặc đã hủy/đóng/nhận đủ, không thể nhập thêm." });
        }

        var (validationError, _, _, _) = await ValidateStockInRequestAsync(request);
        if (validationError != null) return validationError;

        var draft = await VoucherDraftService.CreateAsync(_db, "PN", userId, request);
        return Ok(new { draft.Id, draft.Code, draft.Status });
    }

    private async Task<(IActionResult? Error, Warehouse? Warehouse, Supplier? Supplier, Dictionary<int, Product>? Products)>
        ValidateStockInRequestAsync(CreateStockInRequest request, int? ignoreDraftId = null)
    {
        var warehouse = await _db.Warehouses.FindAsync(request.WarehouseId);
        if (warehouse == null) return (BadRequest(new { message = "Kho không tồn tại." }), null, null, null);

        var supplier = await _db.Suppliers.FindAsync(request.SupplierId);
        if (supplier == null) return (BadRequest(new { message = "Nhà cung cấp không tồn tại." }), null, null, null);

        var productIds = request.Details.Select(d => d.ProductId).Distinct().ToList();
        var products = await _db.Products
            .Include(p => p.Category)
            .Where(p => productIds.Contains(p.Id))
            .ToDictionaryAsync(p => p.Id);
        if (products.Count != productIds.Count)
            return (BadRequest(new { message = "Có sản phẩm không tồn tại trong hệ thống." }), null, null, null);

        var normalizedLines = new List<(int ProductId, string Barcode)>();
        var seenBarcodes = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (var item in request.Details)
        {
            var prod = products[item.ProductId];
            if (prod.Category.RequiresExpiryDate && !item.ExpiryDate.HasValue)
            {
                return (BadRequest(new
                {
                    message = $"Sản phẩm '{prod.Name}' thuộc loại '{prod.Category.Name}' bắt buộc phải nhập hạn sử dụng."
                }), null, null, null);
            }
            if (item.ManufactureDate.HasValue && item.ExpiryDate.HasValue && item.ExpiryDate.Value <= item.ManufactureDate.Value)
            {
                return (BadRequest(new
                {
                    message = $"Hạn sử dụng của sản phẩm '{prod.Name}' phải sau ngày sản xuất."
                }), null, null, null);
            }

            var bc = item.Barcode?.Trim() ?? string.Empty;
            if (string.IsNullOrWhiteSpace(bc))
                return (BadRequest(new { message = $"Vui lòng nhập mã vạch cho sản phẩm '{prod.Name}'." }), null, null, null);

            if (seenBarcodes.TryGetValue(bc, out var prevProductId))
            {
                if (prevProductId != item.ProductId)
                    return (BadRequest(new { message = $"Mã vạch '{bc}' không thể dùng cho nhiều sản phẩm khác nhau trong cùng phiếu nhập." }), null, null, null);
                return (BadRequest(new { message = $"Mã vạch '{bc}' bị trùng trong cùng phiếu nhập." }), null, null, null);
            }
            seenBarcodes[bc] = item.ProductId;
            normalizedLines.Add((item.ProductId, bc));
        }

        if (normalizedLines.Count > 0)
        {
            var lowerBarcodes = normalizedLines.Select(x => x.Barcode.ToLower()).Distinct().ToList();
            var existingBatches = await _db.InventoryBatches
                .Include(b => b.Product)
                .Where(b => lowerBarcodes.Contains(b.Barcode.ToLower()))
                .Select(b => new { b.Barcode, b.ProductId, ProductName = b.Product.Name })
                .ToListAsync();

            foreach (var (productId, bc) in normalizedLines)
            {
                var conflict = existingBatches.FirstOrDefault(b =>
                    string.Equals(b.Barcode, bc, StringComparison.OrdinalIgnoreCase) && b.ProductId != productId);
                if (conflict != null)
                {
                    return (BadRequest(new
                    {
                        message = $"Mã vạch '{bc}' đã được sử dụng cho sản phẩm khác ({conflict.ProductName})."
                    }), null, null, null);
                }
            }

            var pendingDrafts = await _db.VoucherDrafts
                .Where(d => d.Kind == "PN" && d.Status == VoucherDraftStatus.Pending && (!ignoreDraftId.HasValue || d.Id != ignoreDraftId.Value))
                .ToListAsync();
            foreach (var pendingDraft in pendingDrafts)
            {
                var otherReq = VoucherDraftService.Read<CreateStockInRequest>(pendingDraft);
                foreach (var otherDetail in otherReq.Details)
                {
                    var otherBc = otherDetail.Barcode?.Trim();
                    if (string.IsNullOrWhiteSpace(otherBc)) continue;
                    var conflictLine = normalizedLines.FirstOrDefault(l =>
                        string.Equals(l.Barcode, otherBc, StringComparison.OrdinalIgnoreCase) && l.ProductId != otherDetail.ProductId);
                    if (conflictLine != default)
                    {
                        return (BadRequest(new
                        {
                            message = $"Mã vạch '{conflictLine.Barcode}' đang được sử dụng cho sản phẩm khác trong phiếu nhập chờ duyệt '{pendingDraft.Code}'."
                        }), null, null, null);
                    }
                }
            }
        }

        return (null, warehouse, supplier, products);
    }

    [HttpPost("drafts/{id:int}/approve")]
    [Authorize(Roles = UserRoles.Admin)]
    public async Task<IActionResult> Approve(int id)
    {
        var draft = await _db.VoucherDrafts.FirstOrDefaultAsync(d => d.Id == id && d.Kind == "PN");
        if (draft == null) return NotFound();
        if (draft.Status != "Pending") return BadRequest(new { message = "Phiếu không còn chờ duyệt." });
        var request = VoucherDraftService.Read<CreateStockInRequest>(draft);
        return await Confirm(request, draft);
    }

    private async Task<IActionResult> Confirm(CreateStockInRequest request, VoucherDraft draft)
    {
        var userId = int.Parse(User.FindFirstValue(ClaimTypes.NameIdentifier)!);

        await using var tx = await _db.Database.BeginTransactionAsync();
        try
        {
            var (validationError, warehouseRaw, supplierRaw, productsRaw) = await ValidateStockInRequestAsync(request, draft.Id);
            if (validationError != null) return validationError;
            var warehouse = warehouseRaw!;
            var supplier = supplierRaw!;
            var products = productsRaw!;

            var totalAmount = request.Details.Sum(d => d.Quantity * d.ImportPrice);
            if (User.IsInRole(UserRoles.Warehouse) && request.PaidAmount > 0)
                return StatusCode(403, new { message = "Thủ kho không được phép ghi nhận thanh toán khi lập phiếu." });
            if (request.PaidAmount > totalAmount)
                return BadRequest(new { message = "Số tiền thanh toán ngay không được vượt quá tổng tiền phiếu nhập." });

            var code = draft.Code;
            var importDate = request.ImportDate ?? DateTime.UtcNow;

            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, importDate);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            PurchaseOrder? order = null;
            if (request.PurchaseOrderId.HasValue)
            {
                order = await _db.PurchaseOrders.Include(o => o.Lines)
                    .FirstOrDefaultAsync(o => o.Id == request.PurchaseOrderId.Value);
                if (order == null || order.SupplierId != request.SupplierId || order.WarehouseId != request.WarehouseId ||
                    (order.Status != PurchaseOrderStatus.Open && order.Status != PurchaseOrderStatus.Partial))
                    return BadRequest(new { message = "Đơn mua hàng không phù hợp hoặc đã hủy/đóng/nhận đủ." });
                var quantities = request.Details.GroupBy(d => d.ProductId).ToDictionary(g => g.Key, g => g.Sum(d => d.Quantity));
                foreach (var (productId, quantity) in quantities)
                {
                    var line = order.Lines.FirstOrDefault(l => l.ProductId == productId);
                    if (line == null || quantity > line.Quantity * line.Factor - line.ReceivedBaseQuantity)
                        return BadRequest(new { message = "Số lượng nhập vượt số lượng còn lại của đơn mua hàng." });
                    line.ReceivedBaseQuantity += quantity;
                }
                order.Revision++;
                order.Status = order.Lines.All(l => l.ReceivedBaseQuantity >= l.Quantity * l.Factor) ? "Received" : "Partial";
            }

            var stockIn = new StockIn
            {
                Code = code,
                PurchaseOrderId = request.PurchaseOrderId,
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
                    ManufactureDate = item.ManufactureDate,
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
                    ManufactureDate = item.ManufactureDate,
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
                    UserId = userId,
                    Status = PaymentStatus.Approved,
                    ApprovedByUserId = userId,
                    ApprovedAt = importDate
                };
                payment.Allocations.Add(new PaymentAllocation { StockInId = stockIn.Id, Amount = request.PaidAmount });
                _db.Payments.Add(payment);
                await _db.SaveChangesAsync();

                DebtLedgerService.AppendSupplierEntry(
                    _db, supplier, DebtLedgerEntryTypes.PaymentDisbursement, payment.Code,
                    debitAmount: 0, creditAmount: request.PaidAmount, entryDate: importDate, userId: userId,
                    note: $"Thanh toán ngay khi nhập kho {code}", stockInId: stockIn.Id, paymentId: payment.Id);
            }

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CREATE_STOCK_IN",
                EntityType = "StockIn",
                EntityId = stockIn.Id.ToString(),
                Details = $"Lập phiếu nhập {stockIn.Code}, tổng tiền {stockIn.TotalAmount:N0}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            draft.Status = VoucherDraftStatus.Confirmed;
            draft.VoucherId = stockIn.Id;
            draft.ProcessedByUserId = userId;
            draft.ProcessedAt = DateTime.UtcNow;
            await _db.SaveChangesAsync();
            await tx.CommitAsync();

            return Ok(new { stockIn.Id, stockIn.Code, stockIn.TotalAmount, stockIn.PaidAmount });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi tạo phiếu nhập kho (DraftId={DraftId}, WarehouseId={WarehouseId}, SupplierId={SupplierId})",
                draft.Id, request.WarehouseId, request.SupplierId);
            return StatusCode(500, new { message = "Lỗi khi tạo phiếu nhập kho. Vui lòng thử lại sau." });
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
            var stockIn = await _db.StockIns
                .Include(s => s.Supplier)
                .Include(s => s.Details).ThenInclude(d => d.InventoryBatch)
                .FirstOrDefaultAsync(s => s.Id == id);

            if (stockIn == null) return NotFound();
            if (stockIn.Status == VoucherStatus.Cancelled)
                return BadRequest(new { message = "Phiếu nhập này đã bị hủy trước đó." });

            if (stockIn.ReturnedAmount > 0 || stockIn.PaidAmount > 0 || await _db.StockReturns.AnyAsync(r => r.StockInId == id))
                return BadRequest(new { message = "Không thể hủy phiếu nhập đã trả hàng hoặc thanh toán." });
            var periodErr = await DebtLedgerService.CheckPeriodLockedAsync(_db, stockIn.ImportDate);
            if (periodErr != null) return BadRequest(new { message = periodErr });

            foreach (var detail in stockIn.Details)
            {
                if (detail.InventoryBatch.RemainingQuantity != detail.Quantity)
                {
                    return BadRequest(new
                    {
                        message = $"Không thể hủy phiếu vì lô '{detail.InventoryBatch.BatchCode}' đã được xuất/chuyển kho một phần."
                    });
                }
                if (detail.InventoryBatch.ReservedQuantity > 0)
                {
                    return BadRequest(new
                    {
                        message = $"Không thể hủy phiếu vì lô '{detail.InventoryBatch.BatchCode}' đang có hàng giữ chỗ."
                    });
                }
            }

            if (stockIn.PurchaseOrderId.HasValue)
            {
                var order = await _db.PurchaseOrders.Include(o => o.Lines)
                    .FirstAsync(o => o.Id == stockIn.PurchaseOrderId.Value);
                foreach (var group in stockIn.Details.GroupBy(d => d.ProductId))
                    order.Lines.First(l => l.ProductId == group.Key).ReceivedBaseQuantity -= group.Sum(d => d.Quantity);
                order.Revision++;
                if (order.Status != PurchaseOrderStatus.Closed && order.Status != PurchaseOrderStatus.Cancelled)
                {
                    order.Status = order.Lines.All(l => l.ReceivedBaseQuantity == 0)
                        ? PurchaseOrderStatus.Open
                        : PurchaseOrderStatus.Partial;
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

            _db.AuditLogs.Add(new AuditLog
            {
                UserId = userId,
                Action = "CANCEL_STOCK_IN",
                EntityType = "StockIn",
                EntityId = stockIn.Id.ToString(),
                Details = $"Hủy phiếu nhập {stockIn.Code}",
                IpAddress = HttpContext.Connection.RemoteIpAddress?.ToString()
            });

            await _db.SaveChangesAsync();
            await tx.CommitAsync();
            return Ok(new { message = $"Đã hủy phiếu nhập {stockIn.Code}" });
        }
        catch (DbUpdateConcurrencyException)
        {
            await tx.RollbackAsync();
            return Conflict(new { message = "Tồn kho hoặc công nợ đã thay đổi bởi giao dịch khác. Vui lòng tải lại và thử lại." });
        }
        catch (Exception ex)
        {
            await tx.RollbackAsync();
            _logger.LogError(ex, "Lỗi khi hủy phiếu nhập (StockInId={StockInId})", id);
            return StatusCode(500, new { message = "Lỗi khi hủy phiếu nhập. Vui lòng thử lại sau." });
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
                    col.Item().PaddingTop(8).Text($"Ngày nhập: {DebtLedgerService.ToBusinessTime(stockIn.ImportDate):dd/MM/yyyy HH:mm}  |  Kho: {stockIn.Warehouse.Name}");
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
