using System.Security.Claims;
using System.Text.Json;
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Models.ViewModels;
using CafePOSManagement.Web.Services.Excel;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Controllers;

[Authorize(Policy = "ManagerOnly")]
public sealed class ExcelToolsController(
    CafePosDbContext db,
    ExcelCatalogService excelService) : Controller
{
    private const long MaxUploadBytes = 5L * 1024 * 1024; // 5 MB

    [HttpGet]
    public async Task<IActionResult> Index(string? tab, CancellationToken ct)
    {
        var activeTab = (tab ?? "all").Trim().ToLowerInvariant() switch
        {
            "categories" or "ingredients" or "products" or "recipes" => tab!.Trim().ToLowerInvariant(),
            _ => "all"
        };

        ExcelImportSummaryViewModel? lastReport = null;
        if (TempData["ExcelImportReport"] is string reportJson && !string.IsNullOrWhiteSpace(reportJson))
        {
            try
            {
                lastReport = JsonSerializer.Deserialize<ExcelImportSummaryViewModel>(reportJson);
            }
            catch
            {
                lastReport = null;
            }
        }

        var model = new ExcelToolsPageViewModel
        {
            ActiveTab = activeTab,
            CategoryCount = await db.Categories.CountAsync(ct),
            ProductCount = await db.Products.CountAsync(ct),
            IngredientCount = await db.Ingredients.CountAsync(ct),
            RecipeCount = await db.ProductRecipes.CountAsync(ct),
            LastReport = lastReport
        };

        ViewData["Title"] = "Nhập / Xuất Excel";
        ViewData["PageClass"] = "management-page";
        return View(model);
    }

    [HttpGet]
    public async Task<IActionResult> DownloadTemplate(string type = "all", CancellationToken ct = default)
    {
        try
        {
            var (content, fileName) = await excelService.BuildTemplateAsync(type, ct);
            return File(content, ExcelCatalogService.XlsxContentType, fileName);
        }
        catch (ArgumentException ex)
        {
            TempData["ExcelError"] = ex.Message;
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpGet]
    public async Task<IActionResult> Export(string type = "all", CancellationToken ct = default)
    {
        try
        {
            var (content, fileName) = await excelService.BuildExportAsync(type, ct);
            return File(content, ExcelCatalogService.XlsxContentType, fileName);
        }
        catch (Exception)
        {
            TempData["ExcelError"] = "Không thể xuất file Excel lúc này. Vui lòng thử lại.";
            return RedirectToAction(nameof(Index));
        }
    }

    [HttpPost]
    [ValidateAntiForgeryToken]
    [RequestSizeLimit(MaxUploadBytes)]
    public async Task<IActionResult> Import(string importType, IFormFile? file, string? returnUrl, CancellationToken ct)
    {
        var safeReturn = !string.IsNullOrWhiteSpace(returnUrl) && Url.IsLocalUrl(returnUrl)
            ? returnUrl
            : Url.Action(nameof(Index), new { tab = importType }) ?? "/ExcelTools";

        if (file is null || file.Length == 0)
        {
            TempData["ExcelError"] = "Vui lòng chọn file Excel (.xlsx) hoặc CSV UTF-8 trước khi bấm nhập.";
            return Redirect(safeReturn);
        }

        if (file.Length > MaxUploadBytes)
        {
            TempData["ExcelError"] = "Dung lượng file vượt quá 5 MB.";
            return Redirect(safeReturn);
        }

        var ext = Path.GetExtension(file.FileName).ToLowerInvariant();
        if (ext is not (".xlsx" or ".csv"))
        {
            TempData["ExcelError"] = "Chỉ hỗ trợ định dạng file .xlsx hoặc .csv (UTF-8).";
            return Redirect(safeReturn);
        }

        try
        {
            await using var stream = file.OpenReadStream();
            var userId = User.FindFirstValue(ClaimTypes.NameIdentifier);
            var report = await excelService.ImportAsync(importType, stream, file.FileName, userId, ct);

            TempData["ExcelImportReport"] = JsonSerializer.Serialize(report);

            if (report.TotalErrors == 0 && (report.TotalInserted > 0 || report.TotalUpdated > 0))
            {
                TempData["ExcelNotice"] = $"Nhập dữ liệu thành công: thêm mới {report.TotalInserted}, cập nhật {report.TotalUpdated}.";
            }
            else if (report.TotalInserted > 0 || report.TotalUpdated > 0)
            {
                TempData["ExcelNotice"] = $"Đã xử lý xong: thêm mới {report.TotalInserted}, cập nhật {report.TotalUpdated}, có {report.TotalErrors} dòng lỗi cần kiểm tra bên dưới.";
            }
            else
            {
                TempData["ExcelError"] = report.TotalErrors > 0
                    ? $"Chưa nhập được dữ liệu vì có {report.TotalErrors} lỗi. Vui lòng xem chi tiết bên dưới."
                    : "File không có dòng dữ liệu hợp lệ nào để nhập.";
            }
        }
        catch (InvalidDataException ex)
        {
            TempData["ExcelError"] = ex.Message;
        }
        catch (DbUpdateException)
        {
            TempData["ExcelError"] = "Có lỗi khi lưu xuống cơ sở dữ liệu (kiểm tra mã trùng hoặc khóa liên kết).";
        }
        catch (Exception)
        {
            TempData["ExcelError"] = "Không thể đọc file Excel. Hãy đảm bảo file không bị lỗi/khóa mật khẩu và đúng mẫu .xlsx.";
        }

        return Redirect(safeReturn);
    }
}
