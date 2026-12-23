# Hệ thống Quản lý Kho hàng theo Lô & Công nợ

## Công nghệ sử dụng
- **Backend**: ASP.NET Core Web API (.NET 10), Entity Framework Core, SQL Server LocalDB (`MSSQLLocalDB`), JWT Bearer, BCrypt, ClosedXML (Excel), QuestPDF (PDF), Swagger.
- **Frontend**: React + Vite, Ant Design, Axios, React Router, Recharts, Day.js.
- **Kiểm thử**: xUnit + EF Core SQLite InMemory (`backend.Tests/`).
- **Thiết kế CSDL**: Xem [docs/ERD.md](docs/ERD.md).

## Hướng dẫn chạy dự án

### 1. Chạy Backend
```powershell
cd backend
dotnet restore
dotnet run --no-launch-profile --urls "http://localhost:5000"
```
> *Lưu ý:* Nếu máy báo lỗi SSL NuGet (`NU1301`), khôi phục từ cache nội bộ trước:
> `dotnet restore --source "$env:USERPROFILE\.nuget\packages" --ignore-failed-sources`

- Khi khởi chạy lần đầu, hệ thống tự động tạo database `WarehouseDebtDb` trên `(localdb)\mssqllocaldb`, chạy migration và nạp dữ liệu mẫu.
- Swagger UI: `http://localhost:5000/swagger`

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
