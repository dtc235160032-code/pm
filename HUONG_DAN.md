# Hướng dẫn xây dựng và chạy demo OPMS bằng Visual Studio

Đề tài: Hệ thống quản lý nhà thuốc trực tuyến (OPMS) - Nhóm 11, học phần Kiến trúc và Thiết kế phần mềm.
Kiến trúc theo báo cáo: **ASP.NET Core MVC + Service Layer + EF Core + PostgreSQL**, một ứng dụng nguyên khối phân lớp (modular monolith).

> **Lưu ý trung thực:** bộ mã này được viết theo báo cáo nhưng **chưa được build thử** (môi trường soạn không có .NET SDK). Có thể còn vài lỗi biên dịch nhỏ do khác phiên bản gói NuGet. Mục 9 hướng dẫn cách xử lý. Hãy build và chạy thử trước buổi bảo vệ.

---

## 1. Chuẩn bị môi trường

| Thành phần | Yêu cầu |
|---|---|
| Visual Studio | 2022 (17.8+) hoặc 2026, cài workload **ASP.NET and web development** |
| .NET SDK | .NET 10 (đúng báo cáo). Nếu chỉ có VS 2022: dùng .NET 8, xem mục 9.1 |
| PostgreSQL | 16 + pgAdmin 4. Ghi nhớ mật khẩu user `postgres` |

Kiểm tra SDK: mở Terminal và gõ `dotnet --list-sdks`.

## 2. Mở solution

1. Giải nén file zip, mở `OPMS.sln` bằng Visual Studio.
2. Solution có 2 project:
   - **OPMS**: ứng dụng web (MVC + Service Layer + Data).
   - **OPMS.Tests**: kiểm thử xUnit.
3. Chuột phải Solution, chọn **Restore NuGet Packages** (cần Internet).

## 3. Cấu hình kết nối cơ sở dữ liệu (không ghi mật khẩu vào mã nguồn)

1. Chuột phải project **OPMS**, chọn **Manage User Secrets**.
2. Dán nội dung sau, sửa mật khẩu của bạn:

```json
{
  "ConnectionStrings": {
    "Default": "Host=localhost;Port=5432;Database=opms;Username=postgres;Password=MAT_KHAU_CUA_BAN"
  }
}
```

User Secrets ghi đè `appsettings.json`, nên mật khẩu thật không nằm trong Git. Mật khẩu tài khoản demo nằm ở `appsettings.Development.json` (`Seed:Password`, mặc định `Demo@12345`).

## 4. Tạo cơ sở dữ liệu bằng Migration

Menu **Tools > NuGet Package Manager > Package Manager Console**, đặt *Default project* = `OPMS`:

```powershell
Add-Migration InitialCreate
Update-Database
```

(Hoặc dùng CLI trong thư mục `OPMS`: `dotnet ef migrations add InitialCreate` rồi `dotnet ef database update`. Cần cài một lần: `dotnet tool install --global dotnet-ef`.)

Kết quả: database `opms` xuất hiện trong pgAdmin với 10 bảng nghiệp vụ + các bảng Identity. Ở chế độ Development, mỗi lần chạy ứng dụng sẽ tự `Migrate` và seed dữ liệu còn thiếu (vai trò, 5 tài khoản demo, 3 danh mục, 6 thuốc mẫu) mà không ghi đè dữ liệu đã có.

## 5. Chạy ứng dụng

Chọn project **OPMS** làm Startup, nhấn **F5**. Trang chủ: `http://localhost:5003`.

| Vai trò | Email | Mật khẩu |
|---|---|---|
| Quản trị viên | admin@opms.test | Demo@12345 |
| Dược sĩ | pharmacist@opms.test | Demo@12345 |
| Nhân viên kho & điều phối | staff@opms.test | Demo@12345 |
| Nhân viên giao nhận | shipper@opms.test | Demo@12345 |
| Khách hàng | customer@opms.test | Demo@12345 |

Mỗi vai trò dùng một tài khoản riêng để chứng minh phân quyền. Dùng cửa sổ ẩn danh khác nhau cho từng vai trò để khỏi đăng xuất qua lại.

## 6. Cấu trúc mã nguồn và vai trò từng lớp

