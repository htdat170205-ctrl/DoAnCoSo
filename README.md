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
- Phiếu nhập và xuất được lưu ở trạng thái chờ duyệt. Quản trị viên duyệt để cập nhật tồn kho và công nợ.
- Đơn mua hàng lưu hệ số quy đổi tại thời điểm lập đơn. Khi nhập theo đơn, số lượng được tính theo đơn vị cơ sở.
- Trả hàng dùng đơn giá gốc. Nếu giá trị trả vượt dư nợ của phiếu, cần xử lý hoàn tiền hoặc ghi có bên ngoài hệ thống trước. Hệ thống chưa có chức năng hoàn tiền.
- Đơn giữ chỗ hết hạn được giải phóng định kỳ khoảng 30 giây. Xuất từ đơn giữ chỗ cần duyệt phiếu xuất.
- Phiếu xuất đã có hàng trả hoặc thanh toán không thể hủy. Phiếu nhập đã trả hàng hoặc thanh toán cũng không thể hủy.
- Nếu hai giao dịch cùng cập nhật một lô, giao dịch có dữ liệu cũ sẽ được yêu cầu tải lại.

## Tài khoản mẫu (Seed)
| Vai trò | Tên đăng nhập | Mật khẩu |
|---|---|---|
| Admin (Toàn quyền) | `admin` | `Admin@123` |
| Thủ kho (Nghiệp vụ kho) | `thukho` | `User@123` |
| Kế toán (Công nợ & Báo cáo) | `ketoan` | `User@123` |
