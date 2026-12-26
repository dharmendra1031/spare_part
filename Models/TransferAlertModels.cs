using System.ComponentModel.DataAnnotations;

namespace Garage_spare_parts.Models;

public sealed class TransferAlertRecipientInput
{
    public int UserId { get; set; }
    public bool InApp { get; set; }
    [EmailAddress,StringLength(150)] public string? Email { get; set; }
    public bool WhatsAppEnabled { get; set; }
    public bool Enabled => InApp || WhatsAppEnabled || !string.IsNullOrWhiteSpace(Email);
}
public sealed class TransferAlertRecipientOption
{
    public int UserId { get; set; }
    public string DisplayName { get; set; }="";
    public string? Mobile { get; set; }
    public string? Email { get; set; }
    public bool InApp { get; set; }
    public bool WhatsAppEnabled { get; set; }
}
public sealed class IncomingTransferAlert
{
    public int VoucherId { get; set; }
    public string Number { get; set; }="";
    public string FromBranch { get; set; }="";
    public DateTime CreatedUtc { get; set; }
    public bool Unread { get; set; }
}
public sealed class TransferAlertDeliveryRow
{
    public long Id { get; set; }
    public int VoucherId { get; set; }
    public int UserId { get; set; }
    public byte Channel { get; set; }
    public string Recipient { get; set; }="";
    public int AttemptCount { get; set; }
}
public sealed class TransferAlertMessage
{
    public string Number { get; set; }="";
    public string FromBranch { get; set; }="";
    public string ToBranch { get; set; }="";
    public DateTime PostedUtc { get; set; }
}
public sealed class TransferAlertHistoryRow
{
    public string Number { get; set; }="";
    public string DisplayName { get; set; }="";
    public byte Channel { get; set; }
    public byte State { get; set; }
    public DateTime CreatedUtc { get; set; }
}
