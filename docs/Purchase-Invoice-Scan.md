# Free offline purchase invoice scanning

Direct Purchase has one **Scan / Import Invoice** button. Upload a JPEG, PNG,
PDF (one selected page per purchase), or a simple .xlsx workbook. The recognized
rows are only a draft. Exact active Part No./Brand matches fill the ordinary
purchase grid; low-confidence, ambiguous, unknown, duplicate and inconsistent
rows require manual review. The original printed amount stays separate from
calculated purchase totals, and the operator must confirm all rows before
the existing Save / Save & Print path can post. No new database tables, payment
logic, stock logic or cloud AI API.

## Windows setup (once on each host)

Install Python 3.12 x64; create a local virtual environment outside the website.
Run from the checkout or published folder:

```powershell
py -3.12 -m venv C:\Ocr\Purchase
C:\Ocr\Purchase\Scripts\python.exe -m pip install -r .\Tools\PurchaseInvoiceOcr.requirements.txt
```

Set the existing site's configuration value `PurchaseInvoiceOcr:Python` to
`C:\\Ocr\\Purchase\\Scripts\\python.exe` (JSON escaping), or set the equivalent
`PurchaseInvoiceOcr__Python` environment variable for the IIS application pool.
Keep the script `Tools/PurchaseInvoiceOcr.py` with the publish. Configure the app
pool's read/execute access to the venv. Do not expose the virtual environment or
temporary invoices via the website. Restart the site after configuring.
Model files come with the pinned RapidOCR wheel; recognition runs locally on CPU.
Uploaded file is removed from temporary storage after recognition; no documents
are sent to a third-party AI service. If the scanner is not configured, normal
manual purchase and Excel import remain available.

## Input and review

- 10 MB upload, one PDF page at a time (1–100), max 100 products per purchase.
- Scan layouts with printed Part No./Brand/Qty/Rate/Amount or combined descriptions.
  A different layout, rotated scan, handwriting, discount or VAT line may need manual
  correction. Do not assume OCR is accurate just because totals match.
- Excel first worksheet: required Part No., Qty, Cost Price; optional Brand,
  Description, Amount. Header in first 10 rows. Choose supplier and enter invoice
  reference/date/payment/printed total from the original if absent.
- Select each supplier and invoice separately when a PDF contains different invoices.
  Never merge different buyers/suppliers. Multi-page invoices must have their remaining
  rows manually added before review and posting.
- The supplier invoice reference, tax/discount details and actual payment method still
  require checking; an unreadable date stays blank and must be entered manually.
  Internal product codes and barcodes are not treated as supplier part numbers.
  Branded products must match the printed brand or the exact brand prefix in a
  combined description; ambiguous or unmatched products require review.
  No supplier/product is created automatically.
- The same supplier invoice reference is rejected company-wide, including
  across branches, for both manual and scanned purchases. Different suppliers
  may use the same reference. The existing unique SQL index and atomic posting
  transaction remain authoritative.
