using System.Data;
using Garage_spare_parts.Data;
using Garage_spare_parts.Models;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Data.SqlClient;
using Microsoft.EntityFrameworkCore;

namespace Garage_spare_parts.Controllers;

[Authorize]
public sealed class MasterDeleteController(AppDbContext db,AccessControl access):Controller
{
    private async Task<bool> Allowed(MasterDeleteTarget target) =>
        target.Operational ? await access.IsAdminAsync() && await access.CanAsync("Settings","Settings") :
        (target.Kind!=LookupKind.Country || await db.BusinessSettings.AnyAsync(x=>x.Id==1&&x.SpareParts))
        && await access.CanAsync(target.PermissionModule,"View") && await access.CanAsync(target.PermissionModule,"Delete");

    private int BranchId => HttpContext.Session.GetInt32("BranchId")!.Value;

    private Task<MasterDeleteRow?> Find(MasterDeleteTarget target,int id,CancellationToken ct)
    {
        // Table and column names are exclusively from the fixed catalogue; all request values are parameters.
        var code="[Code]";
        var name="[Name]";
        var kind=target.Kind.HasValue?" AND [Kind]=@kind":target.Operational?" AND BranchId=@branch":"";
        var sql=$"SELECT Id,{code} AS Code,{name} AS Name,RowVersion FROM dbo.[{target.Table}] WHERE Id=@id{kind}";
        return db.Database.SqlQueryRaw<MasterDeleteRow>(sql,new SqlParameter("@id",id),new SqlParameter("@kind",(int?)target.Kind??0),new SqlParameter("@branch",BranchId)).SingleOrDefaultAsync(ct);
    }

    private IActionResult Back(MasterDeleteTarget target) =>
        RedirectToAction("Index",target.Controller,new {kind=target.Kind});

    [HttpGet]
    public async Task<IActionResult> Confirm(string module,int id,CancellationToken ct)
    {
        var target=MasterDeleteTarget.Find(module);
        if(!ModelState.IsValid || target==null || id<=0) return BadRequest();
        if(!await Allowed(target)) return Forbid();
        var row=await Find(target,id,ct);
        return row==null?NotFound():View(new MasterDeletePage(target,row));
    }

