using CafePOSManagement.Web.Models.Entities;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Data;

/// <summary>
/// Nạp danh mục nguyên liệu (giá sỉ thực tế tại Việt Nam) và công thức chuẩn 25 món.
/// Chạy idempotent khi khởi động ứng dụng để không ghi đè chỉnh sửa của quản lý.
/// </summary>
public static class InventorySeeder
{
    public static async Task SeedAsync(CafePosDbContext db, CancellationToken ct = default)
    {
        var now = DateTimeOffset.UtcNow;

        Ingredient[] defaultIngredients =
        [
            new() { Id = "ing_cf_phin", Code = "CF-PHIN", Name = "Bột cà phê phin", Unit = "g", StockQuantity = 5000m, MinThreshold = 500m, UnitPrice = 180m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_cf_esp", Code = "CF-ESP", Name = "Cà phê hạt Espresso", Unit = "g", StockQuantity = 5000m, MinThreshold = 500m, UnitPrice = 260m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_cf_cb", Code = "CF-CB", Name = "Bột cà phê Cold Brew", Unit = "g", StockQuantity = 3000m, MinThreshold = 300m, UnitPrice = 320m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_cf_ht", Code = "CF-HT", Name = "Cà phê hòa tan đen", Unit = "g", StockQuantity = 1500m, MinThreshold = 200m, UnitPrice = 240m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_sua_dac", Code = "SUA-DAC", Name = "Sữa đặc Ông Thọ", Unit = "ml", StockQuantity = 10000m, MinThreshold = 1000m, UnitPrice = 80m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_sua_tuoi", Code = "SUA-TUOI", Name = "Sữa tươi không đường Vinamilk", Unit = "ml", StockQuantity = 24000m, MinThreshold = 2000m, UnitPrice = 29m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_bot_cacao", Code = "BOT-CACAO", Name = "Bột cacao nguyên chất", Unit = "g", StockQuantity = 2000m, MinThreshold = 200m, UnitPrice = 175m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_bot_matcha", Code = "BOT-MATCHA", Name = "Bột Matcha Nhật Bản", Unit = "g", StockQuantity = 1000m, MinThreshold = 150m, UnitPrice = 420m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_bot_frappe", Code = "BOT-FRAPPE", Name = "Bột Frappe nền đá xay", Unit = "g", StockQuantity = 2000m, MinThreshold = 300m, UnitPrice = 110m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_bot_kembeo", Code = "BOT-KEMBEO", Name = "Bột kem béo Rich's", Unit = "g", StockQuantity = 3000m, MinThreshold = 400m, UnitPrice = 82m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_kem_macchiato", Code = "KEM-MAC", Name = "Kem béo / Macchiato Rich's", Unit = "ml", StockQuantity = 5000m, MinThreshold = 600m, UnitPrice = 58m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_tra_lai", Code = "TRA-LAI", Name = "Lục trà hương lài", Unit = "g", StockQuantity = 2000m, MinThreshold = 250m, UnitPrice = 110m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_tra_oolong", Code = "TRA-OOLONG", Name = "Trà Oolong nướng", Unit = "g", StockQuantity = 2000m, MinThreshold = 250m, UnitPrice = 195m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_hong_tra", Code = "HONG-TRA", Name = "Hồng trà", Unit = "g", StockQuantity = 2000m, MinThreshold = 250m, UnitPrice = 115m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_syrup_duong", Code = "SYR-DUONG", Name = "Syrup đường pha chế", Unit = "ml", StockQuantity = 5000m, MinThreshold = 500m, UnitPrice = 35m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_syrup_sa", Code = "SYR-SA", Name = "Syrup sả Golden Farm", Unit = "ml", StockQuantity = 2000m, MinThreshold = 300m, UnitPrice = 85m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_cot_chanh", Code = "COT-CHANH", Name = "Nước cốt chanh tươi", Unit = "ml", StockQuantity = 2000m, MinThreshold = 300m, UnitPrice = 60m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_cot_cam", Code = "COT-CAM", Name = "Nước cốt cam tươi", Unit = "ml", StockQuantity = 3000m, MinThreshold = 400m, UnitPrice = 48m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_duong_cat", Code = "DUONG-CAT", Name = "Đường cát trắng", Unit = "g", StockQuantity = 5000m, MinThreshold = 500m, UnitPrice = 24m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_bo_lat", Code = "BO-LAT", Name = "Bơ lạt Anchor", Unit = "g", StockQuantity = 1000m, MinThreshold = 150m, UnitPrice = 210m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_trung_ga", Code = "TRUNG-GA", Name = "Trứng gà tươi", Unit = "quả", StockQuantity = 120m, MinThreshold = 20m, UnitPrice = 3200m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_croissant", Code = "BANH-CROIS", Name = "Bánh Croissant bơ đông lạnh", Unit = "cái", StockQuantity = 60m, MinThreshold = 10m, UnitPrice = 11500m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_sandwich", Code = "BANH-SW", Name = "Bánh mì Sandwich lát", Unit = "lát", StockQuantity = 120m, MinThreshold = 20m, UnitPrice = 1500m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_banh_quy", Code = "BANH-QUY", Name = "Bánh quy bơ", Unit = "gói", StockQuantity = 80m, MinThreshold = 15m, UnitPrice = 9500m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_banh_mi_cham", Code = "BANH-CHAM", Name = "Bánh mì chấm", Unit = "cái", StockQuantity = 80m, MinThreshold = 15m, UnitPrice = 4000m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_banh_cuon_tx", Code = "BANH-CUON", Name = "Bánh cuộn trà xanh", Unit = "cái", StockQuantity = 50m, MinThreshold = 10m, UnitPrice = 12000m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_croissant_tm", Code = "BANH-CRTM", Name = "Bánh Croissant trứng muối", Unit = "cái", StockQuantity = 50m, MinThreshold = 10m, UnitPrice = 15000m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_banh_su_kem", Code = "BANH-SUKEM", Name = "Bánh su kem", Unit = "hộp", StockQuantity = 50m, MinThreshold = 10m, UnitPrice = 10000m, IsActive = true, CreatedAt = now },
            new() { Id = "ing_banh_mi_bo_toi", Code = "BANH-BOTOI", Name = "Bánh mì bơ tỏi", Unit = "cái", StockQuantity = 40m, MinThreshold = 10m, UnitPrice = 12000m, IsActive = true, CreatedAt = now }
        ];

        var existingIngredients = await db.Ingredients.ToListAsync(ct);
        var byId = existingIngredients.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);
        var byCode = existingIngredients.ToDictionary(i => i.Code, StringComparer.OrdinalIgnoreCase);

