# PHÂN CÔNG TRIỂN KHAI MODULE QUẢN LÝ NGUYÊN VẬT LIỆU & CÔNG THỨC (NHÓM 6)

Tài liệu này giúp cả 5 thành viên **Nhóm 6** làm việc song song trên GitHub mà **không bị xung đột code (Merge Conflict)** và đảm bảo đồng nhất dữ liệu.

---

## 1. NGUYÊN TẮC VÀNG ĐỂ KHÔNG BỊ LỖI GIT

1. **Trước khi bắt đầu code:** Luôn kéo code mới nhất từ `main` (đã có sẵn 3 bảng `Ingredients`, `ProductRecipes`, `InventoryLogs` và Migration `AddIngredientsAndRecipes`):
   ```bash
   git checkout main
   git pull origin main
   ```
2. **Mỗi bạn tạo 1 nhánh riêng theo tên mình** (không code trực tiếp lên `main`):
   - Kha: `git checkout -b feat/kha-ingredients`
   - Đức: `git checkout -b feat/duc-recipes`
   - Nguyễn: `git checkout -b feat/nguyen-inventory-report`
   - Tâm: `git checkout -b feat/tam-inventory-service`
3. **TUYỆT ĐỐI KHÔNG SỬA CÁC FILE DÙNG CHUNG SAU** (Nhóm trưởng sẽ ghép ở bước cuối):
   - `Data/CafePosDbContext.cs`
   - `Data/Migrations/*` (không tự chạy `Add-Migration` thêm!)
   - `Program.cs`
   - `Views/Shared/_Layout.cshtml`
4. **Kiểm tra trước khi push:** Chạy `dotnet build` đảm bảo `0 Error(s)` rồi mới `git push origin <ten-nhanh>`.

---

## 2. CẤU TRÚC 3 BẢNG DỮ LIỆU ĐÃ TẠO SẴN (DÙNG CHUNG)

1. **`Ingredients` (`Models/Entities/Ingredient.cs`):**
   - `Id` (`string`, khóa chính, vd `"ing1"` hoặc `Guid.NewGuid().ToString("N")[..8]`)
   - `Code` (`string`, duy nhất, vd `"CF-HAT"`, `"SUA-DAC"`)
   - `Name` (`string`, tên nguyên liệu)
   - `Unit` (`string`, đơn vị tính: `g`, `ml`, `cái`, `kg`...)
   - `StockQuantity` (`decimal`, tồn kho hiện tại `>= 0`)
   - `MinThreshold` (`decimal`, ngưỡng cảnh báo sắp hết `>= 0`)
   - `IsActive` (`bool`)
   - `CreatedAt` (`DateTimeOffset`)

2. **`ProductRecipes` (`Models/Entities/ProductRecipe.cs`):**
   - `Id` (`int`, tự tăng)
   - `ProductId` (`string`, FK -> `Products.Id`)
   - `IngredientId` (`string`, FK -> `Ingredients.Id`)
   - `QuantityRequired` (`decimal`, định lượng cần cho **1 đơn vị sản phẩm**, `> 0`)
   - *(Ràng buộc: 1 món không được gắn trùng 1 nguyên liệu 2 lần).*

3. **`InventoryLogs` (`Models/Entities/InventoryLog.cs`):**
   - `Id` (`long`, tự tăng)
   - `IngredientId` (`string`, FK -> `Ingredients.Id`)
   - `ChangeAmount` (`decimal`, `+` khi nhập kho, `-` khi xuất/trừ kho)
   - `Reason` (`string`, vd: `"Nhập kho"`, `"Bán đơn #005"`, `"Kiểm kê"`)
   - `CreatedByUserId` (`string?`, Id nhân viên/quản lý thao tác)
   - `CreatedAt` (`DateTimeOffset`)

---

## 3. PHÂN CÔNG CHI TIẾT TỪNG THÀNH VIÊN

### 1) Trần Thị Tuyết Kha (`TB02214`) — Quản lý Nguyên vật liệu
- **Nhánh:** `feat/kha-ingredients`
- **File được tạo/sửa:**
  - `Controllers/IngredientsController.cs`
  - `Views/Ingredients/Index.cshtml`
  - `Views/Ingredients/Create.cshtml`
  - `Views/Ingredients/Edit.cshtml`