    [HttpPost,ValidateAntiForgeryToken]
    public async Task<IActionResult> Delete(string module,int id,byte[]? version,bool confirmed,CancellationToken ct)
    {
        var target=MasterDeleteTarget.Find(module);
        if(!ModelState.IsValid || target==null || id<=0 || version is not {Length:8} || !confirmed) return BadRequest();
        if(!await Allowed(target)) return Forbid();
        await using var tx=await db.Database.BeginTransactionAsync(IsolationLevel.Serializable,ct);
        try
        {
            if(target.Kind==LookupKind.Country&&!await MasterDuplicateRules.LockAsync(db,"Products",ct))return Conflict();
            var scope=target.Operational?"PosTerminals":target.Module=="Branches"?"Branches":(target.Kind is LookupKind.PaymentType or LookupKind.Country)?"Lookups":null;
            if(scope!=null&&!await MasterDuplicateRules.LockAsync(db,scope,ct))return Conflict();
            var row=await Find(target,id,ct);
            if(row==null) return NotFound();
            if(!row.RowVersion.SequenceEqual(version))
            {
                TempData["MasterDeleteError"]=UiText.Pick("Record changed. Reopen it before deleting.","تم تعديل السجل. افتحه مجدداً قبل الحذف.");
                return Back(target);
            }
            if(target.ProtectedCode(row.Code) || (target.Module=="Branches" && HttpContext.Session.GetInt32("BranchId")==id))
            {
                TempData["MasterDeleteError"]=UiText.Pick("This system record cannot be deleted.","لا يمكن حذف سجل النظام هذا.");
                return Back(target);
            }
            if((target.Module=="Branches" && await db.Branches.AnyAsync(x=>x.Id==id&&x.Active,ct) && !await db.Branches.AnyAsync(x=>x.Id!=id&&x.Active,ct)) || (target.Kind==LookupKind.PaymentType && await db.Lookups.AnyAsync(x=>x.Id==id&&x.Kind==LookupKind.PaymentType&&x.Active&&x.Code!="CREDIT",ct) && !await db.Lookups.AnyAsync(x=>x.Id!=id&&x.Kind==LookupKind.PaymentType&&x.Active&&x.Code!="CREDIT",ct))){TempData["MasterDeleteError"]=UiText.Pick("Keep at least one active branch or non-credit payment type.","احتفظ بفرع نشط أو طريقة دفع غير آجلة نشطة واحدة على الأقل.");return Back(target);}
            if(target.Kind==LookupKind.Country && await db.Products.AnyAsync(x=>x.OriginCountry==row.Name,ct))
            {
                TempData["MasterDeleteError"]=UiText.Pick("Country is used by products. Deactivate it instead.","هذا البلد مستخدم في الأصناف. عطله بدلاً من الحذف.");
                return Back(target);
            }
            if(target.Operational)
            {
                // Preserve at least one active billing counter.
                var canRemove=await db.PosTerminals.AnyAsync(x=>x.BranchId==BranchId && x.Id!=id && x.Active,ct);
                if(!canRemove)
                {
                    TempData["MasterDeleteError"]=UiText.Pick("Configure another active billing counter before deleting.","اضبط جهاز نقطة بيع نشطاً آخر قبل الحذف.");
                    return Back(target);
                }
            }
            // Fail closed if a deployment has altered referential integrity to allow cascades or disabled constraints.
            var unsafeKeys=await db.Database.SqlQuery<int>($"""
                SELECT COUNT(*) AS Value FROM sys.foreign_keys
                WHERE referenced_object_id=OBJECT_ID({"dbo."+target.Table})
                AND (delete_referential_action<>0 OR is_disabled=1 OR is_not_trusted=1)
                """).SingleAsync(ct);
            if(unsafeKeys!=0)
            {
                TempData["MasterDeleteError"]=UiText.Pick("Database references must be protected before deleting.","يجب حماية مراجع قاعدة البيانات قبل الحذف.");
                return Back(target);
            }
            // Explicit constant SQL for each allowed table. Request values remain parameters.
            var deleteSql=target.Table switch
            {
                "Branches"=>"DELETE FROM dbo.Branches WHERE Id=@id AND RowVersion=@version",
                "Customers"=>"DELETE FROM dbo.Customers WHERE Id=@id AND RowVersion=@version",
                "Suppliers"=>"DELETE FROM dbo.Suppliers WHERE Id=@id AND RowVersion=@version",
                "Products"=>"DELETE FROM dbo.Products WHERE Id=@id AND RowVersion=@version",
                "Lookups"=>"DELETE FROM dbo.Lookups WHERE Id=@id AND RowVersion=@version AND Kind=@kind",
                "PosTerminals"=>"DELETE FROM dbo.PosTerminals WHERE Id=@id AND RowVersion=@version AND BranchId=@branch",
                _=>throw new InvalidOperationException("Unsupported master table.")
            };
            var count=await db.Database.ExecuteSqlRawAsync(
                deleteSql,
                new object[]{new SqlParameter("@id",id),new SqlParameter("@version",SqlDbType.Binary,8){Value=version},new SqlParameter("@kind",(int?)target.Kind??0),new SqlParameter("@branch",BranchId)},ct);
            if(count!=1)
            {
                TempData["MasterDeleteError"]=UiText.Pick("Record changed. Reopen it before deleting.","تم تعديل السجل. افتحه مجدداً قبل الحذف.");
                return Back(target);
            }
            db.AccessAudits.Add(new AccessAudit {ActorId=access.UserId,TargetId=id,TargetType=target.Controller,
                Action="Master permanently deleted",Details=System.Text.Json.JsonSerializer.Serialize(new {target.Module,row.Code,row.Name,BranchId=HttpContext.Session.GetInt32("BranchId")}),ChangedUtc=DateTime.UtcNow});
            await db.SaveChangesAsync(ct);
            await tx.CommitAsync(ct);
            TempData["Message"]=UiText.Pick("Record permanently deleted.","تم حذف السجل نهائياً.");
        }
        catch(SqlException e) when(e.Number is 547 or 1205 or 1222)
        {
            TempData["MasterDeleteError"]=UiText.Pick("Cannot delete a linked or busy record. Keep its history and deactivate it instead, or retry if busy.","لا يمكن حذف سجل مرتبط أو مشغول. احتفظ بسجله وعطله أو أعد المحاولة.");
        }
        return Back(target);
    }
}
