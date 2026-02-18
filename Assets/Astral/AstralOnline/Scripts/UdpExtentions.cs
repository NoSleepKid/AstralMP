using System;
using System.Net;
using System.Net.Sockets;
using System.Threading;
using System.Threading.Tasks;

public static class UdpExtensions
{
    public static async Task<UdpReceiveResult> ReceiveAsync(this UdpClient client, CancellationToken token)
    {
        using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
        var receiveTask = client.ReceiveAsync(); // .NET Standard compatible

        var completed = await Task.WhenAny(receiveTask, Task.Delay(Timeout.Infinite, linked.Token));
        if (completed != receiveTask)
            throw new TimeoutException("Receive timed out");

        return await receiveTask;
    }
}