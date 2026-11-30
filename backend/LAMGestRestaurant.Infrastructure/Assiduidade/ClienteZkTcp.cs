using System.Buffers.Binary;
using System.Net;
using System.Net.Sockets;
using System.Text;
using LAMGestRestaurant.Application.Pessoal;

namespace LAMGestRestaurant.Infrastructure.Assiduidade;

/// <summary>
/// Protocolo dos leitores ZKTeco por TCP (porta 4370; o mesmo do ZKAccess/ZKTime e das bibliotecas pyzk/zklib):
/// cada pacote leva 8 bytes de TCP (0x5050 0x7D82 + tamanho) e 8 de cabeçalho (comando, soma de verificação, sessão, n.º da resposta).
/// Público para o leitor simulado dos testes.
/// </summary>
public static class ProtocoloZk
{
    public const ushort Ligar = 1000, Sair = 1001, Autenticar = 1102, Opcoes = 11, Versao = 1100, Tamanhos = 50, LerHora = 201, AcertarHora = 202,
        Utilizadores = 9, Marcacoes = 13, PrepararBuffer = 1503, LerBuffer = 1504, LibertarDados = 1502, PrepararDados = 1500, Dados = 1501,
        Ok = 2000, Erro = 2001, SemAutorizacao = 2005;

    public const int FctUtilizador = 5;
    public const int BlocoMaximo = 0xFFC0;
    private static readonly byte[] Inicio = [0x50, 0x50, 0x82, 0x7D];

    public readonly record struct Pacote(ushort Comando, ushort Sessao, ushort Resposta, byte[] Dados);

    /// <summary>Soma de verificação (palavras de 16 bits, com o «dobrar» em 65535, complementada).</summary>
    public static ushort Soma(ReadOnlySpan<byte> p)
    {
        long soma = 0;
        var i = 0;
        for (; i + 1 < p.Length; i += 2)
        {
            soma += p[i] | (p[i + 1] << 8);
            if (soma > ushort.MaxValue) soma -= ushort.MaxValue;
        }
        if (i < p.Length) soma += p[^1];
        while (soma > ushort.MaxValue) soma -= ushort.MaxValue;
        soma = ~soma;
        while (soma < 0) soma += ushort.MaxValue;
        return (ushort)soma;
    }

    /// <summary>Pacote completo (com o cabeçalho TCP). A soma usa o n.º da resposta anterior e o pacote leva o seguinte, como os leitores esperam.</summary>
    public static byte[] Montar(ushort comando, ushort sessao, ushort respostaAnterior, ReadOnlySpan<byte> dados)
    {
        var corpo = new byte[8 + dados.Length];
        BinaryPrimitives.WriteUInt16LittleEndian(corpo, comando);
        BinaryPrimitives.WriteUInt16LittleEndian(corpo.AsSpan(4), sessao);
        BinaryPrimitives.WriteUInt16LittleEndian(corpo.AsSpan(6), respostaAnterior);
        dados.CopyTo(corpo.AsSpan(8));
        var soma = Soma(corpo);
        var seguinte = respostaAnterior + 1 >= ushort.MaxValue ? respostaAnterior + 1 - ushort.MaxValue : respostaAnterior + 1;
        BinaryPrimitives.WriteUInt16LittleEndian(corpo.AsSpan(2), soma);
        BinaryPrimitives.WriteUInt16LittleEndian(corpo.AsSpan(6), (ushort)seguinte);
        var tudo = new byte[8 + corpo.Length];
        Inicio.CopyTo(tudo, 0);
        BinaryPrimitives.WriteUInt32LittleEndian(tudo.AsSpan(4), (uint)corpo.Length);
        corpo.CopyTo(tudo, 8);
        return tudo;
    }

