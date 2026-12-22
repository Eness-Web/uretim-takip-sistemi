using Mes.Application.Production;
using Microsoft.Extensions.Logging;

namespace Mes.Infrastructure.Production;

internal sealed class ProductionNotifier(ILogger<ProductionNotifier> logger) : IProductionNotifier
{
    public event Action? Changed;

    public void Notify()
    {
        // Tek tek çağrılır: bir panodaki hata operatörün kaydını ya da diğer panoları etkilemesin.
        foreach (var handler in Changed?.GetInvocationList() ?? [])
        {
            try
            {
                ((Action)handler)();
            }
            catch (Exception ex)
            {
                logger.LogWarning(ex, "Pano yenileme haberi iletilemedi.");
            }
        }
    }
}
