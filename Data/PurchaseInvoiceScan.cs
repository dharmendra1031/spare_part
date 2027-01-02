using System.Diagnostics;
using System.Globalization;
using System.Text.Json;
using ClosedXML.Excel;
using Garage_spare_parts.Models;

namespace Garage_spare_parts.Data;

public static class PurchaseInvoiceScan
{
    public const int MaximumBytes=10*1024*1024;
    private static readonly SemaphoreSlim ScanLock=new(1,1);

    public static async Task<ScannedPurchaseInvoice> ReadAsync(IFormFile file,int page,IConfiguration config,CancellationToken ct)
    {
        if(file.Length is <=0 or >MaximumBytes || page is <1 or >100)
            throw new InvalidDataException("Choose a file up to 10 MB and page 1–100.");
        var directory=Path.Combine(Path.GetTempPath(),"purchase-scan-"+Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
            await using var stream=file.OpenReadStream();
            var header=new byte[8];
            if(await stream.ReadAtLeastAsync(header,8,false,ct)<8)
                throw new InvalidDataException("Invalid scan.");
            var extension=header.AsSpan(0,5).SequenceEqual("%PDF-"u8)?".pdf":
                header.AsSpan(0,3).SequenceEqual(new byte[]{255,216,255})?".jpg":
                header.AsSpan().SequenceEqual(new byte[]{137,80,78,71,13,10,26,10})?".png":
                header.AsSpan(0,4).SequenceEqual("PK\u0003\u0004"u8)&&
                Path.GetExtension(file.FileName).Equals(".xlsx",StringComparison.OrdinalIgnoreCase)?".xlsx":null;
            if(extension==null)throw new InvalidDataException("Choose a PDF, JPEG, PNG or Excel (.xlsx) file.");
            var path=Path.Combine(directory,"invoice"+extension);
            await using(var output=File.Create(path))
            {
                await output.WriteAsync(header,ct);
                await stream.CopyToAsync(output,ct);
            }
            if(extension==".xlsx")
            {
                if(page!=1)throw new InvalidDataException("Excel imports the first worksheet.");
                try {return ReadExcel(path);}
                catch(InvalidDataException){throw;}
                catch(Exception ex) when(ex is not OutOfMemoryException and not OperationCanceledException)
                {throw new InvalidDataException("Unable to read the Excel workbook. Check its format.",ex);}
            }
            if(extension!=".pdf"&&page!=1)
                throw new InvalidDataException("An image has only one page.");

            if(!await ScanLock.WaitAsync(TimeSpan.FromSeconds(5),ct))
                throw new InvalidDataException("Scanner is busy. Try again shortly.");
            try
            {
                var script=Path.Combine(AppContext.BaseDirectory,"Tools","PurchaseInvoiceOcr.py");
                var python=config["PurchaseInvoiceOcr:Python"];
                if(string.IsNullOrWhiteSpace(python)||!File.Exists(script))
                    throw new InvalidDataException("Offline scanner is not installed. Contact your administrator.");
                var start=new ProcessStartInfo(python){UseShellExecute=false,CreateNoWindow=true,
                    RedirectStandardOutput=true,RedirectStandardError=true,StandardOutputEncoding=System.Text.Encoding.UTF8};
                start.ArgumentList.Add(script);
                start.ArgumentList.Add(path);
                start.ArgumentList.Add(page.ToString(CultureInfo.InvariantCulture));
                start.Environment["PYTHONUTF8"]="1";
                using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
                timeout.CancelAfter(TimeSpan.FromSeconds(90));
                using var process=Process.Start(start)??throw new InvalidDataException("Offline scanner could not start.");
                try
                {
                    var output=process.StandardOutput.ReadToEndAsync(timeout.Token);
                    var error=process.StandardError.ReadToEndAsync(timeout.Token);
                    await process.WaitForExitAsync(timeout.Token);
                    var json=await output;
                    _=await error; // Do not log or expose private invoice contents.
                    if(process.ExitCode!=0||json.Length>500_000)
                        throw new InvalidDataException("Unable to read the scan. Check page number, image quality and scanner installation.");
                    return JsonSerializer.Deserialize<ScannedPurchaseInvoice>(json,
                        new JsonSerializerOptions(JsonSerializerDefaults.Web))??throw new InvalidDataException("No invoice found.");
                }
                finally
                {
                    if(!process.HasExited){process.Kill(true);await process.WaitForExitAsync();}
                }
            }
            catch(System.ComponentModel.Win32Exception)
            { throw new InvalidDataException("Offline scanner is not installed. Contact your administrator."); }
            catch(OperationCanceledException) when(!ct.IsCancellationRequested)
            { throw new InvalidDataException("Scan timed out. Try a clearer image or scan one page."); }
            catch(JsonException)
            { throw new InvalidDataException("Unable to read the scan. Try another image."); }
            finally { ScanLock.Release(); }
        }
        finally { Directory.Delete(directory,true); }
    }

