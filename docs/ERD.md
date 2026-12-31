# Thiết kế Cơ sở dữ liệu (ERD) - Hệ thống Quản lý Kho hàng theo Lô & Công nợ

## Nguyên tắc cấu trúc
1. **Danh mục Sản phẩm (`Product`)** chỉ lưu thông tin định danh & quy cách (`Sku`, `Name`, `CategoryId`, `UnitId`, `Specification`, `MinStockLevel`).
2. **Mã vạch, Giá nhập, Giá bán, Hạn sử dụng** thuộc về **Lô hàng tồn kho (`InventoryBatch`)**, cho phép 1 sản phẩm có nhiều lô nhập tại các thời điểm khác nhau với giá và mã vạch riêng.
3. **Tồn kho khả dụng** của mỗi lô: `AvailableQuantity = RemainingQuantity - ReservedQuantity`.
4. **Đầy đủ nghiệp vụ kho & kiểm soát duyệt**:
   - Nhập/Xuất kho chờ duyệt (`VoucherDraft`: `Pending | Confirmed | Rejected | Withdrawn | Cancelled`) → chứng từ chính thức (`StockIn`, `StockOut`).
   - Đơn mua hàng (`PurchaseOrder`: `Open | Partial | Received | Closed | Cancelled`) kèm quy đổi đơn vị (`ProductUnitConversion`).
   - Chuyển kho nội bộ 2 bước (`StockTransfer`: `InTransit | Received | Cancelled`) với `StockTransferDetail.DestinationBatchId` chỉ được tạo khi xác nhận nhận hàng; hàng đang chuyển được phản ánh trên báo cáo tồn.
   - Kiểm kê chờ duyệt (`StockAdjustment`: `Pending | Approved | Rejected`) kiểm tra biến động tồn trước khi duyệt.
   - Phiếu thu/chi công nợ 2 bước 4 mắt (`Payment`: `Pending | Approved | Rejected | Cancelled`), hủy bằng bút toán đảo trên sổ cái bất biến (`DebtLedgerEntry`), không xóa dữ liệu.
   - Đặt hàng giữ chỗ (`StockReservation`), Hoàn trả hàng (`StockReturn`), Hoàn tiền trả hàng (`ReturnRefund`), Khóa kỳ kế toán (`AccountingPeriod`), Thẻ kho (`StockCardEntry`), và Nhật ký kiểm toán (`AuditLog`).

## Sơ đồ ERD (Mermaid)

