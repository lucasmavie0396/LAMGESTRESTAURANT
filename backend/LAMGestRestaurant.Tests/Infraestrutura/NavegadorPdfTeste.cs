using System.Collections.Concurrent;
using System.Text;
using LAMGestRestaurant.Application.Catalogo;

namespace LAMGestRestaurant.Tests.Infraestrutura;

/// <summary>Navegador do PDF simulado: regista os endereços pedidos e devolve um PDF mínimo (os testes não abrem o Edge).</summary>
public sealed class NavegadorPdfTeste : INavegadorPdf
{
    public ConcurrentQueue<Uri> Enderecos { get; } = new();

    public Task<byte[]> ImprimirAsync(Uri endereco, CancellationToken ct)
    {
        Enderecos.Enqueue(endereco);
        return Task.FromResult(Encoding.ASCII.GetBytes("%PDF-1.4 teste"));
    }
}
