using System.Buffers.Binary;
using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;

namespace LAMGestRestaurant.Application.Seguranca;

/// <summary>
/// Código do telemóvel (TOTP, RFC 6238: SHA-1, 6 algarismos, 30 segundos), como nas apps de autenticação (Google, Microsoft, Authy…).
/// Calcula-se no telemóvel e no servidor: não precisa de internet nem de nenhum serviço de fora, só das horas certas.
/// </summary>
public static class CodigoTelemovel
{
    public const int Segundos = 30;
    /// <summary>Aceita o intervalo anterior e o seguinte (relógios com até meio minuto de diferença).</summary>
    private const int Tolerancia = 1;
    private const string Base32 = "ABCDEFGHIJKLMNOPQRSTUVWXYZ234567";
    /// <summary>Sem letras e algarismos que se confundem (0/O, 1/I).</summary>
    private const string AlfabetoReserva = "ABCDEFGHJKLMNPQRSTUVWXYZ23456789";

    /// <summary>Segredo novo de 160 bits, em Base32 (como as apps o pedem).</summary>
    public static string NovoSegredo()
    {
        var bytes = RandomNumberGenerator.GetBytes(20);
        var texto = new StringBuilder(32);
        int acumulado = 0, bits = 0;
        foreach (var b in bytes)
        {
            acumulado = (acumulado << 8) | b;
            bits += 8;
            while (bits >= 5)
            {
                texto.Append(Base32[(acumulado >> (bits - 5)) & 31]);
                bits -= 5;
            }
            acumulado &= (1 << bits) - 1;
        }
        return texto.ToString();
    }

    public static long Passo(DateTimeOffset agora) => agora.ToUnixTimeSeconds() / Segundos;

    public static string Calcular(string segredo, long passo)
    {
        Span<byte> contador = stackalloc byte[8];
        BinaryPrimitives.WriteInt64BigEndian(contador, passo);
        var hash = HMACSHA1.HashData(LerBase32(segredo), contador);
        var inicio = hash[^1] & 0x0F;
        var numero = (BinaryPrimitives.ReadInt32BigEndian(hash.AsSpan(inicio, 4)) & 0x7FFFFFFF) % 1_000_000;
        return numero.ToString("D6", CultureInfo.InvariantCulture);
    }

    /// <summary>Intervalo a que o código corresponde (posterior a <paramref name="ultimoPasso"/>, para não servir duas vezes), ou null se estiver errado.</summary>
    public static long? Verificar(string segredo, string codigo, DateTimeOffset agora, long ultimoPasso)
    {
        var escrito = Encoding.ASCII.GetBytes(codigo);
        long? certo = null;
        for (var p = Passo(agora) - Tolerancia; p <= Passo(agora) + Tolerancia; p++)
            if (CryptographicOperations.FixedTimeEquals(Encoding.ASCII.GetBytes(Calcular(segredo, p)), escrito) && p > ultimoPasso)
                certo ??= p;
        return certo;
    }

    /// <summary>Endereço que o QR code leva para a app de autenticação.</summary>
    public static string Endereco(string segredo, string utilizador, string? restaurante) =>
        $"otpauth://totp/LAMGest:{Uri.EscapeDataString(restaurante is null ? utilizador : $"{utilizador} ({restaurante})")}?secret={segredo}&issuer=LAMGest";

    /// <summary>Códigos de reserva (ex.: ABCDE-23456): cada um serve uma vez.</summary>
    public static IReadOnlyList<string> NovosDeReserva(int quantos = 8) =>
        [.. Enumerable.Range(0, quantos).Select(_ => string.Concat(Enumerable.Range(0, 10).Select(i =>
            (i == 5 ? "-" : "") + AlfabetoReserva[RandomNumberGenerator.GetInt32(AlfabetoReserva.Length)])))];

    /// <summary>O que foi escrito, só com letras maiúsculas e algarismos (aceita espaços e hífenes).</summary>
    public static string Normalizar(string? codigo) => string.Concat((codigo ?? "").Where(char.IsAsciiLetterOrDigit)).ToUpperInvariant();

    public static string Hash(string codigoNormalizado) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(codigoNormalizado)));

    private static byte[] LerBase32(string texto)
    {
        var bytes = new List<byte>(texto.Length * 5 / 8);
        int acumulado = 0, bits = 0;
        foreach (var c in texto)
        {
            acumulado = (acumulado << 5) | Base32.IndexOf(c, StringComparison.Ordinal);
            bits += 5;
            if (bits < 8) continue;
            bits -= 8;
            bytes.Add((byte)(acumulado >> bits));
            acumulado &= (1 << bits) - 1;
        }
        return [.. bytes];
    }
}

/// <summary>Código do telemóvel do próprio utilizador: activo desde quando e quantos códigos de reserva faltam usar.</summary>
public sealed record EstadoCodigoTelemovel(bool Activo, DateTime? DesdeUtc, int CodigosReserva);

/// <summary>Segredo por confirmar: o QR code (SVG) e o mesmo segredo para escrever à mão.</summary>
public sealed record CodigoTelemovelNovo(string Segredo, string Svg);

public sealed record ConfirmarPalavraPasse([Required(ErrorMessage = "Indique a palavra-passe actual.")] string PalavraPasse);

public sealed record ConfirmarCodigoTelemovel([Required(ErrorMessage = "Indique o código.")][StringLength(20)] string Codigo);

/// <summary>Códigos de reserva, mostrados só ao activar.</summary>
public sealed record CodigosDeReserva(IReadOnlyList<string> Codigos);

/// <summary>Aparelho por onde se entrou de fora; <paramref name="Novo"/>: ainda ninguém confirmou que o conhece.</summary>
public sealed record AparelhoRemotoDto(int Id, int UtilizadorId, string Utilizador, string Descricao, string? EnderecoIp,
    DateTime PrimeiraEntradaUtc, DateTime UltimaEntradaUtc, bool Novo);