```
OPMS/
├── Controllers/     Lớp trình bày: nhận HTTP, kiểm tra quyền + dữ liệu vào, gọi Service, trả View/JSON
├── Views/           Razor Views theo từng khu chức năng (Shop, Cart, Orders, Work, Manage, Admin, Account)
├── ViewModels/      Dữ liệu vào/ra của màn hình + quy tắc validation (DataAnnotations)
├── Services/        Lớp nghiệp vụ: toàn bộ quy tắc và giao dịch nằm ở đây
│   ├── OrderService         đặt hàng, duyệt/từ chối, hủy, gán shipper, nhận/giao hàng
│   ├── InventoryService     giữ / giải phóng / xuất kho, nhập kho (SQL có điều kiện)
│   ├── EligibilityService   quy tắc "được bán online hay không" (tách riêng để dễ đổi luật)
│   ├── DrugService          CRUD thuốc, danh mục, tìm kiếm, lọc
│   ├── AuditService         ghi nhật ký cùng giao dịch với nghiệp vụ
│   └── ReportService        thống kê dashboard
├── Data/            ApplicationDbContext (EF Core + Npgsql), DemoSeeder, Migrations
├── Models/          10 thực thể nghiệp vụ + ApplicationUser (Identity)
├── Common/          ServiceResult/ErrorCode, hằng số vai trò & trạng thái, CartState
└── wwwroot/         CSS, tài nguyên tĩnh
OPMS.Tests/          xUnit: unit test quy tắc bán + integration test giữ tồn đồng thời
```

Quy tắc phụ thuộc một chiều: `Controller → Service → DbContext/Model`. View chỉ hiển thị. Controller không chứa logic trừ tồn hay tạo hóa đơn; mọi thao tác ghi đi qua `OrderService`/`InventoryService`/`DrugService`.

Mô hình dữ liệu (quan hệ chính):

```
Category 1─n Medicine 1─1 Inventory
Order 1─n OrderItem n─1 Medicine
Order 1─n StockReservation        (duy nhất theo OrderId + MedicineId)
Order 1─0..1 Invoice              (duy nhất theo OrderId)
Order 1─0..1 Shipment             (duy nhất theo OrderId)
StockMovement (MedicineId, OrderId?)      AuditLog (Actor, Action, Detail, At)
Order: duy nhất (CustomerId, IdempotencyKey)
Inventory: CHECK 0 ≤ QuantityReserved ≤ QuantityOnHand
```

## 7. Đối chiếu 5 yêu cầu của đề bài

| Yêu cầu | Đáp ứng ở đâu | Cách demo |
|---|---|---|
| **Cấu trúc mã nguồn khớp kiến trúc, chia module/layer rõ** | Các thư mục ở mục 6; DI đăng ký trong `Program.cs`; Controller chỉ gọi interface `I...Service` | Mở Solution Explorer, chỉ từng lớp, lấy `CartController → IOrderService → OrderService → InventoryService` làm ví dụ |
| **1. Nghiệp vụ cốt lõi** | Tra cứu → giỏ → đặt hàng + giữ tồn → dược sĩ duyệt/từ chối → hóa đơn COD → gán shipper → nhận hàng (xuất kho) → giao (thu COD) | Kịch bản mục 8 |
| **2. Quản lý dữ liệu cơ bản** | `Manage`: thêm/sửa/xóa thuốc, thêm danh mục, nhập kho, bật/tắt bán; tìm kiếm + lọc danh mục ở `Shop` và `Manage`; lọc đơn theo trạng thái; thống kê ở `Admin/Index`; lọc nhật ký | Đăng nhập `staff@opms.test`, thêm thuốc → sửa giá → tìm kiếm → nhập kho → xóa |
| **3. Giải pháp kỹ thuật cho NFR** | (a) Chống bán vượt tồn: UPDATE có điều kiện trong transaction. (b) Phân quyền RBAC 5 vai trò ở server. (c) Chống CSRF. (d) Idempotency. (e) Audit log cùng giao dịch. (f) Khóa tài khoản sau 5 lần sai mật khẩu | Trang **Admin > Thử tranh chấp**: 50 request đồng thời, tồn 10, đúng 10 đơn thành công |
| **3'. Kiểm tra đầu vào, xử lý lỗi, phản hồi người dùng** | Validation ở ViewModel (DataAnnotations) và lặp lại ở Service; `ServiceResult` + `ErrorCode`; thông báo `TempData`; trang lỗi `Shop/Error` | Nhập SĐT sai, số lượng 0, từ chối đơn không lý do, bấm duyệt hai lần |
| **4. CSDL / dữ liệu mẫu, mô hình dữ liệu** | `Models/` + `ApplicationDbContext` (khóa, chỉ mục duy nhất, CHECK) + `DemoSeeder` | pgAdmin: xem 10 bảng và sơ đồ ERD (chuột phải database > ERD For Database) |

