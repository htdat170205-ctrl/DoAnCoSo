using ClosedXML.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;
using QuestPDF.Fluent;
using QuestPDF.Helpers;
using QuestPDF.Infrastructure;
using WarehouseDebt.Api.Data;

namespace WarehouseDebt.Api.Controllers;

[ApiController]
[Route("api/[controller]")]
[Authorize]
public class ReportsController : ControllerBase
{
    private readonly AppDbContext _db;
    public ReportsController(AppDbContext db) => _db = db;

    [HttpGet("dashboard")]
    public async Task<IActionResult> GetDashboard()
    {
        var now = DateTime.UtcNow;
        var sixMonthsAgo = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc).AddMonths(-5);

        var totalRevenue = await _db.StockOuts.Where(s => s.Status == Models.VoucherStatus.Confirmed).SumAsync(s => (decimal?)s.TotalAmount) ?? 0m;
        var totalImport = await _db.StockIns.Where(s => s.Status == Models.VoucherStatus.Confirmed).SumAsync(s => (decimal?)s.TotalAmount) ?? 0m;
        var salesReturns = await _db.StockReturns.Where(r => r.ReturnType == Models.ReturnTypes.SalesReturn).ToListAsync();
        totalRevenue -= salesReturns.Sum(r => r.TotalAmount);
        var totalReceivable = await _db.Customers.SumAsync(c => (decimal?)c.CurrentDebt) ?? 0m;
        var totalPayable = await _db.Suppliers.SumAsync(s => (decimal?)s.CurrentDebt) ?? 0m;

        var candidateExpiryBatches = await _db.InventoryBatches
            .Include(b => b.Product)
            .Include(b => b.Warehouse)
            .Where(b => b.RemainingQuantity > 0 && b.ExpiryDate.HasValue)
            .OrderBy(b => b.ExpiryDate)
            .Select(b => new
            {
                b.Id,
                b.BatchCode,
                b.Barcode,
                ProductName = b.Product.Name,
                WarehouseName = b.Warehouse.Name,
                b.RemainingQuantity,
                b.ManufactureDate,
                b.ExpiryDate
            })
            .ToListAsync();

        var nearExpiryBatches = candidateExpiryBatches
            .Where(b => Services.ShelfLifeHelper.IsNearExpiry(b.ManufactureDate, b.ExpiryDate, now))
            .Select(b => new
            {
                b.Id,
                b.BatchCode,
                b.Barcode,
                b.ProductName,
                b.WarehouseName,
                b.RemainingQuantity,
                b.ManufactureDate,
                b.ExpiryDate,
                RemainingLifePercent = Services.ShelfLifeHelper.CalculateRemainingLifePercent(b.ManufactureDate, b.ExpiryDate, now),
                IsExpired = Services.ShelfLifeHelper.IsExpired(b.ExpiryDate, now)
            })
            .OrderBy(b => b.RemainingLifePercent ?? 999)
            .ThenBy(b => b.ExpiryDate)
            .ToList();

        var products = await _db.Products.Include(p => p.Batches).ToListAsync();
        var lowStockProducts = products
            .Where(p => p.Batches.Sum(b => b.RemainingQuantity) <= p.MinStockLevel)
            .Select(p => new
            {
                p.Id,
                p.Sku,
                p.Name,
                p.Specification,
                TotalStock = p.Batches.Sum(b => b.RemainingQuantity),
                p.MinStockLevel
            })
            .ToList();

        var overdueReceivableCount = await _db.StockOuts
            .CountAsync(s => s.Status == Models.VoucherStatus.Confirmed && s.DueDate.HasValue && s.DueDate.Value < now && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0);
        var overduePayableCount = await _db.StockIns
            .CountAsync(s => s.Status == Models.VoucherStatus.Confirmed && s.DueDate.HasValue && s.DueDate.Value < now && (s.TotalAmount - s.PaidAmount - s.ReturnedAmount + s.RefundedAmount) > 0);

        var recentOuts = await _db.StockOuts.Where(s => s.Status == Models.VoucherStatus.Confirmed && s.ExportDate >= sixMonthsAgo).ToListAsync();
        var recentIns = await _db.StockIns.Where(s => s.Status == Models.VoucherStatus.Confirmed && s.ImportDate >= sixMonthsAgo).ToListAsync();