        foreach (var item in defaultIngredients)
        {
            if (byId.TryGetValue(item.Id, out var foundById))
            {
                if (foundById.UnitPrice <= 0)
                    foundById.UnitPrice = item.UnitPrice;
                if (string.Equals(foundById.Code, "TRUNG-GA", StringComparison.OrdinalIgnoreCase) && foundById.Unit == "cái")
                    foundById.Unit = "quả";
                continue;
            }

            if (byCode.TryGetValue(item.Code, out var foundByCode))
            {
                if (foundByCode.UnitPrice <= 0)
                    foundByCode.UnitPrice = item.UnitPrice;
                if (string.Equals(foundByCode.Code, "TRUNG-GA", StringComparison.OrdinalIgnoreCase) && foundByCode.Unit == "cái")
                    foundByCode.Unit = "quả";
                continue;
            }

            db.Ingredients.Add(item);
        }

        await db.SaveChangesAsync(ct);

        // Nạp lại map Code -> Id để gắn công thức an toàn kể cả khi mã nguyên liệu đã được tạo từ trước
        var ingredientIdByCode = await db.Ingredients
            .AsNoTracking()
            .ToDictionaryAsync(i => i.Code, i => i.Id, StringComparer.OrdinalIgnoreCase, ct);

        var existingProductIds = (await db.Products
            .AsNoTracking()
            .Select(p => p.Id)
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var configuredProductIds = (await db.ProductRecipes
            .AsNoTracking()
            .Select(r => r.ProductId)
            .Distinct()
            .ToListAsync(ct))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        (string ProductId, (string IngredientCode, decimal Qty)[] Items)[] standardRecipes =
        [
            ("p1",  [("CF-PHIN", 25m), ("SUA-DAC", 35m)]),
            ("p2",  [("CF-ESP", 18m), ("SUA-TUOI", 120m), ("BOT-CACAO", 2m)]),
            ("p3",  [("BANH-CROIS", 1m)]),
            ("p4",  [("CF-ESP", 18m)]),
            ("p5",  [("CF-PHIN", 20m), ("SUA-DAC", 35m), ("SUA-TUOI", 60m)]),
            ("p6",  [("BANH-SW", 2m), ("BO-LAT", 10m), ("DUONG-CAT", 5m)]),
            ("p7",  [("CF-CB", 12m), ("SUA-TUOI", 90m), ("SUA-DAC", 15m)]),
            ("p8",  [("TRA-LAI", 5m), ("COT-CHANH", 25m), ("SYR-DUONG", 35m)]),
            ("p9",  [("CF-ESP", 18m), ("SUA-TUOI", 150m), ("KEM-MAC", 30m)]),
            ("p10", [("CF-PHIN", 25m), ("SUA-DAC", 30m), ("SUA-TUOI", 40m)]),
            ("p11", [("CF-CB", 15m), ("SYR-DUONG", 10m)]),
            ("p12", [("BANH-QUY", 1m)]),
            ("p13", [("CF-HT", 15m), ("DUONG-CAT", 15m), ("SUA-TUOI", 180m)]),
            ("p14", [("CF-PHIN", 25m), ("DUONG-CAT", 10m)]),
            ("p15", [("CF-ESP", 18m), ("SUA-TUOI", 160m)]),
            ("p16", [("CF-CB", 12m), ("COT-CAM", 70m), ("SYR-SA", 15m), ("SYR-DUONG", 15m)]),
            ("p17", [("BOT-MATCHA", 3m), ("SUA-TUOI", 140m), ("SUA-DAC", 15m)]),
            ("p18", [("BOT-MATCHA", 5m), ("SUA-TUOI", 60m), ("SUA-DAC", 30m), ("BOT-FRAPPE", 15m), ("KEM-MAC", 30m)]),
            ("p19", [("BOT-CACAO", 15m), ("SUA-DAC", 30m), ("SUA-TUOI", 50m), ("SYR-DUONG", 10m)]),
            ("p20", [("TRA-OOLONG", 6m), ("BOT-KEMBEO", 25m), ("SUA-DAC", 15m), ("SYR-DUONG", 10m)]),
            ("p21", [("HONG-TRA", 6m), ("SYR-DUONG", 20m), ("KEM-MAC", 40m)]),
            ("p22", [("TRA-LAI", 6m), ("BOT-KEMBEO", 25m), ("SUA-DAC", 15m), ("SYR-DUONG", 15m)]),
            ("p23", [("CF-PHIN", 20m), ("SUA-DAC", 20m), ("TRUNG-GA", 1m), ("DUONG-CAT", 10m), ("BANH-CHAM", 1m)]),
            ("p24", [("BANH-CUON", 1m), ("BOT-MATCHA", 5m), ("SUA-TUOI", 60m), ("SUA-DAC", 30m), ("BOT-FRAPPE", 15m), ("KEM-MAC", 30m)]),
            ("p25", [("TRA-OOLONG", 6m), ("BOT-KEMBEO", 25m), ("SUA-DAC", 15m), ("SYR-DUONG", 10m), ("BANH-CRTM", 1m)]),
            ("p26", [("BANH-CRTM", 1m)]),
            ("p27", [("BANH-CUON", 1m)]),
            ("p28", [("BANH-SUKEM", 1m)]),
            ("p29", [("BANH-BOTOI", 1m)])
        ];

        var addedRecipe = false;
        foreach (var (productId, items) in standardRecipes)
        {
            if (!existingProductIds.Contains(productId) || configuredProductIds.Contains(productId))
                continue;

            foreach (var (code, qty) in items)
            {
                if (!ingredientIdByCode.TryGetValue(code, out var ingredientId))
                    continue;

                db.ProductRecipes.Add(new ProductRecipe
                {
                    ProductId = productId,
                    IngredientId = ingredientId,
                    QuantityRequired = qty
                });
                addedRecipe = true;
            }
        }

        if (addedRecipe)
            await db.SaveChangesAsync(ct);
    }
}
