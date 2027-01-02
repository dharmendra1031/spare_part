// Server UTC plus elapsed monotonic time. Never use the workstation's time zone.
(() => {
    let interval;
    function initializePosClock(){
    if(interval!=null){window.clearInterval(interval);interval=null;}
    const header=document.querySelector(".pos-counter-meta[data-pos-utc-ms]");
    const date=document.getElementById("pos-kuwait-date"),time=document.getElementById("pos-kuwait-time");
    const saleDate=document.getElementById("pos-sale-date");
    const backdated=document.getElementById("pos-backdated-badge");
    function updateBadge(){
        if(backdated&&saleDate)backdated.hidden=!saleDate.value||saleDate.value>=saleDate.max;
    }
    saleDate?.addEventListener?.("change",updateBadge);
    if(!header||(!saleDate&&(!date||!time)))return;
    const raw=header.dataset.posUtcMs,server=Number(raw);
    if(!raw||!Number.isSafeInteger(server))return;
    const started=performance.now();
    function tick(){
        const local=new Date(server+Math.max(0,performance.now()-started)+3*60*60*1000);
        const iso=local.toISOString();
        if(date)date.textContent=iso.slice(8,10)+"-"+iso.slice(5,7)+"-"+iso.slice(0,4);
        if(time)time.textContent=iso.slice(11,19);
        if(saleDate&&saleDate.max!==iso.slice(0,10)){
            const followsToday=saleDate.value===saleDate.max;
            saleDate.max=iso.slice(0,10);
            if(followsToday){
                saleDate.value=saleDate.max;
                saleDate.dispatchEvent(new Event("change",{bubbles:true}));
            }
        }
        updateBadge();
    }
    tick();
    interval=window.setInterval(tick,1000);
    }
    window.initializePosClock=initializePosClock;
    initializePosClock();
})();
