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
dotnet run --no-restore --urls "http://localhost:5000"
```
> *Lưu ý:* Nếu máy báo lỗi SSL NuGet (`NU1301`), khôi phục từ cache nội bộ trước:
> `dotnet restore --source "$env:USERPROFILE\.nuget\packages" --ignore-failed-sources`

- Khi khởi chạy lần đầu, hệ thống tự động tạo database `WarehouseDebtDb` trên `(localdb)\mssqllocaldb`, chạy migration và nạp dữ liệu mẫu.
- Swagger UI: `http://localhost:5000/swagger`

### 2. Chạy Frontend
```powershell
cd frontend
npm run dev
```
- Truy cập giao diện tại: `http://localhost:5173`

### 3. Chạy Kiểm thử tự động (Integration Tests)
```powershell
cd backend.Tests
dotnet test --no-restore
```

## Tài khoản mẫu (Seed)
| Vai trò | Tên đăng nhập | Mật khẩu |
|---|---|---|
| Admin (Toàn quyền) | `admin` | `Admin@123` |
| Thủ kho (Nghiệp vụ kho) | `thukho` | `User@123` |
| Kế toán (Công nợ & Báo cáo) | `ketoan` | `User@123` |
