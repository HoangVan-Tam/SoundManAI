using System.Net;
using AutoEQ.Domain;

namespace AutoEQ.Application;

public record ConnectionEvent(string Status, Mixer? Device = null, string? Path = null,
                              IReadOnlyList<object>? Values = null);

public interface IMixerConnection
{
    bool Supports(Capability feature);
    IAsyncEnumerable<ConnectionEvent> WatchAsync(IPAddress address, CancellationToken token);
}
