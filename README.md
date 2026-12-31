# Hệ thống Quản lý Kho hàng theo Lô & Công nợ

## Công nghệ sử dụng
- **Backend**: ASP.NET Core Web API (.NET 10), Entity Framework Core, SQL Server LocalDB (`MSSQLLocalDB`), JWT Bearer, BCrypt, ClosedXML (Excel), QuestPDF (PDF), Swagger.
- **Frontend**: React + Vite, Ant Design, Axios, React Router, Recharts, Day.js.
- **Kiểm thử**: xUnit + EF Core SQLite InMemory (`backend.Tests/`).
- **Thiết kế CSDL**: Xem [docs/ERD.md](docs/ERD.md).

## Hướng dẫn chạy dự án

### 1. Chạy Backend
Cấu hình khóa bí mật JWT (tối thiểu 32 byte, không lưu trong `appsettings.json`):
```powershell
cd backend
dotnet user-secrets set "Jwt:Key" "$(openssl rand -base64 48)"
```
*(Trên môi trường Production/Staging, truyền khóa qua biến môi trường `Jwt__Key` thay cho User Secrets. Trên Windows PowerShell không có `openssl`, có thể sinh khóa bằng `[Convert]::ToBase64String((1..48 | ForEach-Object { Get-Random -Maximum 256 }))`.)*

```powershell
dotnet restore
dotnet run --urls "http://localhost:5000"
```
> *Lưu ý:*
> - Nếu chạy kèm `--no-launch-profile`, hãy đặt biến môi trường `ASPNETCORE_ENVIRONMENT=Development` nếu cần Swagger UI và nạp dữ liệu/tài khoản mẫu (Swagger và seeding chỉ chạy trong môi trường `Development`).
> - Nếu máy báo lỗi SSL NuGet (`NU1301`), khôi phục từ cache nội bộ trước:
> `dotnet restore --source "$env:USERPROFILE\.nuget\packages" --ignore-failed-sources`

- Khi khởi chạy lần đầu, hệ thống tự động tạo database `WarehouseDebtDb` trên `(localdb)\mssqllocaldb`, chạy migration; riêng dữ liệu và tài khoản mẫu chỉ được nạp ở môi trường `Development`.
- Để **xóa sạch database cũ và tạo lại database mới đầy đủ dữ liệu mẫu** (chỉ hoạt động ở môi trường `Development`):
```powershell
dotnet run -- --reset-db --urls "http://localhost:5000"
```
*(Chỉ cần thêm `--reset-db` ở lần chạy muốn làm mới DB; các lần chạy sau dùng lại `dotnet run --urls "http://localhost:5000"` bình thường.)*
- Swagger UI (chỉ môi trường `Development`): `http://localhost:5000/swagger`

### 2. Chạy Frontend
```powershell
cd frontend
npm install
npm run dev
```
- Truy cập giao diện tại: `http://localhost:5173`

### 3. Chạy Kiểm thử tự động (Integration Tests)
```powershell
cd backend.Tests
dotnet restore
dotnet test
```

