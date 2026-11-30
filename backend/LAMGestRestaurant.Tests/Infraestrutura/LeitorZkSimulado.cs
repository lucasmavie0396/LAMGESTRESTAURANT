using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using LAMGestRestaurant.Infrastructure.Assiduidade;

namespace LAMGestRestaurant.Tests.Infraestrutura;

/// <summary>
/// Leitor ZKTeco simulado (TCP em 127.0.0.1, porta livre): ligação com palavra-passe opcional, opções, tamanhos, hora,
/// marcações em registos de 40 bytes enviadas de uma vez ou por blocos (como os leitores com muitos registos).
/// Regista os comandos recebidos para os testes confirmarem que nada é apagado no leitor.
/// </summary>
public sealed class LeitorZkSimulado : IAsyncDisposable
{
    private const ushort Sessao = 0x4D2;
    private readonly TcpListener escuta = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource fim = new();
    private readonly Task ciclo;

    public int Chave { get; init; }
    public string Serie { get; init; } = "SIM" + Guid.NewGuid().ToString("N")[..8].ToUpperInvariant();
    public bool PorBlocos { get; init; }
    public List<(string Numero, DateTime Local)> Marcacoes { get; } = [];
    public DateTime Hora { get; set; } = new(2026, 11, 10, 9, 0, 0);
    public List<ushort> Comandos { get; } = [];
    public int Porta => ((IPEndPoint)escuta.LocalEndpoint).Port;

    public LeitorZkSimulado()
    {
        escuta.Start();
        ciclo = Task.Run(AtenderAsync);
    }

    private async Task AtenderAsync()
    {
        try
        {
            while (!fim.IsCancellationRequested)
            {
                using var cliente = await escuta.AcceptTcpClientAsync(fim.Token);
                try { await SessaoAsync(cliente.GetStream()); }
                catch (Exception ex) when (ex is IOException or SocketException or EndOfStreamException) { }
            }
        }
        catch (OperationCanceledException) { }
    }

    private async Task SessaoAsync(NetworkStream fluxo)
    {
        var autenticado = Chave == 0;
        byte[] buffer = [];
        while (await ProtocoloZk.LerAsync(fluxo, 1 << 20, fim.Token) is { } p)
        {
            lock (Comandos) Comandos.Add(p.Comando);
            async Task Responder(ushort comando, byte[] dados) =>
                await fluxo.WriteAsync(ProtocoloZk.Montar(comando, Sessao, p.Resposta == 0 ? (ushort)(ushort.MaxValue - 1) : (ushort)(p.Resposta - 1), dados), fim.Token);

            if (p.Comando == ProtocoloZk.Ligar) { await Responder(autenticado ? ProtocoloZk.Ok : ProtocoloZk.SemAutorizacao, []); continue; }
            if (p.Comando == ProtocoloZk.Autenticar)
            {
                autenticado = p.Dados.AsSpan().SequenceEqual(ProtocoloZk.ChaveSessao(Chave, Sessao));
                await Responder(autenticado ? ProtocoloZk.Ok : ProtocoloZk.SemAutorizacao, []);
                continue;
            }
            if (!autenticado) { await Responder(ProtocoloZk.SemAutorizacao, []); continue; }
            switch (p.Comando)
            {
                case ProtocoloZk.Sair:
                    await Responder(ProtocoloZk.Ok, []);
                    return;
                case ProtocoloZk.Opcoes:
                    var nome = ProtocoloZk.Texto(p.Dados);
                    var valor = nome == "~SerialNumber" ? Serie : nome == "~DeviceName" ? "MB360 (simulado)" : null;
                    await Responder(valor is null ? ProtocoloZk.Erro : ProtocoloZk.Ok, valor is null ? [] : Encoding.ASCII.GetBytes($"{nome}={valor}\0"));
                    break;
                case ProtocoloZk.Versao:
                    await Responder(ProtocoloZk.Ok, Encoding.ASCII.GetBytes("Ver 6.60 Sim\0"));
                    break;
                case ProtocoloZk.Tamanhos:
                    var t = new byte[92];
                    BinaryPrimitives.WriteInt32LittleEndian(t.AsSpan(16), Marcacoes.Select(m => m.Numero).Distinct().Count());
                    BinaryPrimitives.WriteInt32LittleEndian(t.AsSpan(32), Marcacoes.Count);
                    await Responder(ProtocoloZk.Ok, t);
                    break;
                case ProtocoloZk.LerHora:
                    var h = new byte[4];
                    BinaryPrimitives.WriteUInt32LittleEndian(h, ProtocoloZk.CodificarHora(Hora));
                    await Responder(ProtocoloZk.Ok, h);
                    break;
                case ProtocoloZk.AcertarHora:
                    Hora = ProtocoloZk.DescodificarHora(BinaryPrimitives.ReadUInt32LittleEndian(p.Dados));
                    await Responder(ProtocoloZk.Ok, []);
                    break;
                case ProtocoloZk.PrepararBuffer when BinaryPrimitives.ReadUInt16LittleEndian(p.Dados.AsSpan(1)) == ProtocoloZk.Marcacoes:
                    buffer = Registos();
                    if (!PorBlocos) { await Responder(ProtocoloZk.Dados, buffer); break; }
                    var ok = new byte[9];
                    BinaryPrimitives.WriteUInt32LittleEndian(ok.AsSpan(1), (uint)buffer.Length);
                    await Responder(ProtocoloZk.Ok, ok);
                    break;
                case ProtocoloZk.LerBuffer:
                    var inicio = BinaryPrimitives.ReadInt32LittleEndian(p.Dados);
                    var tamanho = BinaryPrimitives.ReadInt32LittleEndian(p.Dados.AsSpan(4));
                    var prep = new byte[8];
                    BinaryPrimitives.WriteInt32LittleEndian(prep, tamanho);
                    await Responder(ProtocoloZk.PrepararDados, prep);
                    var parte = buffer.AsSpan(inicio, tamanho).ToArray();
                    for (var i = 0; i < parte.Length; i += 1024) // em vários pacotes de dados, como o aparelho
                        await Responder(ProtocoloZk.Dados, parte[i..Math.Min(parte.Length, i + 1024)]);
                    await Responder(ProtocoloZk.Ok, []);
                    break;
                case ProtocoloZk.LibertarDados:
                    await Responder(ProtocoloZk.Ok, []);
                    break;
                default:
                    await Responder(ProtocoloZk.Erro, []);
                    break;
            }
        }
    }

    private byte[] Registos()
    {
        var b = new byte[4 + Marcacoes.Count * 40];
        BinaryPrimitives.WriteUInt32LittleEndian(b, (uint)(Marcacoes.Count * 40));
        for (var i = 0; i < Marcacoes.Count; i++)
        {
            var r = b.AsSpan(4 + i * 40, 40);
            BinaryPrimitives.WriteUInt16LittleEndian(r, (ushort)(i + 1));
            Encoding.ASCII.GetBytes(Marcacoes[i].Numero).CopyTo(r[2..]);
            BinaryPrimitives.WriteUInt32LittleEndian(r[27..], ProtocoloZk.CodificarHora(Marcacoes[i].Local));
        }
        return b;
    }

    public async ValueTask DisposeAsync()
    {
        await fim.CancelAsync();
        escuta.Stop();
        try { await ciclo; } catch (Exception ex) when (ex is OperationCanceledException or SocketException or ObjectDisposedException) { }
        fim.Dispose();
    }
}
