using System.ComponentModel.DataAnnotations;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Models;

public enum BarcodeFormat { Code128 = 1, Ean13 = 2 }

[Index(nameof(Code), IsUnique = true)]
[Index(nameof(Barcode), IsUnique = true)]
[Index(nameof(Name))]
[Index(nameof(OemNumber))]
[Index(nameof(AlternateNumber))]
public class Product
{
    public int Id { get; set; }
    [Required(ErrorMessage = "{0} is required."), StringLength(30, ErrorMessage = "{0} must be at most {1} characters.")] public string Code { get; set; } = "";
    [Required(ErrorMessage = "{0} is required."), StringLength(150, ErrorMessage = "{0} must be at most {1} characters.")] public string Name { get; set; } = "";
    [StringLength(150, ErrorMessage = "{0} must be at most {1} characters.")] public string? ArabicName { get; set; }
    [Microsoft.AspNetCore.Mvc.ModelBinding.BindNever, StringLength(120)]
    public string? ImageUrl { get; set; }
    [StringLength(80, ErrorMessage = "{0} must be at most {1} characters.")] public string? OriginCountry { get; set; }
    [StringLength(500, ErrorMessage = "{0} must be at most {1} characters.")] public string? Description { get; set; }
    [StringLength(64, ErrorMessage = "{0} must be at most {1} characters.")] public string? Barcode { get; set; }
    public BarcodeFormat BarcodeFormat { get; set; } = BarcodeFormat.Code128;
    [StringLength(64, ErrorMessage = "{0} must be at most {1} characters.")] public string? OemNumber { get; set; }
    [StringLength(64, ErrorMessage = "{0} must be at most {1} characters.")] public string? AlternateNumber { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "{0} must be between {1} and {2}.")] public int CategoryId { get; set; }
    public int? SubcategoryId { get; set; }
    public int? BrandId { get; set; }
    [Range(1, int.MaxValue, ErrorMessage = "{0} must be between {1} and {2}.")] public int UnitId { get; set; }
    public int? SupplierId { get; set; }
    [Precision(18, 3), Range(typeof(decimal), "0", "999999999999999.999")]
    [MasterDecimal] public decimal PurchasePrice { get; set; }
    [Precision(18, 3), Range(typeof(decimal), "0", "999999999999999.999")]
    [MasterDecimal] public decimal SellingPrice { get; set; }
    [Precision(18, 3), Range(typeof(decimal), "0", "999999999999999.999")]
    [MasterDecimal] public decimal MinimumStock { get; set; }
    [Precision(18, 3), Range(typeof(decimal), "0", "999999999999999.999")]
    [MasterDecimal] public decimal? MaximumStock { get; set; }
    public bool Active { get; set; } = true;
    [Timestamp] public byte[]? RowVersion { get; set; }
}

public record ReferenceField(string Name, string Label, string Source, int? Value, bool Required = false, string? ParentField = null);
public class ReferenceOption
{
    public int Id { get; set; }
    public string Text { get; set; } = "";
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomerName { get; set; }
    [System.Text.Json.Serialization.JsonIgnore(Condition=System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
    public string? CustomerMobile { get; set; }
}
