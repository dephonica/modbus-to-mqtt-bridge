
namespace M2mBridge;

internal class ConsoleHandler
{
    private static readonly CancellationTokenSource CancellationTokenSource = new();

    public static void Initialize()
    {

        Console.CancelKeyPress += (sender, eventArgs) =>
        {
            CancellationTokenSource.Cancel();
        };
    }

    public static void WaitForCancel()
    {
        while (CancellationTokenSource.IsCancellationRequested == false)
        {
            Thread.Sleep(100);
        }
    }
}