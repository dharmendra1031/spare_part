// Shared visual renderer; posting, stock checks and picking remain in each form.
(function(root){
        function catalogQuantity(p,balance,format){
            const piece=["PCS","PIECE","PIECES"].includes(String(p.unit||"").trim().toUpperCase());
            return (piece && balance%1000n===0n?String(balance/1000n):format(balance))+(p.unit?" "+p.unit:"");
        }
        function card(p,compact,{balance:itemBalance,stockTracked,stockCheck,labels:labels,currency,add,format,milli}){
            const b=document.createElement("button");b.type="button";b.className="pos-product-card";
            b.dataset.productId=String(p.id);
            const picture=document.createElement("div");picture.className="pos-product-picture";
            const fallback=document.createElement("span");fallback.className="pos-product-icon";fallback.setAttribute("aria-hidden","true");fallback.textContent="⚙";
            picture.append(fallback);
            if(p.image){
                const img=document.createElement("img");img.alt="";img.loading="lazy";img.src=p.image;
                img.addEventListener("load",()=>{fallback.hidden=true;});
                img.addEventListener("error",()=>img.remove());picture.append(img);
            }
            const name=document.createElement("strong");name.className="pos-product-name";name.textContent=p.partNumber||p.name;name.title=name.textContent;
            if(compact){
                b.classList.add("pos-compact-row");
                const cell=(className,text)=>{
                    const c=document.createElement("span");c.className=className;c.textContent=text;c.title=text;return c;
                };
                const brand=cell("pos-compact-brand",[p.brand,p.oemNumber?labels.oemLabel+": "+p.oemNumber:null].filter(Boolean).join(" · ")||"—");
                const barcode=cell("pos-compact-barcode",(p.barcode||"").trim()||"—");barcode.dir="ltr";
                const balance=itemBalance(p);
                const quantity=stockTracked&&balance!==null?(balance===0n?labels.outOfStock:catalogQuantity(p,balance,format)):"—";
                const stock=cell("pos-compact-stock",quantity);stock.dir="auto";
                if(stockTracked && balance!==null && balance<=0n)stock.classList.add("pos-compact-empty");
                b.classList.toggle("is-out-of-stock",stockTracked&&stockCheck&&(balance===null||balance<=0n));
                const price=cell("pos-compact-price",milli(p.rate)<=0n?labels.priceNotSet:currency+" "+p.rate);price.dir="auto";
                b.append(picture,name,brand,barcode,stock,price);
                return b;
            }
            const meta=document.createElement("span");meta.className="pos-product-meta";
            const unit=document.createElement("span");unit.className="pos-product-code";unit.textContent=p.unit??"";
            const barcode=document.createElement("span");barcode.className="pos-product-barcode";barcode.dir="ltr";
            barcode.textContent=(p.barcode||"").trim()||"—";
            barcode.title=labels.barcodeLabel+": "+barcode.textContent;
            if(p.brand||p.oemNumber){
                const details=document.createElement("span");details.className="pos-product-code";
                details.textContent=[p.brand,p.oemNumber?labels.oemLabel+": "+p.oemNumber:null].filter(Boolean).join(" · ");
                details.title=details.textContent;
                meta.append(details);
            }
            meta.append(unit,barcode);
            const price=document.createElement("span");price.className="pos-product-price";price.textContent=milli(p.rate)<=0n?labels.priceNotSet:currency+" "+p.rate;
            b.append(picture,name,meta,price);
            if(stockTracked){
                const stock=document.createElement("span");stock.className="pos-product-stock";
                const balance=itemBalance(p);
                stock.textContent=balance===null?"—":balance===0n?labels.outOfStock:(balance<0n?(labels.negativeStockLabel||labels.available):labels.available)+": "+catalogQuantity(p,balance,format);
                stock.classList.toggle("pos-stock-negative",balance!==null&&balance<0n);
                b.classList.toggle("is-out-of-stock",stockCheck&&(balance===null||balance<=0n));
                b.append(stock);
            }
            if(add){
                const action=document.createElement("span");action.className="pos-product-add";
                action.textContent=labels.addLabel;b.append(action);
            }
            return b;
        }
        function listHeading(labels){
            const heading=document.createElement("div");heading.className="pos-compact-heading";
            for(const label of labels){
                const cell=document.createElement("span");cell.textContent=label;heading.append(cell);
            }
            return heading;
        }
        function comparisonTable(items,lowest,{labels,compareLabels,balance:itemBalance,stockTracked,milli,format}){
            const table=document.createElement("table");table.className="data-table pos-compare-table";
            const head=document.createElement("thead"),heading=document.createElement("tr");
            for(const label of [compareLabels.brandLabel,compareLabels.partLabel,compareLabels.priceLabel,compareLabels.qtyLabel]){
                const th=document.createElement("th");th.scope="col";th.textContent=label;heading.append(th);
            }
            head.append(heading);
            const body=document.createElement("tbody");
            for(const p of items){
                const row=document.createElement("tr");row.dataset.productId=String(p.id);
                const brand=document.createElement("td");brand.textContent=p.brand||"—";
                const part=document.createElement("td"),pick=document.createElement("button");
                pick.type="button";pick.className="pos-compare-pick";pick.textContent=p.partNumber||p.name;pick.title=labels.addLabel;
                part.append(pick);
                const price=document.createElement("td");price.className="pos-compare-number";price.dir="ltr";
                price.textContent=milli(p.rate)<=0n?labels.priceNotSet:p.rate;
                const qty=document.createElement("td");qty.className="pos-compare-number";qty.dir="ltr";
                const balance=itemBalance(p);
                qty.textContent=balance===null?"—":catalogQuantity(p,balance,format);
                if(stockTracked && balance!==null && balance<=0n)qty.classList.add("pos-compare-zero");
                if(lowest!==null && milli(p.rate)===lowest)row.classList.add("pos-compare-low");
                row.append(brand,part,price,qty);body.append(row);
            }
            table.append(head,body);return table;
        }
        function comparisonResults(items,options){
            const {labels,compareLabels,currency,milli,format}=options;
            const el=(tag,className,text)=>{
                const node=document.createElement(tag);node.className=className;
                if(text!==undefined)node.textContent=text;
                return node;
            };
            const valued=items.map(p=>({p,rate:milli(p.rate)})).filter(x=>x.rate>0n);
            valued.sort((a,b)=>a.rate===b.rate?0:a.rate<b.rate?-1:1);
            const low=valued[0],high=valued[valued.length-1];
            const samePart=items.every(p=>String(p.partNumber||p.name||"").trim().toLowerCase()===String(items[0].partNumber||items[0].name||"").trim().toLowerCase());
            const label=p=>samePart?(p.brand||"—"):[p.brand,p.partNumber||p.name].filter(Boolean).join(" · ")||"—";
            const layout=el("div","pos-compare-layout");
            const panel=el("section","pos-compare-panel");
            const header=el("div","pos-compare-heading"),leftTitle=el("div","pos-compare-heading-copy");
            leftTitle.append(el("h3","pos-compare-title",compareLabels.tableTitle),el("p","pos-compare-hint",compareLabels.tableHint));
            header.append(leftTitle,el("span","pos-compare-count",items.length+" "+compareLabels.itemsLabel));
            panel.append(header,comparisonTable(items,low?.rate??null,options));
            const chart=el("section","pos-compare-chart");
            chart.append(el("h3","pos-compare-title",compareLabels.chartTitle));
            const pageDescription=compareLabels.chartCurrentPage+" · "+currency;
            chart.append(el("p","pos-compare-hint",samePart?compareLabels.chartSamePart+" · "+pageDescription:pageDescription));
            if(!low || !high){
                chart.append(el("p","pos-compare-chart-empty",compareLabels.chartNoPrice));
            }else{
                const stats=el("div","pos-compare-stats");
                for(const [entry,caption,key] of [[low,compareLabels.chartLow,"low"],[high,compareLabels.chartHigh,"high"]]){
                    const stat=el("div","pos-compare-stat pos-compare-"+key);
                    const amount=el("strong","pos-compare-stat-value",format(entry.rate));amount.dir="ltr";
                    stat.append(el("span","pos-compare-stat-label",caption),amount,el("span","pos-compare-stat-name",label(entry.p)));
                    stats.append(stat);
                }
                chart.append(stats);
                const bars=el("div","pos-compare-bars");
                bars.setAttribute("aria-label",compareLabels.chartTitle);
                for(const {p,rate} of valued){
                    const row=el("div","pos-compare-bar-row");
                    const name=el("span","pos-compare-bar-label",label(p));name.title=label(p);
                    const track=el("span","pos-compare-bar-track");track.setAttribute("aria-hidden","true");
                    const bar=el("span","pos-compare-bar");
                    if(low.rate!==high.rate){if(rate===low.rate)bar.classList.add("is-low");if(rate===high.rate)bar.classList.add("is-high");}
                    // All bars share a zero baseline and the highest configured price on this page.
                    bar.style.inlineSize=(Number(rate*10000n/high.rate)/100)+"%";
                    track.append(bar);
                    const value=el("strong","pos-compare-bar-value",format(rate));value.dir="ltr";
                    row.append(name,track,value);bars.append(row);
                }
                chart.append(bars);
                const axis=el("div","pos-compare-axis");
                axis.append(el("span","","0"),el("span","",format(high.rate)+" "+currency));
                chart.append(axis);
            }
            chart.append(el("p","pos-compare-chart-note",compareLabels.chartNote));
            layout.append(panel,chart);return layout;
        }
    root.PosProductCards=Object.freeze({card,listHeading,quantity:catalogQuantity,comparisonResults});
})(window);
