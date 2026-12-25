using System.ComponentModel.DataAnnotations;

namespace CafePOSManagement.Web.Models.Entities;

/// <summary>
/// Định lượng nguyên vật liệu cho từng sản phẩm (công thức pha chế).
/// </summary>
public class ProductRecipe
{
    public int Id { get; set; }

    [Required]
    [MaxLength(40)]
    public string ProductId { get; set; } = string.Empty;
    public Product? Product { get; set; }

    [Required]
    [MaxLength(40)]
    public string IngredientId { get; set; } = string.Empty;
    public Ingredient? Ingredient { get; set; }

    [Range(0.01, 100000, ErrorMessage = "Định lượng phải lớn hơn 0.")]
    public decimal QuantityRequired { get; set; }

    [Range(0.01, 100000, ErrorMessage = "Định lượng Size L phải lớn hơn 0.")]
    public decimal? SizeLQuantityRequired { get; set; }
}
