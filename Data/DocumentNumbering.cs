using System.Globalization;
using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;

public static class DocumentNumbering
{
    // Existing integer values must never change. Kind 0 is the outgoing stock series.
    public static string Tag(DocumentKind kind) => kind switch
    {
        DocumentKind.Stock => "OUT", DocumentKind.PurchaseQuote => "PQ",
        DocumentKind.PurchaseOrder => "PO", DocumentKind.Receipt => "GRN",
        DocumentKind.PurchaseInvoice => "PUR-INV", DocumentKind.PurchaseReturn => "PUR-RET",
        DocumentKind.SalesQuote => "SQ", DocumentKind.Invoice => "INV",
        DocumentKind.SalesReturn => "SRET", DocumentKind.JobCard => "JBCARD",
        DocumentKind.Payment => "PAY", DocumentKind.Expense => "EX",
        DocumentKind.StockTransfer => "TRF", DocumentKind.StockOpening => "OPN",
        DocumentKind.StockReceiving => "REC", DocumentKind.StockAdjustmentIn => "ADJ-IN",
        DocumentKind.StockAdjustmentOut => "ADJ-OUT", DocumentKind.StockDamage => "DMG",
        DocumentKind.StockReversal => "REV", DocumentKind.BatteryReplacement => "BR", _ => throw new ArgumentOutOfRangeException(nameof(kind))
    };

    public static string DefaultPrefix(int branchId, string branchCode, DocumentKind kind)
    {
        var code = branchCode.Length is >= 1 and <= 10 && branchCode.All(char.IsAsciiDigit)
            ? branchCode : branchId.ToString(CultureInfo.InvariantCulture);
        var prefix = $"{Tag(kind)}-{code}-";
        return prefix.Length <= 16 ? prefix : $"D{(int)kind:D2}-{branchId.ToString(CultureInfo.InvariantCulture)}-";
    }

    public static bool PrefixesOverlap(string left, string right)
    {
        if (left.Length > right.Length) (left, right) = (right, left);
        return right.StartsWith(left, StringComparison.OrdinalIgnoreCase) &&
            right.AsSpan(left.Length).ToArray().All(char.IsAsciiDigit);
    }

    public static string Name(DocumentKind kind) => kind switch
    {
        DocumentKind.Stock => UiText.Pick("Stock Out", "إخراج مخزون"),
        DocumentKind.PurchaseQuote => UiText.Pick("Purchase Quotation", "عرض سعر شراء"),
        DocumentKind.PurchaseOrder => UiText.Pick("Purchase Order", "أمر شراء"),
        DocumentKind.Receipt => UiText.Pick("Goods Receipt", "استلام بضاعة"),
        DocumentKind.PurchaseInvoice => UiText.Pick("Purchase Invoice", "فاتورة شراء"),
        DocumentKind.PurchaseReturn => UiText.Pick("Purchase Return", "مرتجع شراء"),
        DocumentKind.SalesQuote => UiText.Pick("Sales Quotation", "عرض سعر بيع"),
        DocumentKind.Invoice => UiText.Pick("Sales Invoice", "فاتورة بيع"),
        DocumentKind.SalesReturn => UiText.Pick("Sales Return", "مرتجع بيع"),
        DocumentKind.JobCard => UiText.Pick("Job Card", "بطاقة عمل"),
        DocumentKind.Payment => UiText.Pick("Payment", "دفعة"),
        DocumentKind.Expense => UiText.Pick("Expense", "مصروف"),
        DocumentKind.StockTransfer => UiText.Pick("Transfer Voucher", "سند تحويل"),
        DocumentKind.StockOpening => UiText.Pick("Opening Stock", "رصيد افتتاحي"),
        DocumentKind.StockReceiving => UiText.Pick("Direct Receiving", "استلام مباشر"),
        DocumentKind.StockAdjustmentIn => UiText.Pick("Adjustment In", "تسوية زيادة"),
        DocumentKind.StockAdjustmentOut => UiText.Pick("Adjustment Out", "تسوية نقص"),
        DocumentKind.StockDamage => UiText.Pick("Damage Voucher", "سند إتلاف"),
        DocumentKind.StockReversal => UiText.Pick("Stock Reversal", "عكس حركة مخزون"),
        DocumentKind.BatteryReplacement => UiText.Pick("Battery Replacement", "استبدال البطارية"),
        _ => kind.ToString()
    };

    // Read-only list of issued document numbers, not new ledger storage.
    public const string IssuedNumbersSql = """
SELECT BranchId,Number FROM dbo.StockVouchers
UNION ALL SELECT BranchId,Number FROM dbo.PurchaseDocuments
UNION ALL SELECT BranchId,Number FROM dbo.PurchaseReceipts
UNION ALL SELECT BranchId,Number FROM dbo.PurchaseInvoices
UNION ALL SELECT BranchId,Number FROM dbo.PurchaseReturns
UNION ALL SELECT BranchId,Number FROM dbo.SalesQuotations
UNION ALL SELECT BranchId,Number FROM dbo.SalesInvoices
UNION ALL SELECT BranchId,Number FROM dbo.SalesReturns
UNION ALL SELECT BranchId,Number FROM dbo.BatteryReplacements
UNION ALL SELECT BranchId,Number FROM dbo.SupplierPayments
UNION ALL SELECT BranchId,Number FROM dbo.Expenses
UNION ALL SELECT i.BranchId,p.ReceiptNumber FROM dbo.SalesPayments p
    JOIN dbo.SalesInvoices i ON i.Id=p.InvoiceId WHERE p.ReceiptNumber IS NOT NULL
""";
}
