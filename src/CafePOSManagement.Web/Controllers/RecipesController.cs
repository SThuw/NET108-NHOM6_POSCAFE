using System.Globalization;
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Models.Entities;
using CafePOSManagement.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Controllers;

[Authorize(Policy = "ManagerOnly")]
public sealed class RecipesController(CafePosDbContext db) : Controller
{
    private static readonly IReadOnlyDictionary<string, StandardRecipeSuggestion> StandardRecipes =
        new Dictionary<string, StandardRecipeSuggestion>(StringComparer.OrdinalIgnoreCase)
        {
            ["p1"] = new("p1", "Cà phê sữa đá", [
                new("Bột cà phê phin", "25 g"),
                new("Sữa đặc", "35 ml")
            ]),
            ["p2"] = new("p2", "Cappuccino", [
                new("Cà phê hạt Espresso", "18 g"),
                new("Sữa tươi không đường", "120 ml"),
                new("Bột cacao", "2 g")
            ]),
            ["p3"] = new("p3", "Bánh Croissant bơ", [
                new("Bánh Croissant bơ", "1 cái")
            ], "Bánh nhập sẵn, bán theo cái (không tự sản xuất)."),
            ["p4"] = new("p4", "Americano nóng", [
                new("Cà phê hạt Espresso", "18 g")
            ], "Pha với 150 ml nước nóng."),
            ["p5"] = new("p5", "Bạc xỉu đá", [
                new("Bột cà phê phin", "20 g"),
                new("Sữa đặc", "35 ml"),
                new("Sữa tươi không đường", "60 ml")
            ]),
            ["p6"] = new("p6", "Sandwich nướng", [
                new("Bánh mì Sandwich", "2 lát"),
                new("Bơ lạt", "10 g"),
                new("Đường cát", "5 g")
            ]),
            ["p7"] = new("p7", "Cold Brew sữa tươi", [
                new("Bột cà phê Cold Brew", "12 g"),
                new("Sữa tươi không đường", "90 ml"),
                new("Sữa đặc", "15 ml")
            ]),
            ["p8"] = new("p8", "Trà chanh thanh mát", [
                new("Trà xanh hoa lài", "5 g"),
                new("Nước cốt chanh tươi", "25 ml"),
                new("Syrup đường", "35 ml")
            ]),
            ["p9"] = new("p9", "Latte kem sữa", [
                new("Cà phê hạt Espresso", "18 g"),
                new("Sữa tươi không đường", "150 ml"),
                new("Kem sữa/kem béo", "30 ml")
            ]),
            ["p10"] = new("p10", "Cà phê sữa mùa đông", [
                new("Bột cà phê phin", "25 g"),
                new("Sữa đặc", "30 ml"),
                new("Sữa tươi không đường", "40 ml")
            ]),
            ["p11"] = new("p11", "Cold Brew đá", [
                new("Bột cà phê Cold Brew", "15 g"),
                new("Syrup đường", "10 ml")
            ]),
            ["p12"] = new("p12", "Bánh quy bơ", [
                new("Bánh quy bơ", "1 gói")
            ], "1 gói gồm 3 cái (~ 45 g)."),
            ["p13"] = new("p13", "Cà phê bọt biển Whipped Coffee", [
                new("Cà phê hòa tan đen", "15 g"),
                new("Đường cát", "15 g"),
                new("Sữa tươi không đường", "180 ml")
            ]),
            ["p14"] = new("p14", "Cà phê phin Filter Coffee", [
                new("Bột cà phê phin", "25 g"),
                new("Đường cát", "10 g")
            ]),
            ["p15"] = new("p15", "Latte nghệ thuật", [
                new("Cà phê hạt Espresso", "18 g"),
                new("Sữa tươi không đường", "160 ml")
            ]),
            ["p16"] = new("p16", "Cold Brew cam sả", [
                new("Bột cà phê Cold Brew", "12 g"),
                new("Nước cốt cam tươi", "70 ml"),
                new("Syrup sả", "15 ml"),
                new("Syrup đường", "15 ml")
            ]),
            ["p17"] = new("p17", "Matcha Latte", [
                new("Bột Matcha", "3 g"),
                new("Sữa tươi không đường", "140 ml"),
                new("Sữa đặc", "15 ml")
            ]),
            ["p18"] = new("p18", "Matcha Freeze", [
                new("Bột Matcha", "5 g"),
                new("Sữa tươi không đường", "60 ml"),
                new("Sữa đặc", "30 ml"),
                new("Bột Frappe", "15 g"),
                new("Kem tươi/Macchiato", "30 ml")
            ]),
            ["p19"] = new("p19", "Cacao sữa", [
                new("Bột cacao nguyên chất", "15 g"),
                new("Sữa đặc", "30 ml"),
                new("Sữa tươi không đường", "50 ml"),
                new("Syrup đường", "10 ml")
            ]),
            ["p20"] = new("p20", "Trà sữa Oolong nướng", [
                new("Trà Oolong nướng", "6 g"),
                new("Bột kem béo", "25 g"),
                new("Sữa đặc", "15 ml"),
                new("Syrup đường", "10 ml")
            ]),
            ["p21"] = new("p21", "Hồng trà Macchiato", [
                new("Hồng trà", "6 g"),
                new("Syrup đường", "20 ml"),
                new("Kem Macchiato", "40 ml")
            ]),
            ["p22"] = new("p22", "Trà sữa lài", [
                new("Lục trà hương lài", "6 g"),
                new("Bột kem béo", "25 g"),
                new("Sữa đặc", "15 ml"),
                new("Syrup đường", "15 ml")
            ]),
            ["p23"] = new("p23", "Combo Bữa Sáng: Cafe Kem Trứng + Bánh Mì Chấm", [
                new("Bột cà phê phin", "20 g"),
                new("Sữa đặc", "20 ml"),
                new("Lòng đỏ trứng gà", "1 quả"),
                new("Đường cát", "10 g"),
                new("Bánh mì chấm", "1 cái")
            ]),
            ["p24"] = new("p24", "Combo Deal Hời: Bánh Cuộn Trà Xanh + Matcha Đá Xay", [
                new("Bánh cuộn trà xanh", "1 cái"),
                new("Bột Matcha", "5 g"),
                new("Sữa tươi", "60 ml"),
                new("Sữa đặc", "30 ml"),
                new("Bột Frappe", "15 g"),
                new("Kem tươi", "30 ml")
            ]),
            ["p25"] = new("p25", "Combo Deal Sốc: Trà Sữa Ô Lông + Bánh Croissant Trứng Muối", [
                new("Trà Oolong nướng", "6 g"),
                new("Bột kem béo", "25 g"),
                new("Sữa đặc", "15 ml"),
                new("Syrup đường", "10 ml"),
                new("Bánh Croissant trứng muối", "1 cái")
            ]),
            ["p26"] = new("p26", "Bánh Croissant trứng muối", [
                new("Bánh Croissant trứng muối", "1 cái")
            ], "Bánh nhập sẵn, bán theo cái."),
            ["p27"] = new("p27", "Bánh cuộn trà xanh", [
                new("Bánh cuộn trà xanh", "1 cái")
            ], "Bánh nhập sẵn, bán theo cái."),
            ["p28"] = new("p28", "Bánh su kem", [
                new("Bánh su kem", "1 hộp")
            ], "Bánh nhập sẵn, bán theo hộp."),
            ["p29"] = new("p29", "Bánh mì bơ tỏi", [
                new("Bánh mì bơ tỏi", "1 cái")
            ], "Bánh nhập sẵn, bán theo cái.")
        };

