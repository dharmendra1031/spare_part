namespace Garage_spare_parts.Data;

// A single, narrow transfer-only background sender; no gateway call on a stock posting request.
public sealed class TransferAlertWorker(IServiceScopeFactory scopes,TransferAlertSender sender,ILogger<TransferAlertWorker> logger):BackgroundService
{
    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        while(!stoppingToken.IsCancellationRequested)
        {
            var delay=TimeSpan.FromSeconds(3);
            try
            {
                if(!sender.EmailConfigured&&!sender.WhatsAppConfigured)
                    delay=TimeSpan.FromSeconds(30);
                else
                {
                    using var scope=scopes.CreateScope();
                    var queue=scope.ServiceProvider.GetRequiredService<TransferAlertQueue>();
                    await queue.ExpireAsync(stoppingToken);
                    for(var i=0;i<20&&!stoppingToken.IsCancellationRequested;i++)
                    {
                        var token=Guid.NewGuid();
                        var row=await queue.ClaimAsync(token,sender.EmailConfigured,sender.WhatsAppConfigured,stoppingToken);
                        if(row is null)break;
                        var message=await queue.MessageAsync(row,stoppingToken);
                        var result=message is null?((byte)5,"contact changed, inactive or transfer reversed"):
                            await sender.SendAsync(row,message,stoppingToken);
                        await queue.FinishAsync(row.Id,token,result.Item1,result.Item2,stoppingToken);
                    }
                }
            }
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
            catch(Exception ex)
            {
                // Do not log credentials, recipient contact, provider response body or connection strings.
                logger.LogWarning("Transfer alert queue temporarily unavailable ({ErrorType}).",ex.GetType().Name);
                delay=TimeSpan.FromSeconds(15);
            }
            try{await Task.Delay(delay,stoppingToken);}
            catch(OperationCanceledException) when(stoppingToken.IsCancellationRequested){break;}
        }
    }
}
