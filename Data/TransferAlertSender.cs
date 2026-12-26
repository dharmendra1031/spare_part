using Garage_spare_parts.Models;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Net.Mail;
using System.Text.Json;
using System.Text.RegularExpressions;

namespace Garage_spare_parts.Data;

public sealed class TransferAlertSender(IConfiguration config,IHttpClientFactory clients)
{
    private string? Get(string key)=>config["TransferAlerts:"+key];
    private bool Enabled(string key)=>bool.TryParse(Get(key+":Enabled"),out var enabled)&&enabled;
    private int SmtpPort=>int.TryParse(Get("Email:Port")??"587",out var port)?port:0;
    public bool EmailConfigured => Enabled("Email") &&
        !string.IsNullOrWhiteSpace(Get("Email:Host")) &&
        MailAddress.TryCreate(Get("Email:From"),out _) &&
        !string.IsNullOrWhiteSpace(Get("Email:Username")) && !string.IsNullOrWhiteSpace(Get("Email:Password")) &&
        SmtpPort is >0 and <=65535;
    public bool WhatsAppConfigured => Enabled("WhatsApp") &&
        Regex.IsMatch(Get("WhatsApp:GraphVersion")??"","^v[0-9]+\\.[0-9]+$") &&
        Regex.IsMatch(Get("WhatsApp:PhoneNumberId")??"","^[0-9]+$") &&
        Regex.IsMatch(Get("WhatsApp:Template")??"","^[a-z0-9_]+$") &&
        Regex.IsMatch(Get("WhatsApp:Language")??"","^[a-z]{2,3}(_[A-Z]{2})?$") &&
        !string.IsNullOrWhiteSpace(Get("WhatsApp:AccessToken"));

    // Outcome means provider accepted, rejected, rate limited, or ambiguous; never means delivered to phone.
    public async Task<(byte State,string Reason)> SendAsync(TransferAlertDeliveryRow row,TransferAlertMessage m,CancellationToken ct)
    {
        using var timeout=CancellationTokenSource.CreateLinkedTokenSource(ct);
        timeout.CancelAfter(TimeSpan.FromSeconds(25));
        try
        {
            if(row.Channel==1 && EmailConfigured)
            {
                using var mail=new MailMessage(Get("Email:From")!,row.Recipient,
                    "Incoming stock transfer / تحويل مخزون وارد "+m.Number,
                    $"Stock transfer {m.Number} has been posted / تم ترحيل تحويل المخزون.\nFrom / من: {m.FromBranch}\nTo / إلى: {m.ToBranch}\nKuwait time / وقت الكويت: {Date(m)}\nOpen ERP transfer history for details / افتح سجل التحويلات للتفاصيل.");
                using var smtp=new SmtpClient(Get("Email:Host")!,SmtpPort){
                    EnableSsl=true,UseDefaultCredentials=false,
                    Credentials=new NetworkCredential(Get("Email:Username"),Get("Email:Password"))
                };
                await smtp.SendMailAsync(mail,timeout.Token);
                return (2,"SMTP accepted");
            }
            if(row.Channel==2 && WhatsAppConfigured)
            {
                var route=$"https://graph.facebook.com/{Get("WhatsApp:GraphVersion")}/{Get("WhatsApp:PhoneNumberId")}/messages";
                using var request=new HttpRequestMessage(HttpMethod.Post,route);
                request.Headers.Authorization=new AuthenticationHeaderValue("Bearer",Get("WhatsApp:AccessToken"));
                request.Content=JsonContent.Create(WhatsAppPayload(row.Recipient,m,Get("WhatsApp:Template")!,Get("WhatsApp:Language")!));
                using var client=clients.CreateClient("TransferAlerts");
                using var response=await client.SendAsync(request,timeout.Token);
                if(response.StatusCode==HttpStatusCode.TooManyRequests)
                    return row.AttemptCount<3?((byte)0,"rate limited, retry"):((byte)3,"rate limit exhausted");
                if(!response.IsSuccessStatusCode)
                    return (int)response.StatusCode is >=400 and <500?((byte)3,"provider rejected"):((byte)4,"provider outcome unknown");
                using var json=JsonDocument.Parse(await response.Content.ReadAsStringAsync(timeout.Token));
                if(json.RootElement.TryGetProperty("messages",out var messages)&&messages.ValueKind==JsonValueKind.Array&&
                   messages.GetArrayLength()>0&&messages[0].TryGetProperty("id",out var id)&&!string.IsNullOrWhiteSpace(id.GetString()))
                    return (2,"WhatsApp accepted");
                return (4,"response lacked message id");
            }
            return (5,"provider not configured");
        }
        catch(SmtpFailedRecipientException){return (3,"SMTP recipient rejected");}
        catch(Exception e) when(e is SmtpException or HttpRequestException or OperationCanceledException or JsonException or InvalidOperationException or FormatException)
        {return (4,"delivery outcome unknown");}
    }

    private static string Date(TransferAlertMessage m)=>m.PostedUtc.AddHours(3).ToString("dd-MM-yyyy HH:mm",System.Globalization.CultureInfo.InvariantCulture);
    public static object WhatsAppPayload(string recipient,TransferAlertMessage m,string template,string language)=> new
    {
        messaging_product="whatsapp",
        recipient_type="individual",
        to=recipient.TrimStart('+'),
        type="template",
        template=new {name=template,language=new{code=language},components=new[]{
            new {type="body",parameters=new[]{m.Number,m.FromBranch,m.ToBranch,Date(m)}.Select(text=>new{type="text",text}).ToArray()}
        }}
    };
}
