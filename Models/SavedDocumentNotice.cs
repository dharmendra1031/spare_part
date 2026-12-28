using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;
using System.Text.Json;

namespace Garage_spare_parts.Models;

// One committed document identity, normal POST/redirect for Save, JSON only for Save & Print.
public sealed record SavedDocumentNotice(string ControllerName,string ActionName,int Id,Guid Token,bool PdfQuery,bool AutoPrint,
    string? ScopeKey=null,int? ScopeId=null)
{
    public const string Key="SavedDocumentNotice";

    public RouteValueDictionary PrintRoute()
    {
        var route=new RouteValueDictionary(new{id=Id});
        if(PdfQuery)route["pdf"]=true;
        if(ScopeKey is not null && ScopeId.HasValue)route[ScopeKey]=ScopeId.Value;
        return route;
    }

    private static bool IsAjaxPrint(Controller controller,bool print)
        =>print && controller.Request.Headers["X-Requested-With"].ToString()=="XMLHttpRequest";

    public static IActionResult Complete(Controller controller,RedirectToActionResult next,
        string controllerName,string actionName,int id,Guid token,bool canPrint,bool print,
        bool pdfQuery=true,string? scopeKey=null,int? scopeId=null,string? message=null)
    {
        var ajax=IsAjaxPrint(controller,print);
        controller.TempData["Message"]=message??UiText.Pick("Record saved.","تم حفظ السجل.");
        if(!canPrint){controller.TempData.Remove(Key);return next;}
        var saved=new SavedDocumentNotice(controllerName,actionName,id,token,pdfQuery,print&&!ajax,scopeKey,scopeId);
        controller.TempData[Key]=JsonSerializer.Serialize(saved);
        if(!ajax)return next;
        return controller.Json(new{id,token,printUrl=controller.Url.Action(actionName,controllerName,saved.PrintRoute()),
            nextUrl=controller.Url.Action(next.ActionName,next.ControllerName,next.RouteValues)});
    }
}