    /// <summary>Lê um pacote inteiro do fluxo (null se a ligação fechou antes de começar).</summary>
    public static async Task<Pacote?> LerAsync(Stream fluxo, int maximo, CancellationToken ct)
    {
        var topo = new byte[8];
        var n = await fluxo.ReadAtLeastAsync(topo, 8, throwOnEndOfStream: false, ct);
        if (n == 0) return null;
        if (n < 8 || !topo.AsSpan(0, 4).SequenceEqual(Inicio))
            throw new FalhaLeitorRedeException("O aparelho respondeu, mas não parece um leitor ZKTeco (resposta desconhecida).");
        var tamanho = BinaryPrimitives.ReadUInt32LittleEndian(topo.AsSpan(4));
        if (tamanho < 8 || tamanho > maximo) throw new FalhaLeitorRedeException("Resposta do leitor com tamanho inválido.");
        var corpo = new byte[tamanho];
        await fluxo.ReadExactlyAsync(corpo, ct);
        return new Pacote(BinaryPrimitives.ReadUInt16LittleEndian(corpo), BinaryPrimitives.ReadUInt16LittleEndian(corpo.AsSpan(4)),
            BinaryPrimitives.ReadUInt16LittleEndian(corpo.AsSpan(6)), corpo[8..]);
    }

    /// <summary>Data/hora no formato do leitor (segundos desde 2000, com meses de 31 dias).</summary>
    public static uint CodificarHora(DateTime t) =>
        (uint)((((t.Year % 100) * 12 * 31) + ((t.Month - 1) * 31) + t.Day - 1) * 86400 + (t.Hour * 60 + t.Minute) * 60 + t.Second);

    public static DateTime DescodificarHora(uint t)
    {
        var segundo = (int)(t % 60); t /= 60;
        var minuto = (int)(t % 60); t /= 60;
        var hora = (int)(t % 24); t /= 24;
        var dia = (int)(t % 31) + 1; t /= 31;
        var mes = (int)(t % 12) + 1; t /= 12;
        var ano = (int)t + 2000;
        return new DateTime(ano, mes, Math.Min(dia, DateTime.DaysInMonth(ano, mes)), hora, minuto, segundo, DateTimeKind.Unspecified);
    }

    /// <summary>Resposta ao pedido de autenticação: a palavra-passe com os bits invertidos, somada à sessão e misturada com «ZKSO».</summary>
    public static byte[] ChaveSessao(int chave, ushort sessao, byte marca = 50)
    {
        uint k = 0;
        for (var i = 0; i < 32; i++) k = (k << 1) | (((uint)chave >> i) & 1);
        k = unchecked(k + sessao);
        var b = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(b, k);
        b[0] ^= (byte)'Z'; b[1] ^= (byte)'K'; b[2] ^= (byte)'S'; b[3] ^= (byte)'O';
        byte[] t = [b[2], b[3], b[0], b[1]]; // troca as duas metades de 16 bits
        return [(byte)(t[0] ^ marca), (byte)(t[1] ^ marca), marca, (byte)(t[3] ^ marca)];
    }

    /// <summary>Texto terminado em zero (ASCII).</summary>
    public static string Texto(ReadOnlySpan<byte> b)
    {
        var fim = b.IndexOf((byte)0);
        return Encoding.ASCII.GetString(fim >= 0 ? b[..fim] : b).Trim();
    }
}

/// <summary>Cliente TCP dos leitores ZKTeco: liga, autentica (se tiver palavra-passe), lê e sai. Nunca apaga nada no leitor.</summary>
public sealed class ClienteZkTcp : IClienteLeitorRede
{
    private const int TamanhoMaximo = 64 * 1024 * 1024;
    private static readonly TimeSpan TempoLigar = TimeSpan.FromSeconds(5), TempoResposta = TimeSpan.FromSeconds(20);

    public async Task<InfoLeitorRede> InfoAsync(EnderecoLeitorRede endereco, CancellationToken ct)
    {
        await using var s = await SessaoZk.AbrirAsync(endereco, ct);
        var (utilizadores, registos) = await s.TamanhosAsync();
        return new InfoLeitorRede(await s.OpcaoAsync("~SerialNumber"), await s.OpcaoAsync("~DeviceName"), await s.VersaoAsync(), utilizadores, registos, await s.HoraAsync());
    }

    public async Task<IReadOnlyList<MarcacaoLida>> MarcacoesAsync(EnderecoLeitorRede endereco, CancellationToken ct)
    {
        await using var s = await SessaoZk.AbrirAsync(endereco, ct);
        return await s.MarcacoesAsync();
    }

