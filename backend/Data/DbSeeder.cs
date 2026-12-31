using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.Models;
using WarehouseDebt.Api.Services;

namespace WarehouseDebt.Api.Data;

public static class DbSeeder
{
    public static async Task SeedAsync(AppDbContext db)
    {
        if (!await db.Users.AnyAsync())
        {
            db.Users.AddRange(
                new User
                {
                    Username = "admin",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),
                    FullName = "Quản trị viên hệ thống",
                    Email = "admin@warehouse.local",
                    Role = UserRoles.Admin,
                    IsActive = true
                },
                new User
                {
                    Username = "thukho",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("User@123"),
                    FullName = "Nguyễn Văn Thủ Kho",
                    Email = "thukho@warehouse.local",
                    Role = UserRoles.Warehouse,
                    IsActive = true
                },
                new User
                {
                    Username = "ketoan",
                    PasswordHash = BCrypt.Net.BCrypt.HashPassword("User@123"),
                    FullName = "Trần Thị Kế Toán",
                    Email = "ketoan@warehouse.local",
                    Role = UserRoles.Accountant,
                    IsActive = true
                }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Users.AnyAsync(u => u.Username == "admin2"))
        {
            db.Users.Add(new User
            {
                Username = "admin2",
                PasswordHash = BCrypt.Net.BCrypt.HashPassword("Admin@123"),
                FullName = "Quản trị viên duyệt 4 mắt",
                Email = "admin2@warehouse.local",
                Role = UserRoles.Admin,
                IsActive = true
            });
            await db.SaveChangesAsync();
        }

        if (!await db.Warehouses.AnyAsync())
        {
            db.Warehouses.AddRange(
                new Warehouse { Code = "KHO-HN", Name = "Kho Tổng Hà Nội", Address = "KCN Bắc Thăng Long, Đông Anh, Hà Nội" },
                new Warehouse { Code = "KHO-HCM", Name = "Kho Chi Nhánh TP.HCM", Address = "KCN Tân Bình, Q. Tân Phú, TP.HCM" },
                new Warehouse { Code = "KHO-DN", Name = "Kho Miền Trung (Đà Nẵng)", Address = "KCN Hòa Khánh, Liên Chiểu, Đà Nẵng" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Categories.AnyAsync())
        {
            db.Categories.AddRange(
                new Category { Name = "Thực phẩm đóng gói", Description = "Mì ăn liền, thực phẩm khô, sữa", RequiresExpiryDate = true },
                new Category { Name = "Đồ uống giải khát", Description = "Nước tinh khiết, nước ngọt, trà đóng chai", RequiresExpiryDate = true },
                new Category { Name = "Gia vị & Dầu ăn", Description = "Dầu ăn, nước mắm, hạt nêm", RequiresExpiryDate = true },
                new Category { Name = "Hóa mỹ phẩm", Description = "Nước giặt, nước rửa chén", RequiresExpiryDate = false },
                new Category { Name = "Văn phòng phẩm", Description = "Giấy in, bút viết, sổ sách", RequiresExpiryDate = false }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Units.AnyAsync())
        {
            db.Units.AddRange(
                new Unit { Name = "Thùng", Symbol = "thùng" },
                new Unit { Name = "Lốc", Symbol = "lốc" },
                new Unit { Name = "Chai", Symbol = "chai" },
                new Unit { Name = "Hộp", Symbol = "hộp" },
                new Unit { Name = "Ram", Symbol = "ram" }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Suppliers.AnyAsync())
        {
            db.Suppliers.AddRange(
                new Supplier { Code = "NCC01", Name = "Công ty CP Acecook Việt Nam", Phone = "02838154064", Email = "sales@acecook.vn", Address = "Lô II-3, KCN Tân Bình, TP.HCM", DebtLimit = 300000000, CurrentDebt = 0 },
                new Supplier { Code = "NCC02", Name = "Công ty TNHH Suntory PepsiCo VN", Phone = "02838219437", Email = "contact@pepsico.vn", Address = "88 Đồng Khởi, Q.1, TP.HCM", DebtLimit = 250000000, CurrentDebt = 0 },
                new Supplier { Code = "NCC03", Name = "Công ty CP Hàng Tiêu Dùng Masan", Phone = "02862555660", Email = "b2b@masan.vn", Address = "Tòa nhà MPlaza, Q.1, TP.HCM", DebtLimit = 200000000, CurrentDebt = 0 },
                new Supplier { Code = "NCC04", Name = "Công ty TNHH Văn Phòng Phẩm Hồng Hà", Phone = "02436524250", Email = "kinhdoanh@hongha.vn", Address = "25 Lý Thường Kiệt, Hà Nội", DebtLimit = 100000000, CurrentDebt = 0 }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Customers.AnyAsync())
        {
            db.Customers.AddRange(
                new Customer { Code = "KH01", Name = "Siêu thị Mini Mart Hòa Bình", Phone = "0901234567", Email = "hoabinhmart@gmail.com", Address = "120 Cầu Giấy, Hà Nội", DebtLimit = 150000000, CurrentDebt = 0 },
                new Customer { Code = "KH02", Name = "Cửa hàng Tạp hóa Minh Anh", Phone = "0912345678", Email = "minhanh@gmail.com", Address = "45 Thành Thái, Q.10, TP.HCM", DebtLimit = 80000000, CurrentDebt = 0 },
                new Customer { Code = "KH03", Name = "Chuỗi Cửa hàng Tiện lợi WinPlus", Phone = "0988776655", Email = "muahang@winplus.vn", Address = "18 Nguyễn Văn Linh, Đà Nẵng", DebtLimit = 200000000, CurrentDebt = 0 },
                new Customer { Code = "KH04", Name = "Đại lý Phân phối Thành Đạt", Phone = "0933445566", Email = "thanhdat.dl@gmail.com", Address = "205 Giải Phóng, Hà Nội", DebtLimit = 120000000, CurrentDebt = 0 },
                new Customer { Code = "KH05", Name = "Công ty TNHH Dịch vụ Văn phòng Sao Mai", Phone = "0977889900", Email = "admin@saomai.vn", Address = "60 Lê Lợi, Q.1, TP.HCM", DebtLimit = 50000000, CurrentDebt = 0 }
            );
            await db.SaveChangesAsync();
        }

        if (!await db.Products.AnyAsync())
        {
            var catFood = await db.Categories.FirstAsync(c => c.Name == "Thực phẩm đóng gói");
            var catDrink = await db.Categories.FirstAsync(c => c.Name == "Đồ uống giải khát");
            var catSpice = await db.Categories.FirstAsync(c => c.Name == "Gia vị & Dầu ăn");
            var catChem = await db.Categories.FirstAsync(c => c.Name == "Hóa mỹ phẩm");
            var catOffice = await db.Categories.FirstAsync(c => c.Name == "Văn phòng phẩm");
            var unitThung = await db.Units.FirstAsync(u => u.Name == "Thùng");

            var p1 = new Product { Sku = "SP001", Name = "Mì Hảo Hảo tôm chua cay", CategoryId = catFood.Id, UnitId = unitThung.Id, Specification = "Thùng 30 gói x 75g", MinStockLevel = 25 };
            var p2 = new Product { Sku = "SP002", Name = "Mì Omachi xốt bò hầm", CategoryId = catFood.Id, UnitId = unitThung.Id, Specification = "Thùng 30 gói x 80g", MinStockLevel = 20 };
            var p3 = new Product { Sku = "SP003", Name = "Nước tinh khiết Aquafina 500ml", CategoryId = catDrink.Id, UnitId = unitThung.Id, Specification = "Thùng 24 chai x 500ml", MinStockLevel = 30 };
            var p4 = new Product { Sku = "SP004", Name = "Nước ngọt Coca-Cola 320ml", CategoryId = catDrink.Id, UnitId = unitThung.Id, Specification = "Thùng 24 lon x 320ml", MinStockLevel = 20 };
            var p5 = new Product { Sku = "SP005", Name = "Trà xanh Không Độ 455ml", CategoryId = catDrink.Id, UnitId = unitThung.Id, Specification = "Thùng 24 chai x 455ml", MinStockLevel = 15 };
            var p6 = new Product { Sku = "SP006", Name = "Dầu ăn Neptune Light 1L", CategoryId = catSpice.Id, UnitId = unitThung.Id, Specification = "Thùng 12 chai x 1L", MinStockLevel = 10 };
            var p7 = new Product { Sku = "SP007", Name = "Nước mắm Nam Ngư Đệ Nhị 900ml", CategoryId = catSpice.Id, UnitId = unitThung.Id, Specification = "Thùng 15 chai x 900ml", MinStockLevel = 15 };
            var p8 = new Product { Sku = "SP008", Name = "Nước giặt OMO Matic 3.6kg", CategoryId = catChem.Id, UnitId = unitThung.Id, Specification = "Thùng 4 túi x 3.6kg", MinStockLevel = 12 };
            var p9 = new Product { Sku = "SP009", Name = "Sữa tươi Vinamilk 100% ít đường 180ml", CategoryId = catFood.Id, UnitId = unitThung.Id, Specification = "Thùng 48 hộp x 180ml", MinStockLevel = 20 };
            var p10 = new Product { Sku = "SP010", Name = "Giấy in A4 Double A 80gsm", CategoryId = catOffice.Id, UnitId = unitThung.Id, Specification = "Thùng 5 ram x 500 tờ", MinStockLevel = 15 };

            db.Products.AddRange(p1, p2, p3, p4, p5, p6, p7, p8, p9, p10);
            await db.SaveChangesAsync();

            var khoHn = await db.Warehouses.FirstAsync(w => w.Code == "KHO-HN");
            var khoHcm = await db.Warehouses.FirstAsync(w => w.Code == "KHO-HCM");
            var khoDn = await db.Warehouses.FirstAsync(w => w.Code == "KHO-DN");

            var ncc1 = await db.Suppliers.FirstAsync(s => s.Code == "NCC01");
            var ncc2 = await db.Suppliers.FirstAsync(s => s.Code == "NCC02");
            var ncc3 = await db.Suppliers.FirstAsync(s => s.Code == "NCC03");
            var ncc4 = await db.Suppliers.FirstAsync(s => s.Code == "NCC04");

            var kh1 = await db.Customers.FirstAsync(c => c.Code == "KH01");
            var kh2 = await db.Customers.FirstAsync(c => c.Code == "KH02");
            var kh3 = await db.Customers.FirstAsync(c => c.Code == "KH03");
            var kh4 = await db.Customers.FirstAsync(c => c.Code == "KH04");
            var kh5 = await db.Customers.FirstAsync(c => c.Code == "KH05");

            var thukho = await db.Users.FirstAsync(u => u.Username == "thukho");
            var ketoan = await db.Users.FirstAsync(u => u.Username == "ketoan");

            var now = DateTime.UtcNow;

            async Task<InventoryBatch> AddStockInAsync(
                string pnCode, Warehouse wh, Supplier sup, DateTime date, decimal paid, DateTime? dueDate, string note,
                List<(Product prod, string batchCode, string barcode, decimal qty, decimal impPrice, decimal salePrice, DateTime? exp)> items)
            {
                var total = items.Sum(x => x.qty * x.impPrice);
                var si = new StockIn
                {
                    Code = pnCode,
                    WarehouseId = wh.Id,
                    SupplierId = sup.Id,
                    UserId = thukho.Id,
                    ImportDate = date,
                    TotalAmount = total,
                    PaidAmount = paid,
                    DueDate = dueDate,
                    Note = note,
                    CreatedAt = date
                };
                db.StockIns.Add(si);
                await db.SaveChangesAsync();

                InventoryBatch? lastBatch = null;
                foreach (var it in items)
                {
                    DateTime? mfgDate = it.exp.HasValue
                        ? (date.AddDays(-15) < it.exp.Value ? date.AddDays(-15) : it.exp.Value.AddDays(-90))
                        : null;
                    var batch = new InventoryBatch
                    {
                        BatchCode = it.batchCode,
                        Barcode = it.barcode,
                        WarehouseId = wh.Id,
                        ProductId = it.prod.Id,
                        ImportPrice = it.impPrice,
                        SalePrice = it.salePrice,
                        InitialQuantity = it.qty,
                        RemainingQuantity = it.qty,
                        ImportDate = date,
                        ManufactureDate = mfgDate,
                        ExpiryDate = it.exp
                    };
                    db.InventoryBatches.Add(batch);
                    await db.SaveChangesAsync();
                    lastBatch = batch;

                    db.StockInDetails.Add(new StockInDetail
                    {
                        StockInId = si.Id,
                        ProductId = it.prod.Id,
                        InventoryBatchId = batch.Id,
                        Barcode = it.barcode,
                        Quantity = it.qty,
                        ImportPrice = it.impPrice,
                        SalePrice = it.salePrice,
                        TotalPrice = it.qty * it.impPrice,
                        ManufactureDate = mfgDate,
                        ExpiryDate = it.exp
                    });

                    db.StockCardEntries.Add(new StockCardEntry
                    {
                        WarehouseId = wh.Id,
                        ProductId = it.prod.Id,
                        InventoryBatchId = batch.Id,
                        BatchCode = batch.BatchCode,
                        TransactionType = StockCardTransactionTypes.In,
                        ReferenceCode = pnCode,
                        QuantityChange = it.qty,
                        BalanceAfter = it.qty,
                        Note = $"Nhập kho từ {sup.Name} ({batch.BatchCode})",
                        CreatedByUserId = thukho.Id,
                        CreatedAt = date
                    });
                }

                DebtLedgerService.AppendSupplierEntry(
                    db, sup, DebtLedgerEntryTypes.InvoiceIn, pnCode,
                    debitAmount: total, creditAmount: 0, entryDate: date, userId: thukho.Id,
                    note: $"Phát sinh công nợ {pnCode}", stockInId: si.Id);

                if (paid > 0)
                {
                    var pay = new Payment
                    {
                        Code = $"PC-{pnCode}",
                        TargetType = PaymentTargetTypes.Supplier,
                        SupplierId = sup.Id,
                        StockInId = si.Id,
                        Amount = paid,
                        PaymentDate = date,
                        PaymentMethod = "BankTransfer",
                        Note = $"Thanh toán khi nhập {pnCode}",
                        UserId = ketoan.Id,
                        CreatedAt = date
                    };
                    pay.Allocations.Add(new PaymentAllocation { StockInId = si.Id, Amount = paid });
                    db.Payments.Add(pay);
                    await db.SaveChangesAsync();

                    DebtLedgerService.AppendSupplierEntry(
                        db, sup, DebtLedgerEntryTypes.PaymentDisbursement, pay.Code,
                        debitAmount: 0, creditAmount: paid, entryDate: date, userId: ketoan.Id,
                        note: $"Thanh toán khi nhập {pnCode}", stockInId: si.Id, paymentId: pay.Id);
                }
                await db.SaveChangesAsync();
                return lastBatch!;
            }

            async Task AddStockOutAsync(
                string pxCode, Warehouse wh, Customer cust, DateTime date, decimal paid, DateTime? dueDate, string note,
                List<(InventoryBatch batch, decimal qty, decimal unitPrice)> items)
            {
                var total = items.Sum(x => x.qty * x.unitPrice);
                var so = new StockOut
                {
                    Code = pxCode,
                    WarehouseId = wh.Id,
                    CustomerId = cust.Id,
                    UserId = thukho.Id,
                    ExportDate = date,
                    TotalAmount = total,
                    PaidAmount = paid,
                    DueDate = dueDate,
                    Note = note,
                    CreatedAt = date
                };
                db.StockOuts.Add(so);
                await db.SaveChangesAsync();

                foreach (var it in items)
                {
                    it.batch.RemainingQuantity -= it.qty;
                    db.StockOutDetails.Add(new StockOutDetail
                    {
                        StockOutId = so.Id,
                        ProductId = it.batch.ProductId,
                        InventoryBatchId = it.batch.Id,
                        Quantity = it.qty,
                        UnitPrice = it.unitPrice,
                        TotalPrice = it.qty * it.unitPrice
                    });

                    db.StockCardEntries.Add(new StockCardEntry
                    {
                        WarehouseId = wh.Id,
                        ProductId = it.batch.ProductId,
                        InventoryBatchId = it.batch.Id,
                        BatchCode = it.batch.BatchCode,
                        TransactionType = StockCardTransactionTypes.Out,
                        ReferenceCode = pxCode,
                        QuantityChange = -it.qty,
                        BalanceAfter = it.batch.RemainingQuantity,
                        Note = $"Xuất bán cho {cust.Name} ({it.batch.BatchCode})",
                        CreatedByUserId = thukho.Id,
                        CreatedAt = date
                    });
                }

                DebtLedgerService.AppendCustomerEntry(
                    db, cust, DebtLedgerEntryTypes.InvoiceOut, pxCode,
                    debitAmount: total, creditAmount: 0, entryDate: date, userId: thukho.Id,
                    note: $"Phát sinh công nợ {pxCode}", stockOutId: so.Id);

                if (paid > 0)
                {
                    var pay = new Payment
                    {
                        Code = $"PT-{pxCode}",
                        TargetType = PaymentTargetTypes.Customer,
                        CustomerId = cust.Id,
                        StockOutId = so.Id,
                        Amount = paid,
                        PaymentDate = date,
                        PaymentMethod = "Cash",
                        Note = $"Thu tiền khi xuất {pxCode}",
                        UserId = ketoan.Id,
                        CreatedAt = date
                    };
                    pay.Allocations.Add(new PaymentAllocation { StockOutId = so.Id, Amount = paid });
                    db.Payments.Add(pay);
                    await db.SaveChangesAsync();

                    DebtLedgerService.AppendCustomerEntry(
                        db, cust, DebtLedgerEntryTypes.PaymentReceipt, pay.Code,
                        debitAmount: 0, creditAmount: paid, entryDate: date, userId: ketoan.Id,
                        note: $"Thu tiền khi xuất {pxCode}", stockOutId: so.Id, paymentId: pay.Id);
                }
                await db.SaveChangesAsync();
            }

            // 1. Nhập kho tháng -3 (Hà Nội) - Mì Hảo Hảo lô 1 giá 100.000đ + Nước Aquafina
            await AddStockInAsync("PN-202609-001", khoHn, ncc1, now.AddMonths(-3), 12000000, now.AddMonths(-2), "Nhập hàng đợt 1 tháng 9", new()
            {
                (p1, "LO-HH-001", "8934563138165-L1", 80, 100000, 118000, now.AddMonths(5)),
                (p2, "LO-OM-001", "8934563199012-L1", 40, 165000, 195000, now.AddMonths(6))
            });

            // 2. Nhập kho tháng -2 (Hà Nội) - Mì Hảo Hảo lô 2 giá 105.000đ (giá tăng + mã vạch riêng) + Đồ uống
            await AddStockInAsync("PN-202610-001", khoHn, ncc2, now.AddMonths(-2), 8000000, now.AddDays(-10), "Nhập nước giải khát (nợ quá hạn mẫu)", new()
            {
                (p3, "LO-AQ-001", "8934588012228-L1", 50, 92000, 110000, now.AddMonths(10)),
                (p4, "LO-CC-001", "8935049500124-L1", 40, 168000, 198000, now.AddMonths(9)),
                (p5, "LO-KD-001", "8934717260120-L1", 30, 155000, 185000, now.AddMonths(8))
            });

            await AddStockInAsync("PN-202611-001", khoHn, ncc1, now.AddMonths(-1), 6300000, now.AddDays(20), "Nhập bổ sung Mì Hảo Hảo lô 2 giá mới", new()
            {
                (p1, "LO-HH-002", "8934563138165-L2", 60, 105000, 122000, now.AddMonths(7))
            });

            // 3. Nhập kho TP.HCM
            await AddStockInAsync("PN-202611-002", khoHcm, ncc3, now.AddDays(-25), 15000000, now.AddDays(15), "Nhập gia vị & hóa mỹ phẩm Kho HCM", new()
            {
                (p6, "LO-NP-001", "8934988010012-L1", 25, 540000, 610000, now.AddMonths(11)),
                (p7, "LO-NN-001", "8936017360015-L1", 35, 380000, 435000, now.AddMonths(10)),
                (p8, "LO-OM-002", "8934868112233-L1", 20, 490000, 560000, now.AddMonths(14))
            });

            // 4. Nhập kho Đà Nẵng & Văn phòng phẩm (có 1 lô Sữa tươi cận date 12 ngày để demo cảnh báo HSD)
            await AddStockInAsync("PN-202612-001", khoDn, ncc4, now.AddDays(-12), 10000000, now.AddDays(25), "Nhập Sữa & Giấy in A4 Kho Đà Nẵng", new()
            {
                (p9, "LO-VM-001", "8934673100123-L1", 40, 310000, 360000, now.AddDays(12)),
                (p10, "LO-DA-001", "8852002010018-L1", 30, 375000, 440000, null)
            });

            // Lấy các lô vừa tạo để xuất kho
            var bHH1 = await db.InventoryBatches.FirstAsync(b => b.BatchCode == "LO-HH-001");
            var bHH2 = await db.InventoryBatches.FirstAsync(b => b.BatchCode == "LO-HH-002");
            var bOM1 = await db.InventoryBatches.FirstAsync(b => b.BatchCode == "LO-OM-001");
            var bAQ1 = await db.InventoryBatches.FirstAsync(b => b.BatchCode == "LO-AQ-001");
            var bCC1 = await db.InventoryBatches.FirstAsync(b => b.BatchCode == "LO-CC-001");
            var bNP1 = await db.InventoryBatches.FirstAsync(b => b.BatchCode == "LO-NP-001");
            var bNN1 = await db.InventoryBatches.FirstAsync(b => b.BatchCode == "LO-NN-001");
            var bVM1 = await db.InventoryBatches.FirstAsync(b => b.BatchCode == "LO-VM-001");
            var bDA1 = await db.InventoryBatches.FirstAsync(b => b.BatchCode == "LO-DA-001");

            // Xuất kho trải đều các tháng
            await AddStockOutAsync("PX-202609-001", khoHn, kh1, now.AddMonths(-3).AddDays(5), 4000000, now.AddMonths(-2), "Giao Siêu thị Hòa Bình", new()
            {
                (bHH1, 30, 118000),
                (bOM1, 15, 195000)
            });

            await AddStockOutAsync("PX-202610-001", khoHn, kh4, now.AddMonths(-2).AddDays(6), 3000000, now.AddDays(-7), "Giao Đại lý Thành Đạt (quá hạn thu)", new()
            {
                (bAQ1, 40, 110000), // Để Aquafina còn 10 thùng (< MinStockLevel 30) -> hiện cảnh báo tồn thấp!
                (bCC1, 20, 198000)
            });

            await AddStockOutAsync("PX-202611-001", khoHn, kh1, now.AddMonths(-1).AddDays(8), 5000000, now.AddDays(10), "Bổ sung hàng tháng 11", new()
            {
                (bHH1, 20, 118000),
                (bHH2, 20, 122000)
            });

            await AddStockOutAsync("PX-202611-002", khoHcm, kh2, now.AddDays(-18), 7000000, now.AddDays(12), "Giao Tạp hóa Minh Anh", new()
            {
                (bNP1, 10, 610000),
                (bNN1, 15, 435000)
            });

            await AddStockOutAsync("PX-202612-001", khoDn, kh3, now.AddDays(-5), 6000000, now.AddDays(20), "Giao chuỗi WinPlus Đà Nẵng", new()
            {
                (bVM1, 20, 360000),
                (bDA1, 12, 440000)
            });

            await AddStockOutAsync("PX-202612-002", khoDn, kh5, now.AddDays(-2), 4400000, now.AddDays(15), "Giao văn phòng Sao Mai", new()
            {
                (bDA1, 10, 440000)
            });

            // Kiểm kê điều chỉnh mẫu (Lô LO-HH-001 hệ thống còn 30, thực tế còn 28 -> hao hụt 2 thùng)
            var adjDate = now.AddDays(-3);
            var adj = new StockAdjustment
            {
                Code = "KK-202612-001",
                WarehouseId = khoHn.Id,
                UserId = thukho.Id,
                AdjustmentDate = adjDate,
                Reason = "Kiểm kê định kỳ tháng 12 - phát hiện 2 thùng rách bao bì"
            };
            db.StockAdjustments.Add(adj);
            await db.SaveChangesAsync();

            var sysQty = bHH1.RemainingQuantity;
            var actQty = sysQty - 2;
            bHH1.RemainingQuantity = actQty;
            db.StockAdjustmentDetails.Add(new StockAdjustmentDetail
            {
                StockAdjustmentId = adj.Id,
                InventoryBatchId = bHH1.Id,
                SystemQuantity = sysQty,
                ActualQuantity = actQty,
                Difference = -2
            });
            db.StockCardEntries.Add(new StockCardEntry
            {
                WarehouseId = khoHn.Id,
                ProductId = bHH1.ProductId,
                InventoryBatchId = bHH1.Id,
                BatchCode = bHH1.BatchCode,
                TransactionType = StockCardTransactionTypes.Adjust,
                ReferenceCode = adj.Code,
                QuantityChange = -2,
                BalanceAfter = actQty,
                Note = adj.Reason,
                CreatedByUserId = thukho.Id,
                CreatedAt = adjDate
            });

            // Ghi nhận 1 phiếu thu trả nợ từng đợt của KH01
            var payAmount = 1500000m;
            var pmt = new Payment
            {
                Code = "PT-202612-901",
                TargetType = PaymentTargetTypes.Customer,
                CustomerId = kh1.Id,
                Amount = payAmount,
                PaymentDate = now.AddDays(-1),
                PaymentMethod = "BankTransfer",
                Note = "KH Hòa Bình thanh toán công nợ đợt 2",
                UserId = ketoan.Id,
                CreatedAt = now.AddDays(-1)
            };
            db.Payments.Add(pmt);
            await db.SaveChangesAsync();

            DebtLedgerService.AppendCustomerEntry(
                db, kh1, DebtLedgerEntryTypes.PaymentReceipt, pmt.Code,
                debitAmount: 0, creditAmount: payAmount, entryDate: pmt.PaymentDate, userId: ketoan.Id,
                note: pmt.Note, paymentId: pmt.Id);

            await db.SaveChangesAsync();
        }
    }
}
