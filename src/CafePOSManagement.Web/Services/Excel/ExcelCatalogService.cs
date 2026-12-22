using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using CafePOSManagement.Web.Data;
using CafePOSManagement.Web.Models.Entities;
using CafePOSManagement.Web.Models.ViewModels;
using Microsoft.EntityFrameworkCore;

namespace CafePOSManagement.Web.Services.Excel;

public sealed class ExcelCatalogService(CafePosDbContext db, TimeProvider clock)
{
    public const string XlsxContentType = "application/vnd.openxmlformats-officedocument.spreadsheetml.sheet";

    private static readonly string[] CategoryHeaders = ["MaDanhMuc", "TenDanhMuc", "MaVietTat", "ThuTuHienThi", "TrangThai"];
    private static readonly string[] IngredientHeaders = ["MaNguyenLieu", "TenNguyenLieu", "DonViTinh", "TonKho", "NguongCanhBao", "GiaNhapVND", "TrangThai"];
    private static readonly string[] ProductHeaders = ["MaMon", "TenMon", "MaHoacTenDanhMuc", "GiaBanVND", "GiaGocVND", "MoTa", "DuongDanAnh", "TrangThai"];
    private static readonly string[] RecipeHeaders = ["MaHoacTenMon", "MaHoacTenNguyenLieu", "DinhLuong1Phan"];

    private static readonly HashSet<string> DecimalAllowedUnits = new(StringComparer.OrdinalIgnoreCase)
    {
        "kg", "l", "lít", "lit"
    };

    public async Task<(byte[] Content, string FileName)> BuildTemplateAsync(string type, CancellationToken ct)
    {
        var normalized = NormalizeType(type);
        var sheets = new List<XlsxSheetData>();

        if (normalized == "all")
        {
            sheets.Add(BuildGuideSheet());
            sheets.Add(BuildCategoryTemplateSheet());
            sheets.Add(BuildIngredientTemplateSheet());
            sheets.Add(BuildProductTemplateSheet());
            sheets.Add(BuildRecipeTemplateSheet());
            return (SimpleXlsxWorkbook.BuildWorkbook(sheets), "PolyCafe_Mau_Nhap_Lieu_Tong_Hop.xlsx");
        }

        switch (normalized)
        {
            case "categories":
                sheets.Add(BuildCategoryTemplateSheet());
                sheets.Add(BuildGuideSheet("categories"));
                return (SimpleXlsxWorkbook.BuildWorkbook(sheets), "PolyCafe_Mau_Danh_Muc.xlsx");
            case "ingredients":
                sheets.Add(BuildIngredientTemplateSheet());
                sheets.Add(BuildGuideSheet("ingredients"));
                return (SimpleXlsxWorkbook.BuildWorkbook(sheets), "PolyCafe_Mau_Nguyen_Lieu.xlsx");
            case "products":
                sheets.Add(BuildProductTemplateSheet());
                sheets.Add(await BuildCategoryLookupSheetAsync(ct));
                sheets.Add(BuildGuideSheet("products"));
                return (SimpleXlsxWorkbook.BuildWorkbook(sheets), "PolyCafe_Mau_San_Pham.xlsx");
            case "recipes":
                sheets.Add(BuildRecipeTemplateSheet());
                sheets.Add(await BuildRecipeLookupSheetAsync(ct));
                sheets.Add(BuildGuideSheet("recipes"));
                return (SimpleXlsxWorkbook.BuildWorkbook(sheets), "PolyCafe_Mau_Cong_Thuc.xlsx");
            default:
                throw new ArgumentException("Loại file mẫu không hợp lệ.", nameof(type));
        }
    }

    public async Task<(byte[] Content, string FileName)> BuildExportAsync(string type, CancellationToken ct)
    {
        var normalized = NormalizeType(type);
        var stamp = clock.GetUtcNow().ToOffset(TimeSpan.FromHours(7)).ToString("yyyyMMdd_HHmm");
        var sheets = new List<XlsxSheetData>();

        if (normalized is "all" or "categories")
            sheets.Add(await BuildCategoryExportSheetAsync(ct));
        if (normalized is "all" or "ingredients")
            sheets.Add(await BuildIngredientExportSheetAsync(ct));
        if (normalized is "all" or "products")
            sheets.Add(await BuildProductExportSheetAsync(ct));
        if (normalized is "all" or "recipes")
            sheets.Add(await BuildRecipeExportSheetAsync(ct));

        var fileName = normalized switch
        {
            "categories" => $"PolyCafe_Danh_Muc_{stamp}.xlsx",
            "ingredients" => $"PolyCafe_Nguyen_Lieu_{stamp}.xlsx",
            "products" => $"PolyCafe_San_Pham_{stamp}.xlsx",
            "recipes" => $"PolyCafe_Cong_Thuc_{stamp}.xlsx",
            _ => $"PolyCafe_Du_Lieu_Tong_Hop_{stamp}.xlsx"
        };

        return (SimpleXlsxWorkbook.BuildWorkbook(sheets), fileName);
    }

