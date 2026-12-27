"""One browser-fixture markup for the production shared Inventory picker."""
from pathlib import Path

def picker_dialog(cost=True):
    view=(Path(__file__).resolve().parent.parent/'Views/Shared/_TransactionProductDialog.cshtml').read_text(encoding='utf-8')
    for selector in ['transaction-product-dialog','data-picker-query','data-picker-brand-filter','data-picker-results',
                     'data-picker-prev','data-picker-next','data-picker-close','data-picker-go','data-picker-cost']:
        assert selector in view, selector
    cost_col='<th>Cost price (KD)</th>' if cost else ''
    return f'''<dialog id="transaction-product-dialog" class="stock-product-dialog" data-picker-cost="{str(cost).lower()}" data-loading="Loading" data-empty="Empty" data-error="Error" data-out-of-stock="Out of stock">
    <div class="stock-dialog-heading"><h2>Select product</h2><button type="button" data-picker-close>×</button></div>
    <div class="stock-dialog-search"><input data-picker-query type="search"><select data-picker-brand-filter><option value="">All brands</option><option value="1">Brand A</option><option value="2">Brand B</option></select><button type="button" data-picker-go>Search</button></div>
    <p role="status" data-picker-status hidden></p><div class="table-scroll stock-dialog-results"><table class="data-table"><thead><tr><th>#</th><th>Barcode</th><th>Brand</th><th>Part Number</th><th>Unit</th>{cost_col}<th>Available Stock</th><th>Selling Price (KD)</th></tr></thead><tbody data-picker-results></tbody></table></div>
    <div class="pager"><button type="button" data-picker-prev>Previous</button><span data-picker-page>1</span><button type="button" data-picker-next>Next</button></div></dialog>'''
