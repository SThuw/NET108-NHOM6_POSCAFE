using System.ComponentModel.DataAnnotations;
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Models.Entities;
using CafePOSManagement.Web.Models.ViewModels;
using CafePOSManagement.Web.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Services.Implementations;

/// <summary>
/// Triển khai IOrderService dùng EF Core / SQL Server (Giai đoạn 4+).
/// - GetDiscountCodes / GetTaxRates đọc từ DB.
/// - Preview: tính tạm tính, không lưu.
/// - Checkout: dùng transaction + unique index trên RequestId để chống gửi trùng.
/// </summary>
public sealed class DbOrderService(
    CafePosDbContext db,
    IProductService products,
    TimeProvider clock,
    IInventoryService? inventoryService = null) : IOrderService
{
    private static readonly decimal[] TaxRates = [0, 5, 8, 10];

    public IReadOnlyList<DiscountCode> GetDiscountCodes()
        => db.Discounts
             .Where(d => d.IsActive)
             .OrderBy(d => d.Id)
             .AsNoTracking()
             .ToArray()
             .Select(d => new DiscountCode(d.Code, d.Name, d.DiscountPercent))
             .ToArray();

    public IReadOnlyList<decimal> GetTaxRates() => TaxRates;

    public string GetNextOrderNumber()
    {
        // Đọc số thứ tự lớn nhất hiện tại từ DB và cộng thêm 1 để ước tính.
        // Số chính thức được cấp trong Checkout (transaction). Đây chỉ là hiển thị dự kiến.
        var last = db.Orders
                     .OrderByDescending(o => o.Id)
                     .Select(o => o.OrderNumber)
                     .FirstOrDefault() ?? "#000";
        if (int.TryParse(last.TrimStart('#'), out var num))
            return $"#{num + 1:000}";
        return "#004";
    }

    public Order Preview(CheckoutOrderDto input)
    {
        Validate(input);
        return Calculate(input) with { OrderNumber = GetNextOrderNumber() };
    }

    public Order Checkout(CheckoutOrderDto input, string? createdByUserId = null)
    {
        Validate(input);

        // Kiểm tra idempotency trước khi mở transaction.
        var existing = db.Orders
            .Include(o => o.Items)
            .AsNoTracking()
            .FirstOrDefault(o => o.RequestId == input.RequestId);
        if (existing is not null)
            return existing;

        var order = Calculate(input) with { CreatedByUserId = createdByUserId };

        // Lấy DiscountId nếu có mã giảm giá (hỗ trợ mã hội viên Kiosk SALE5 / SALE15).
        int? discountId = null;
        if (!string.IsNullOrWhiteSpace(input.DiscountCode))
        {
            var code = input.DiscountCode.Trim();
            if (string.Equals(code, "SALE15", StringComparison.OrdinalIgnoreCase))
                code = "THANK15";

            discountId = db.Discounts
                .Where(d => d.Code == code && d.IsActive)
                .Select(d => (int?)d.Id)
                .FirstOrDefault();

            if (discountId is null && string.Equals(code, "SALE5", StringComparison.OrdinalIgnoreCase))
            {
                var sale5 = new Discount { Code = "SALE5", Name = "Giảm 5% (Thành viên mới)", DiscountPercent = 5, IsActive = true };
                db.Discounts.Add(sale5);
                db.SaveChanges();
                discountId = sale5.Id;
            }

            if (discountId is null)
                throw new ValidationException("Mã giảm giá không hợp lệ.");
        }

        // Tạo số thứ tự đơn trong transaction; sử dụng ExecutionStrategy vì DB có retry on failure.
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.Execute(() =>
        {
            var existingInRetry = db.Orders
                .Include(o => o.Items)
                .AsNoTracking()
                .FirstOrDefault(o => o.RequestId == input.RequestId);
            if (existingInRetry is not null)
                return existingInRetry;

            using var transaction = db.Database.BeginTransaction(
                System.Data.IsolationLevel.ReadCommitted);
            try
            {
                var lastNum = db.Orders
                    .OrderByDescending(o => o.Id)
                    .Select(o => o.OrderNumber)
                    .FirstOrDefault() ?? "#000";
                var seq = int.TryParse(lastNum.TrimStart('#'), out var n) ? n + 1 : 4;
                var orderNumber = $"#{seq:000}";

                var entity = order with
                {
                    OrderNumber = orderNumber,
                    DiscountId = discountId,
                    CreatedAt = clock.GetUtcNow()
                };

                db.Orders.Add(entity);
                db.SaveChanges();

                if (inventoryService is not null)
                {
                    try
                    {
                        inventoryService.DeductIngredientsForOrderAsync(entity.Id, createdByUserId)
                            .GetAwaiter()
                            .GetResult();
                    }
                    catch (InvalidOperationException ex)
                    {
                        throw new ValidationException(ex.Message);
                    }
                }

                transaction.Commit();
                return entity;
            }
            catch (DbUpdateException ex) when (IsUniqueConstraintViolation(ex))
            {
                transaction.Rollback();
                db.ChangeTracker.Clear();
                return db.Orders
                    .Include(o => o.Items)
                    .AsNoTracking()
                    .First(o => o.RequestId == input.RequestId);
            }
            catch
            {
                transaction.Rollback();
                db.ChangeTracker.Clear();
                throw;
            }
        });
    }

    public Order Update(long orderId, CheckoutOrderDto input)
    {
        Validate(input);
        var strategy = db.Database.CreateExecutionStrategy();
        return strategy.Execute(() =>
        {
            using var transaction = db.Database.BeginTransaction(System.Data.IsolationLevel.ReadCommitted);
            try
            {
                var order = db.Orders.Include(o => o.Items).FirstOrDefault(o => o.Id == orderId)
                    ?? throw new ValidationException("Không tìm thấy đơn hàng cần cập nhật.");

                // RequestId mới là khóa idempotency cho lần cập nhật. Nếu request được gửi lại,
                // đơn đích đã mang RequestId đó và trả lại kết quả hiện tại thay vì cập nhật lần nữa.
                if (order.RequestId == input.RequestId)
                {
                    transaction.Commit();
                    return db.Orders.Include(o => o.Items).AsNoTracking().First(o => o.Id == orderId);
                }
                if (db.Orders.Any(o => o.RequestId == input.RequestId))
                    throw new ValidationException("Mã yêu cầu đã được sử dụng cho một đơn hàng khác.");
                if (order.Status is "Đã hủy" or "Hủy đơn" or "Hoàn thành")
                    throw new ValidationException($"Không thể chỉnh sửa đơn hàng đang ở trạng thái \"{order.Status}\".");

                var calculated = Calculate(input);
                int? discountId = null;
                if (!string.IsNullOrWhiteSpace(input.DiscountCode))
                {
                    discountId = db.Discounts.Where(d => d.Code == input.DiscountCode && d.IsActive)
                        .Select(d => (int?)d.Id).FirstOrDefault()
                        ?? throw new ValidationException("Mã giảm giá không hợp lệ.");
                }

                db.OrderItems.RemoveRange(order.Items);
                db.Entry(order).CurrentValues.SetValues(new
                {
                    RequestId = input.RequestId,
                    OrderType = calculated.OrderType,
                    PaymentMethod = calculated.PaymentMethod,
                    DiscountId = discountId,
                    DiscountPercent = calculated.DiscountPercent,
                    TaxPercent = calculated.TaxPercent,
                    Note = calculated.Note,
                    Subtotal = calculated.Subtotal,
                    DiscountAmount = calculated.DiscountAmount,
                    TaxAmount = calculated.TaxAmount,
                    Total = calculated.Total
                });
                foreach (var item in calculated.Items)
                    db.OrderItems.Add(new OrderItem(item.ProductId, item.ProductName, item.UnitPrice, item.Quantity)
                    { OrderId = order.Id });

                db.SaveChanges();

                if (inventoryService is not null)
                {
                    try
                    {
                        inventoryService.AdjustIngredientsForUpdatedOrderAsync(order.Id, order.CreatedByUserId)
                            .GetAwaiter()
                            .GetResult();
                    }
                    catch (InvalidOperationException ex)
                    {
                        throw new ValidationException(ex.Message);
                    }
                }

                transaction.Commit();
                return db.Orders.Include(o => o.Items).AsNoTracking().First(o => o.Id == orderId);
            }
            catch
            {
                transaction.Rollback();
                db.ChangeTracker.Clear();
                throw;
            }
        });
    }

    // ── Nội bộ ──────────────────────────────────────────────────────────────

    private void Validate(CheckoutOrderDto input)
    {
        Validator.ValidateObject(input, new ValidationContext(input), true);
        foreach (var item in input.Items)
            Validator.ValidateObject(item, new ValidationContext(item), true);
        if (input.Items.Select(i => i.ProductId).Distinct().Count() != input.Items.Count)
            throw new ValidationException("Mỗi món chỉ được xuất hiện một dòng trong đơn.");
        if (!TaxRates.Contains(input.TaxPercent))
            throw new ValidationException("Mức VAT chưa được cấu hình.");
    }

    private Order Calculate(CheckoutOrderDto input)
    {
        var discountPercent = 0m;
        if (!string.IsNullOrWhiteSpace(input.DiscountCode))
        {
            var code = input.DiscountCode.Trim();
            if (string.Equals(code, "SALE15", StringComparison.OrdinalIgnoreCase))
                code = "THANK15";

            var discount = db.Discounts
                .AsNoTracking()
                .FirstOrDefault(d => d.Code == code && d.IsActive);

            if (discount is null && string.Equals(code, "SALE5", StringComparison.OrdinalIgnoreCase))
            {
                discountPercent = 5m;
            }
            else if (discount is null)
            {
                throw new ValidationException("Mã giảm giá không hợp lệ.");
            }
            else
            {
                discountPercent = discount.DiscountPercent;
            }
        }

        var catalog = products.GetProducts().ToDictionary(p => p.Id);
        var items = input.Items.Select(i =>
        {
            if (!catalog.TryGetValue(i.ProductId, out var p) || !p.IsAvailable)
                throw new ValidationException("Một món không tồn tại hoặc đã ngừng bán. Vui lòng làm mới thực đơn.");
            return new OrderItem(p.Id, p.Name, p.Price, i.Quantity);
        }).ToArray();

        var subtotal = items.Sum(i => i.LineTotal);
        var discountAmount = decimal.Round(subtotal * discountPercent / 100, 0, MidpointRounding.AwayFromZero);
        var tax = decimal.Round((subtotal - discountAmount) * input.TaxPercent / 100, 0, MidpointRounding.AwayFromZero);

        return new Order
        {
            RequestId = input.RequestId,
            OrderType = input.OrderType,
            PaymentMethod = input.PaymentMethod,
            DiscountPercent = discountPercent,
            TaxPercent = input.TaxPercent,
            Note = input.Note?.Trim() ?? "",
            Status = "Đang chuẩn bị",
            CreatedAt = clock.GetUtcNow(),
            Items = Array.AsReadOnly(items),
            Subtotal = subtotal,
            DiscountAmount = discountAmount,
            TaxAmount = tax,
            Total = subtotal - discountAmount + tax
        };
    }

    private static bool IsUniqueConstraintViolation(DbUpdateException ex)
    {
        // SQL Server error 2601 (unique index) hoặc 2627 (unique constraint).
        var inner = ex.InnerException?.Message ?? "";
        return inner.Contains("2601") || inner.Contains("2627")
               || inner.Contains("UNIQUE") || inner.Contains("IX_Orders_RequestId");
    }
}
