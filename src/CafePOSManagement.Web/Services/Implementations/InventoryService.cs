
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

        // Nếu đang nằm trong transaction của đơn hàng (VD: DbOrderService.Checkout),
        // thực thi trực tiếp trên transaction đó để đảm bảo tính nguyên tử.
        if (db.Database.CurrentTransaction is not null)
        {
            await DeductCoreAsync(orderId, userId, ct);
            return;
        }

        // Nếu gọi độc lập: dùng ExecutionStrategy + Serializable transaction
        // để tương thích EnableRetryOnFailure và ngăn hai lần gọi trừ kho đồng thời.
        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, ct);

            try
            {
                await DeductCoreAsync(orderId, userId, ct);
                await transaction.CommitAsync(ct);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                throw;
            }
        });
    }

    private async Task DeductCoreAsync(
        long orderId,
        string? userId,
        CancellationToken ct)
    {
        var order = await db.Orders
            .FromSqlInterpolated(
                $"SELECT * FROM [Orders] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {orderId}")
            .SingleOrDefaultAsync(ct);

        if (order == null)
            throw new InvalidOperationException(
                $"Không tìm thấy đơn hàng #{orderId}.");

        if (order.Status is "Hủy đơn" or "Đã hủy")
            throw new InvalidOperationException(
                $"Không thể trừ kho cho đơn hàng {order.OrderNumber} đã bị hủy.");

        var reason = $"Bán đơn {order.OrderNumber}";

        // Chống trừ kho lặp lại.
        var alreadyDeducted = await db.InventoryLogs
            .AnyAsync(x => x.Reason == reason, ct);

        if (alreadyDeducted)
            return;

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

        // Lấy công thức pha chế kèm đơn vị tính để áp dụng hệ số Size L (1.25x cho nguyên liệu pha chế).
        var recipes = await db.ProductRecipes
            .AsNoTracking()
            .Where(x => productIds.Contains(x.ProductId))
            .Select(x => new
            {
                x.ProductId,
                x.IngredientId,
                x.QuantityRequired,
                x.SizeLQuantityRequired,
                Unit = x.Ingredient != null ? x.Ingredient.Unit : string.Empty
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

        // Tổng hợp lượng nguyên liệu cần dùng (Size M = 1.0x, Size L = 1.25x cho g/ml).
        var requiredIngredients = new Dictionary<string, decimal>();
        var orderNote = order.Note ?? string.Empty;

        foreach (var item in orderItems)
        {
            var isSizeL = orderNote.Contains($"{item.ProductName} (Size L", StringComparison.OrdinalIgnoreCase);

            foreach (var recipe in recipes.Where(
                x => x.ProductId == item.ProductId))
            {
                var unitLower = recipe.Unit.Trim().ToLowerInvariant();
                var isCountUnit = unitLower is "cái" or "hộp" or "gói" or "cặp" or "quả" or "lát";
                var multiplier = (isSizeL && !isCountUnit) ? 1.25m : 1.0m;
                var perUnitQty = isSizeL
                    ? (recipe.SizeLQuantityRequired ?? Math.Round(recipe.QuantityRequired * multiplier, 0, MidpointRounding.AwayFromZero))
                    : recipe.QuantityRequired;

                var required = perUnitQty * item.Quantity;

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
    }

    public async Task AdjustIngredientsForUpdatedOrderAsync(
        long orderId,
        string? userId,
        CancellationToken ct = default)
    {
        if (orderId <= 0)
            throw new ArgumentException("Mã đơn hàng không hợp lệ.", nameof(orderId));

        if (db.Database.CurrentTransaction is not null)
        {
            await AdjustCoreAsync(orderId, userId, ct);
            return;
        }

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, ct);

            try
            {
                await AdjustCoreAsync(orderId, userId, ct);
                await transaction.CommitAsync(ct);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                throw;
            }
        });
    }

    private async Task AdjustCoreAsync(
        long orderId,
        string? userId,
        CancellationToken ct)
    {
        var order = await db.Orders
            .FromSqlInterpolated(
                $"SELECT * FROM [Orders] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {orderId}")
            .SingleOrDefaultAsync(ct);

        if (order == null)
            throw new InvalidOperationException($"Không tìm thấy đơn hàng #{orderId}.");

        if (order.Status is "Hủy đơn" or "Đã hủy")
            throw new InvalidOperationException(
                $"Không thể điều chỉnh kho cho đơn hàng {order.OrderNumber} đã bị hủy.");

        var deductReason = $"Bán đơn {order.OrderNumber}";
        var adjustReason = $"Điều chỉnh sửa đơn {order.OrderNumber}";

        // Tính lượng nguyên liệu ròng đã trừ trước đó cho đơn này.
        var previousDeducted = await db.InventoryLogs
            .AsNoTracking()
            .Where(x => x.Reason == deductReason || x.Reason == adjustReason)
            .GroupBy(x => x.IngredientId)
            .Select(g => new { IngredientId = g.Key, NetDeducted = g.Sum(x => -x.ChangeAmount) })
            .ToDictionaryAsync(x => x.IngredientId, x => x.NetDeducted, ct);

        // Nếu đơn chưa từng được trừ kho (ví dụ đơn cũ trước khi tích hợp kho) thì trừ như đơn mới.
        if (previousDeducted.Count == 0)
        {
            await DeductCoreAsync(orderId, userId, ct);
            return;
        }

        // Lấy chi tiết đơn hàng mới.
        var orderItems = await db.OrderItems
            .AsNoTracking()
            .Where(x => x.OrderId == orderId)
            .Select(x => new { x.ProductId, x.ProductName, x.Quantity })
            .ToListAsync(ct);

        if (orderItems.Count == 0)
            throw new InvalidOperationException("Đơn hàng không có sản phẩm.");

        var productIds = orderItems.Select(x => x.ProductId).Distinct().ToArray();

        var recipes = await db.ProductRecipes
            .AsNoTracking()
            .Where(x => productIds.Contains(x.ProductId))
            .Select(x => new { x.ProductId, x.IngredientId, x.QuantityRequired })
            .ToListAsync(ct);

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

        var requiredIngredients = new Dictionary<string, decimal>();
        foreach (var item in orderItems)
        {
            foreach (var recipe in recipes.Where(x => x.ProductId == item.ProductId))
            {
                var required = recipe.QuantityRequired * item.Quantity;
                if (required <= 0)
                    throw new InvalidOperationException("Định lượng nguyên liệu không hợp lệ.");

                requiredIngredients.TryGetValue(recipe.IngredientId, out var current);
                requiredIngredients[recipe.IngredientId] = current + required;
            }
        }

        var allIngredientIds = previousDeducted.Keys
            .Union(requiredIngredients.Keys)
            .Distinct()
            .OrderBy(id => id)
            .ToArray();

        var deltas = new Dictionary<string, decimal>();
        foreach (var ingredientId in allIngredientIds)
        {
            previousDeducted.TryGetValue(ingredientId, out var prev);
            requiredIngredients.TryGetValue(ingredientId, out var next);
            var delta = next - prev; // > 0: cần trừ thêm; < 0: cần hoàn lại
            if (delta != 0)
                deltas[ingredientId] = delta;
        }

        if (deltas.Count == 0)
            return;

        var deltaIds = deltas.Keys.ToArray();
        var ingredients = await db.Ingredients
            .AsNoTracking()
            .Where(x => deltaIds.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, ct);

        // Kiểm tra trước các nguyên liệu cần trừ thêm.
        foreach (var pair in deltas.Where(x => x.Value > 0))
        {
            if (!ingredients.TryGetValue(pair.Key, out var ingredient))
                throw new InvalidOperationException($"Không tìm thấy nguyên liệu {pair.Key}.");

            if (!ingredient.IsActive)
                throw new InvalidOperationException($"Nguyên liệu {ingredient.Name} đã ngừng hoạt động.");

            if (ingredient.StockQuantity < pair.Value)
            {
                throw new InvalidOperationException(
                    $"Không đủ {ingredient.Name}. " +
                    $"Tồn kho: {ingredient.StockQuantity} {ingredient.Unit}, " +
                    $"Cần thêm: {pair.Value} {ingredient.Unit}.");
            }
        }

        foreach (var pair in deltas.OrderBy(x => x.Key))
        {
            var ingredientId = pair.Key;
            var delta = pair.Value;
            var ingredient = ingredients.GetValueOrDefault(ingredientId);

            if (delta > 0)
            {
                var affectedRows = await db.Ingredients
                    .Where(x => x.Id == ingredientId && x.StockQuantity >= delta && x.IsActive)
                    .ExecuteUpdateAsync(setters =>
                        setters.SetProperty(x => x.StockQuantity, x => x.StockQuantity - delta), ct);

                if (affectedRows != 1)
                {
                    throw new InvalidOperationException(
                        $"Tồn kho nguyên liệu {ingredient?.Name ?? ingredientId} " +
                        "đã thay đổi hoặc không đủ để xuất thêm.");
                }
            }
            else
            {
                var restoreAmount = -delta;
                var affectedRows = await db.Ingredients
                    .Where(x => x.Id == ingredientId)
                    .ExecuteUpdateAsync(setters =>
                        setters.SetProperty(x => x.StockQuantity, x => x.StockQuantity + restoreAmount), ct);

                if (affectedRows != 1)
                {
                    throw new InvalidOperationException(
                        $"Không tìm thấy nguyên liệu {ingredient?.Name ?? ingredientId} để hoàn kho.");
                }
            }

            db.InventoryLogs.Add(new InventoryLog
            {
                IngredientId = ingredientId,
                ChangeAmount = -delta, // - khi trừ thêm, + khi hoàn lại
                Reason = adjustReason,
                CreatedByUserId = userId,
                CreatedAt = DateTimeOffset.UtcNow
            });
        }

        await db.SaveChangesAsync(ct);
    }

    public async Task RestoreIngredientsForCanceledOrderAsync(
        long orderId,
        string? userId,
        CancellationToken ct = default)
    {
        if (orderId <= 0)
            throw new ArgumentException("Mã đơn hàng không hợp lệ.", nameof(orderId));

        if (db.Database.CurrentTransaction is not null)
        {
            await RestoreCoreAsync(orderId, userId, ct);
            return;
        }

        var strategy = db.Database.CreateExecutionStrategy();
        await strategy.ExecuteAsync(async () =>
        {
            await using var transaction =
                await db.Database.BeginTransactionAsync(
                    IsolationLevel.Serializable, ct);

            try
            {
                await RestoreCoreAsync(orderId, userId, ct);
                await transaction.CommitAsync(ct);
            }
            catch
            {
                await transaction.RollbackAsync(CancellationToken.None);
                db.ChangeTracker.Clear();
                throw;
            }
        });
    }

    private async Task RestoreCoreAsync(
        long orderId,
        string? userId,
        CancellationToken ct)
    {
        var order = await db.Orders
            .FromSqlInterpolated(
                $"SELECT * FROM [Orders] WITH (UPDLOCK, HOLDLOCK) WHERE [Id] = {orderId}")
            .SingleOrDefaultAsync(ct);

        if (order == null)
            throw new InvalidOperationException($"Không tìm thấy đơn hàng #{orderId}.");

        var deductReason = $"Bán đơn {order.OrderNumber}";
        var adjustReason = $"Điều chỉnh sửa đơn {order.OrderNumber}";
        var restoreReason = $"Hoàn kho hủy đơn {order.OrderNumber}";

        // Chống hoàn kho lặp lại.
        if (await db.InventoryLogs.AnyAsync(x => x.Reason == restoreReason, ct))
            return;

        var deductedLogs = await db.InventoryLogs
            .AsNoTracking()
            .Where(x => x.Reason == deductReason || x.Reason == adjustReason)
            .GroupBy(x => x.IngredientId)
            .Select(g => new { IngredientId = g.Key, Amount = g.Sum(x => -x.ChangeAmount) })
            .Where(x => x.Amount > 0)
            .ToListAsync(ct);

        if (deductedLogs.Count == 0)
            return;

        foreach (var entry in deductedLogs.OrderBy(x => x.IngredientId))
        {
            var affected = await db.Ingredients
                .Where(x => x.Id == entry.IngredientId)
                .ExecuteUpdateAsync(setters =>
                    setters.SetProperty(
                        x => x.StockQuantity,
                        x => x.StockQuantity + entry.Amount), ct);

            if (affected == 1)
            {
                db.InventoryLogs.Add(new InventoryLog
                {
                    IngredientId = entry.IngredientId,
                    ChangeAmount = entry.Amount,
                    Reason = restoreReason,
                    CreatedByUserId = userId,
                    CreatedAt = DateTimeOffset.UtcNow
                });
            }
        }

        await db.SaveChangesAsync(ct);
    }
}
