using Microsoft.AspNetCore.Mvc;
using System.Text.Json;

namespace Garage_spare_parts.Models;

// Server-issued one-time print reference. Only an already committed document is recorded.
public sealed record SavedDocumentNotice(string ControllerName,string ActionName,int Id,Guid Token,bool PdfQuery,bool AutoPrint,
    string? ScopeKey=null,int? ScopeId=null)
{
    public const string Key="SavedDocumentNotice";
    public static void Set(Controller controller,string controllerName,string actionName,int id,Guid token,bool canPrint,bool autoPrint,
        bool pdfQuery=true,string? scopeKey=null,int? scopeId=null)
    {
        controller.TempData["Message"]=UiText.Pick("Record saved.","تم حفظ السجل.");
        if(canPrint)controller.TempData[Key]=JsonSerializer.Serialize(new SavedDocumentNotice(controllerName,actionName,id,token,pdfQuery,autoPrint,scopeKey,scopeId));
    }
}
