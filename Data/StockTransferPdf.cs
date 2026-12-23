using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;

// Transfer remains a dedicated report, using the shared stock voucher dataset.
public static class StockTransferPdf
{
    public static byte[] Render(StockVoucherRow voucher,IReadOnlyList<TransferPrintLine> lines,
        CompanyProfile? company,Branch source,Branch target,string printedBy,bool canViewCost)
        => StockVoucherPrintPdf.Render(voucher,lines.Select(x=>new StockVoucherPrintLine{
            ItemCode=x.ItemCode,Barcode=x.Barcode,Brand=x.Brand,BrandArabic=x.BrandArabic,PartNumber=x.PartNumber,
            ArabicPartNumber=x.ArabicPartNumber,Unit=x.Unit,Quantity=x.Quantity,
            LineCost=canViewCost?x.LineCost:null,SalePrice=x.SellingPrice,BeforeQuantity=x.BeforeQuantity,AfterQuantity=x.AfterQuantity
        }).ToArray(),company,source,target,printedBy,canViewCost);
}
