using System.Globalization;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Mvc.Controllers;
namespace Garage_spare_parts.Data;

// Change grouping only; decimal separators, precision and accounting values remain unchanged.
public sealed class BranchNumberFormatFilter(AccessControl access):IAsyncResourceFilter
{
 public async Task OnResourceExecutionAsync(ResourceExecutingContext context,ResourceExecutionDelegate next)
 {
  // An error page must remain available even if the database or session is unavailable.
  if(context.ActionDescriptor is ControllerActionDescriptor action &&
     ((action.ControllerName=="Home" && action.ActionName=="Error") ||
      (action.ControllerName=="Account" && action.ActionName=="Denied")))
  {
   await next();
   return;
  }
  var original=CultureInfo.CurrentCulture;
  if(context.HttpContext.User.Identity?.IsAuthenticated==true && await access.CurrentBranchAsync()!=null && !access.GroupDigits)
  {
   var display=(CultureInfo)original.Clone();
   display.NumberFormat.NumberGroupSizes=[0];
   CultureInfo.CurrentCulture=display;
  }
  try { await next(); }
  finally { CultureInfo.CurrentCulture=original; }
 }
}