## 8. Kịch bản trình diễn (khớp mục 3.1.2 của báo cáo)

1. **Khách vãng lai**: mở `/`, tìm "OTC mẫu A" (giá 25.000đ, khả dụng 10). Thuốc "Rx mẫu C" hiện nhãn *Bị chặn đặt mua trực tuyến*, không có nút thêm giỏ. Thử đăng nhập sai mật khẩu để thấy thông báo lỗi chung.
2. **Khách hàng** (`customer@opms.test`): thêm 1 OTC mẫu A vào giỏ, nhập thông tin nhận hàng, **Đặt hàng (COD)**. Đơn #1 ở trạng thái `PendingReview`. Bấm F5 trang kết quả hoặc gửi lại: không tạo đơn thứ hai (idempotency).
3. **Dược sĩ**: vào *Xử lý đơn*, **Duyệt** đơn #1 → `Approved`, hóa đơn COD `Unpaid`. Thử **Từ chối** đơn khác mà không nhập lý do để thấy kiểm tra đầu vào; bấm duyệt lại đơn đã duyệt để thấy lỗi `InvalidState`.
4. **Nhân viên kho**: vào *Thuốc & kho*: OTC mẫu A có Tồn thực 10 - Đã giữ 1 - Khả dụng 9. Ở *Xử lý đơn* chọn `shipper@opms.test` và **Phân công** → `Shipping`.
5. **Shipper**: **Nhận hàng tại kho** (tồn thực 9, đã giữ 0, xem lại ở *Biến động kho*), rồi **Giao thành công** → đơn `Delivered`, hóa đơn `Paid`.
6. **Admin**: *Thống kê* (số đơn, doanh thu COD), *Nhật ký* (các sự kiện Order.Created, Order.Approved, Shipment.Assigned, Shipment.Pickup, Shipment.Deliver), *Tài khoản* (gán thêm vai trò).
7. **Tranh chấp tồn kho**: Admin > *Thử tranh chấp*, 50 yêu cầu, tồn 10 → kỳ vọng 10 thành công, 40 báo hết hàng, khả dụng cuối bằng 0.
8. **Phân quyền**: đăng nhập khách hàng rồi gõ thẳng `/Admin` hoặc `/Manage` → trang 403; mở `/Orders/Details/1` bằng tài khoản khác → 404.

API JSON: `GET http://localhost:5003/api/medicines?q=OTC` (đọc công khai, không có API ghi).

## 9. Khi build/chạy bị lỗi

**9.1. Chỉ có Visual Studio 2022 / .NET 8.** Sửa `<TargetFramework>net10.0</TargetFramework>` thành `net8.0` trong cả hai file `.csproj`, và đổi `Version="10.*"` thành `Version="8.*"` cho các gói EF Core/Identity/Npgsql. Mã nguồn không dùng tính năng riêng của .NET 10.

**9.2. Lỗi gói NuGet "không tìm thấy phiên bản 10.*".** Mở **Manage NuGet Packages**, cài phiên bản ổn định mới nhất của `Npgsql.EntityFrameworkCore.PostgreSQL`, `Microsoft.EntityFrameworkCore.Design`, `Microsoft.EntityFrameworkCore.Tools`, `Microsoft.AspNetCore.Identity.EntityFrameworkCore`. Bốn gói phải **cùng số major** (cùng 8 hoặc cùng 10).

