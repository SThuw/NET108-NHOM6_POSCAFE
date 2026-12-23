using System.Globalization;
using System.Security.Claims;
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Models.Entities;
using CafePOSManagement.Web.Models.ViewModels;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Controllers;

[Authorize(Policy = "ManagerOnly")]
public sealed class IngredientsController(CafePosDbContext db) : Controller
{
    private const decimal MaximumQuantity = 100_000_000m;

    [HttpGet]
    public async Task<IActionResult> Index()
    {
        var ingredients = await db.Ingredients.AsNoTracking()
            .OrderByDescending(ingredient => ingredient.IsActive)
            .ThenBy(ingredient => ingredient.Name)
            .ToListAsync();

        var usedRows = await db.InventoryLogs
            .AsNoTracking()
            .Where(log =>
                log.ChangeAmount < 0 ||
                log.Reason.StartsWith("Hoàn kho hủy đơn ") ||
                log.Reason.StartsWith("Điều chỉnh sửa đơn "))
            .GroupBy(log => log.IngredientId)
            .Select(g => new { IngredientId = g.Key, Used = g.Sum(x => -x.ChangeAmount) })
            .ToListAsync();

        var usedByIngredient = usedRows
            .ToDictionary(x => x.IngredientId, x => Math.Max(0m, x.Used));

        var recipeCountByIngredient = await db.ProductRecipes
            .AsNoTracking()
            .GroupBy(r => r.IngredientId)
            .Select(g => new { IngredientId = g.Key, Count = g.Count() })
            .ToDictionaryAsync(x => x.IngredientId, x => x.Count);

        var rows = ingredients.Select(ing =>
        {
            var used = usedByIngredient.GetValueOrDefault(ing.Id, 0m);
            var recipeCount = recipeCountByIngredient.GetValueOrDefault(ing.Id, 0);
            var stockValue = ing.StockQuantity * ing.UnitPrice;
            return new IngredientRowViewModel(
                ing.Id,
                ing.Code,
                ing.Name,
                ing.Unit,
                used,
                ing.StockQuantity,
                ing.MinThreshold,
                ing.UnitPrice,
                stockValue,
                recipeCount,
                ing.IsActive);
        }).ToList();

        return View(new IngredientIndexViewModel
        {
            Items = rows,
            TotalCount = rows.Count,
            LowStockCount = rows.Count(r => r.IsActive && r.StockQuantity <= r.MinThreshold),
            TotalStockValue = rows.Sum(r => r.StockValue),
            TotalUsedCost = rows.Sum(r => r.UsedQuantity * r.UnitPrice)
        });
    }

