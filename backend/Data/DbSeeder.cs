using Microsoft.EntityFrameworkCore;
using WarehouseDebt.Api.DTOs;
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
                new Unit { Name = "Kiện", Symbol = "kiện" },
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
            var unitKien = await db.Units.FirstOrDefaultAsync(u => u.Name == "Kiện") ?? unitThung;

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

            // Quy đổi đơn vị mua (1 Kiện = 10 Thùng hoặc 5 Thùng)
            if (unitKien.Id != unitThung.Id)
            {
                db.ProductUnitConversions.AddRange(
                    new ProductUnitConversion { ProductId = p1.Id, UnitId = unitKien.Id, Factor = 10 },
                    new ProductUnitConversion { ProductId = p3.Id, UnitId = unitKien.Id, Factor = 5 },
                    new ProductUnitConversion { ProductId = p10.Id, UnitId = unitKien.Id, Factor = 10 }
                );
                await db.SaveChangesAsync();
            }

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

            var admin = await db.Users.FirstAsync(u => u.Username == "admin");
            var thukho = await db.Users.FirstAsync(u => u.Username == "thukho");
            var ketoan = await db.Users.FirstAsync(u => u.Username == "ketoan");

            var now = DateTime.UtcNow;

            async Task<StockIn> AddStockInAsync(
                string pnCode, Warehouse wh, Supplier sup, DateTime date, decimal paid, DateTime? dueDate, string note,
                List<(Product prod, string batchCode, string barcode, decimal qty, decimal impPrice, decimal salePrice, DateTime? mfg, DateTime? exp)> items)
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

                foreach (var it in items)
                {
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
                        ManufactureDate = it.mfg,
                        ExpiryDate = it.exp
                    };
                    db.InventoryBatches.Add(batch);
                    await db.SaveChangesAsync();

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
                        ManufactureDate = it.mfg,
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
                        Status = PaymentStatus.Approved,
                        SupplierId = sup.Id,
                        StockInId = si.Id,
                        Amount = paid,
                        PaymentDate = date,
                        PaymentMethod = "BankTransfer",
                        Note = $"Thanh toán khi nhập {pnCode}",
                        UserId = ketoan.Id,
                        ApprovedByUserId = admin.Id,
                        ApprovedAt = date,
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
                return si;
            }

            async Task<StockOut> AddStockOutAsync(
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
                        Status = PaymentStatus.Approved,
                        CustomerId = cust.Id,
                        StockOutId = so.Id,
                        Amount = paid,
                        PaymentDate = date,
                        PaymentMethod = "Cash",
                        Note = $"Thu tiền khi xuất {pxCode}",
                        UserId = ketoan.Id,
                        ApprovedByUserId = admin.Id,
                        ApprovedAt = date,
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
                return so;
            }

            // 1. Nhập kho tháng -3 (Hà Nội) — Mì Hảo Hảo lô 1 (NSX/HSD rõ ràng) + Mì Omachi
            await AddStockInAsync("PN-202609-001", khoHn, ncc1, now.AddMonths(-3), 12000000, now.AddMonths(-2), "Nhập hàng đợt 1 (Mì ăn liền)", new()
            {
                (p1, "LO-HH-001", "8934563138165-L1", 80, 100000, 118000, now.AddDays(-105), now.AddDays(135)),
                (p2, "LO-OM-001", "8934563199012-L1", 40, 165000, 195000, now.AddDays(-95), now.AddDays(175))
            });

            // 2. Nhập kho tháng -2 (Hà Nội) — Đồ uống (có 1 lô Trà xanh Không Độ cận hạn ~6.8% vòng đời)
            await AddStockInAsync("PN-202610-001", khoHn, ncc2, now.AddMonths(-2), 8000000, now.AddDays(-10), "Nhập nước giải khát (nợ quá hạn mẫu)", new()
            {
                (p3, "LO-AQ-001", "8934588012228-L1", 50, 92000, 110000, now.AddDays(-75), now.AddDays(290)),
                (p4, "LO-CC-001", "8935049500124-L1", 40, 168000, 198000, now.AddDays(-70), now.AddDays(260)),
                (p5, "LO-KD-001", "8934717260120-L1", 30, 155000, 185000, now.AddDays(-340), now.AddDays(25)) // 25/365 = 6.8% -> Cận hạn (< 10%)
            });

            // 3. Nhập bổ sung Mì Hảo Hảo lô 2 tại Hà Nội + cùng mã vạch L1 vào Kho TP.HCM (minh họa 1 mã vạch nhiều kho)
            await AddStockInAsync("PN-202611-001", khoHn, ncc1, now.AddMonths(-1), 6300000, now.AddDays(20), "Nhập bổ sung Mì Hảo Hảo lô 2 giá mới", new()
            {
                (p1, "LO-HH-002", "8934563138165-L2", 60, 105000, 122000, now.AddDays(-45), now.AddDays(195))
            });

            await AddStockInAsync("PN-202611-002", khoHcm, ncc1, now.AddDays(-28), 2000000, now.AddDays(22), "Nhập Mì Hảo Hảo cùng mã vạch vào Kho TP.HCM", new()
            {
                (p1, "LO-HH-HCM-001", "8934563138165-L1", 40, 100000, 118000, now.AddDays(-105), now.AddDays(135))
            });

            // 4. Nhập kho TP.HCM — Gia vị & Hóa mỹ phẩm
            await AddStockInAsync("PN-202611-003", khoHcm, ncc3, now.AddDays(-25), 15000000, now.AddDays(15), "Nhập gia vị & hóa mỹ phẩm Kho HCM", new()
            {
                (p6, "LO-NP-001", "8934988010012-L1", 25, 540000, 610000, now.AddDays(-35), now.AddDays(330)),
                (p7, "LO-NN-001", "8936017360015-L1", 35, 380000, 435000, now.AddDays(-40), now.AddDays(325)),
                (p8, "LO-OM-002", "8934868112233-L1", 20, 490000, 560000, now.AddDays(-40), now.AddDays(400))
            });

            // 5. Nhập kho Đà Nẵng & Hà Nội — Sữa cận hạn 5.6% (< 10%), Sữa vòng đời 10 ngày còn 2 ngày (20%), và Giấy A4 không cần HSD
            await AddStockInAsync("PN-202612-001", khoDn, ncc4, now.AddDays(-12), 10000000, now.AddDays(25), "Nhập Sữa & Giấy in A4 Kho Đà Nẵng", new()
            {
                (p9, "LO-VM-001", "8934673100123-L1", 40, 310000, 360000, now.AddDays(-170), now.AddDays(10)), // 10/180 = 5.6% -> Cận hạn (< 10%)
                (p10, "LO-DA-001", "8852002010018-L1", 30, 375000, 440000, null, null)                         // Văn phòng phẩm: không bắt buộc HSD
            });

            await AddStockInAsync("PN-202612-002", khoHn, ncc3, now.AddDays(-7), 3100000, now.AddDays(20), "Nhập Sữa tươi thanh trùng vòng đời ngắn (10 ngày)", new()
            {
                (p9, "LO-VM-002", "8934673100123-L2", 10, 310000, 360000, now.AddDays(-8), now.AddDays(2))     // 2/10 = 20% -> Không cảnh báo (< 10%)
            });

            // Lấy các lô vừa tạo để xuất kho, chuyển kho, kiểm kê, giữ chỗ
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
            var so1 = await AddStockOutAsync("PX-202609-001", khoHn, kh1, now.AddMonths(-3).AddDays(5), 4000000, now.AddMonths(-2), "Giao Siêu thị Hòa Bình", new()
            {
                (bHH1, 30, 118000),
                (bOM1, 15, 195000)
            });

            await AddStockOutAsync("PX-202610-001", khoHn, kh4, now.AddMonths(-2).AddDays(6), 3000000, now.AddDays(-7), "Giao Đại lý Thành Đạt (quá hạn thu)", new()
            {
                (bAQ1, 40, 110000), // Aquafina còn 10 thùng (< MinStockLevel 30) -> hiện cảnh báo tồn thấp!
                (bCC1, 15, 198000)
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

            // Chuyển kho mẫu 1: Đã nhận (Hà Nội -> TP.HCM, 10 thùng LO-HH-001, giữ nguyên NSX & HSD)
            var trf1Date = now.AddDays(-10);
            var trf1 = new StockTransfer
            {
                Code = "CK-202612-001",
                Status = StockTransferStatus.Received,
                SourceWarehouseId = khoHn.Id,
                DestinationWarehouseId = khoHcm.Id,
                UserId = thukho.Id,
                ReceivedByUserId = thukho.Id,
                ReceivedAt = trf1Date.AddHours(6),
                TransferDate = trf1Date,
                Note = "Điều chuyển Mì Hảo Hảo bổ sung cho Kho TP.HCM",
                CreatedAt = trf1Date
            };
            db.StockTransfers.Add(trf1);
            await db.SaveChangesAsync();

            bHH1.RemainingQuantity -= 10;
            var dstBatch1 = new InventoryBatch
            {
                BatchCode = $"{bHH1.BatchCode}-CK{trf1.Id}-1",
                Barcode = bHH1.Barcode,
                WarehouseId = khoHcm.Id,
                ProductId = bHH1.ProductId,
                ImportPrice = bHH1.ImportPrice,
                SalePrice = bHH1.SalePrice,
                InitialQuantity = 10,
                RemainingQuantity = 10,
                ImportDate = bHH1.ImportDate,
                ManufactureDate = bHH1.ManufactureDate,
                ExpiryDate = bHH1.ExpiryDate
            };
            db.InventoryBatches.Add(dstBatch1);
            await db.SaveChangesAsync();

            db.StockTransferDetails.Add(new StockTransferDetail
            {
                StockTransferId = trf1.Id,
                ProductId = bHH1.ProductId,
                SourceBatchId = bHH1.Id,
                DestinationBatchId = dstBatch1.Id,
                Quantity = 10
            });
            db.StockCardEntries.AddRange(
                new StockCardEntry
                {
                    WarehouseId = khoHn.Id, ProductId = bHH1.ProductId, InventoryBatchId = bHH1.Id, BatchCode = bHH1.BatchCode,
                    TransactionType = StockCardTransactionTypes.TransferOut, ReferenceCode = trf1.Code,
                    QuantityChange = -10, BalanceAfter = bHH1.RemainingQuantity,
                    Note = $"Xuất chuyển kho sang {khoHcm.Name}", CreatedByUserId = thukho.Id, CreatedAt = trf1Date
                },
                new StockCardEntry
                {
                    WarehouseId = khoHcm.Id, ProductId = dstBatch1.ProductId, InventoryBatchId = dstBatch1.Id, BatchCode = dstBatch1.BatchCode,
                    TransactionType = StockCardTransactionTypes.TransferIn, ReferenceCode = trf1.Code,
                    QuantityChange = 10, BalanceAfter = dstBatch1.RemainingQuantity,
                    Note = $"Nhận chuyển kho từ {khoHn.Name}", CreatedByUserId = thukho.Id, CreatedAt = trf1Date.AddHours(6)
                }
            );

            // Chuyển kho mẫu 2: Đang chuyển (InTransit) -> thể hiện trên Báo cáo Nhập-Xuất-Tồn & cho test Nhận hàng / Hủy
            var trf2Date = now.AddDays(-1);
            var trf2 = new StockTransfer
            {
                Code = "CK-202612-002",
                Status = StockTransferStatus.InTransit,
                SourceWarehouseId = khoHn.Id,
                DestinationWarehouseId = khoDn.Id,
                UserId = thukho.Id,
                TransferDate = trf2Date,
                Note = "Đang vận chuyển Coca-Cola vào Kho Đà Nẵng",
                CreatedAt = trf2Date
            };
            db.StockTransfers.Add(trf2);
            await db.SaveChangesAsync();

            bCC1.RemainingQuantity -= 8;
            db.StockTransferDetails.Add(new StockTransferDetail
            {
                StockTransferId = trf2.Id,
                ProductId = bCC1.ProductId,
                SourceBatchId = bCC1.Id,
                DestinationBatchId = null,
                Quantity = 8
            });
            db.StockCardEntries.Add(new StockCardEntry
            {
                WarehouseId = khoHn.Id, ProductId = bCC1.ProductId, InventoryBatchId = bCC1.Id, BatchCode = bCC1.BatchCode,
                TransactionType = StockCardTransactionTypes.TransferOut, ReferenceCode = trf2.Code,
                QuantityChange = -8, BalanceAfter = bCC1.RemainingQuantity,
                Note = $"Xuất chuyển kho sang {khoDn.Name} (Đang chuyển)", CreatedByUserId = thukho.Id, CreatedAt = trf2Date
            });

            // Kiểm kê điều chỉnh mẫu 1 (Đã duyệt): LO-HH-001 còn 20 -> thực tế 18 (hao hụt 2 thùng)
            var adjDate = now.AddDays(-3);
            var adj = new StockAdjustment
            {
                Code = "KK-202612-001",
                Status = StockAdjustmentStatus.Approved,
                WarehouseId = khoHn.Id,
                UserId = thukho.Id,
                ApprovedByUserId = admin.Id,
                ApprovedAt = adjDate.AddHours(2),
                AdjustmentDate = adjDate,
                Reason = "Kiểm kê định kỳ tháng 12 - phát hiện 2 thùng rách bao bì",
                CreatedAt = adjDate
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

            // Kiểm kê mẫu 2 (Chờ duyệt): để Admin test duyệt / từ chối ngay
            var adjPending = new StockAdjustment
            {
                Code = "KK-202612-002",
                Status = StockAdjustmentStatus.Pending,
                WarehouseId = khoHn.Id,
                UserId = thukho.Id,
                AdjustmentDate = now.AddHours(-3),
                Reason = "Kiểm kê đột xuất khu vực mì gói (chờ duyệt)",
                CreatedAt = now.AddHours(-3)
            };
            db.StockAdjustments.Add(adjPending);
            await db.SaveChangesAsync();
            db.StockAdjustmentDetails.Add(new StockAdjustmentDetail
            {
                StockAdjustmentId = adjPending.Id,
                InventoryBatchId = bOM1.Id,
                SystemQuantity = bOM1.RemainingQuantity,
                ActualQuantity = bOM1.RemainingQuantity - 1,
                Difference = -1
            });

            // Đơn mua hàng mẫu (1 Open dùng quy đổi Kiện, 1 Partial đã nhận một phần)
            var po1 = new PurchaseOrder
            {
                Code = "PO-202612-001",
                SupplierId = ncc1.Id,
                WarehouseId = khoHn.Id,
                UserId = thukho.Id,
                OrderDate = now.AddDays(-2),
                Status = PurchaseOrderStatus.Open,
                Note = "Đặt bổ sung Mì Hảo Hảo đợt Tết (đơn vị Kiện x10)"
            };
            po1.Lines.Add(new PurchaseOrderLine
            {
                ProductId = p1.Id,
                UnitId = unitKien.Id,
                Factor = unitKien.Id != unitThung.Id ? 10 : 1,
                Quantity = 2,
                ReceivedBaseQuantity = 0,
                UnitPrice = unitKien.Id != unitThung.Id ? 1040000 : 104000
            });
            var po2 = new PurchaseOrder
            {
                Code = "PO-202612-002",
                SupplierId = ncc3.Id,
                WarehouseId = khoHcm.Id,
                UserId = thukho.Id,
                OrderDate = now.AddDays(-5),
                Status = PurchaseOrderStatus.Partial,
                Note = "Đơn đặt dầu ăn Neptune giao làm 2 đợt"
            };
            po2.Lines.Add(new PurchaseOrderLine
            {
                ProductId = p6.Id,
                UnitId = unitThung.Id,
                Factor = 1,
                Quantity = 25,
                ReceivedBaseQuantity = 10,
                UnitPrice = 540000
            });
            db.PurchaseOrders.AddRange(po1, po2);

            // Đơn giữ chỗ mẫu (Đang giữ chỗ 5 thùng Dầu ăn Neptune cho KH02 tại Kho TP.HCM)
            var res1 = new StockReservation
            {
                Code = "GC-202612-001",
                WarehouseId = khoHcm.Id,
                CustomerId = kh2.Id,
                UserId = thukho.Id,
                ReservationDate = now.AddHours(-4),
                ExpiresAt = now.AddDays(5),
                Status = ReservationStatus.Pending,
                Note = "Khách Minh Anh đặt giữ trước giao cuối tuần",
                CreatedAt = now.AddHours(-4)
            };
            bNP1.ReservedQuantity += 5;
            res1.Details.Add(new StockReservationDetail
            {
                ProductId = bNP1.ProductId,
                InventoryBatchId = bNP1.Id,
                Quantity = 5,
                UnitPrice = bNP1.SalePrice
            });
            db.StockReservations.Add(res1);

            // Phiếu xuất chờ duyệt mẫu (FEFO 25 thùng Mì Hảo Hảo -> tự tách LO-HH-001: 18 + LO-HH-002: 7)
            await VoucherDraftService.CreateAsync(db, "PX", thukho.Id, new CreateStockOutRequest(
                WarehouseId: khoHn.Id,
                CustomerId: kh1.Id,
                ExportDate: now,
                PaidAmount: 0,
                DueDate: now.AddDays(15),
                Note: "Phiếu xuất chờ duyệt mẫu (FEFO tách 2 lô Mì Hảo Hảo)",
                ExportMode: "FEFO",
                Details: new List<StockOutItemRequest>
                {
                    new(InventoryBatchId: null, ProductId: p1.Id, Quantity: 25, UnitPrice: null)
                }
            ));

            // Phiếu thu đã duyệt (trả nợ từng đợt của KH01, phân bổ đúng vào PX-202609-001)
            var payAmount = 1500000m;
            so1.PaidAmount += payAmount;
            var pmt = new Payment
            {
                Code = "PT-202612-901",
                TargetType = PaymentTargetTypes.Customer,
                Status = PaymentStatus.Approved,
                CustomerId = kh1.Id,
                Amount = payAmount,
                PaymentDate = now.AddDays(-1),
                PaymentMethod = "BankTransfer",
                Note = "KH Hòa Bình thanh toán công nợ đợt 2",
                UserId = ketoan.Id,
                ApprovedByUserId = admin.Id,
                ApprovedAt = now.AddDays(-1).AddMinutes(30),
                CreatedAt = now.AddDays(-1)
            };
            pmt.Allocations.Add(new PaymentAllocation { StockOutId = so1.Id, Amount = payAmount });
            db.Payments.Add(pmt);
            await db.SaveChangesAsync();

            DebtLedgerService.AppendCustomerEntry(
                db, kh1, DebtLedgerEntryTypes.PaymentReceipt, pmt.Code,
                debitAmount: 0, creditAmount: payAmount, entryDate: pmt.PaymentDate, userId: ketoan.Id,
                note: pmt.Note, stockOutId: so1.Id, paymentId: pmt.Id);

            // Phiếu thu chờ duyệt (kế toán lập -> sẵn sàng cho admin / admin2 duyệt theo nguyên tắc 4 mắt)
            db.Payments.Add(new Payment
            {
                Code = "PT-202612-902",
                TargetType = PaymentTargetTypes.Customer,
                Status = PaymentStatus.Pending,
                CustomerId = kh4.Id,
                Amount = 2000000m,
                PaymentDate = now.AddHours(-2),
                PaymentMethod = "BankTransfer",
                Note = "KH Thành Đạt chuyển khoản trả một phần nợ quá hạn (chờ Admin duyệt)",
                UserId = ketoan.Id,
                CreatedAt = now.AddHours(-2)
            });

            // Nhật ký kiểm toán mẫu
            db.AuditLogs.Add(new AuditLog
            {
                UserId = admin.Id,
                Action = "SEED_DATABASE",
                EntityType = "System",
                EntityId = "INIT",
                Details = "Khởi tạo dữ liệu mẫu đầy đủ cho 3 kho, 10 sản phẩm, lô NSX/HSD, chuyển kho, kiểm kê, đơn mua hàng và công nợ.",
                CreatedAt = now
            });

            await db.SaveChangesAsync();
        }
    }
}
