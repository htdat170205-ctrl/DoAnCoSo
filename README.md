# Hệ thống Quản lý Kho hàng & Công nợ

## Công nghệ sử dụng
- **Backend**: ASP.NET Core Web API (.NET 10), Entity Framework Core, SQL Server LocalDB (`MSSQLLocalDB`), JWT Bearer, BCrypt, ClosedXML (Excel), QuestPDF (PDF), Swagger.
- **Frontend**: React + Vite, Ant Design, Axios, React Router, Recharts, Day.js.
- **Thiết kế CSDL**: Xem [docs/ERD.md](docs/ERD.md).

## Hướng dẫn chạy dự án

### 1. Chạy Backend
```powershell
cd backend
dotnet run --urls "http://localhost:5000"
```
- Khi khởi chạy lần đầu, hệ thống tự động tạo database `WarehouseDebtDb` trên `(localdb)\mssqllocaldb`, chạy migration và seed dữ liệu mẫu.
- Swagger UI: `http://localhost:5000/swagger`

### 2. Chạy Frontend
```powershell
cd frontend
npm run dev
```
- Truy cập giao diện tại: `http://localhost:5173`

## Tài khoản mẫu (Seed)
| Vai trò | Tên đăng nhập | Mật khẩu |
|---|---|---|
| Admin | `admin` | `Admin@123` |
| Thủ kho | `thukho` | `User@123` |
| Kế toán | `ketoan` | `User@123` |
