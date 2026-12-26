// Shared integer-fils parsing/formatting. Keep each form's existing input grammar;
// only the conversion is shared. SQL still validates and posts authoritative amounts.
(function(root){
    "use strict";
    const fromMatch=m=>m?BigInt(m[1])*1000n+BigInt((m[2]||"").padEnd(3,"0")):null;
    function strict(value){return fromMatch(/^(\d+)(?:\.(\d{1,3}))?$/.exec(String(value)));}
    function bounded(value){return fromMatch(/^(\d{1,15})(?:\.(\d{1,3}))?$/.exec(String(value)));}
    function pos(value){return fromMatch(/^(\d+)(?:\.(\d{0,3}))?$/.exec(String(value).replace(/^\./,"0.")));}
    function bulk(value){
        if(typeof value!=="string" || !/^(?:\d+(?:\.\d{0,3})?|\.\d{1,3})$/.test(value))return null;
        return pos(value);
    }
    function returned(value){
        const match=/^(\d+)(?:\.(\d*))?$/.exec(String(value));
        if(!match)return null;
        const fraction=(match[2]||"").replace(/0+$/,"");
        return fraction.length>3?null:fromMatch([null,match[1],fraction]);
    }
    function format(value){
        const negative=value<0n,n=negative?-value:value;
        return (negative?"-":"")+(n/1000n)+"."+String(n%1000n).padStart(3,"0");
    }
    const api=Object.freeze({strict,bounded,pos,bulk,returned,format});
    if(typeof module!=="undefined"&&module.exports)module.exports=api;
    else root.ErpFils=api;
})(globalThis);
