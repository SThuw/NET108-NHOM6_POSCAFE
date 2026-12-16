using System.Security.Claims;
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Models.Entities;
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
        return View(ingredients);
    }

    [HttpGet]
    public IActionResult Create() => View(new Ingredient());

    [HttpPost, ValidateAntiForgeryToken]
    public async Task<IActionResult> Create(Ingredient input)
    {
        Normalize(input);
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
    public async Task<IActionResult> ReceiveStock(string id, decimal amount)
    {
        var ingredient = await db.Ingredients.FirstOrDefaultAsync(item => item.Id == id);
        if (ingredient is null) return NotFound();

        if (amount <= 0 || decimal.Round(amount, 2) != amount ||
            amount > MaximumQuantity - ingredient.StockQuantity)
        {
            TempData["IngredientError"] = "Số lượng nhập phải lớn hơn 0, tối đa 2 chữ số thập phân và không vượt giới hạn tồn kho.";
            return RedirectToAction(nameof(Index));
        }

        ingredient.StockQuantity += amount;
        db.InventoryLogs.Add(new InventoryLog
        {
            IngredientId = ingredient.Id,
            ChangeAmount = amount,
            Reason = "Nhập kho",
            CreatedByUserId = User.FindFirstValue(ClaimTypes.NameIdentifier),
            CreatedAt = DateTimeOffset.UtcNow
        });

        await db.SaveChangesAsync();
        TempData["IngredientNotice"] = $"Đã nhập thêm {amount:N2} {ingredient.Unit} {ingredient.Name}.";
        return RedirectToAction(nameof(Index));
    }

    private static void Normalize(Ingredient input)
    {
        input.Code = input.Code?.Trim() ?? "";
        input.Name = input.Name?.Trim() ?? "";
        input.Unit = input.Unit?.Trim() ?? "";
    }
}