- **Yêu cầu chức năng:**
  - Gắn `[Authorize(Policy = "ManagerOnly")]` cho `IngredientsController`.
  - Trang `Index`: Hiển thị danh sách nguyên liệu; **tô cảnh báo màu đỏ/vàng** nếu `StockQuantity <= MinThreshold`; có nút **Nhập kho nhanh** (cộng thêm `StockQuantity` và ghi 1 dòng vào `InventoryLogs` với `ChangeAmount > 0`).
  - `Create` / `Edit`: Kiểm tra trùng `Code`, `StockQuantity >= 0`, `MinThreshold >= 0`.

### 2) Ninh Văn Đức (`TB02291`) — Quản lý Công thức pha chế
- **Nhánh:** `feat/duc-recipes`
- **File được tạo/sửa:**
  - `Controllers/RecipesController.cs`
  - `Views/Recipes/Index.cshtml`
  - `Views/Recipes/Manage.cshtml`
- **Yêu cầu chức năng:**
  - Gắn `[Authorize(Policy = "ManagerOnly")]` cho `RecipesController`.
  - Trang `Index`: Liệt kê danh sách sản phẩm (`Products`) kèm số lượng nguyên liệu đã cấu hình công thức.
  - Trang `Manage(string productId)`: Cho phép chọn nguyên liệu từ `Ingredients`, nhập `QuantityRequired > 0` để thêm vào công thức của món đó, hoặc xóa nguyên liệu khỏi công thức. Chặn lỗi nếu thêm trùng nguyên liệu đã có trong công thức của món.

### 3) Nguyễn Trí Nguyễn (`TB02277`) — Báo cáo & Lịch sử Tồn kho
- **Nhánh:** `feat/nguyen-inventory-report`
- **File được tạo/sửa:**
  - `Controllers/InventoryReportController.cs`
  - `Views/InventoryReport/Index.cshtml`
- **Yêu cầu chức năng:**
  - Gắn `[Authorize(Policy = "ManagerOnly")]` cho `InventoryReportController`.
  - Hiển thị thẻ tổng quan: Tổng số nguyên liệu, số nguyên liệu đang dưới ngưỡng cảnh báo (`StockQuantity <= MinThreshold`).
  - Hiển thị bảng lịch sử biến động kho từ `InventoryLogs` (Join với `Ingredients` để hiện tên & đơn vị tính), sắp xếp mới nhất lên đầu, có bộ lọc theo nguyên liệu hoặc khoảng ngày.

### 4) Nguyễn Lâm Chí Tâm (`TB02234`) — Service Trừ kho tự động & Kiểm thử
- **Nhánh:** `feat/tam-inventory-service`
- **File được tạo/sửa:**
  - `Services/Interfaces/IInventoryService.cs`
  - `Services/Implementations/InventoryService.cs`
  - `tests/CafePOSManagement.Checks/InventoryChecks.cs`
- **Yêu cầu chức năng:**
  - Viết hàm `Task DeductIngredientsForOrderAsync(long orderId, string? userId, CancellationToken ct = default)` (hoặc nhận danh sách `(ProductId, Quantity)`):
    - Đọc `ProductRecipes` của từng món trong đơn.
    - Trừ `StockQuantity` trong bảng `Ingredients` (không để âm dưới 0 hoặc báo lỗi nếu thiếu tùy cấu hình).
    - Ghi lịch sử vào `InventoryLogs` (`ChangeAmount = -(QuantityRequired * Quantity)`, `Reason = "Bán đơn #..."`).
  - Viết các ca kiểm thử trong `InventoryChecks.cs` kiểm tra trừ kho chính xác theo công thức.

### 5) Nguyễn Kim Song Thư (`TB02272` - Nhóm trưởng) — Tích hợp cuối
- **Thực hiện sau khi 4 bạn đã push nhánh lên GitHub:**
  1. Merge lần lượt 4 nhánh vào `main`.
  2. Đăng ký `builder.Services.AddScoped<IInventoryService, InventoryService>();` trong `Program.cs`.
  3. Gọi `DeductIngredientsForOrderAsync` khi tạo đơn hàng thành công (Kiosk/POS).
  4. Thêm các nút điều hướng **Nguyên liệu**, **Công thức**, **Báo cáo kho** vào `Views/Shared/_Layout.cshtml` (hiển thị với quyền `Manager`).
  5. Chạy `dotnet build` và `dotnet run --project tests/CafePOSManagement.Checks` kiểm tra toàn hệ thống.
