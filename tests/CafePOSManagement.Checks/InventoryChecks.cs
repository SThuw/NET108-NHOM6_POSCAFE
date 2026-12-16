
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Services.Interfaces;
using Microsoft.EntityFrameworkCore;

public static class InventoryChecks
{
    public static async Task RunAsync(
        CafePosDbContext db,
        IInventoryService service,
        long orderId)
    {
        Console.WriteLine("\n=== INVENTORY SERVICE CHECKS ===");

        void Check(bool condition, string name)
        {
            if (!condition)
                throw new Exception("FAIL: " + name);

            Console.WriteLine("PASS: " + name);
        }

        // Lấy đơn hàng kiểm thử.
        var order = await db.Orders
            .AsNoTracking()
            .FirstOrDefaultAsync(x => x.Id == orderId)
            ?? throw new Exception("Không tìm thấy đơn hàng kiểm thử.");

        var reason = $"Bán đơn {order.OrderNumber}";

        // Đơn hàng phải chưa từng bị trừ kho.
        if (await db.InventoryLogs.AnyAsync(x => x.Reason == reason))
            throw new Exception(
                "Đơn hàng đã được trừ kho. Hãy chọn một đơn kiểm thử mới.");

        var items = await db.OrderItems
            .AsNoTracking()
            .Where(x => x.OrderId == orderId)
            .ToListAsync();

        var productIds = items.Select(x => x.ProductId).Distinct().ToArray();

        var recipes = await db.ProductRecipes
            .AsNoTracking()
            .Where(x => productIds.Contains(x.ProductId))
            .ToListAsync();

        // Tính lượng nguyên liệu dự kiến.
        var expected = new Dictionary<string, decimal>();

        foreach (var item in items)
        {
            foreach (var recipe in recipes.Where(
                x => x.ProductId == item.ProductId))
            {
                expected.TryGetValue(recipe.IngredientId, out var current);

                expected[recipe.IngredientId] =
                    current + recipe.QuantityRequired * item.Quantity;
            }
        }

        if (expected.Count == 0)
            throw new Exception("Đơn hàng chưa có công thức pha chế.");

        var before = await db.Ingredients
            .AsNoTracking()
            .Where(x => expected.Keys.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.StockQuantity);

        foreach (var pair in expected)
        {
            if (!before.ContainsKey(pair.Key))
                throw new Exception("Thiếu dữ liệu nguyên liệu.");

            if (before[pair.Key] < pair.Value)
                throw new Exception("Tồn kho không đủ cho đơn kiểm thử.");
        }

        // TEST 1: Trừ kho lần đầu.
        await service.DeductIngredientsForOrderAsync(
            orderId, null);

        var afterFirst = await db.Ingredients
            .AsNoTracking()
            .Where(x => expected.Keys.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.StockQuantity);

        foreach (var pair in expected)
        {
            Check(
                afterFirst[pair.Key] == before[pair.Key] - pair.Value,
                $"Trừ đúng số lượng nguyên liệu {pair.Key}");
        }

        var logsAfterFirst = await db.InventoryLogs
            .AsNoTracking()
            .Where(x => x.Reason == reason)
            .ToListAsync();

        Check(
            logsAfterFirst.Count == expected.Count,
            "Mỗi nguyên liệu có một lịch sử xuất kho");

        Check(
            logsAfterFirst.All(x => x.ChangeAmount < 0),
            "Lịch sử xuất kho có ChangeAmount âm");

        // TEST 2: Gọi lại cùng một đơn hàng.
        await service.DeductIngredientsForOrderAsync(
            orderId, null);

        var afterSecond = await db.Ingredients
            .AsNoTracking()
            .Where(x => expected.Keys.Contains(x.Id))
            .ToDictionaryAsync(x => x.Id, x => x.StockQuantity);

        var logsAfterSecond = await db.InventoryLogs
            .AsNoTracking()
            .CountAsync(x => x.Reason == reason);

        foreach (var pair in expected)
        {
            Check(
                afterSecond[pair.Key] == afterFirst[pair.Key],
                $"Không trừ kho lần hai: {pair.Key}");
        }

        Check(
            logsAfterSecond == logsAfterFirst.Count,
            "Không ghi lịch sử xuất kho trùng");

        Console.WriteLine("=== ALL INVENTORY CHECKS PASSED ===");
    }

