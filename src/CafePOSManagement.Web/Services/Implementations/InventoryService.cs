
using System.Data;
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Models.Entities;
using CafePOSManagement.Web.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Services.Implementations;

public sealed class InventoryService(CafePosDbContext db)
    : IInventoryService
{
    public async Task DeductIngredientsForOrderAsync(
        long orderId,
        string? userId,
        CancellationToken ct = default)
    {
        if (orderId <= 0)
            throw new ArgumentException("Mã đơn hàng không hợp lệ.", nameof(orderId));

        // Serializable + khóa dòng đơn hàng để ngăn hai lần gọi
        // cùng một đơn hàng đồng thời thực hiện trừ kho.
        await using var transaction =
            await db.Database.BeginTransactionAsync(
                IsolationLevel.Serializable, ct);

        try
        {
            var order = await db.Orders
                .FromSqlInterpolated(
                    $"SELECT * FROM [Orders] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {orderId}")
                .SingleOrDefaultAsync(ct);

            if (order == null)
                throw new InvalidOperationException(
                    $"Không tìm thấy đơn hàng #{orderId}.");

            if (order.Status == "Hủy đơn")
                throw new InvalidOperationException(
                    $"Không thể trừ kho cho đơn hàng {order.OrderNumber} đã bị hủy.");

            var reason = $"Bán đơn {order.OrderNumber}";

            // Chống trừ kho lặp lại.
            var alreadyDeducted = await db.InventoryLogs
                .AnyAsync(x => x.Reason == reason, ct);

            if (alreadyDeducted)
            {
                await transaction.CommitAsync(ct);
                return;
            }

            // Lấy chi tiết đơn hàng.
            var orderItems = await db.OrderItems
                .AsNoTracking()
                .Where(x => x.OrderId == orderId)
                .Select(x => new
                {
                    x.ProductId,
                    x.ProductName,
                    x.Quantity
                })
                .ToListAsync(ct);

            if (orderItems.Count == 0)
                throw new InvalidOperationException(
                    "Đơn hàng không có sản phẩm.");

            var productIds = orderItems
                .Select(x => x.ProductId)
                .Distinct()
                .ToArray();

            // Lấy công thức pha chế.
            var recipes = await db.ProductRecipes
                .AsNoTracking()
                .Where(x => productIds.Contains(x.ProductId))
                .Select(x => new
                {
                    x.ProductId,
                    x.IngredientId,
                    x.QuantityRequired
                })
                .ToListAsync(ct);

            // Bắt buộc mỗi sản phẩm trong đơn phải có công thức.
            var productsWithoutRecipe = orderItems
                .Where(x => !recipes.Any(r => r.ProductId == x.ProductId))
                .Select(x => x.ProductName)
                .Distinct()
                .ToList();

            if (productsWithoutRecipe.Count > 0)
            {
                throw new InvalidOperationException(
                    "Chưa cấu hình công thức cho: " +
                    string.Join(", ", productsWithoutRecipe));
            }

            // Tổng hợp lượng nguyên liệu cần dùng.
            var requiredIngredients = new Dictionary<string, decimal>();

            foreach (var item in orderItems)
            {
                foreach (var recipe in recipes.Where(
                    x => x.ProductId == item.ProductId))
                {
                    var required =
                        recipe.QuantityRequired * item.Quantity;

                    if (required <= 0)
                        throw new InvalidOperationException(
                            "Định lượng nguyên liệu không hợp lệ.");

                    requiredIngredients.TryGetValue(
                        recipe.IngredientId, out var current);

                    requiredIngredients[recipe.IngredientId] =
                        current + required;
                }
            }

            var ingredientIds = requiredIngredients.Keys
                .ToArray();

            var ingredients = await db.Ingredients
                .AsNoTracking()
                .Where(x => ingredientIds.Contains(x.Id))
                .ToDictionaryAsync(x => x.Id, ct);

            // Kiểm tra toàn bộ nguyên liệu trước khi cập nhật.
            foreach (var required in requiredIngredients)
            {
                if (!ingredients.TryGetValue(
                    required.Key, out var ingredient))
                {
                    throw new InvalidOperationException(
                        $"Không tìm thấy nguyên liệu {required.Key}.");
                }

                if (!ingredient.IsActive)
                {
                    throw new InvalidOperationException(
                        $"Nguyên liệu {ingredient.Name} đã ngừng hoạt động.");
                }

                if (ingredient.StockQuantity < required.Value)
                {
                    throw new InvalidOperationException(
                        $"Không đủ {ingredient.Name}. " +
                        $"Tồn kho: {ingredient.StockQuantity} {ingredient.Unit}, " +
                        $"Cần: {required.Value} {ingredient.Unit}.");
                }
            }

            // Trừ kho theo thứ tự ID để giảm nguy cơ deadlock
            // khi nhiều đơn hàng sử dụng chung nguyên liệu.
            foreach (var required in requiredIngredients.OrderBy(x => x.Key))
            {
                var ingredient = ingredients[required.Key];
                var amount = required.Value;

                // Điều kiện StockQuantity >= amount được kiểm tra
                // ngay trong câu UPDATE để không thể trừ âm.
                var affectedRows = await db.Ingredients
                    .Where(x =>
                        x.Id == ingredient.Id &&
                        x.StockQuantity >= amount &&
                        x.IsActive)
                    .ExecuteUpdateAsync(setters =>
                        setters.SetProperty(
                            x => x.StockQuantity,
                            x => x.StockQuantity - amount), ct);

                if (affectedRows != 1)
                {
                    throw new InvalidOperationException(
                        $"Tồn kho nguyên liệu {ingredient.Name} " +
                        "đã thay đổi hoặc không đủ để xuất kho.");
                }

                // Ghi lịch sử xuất kho.
                db.InventoryLogs.Add(new InventoryLog
                {
                    IngredientId = ingredient.Id,
                    ChangeAmount = -amount,
                    Reason = reason,
                    CreatedByUserId = userId,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }

            await db.SaveChangesAsync(ct);
            await transaction.CommitAsync(ct);
        }
        catch
        {
            await transaction.RollbackAsync(CancellationToken.None);
            throw;
        }
    }
}