    public async Task<ExcelImportSummaryViewModel> ImportAsync(
        string type,
        Stream stream,
        string fileName,
        string? currentUserId,
        CancellationToken ct)
    {
        var normalized = NormalizeType(type);
        var parsedSheets = SimpleXlsxWorkbook.ReadSpreadsheet(stream, fileName);
        var sections = new List<ExcelImportSectionReport>();

        if (parsedSheets.Count == 0)
        {
            sections.Add(new ExcelImportSectionReport("File", "Dữ liệu", 0, 0, 0, 0, ["File không có sheet nào chứa dữ liệu."]));
            return new ExcelImportSummaryViewModel(fileName, normalized, sections);
        }

        if (normalized == "all")
        {
            // Chạy đúng thứ tự phụ thuộc: Danh mục -> Nguyên liệu -> Sản phẩm -> Công thức
            var catSheet = FindSheet(parsedSheets, ["danhmuc", "categories", "category", "dm"]);
            var ingSheet = FindSheet(parsedSheets, ["nguyenlieu", "ingredients", "ingredient", "kho", "nl"]);
            var prodSheet = FindSheet(parsedSheets, ["sanpham", "products", "product", "monan", "thucdon", "sp"]);
            var recSheet = FindSheet(parsedSheets, ["congthuc", "recipes", "recipe", "dinhluong", "ct"]);

            if (catSheet is not null) sections.Add(await ImportCategoriesAsync(catSheet, ct));
            if (ingSheet is not null) sections.Add(await ImportIngredientsAsync(ingSheet, currentUserId, ct));
            if (prodSheet is not null) sections.Add(await ImportProductsAsync(prodSheet, ct));
            if (recSheet is not null) sections.Add(await ImportRecipesAsync(recSheet, ct));

            if (sections.Count == 0)
            {
                sections.Add(new ExcelImportSectionReport(
                    "Tổng hợp",
                    "Nhận diện sheet",
                    0, 0, 0, 0,
                    ["Không tìm thấy sheet hợp lệ. Tên sheet cần là: DanhMuc, NguyenLieu, SanPham, CongThuc (hoặc chọn đúng loại nhập đơn lẻ)."]));
            }
        }
        else
        {
            var sheet = normalized switch
            {
                "categories" => FindSheet(parsedSheets, ["danhmuc", "categories", "category"]) ?? parsedSheets[0],
                "ingredients" => FindSheet(parsedSheets, ["nguyenlieu", "ingredients", "ingredient", "kho"]) ?? parsedSheets[0],
                "products" => FindSheet(parsedSheets, ["sanpham", "products", "product", "monan"]) ?? parsedSheets[0],
                "recipes" => FindSheet(parsedSheets, ["congthuc", "recipes", "recipe", "dinhluong"]) ?? parsedSheets[0],
                _ => parsedSheets[0]
            };

            sections.Add(normalized switch
            {
                "categories" => await ImportCategoriesAsync(sheet, ct),
                "ingredients" => await ImportIngredientsAsync(sheet, currentUserId, ct),
                "products" => await ImportProductsAsync(sheet, ct),
                "recipes" => await ImportRecipesAsync(sheet, ct),
                _ => throw new ArgumentException("Loại nhập dữ liệu không hợp lệ.", nameof(type))
            });
        }

        return new ExcelImportSummaryViewModel(fileName, normalized, sections);
    }

    private async Task<ExcelImportSectionReport> ImportCategoriesAsync(XlsxParsedSheet sheet, CancellationToken ct)
    {
        var errors = new List<string>();
        var inserted = 0;
        var updated = 0;
        var skipped = 0;

        var (headerRowIdx, colMap) = FindHeaderRow(sheet.Rows, ["tendanhmuc", "name", "ten"]);
        if (headerRowIdx < 0)
        {
            errors.Add("Không tìm thấy dòng tiêu đề hợp lệ (cần có ít nhất cột TenDanhMuc).");
            return new ExcelImportSectionReport(sheet.Name, "Danh mục", 0, 0, 0, 0, errors);
        }

        var existing = await db.Categories.ToListAsync(ct);
        var byId = existing.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var byCode = existing.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var byNormName = existing
            .GroupBy(c => NormalizeText(c.Name))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var totalRows = 0;
        for (var r = headerRowIdx + 1; r < sheet.Rows.Count; r++)
        {
            var row = sheet.Rows[r];
            if (IsEmptyRow(row)) continue;
            totalRows++;
            var excelRow = r + 1;

            var id = GetCell(row, colMap, "madanhmuc", "id", "categoryid");
            var name = GetCell(row, colMap, "tendanhmuc", "name", "ten");
            var code = GetCell(row, colMap, "maviettat", "code", "ma");
            var orderRaw = GetCell(row, colMap, "thutuhienthi", "thutu", "displayorder", "order");
            var statusRaw = GetCell(row, colMap, "trangthai", "isactive", "active", "status");

            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add($"Dòng {excelRow}: Thiếu tên danh mục (TenDanhMuc).");
                skipped++;
                continue;
            }
            if (name.Length > 100)
            {
                errors.Add($"Dòng {excelRow}: Tên danh mục \"{name}\" vượt quá 100 ký tự.");
                skipped++;
                continue;
            }

            var displayOrder = 0;
            if (!string.IsNullOrWhiteSpace(orderRaw))
            {
                if (!TryParseDecimalFlexible(orderRaw, out var parsedOrder) || parsedOrder < 0 || parsedOrder != Math.Truncate(parsedOrder))
                {
                    errors.Add($"Dòng {excelRow}: ThuTuHienThi \"{orderRaw}\" phải là số nguyên >= 0.");
                    skipped++;
                    continue;
                }
                displayOrder = (int)parsedOrder;
            }

            var isActive = ParseBoolFlexible(statusRaw, defaultValue: true);

            Category? match = null;
            if (!string.IsNullOrWhiteSpace(id) && byId.TryGetValue(id, out var mById)) match = mById;
            else if (!string.IsNullOrWhiteSpace(code) && byCode.TryGetValue(code, out var mByCode)) match = mByCode;
            else if (byNormName.TryGetValue(NormalizeText(name), out var mByName)) match = mByName;

            if (match is null)
            {
                var newId = string.IsNullOrWhiteSpace(id) ? BuildSlugId(name, "cat") : id;
                var candidateId = newId.Length > 40 ? newId[..40] : newId;
                var suffix = 2;
                while (byId.ContainsKey(candidateId))
                {
                    var tail = $"-{suffix++}";
                    candidateId = (newId.Length + tail.Length > 40 ? newId[..(40 - tail.Length)] : newId) + tail;
                }

                var newCode = string.IsNullOrWhiteSpace(code) ? candidateId.ToUpperInvariant() : code.ToUpperInvariant();
                if (newCode.Length > 40) newCode = newCode[..40];
                var candidateCode = newCode;
                var codeSuffix = 2;
                while (byCode.ContainsKey(candidateCode))
                {
                    var tail = $"_{codeSuffix++}";
                    candidateCode = (newCode.Length + tail.Length > 40 ? newCode[..(40 - tail.Length)] : newCode) + tail;
                }

                var entity = new Category(candidateId, name)
                {
                    Code = candidateCode,
                    DisplayOrder = displayOrder,
                    IsActive = isActive
                };
                db.Categories.Add(entity);
                byId[entity.Id] = entity;
                byCode[entity.Code] = entity;
                byNormName[NormalizeText(entity.Name)] = entity;
                inserted++;
            }
            else
            {
                var nextCode = string.IsNullOrWhiteSpace(code) ? match.Code : code.ToUpperInvariant();
                if (nextCode.Length > 40) nextCode = nextCode[..40];

                if (!string.Equals(nextCode, match.Code, StringComparison.OrdinalIgnoreCase) && byCode.ContainsKey(nextCode))
                {
                    errors.Add($"Dòng {excelRow}: Mã viết tắt \"{nextCode}\" đã thuộc danh mục khác.");
                    skipped++;
                    continue;
                }

                var oldCode = match.Code;
                var oldNormName = NormalizeText(match.Name);
                var updatedEntity = match with
                {
                    Name = name,
                    Code = nextCode,
                    DisplayOrder = string.IsNullOrWhiteSpace(orderRaw) ? match.DisplayOrder : displayOrder,
                    IsActive = string.IsNullOrWhiteSpace(statusRaw) ? match.IsActive : isActive
                };
                db.Entry(match).CurrentValues.SetValues(updatedEntity);

                byCode.Remove(oldCode);
                byCode[updatedEntity.Code] = updatedEntity;
                byNormName.Remove(oldNormName);
                byNormName[NormalizeText(updatedEntity.Name)] = updatedEntity;
                byId[updatedEntity.Id] = updatedEntity;
                updated++;
            }
        }

