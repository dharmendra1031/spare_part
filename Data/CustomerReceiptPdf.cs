using System.Data;
using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;

public static class CustomerReceiptPdf
{
    public static byte[] Render(CustomerReceiptPrintRow receipt,CompanyProfile? company,Branch branch,string printedBy)
    {
        if(receipt.Amount<=0 || string.IsNullOrWhiteSpace(receipt.Number) || string.IsNullOrWhiteSpace(receipt.InvoiceNumber)
            || receipt.IsReversal && string.IsNullOrWhiteSpace(receipt.OriginalNumber))
            throw new ArgumentException("Invalid posted receipt.",nameof(receipt));
        var assembly=typeof(CustomerReceiptPdf).Assembly;
        const string prefix="Garage_spare_parts.Reports.";
        using var schema=assembly.GetManifestResourceStream(prefix+"CustomerReceiptDataSet.xsd")
            ?? throw new InvalidOperationException("Receipt dataset missing.");
        using var template=assembly.GetManifestResourceStream(prefix+"CustomerReceiptA4.rdlc")
            ?? throw new InvalidOperationException("Receipt RDLC missing.");
        using var data=new DataSet();
        data.ReadXmlSchema(schema);
        static string Display(string? value)=>string.IsNullOrWhiteSpace(value)?"—":value;
        var status=receipt.IsReversal?"Reverses / عكس المستند: "+receipt.OriginalNumber:
            receipt.ReversalNumber!=null?"Reversed by / عكس بواسطة: "+receipt.ReversalNumber:"Posted receipt / سند قبض مرحل";
        if(receipt.ReturnNumber!=null)status+="\nLatest invoice return / آخر مرتجع للفاتورة: "+receipt.ReturnNumber;
        var row=data.Tables["ReceiptHeader"]!.NewRow();
        row["Logo"]=(object?)(CompanyLogoFiles.ReadPath(branch.LogoPath)??CompanyLogoFiles.Read(company))??DBNull.Value;
        row["CompanyName"]=string.IsNullOrWhiteSpace(company?.Name)?branch.Name:company.Name;
        row["CompanyArabic"]=string.IsNullOrWhiteSpace(company?.ArabicName)?branch.ArabicName??"":company.ArabicName;
        row["BranchName"]=branch.Code+" — "+string.Join("\n",new[]{branch.Name,branch.ArabicName}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct());
        row["Contact"]=string.Join(" · ",new[]{branch.Address,branch.Phone,company?.Address,company?.Phone,company?.Email,company?.TaxNumber}.Where(x=>!string.IsNullOrWhiteSpace(x)).Distinct());
        row["CustomerName"]=Display(receipt.CustomerName);
        row["CustomerMobile"]=Display(receipt.CustomerMobile);
        row["ReceiptNumber"]=receipt.Number;
        row["TransactionDate"]=receipt.PostedUtc.AddHours(3);
        row["OriginalInvoice"]=receipt.InvoiceNumber;
        row["PaymentMethod"]=Display(receipt.PaymentCode);
        row["Reference"]=Display(receipt.Reference);
        row["Title"]=receipt.IsReversal?"CUSTOMER RECEIPT REVERSAL / عكس سند قبض العميل":"CUSTOMER PAYMENT RECEIPT / سند قبض العميل";
        row["Status"]=status;
        row["AmountLabel"]=receipt.IsReversal?"Reversed amount (KD) / المبلغ المعكوس":"Received amount (KD) / المبلغ المقبوض";
        row["Amount"]=receipt.IsReversal?-receipt.Amount:receipt.Amount;
        row["WordsEn"]=(receipt.IsReversal?"Minus ":"")+DinarWords.Format(receipt.Amount,false);
        row["WordsAr"]=(receipt.IsReversal?"سالب ":"")+DinarWords.Format(receipt.Amount,true);
        row["PostedBy"]=Display(receipt.PostedBy);
        row["PrintedBy"]=printedBy;
        row["PrintedOn"]=DateTime.UtcNow.AddHours(3);
        row.Table.Rows.Add(row);
        using var report=FixedRdlc.Bind(template,data);
        return report.Render("PDF");
    }
}