    [HttpGet]
    public async Task<IActionResult> Index(string? search, string? categoryId, string? status)
    {
        var normalizedStatus = status is "configured" or "missing" ? status : "all";
        var trimmedSearch = search?.Trim() ?? string.Empty;
        var selectedCategoryId = categoryId?.Trim() ?? string.Empty;

        var recipeStats = await db.ProductRecipes
            .AsNoTracking()
            .GroupBy(r => r.ProductId)
            .Select(g => new
            {
                ProductId = g.Key,
                Count = g.Count(),
                Cost = g.Sum(r => r.QuantityRequired * (r.Ingredient != null ? r.Ingredient.UnitPrice : 0m))
            })
            .ToDictionaryAsync(x => x.ProductId);

        var allProducts = await db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .OrderBy(p => p.Category != null ? p.Category.DisplayOrder : int.MaxValue)
            .ThenBy(p => p.Name)
            .Select(p => new
            {
                p.Id,
                p.Name,
                p.CategoryId,
                CategoryName = p.Category != null ? p.Category.Name : string.Empty,
                p.ImageUrl,
                p.Price,
                p.IsAvailable
            })
            .ToListAsync();

        var summaries = allProducts
            .Select(p =>
            {
                var stat = recipeStats.GetValueOrDefault(p.Id);
                return new RecipeProductSummaryItem(
                    p.Id,
                    p.Name,
                    p.CategoryId,
                    p.CategoryName,
                    p.ImageUrl,
                    p.Price,
                    p.IsAvailable,
                    stat?.Count ?? 0,
                    stat?.Cost ?? 0m);
            })
            .ToList();

        var totalProducts = summaries.Count;
        var configuredCount = summaries.Count(p => p.IngredientCount > 0);
        var missingCount = totalProducts - configuredCount;

        IEnumerable<RecipeProductSummaryItem> filtered = summaries;

        if (!string.IsNullOrEmpty(trimmedSearch))
        {
            filtered = filtered.Where(p =>
                p.ProductName.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase) ||
                p.ProductId.Contains(trimmedSearch, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrEmpty(selectedCategoryId))
        {
            filtered = filtered.Where(p => p.CategoryId == selectedCategoryId);
        }

        filtered = normalizedStatus switch
        {
            "configured" => filtered.Where(p => p.IngredientCount > 0),
            "missing" => filtered.Where(p => p.IngredientCount == 0),
            _ => filtered
        };

        var categories = await db.Categories
            .AsNoTracking()
            .OrderBy(c => c.DisplayOrder)
            .ThenBy(c => c.Name)
            .ToListAsync();

        return View(new RecipeIndexViewModel
        {
            Search = trimmedSearch,
            CategoryId = selectedCategoryId,
            Status = normalizedStatus,
            Categories = categories,
            Products = filtered.ToList(),
            TotalProducts = totalProducts,
            ConfiguredCount = configuredCount,
            MissingCount = missingCount
        });
    }

    [HttpGet]
    public async Task<IActionResult> Manage(string? productId)
    {
        if (string.IsNullOrWhiteSpace(productId))
            return NotFound();

        var product = await db.Products
            .AsNoTracking()
            .Include(p => p.Category)
            .FirstOrDefaultAsync(p => p.Id == productId);

        if (product is null)
            return NotFound();

        var recipeItems = await db.ProductRecipes
            .AsNoTracking()
            .Where(r => r.ProductId == product.Id)
            .Include(r => r.Ingredient)
            .OrderBy(r => r.Ingredient != null ? r.Ingredient.Name : string.Empty)
            .ToListAsync();

        var usedIngredientIds = recipeItems
            .Select(r => r.IngredientId)
            .ToHashSet(StringComparer.Ordinal);

        var activeIngredients = await db.Ingredients
            .AsNoTracking()
            .Where(i => i.IsActive)
            .OrderBy(i => i.Name)
            .Select(i => new RecipeIngredientOption(i.Id, i.Code, i.Name, i.Unit, i.StockQuantity))
            .ToListAsync();

        var availableIngredients = activeIngredients
            .Where(i => !usedIngredientIds.Contains(i.Id))
            .ToList();

        StandardRecipes.TryGetValue(product.Id, out var suggestion);

        var totalCost = recipeItems.Sum(r => r.QuantityRequired * (r.Ingredient?.UnitPrice ?? 0m));

        return View(new RecipeManageViewModel
        {
            Product = product,
            CategoryName = product.Category?.Name ?? string.Empty,
            Items = recipeItems,
            AvailableIngredients = availableIngredients,
            TotalActiveIngredients = activeIngredients.Count,
            StandardSuggestion = suggestion,
            TotalCost = totalCost
        });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> AddIngredient(AddRecipeIngredientInput input)
    {
        if (string.IsNullOrWhiteSpace(input.ProductId))
            return NotFound();

        var productExists = await db.Products.AsNoTracking().AnyAsync(p => p.Id == input.ProductId);
        if (!productExists)
            return NotFound();

        if (string.IsNullOrWhiteSpace(input.IngredientId))
        {
            TempData["RecipeError"] = "Vui lòng chọn nguyên liệu cần thêm.";
            return RedirectToAction(nameof(Manage), new { productId = input.ProductId });
        }

        var ingredient = await db.Ingredients
            .AsNoTracking()
            .FirstOrDefaultAsync(i => i.Id == input.IngredientId && i.IsActive);

        if (ingredient is null)
        {
            TempData["RecipeError"] = "Nguyên liệu không tồn tại hoặc đã ngừng sử dụng.";
            return RedirectToAction(nameof(Manage), new { productId = input.ProductId });
        }

        if (!TryParseQuantity(input.QuantityRequiredRaw, ingredient.Unit, out var quantity, out var qtyError))
        {
            TempData["RecipeError"] = qtyError;
            return RedirectToAction(nameof(Manage), new { productId = input.ProductId });
        }

        var isDuplicate = await db.ProductRecipes
            .AnyAsync(r => r.ProductId == input.ProductId && r.IngredientId == input.IngredientId);
        if (isDuplicate)
        {
            TempData["RecipeError"] = $"Nguyên liệu \"{ingredient.Name}\" đã có trong công thức của món này.";
            return RedirectToAction(nameof(Manage), new { productId = input.ProductId });
        }

        try
        {
            db.ProductRecipes.Add(new ProductRecipe
            {
                ProductId = input.ProductId,
                IngredientId = input.IngredientId,
                QuantityRequired = quantity
            });
            await db.SaveChangesAsync();
            TempData["RecipeNotice"] = $"Đã thêm \"{ingredient.Name}\" ({quantity:0.##} {ingredient.Unit}) vào công thức.";
        }
        catch (DbUpdateException)
        {
            TempData["RecipeError"] = $"Không thể thêm nguyên liệu \"{ingredient.Name}\". Nguyên liệu có thể đã tồn tại trong công thức.";
        }

        return RedirectToAction(nameof(Manage), new { productId = input.ProductId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> UpdateQuantity(int id, string productId, string quantityRequiredRaw, string? sizeLQuantityRaw = null, bool autoSizeL = true)
    {
        if (string.IsNullOrWhiteSpace(productId))
            return NotFound();

        var recipeItem = await db.ProductRecipes
            .Include(r => r.Ingredient)
            .FirstOrDefaultAsync(r => r.Id == id && r.ProductId == productId);

        if (recipeItem is null)
        {
            TempData["RecipeError"] = "Không tìm thấy dòng nguyên liệu cần cập nhật.";
            return RedirectToAction(nameof(Manage), new { productId });
        }

        var unit = recipeItem.Ingredient?.Unit ?? string.Empty;
        if (!TryParseQuantity(quantityRequiredRaw, unit, out var quantity, out var qtyError))
        {
            TempData["RecipeError"] = qtyError;
            return RedirectToAction(nameof(Manage), new { productId });
        }

        decimal? sizeLQty = null;
        if (!autoSizeL && !string.IsNullOrWhiteSpace(sizeLQuantityRaw))
        {
            if (!TryParseQuantity(sizeLQuantityRaw, unit, out var parsedL, out var qtyLError))
            {
                TempData["RecipeError"] = $"Size L: {qtyLError}";
                return RedirectToAction(nameof(Manage), new { productId });
            }
            sizeLQty = parsedL;
        }

        recipeItem.QuantityRequired = quantity;
        recipeItem.SizeLQuantityRequired = sizeLQty;
        await db.SaveChangesAsync();

        var ingredientName = recipeItem.Ingredient?.Name ?? recipeItem.IngredientId;
        var warnStock = (recipeItem.Ingredient is not null && quantity > recipeItem.Ingredient.StockQuantity)
            ? $" (Cảnh báo: vượt tồn kho hiện tại {recipeItem.Ingredient.StockQuantity:N0} {unit})"
            : string.Empty;
        var sizeLText = sizeLQty.HasValue ? $" | Size L: {sizeLQty.Value:0.##} {unit}" : " | Size L: tự động ×1.25";
        TempData["RecipeNotice"] = $"Đã cập nhật \"{ingredientName}\": Size M {quantity:0.##} {unit}{sizeLText}{warnStock}.".Trim();

        return RedirectToAction(nameof(Manage), new { productId });
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    public async Task<IActionResult> RemoveIngredient(int id, string productId)
    {
        if (string.IsNullOrWhiteSpace(productId))
            return NotFound();

        var recipeItem = await db.ProductRecipes
            .Include(r => r.Ingredient)
            .FirstOrDefaultAsync(r => r.Id == id && r.ProductId == productId);

        if (recipeItem is null)
        {
            TempData["RecipeError"] = "Không tìm thấy dòng nguyên liệu để xóa.";
            return RedirectToAction(nameof(Manage), new { productId });
        }

        var ingredientName = recipeItem.Ingredient?.Name ?? recipeItem.IngredientId;
        db.ProductRecipes.Remove(recipeItem);
        await db.SaveChangesAsync();

        TempData["RecipeNotice"] = $"Đã xóa nguyên liệu \"{ingredientName}\" khỏi công thức.";
        return RedirectToAction(nameof(Manage), new { productId });
    }

    private static readonly HashSet<string> DecimalAllowedUnits =
        new(StringComparer.OrdinalIgnoreCase) { "kg", "l", "lít", "lit" };

    private static bool TryParseQuantity(string? raw, string? unit, out decimal quantity, out string errorMessage)
    {
        quantity = 0m;
        var normalizedUnit = (unit ?? string.Empty).Trim();
        var allowDecimal = DecimalAllowedUnits.Contains(normalizedUnit);

        if (string.IsNullOrWhiteSpace(raw))
        {
            errorMessage = "Vui lòng nhập định lượng nguyên liệu.";
            return false;
        }

        var normalized = raw.Trim().Replace(" ", string.Empty).Replace(',', '.');
        if (!decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var parsed))
        {
            errorMessage = "Định lượng phải là số hợp lệ.";
            return false;
        }

        if (!allowDecimal)
        {
            if (decimal.Truncate(parsed) != parsed || parsed < 1m || parsed > 100000m)
            {
                var unitLabel = string.IsNullOrEmpty(normalizedUnit) ? "này" : $"\"{normalizedUnit}\"";
                errorMessage = $"Với đơn vị {unitLabel}, định lượng phải là số nguyên từ 1 đến 100.000.";
                return false;
            }

            quantity = parsed;
            errorMessage = string.Empty;
            return true;
        }

        var rounded = Math.Round(parsed, 2, MidpointRounding.AwayFromZero);
        if (rounded < 0.01m || rounded > 100000m)
        {
            errorMessage = $"Với đơn vị \"{normalizedUnit}\", định lượng phải từ 0,01 đến 100.000.";
            return false;
        }

        quantity = rounded;
        errorMessage = string.Empty;
        return true;
    }
}