    public async Task AcertarHoraAsync(EnderecoLeitorRede endereco, DateTime horaLocal, CancellationToken ct)
    {
        await using var s = await SessaoZk.AbrirAsync(endereco, ct);
        var dados = new byte[4];
        BinaryPrimitives.WriteUInt32LittleEndian(dados, ProtocoloZk.CodificarHora(horaLocal));
        var r = await s.EnviarAsync(ProtocoloZk.AcertarHora, dados);
        if (r.Comando != ProtocoloZk.Ok) throw new FalhaLeitorRedeException("O leitor não aceitou a hora.");
    }

    private sealed class SessaoZk : IAsyncDisposable
    {
        private readonly TcpClient tcp;
        private readonly NetworkStream fluxo;
        private readonly CancellationToken ct;
        private ushort sessao;
        private ushort resposta = ushort.MaxValue - 1;

        private SessaoZk(TcpClient tcp, CancellationToken ct)
        {
            this.tcp = tcp;
            fluxo = tcp.GetStream();
            this.ct = ct;
        }

        public static async Task<SessaoZk> AbrirAsync(EnderecoLeitorRede e, CancellationToken ct)
        {
            if (!IPAddress.TryParse(e.Ip, out var ip)) throw new FalhaLeitorRedeException("Endereço IP inválido.");
            var tcp = new TcpClient(ip.AddressFamily) { NoDelay = true };
            try
            {
                using (var limite = CancellationTokenSource.CreateLinkedTokenSource(ct))
                {
                    limite.CancelAfter(TempoLigar);
                    try { await tcp.ConnectAsync(ip, e.Porta, limite.Token); }
                    catch (Exception ex) when (ex is SocketException or OperationCanceledException && !ct.IsCancellationRequested)
                    {
                        throw new FalhaLeitorRedeException($"Sem resposta do leitor em {e.Ip}:{e.Porta} (ligado, na mesma rede, IP e porta certos?).", ex);
                    }
                }
                var s = new SessaoZk(tcp, ct);
                var r = await s.EnviarAsync(ProtocoloZk.Ligar, []);
                s.sessao = r.Sessao;
                if (r.Comando == ProtocoloZk.SemAutorizacao)
                {
                    if (e.ChaveComunicacao == 0) throw new FalhaLeitorRedeException("O leitor pede palavra-passe de comunicação (Comm Key): indique-a.");
                    r = await s.EnviarAsync(ProtocoloZk.Autenticar, ProtocoloZk.ChaveSessao(e.ChaveComunicacao, s.sessao));
                    if (r.Comando != ProtocoloZk.Ok) throw new FalhaLeitorRedeException("Palavra-passe de comunicação (Comm Key) errada.");
                }
                else if (r.Comando != ProtocoloZk.Ok) throw new FalhaLeitorRedeException("O leitor recusou a ligação.");
                return s;
            }
            catch
            {
                tcp.Dispose();
                throw;
            }
        }

        public async Task<ProtocoloZk.Pacote> EnviarAsync(ushort comando, byte[] dados)
        {
            await fluxo.WriteAsync(ProtocoloZk.Montar(comando, sessao, resposta, dados), ct);
            return await ReceberAsync();
        }

        private async Task<ProtocoloZk.Pacote> ReceberAsync()
        {
            using var limite = CancellationTokenSource.CreateLinkedTokenSource(ct);
            limite.CancelAfter(TempoResposta);
            try
            {
                var p = await ProtocoloZk.LerAsync(fluxo, TamanhoMaximo + 1024, limite.Token)
                    ?? throw new FalhaLeitorRedeException("O leitor fechou a ligação.");
                resposta = p.Resposta;
                return p;
            }
            catch (Exception ex) when (ex is IOException or SocketException or EndOfStreamException || ex is OperationCanceledException && !ct.IsCancellationRequested)
            {
                throw new FalhaLeitorRedeException("O leitor deixou de responder.", ex);
            }
        }

