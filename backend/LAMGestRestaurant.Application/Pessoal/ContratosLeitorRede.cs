namespace LAMGestRestaurant.Application.Pessoal;

/// <summary>Endereço de um leitor na rede: IP, porta (ZKTeco: 4370) e palavra-passe de comunicação («Comm Key», 0 = sem).</summary>
public sealed record EnderecoLeitorRede(string Ip, int Porta, int ChaveComunicacao);

/// <summary>O que o leitor diz de si: número de série, modelo, firmware, registos guardados e a hora do relógio dele (hora local).</summary>
public sealed record InfoLeitorRede(string? NumeroSerie, string? Modelo, string? Firmware, int Utilizadores, int Registos, DateTime? HoraLeitor);

/// <summary>Marcação lida do leitor: número do funcionário no leitor e data/hora local do aparelho.</summary>
public readonly record struct MarcacaoLida(string Numero, DateTime Local);

/// <summary>
/// Ligação do servidor a um leitor de impressão digital na rede (ZKTeco, protocolo próprio por TCP, porta 4370).
/// Só lê: nunca apaga as marcações nem os utilizadores do leitor. Excepção: <see cref="AcertarHoraAsync"/>.
/// </summary>
public interface IClienteLeitorRede
{
    Task<InfoLeitorRede> InfoAsync(EnderecoLeitorRede endereco, CancellationToken ct);
    Task<IReadOnlyList<MarcacaoLida>> MarcacoesAsync(EnderecoLeitorRede endereco, CancellationToken ct);
    Task AcertarHoraAsync(EnderecoLeitorRede endereco, DateTime horaLocal, CancellationToken ct);
}

/// <summary>Erro de comunicação com o leitor (sem resposta, palavra-passe errada, resposta inesperada), com texto para o utilizador.</summary>
public sealed class FalhaLeitorRedeException(string mensagem, Exception? interna = null) : Exception(mensagem, interna);

/// <summary>Cifra de segredos guardados na base de dados (ex.: palavra-passe de comunicação de um leitor).</summary>
public interface ICifraSegredos
{
    string Cifrar(string texto);
    /// <summary>Null se não for possível decifrar (ex.: as chaves do servidor mudaram).</summary>
    string? Decifrar(string cifrado);
}
