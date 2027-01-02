using System.ComponentModel.DataAnnotations;

namespace Garage_spare_parts.Models;

public class BusinessSettings
{
    public int Id { get; set; } = 1;
    [Display(Name = "Auto Spare Parts")] public bool SpareParts { get; set; }
    [Display(Name = "Inventory")] public bool Inventory { get; set; } = true;
    [Display(Name = "Negative stock")] public bool NegativeStock { get; set; }
    [Display(Name = "Purchase")] public bool Purchase { get; set; } = true;
    [Display(Name = "Sales / POS")] public bool Sales { get; set; } = true;
    [Display(Name = "Customer")] public bool Customer { get; set; } = true;
    [Display(Name = "Accounting")] public bool Accounting { get; set; }
    [Display(Name = "Reports")] public bool Reports { get; set; } = true;
    [Display(Name = "Estimate / quotation")] public bool EstimateQuotation { get; set; }
    [Display(Name = "Auto create product subcategory")] public bool AutoCreateProductSubcategory { get; set; }
    [Display(Name = "Barcode scanning")] public bool BarcodeScanning { get; set; }
    [Display(Name = "Credit sales")] public bool CreditSales { get; set; }
    [Display(Name = "Allow backdated invoices")] public bool AllowBackdatedInvoices { get; set; }
    [Display(Name = "Split payment")] public bool SplitPayment { get; set; }
    [Display(Name = "VAT")] public bool Vat { get; set; }
    [Timestamp] public byte[]? RowVersion { get; set; }

    // Retail is the only supported business mode.
    public void RetireWorkshop() => SpareParts=true;

    // Only retail dependencies remain.
    public void NormalizeFeatureDependencies()
    {
        RetireWorkshop();
        if(!Inventory)NegativeStock=false;
        if(!Sales){SplitPayment=false;AllowBackdatedInvoices=false;}
        if(!Sales || !Customer || !Accounting)CreditSales=false;
    }

}

public class ModuleChange
{
    public long Id { get; set; }
    [StringLength(40)] public string Module { get; set; } = "";
    public bool OldValue { get; set; }
    public bool NewValue { get; set; }
    public int? UserId { get; set; }
    public DateTime ChangedUtc { get; set; }
}