    [HttpGet]
    public IActionResult Create() => View(new Ingredient());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Ingredient input)
    {
        Normalize(input);
        ValidateWholeNumbers(input);
        if (!ModelState.IsValid) return View(input);

        if (await db.Ingredients.AnyAsync(ingredient => ingredient.Code == input.Code))
        {
            ModelState.AddModelError(nameof(input.Code), "Mã nguyên liệu đã tồn tại.");
            return View(input);
        }

        db.Ingredients.Add(new Ingredient
        {
            Id = Guid.NewGuid().ToString("N"),
            Code = input.Code,
            Name = input.Name,
            Unit = input.Unit,
            StockQuantity = input.StockQuantity,
            MinThreshold = input.MinThreshold,
            UnitPrice = input.UnitPrice,
            IsActive = input.IsActive
        });

        try
        {
            await db.SaveChangesAsync();
            TempData["IngredientNotice"] = "Đã thêm nguyên liệu.";
            return RedirectToAction(nameof(Index));
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(nameof(input.Code), "Không thể lưu nguyên liệu. Kiểm tra mã trùng hoặc thử lại.");
            return View(input);
        }
    }

    [HttpGet]
    public async Task<IActionResult> Edit(string id)
    {
        var ingredient = await db.Ingredients.AsNoTracking()
            .FirstOrDefaultAsync(item => item.Id == id);
        return ingredient is null ? NotFound() : View(ingredient);
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Edit(string id, Ingredient input)
    {
        if (string.IsNullOrWhiteSpace(id)) return BadRequest();
        var ingredient = await db.Ingredients.FirstOrDefaultAsync(item => item.Id == id);
        if (ingredient is null) return NotFound();

        Normalize(input);
        ValidateWholeNumbers(input);
        if (!ModelState.IsValid) return View(input);

        if (await db.Ingredients.AnyAsync(item => item.Id != id && item.Code == input.Code))
        {
            ModelState.AddModelError(nameof(input.Code), "Mã nguyên liệu đã tồn tại.");
            return View(input);
        }

        ingredient.Code = input.Code;
        ingredient.Name = input.Name;
        ingredient.Unit = input.Unit;
        ingredient.StockQuantity = input.StockQuantity;
        ingredient.MinThreshold = input.MinThreshold;
        ingredient.UnitPrice = input.UnitPrice;
        ingredient.IsActive = input.IsActive;

        try
        {
            await db.SaveChangesAsync();
            TempData["IngredientNotice"] = "Đã cập nhật nguyên liệu.";
            return RedirectToAction(nameof(Index));
        }
        catch (DbUpdateException)
        {
            ModelState.AddModelError(nameof(input.Code), "Không thể cập nhật nguyên liệu. Kiểm tra mã trùng hoặc thử lại.");
            return View(input);
        }
    }

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> ReceiveStock(string id, string amount)
    {
        var ingredient = await db.Ingredients.FirstOrDefaultAsync(item => item.Id == id);
        if (ingredient is null) return NotFound();

        if (!TryParseDecimal(amount, out var parsedAmount) ||
            parsedAmount <= 0 ||
            decimal.Truncate(parsedAmount) != parsedAmount ||
            parsedAmount > MaximumQuantity - ingredient.StockQuantity)
        {
            TempData["IngredientError"] = "Số lượng nhập phải là số nguyên lớn hơn 0 và không vượt giới hạn tồn kho.";
            return RedirectToAction(nameof(Index));
        }

        ingredient.StockQuantity += parsedAmount;
        db.InventoryLogs.Add(new InventoryLog
        {
            IngredientId = ingredient.Id,
            ChangeAmount = parsedAmount,
            Reason = "Nhập kho",
            CreatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            CreatedAt = DateTimeOffset.UtcNow
        });

        await db.SaveChangesAsync();
        TempData["IngredientNotice"] = $"Đã nhập thêm {parsedAmount:N0} {ingredient.Unit} {ingredient.Name}.";
        return RedirectToAction(nameof(Index));
    }

    private static bool TryParseDecimal(string? raw, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(raw)) return false;
        var normalized = raw.Trim().Replace(" ", string.Empty).Replace(',', '.');
        return decimal.TryParse(normalized, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    private void ValidateWholeNumbers(Ingredient input)
    {
        if (decimal.Truncate(input.StockQuantity) != input.StockQuantity)
            ModelState.AddModelError(nameof(input.StockQuantity), "Số lượng tồn kho phải là số nguyên không âm.");
        if (decimal.Truncate(input.MinThreshold) != input.MinThreshold)
            ModelState.AddModelError(nameof(input.MinThreshold), "Ngưỡng cảnh báo phải là số nguyên không âm.");
        if (decimal.Truncate(input.UnitPrice) != input.UnitPrice)
            ModelState.AddModelError(nameof(input.UnitPrice), "Giá sỉ mỗi đơn vị phải là số nguyên VNĐ không âm.");
    }

    private static void Normalize(Ingredient input)
    {
        input.Code = input.Code?.Trim() ?? "";
        input.Name = input.Name?.Trim() ?? "";
        input.Unit = input.Unit?.Trim() ?? "";
    }
}
