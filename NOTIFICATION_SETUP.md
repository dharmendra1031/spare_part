# Stock transfer notifications (current retail feature)

## Administrator setup
After backing up and applying the reviewed forward migration `20261226170000_TransferDestinationAlerts` to the existing ERP database, open **Master Setup → Branches → Edit** for the destination branch. In **Incoming transfer recipients**, choose ERP notifications, WhatsApp, and/or enter an email for each assigned active user with Inventory.View. Save. The selected user's existing eight-digit Kuwait mobile is used with +965; do not enter it again. Confirm each contact is authorized and agrees to receive these operational messages. Unselected users are not notified. Branch/user assignment and permission changes are rechecked before external sending.

The browser inbox uses a five-second refresh while the ERP tab is visible. It shows new transfers, per-user unread status, and permission-checked details. It works without any external configuration. Closing the browser stops in-app live updates; unread entries remain in SQL Server. External alerts are queued atomically on successful stock voucher posting and processed separately, not during posting. No historical transfer is backfilled.

## External provider setup (disabled by default)
Set the following on the deployment host (environment variables or a protected secret store); never commit credentials.

| Environment name | Value |
|---|---|
| `TransferAlerts__Email__Enabled` | true only after controlled test |
| `TransferAlerts__Email__Host` | SMTP host |
| `TransferAlerts__Email__Port` | STARTTLS port, typically 587 |
| `TransferAlerts__Email__From` | authorized sender address |
| `TransferAlerts__Email__Username` | SMTP account |
| `TransferAlerts__Email__Password` | private SMTP credential |
| `TransferAlerts__WhatsApp__Enabled` | true only after controlled test |
| `TransferAlerts__WhatsApp__GraphVersion` | supported API version (e.g. vNN.0) |
| `TransferAlerts__WhatsApp__PhoneNumberId` | official business phone-number ID |
| `TransferAlerts__WhatsApp__AccessToken` | private system-user access token |
| `TransferAlerts__WhatsApp__Template` | approved utility template name |
| `TransferAlerts__WhatsApp__Language` | approved code, such as en_US or ar |

WhatsApp uses Meta's [Business Platform](https://developers.facebook.com/documentation/business-messaging/whatsapp/overview), not a personal WhatsApp Web session. Configure an approved utility template with four ordered body text parameters: transfer number, source branch, destination branch, Kuwait posting date/time. Example: “Incoming stock transfer {{1}} from {{2}} to {{3}} was posted at {{4}}. Open ERP transfer history for details.” Email uses authenticated [SMTP STARTTLS](https://learn.microsoft.com/en-us/dotnet/api/system.net.mail.smtpclient.enablessl?view=net-8.0). No provider token, account or real recipient is included.

## Delivery semantics
The branch configuration shows provider readiness and recent external status. Provider acceptance is **not** proof of delivery. Explicit WhatsApp 429 responses can retry up to three attempts; ambiguous outcomes are marked unknown, never blindly retried. Pending events older than 24 hours expire; revoked or changed contacts and reversed transfers are skipped. There is no retroactive mass-send or generic legacy notification workflow. Keep the IIS application running for background delivery (application pool always-running/preload where appropriate). Provider failures do not roll back committed stock.

Before production activation, use a designated opt-in test user and verify ERP, email and WhatsApp both directions. Confirm approved template, provider-side acceptance and actual phone/email arrival. No external send, credential setup or production database change is performed by CI.
