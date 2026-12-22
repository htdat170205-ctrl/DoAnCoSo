# Thiết kế Cơ sở dữ liệu (ERD) - Hệ thống Quản lý Kho hàng theo Lô & Công nợ

## Nguyên tắc cấu trúc
1. **Danh mục Sản phẩm (`Product`)** chỉ lưu thông tin định danh & quy cách (`Sku`, `Name`, `CategoryId`, `UnitId`, `Specification`, `MinStockLevel`).
2. **Mã vạch, Giá nhập, Giá bán, Hạn sử dụng** thuộc về **Lô hàng tồn kho (`InventoryBatch`)**, cho phép 1 sản phẩm có nhiều lô nhập tại các thời điểm khác nhau với giá và mã vạch riêng.
3. **Tồn kho khả dụng** của mỗi lô: `AvailableQuantity = RemainingQuantity - ReservedQuantity`.
4. **Đầy đủ nghiệp vụ kho**: Nhập kho (`StockIn`), Xuất kho (`StockOut` - FEFO/FIFO/Chọn lô), Chuyển kho nội bộ (`StockTransfer`), Đặt hàng giữ chỗ (`StockReservation`), Hoàn trả hàng (`StockReturn` - Sales/Purchase Return), Kiểm kê (`StockAdjustment`), và Thẻ kho (`StockCardEntry`).

## Sơ đồ ERD (Mermaid)

```mermaid
erDiagram
    User ||--o{ StockIn : "creates"
    User ||--o{ StockOut : "creates"
    User ||--o{ StockTransfer : "creates"
    User ||--o{ StockReservation : "creates"
    User ||--o{ StockReturn : "creates"
    User ||--o{ StockAdjustment : "creates"
    User ||--o{ Payment : "records"
    User ||--o{ DebtLedgerEntry : "logs_debt"
    User ||--o{ AccountingPeriod : "locks"
    User ||--o{ AuditLog : "audits"
    User ||--o{ StockCardEntry : "logs"

    Warehouse ||--o{ InventoryBatch : "stores"
    Product ||--o{ InventoryBatch : "has_batches"
    Warehouse ||--o{ StockIn : "receives"
    Warehouse ||--o{ StockOut : "ships"
    Warehouse ||--o{ StockTransfer : "transfers_from_to"
    Warehouse ||--o{ StockReservation : "reserves"
    Warehouse ||--o{ StockReturn : "processes"
    Warehouse ||--o{ StockAdjustment : "adjusts"
    Warehouse ||--o{ StockCardEntry : "tracks"

    Category ||--o{ Product : "categorizes"
    Unit ||--o{ Product : "measures"

    Supplier ||--o{ StockIn : "supplies"
    Supplier ||--o{ StockReturn : "receives_return"
    Supplier ||--o{ Payment : "receives_payment"

    Customer ||--o{ StockOut : "buys"
    Customer ||--o{ StockReservation : "reserves"
    Customer ||--o{ StockReturn : "returns"
    Customer ||--o{ Payment : "pays"
    Customer ||--o{ DebtLedgerEntry : "has_ledger"
    Supplier ||--o{ DebtLedgerEntry : "has_ledger"
    Payment ||--|{ PaymentAllocation : "allocates"
    StockOut ||--o{ PaymentAllocation : "settled_by"
    StockIn ||--o{ PaymentAllocation : "settled_by"

    StockIn ||--|{ StockInDetail : "contains"
    InventoryBatch ||--o| StockInDetail : "created_from"

    StockOut ||--|{ StockOutDetail : "contains"
    InventoryBatch ||--o{ StockOutDetail : "exported_from"

    StockTransfer ||--|{ StockTransferDetail : "contains"
    InventoryBatch ||--o{ StockTransferDetail : "source_dest"

    StockReservation ||--|{ StockReservationDetail : "contains"
    InventoryBatch ||--o{ StockReservationDetail : "reserves_batch"

    StockReturn ||--|{ StockReturnDetail : "contains"
    InventoryBatch ||--o{ StockReturnDetail : "returns_batch"

    StockAdjustment ||--|{ StockAdjustmentDetail : "contains"
    InventoryBatch ||--o{ StockAdjustmentDetail : "adjusted"

    InventoryBatch ||--o{ StockCardEntry : "batch_history"

    Product {
        int Id PK
        string Sku UK
        string Name
        int CategoryId FK
        int UnitId FK
        string Specification
        decimal MinStockLevel
        bool IsActive
    }

    InventoryBatch {
        int Id PK
        string BatchCode UK
        string Barcode
        int WarehouseId FK
        int ProductId FK
        decimal ImportPrice
        decimal SalePrice
        decimal InitialQuantity
        decimal RemainingQuantity
        decimal ReservedQuantity
        datetime ImportDate
        datetime ExpiryDate
    }

    StockIn {
        int Id PK
        string Code UK
        int WarehouseId FK
        int SupplierId FK
        int UserId FK
        datetime ImportDate
        decimal TotalAmount
        decimal PaidAmount
        decimal ReturnedAmount
        datetime DueDate
        string Status "Confirmed | Cancelled"
    }

    StockOut {
        int Id PK
        string Code UK
        int WarehouseId FK
        int CustomerId FK
        int UserId FK
        datetime ExportDate
        decimal TotalAmount
        decimal PaidAmount
        decimal ReturnedAmount
        datetime DueDate
        string Status "Confirmed | Cancelled"
    }

    StockTransfer {
        int Id PK
        string Code UK
        int SourceWarehouseId FK
        int DestinationWarehouseId FK
        int UserId FK
        datetime TransferDate
    }

    StockReservation {
        int Id PK
        string Code UK
        int WarehouseId FK
        int CustomerId FK
        int UserId FK
        datetime ReservationDate
        datetime ExpiresAt
        string Status "Pending | Fulfilled | Cancelled"
        int FulfilledStockOutId
    }

    StockReturn {
        int Id PK
        string Code UK
        string ReturnType "SalesReturn | PurchaseReturn"
        int WarehouseId FK
        int CustomerId FK
        int SupplierId FK
        int StockOutId FK
        int StockInId FK
        decimal TotalAmount
        string Reason
    }

    Payment {
        int Id PK
        string Code UK
        string TargetType "Customer | Supplier"
        int CustomerId FK
        int SupplierId FK
        int StockOutId FK
        int StockInId FK
        decimal Amount
        datetime PaymentDate
        string PaymentMethod
    }

    PaymentAllocation {
        int Id PK
        int PaymentId FK
        int StockOutId FK
        int StockInId FK
        decimal Amount
    }

    DebtLedgerEntry {
        int Id PK
        string TargetType "Customer | Supplier"
        int CustomerId FK
        int SupplierId FK
        string EntryType
        string ReferenceCode
        decimal DebitAmount
        decimal CreditAmount
        decimal BalanceAfter
        datetime EntryDate
    }

    AccountingPeriod {
        int Id PK
        int Year
        int Month
        string PeriodKey UK
        bool IsLocked
        datetime LockedAt
        int LockedByUserId FK
    }

    AuditLog {
        int Id PK
        int UserId FK
        string Action
        string EntityType
        string EntityId
        string Details
        string IpAddress
        datetime CreatedAt
    }
```