## Luồng nghiệp vụ
- **Phiếu nhập & xuất chờ duyệt (`VoucherDraft`)**: Phiếu nhập/xuất được lập ở trạng thái `Pending` (chờ duyệt). Quản trị viên có thể duyệt để cập nhật tồn kho & công nợ hoặc **từ chối kèm lý do bắt buộc**; người lập được **tự rút phiếu** của mình khi còn chờ duyệt và xem được trạng thái/lý do xử lý. Phiếu xuất chờ duyệt hiển thị trước **danh sách lô dự kiến xuất** (tên SP, mã lô, mã vạch, ngày SX, hạn SD, số lượng theo FEFO/FIFO/đích danh) trước khi duyệt, và phiếu xuất đã duyệt có nút **Xem chi tiết** rõ ràng.
- **Quản lý lô, mã vạch, ngày sản xuất & vòng đời**: Cho phép nhập **cùng một mã vạch** cho **cùng một sản phẩm** vào nhiều kho khác nhau, nhưng vẫn chặn nếu mã vạch bị dùng cho sản phẩm khác (báo lỗi ngay lúc tạo phiếu). **Loại sản phẩm (`Category.RequiresExpiryDate`)** cho phép cấu hình bắt buộc nhập hạn sử dụng (ví dụ thực phẩm, đồ uống, gia vị). Mỗi lô lưu **Ngày sản xuất (`ManufactureDate`)**, **Hạn sử dụng (`ExpiryDate`)** và tự tính **% vòng đời còn lại**; cảnh báo cận hạn khi còn `< 10%` vòng đời (lô cũ chưa có ngày SX fallback về ngưỡng 30 ngày).
- **Nhập liệu bằng bảng & tìm kiếm**: Các màn hình lập phiếu (nhập, xuất, trả hàng, chuyển kho, kiểm kê, giữ chỗ, đơn mua hàng) dùng bảng sản phẩm/lô có ô tìm kiếm tiếng Việt không dấu, phân trang nhưng giữ nguyên số lượng đã nhập giữa các trang, chỉ lưu dòng có số lượng hợp lệ; mọi ô chọn (`Select`) đều hỗ trợ gõ để tìm kiếm và mọi ô nhập đều có nhãn/tiêu đề cột cố định.
- **Phiếu thu / chi công nợ (`Payment`)**: Lập phiếu ở trạng thái `Pending` (chưa đổi công nợ, chưa phân bổ). **Admin khác người lập** (nguyên tắc 4 mắt) mới được duyệt hoặc từ chối (bắt buộc lý do). Duyệt xong mới phân bổ FIFO, trừ nợ và ghi sổ cái. Phiếu đã duyệt chỉ được **hủy bằng bút toán đảo** (không xóa, bắt buộc lý do, kỳ kế toán chưa khóa, và bị chặn nếu hóa đơn liên quan đã phát sinh trả hàng hoặc hoàn tiền sau đó). Hỗ trợ **xuất PDF phiếu thu/chi có chỗ ký**.
- **Kiểm kê & điều chỉnh tồn (`StockAdjustment`)**: Lập phiếu ở trạng thái `Pending`, **bắt buộc lý do**, dùng giờ máy chủ (không nhận ngày từ client). Admin duyệt mới cập nhật tồn kho và ghi thẻ kho; nếu tồn kho lô đã biến động so với lúc lập phiếu thì hệ thống chặn duyệt và yêu cầu kiểm kê lại.
- **Đơn mua hàng (`PurchaseOrder`)**: Lưu hệ số quy đổi tại thời điểm lập đơn và theo dõi số lượng đã nhận theo đơn vị cơ sở. Hỗ trợ **Hủy đơn** (khi chưa nhận hàng và không còn phiếu nhập chờ duyệt) và **Đóng đơn** (khi đã nhận một phần), bắt buộc lý do. Đơn đã hủy hoặc đã đóng không được nhập thêm; hủy phiếu nhập liên quan không tự mở lại đơn đã đóng.
- **Chuyển kho nội bộ (`StockTransfer`)**: Dùng giờ máy chủ (không nhận ngày từ client), vận hành theo 2 bước `InTransit` (Đang chuyển) → `Received` (Đã nhận). Khi lập phiếu chỉ trừ tồn kho nguồn; khi kho đích xác nhận nhận hàng mới tạo lô đích (sao chép cả ngày SX & hạn SD) và cộng tồn kho đích. Cho phép hủy khi chưa nhận để hoàn tồn về kho nguồn. **Báo cáo Nhập - Xuất - Tồn** (màn hình, Excel, PDF) thể hiện riêng số lượng và giá trị **hàng đang chuyển**.
- **Trả hàng & hoàn tiền (`StockReturn` / `ReturnRefund`)**: Trả hàng dùng đơn giá gốc; phần vượt quá dư nợ hiện tại (không vượt số đã thanh toán) được lập phiếu hoàn tiền, ghi sổ công nợ trong transaction, chống hoàn trùng và tôn trọng kỳ đã khóa.
- **Đơn giữ chỗ & kiểm soát đồng thời**: Đơn giữ chỗ hết hạn được giải phóng định kỳ khoảng 30 giây. Xuất từ đơn giữ chỗ cần duyệt phiếu xuất. Phiếu xuất/nhập đã có hàng trả hoặc thanh toán không thể hủy. Các giao dịch đồng thời áp dụng concurrency token để chống duyệt/xử lý hai lần.

## Tài khoản mẫu (Seed)
| Vai trò | Tên đăng nhập | Mật khẩu |
|---|---|---|
| Admin 1 (Toàn quyền) | `admin` | `Admin@123` |
| Admin 2 (Toàn quyền — duyệt 4 mắt) | `admin2` | `Admin@123` |
| Thủ kho (Nghiệp vụ kho) | `thukho` | `User@123` |
| Kế toán (Công nợ & Báo cáo) | `ketoan` | `User@123` |