        public async Task<string?> OpcaoAsync(string nome)
        {
            var r = await EnviarAsync(ProtocoloZk.Opcoes, Encoding.ASCII.GetBytes(nome + "\0"));
            if (r.Comando != ProtocoloZk.Ok) return null;
            var t = ProtocoloZk.Texto(r.Dados);
            var i = t.IndexOf('=');
            return i >= 0 && t[(i + 1)..].Trim() is { Length: > 0 } v ? v : null;
        }

        public async Task<string?> VersaoAsync()
        {
            var r = await EnviarAsync(ProtocoloZk.Versao, []);
            return r.Comando == ProtocoloZk.Ok && ProtocoloZk.Texto(r.Dados) is { Length: > 0 } v ? v : null;
        }

        public async Task<(int Utilizadores, int Registos)> TamanhosAsync()
        {
            var r = await EnviarAsync(ProtocoloZk.Tamanhos, []);
            if (r.Comando != ProtocoloZk.Ok || r.Dados.Length < 80) return (0, 0);
            return (BinaryPrimitives.ReadInt32LittleEndian(r.Dados.AsSpan(16)), BinaryPrimitives.ReadInt32LittleEndian(r.Dados.AsSpan(32)));
        }

        public async Task<DateTime?> HoraAsync()
        {
            var r = await EnviarAsync(ProtocoloZk.LerHora, []);
            return r.Comando == ProtocoloZk.Ok && r.Dados.Length >= 4 ? ProtocoloZk.DescodificarHora(BinaryPrimitives.ReadUInt32LittleEndian(r.Dados)) : null;
        }

        /// <summary>Todas as marcações guardadas no leitor (registos de 40, 16 ou 8 bytes, conforme o firmware).</summary>
        public async Task<IReadOnlyList<MarcacaoLida>> MarcacoesAsync()
        {
            var (utilizadores, registos) = await TamanhosAsync();
            if (registos <= 0) return [];
            var dados = await BufferAsync(ProtocoloZk.Marcacoes, 0);
            if (dados.Length < 4) return [];
            var total = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(dados), (uint)(dados.Length - 4));
            var tamanho = (total / registos) switch { 8 => 8, 16 => 16, _ => 40 };
            var numeros = tamanho == 8 ? await NumerosUtilizadoresAsync(utilizadores) : null;
            return Analisar(dados.AsSpan(4, total), tamanho, numeros);
        }

        private static List<MarcacaoLida> Analisar(ReadOnlySpan<byte> corpo, int tamanho, Dictionary<ushort, string>? numeros)
        {
            var lidas = new List<MarcacaoLida>(corpo.Length / tamanho);
            for (var i = 0; i + tamanho <= corpo.Length; i += tamanho)
            {
                var r = corpo.Slice(i, tamanho);
                var (numero, hora) = tamanho switch
                {
                    40 => (ProtocoloZk.Texto(r.Slice(2, 24)), BinaryPrimitives.ReadUInt32LittleEndian(r[27..])),
                    16 => (BinaryPrimitives.ReadUInt32LittleEndian(r).ToString(System.Globalization.CultureInfo.InvariantCulture), BinaryPrimitives.ReadUInt32LittleEndian(r[4..])),
                    _ => (NumeroDe(BinaryPrimitives.ReadUInt16LittleEndian(r), numeros!), BinaryPrimitives.ReadUInt32LittleEndian(r[3..])),
                };
                if (numero.Length > 0) lidas.Add(new MarcacaoLida(numero, ProtocoloZk.DescodificarHora(hora)));
            }
            return lidas;
        }

        private static string NumeroDe(ushort uid, Dictionary<ushort, string> numeros) =>
            numeros.TryGetValue(uid, out var n) ? n : uid.ToString(System.Globalization.CultureInfo.InvariantCulture);

