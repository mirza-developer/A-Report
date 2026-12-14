using Microsoft.AspNetCore.Components.Server.Circuits;

namespace AReport.Blazor.PackageSmoke;

public sealed class CircuitCounter : CircuitHandler
{
    private int _opened;
    public int Opened => Volatile.Read(ref _opened);

    public override Task OnCircuitOpenedAsync(Circuit circuit, CancellationToken cancellationToken)
    {
        Interlocked.Increment(ref _opened);
        return Task.CompletedTask;
    }
}