**9.3. Lỗi biên dịch khác.** Gửi mình nguyên văn nội dung cửa sổ *Error List* (mã lỗi CSxxxx + tên file + dòng), mình sửa tiếp.

**9.4. `password authentication failed`.** Sai mật khẩu trong User Secrets. **`database "opms" does not exist`** thì chạy lại `Update-Database`.

**9.5. Trang trắng/404 sau khi đổi mã.** Dừng ứng dụng (Shift+F5) và F5 lại.

**9.6. Sửa/xóa migration làm lại từ đầu (chỉ trên DB demo):** `Drop-Database` rồi xóa thư mục `Migrations`, chạy lại mục 4.

## 10. Chạy kiểm thử

- `EligibilityServiceTests`: chạy ngay, không cần CSDL (**Test > Run All Tests**).
- `OrderServiceIntegrationTests`: cần PostgreSQL thật. Tạo biến môi trường rồi **khởi động lại Visual Studio**:

```
OPMS_TEST_CONNECTION=Host=localhost;Port=5432;Database=opms_test;Username=postgres;Password=...
```

Tên database phải bắt đầu bằng `opms_test` (có chốt chặn) vì test **xóa và tạo lại** database đó. Không dùng database `opms`. Bốn ca: 50 yêu cầu đồng thời không bán vượt tồn, thuốc kê đơn bị chặn, trùng idempotency key, từ chối đơn hoàn tồn và chặn duyệt lặp. Nếu chưa đặt biến, các ca này trả về sớm và hiện là Passed nhưng chưa kiểm tra gì. Đừng báo cáo chúng là đã kiểm chứng.

## 11. Khác biệt so với báo cáo và giới hạn

Để báo cáo và demo khớp nhau khi bảo vệ, nên nói rõ các điểm sau:

- Báo cáo liệt kê 10 dịch vụ. Trong mã, `AccountService` do ASP.NET Core Identity đảm nhiệm; `ReviewService`, `InvoiceService`, `DeliveryService` đang là các phương thức trong `OrderService` vì chúng dùng chung một giao dịch. Nếu giảng viên yêu cầu tách, tách thành lớp riêng gọi chung `ApplicationDbContext` là việc cơ học.
- Kiểm duyệt dược sĩ lưu trên bảng `Orders` (`ReviewedBy`, `ReviewedAt`, `ReviewNote`), chưa có bảng `ReviewRecord` riêng như Bảng 2.4 của báo cáo. Báo cáo mục FR-08 cũng ghi nhận đúng điều này.
- Không dùng JWT (chỉ Cookie + Identity), đúng với phạm vi demo MVC trong báo cáo.
- Chạy HTTP trên localhost. Khi triển khai thật cần HTTPS, CSDL ít quyền, cấu hình bí mật an toàn.
- Chưa có phân trang toàn bộ danh mục, cache, đo P95, failover. Không được tuyên bố đạt NFR-01, NFR-03, NFR-04, NFR-09. Thời gian ở trang *Thử tranh chấp* là tổng thời gian cả lượt, không phải P95.
- Giao thất bại sau khi xuất kho chưa có quy trình hoàn kho vật lý tự động (giống mô tả trong báo cáo).
- Quy tắc "được bán online" là quy tắc trong phạm vi học phần, không phải bộ kiểm tra pháp lý dược đầy đủ.
- Chưa có chức năng chỉnh sửa hồ sơ cá nhân (FR-01 một phần).

## 12. Gợi ý nâng cấp nếu còn thời gian

1. Thêm bảng `ReviewRecord` và trang lịch sử kiểm duyệt (đóng FR-08).
2. Tách `ReviewService`, `InvoiceService`, `DeliveryService` khỏi `OrderService`.
3. Dùng `Serilog` ghi log ra file, thêm `/health` có kiểm tra CSDL (gói `Microsoft.Extensions.Diagnostics.HealthChecks.EntityFrameworkCore`).
4. Đóng gói bằng `Dockerfile` + `docker-compose.yml` (web + PostgreSQL) đúng mục 2.7 của báo cáo.
5. Viết kịch bản k6 gọi `GET /api/medicines` để có số đo hiệu năng thật thay cho phép đo tổng thời gian.