        if (inserted > 0 || updated > 0)
            await db.SaveChangesAsync(ct);

        return new ExcelImportSectionReport(sheet.Name, "Danh mục", totalRows, inserted, updated, skipped, errors);
    }

    private async Task<ExcelImportSectionReport> ImportIngredientsAsync(
        XlsxParsedSheet sheet,
        string? currentUserId,
        CancellationToken ct)
    {
        var errors = new List<string>();
        var inserted = 0;
        var updated = 0;
        var skipped = 0;

        var (headerRowIdx, colMap) = FindHeaderRow(sheet.Rows, ["tennguyenlieu", "name", "ten"]);
        if (headerRowIdx < 0)
        {
            errors.Add("Không tìm thấy dòng tiêu đề hợp lệ (cần có ít nhất cột TenNguyenLieu).");
            return new ExcelImportSectionReport(sheet.Name, "Nguyên liệu", 0, 0, 0, 0, errors);
        }

        var existing = await db.Ingredients.ToListAsync(ct);
        var byCode = existing.ToDictionary(i => i.Code, StringComparer.OrdinalIgnoreCase);
        var byNormName = existing
            .GroupBy(i => NormalizeText(i.Name))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var now = clock.GetUtcNow();
        var totalRows = 0;

        for (var r = headerRowIdx + 1; r < sheet.Rows.Count; r++)
        {
            var row = sheet.Rows[r];
            if (IsEmptyRow(row)) continue;
            totalRows++;
            var excelRow = r + 1;

            var code = GetCell(row, colMap, "manguyenlieu", "code", "ma").ToUpperInvariant();
            var name = GetCell(row, colMap, "tennguyenlieu", "name", "ten");
            var unit = GetCell(row, colMap, "donvitinh", "donvi", "unit");
            var stockRaw = GetCell(row, colMap, "tonkho", "soluongton", "stockquantity", "stock");
            var minRaw = GetCell(row, colMap, "nguongcanhbao", "nguongtoithieu", "minthreshold", "min");
            var priceRaw = GetCell(row, colMap, "gianhapvnd", "gianhap", "dongia", "unitprice", "price");
            var statusRaw = GetCell(row, colMap, "trangthai", "isactive", "active", "status");

            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add($"Dòng {excelRow}: Thiếu tên nguyên liệu (TenNguyenLieu).");
                skipped++;
                continue;
            }
            if (name.Length > 150)
            {
                errors.Add($"Dòng {excelRow}: Tên nguyên liệu \"{name}\" vượt quá 150 ký tự.");
                skipped++;
                continue;
            }

            if (string.IsNullOrWhiteSpace(unit)) unit = "g";
            if (unit.Length > 30)
            {
                errors.Add($"Dòng {excelRow}: Đơn vị tính \"{unit}\" vượt quá 30 ký tự.");
                skipped++;
                continue;
            }

            if (!TryParseWholeNonNegative(stockRaw, defaultWhenEmpty: 0m, out var stock))
            {
                errors.Add($"Dòng {excelRow}: TonKho \"{stockRaw}\" phải là số nguyên >= 0.");
                skipped++;
                continue;
            }
            if (!TryParseWholeNonNegative(minRaw, defaultWhenEmpty: 0m, out var minThreshold))
            {
                errors.Add($"Dòng {excelRow}: NguongCanhBao \"{minRaw}\" phải là số nguyên >= 0.");
                skipped++;
                continue;
            }
            if (!TryParseWholeNonNegative(priceRaw, defaultWhenEmpty: 0m, out var unitPrice))
            {
                errors.Add($"Dòng {excelRow}: GiaNhapVND \"{priceRaw}\" phải là số nguyên >= 0.");
                skipped++;
                continue;
            }

            var isActive = ParseBoolFlexible(statusRaw, defaultValue: true);

            Ingredient? match = null;
            if (!string.IsNullOrWhiteSpace(code) && byCode.TryGetValue(code, out var mByCode)) match = mByCode;
            else if (byNormName.TryGetValue(NormalizeText(name), out var mByName)) match = mByName;

            if (match is null)
            {
                var baseCode = string.IsNullOrWhiteSpace(code)
                    ? BuildSlugId(name, "NL").ToUpperInvariant()
                    : code;
                if (baseCode.Length > 40) baseCode = baseCode[..40];
                var candidateCode = baseCode;
                var suffix = 2;
                while (byCode.ContainsKey(candidateCode))
                {
                    var tail = $"_{suffix++}";
                    candidateCode = (baseCode.Length + tail.Length > 40 ? baseCode[..(40 - tail.Length)] : baseCode) + tail;
                }

                var entity = new Ingredient
                {
                    Id = "ing_" + Guid.NewGuid().ToString("N")[..12],
                    Code = candidateCode,
                    Name = name,
                    Unit = unit,
                    StockQuantity = stock,
                    MinThreshold = minThreshold,
                    UnitPrice = unitPrice,
                    IsActive = isActive,
                    CreatedAt = now
                };
                db.Ingredients.Add(entity);
                if (stock > 0)
                {
                    db.InventoryLogs.Add(new InventoryLog
                    {
                        IngredientId = entity.Id,
                        ChangeAmount = stock,
                        Reason = "Nhập Excel hàng loạt",
                        CreatedByUserId = currentUserId,
                        CreatedAt = now
                    });
                }

                byCode[entity.Code] = entity;
                byNormName[NormalizeText(entity.Name)] = entity;
                inserted++;
            }
            else
            {
                var oldStock = match.StockQuantity;
                var oldCode = match.Code;
                var oldNormName = NormalizeText(match.Name);

                var nextCode = string.IsNullOrWhiteSpace(code) ? match.Code : code;
                if (nextCode.Length > 40) nextCode = nextCode[..40];
                if (!string.Equals(nextCode, match.Code, StringComparison.OrdinalIgnoreCase) && byCode.ContainsKey(nextCode))
                {
                    errors.Add($"Dòng {excelRow}: Mã nguyên liệu \"{nextCode}\" đã thuộc nguyên liệu khác.");
                    skipped++;
                    continue;
                }

                match.Code = nextCode;
                match.Name = name;
                match.Unit = unit;
                if (!string.IsNullOrWhiteSpace(stockRaw)) match.StockQuantity = stock;
                if (!string.IsNullOrWhiteSpace(minRaw)) match.MinThreshold = minThreshold;
                if (!string.IsNullOrWhiteSpace(priceRaw)) match.UnitPrice = unitPrice;
                if (!string.IsNullOrWhiteSpace(statusRaw)) match.IsActive = isActive;

                var delta = match.StockQuantity - oldStock;
                if (delta != 0)
                {
                    db.InventoryLogs.Add(new InventoryLog
                    {
                        IngredientId = match.Id,
                        ChangeAmount = delta,
                        Reason = "Cập nhật Excel hàng loạt",
                        CreatedByUserId = currentUserId,
                        CreatedAt = now
                    });
                }

                byCode.Remove(oldCode);
                byCode[match.Code] = match;
                byNormName.Remove(oldNormName);
                byNormName[NormalizeText(match.Name)] = match;
                updated++;
            }
        }

        if (inserted > 0 || updated > 0)
            await db.SaveChangesAsync(ct);

        return new ExcelImportSectionReport(sheet.Name, "Nguyên liệu", totalRows, inserted, updated, skipped, errors);
    }

    private async Task<ExcelImportSectionReport> ImportProductsAsync(XlsxParsedSheet sheet, CancellationToken ct)
    {
        var errors = new List<string>();
        var inserted = 0;
        var updated = 0;
        var skipped = 0;

        var (headerRowIdx, colMap) = FindHeaderRow(sheet.Rows, ["tenmon", "tensanpham", "name", "ten"]);
        if (headerRowIdx < 0)
        {
            errors.Add("Không tìm thấy dòng tiêu đề hợp lệ (cần có ít nhất cột TenMon).");
            return new ExcelImportSectionReport(sheet.Name, "Sản phẩm", 0, 0, 0, 0, errors);
        }

        var categories = await db.Categories.AsNoTracking().ToListAsync(ct);
        var catById = categories.ToDictionary(c => c.Id, StringComparer.OrdinalIgnoreCase);
        var catByCode = categories.ToDictionary(c => c.Code, StringComparer.OrdinalIgnoreCase);
        var catByNormName = categories
            .GroupBy(c => NormalizeText(c.Name))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var existingProducts = await db.Products.ToListAsync(ct);
        var prodById = existingProducts.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        var prodByCatAndName = existingProducts
            .GroupBy(p => $"{p.CategoryId}|{NormalizeText(p.Name)}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var totalRows = 0;
        for (var r = headerRowIdx + 1; r < sheet.Rows.Count; r++)
        {
            var row = sheet.Rows[r];
            if (IsEmptyRow(row)) continue;
            totalRows++;
            var excelRow = r + 1;

            var id = GetCell(row, colMap, "mamon", "masanpham", "id", "productid");
            var name = GetCell(row, colMap, "tenmon", "tensanpham", "name", "ten");
            var categoryRef = GetCell(row, colMap, "mahoactendanhmuc", "danhmuc", "madanhmuc", "tendanhmuc", "categoryid", "category");
            var priceRaw = GetCell(row, colMap, "giabanvnd", "giaban", "gia", "price");
            var origPriceRaw = GetCell(row, colMap, "giagocvnd", "giagoc", "originalprice");
            var description = GetCell(row, colMap, "mota", "description");
            var imageUrl = GetCell(row, colMap, "duongdananh", "hinhanh", "anh", "imageurl", "image");
            var statusRaw = GetCell(row, colMap, "trangthai", "dangban", "isavailable", "active", "status");

            if (string.IsNullOrWhiteSpace(name))
            {
                errors.Add($"Dòng {excelRow}: Thiếu tên món (TenMon).");
                skipped++;
                continue;
            }
            if (name.Length > 150)
            {
                errors.Add($"Dòng {excelRow}: Tên món \"{name}\" vượt quá 150 ký tự.");
                skipped++;
                continue;
            }

            if (string.IsNullOrWhiteSpace(categoryRef))
            {
                errors.Add($"Dòng {excelRow}: Thiếu danh mục (MaHoacTenDanhMuc) cho món \"{name}\".");
                skipped++;
                continue;
            }

            Category? category = null;
            if (catById.TryGetValue(categoryRef, out var c1)) category = c1;
            else if (catByCode.TryGetValue(categoryRef, out var c2)) category = c2;
            else if (catByNormName.TryGetValue(NormalizeText(categoryRef), out var c3)) category = c3;

            if (category is null)
            {
                errors.Add($"Dòng {excelRow}: Không tìm thấy danh mục \"{categoryRef}\" cho món \"{name}\".");
                skipped++;
                continue;
            }

            if (!TryParseDecimalFlexible(priceRaw, out var price) || price < 1 || price > 10_000_000m || price != Math.Truncate(price))
            {
                errors.Add($"Dòng {excelRow}: GiaBanVND \"{priceRaw}\" của món \"{name}\" phải là số nguyên từ 1 đến 10.000.000.");
                skipped++;
                continue;
            }

            decimal? origPrice = null;
            if (!string.IsNullOrWhiteSpace(origPriceRaw))
            {
                if (!TryParseDecimalFlexible(origPriceRaw, out var parsedOrig) || parsedOrig < price || parsedOrig > 10_000_000m || parsedOrig != Math.Truncate(parsedOrig))
                {
                    errors.Add($"Dòng {excelRow}: GiaGocVND \"{origPriceRaw}\" phải >= giá bán ({price:N0}) và là số nguyên hợp lệ.");
                    skipped++;
                    continue;
                }
                origPrice = parsedOrig;
            }

            var safeImage = "/images/product-fallback.svg";
            if (!string.IsNullOrWhiteSpace(imageUrl))
            {
                if (imageUrl.StartsWith("/", StringComparison.Ordinal) && !imageUrl.StartsWith("//", StringComparison.Ordinal)
                    || Uri.TryCreate(imageUrl, UriKind.Absolute, out var uri) && uri.Scheme is "http" or "https")
                {
                    safeImage = imageUrl.Length > 500 ? imageUrl[..500] : imageUrl;
                }
                else
                {
                    errors.Add($"Dòng {excelRow}: DuongDanAnh \"{imageUrl}\" không an toàn (chỉ nhận /duong-dan hoặc http(s)://).");
                    skipped++;
                    continue;
                }
            }

            var isAvailable = ParseBoolFlexible(statusRaw, defaultValue: true);
            var safeDesc = string.IsNullOrWhiteSpace(description) ? null : (description.Length > 1000 ? description[..1000] : description);

            Product? match = null;
            if (!string.IsNullOrWhiteSpace(id) && prodById.TryGetValue(id, out var pById)) match = pById;
            else if (prodByCatAndName.TryGetValue($"{category.Id}|{NormalizeText(name)}", out var pByKey)) match = pByKey;

            if (match is null)
            {
                var newId = string.IsNullOrWhiteSpace(id) ? $"p{Guid.NewGuid():N}"[..16] : id;
                if (newId.Length > 40) newId = newId[..40];
                var candidateId = newId;
                var suffix = 2;
                while (prodById.ContainsKey(candidateId))
                {
                    var tail = $"-{suffix++}";
                    candidateId = (newId.Length + tail.Length > 40 ? newId[..(40 - tail.Length)] : newId) + tail;
                }

                var entity = new Product(candidateId, name, category.Id, origPrice, price, safeImage, isAvailable)
                {
                    Description = safeDesc
                };
                db.Products.Add(entity);
                prodById[entity.Id] = entity;
                prodByCatAndName[$"{entity.CategoryId}|{NormalizeText(entity.Name)}"] = entity;
                inserted++;
            }
            else
            {
                var oldKey = $"{match.CategoryId}|{NormalizeText(match.Name)}";
                var updatedEntity = match with
                {
                    Name = name,
                    CategoryId = category.Id,
                    Price = price,
                    OriginalPrice = string.IsNullOrWhiteSpace(origPriceRaw) ? match.OriginalPrice : origPrice,
                    ImageUrl = string.IsNullOrWhiteSpace(imageUrl) ? match.ImageUrl : safeImage,
                    Description = string.IsNullOrWhiteSpace(description) ? match.Description : safeDesc,
                    IsAvailable = string.IsNullOrWhiteSpace(statusRaw) ? match.IsAvailable : isAvailable
                };
                db.Entry(match).CurrentValues.SetValues(updatedEntity);
                prodByCatAndName.Remove(oldKey);
                prodByCatAndName[$"{updatedEntity.CategoryId}|{NormalizeText(updatedEntity.Name)}"] = updatedEntity;
                prodById[updatedEntity.Id] = updatedEntity;
                updated++;
            }
        }

        if (inserted > 0 || updated > 0)
            await db.SaveChangesAsync(ct);

        return new ExcelImportSectionReport(sheet.Name, "Sản phẩm", totalRows, inserted, updated, skipped, errors);
    }

    private async Task<ExcelImportSectionReport> ImportRecipesAsync(XlsxParsedSheet sheet, CancellationToken ct)
    {
        var errors = new List<string>();
        var inserted = 0;
        var updated = 0;
        var skipped = 0;

        var (headerRowIdx, colMap) = FindHeaderRow(sheet.Rows, ["mahoactenmon", "mamon", "tenmon", "product"]);
        if (headerRowIdx < 0)
        {
            errors.Add("Không tìm thấy dòng tiêu đề hợp lệ (cần có cột MaHoacTenMon, MaHoacTenNguyenLieu, DinhLuong1Phan).");
            return new ExcelImportSectionReport(sheet.Name, "Công thức", 0, 0, 0, 0, errors);
        }

        var products = await db.Products.AsNoTracking().ToListAsync(ct);
        var prodById = products.ToDictionary(p => p.Id, StringComparer.OrdinalIgnoreCase);
        var prodByNormName = products
            .GroupBy(p => NormalizeText(p.Name))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var ingredients = await db.Ingredients.AsNoTracking().ToListAsync(ct);
        var ingByCode = ingredients.ToDictionary(i => i.Code, StringComparer.OrdinalIgnoreCase);
        var ingById = ingredients.ToDictionary(i => i.Id, StringComparer.OrdinalIgnoreCase);
        var ingByNormName = ingredients
            .GroupBy(i => NormalizeText(i.Name))
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var existingRecipes = await db.ProductRecipes.ToListAsync(ct);
        var recByPair = existingRecipes
            .GroupBy(r => $"{r.ProductId}|{r.IngredientId}", StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First(), StringComparer.OrdinalIgnoreCase);

        var totalRows = 0;
        for (var r = headerRowIdx + 1; r < sheet.Rows.Count; r++)
        {
            var row = sheet.Rows[r];
            if (IsEmptyRow(row)) continue;
            totalRows++;
            var excelRow = r + 1;

            var prodRef = GetCell(row, colMap, "mahoactenmon", "mamon", "tenmon", "productid", "product");
            var ingRef = GetCell(row, colMap, "mahoactennguyenlieu", "manguyenlieu", "tennguyenlieu", "ingredientcode", "ingredient");
            var qtyRaw = GetCell(row, colMap, "dinhluong1phan", "dinhluong", "soluong", "quantityrequired", "quantity");

            if (string.IsNullOrWhiteSpace(prodRef) || string.IsNullOrWhiteSpace(ingRef))
            {
                errors.Add($"Dòng {excelRow}: Thiếu mã/tên món hoặc mã/tên nguyên liệu.");
                skipped++;
                continue;
            }

            Product? product = null;
            if (prodById.TryGetValue(prodRef, out var p1)) product = p1;
            else if (prodByNormName.TryGetValue(NormalizeText(prodRef), out var p2)) product = p2;

            if (product is null)
            {
                errors.Add($"Dòng {excelRow}: Không tìm thấy món \"{prodRef}\".");
                skipped++;
                continue;
            }

            Ingredient? ingredient = null;
            if (ingByCode.TryGetValue(ingRef, out var i1)) ingredient = i1;
            else if (ingById.TryGetValue(ingRef, out var i2)) ingredient = i2;
            else if (ingByNormName.TryGetValue(NormalizeText(ingRef), out var i3)) ingredient = i3;

            if (ingredient is null)
            {
                errors.Add($"Dòng {excelRow}: Không tìm thấy nguyên liệu \"{ingRef}\".");
                skipped++;
                continue;
            }

            if (!TryParseDecimalFlexible(qtyRaw, out var qty))
            {
                errors.Add($"Dòng {excelRow}: DinhLuong1Phan \"{qtyRaw}\" không hợp lệ.");
                skipped++;
                continue;
            }

            var allowDecimal = DecimalAllowedUnits.Contains(ingredient.Unit.Trim());
            qty = Math.Round(qty, 2, MidpointRounding.AwayFromZero);

            if (allowDecimal)
            {
                if (qty < 0.01m || qty > 100000m)
                {
                    errors.Add($"Dòng {excelRow}: Định lượng ({ingredient.Unit}) của \"{ingredient.Name}\" phải từ 0.01 đến 100.000.");
                    skipped++;
                    continue;
                }
            }
            else
            {
                if (qty != Math.Truncate(qty) || qty < 1m || qty > 100000m)
                {
                    errors.Add($"Dòng {excelRow}: Nguyên liệu \"{ingredient.Name}\" (đơn vị {ingredient.Unit}) chỉ nhận định lượng số nguyên từ 1 đến 100.000.");
                    skipped++;
                    continue;
                }
            }

            var pairKey = $"{product.Id}|{ingredient.Id}";
            if (recByPair.TryGetValue(pairKey, out var existing))
            {
                existing.QuantityRequired = qty;
                updated++;
            }
            else
            {
                var entity = new ProductRecipe
                {
                    ProductId = product.Id,
                    IngredientId = ingredient.Id,
                    QuantityRequired = qty
                };
                db.ProductRecipes.Add(entity);
                recByPair[pairKey] = entity;
                inserted++;
            }
        }

        if (inserted > 0 || updated > 0)
            await db.SaveChangesAsync(ct);

        return new ExcelImportSectionReport(sheet.Name, "Công thức", totalRows, inserted, updated, skipped, errors);
    }

    private static XlsxSheetData BuildGuideSheet(string focus = "all")
    {
        var rows = new List<IReadOnlyList<XlsxCell>>
        {
            new[] { new XlsxCell("Sheet"), new XlsxCell("Cột"), new XlsxCell("Bắt buộc"), new XlsxCell("Quy chuẩn & Lưu ý nhập liệu") },
            new[] { new XlsxCell("Chung"), new XlsxCell("Quy tắc"), new XlsxCell("Quan trọng"), new XlsxCell("Hãy xóa hoặc thay thế các dòng ví dụ mẫu trước khi tải file lên. Hệ thống tự nhận diện Thêm mới / Cập nhật (không tạo trùng).", XlsxCellStyle.Note) }
        };

        if (focus is "all" or "categories")
        {
            rows.Add([new("DanhMuc"), new("MaDanhMuc"), new("Tùy chọn"), new("Mã định danh (vd: cafe, tra). Để trống hệ thống tự sinh.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("DanhMuc"), new("TenDanhMuc"), new("Có"), new("Tên danh mục tiếng Việt, tối đa 100 ký tự.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("DanhMuc"), new("MaVietTat"), new("Tùy chọn"), new("Mã viết tắt chữ hoa (vd: CF, TRA).", XlsxCellStyle.Wrapped)]);
            rows.Add([new("DanhMuc"), new("ThuTuHienThi"), new("Tùy chọn"), new("Số nguyên >= 0 (1, 2, 3...).", XlsxCellStyle.Wrapped)]);
            rows.Add([new("DanhMuc"), new("TrangThai"), new("Tùy chọn"), new("Hoạt động / Ngừng (hoặc 1 / 0). Mặc định: Hoạt động.", XlsxCellStyle.Wrapped)]);
        }

        if (focus is "all" or "ingredients")
        {
            rows.Add([new("NguyenLieu"), new("MaNguyenLieu"), new("Tùy chọn"), new("Mã duy nhất viết hoa (vd: CF-PHIN, SUA-DAC). Để trống tự sinh.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("NguyenLieu"), new("TenNguyenLieu"), new("Có"), new("Tên nguyên liệu, tối đa 150 ký tự.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("NguyenLieu"), new("DonViTinh"), new("Có"), new("g, ml, cái, quả, hộp, gói, lát, chai, lon, ly, kg, lít.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("NguyenLieu"), new("TonKho"), new("Không"), new("Số nguyên >= 0. Khi thay đổi tồn kho hệ thống tự ghi lịch sử kho.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("NguyenLieu"), new("NguongCanhBao"), new("Không"), new("Số nguyên >= 0. Dưới ngưỡng này chuông thông báo sẽ báo đỏ.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("NguyenLieu"), new("GiaNhapVND"), new("Không"), new("Giá sỉ cho 1 đơn vị (số nguyên VNĐ >= 0).", XlsxCellStyle.Wrapped)]);
            rows.Add([new("NguyenLieu"), new("TrangThai"), new("Tùy chọn"), new("Hoạt động / Ngừng (hoặc 1 / 0).", XlsxCellStyle.Wrapped)]);
        }

        if (focus is "all" or "products")
        {
            rows.Add([new("SanPham"), new("MaMon"), new("Tùy chọn"), new("Mã món (vd: p1, p30). Để trống hệ thống tự sinh.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("SanPham"), new("TenMon"), new("Có"), new("Tên món ăn / đồ uống, tối đa 150 ký tự.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("SanPham"), new("MaHoacTenDanhMuc"), new("Có"), new("Điền mã danh mục (cafe) hoặc tên danh mục (Cà phê).", XlsxCellStyle.Wrapped)]);
            rows.Add([new("SanPham"), new("GiaBanVND"), new("Có"), new("Số nguyên VNĐ từ 1 đến 10.000.000 (không ghi chữ đ).", XlsxCellStyle.Wrapped)]);
            rows.Add([new("SanPham"), new("GiaGocVND"), new("Tùy chọn"), new("Số nguyên >= Giá bán (dùng khi có khuyến mãi gạch giá).", XlsxCellStyle.Wrapped)]);
            rows.Add([new("SanPham"), new("MoTa"), new("Tùy chọn"), new("Mô tả ngắn hiển thị cho khách/Kiosk.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("SanPham"), new("DuongDanAnh"), new("Tùy chọn"), new("Đường dẫn ảnh nội bộ (/images/...) hoặc URL https://. Để trống dùng ảnh mặc định.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("SanPham"), new("TrangThai"), new("Tùy chọn"), new("Đang bán / Ngừng bán (hoặc 1 / 0).", XlsxCellStyle.Wrapped)]);
        }

        if (focus is "all" or "recipes")
        {
            rows.Add([new("CongThuc"), new("MaHoacTenMon"), new("Có"), new("Mã món (p1) hoặc tên món (Cà phê sữa đá).", XlsxCellStyle.Wrapped)]);
            rows.Add([new("CongThuc"), new("MaHoacTenNguyenLieu"), new("Có"), new("Mã nguyên liệu (CF-PHIN) hoặc tên nguyên liệu.", XlsxCellStyle.Wrapped)]);
            rows.Add([new("CongThuc"), new("DinhLuong1Phan"), new("Có"), new("Số nguyên 1..100000 (với g, ml, cái, quả...). Chỉ kg/l/lít mới cho số thập phân.", XlsxCellStyle.Wrapped)]);
        }

        return new XlsxSheetData { Name = "HuongDan", Rows = rows, HeaderRowIndex = 0, AutoFilter = false };
    }

    private static XlsxSheetData BuildCategoryTemplateSheet() => new()
    {
        Name = "DanhMuc",
        HeaderRowIndex = 0,
        Rows =
        [
            CategoryHeaders.Select(h => new XlsxCell(h, XlsxCellStyle.Header)).ToList(),
            [new("tra-sua"), new("Trà sữa đặc biệt"), new("TSD"), new(10), new("Hoạt động")],
            [new("mon-nhe"), new("Đồ ăn nhẹ"), new("DAN"), new(11), new("Hoạt động")]
        ]
    };

    private static XlsxSheetData BuildIngredientTemplateSheet() => new()
    {
        Name = "NguyenLieu",
        HeaderRowIndex = 0,
        Rows =
        [
            IngredientHeaders.Select(h => new XlsxCell(h, XlsxCellStyle.Header)).ToList(),
            [new("SIRO-DAO"), new("Siro Đào Torani"), new("ml"), new(1500), new(300), new(280), new("Hoạt động")],
            [new("TRA-XANH"), new("Lá trà xanh cao cấp"), new("g"), new(2000), new(400), new(450), new("Hoạt động")],
            [new("LY-NHUA-500"), new("Ly nhựa PP 500ml"), new("cái"), new(500), new(100), new(1200), new("Hoạt động")]
        ]
    };

    private static XlsxSheetData BuildProductTemplateSheet() => new()
    {
        Name = "SanPham",
        HeaderRowIndex = 0,
        Rows =
        [
            ProductHeaders.Select(h => new XlsxCell(h, XlsxCellStyle.Header)).ToList(),
            [new("p-mau-1"), new("Trà đào nhiệt đới (Mẫu)"), new("Trà"), new(42000), new(48000), new("Trà thanh mát kèm đào giòn"), new("/images/product-fallback.svg"), new("Đang bán")],
            [new("p-mau-2"), new("Cà phê đen đá (Mẫu)"), new("Cà phê"), new(29000), new(""), new("Đậm vị robusta rang mộc"), new("/images/product-fallback.svg"), new("Đang bán")]
        ]
    };

    private static XlsxSheetData BuildRecipeTemplateSheet() => new()
    {
        Name = "CongThuc",
        HeaderRowIndex = 0,
        Rows =
        [
            RecipeHeaders.Select(h => new XlsxCell(h, XlsxCellStyle.Header)).ToList(),
            [new("p1"), new("CF-PHIN"), new(25)],
            [new("p1"), new("SUA-DAC"), new(35)]
        ]
    };

    private async Task<XlsxSheetData> BuildCategoryLookupSheetAsync(CancellationToken ct)
    {
        var cats = await db.Categories.AsNoTracking().OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name).ToListAsync(ct);
        var rows = new List<IReadOnlyList<XlsxCell>>
        {
            new[] { new XlsxCell("MaDanhMuc", XlsxCellStyle.Header), new XlsxCell("TenDanhMuc", XlsxCellStyle.Header), new XlsxCell("MaVietTat", XlsxCellStyle.Header), new XlsxCell("TrangThai", XlsxCellStyle.Header) }
        };
        foreach (var c in cats)
            rows.Add([new(c.Id), new(c.Name), new(c.Code), new(c.IsActive ? "Hoạt động" : "Ngừng")]);

        return new XlsxSheetData { Name = "TraCuu_DanhMuc", Rows = rows, HeaderRowIndex = 0 };
    }

    private async Task<XlsxSheetData> BuildRecipeLookupSheetAsync(CancellationToken ct)
    {
        var prods = await db.Products.AsNoTracking().OrderBy(p => p.Name).ToListAsync(ct);
        var ings = await db.Ingredients.AsNoTracking().OrderBy(i => i.Name).ToListAsync(ct);
        var rows = new List<IReadOnlyList<XlsxCell>>
        {
            new[]
            {
                new XlsxCell("MaMon", XlsxCellStyle.Header),
                new XlsxCell("TenMon", XlsxCellStyle.Header),
                new XlsxCell("MaNguyenLieu", XlsxCellStyle.Header),
                new XlsxCell("TenNguyenLieu", XlsxCellStyle.Header),
                new XlsxCell("DonViTinh", XlsxCellStyle.Header)
            }
        };
        var max = Math.Max(prods.Count, ings.Count);
        for (var i = 0; i < max; i++)
        {
            var p = i < prods.Count ? prods[i] : null;
            var ing = i < ings.Count ? ings[i] : null;
            rows.Add([new(p?.Id ?? ""), new(p?.Name ?? ""), new(ing?.Code ?? ""), new(ing?.Name ?? ""), new(ing?.Unit ?? "")]);
        }

        return new XlsxSheetData { Name = "TraCuu_Mon_Va_NguyenLieu", Rows = rows, HeaderRowIndex = 0 };
    }

    private async Task<XlsxSheetData> BuildCategoryExportSheetAsync(CancellationToken ct)
    {
        var cats = await db.Categories.AsNoTracking().OrderBy(c => c.DisplayOrder).ThenBy(c => c.Name).ToListAsync(ct);
        var rows = new List<IReadOnlyList<XlsxCell>>
        {
            CategoryHeaders.Select(h => new XlsxCell(h, XlsxCellStyle.Header)).ToList()
        };
        foreach (var c in cats)
            rows.Add([new(c.Id), new(c.Name), new(c.Code), new(c.DisplayOrder), new(c.IsActive ? "Hoạt động" : "Ngừng")]);
        return new XlsxSheetData { Name = "DanhMuc", Rows = rows, HeaderRowIndex = 0 };
    }

    private async Task<XlsxSheetData> BuildIngredientExportSheetAsync(CancellationToken ct)
    {
        var ings = await db.Ingredients.AsNoTracking().OrderByDescending(i => i.IsActive).ThenBy(i => i.Name).ToListAsync(ct);
        var rows = new List<IReadOnlyList<XlsxCell>>
        {
            IngredientHeaders.Select(h => new XlsxCell(h, XlsxCellStyle.Header)).ToList()
        };
        foreach (var i in ings)
            rows.Add([new(i.Code), new(i.Name), new(i.Unit), new(i.StockQuantity), new(i.MinThreshold), new(i.UnitPrice), new(i.IsActive ? "Hoạt động" : "Ngừng")]);
        return new XlsxSheetData { Name = "NguyenLieu", Rows = rows, HeaderRowIndex = 0 };
    }

    private async Task<XlsxSheetData> BuildProductExportSheetAsync(CancellationToken ct)
    {
        var prods = await db.Products.AsNoTracking().Include(p => p.Category).OrderBy(p => p.Name).ThenBy(p => p.Id).ToListAsync(ct);
        var rows = new List<IReadOnlyList<XlsxCell>>
        {
            ProductHeaders.Select(h => new XlsxCell(h, XlsxCellStyle.Header)).ToList()
        };
        foreach (var p in prods)
        {
            rows.Add([
                new(p.Id),
                new(p.Name),
                new(p.Category?.Name ?? p.CategoryId),
                new(p.Price),
                new(p.OriginalPrice.HasValue ? p.OriginalPrice.Value : ""),
                new(p.Description ?? ""),
                new(p.ImageUrl),
                new(p.IsAvailable ? "Đang bán" : "Ngừng bán")
            ]);
        }
        return new XlsxSheetData { Name = "SanPham", Rows = rows, HeaderRowIndex = 0 };
    }

    private async Task<XlsxSheetData> BuildRecipeExportSheetAsync(CancellationToken ct)
    {
        var recs = await db.ProductRecipes
            .AsNoTracking()
            .Include(r => r.Product)
            .Include(r => r.Ingredient)
            .OrderBy(r => r.Product!.Name)
            .ThenBy(r => r.Ingredient!.Name)
            .ToListAsync(ct);

        var rows = new List<IReadOnlyList<XlsxCell>>
        {
            RecipeHeaders.Select(h => new XlsxCell(h, XlsxCellStyle.Header)).ToList()
        };
        foreach (var r in recs)
            rows.Add([new(r.ProductId), new(r.Ingredient?.Code ?? r.IngredientId), new(r.QuantityRequired)]);
        return new XlsxSheetData { Name = "CongThuc", Rows = rows, HeaderRowIndex = 0 };
    }

    private static string NormalizeType(string? type) => (type ?? "all").Trim().ToLowerInvariant() switch
    {
        "categories" or "category" or "danhmuc" => "categories",
        "ingredients" or "ingredient" or "nguyenlieu" => "ingredients",
        "products" or "product" or "sanpham" => "products",
        "recipes" or "recipe" or "congthuc" => "recipes",
        _ => "all"
    };

    private static XlsxParsedSheet? FindSheet(IReadOnlyList<XlsxParsedSheet> sheets, string[] aliases)
    {
        foreach (var sheet in sheets)
        {
            var norm = NormalizeKey(sheet.Name);
            if (aliases.Any(a => norm == a || norm.StartsWith(a, StringComparison.Ordinal)))
                return sheet;
        }
        return null;
    }

    private static (int RowIndex, Dictionary<string, int> ColMap) FindHeaderRow(List<string[]> rows, string[] requiredHints)
    {
        var scanLimit = Math.Min(10, rows.Count);
        for (var r = 0; r < scanLimit; r++)
        {
            var row = rows[r];
            if (IsEmptyRow(row)) continue;

            var map = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
            for (var c = 0; c < row.Length; c++)
            {
                var key = NormalizeKey(row[c]);
                if (!string.IsNullOrEmpty(key) && !map.ContainsKey(key))
                    map[key] = c;
            }

            if (requiredHints.Any(h => map.ContainsKey(h)))
                return (r, map);
        }

        return (-1, []);
    }

    private static string GetCell(string[] row, Dictionary<string, int> colMap, params string[] keys)
    {
        foreach (var key in keys)
        {
            if (colMap.TryGetValue(key, out var idx) && idx >= 0 && idx < row.Length)
                return (row[idx] ?? string.Empty).Trim();
        }
        return string.Empty;
    }

    private static bool IsEmptyRow(string[] row) => row.All(string.IsNullOrWhiteSpace);

    private static bool TryParseWholeNonNegative(string raw, decimal defaultWhenEmpty, out decimal value)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            value = defaultWhenEmpty;
            return true;
        }
        if (!TryParseDecimalFlexible(raw, out value)) return false;
        return value >= 0 && value <= 100_000_000m && value == Math.Truncate(value);
    }

    private static bool TryParseDecimalFlexible(string raw, out decimal value)
    {
        value = 0m;
        if (string.IsNullOrWhiteSpace(raw)) return false;

        var cleaned = raw.Trim()
            .Replace("₫", "")
            .Replace("đ", "")
            .Replace("VND", "", StringComparison.OrdinalIgnoreCase)
            .Replace(" ", "");

        // Trường hợp số dạng 45.000 hoặc 45,000 (phân tách hàng nghìn kiểu VN/EN)
        if (Regex.IsMatch(cleaned, @"^-?\d{1,3}(\.\d{3})+$"))
            cleaned = cleaned.Replace(".", "");
        else if (Regex.IsMatch(cleaned, @"^-?\d{1,3}(,\d{3})+$"))
            cleaned = cleaned.Replace(",", "");
        else if (cleaned.Contains(',') && !cleaned.Contains('.'))
            cleaned = cleaned.Replace(',', '.');
        else if (cleaned.Contains(',') && cleaned.Contains('.'))
        {
            if (cleaned.LastIndexOf(',') > cleaned.LastIndexOf('.'))
                cleaned = cleaned.Replace(".", "").Replace(',', '.');
            else
                cleaned = cleaned.Replace(",", "");
        }

        return decimal.TryParse(cleaned, NumberStyles.Number | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value);
    }

    private static bool ParseBoolFlexible(string raw, bool defaultValue)
    {
        if (string.IsNullOrWhiteSpace(raw)) return defaultValue;
        var norm = NormalizeText(raw);
        if (norm is "0" or "false" or "no" or "khong" or "ngung" or "ngung ban" or "tam ngung" or "inactive" or "stopped" or "tat")
            return false;
        if (norm is "1" or "true" or "yes" or "co" or "hoat dong" or "dang ban" or "active" or "bat" or "available")
            return true;
        return defaultValue;
    }

    private static string NormalizeKey(string text)
    {
        var norm = NormalizeText(text);
        return Regex.Replace(norm, @"[^a-z0-9]", "");
    }

    private static string NormalizeText(string text)
    {
        if (string.IsNullOrWhiteSpace(text)) return string.Empty;
        var decomposed = text.Trim().ToLowerInvariant()
            .Replace('đ', 'd')
            .Normalize(NormalizationForm.FormD);
        return string.Concat(decomposed.Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark));
    }

    private static string BuildSlugId(string name, string prefix)
    {
        var norm = NormalizeText(name);
        var slug = Regex.Replace(norm, @"[^a-z0-9]+", "-").Trim('-');
        if (string.IsNullOrEmpty(slug))
            return $"{prefix}-{Guid.NewGuid().ToString("N")[..6]}";
        return slug.Length > 34 ? slug[..34].Trim('-') : slug;
    }
}
