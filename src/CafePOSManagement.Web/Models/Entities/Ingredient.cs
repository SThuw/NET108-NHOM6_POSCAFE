using System.ComponentModel.DataAnnotations;

namespace CafePOSManagement.Web.Models.Entities;

/// <summary>
/// Nguyên vật liệu dùng trong pha chế (cà phê hạt, sữa đặc, ly nhựa...).
/// </summary>
public class Ingredient
{
    [Key]
    [MaxLength(40)]
    public string Id { get; set; } = string.Empty;

    [Required(ErrorMessage = "Mã nguyên liệu không được để trống.")]
    [MaxLength(40)]
    public string Code { get; set; } = string.Empty;

    [Required(ErrorMessage = "Tên nguyên liệu không được để trống.")]
    [MaxLength(150)]
    public string Name { get; set; } = string.Empty;

    [Required(ErrorMessage = "Đơn vị tính không được để trống.")]
    [MaxLength(30)]
    public string Unit { get; set; } = "g";

    [Range(0, 100000000, ErrorMessage = "Số lượng tồn kho phải >= 0.")]
    public decimal StockQuantity { get; set; }

    [Range(0, 100000000, ErrorMessage = "Ngưỡng cảnh báo phải >= 0.")]
    public decimal MinThreshold { get; set; }

    [Range(0, 100000000, ErrorMessage = "Giá nguyên liệu phải >= 0.")]
    public decimal UnitPrice { get; set; }

    public bool IsActive { get; set; } = true;

    public DateTimeOffset CreatedAt { get; set; } = DateTimeOffset.UtcNow;

    public ICollection<ProductRecipe> Recipes { get; set; } = new List<ProductRecipe>();
    public ICollection<InventoryLog> Logs { get; set; } = new List<InventoryLog>();
}
