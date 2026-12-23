using Microsoft.AspNetCore.DataProtection;
using Microsoft.AspNetCore.Authentication;
using Microsoft.Extensions.Caching.Memory;
using System.Security.Cryptography;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Mvc;
using static Store;

[Authorize(Roles="Admin")]
public class BackupsController(Store store,IMemoryCache cache):Controller {
    [HttpGet("/backups")]
    public IActionResult Index(){
        using var db=store.Open();
        ViewBag.Pending=Cmd(db,"SELECT action_name FROM imgr_events WHERE action_name IN ('Backup requested','Backup completed','Backup restored') ORDER BY id DESC LIMIT 1").ExecuteScalar() as string=="Backup requested";
        return View("~/Views/Home/Backups.cshtml",Recovery.Archives());
    }
    static readonly IDataProtector TicketSeal=new EphemeralDataProtectionProvider().CreateProtector("IMGR.Restore.Pending");
    record Ticket(string Actor,string Stamp,string File,string Pass,string Digest);
    string Me=>User.Identity!.Name!;
    string Stamp=>User.FindFirst("stamp")!.Value;
    IActionResult Back(string text){TempData["note"]=text;return Redirect("/backups");}
    [HttpPost("/backups/check"),RequestSizeLimit(8192)]
    public IActionResult CheckArchive(string? file,string? adminPassword,string? recoveryPassword,string? operation){
        if(string.IsNullOrEmpty(file)||string.IsNullOrEmpty(adminPassword)||adminPassword.Length>128||string.IsNullOrEmpty(recoveryPassword)||operation is not ("verify" or "restore"))return Back("Complete all fields.");
        using var db=store.Open();
        if(Cmd(db,"SELECT COUNT(*) FROM imgr_events WHERE actor=@p0 AND action_name='Recovery check failed' AND at_utc>UTC_TIMESTAMP()-INTERVAL 15 MINUTE",Me).ExecuteScalar() is object n&&Convert.ToInt64(n)>=5)return Back("Too many unsuccessful checks. Try again in 15 minutes.");
        var hash=Cmd(db,"SELECT hash_value FROM imgr_users WHERE login=@p0 AND stamp=@p1 AND active=1 AND archived=0 AND role_name='Admin' AND (locked_until IS NULL OR locked_until<=UTC_TIMESTAMP())",Me,Stamp).ExecuteScalar() as string;
        string digest;
        try{
            if(hash==null||Hasher.VerifyHashedPassword(Me,hash,adminPassword)==Microsoft.AspNetCore.Identity.PasswordVerificationResult.Failed)throw new UnauthorizedAccessException();
            digest=Recovery.Inspect(file,recoveryPassword);
        }catch{
            Cmd(db,"INSERT INTO imgr_events(actor,action_name) VALUES(@p0,'Recovery check failed')",Me).ExecuteNonQuery();
            return Back("Could not verify. Check credentials, archive and file permissions. No inventory changed.");
        }
        Cmd(db,"INSERT INTO imgr_events(actor,action_name) VALUES(@p0,@p1)",Me,"Verified "+file).ExecuteNonQuery();
        if(operation=="verify")return Back("Archive authenticated and complete. "+file);
        var token=Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        cache.Set("restore:"+token,new Ticket(Me,Stamp,file,TicketSeal.Protect(recoveryPassword),digest),TimeSpan.FromMinutes(3));
        ViewBag.Token=token;
        return View("~/Views/Home/ConfirmRestore.cshtml",file);
    }
    [HttpPost("/backups/restore"),RequestSizeLimit(8192)]
    public async Task<IActionResult> Restore(string? ticket,string? confirmation){
        var key="restore:"+ticket;
        if(!cache.TryGetValue<Ticket>(key,out var item)||item==null||item.Actor!=Me||item.Stamp!=Stamp)return Back("Confirmation expired. Verify again.");
        cache.Remove(key);
        if(confirmation!="RESTORE")return Back("Restore cancelled. No inventory changed.");
        using var db=store.Open();
        using var gate=new RecordGate(db);
        Cmd(db,"INSERT INTO imgr_events(actor,action_name) VALUES(@p0,'Restore started')",Me).ExecuteNonQuery();
        try{Recovery.Replace(db,Me,item.File,TicketSeal.Unprotect(item.Pass),item.Digest);}
        catch(Exception ex){
            Cmd(db,"INSERT INTO imgr_events(actor,action_name) VALUES(@p0,'Restore not confirmed')",Me).ExecuteNonQuery();
            return Back("Restore not confirmed ("+ex.GetType().Name+"). Check Activity Log and the safety copy before retrying.");
        }
        await HttpContext.SignOutAsync("imgr");
        TempData["note"]="Restore complete. Sign in with the restored account credentials.";
        return Redirect("/login");
    }
    [HttpPost("/backups")]
    public IActionResult Queue(){
        using var db=store.Open();using var gate=new RecordGate(db);
        var last=Cmd(db,"SELECT action_name FROM imgr_events WHERE action_name IN ('Backup requested','Backup completed','Backup restored') ORDER BY id DESC LIMIT 1").ExecuteScalar() as string;
        if(last!="Backup requested"&&Cmd(db,"SELECT 1 FROM imgr_events WHERE action_name='Backup requested' AND at_utc>UTC_TIMESTAMP()-INTERVAL 5 MINUTE LIMIT 1").ExecuteScalar()==null){
            Cmd(db,"INSERT INTO imgr_events(actor,action_name) VALUES(@p0,'Backup requested')",User.Identity!.Name!).ExecuteNonQuery();
            TempData["note"]="Backup queued. Refresh after the next worker run to confirm completion.";
        }else TempData["note"]="Already requested. Allow five minutes between requests.";
        return Redirect("/backups");
    }
}