    public static async Task RunSelfContainedAsync(
        CafePosDbContext db,
        IInventoryService service)
    {
        var suffix = Guid.NewGuid().ToString("N")[..6];
        var ingId = $"test-ing-{suffix}";
        var prodId = $"test-prod-{suffix}";
        long? okOrderId = null;
        long? lowStockOrderId = null;
        long? cancelOrderId = null;

        try
        {
            var category = await db.Categories.AsNoTracking().FirstOrDefaultAsync()
                ?? throw new Exception("DB chưa có dữ liệu Categories.");

            db.Ingredients.Add(new CafePOSManagement.Web.Models.Entities.Ingredient
            {
                Id = ingId,
                Code = $"TST-{suffix}",
                Name = $"Nguyên liệu test {suffix}",
                Unit = "g",
                StockQuantity = 100,
                MinThreshold = 10,
                IsActive = true
            });

            db.Products.Add(new CafePOSManagement.Web.Models.Entities.Product(
                prodId,
                $"Món test {suffix}",
                category.Id,
                null,
                30000,
                "/images/product-fallback.svg",
                true));

            db.ProductRecipes.Add(new CafePOSManagement.Web.Models.Entities.ProductRecipe
            {
                ProductId = prodId,
                IngredientId = ingId,
                QuantityRequired = 20
            });

            var okOrder = new CafePOSManagement.Web.Models.Entities.Order
            {
                RequestId = Guid.NewGuid(),
                OrderNumber = $"#T1{suffix}",
                OrderType = "pickup",
                PaymentMethod = "cash",
                Status = "Hoàn thành",
                Subtotal = 60000,
                Total = 60000,
                Items =
                [
                    new CafePOSManagement.Web.Models.Entities.OrderItem(prodId, $"Món test {suffix}", 30000, 2)
                ]
            };
            db.Orders.Add(okOrder);
            await db.SaveChangesAsync();
            okOrderId = okOrder.Id;

            await RunAsync(db, service, okOrder.Id);

            // Kiểm tra thiếu tồn kho phải báo lỗi và không trừ kho
            var lowOrder = new CafePOSManagement.Web.Models.Entities.Order
            {
                RequestId = Guid.NewGuid(),
                OrderNumber = $"#T2{suffix}",
                OrderType = "pickup",
                PaymentMethod = "cash",
                Status = "Hoàn thành",
                Subtotal = 150000,
                Total = 150000,
                Items =
                [
                    new CafePOSManagement.Web.Models.Entities.OrderItem(prodId, $"Món test {suffix}", 30000, 5)
                ]
            };
            db.Orders.Add(lowOrder);
            await db.SaveChangesAsync();
            lowStockOrderId = lowOrder.Id;

            var threwLowStock = false;
            try
            {
                await service.DeductIngredientsForOrderAsync(lowOrder.Id, null);
            }
            catch (InvalidOperationException)
            {
                threwLowStock = true;
            }
            if (!threwLowStock)
                throw new Exception("FAIL: Thiếu tồn kho phải ném InvalidOperationException");
            Console.WriteLine("PASS: Chặn xuất kho khi thiếu tồn kho");

            var stockAfterFail = await db.Ingredients.AsNoTracking()
                .Where(x => x.Id == ingId)
                .Select(x => x.StockQuantity)
                .SingleAsync();
            if (stockAfterFail != 60)
                throw new Exception($"FAIL: Tồn kho bị thay đổi sau lỗi ({stockAfterFail})");
            Console.WriteLine("PASS: Rollback giữ nguyên tồn kho khi lỗi");

            // Kiểm tra đơn đã hủy phải báo lỗi
            var cancelOrder = new CafePOSManagement.Web.Models.Entities.Order
            {
                RequestId = Guid.NewGuid(),
                OrderNumber = $"#T3{suffix}",
                OrderType = "pickup",
                PaymentMethod = "cash",
                Status = "Hủy đơn",
                Subtotal = 30000,
                Total = 30000,
                Items =
                [
                    new CafePOSManagement.Web.Models.Entities.OrderItem(prodId, $"Món test {suffix}", 30000, 1)
                ]
            };
            db.Orders.Add(cancelOrder);
            await db.SaveChangesAsync();
            cancelOrderId = cancelOrder.Id;

            var threwCanceled = false;
            try
            {
                await service.DeductIngredientsForOrderAsync(cancelOrder.Id, null);
            }
            catch (InvalidOperationException)
            {
                threwCanceled = true;
            }
            if (!threwCanceled)
                throw new Exception("FAIL: Đơn đã hủy phải ném InvalidOperationException");
            Console.WriteLine("PASS: Chặn trừ kho cho đơn đã hủy");
        }
        finally
        {
            var orderIds = new[] { okOrderId, lowStockOrderId, cancelOrderId }
                .Where(x => x.HasValue)
                .Select(x => x!.Value)
                .ToArray();

            await db.InventoryLogs.Where(x => x.IngredientId == ingId).ExecuteDeleteAsync();
            if (orderIds.Length > 0)
                await db.Orders.Where(x => orderIds.Contains(x.Id)).ExecuteDeleteAsync();
            await db.ProductRecipes.Where(x => x.ProductId == prodId).ExecuteDeleteAsync();
            await db.Products.Where(x => x.Id == prodId).ExecuteDeleteAsync();
            await db.Ingredients.Where(x => x.Id == ingId).ExecuteDeleteAsync();
        }
    }
}
