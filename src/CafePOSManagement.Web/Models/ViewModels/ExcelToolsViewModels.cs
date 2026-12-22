namespace CafePOSManagement.Web.Models.ViewModels;

public sealed record ExcelImportSectionReport(
    string SheetName,
    string EntityLabel,
    int TotalRows,
    int InsertedCount,
    int UpdatedCount,
    int SkippedCount,
    List<string> Errors);

public sealed record ExcelImportSummaryViewModel(
    string FileName,
    string ImportType,
    List<ExcelImportSectionReport> Sections)
{
    public int TotalInserted => Sections.Sum(s => s.InsertedCount);
    public int TotalUpdated => Sections.Sum(s => s.UpdatedCount);
    public int TotalSkipped => Sections.Sum(s => s.SkippedCount);
    public int TotalErrors => Sections.Sum(s => s.Errors.Count);
}

public sealed class ExcelToolsPageViewModel
{
    public string ActiveTab { get; init; } = "all";
    public int CategoryCount { get; init; }
    public int ProductCount { get; init; }
    public int IngredientCount { get; init; }
    public int RecipeCount { get; init; }
    public ExcelImportSummaryViewModel? LastReport { get; init; }
}
