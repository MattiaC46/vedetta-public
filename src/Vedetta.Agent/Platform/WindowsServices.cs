using System;
using System.ServiceProcess;

namespace Vedetta.Agent.Platform;

internal static class WindowsServices
{
    /// <summary>Stato del servizio, o null se non è installato.</summary>
    public static ServiceControllerStatus? GetStatus(string serviceName)
    {
        try
        {
            using (var controller = new ServiceController(serviceName))
            {
                return controller.Status;
            }
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    public static bool IsRunning(string serviceName) => GetStatus(serviceName) == ServiceControllerStatus.Running;

    public static bool Exists(string serviceName) => GetStatus(serviceName).HasValue;
}
