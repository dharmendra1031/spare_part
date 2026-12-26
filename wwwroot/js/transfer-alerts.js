(() => {
    const root=document.getElementById("transfer-alerts");
    if(!root)return;
    const badge=document.getElementById("transfer-alert-badge"),list=document.getElementById("transfer-alert-list"),
        message=document.getElementById("transfer-alert-message"),read=document.getElementById("transfer-alert-read");
    const branch=Number(root.dataset.branch);
    let latest=0,busy=false,marking=false,previous=null,toastTimer;
    const toast=document.getElementById("transfer-alert-toast");
    const feed=new URL(root.dataset.feed,location.origin);feed.searchParams.set("branch",String(branch));
    async function refresh(){
        if(busy||marking||document.hidden)return;
        busy=true;read.disabled=true;
        try{
            const response=await fetch(feed,{cache:"no-store",headers:{Accept:"application/json"}});
            if(!response.ok || response.redirected)throw Error();
            const data=await response.json();
            if(data.branch!==branch||!Array.isArray(data.items))throw Error();
            latest=data.latest;
            badge.hidden=data.unread===0;
            badge.textContent=data.unread>99?"99+":String(data.unread);
            read.disabled=!latest||data.unread===0;
            list.replaceChildren();
            for(const row of data.items){
                const url=new URL(row.url,location.origin);
                if(url.origin!==location.origin)continue;
                const li=document.createElement("li"),a=document.createElement("a"),title=document.createElement("strong"),description=document.createElement("small");
                li.classList.toggle("is-unread",row.unread);
                a.href=url.href;title.textContent=row.number;description.textContent=root.dataset.from+" "+row.from+" · "+row.date;
                a.append(title,description);li.append(a);list.append(li);
            }
            message.textContent=data.items.length?(data.unread>0?root.dataset.new+": "+data.unread:""):root.dataset.empty;
            if(previous!==null&&data.unread>previous){
                badge.animate?.([{transform:"scale(1)"},{transform:"scale(1.3)"},{transform:"scale(1)"}],{duration:400});
                if(toast){
                    toast.textContent=root.dataset.new+": "+data.unread;toast.hidden=false;
                    clearTimeout(toastTimer);toastTimer=setTimeout(()=>{toast.hidden=true;},6000);
                }
            }
            previous=data.unread;
        }catch{message.textContent=root.dataset.error;read.disabled=!latest||!previous;}
        finally{busy=false;}
    }
    read.addEventListener("click",async()=>{
        if(marking||!latest||busy)return;
        marking=true;read.disabled=true;
        try{
            const token=document.querySelector('#transfer-alert-token input[name="__RequestVerificationToken"]');
            if(!token)throw Error();
            const body=new URLSearchParams({branch:String(branch),through:String(latest),__RequestVerificationToken:token.value});
            const r=await fetch(root.dataset.read,{method:"POST",body,headers:{Accept:"application/json"}});
            if(!r.ok||r.redirected)throw Error();
        }catch{message.textContent=root.dataset.error;}
        finally{marking=false;await refresh();}
    });
    root.addEventListener("toggle",()=>{if(root.open)refresh();});
    document.addEventListener("visibilitychange",()=>{if(!document.hidden)refresh();});
    refresh();setInterval(refresh,5000);
})();