        var monthlyChart = Enumerable.Range(0, 6).Select(i =>
        {
            var m = sixMonthsAgo.AddMonths(i);
            var rev = recentOuts.Where(x => x.ExportDate.Year == m.Year && x.ExportDate.Month == m.Month).Sum(x => x.TotalAmount);
            rev -= salesReturns.Where(r => r.ReturnDate.Year == m.Year && r.ReturnDate.Month == m.Month).Sum(r => r.TotalAmount);
            var imp = recentIns.Where(x => x.ImportDate.Year == m.Year && x.ImportDate.Month == m.Month).Sum(x => x.TotalAmount);
            return new
            {
                Month = m.ToString("MM/yyyy"),
                Revenue = rev,
                Import = imp
            };
        });

        var topProducts = await _db.StockOutDetails
            .Include(d => d.Product)
            .Where(d => d.StockOut.Status == Models.VoucherStatus.Confirmed)
            .GroupBy(d => new { d.ProductId, d.Product.Sku, d.Product.Name })
            .Select(g => new
            {
                g.Key.ProductId,
                g.Key.Sku,
                g.Key.Name,
                TotalQuantity = g.Sum(x => x.Quantity),
                TotalRevenue = g.Sum(x => x.TotalPrice)
            })
            .OrderByDescending(x => x.TotalRevenue)
            .Take(5)
            .ToListAsync();

