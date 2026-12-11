using System.Collections.Concurrent;
using LAMGestRestaurant.Application.Licencas;

namespace LAMGestRestaurant.Tests.Infraestrutura;

/// <summary>DNS simulado (registos TXT por nome), em vez de consultas reais pela internet. <see cref="SemInternet"/> simula a falta de ligação.</summary>
public sealed class DnsTeste : IConsultaDns
{
    public ConcurrentDictionary<string, string[]> Registos { get; } = new(StringComparer.OrdinalIgnoreCase);
    public volatile bool SemInternet;

    public Task<IReadOnlyList<string>?> TxtAsync(string nome, CancellationToken ct) =>
        Task.FromResult<IReadOnlyList<string>?>(SemInternet ? null : Registos.TryGetValue(nome, out var r) ? r : []);
}