        /// <summary>Firmwares antigos (registos de 8 bytes) guardam o n.º interno: a lista de utilizadores dá o número do funcionário.</summary>
        private async Task<Dictionary<ushort, string>> NumerosUtilizadoresAsync(int utilizadores)
        {
            var mapa = new Dictionary<ushort, string>();
            if (utilizadores <= 0) return mapa;
            var dados = await BufferAsync(ProtocoloZk.Utilizadores, ProtocoloZk.FctUtilizador);
            if (dados.Length < 4) return mapa;
            var total = (int)Math.Min(BinaryPrimitives.ReadUInt32LittleEndian(dados), (uint)(dados.Length - 4));
            var tamanho = total / utilizadores == 28 ? 28 : 72;
            var corpo = dados.AsSpan(4, total);
            for (var i = 0; i + tamanho <= corpo.Length; i += tamanho)
            {
                var r = corpo.Slice(i, tamanho);
                mapa[BinaryPrimitives.ReadUInt16LittleEndian(r)] = tamanho == 28
                    ? BinaryPrimitives.ReadUInt32LittleEndian(r[24..]).ToString(System.Globalization.CultureInfo.InvariantCulture)
                    : ProtocoloZk.Texto(r.Slice(48, 24));
            }
            return mapa;
        }

        /// <summary>Pede ao leitor que prepare os dados e lê-os de uma vez ou por blocos.</summary>
        private async Task<byte[]> BufferAsync(ushort comando, int fct)
        {
            var pedido = new byte[11];
            pedido[0] = 1;
            BinaryPrimitives.WriteUInt16LittleEndian(pedido.AsSpan(1), comando);
            BinaryPrimitives.WriteInt32LittleEndian(pedido.AsSpan(3), fct);
            var r = await EnviarAsync(ProtocoloZk.PrepararBuffer, pedido);
            if (r.Comando == ProtocoloZk.Dados) return r.Dados;
            if (r.Comando != ProtocoloZk.Ok || r.Dados.Length < 5) throw new FalhaLeitorRedeException("O leitor não enviou os dados pedidos.");
            var tamanho = BinaryPrimitives.ReadUInt32LittleEndian(r.Dados.AsSpan(1));
            if (tamanho > TamanhoMaximo) throw new FalhaLeitorRedeException("O leitor tem demasiados dados para ler de uma vez.");
            using var tudo = new MemoryStream((int)tamanho);
            for (var inicio = 0; inicio < tamanho; inicio += ProtocoloZk.BlocoMaximo)
                tudo.Write(await BlocoAsync(inicio, (int)Math.Min(ProtocoloZk.BlocoMaximo, tamanho - inicio)));
            await EnviarAsync(ProtocoloZk.LibertarDados, []);
            return tudo.ToArray();
        }

        private async Task<byte[]> BlocoAsync(int inicio, int tamanho)
        {
            var pedido = new byte[8];
            BinaryPrimitives.WriteInt32LittleEndian(pedido, inicio);
            BinaryPrimitives.WriteInt32LittleEndian(pedido.AsSpan(4), tamanho);
            var r = await EnviarAsync(ProtocoloZk.LerBuffer, pedido);
            if (r.Comando == ProtocoloZk.Dados) return r.Dados;
            if (r.Comando != ProtocoloZk.PrepararDados) throw new FalhaLeitorRedeException("Resposta inesperada do leitor ao ler os dados.");
            using var bloco = new MemoryStream(tamanho);
            while (true)
            {
                var p = await ReceberAsync();
                if (p.Comando == ProtocoloZk.Dados) bloco.Write(p.Dados);
                else if (p.Comando == ProtocoloZk.Ok) break;
                else throw new FalhaLeitorRedeException("Resposta inesperada do leitor ao ler os dados.");
                if (bloco.Length > tamanho + 1024) throw new FalhaLeitorRedeException("O leitor enviou mais dados do que o pedido.");
            }
            return bloco.ToArray();
        }

        public async ValueTask DisposeAsync()
        {
            try
            {
                using var limite = new CancellationTokenSource(TimeSpan.FromSeconds(2));
                await fluxo.WriteAsync(ProtocoloZk.Montar(ProtocoloZk.Sair, sessao, resposta, []), limite.Token);
            }
            catch (Exception ex) when (ex is IOException or SocketException or OperationCanceledException or ObjectDisposedException)
            {
                // a sair: o leitor fecha a sessão sozinho
            }
            tcp.Dispose();
        }
    }
}