        var isWarehouse = User.IsInRole(Models.UserRoles.Warehouse);
        return Ok(new
        {
            totalRevenue,
            totalImport,
            totalReceivable = isWarehouse ? 0m : totalReceivable,
            totalPayable = isWarehouse ? 0m : totalPayable,
            lowStockCount = lowStockProducts.Count,
            lowStockProducts,
            nearExpiryCount = nearExpiryBatches.Count,
            nearExpiryBatches,
            overdueReceivableCount = isWarehouse ? 0 : overdueReceivableCount,
            overduePayableCount = isWarehouse ? 0 : overduePayableCount,
            monthlyChart,
            topProducts
        });
    }

    [HttpGet("inventory")]
    public async Task<IActionResult> GetInventoryReport([FromQuery] int? warehouseId, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
    {
        var items = await BuildInventoryReportData(warehouseId, fromDate, toDate);
        return Ok(items);
    }

    [HttpGet("inventory/export-excel")]
    public async Task<IActionResult> ExportInventoryExcel([FromQuery] int? warehouseId, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
    {
        var items = await BuildInventoryReportData(warehouseId, fromDate, toDate);

        using var workbook = new XLWorkbook();
        var ws = workbook.Worksheets.Add("NhapXuatTon");
        ws.Cell(1, 1).Value = "BÁO CÁO NHẬP - XUẤT - TỒN KHO THEO LÔ";
        ws.Cell(1, 1).Style.Font.Bold = true;
        ws.Cell(1, 1).Style.Font.FontSize = 14;

        var headers = new[] { "Mã SKU", "Tên sản phẩm", "Quy cách", "Loại", "ĐVT", "Tồn đầu kỳ", "Nhập trong kỳ", "Xuất trong kỳ", "Điều chỉnh", "Tồn cuối kỳ", "Đang chuyển", "Giá trị tồn (theo giá nhập từng lô)", "Giá trị đang chuyển" };
        for (int i = 0; i < headers.Length; i++)
        {
            ws.Cell(3, i + 1).Value = headers[i];
            ws.Cell(3, i + 1).Style.Font.Bold = true;
            ws.Cell(3, i + 1).Style.Fill.BackgroundColor = XLColor.LightGray;
        }

        int row = 4;
        foreach (var item in items)
        {
            ws.Cell(row, 1).Value = item.Sku;
            ws.Cell(row, 2).Value = item.Name;
            ws.Cell(row, 3).Value = item.Specification;
            ws.Cell(row, 4).Value = item.CategoryName;
            ws.Cell(row, 5).Value = item.UnitName;
            ws.Cell(row, 6).Value = item.OpeningStock;
            ws.Cell(row, 7).Value = item.TotalIn;
            ws.Cell(row, 8).Value = item.TotalOut;
            ws.Cell(row, 9).Value = item.TotalAdjust;
            ws.Cell(row, 10).Value = item.ClosingStock;
            ws.Cell(row, 11).Value = item.InTransitStock;
            ws.Cell(row, 12).Value = item.StockValue;
            ws.Cell(row, 13).Value = item.InTransitValue;
            row++;
        }

        ws.Columns().AdjustToContents();
        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BaoCaoTonKho_{Services.DebtLedgerService.ToBusinessTime(DateTime.UtcNow):yyyyMMdd}.xlsx");
    }

    [HttpGet("inventory/export-pdf")]
    public async Task<IActionResult> ExportInventoryPdf([FromQuery] int? warehouseId, [FromQuery] DateTime? fromDate, [FromQuery] DateTime? toDate)
    {
        var items = await BuildInventoryReportData(warehouseId, fromDate, toDate);

        var pdfBytes = Document.Create(container =>
        {
            container.Page(page =>
            {
                page.Size(PageSizes.A4.Landscape());
                page.Margin(20);
                page.DefaultTextStyle(x => x.FontSize(10));

                page.Header().Text("BÁO CÁO NHẬP - XUẤT - TỒN KHO").Bold().FontSize(16).AlignCenter();

                page.Content().PaddingTop(10).Table(table =>
                {
                    table.ColumnsDefinition(cols =>
                    {
                        cols.RelativeColumn(1f);
                        cols.RelativeColumn(2.2f);
                        cols.RelativeColumn(1.4f);
                        cols.RelativeColumn(0.7f);
                        cols.RelativeColumn(0.9f);
                        cols.RelativeColumn(0.9f);
                        cols.RelativeColumn(0.9f);
                        cols.RelativeColumn(0.9f);
                        cols.RelativeColumn(0.9f);
                        cols.RelativeColumn(1.4f);
                    });

                    table.Header(h =>
                    {
                        foreach (var title in new[] { "SKU", "Tên sản phẩm", "Quy cách", "ĐVT", "Đầu kỳ", "Nhập", "Xuất", "Cuối kỳ", "Đang chuyển", "Giá trị tồn" })
                        {
                            h.Cell().Background(Colors.Grey.Lighten3).Padding(4).Text(title).Bold();
                        }
                    });

                    foreach (var item in items)
                    {
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(item.Sku);
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(item.Name);
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(item.Specification);
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).Text(item.UnitName);
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(item.OpeningStock.ToString("N0"));
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(item.TotalIn.ToString("N0"));
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(item.TotalOut.ToString("N0"));
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(item.ClosingStock.ToString("N0"));
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(item.InTransitStock.ToString("N0"));
                        table.Cell().BorderBottom(1).BorderColor(Colors.Grey.Lighten2).Padding(4).AlignRight().Text(item.StockValue.ToString("N0"));
                    }
                });

                var printedAt = Services.DebtLedgerService.ToBusinessTime(DateTime.UtcNow);
                page.Footer().AlignRight().Text(x =>
                {
                    x.Span("Ngày xuất: " + printedAt.ToString("dd/MM/yyyy HH:mm"));
                });
            });
        }).GeneratePdf();

        return File(pdfBytes, "application/pdf", $"BaoCaoTonKho_{Services.DebtLedgerService.ToBusinessTime(DateTime.UtcNow):yyyyMMdd}.pdf");
    }

    [HttpGet("debts/export-excel")]
    [Authorize(Roles = $"{Models.UserRoles.Admin},{Models.UserRoles.Accountant}")]
    public async Task<IActionResult> ExportDebtsExcel()
    {
        var customers = await _db.Customers.OrderByDescending(c => c.CurrentDebt).ToListAsync();
        var suppliers = await _db.Suppliers.OrderByDescending(s => s.CurrentDebt).ToListAsync();

        using var workbook = new XLWorkbook();

        var wsCust = workbook.Worksheets.Add("CongNoPhaiThu");
        wsCust.Cell(1, 1).Value = "CÔNG NỢ PHẢI THU KHÁCH HÀNG";
        wsCust.Cell(1, 1).Style.Font.Bold = true;
        var custHeaders = new[] { "Mã KH", "Tên khách hàng", "SĐT", "Hạn mức nợ", "Nợ hiện tại" };
        for (int i = 0; i < custHeaders.Length; i++)
        {
            wsCust.Cell(3, i + 1).Value = custHeaders[i];
            wsCust.Cell(3, i + 1).Style.Font.Bold = true;
        }
        int r = 4;
        foreach (var c in customers)
        {
            wsCust.Cell(r, 1).Value = c.Code;
            wsCust.Cell(r, 2).Value = c.Name;
            wsCust.Cell(r, 3).Value = c.Phone ?? "";
            wsCust.Cell(r, 4).Value = c.DebtLimit;
            wsCust.Cell(r, 5).Value = c.CurrentDebt;
            r++;
        }
        wsCust.Columns().AdjustToContents();

        var wsSup = workbook.Worksheets.Add("CongNoPhaiTra");
        wsSup.Cell(1, 1).Value = "CÔNG NỢ PHẢI TRẢ NHÀ CUNG CẤP";
        wsSup.Cell(1, 1).Style.Font.Bold = true;
        var supHeaders = new[] { "Mã NCC", "Tên nhà cung cấp", "SĐT", "Hạn mức nợ", "Nợ hiện tại" };
        for (int i = 0; i < supHeaders.Length; i++)
        {
            wsSup.Cell(3, i + 1).Value = supHeaders[i];
            wsSup.Cell(3, i + 1).Style.Font.Bold = true;
        }
        r = 4;
        foreach (var s in suppliers)
        {
            wsSup.Cell(r, 1).Value = s.Code;
            wsSup.Cell(r, 2).Value = s.Name;
            wsSup.Cell(r, 3).Value = s.Phone ?? "";
            wsSup.Cell(r, 4).Value = s.DebtLimit;
            wsSup.Cell(r, 5).Value = s.CurrentDebt;
            r++;
        }
        wsSup.Columns().AdjustToContents();

        using var stream = new MemoryStream();
        workbook.SaveAs(stream);
        return File(stream.ToArray(), "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet", $"BaoCaoCongNo_{Services.DebtLedgerService.ToBusinessTime(DateTime.UtcNow):yyyyMMdd}.xlsx");
    }

    private async Task<List<InventoryReportRow>> BuildInventoryReportData(int? warehouseId, DateTime? fromDate, DateTime? toDate)
    {
        var products = await _db.Products
            .Include(p => p.Category)
            .Include(p => p.Unit)
            .Include(p => p.Batches)
            .OrderBy(p => p.Id)
            .ToListAsync();

        var entriesQuery = _db.StockCardEntries.AsQueryable();
        if (warehouseId.HasValue) entriesQuery = entriesQuery.Where(e => e.WarehouseId == warehouseId.Value);

        var allEntries = await entriesQuery.Include(e => e.InventoryBatch).ToListAsync();

        var from = fromDate ?? DateTime.MinValue;
        var to = toDate?.Date.AddDays(1).AddTicks(-1) ?? DateTime.MaxValue;

        var transfersQuery = _db.StockTransfers
            .Include(t => t.Details).ThenInclude(d => d.SourceBatch)
            .Where(t => t.TransferDate <= to)
            .AsQueryable();
        if (warehouseId.HasValue)
            transfersQuery = transfersQuery.Where(t => t.SourceWarehouseId == warehouseId.Value || t.DestinationWarehouseId == warehouseId.Value);

        var candidateTransfers = await transfersQuery.ToListAsync();
        var inTransitDetails = candidateTransfers
            .Where(t =>
                t.Status == Models.StockTransferStatus.InTransit ||
                (t.Status == Models.StockTransferStatus.Received && t.ReceivedAt.HasValue && t.ReceivedAt.Value > to) ||
                (t.Status == Models.StockTransferStatus.Cancelled && t.CancelledAt.HasValue && t.CancelledAt.Value > to))
            .SelectMany(t => t.Details)
            .ToList();

        return products.Select(p =>
        {
            var prodEntries = allEntries.Where(e => e.ProductId == p.Id).ToList();
            var opening = prodEntries.Where(e => e.CreatedAt < from).Sum(e => e.QuantityChange);
            var inPeriod = prodEntries.Where(e => e.CreatedAt >= from && e.CreatedAt <= to).ToList();

            var totalIn = inPeriod.Where(e => e.TransactionType != Models.StockCardTransactionTypes.Adjust && e.QuantityChange > 0).Sum(e => e.QuantityChange);
            var totalOut = -inPeriod.Where(e => e.TransactionType != Models.StockCardTransactionTypes.Adjust && e.QuantityChange < 0).Sum(e => e.QuantityChange);
            var totalAdjust = inPeriod.Where(e => e.TransactionType == Models.StockCardTransactionTypes.Adjust).Sum(e => e.QuantityChange);
            var closing = opening + totalIn - totalOut + totalAdjust;

            var currentStockValue = prodEntries.Where(e => e.CreatedAt <= to)
                .Sum(e => e.QuantityChange * e.InventoryBatch.ImportPrice);

            var prodInTransit = inTransitDetails.Where(d => d.ProductId == p.Id).ToList();
            var inTransitStock = prodInTransit.Sum(d => d.Quantity);
            var inTransitValue = prodInTransit.Sum(d => d.Quantity * d.SourceBatch.ImportPrice);

            return new InventoryReportRow(
                p.Id,
                p.Sku,
                p.Name,
                p.Specification,
                p.Category.Name,
                p.Unit.Name,
                opening,
                totalIn,
                totalOut,
                totalAdjust,
                closing,
                inTransitStock,
                currentStockValue,
                inTransitValue
            );
        }).ToList();
    }

    private record InventoryReportRow(
        int ProductId,
        string Sku,
        string Name,
        string Specification,
        string CategoryName,
        string UnitName,
        decimal OpeningStock,
        decimal TotalIn,
        decimal TotalOut,
        decimal TotalAdjust,
        decimal ClosingStock,
        decimal InTransitStock,
        decimal StockValue,
        decimal InTransitValue
    );
}