```mermaid
erDiagram
    User ||--o{ VoucherDraft : "creates_or_processes"
    User ||--o{ PurchaseOrder : "creates_or_closes"
    User ||--o{ StockIn : "creates"
    User ||--o{ StockOut : "creates"
    User ||--o{ StockTransfer : "creates_receives_cancels"
    User ||--o{ StockReservation : "creates"
    User ||--o{ StockReturn : "creates"
    User ||--o{ ReturnRefund : "records"
    User ||--o{ StockAdjustment : "creates_approves_rejects"
    User ||--o{ Payment : "creates_approves_rejects_cancels"
    User ||--o{ DebtLedgerEntry : "logs_debt"
    User ||--o{ AccountingPeriod : "locks"
    User ||--o{ AuditLog : "audits"
    User ||--o{ StockCardEntry : "logs"

    Warehouse ||--o{ InventoryBatch : "stores"
    Product ||--o{ InventoryBatch : "has_batches"
    Warehouse ||--o{ PurchaseOrder : "receives_order"
    Warehouse ||--o{ StockIn : "receives"
    Warehouse ||--o{ StockOut : "ships"
    Warehouse ||--o{ StockTransfer : "transfers_from_to"
    Warehouse ||--o{ StockReservation : "reserves"
    Warehouse ||--o{ StockReturn : "processes"
    Warehouse ||--o{ StockAdjustment : "adjusts"
    Warehouse ||--o{ StockCardEntry : "tracks"

    Category ||--o{ Product : "categorizes"
    Unit ||--o{ Product : "measures"
    Product ||--o{ ProductUnitConversion : "converts"
    Unit ||--o{ ProductUnitConversion : "unit"

    Supplier ||--o{ PurchaseOrder : "receives_po"
    Supplier ||--o{ StockIn : "supplies"
    Supplier ||--o{ StockReturn : "receives_return"
    Supplier ||--o{ ReturnRefund : "refunds"
    Supplier ||--o{ Payment : "receives_payment"

    Customer ||--o{ StockOut : "buys"
    Customer ||--o{ StockReservation : "reserves"
    Customer ||--o{ StockReturn : "returns"
    Customer ||--o{ ReturnRefund : "receives_refund"
    Customer ||--o{ Payment : "pays"
    Customer ||--o{ DebtLedgerEntry : "has_ledger"
    Supplier ||--o{ DebtLedgerEntry : "has_ledger"

    PurchaseOrder ||--|{ PurchaseOrderLine : "contains"
    PurchaseOrder ||--o{ StockIn : "fulfilled_by"

    Payment ||--o{ PaymentAllocation : "allocates"
    StockOut ||--o{ PaymentAllocation : "settled_by"
    StockIn ||--o{ PaymentAllocation : "settled_by"

    StockIn ||--|{ StockInDetail : "contains"
    InventoryBatch ||--o| StockInDetail : "created_from"

    StockOut ||--|{ StockOutDetail : "contains"
    InventoryBatch ||--o{ StockOutDetail : "exported_from"

    StockTransfer ||--|{ StockTransferDetail : "contains"
    InventoryBatch ||--o{ StockTransferDetail : "source_and_optional_dest"

    StockReservation ||--|{ StockReservationDetail : "contains"
    InventoryBatch ||--o{ StockReservationDetail : "reserves_batch"

    StockReturn ||--|{ StockReturnDetail : "contains"
    StockReturn ||--o| ReturnRefund : "refunded_by"
    InventoryBatch ||--o{ StockReturnDetail : "returns_batch"

    StockAdjustment ||--|{ StockAdjustmentDetail : "contains"
    InventoryBatch ||--o{ StockAdjustmentDetail : "adjusted"

    InventoryBatch ||--o{ StockCardEntry : "batch_history"

    Category {
        int Id PK
        string Name UK
        string Description
        bool RequiresExpiryDate
    }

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
        datetime ManufactureDate
        datetime ExpiryDate
    }

    VoucherDraft {
        int Id PK
        string Code UK
        string Kind "PN | PX"
        string Status "Pending | Confirmed | Rejected | Withdrawn | Cancelled"
        int UserId FK
        datetime CreatedAt
        string Payload
        int VoucherId
        string Reason
        int ProcessedByUserId FK
        datetime ProcessedAt
    }

    PurchaseOrder {
        int Id PK
        string Code UK
        int SupplierId FK
        int WarehouseId FK
        int UserId FK
        int Revision
        datetime OrderDate
        string Status "Open | Partial | Received | Closed | Cancelled"
        string Note
        string StatusReason
        int StatusChangedByUserId FK
        datetime StatusChangedAt
    }

    StockIn {
        int Id PK
        string Code UK
        int WarehouseId FK
        int PurchaseOrderId FK
        int SupplierId FK
        int UserId FK
        datetime ImportDate
        decimal TotalAmount
        decimal PaidAmount
        decimal ReturnedAmount
        decimal RefundedAmount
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
        decimal RefundedAmount
        datetime DueDate
        string Status "Confirmed | Cancelled"
    }

    StockTransfer {
        int Id PK
        string Code UK
        string Status "InTransit | Received | Cancelled"
        int SourceWarehouseId FK
        int DestinationWarehouseId FK
        int UserId FK
        int ReceivedByUserId FK
        datetime ReceivedAt
        int CancelledByUserId FK
        datetime CancelledAt
        string CancellationReason
        datetime TransferDate
        string Note
    }

    StockTransferDetail {
        int Id PK
        int StockTransferId FK
        int ProductId FK
        int SourceBatchId FK
        int DestinationBatchId "FK nullable until Received"
        decimal Quantity
    }

    StockAdjustment {
        int Id PK
        string Code UK
        string Status "Pending | Approved | Rejected"
        int WarehouseId FK
        int UserId FK
        int ApprovedByUserId FK
        datetime ApprovedAt
        int RejectedByUserId FK
        datetime RejectedAt
        string RejectionReason
        datetime AdjustmentDate
        string Reason
    }

    StockReservation {
        int Id PK
        string Code UK
        int WarehouseId FK
        int CustomerId FK
        int UserId FK
        datetime ReservationDate
        datetime ExpiresAt
        string Status "Pending | AwaitingApproval | Fulfilled | Cancelled | Expired"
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
        decimal RefundableAmount
        string RefundStatus "None | Pending | Refunded"
        string Reason
    }

    ReturnRefund {
        int Id PK
        string Code UK
        int StockReturnId UK
        string TargetType "Customer | Supplier"
        int CustomerId FK
        int SupplierId FK
        decimal Amount
        datetime RefundDate
        string PaymentMethod
        int UserId FK
    }

    Payment {
        int Id PK
        string Code UK
        string TargetType "Customer | Supplier"
        string Status "Pending | Approved | Rejected | Cancelled"
        int CustomerId FK
        int SupplierId FK
        int StockOutId FK
        int StockInId FK
        decimal Amount
        datetime PaymentDate
        string PaymentMethod
        int UserId FK
        int ApprovedByUserId FK
        datetime ApprovedAt
        int RejectedByUserId FK
        datetime RejectedAt
        string RejectionReason
        int CancelledByUserId FK
        datetime CancelledAt
        string CancellationReason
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