    private static ScannedPurchaseInvoice ReadExcel(string path)
    {
        // Bounded ZIP expansion before opening the workbook.
        using(var archive=System.IO.Compression.ZipFile.OpenRead(path))
            if(archive.Entries.Count>1000||archive.Entries.Sum(e=>e.Length)>64L*1024*1024)
                throw new InvalidDataException("Excel workbook is too large.");
        using var workbook=new XLWorkbook(path);
        var sheet=workbook.Worksheets.First();
        var scan=new ScannedPurchaseInvoice();
        var headers=new Dictionary<string,int>(StringComparer.OrdinalIgnoreCase);
        var heading=0;
        for(var row=1;row<=Math.Min(10,sheet.LastRowUsed()?.RowNumber()??0);row++)
        {
            headers.Clear();
            for(var col=1;col<=Math.Min(40,sheet.LastColumnUsed()?.ColumnNumber()??0);col++)
                headers.TryAdd(Normalize(sheet.Cell(row,col).GetString()),col);
            if(Find("PARTNO","PARTNUMBER","ITEMCODE")>0&&Find("QTY","QUANTITY")>0&&Find("COSTPRICE","UPRICE","UNITPRICE","RATE")>0)
            {heading=row;break;}
        }
        if(heading==0)throw new InvalidDataException("Excel columns must include Part No., Qty and Cost Price.");
        if((sheet.LastRowUsed()?.RowNumber()??0)>1000)throw new InvalidDataException("Excel has too many rows.");
        var part=Find("PARTNO","PARTNUMBER","ITEMCODE");var qty=Find("QTY","QUANTITY");
        var rate=Find("COSTPRICE","UPRICE","UNITPRICE","RATE");var brand=Find("BRAND");
        var desc=Find("DESCRIPTION","PARTNAME","PRODUCTNAME");var amount=Find("AMOUNT","TOTAL","LINEAMOUNT");
        for(var row=heading+1;row<=(sheet.LastRowUsed()?.RowNumber()??0);row++)
        {
            var identifier=sheet.Cell(row,part).GetFormattedString().Trim();
            if(identifier.Length==0)continue;
            if(Normalize(identifier) is "TOTAL" or "GRANDTOTAL")break;
            if(scan.Rows.Count>=100)throw new InvalidDataException("Maximum 100 products per purchase.");
            var q=CellNumber(sheet.Cell(row,qty));var r=CellNumber(sheet.Cell(row,rate));
            var qValid=TryNumber(q,out var qn);var rValid=TryNumber(r,out var rn);
            var valid=qValid&&rValid;
            scan.Rows.Add(new ScannedPurchaseLine{PartNumber=identifier,Brand=brand>0?sheet.Cell(row,brand).GetString():"",
                Description=desc>0?sheet.Cell(row,desc).GetString():"",Quantity=q,Rate=r,
                Amount=amount>0?CellNumber(sheet.Cell(row,amount)):valid?decimal.Round(qn*rn,3,MidpointRounding.AwayFromZero).ToString(CultureInfo.InvariantCulture):"",
                Confidence=1});
        }
        scan.Warnings.Add("Verify supplier, invoice number, date, payment and printed total against the original bill.");
        return scan;
        int Find(params string[] names)=>names.Select(name=>headers.GetValueOrDefault(name)).FirstOrDefault(n=>n>0);
    }

    private static string CellNumber(IXLCell cell)=>cell.TryGetValue<decimal>(out var number)
        ?number.ToString(CultureInfo.InvariantCulture):cell.GetString().Trim();

    public static bool TryNumber(string? text,out decimal value)=>
        decimal.TryParse(text,NumberStyles.AllowDecimalPoint,CultureInfo.InvariantCulture,out value)
        && value>=0 && value<=999999999999m && decimal.Round(value,3)==value;

    public static string Normalize(string? text)=>new((text??"").ToUpperInvariant().Where(char.IsLetterOrDigit).ToArray());

    public static string PartKey(string? text)=>string.Join(" ",(text??"").Trim().ToUpperInvariant().Split((char[]?)null,StringSplitOptions.RemoveEmptyEntries));
}
