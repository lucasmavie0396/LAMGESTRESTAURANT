#nullable enable
using System;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Threading.Tasks;

namespace LAMGestRestaurant.Testes;

/// <summary>
/// Servidor LAMGest falso em HTTP e HTTPS (portas livres, só neste computador), com uma autoridade local própria que o Windows não
/// conhece. Com «só HTTPS», o HTTP reencaminha tudo menos a saúde e o certificado, como o verdadeiro. Partilhado pelos testes do
/// instalador (.NET 9) e do configurador (.NET Framework).
/// </summary>
public sealed class ServidorCifradoFalso : IDisposable
{
    private readonly TcpListener http = new(IPAddress.Loopback, 0);
    private readonly TcpListener https = new(IPAddress.Loopback, 0);
    private readonly X509Certificate2 servidor;
    private readonly byte[] ca;
    private readonly bool soHttps;

    public int Porta => ((IPEndPoint)http.LocalEndpoint).Port;
    public int PortaHttps => ((IPEndPoint)https.LocalEndpoint).Port;

    /// <param name="nomeCertificado">Nome no certificado («localhost» serve; outro simula um servidor que mudou de endereço).</param>
    /// <param name="outraAutoridade">O certificado vem assinado por uma autoridade diferente da que o servidor publica.</param>
    public ServidorCifradoFalso(bool soHttps, string nomeCertificado = "localhost", bool outraAutoridade = false)
    {
        this.soHttps = soHttps;
        using var autoridade = CriarAutoridade();
        using var outra = CriarAutoridade();
        ca = autoridade.Export(X509ContentType.Cert);
        servidor = Emitir(outraAutoridade ? outra : autoridade, nomeCertificado);
        http.Start();
        https.Start();
        _ = AtenderAsync(http, cifrado: false);
        _ = AtenderAsync(https, cifrado: true);
    }

    private static X509Certificate2 CriarAutoridade()
    {
        using var chave = RSA.Create();
        chave.KeySize = 2048;
        var p = new CertificateRequest("CN=Autoridade de teste " + Guid.NewGuid().ToString("N"), chave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        p.CertificateExtensions.Add(new X509BasicConstraintsExtension(true, false, 0, true));
        return p.CreateSelfSigned(DateTimeOffset.UtcNow.AddDays(-2), DateTimeOffset.UtcNow.AddDays(30));
    }

    private static X509Certificate2 Emitir(X509Certificate2 autoridade, string nome)
    {
        using var chave = RSA.Create();
        chave.KeySize = 2048;
        var p = new CertificateRequest("CN=" + nome, chave, HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var san = new SubjectAlternativeNameBuilder();
        san.AddDnsName(nome);
        p.CertificateExtensions.Add(san.Build());
        using var publico = p.Create(autoridade, DateTimeOffset.UtcNow.AddDays(-1), DateTimeOffset.UtcNow.AddDays(10), Guid.NewGuid().ToByteArray().Select((b, i) => i == 0 ? (byte)(b & 0x7F | 1) : b).ToArray());
        using var completo = publico.CopyWithPrivateKey(chave);
#pragma warning disable SYSLIB0057 // construtor comum ao .NET Framework
        return new X509Certificate2(completo.Export(X509ContentType.Pkcs12, "teste"), "teste", X509KeyStorageFlags.Exportable);
#pragma warning restore SYSLIB0057
    }

    private async Task AtenderAsync(TcpListener escuta, bool cifrado)
    {
        while (true)
        {
            TcpClient cliente;
            try { cliente = await escuta.AcceptTcpClientAsync(); }
            catch (Exception ex) when (ex is ObjectDisposedException or SocketException or InvalidOperationException) { return; }
            _ = Task.Run(() => ResponderAsync(cliente, cifrado));
        }
    }

    private async Task ResponderAsync(TcpClient cliente, bool cifrado)
    {
        using (cliente)
            try
            {
                Stream s = cliente.GetStream();
                if (cifrado)
                {
                    var tls = new SslStream(s);
                    await tls.AuthenticateAsServerAsync(servidor, false, SslProtocols.Tls12, false);
                    s = tls;
                }
                var leitor = new StreamReader(s, Encoding.ASCII);
                var caminho = ((await leitor.ReadLineAsync()) ?? "GET / HTTP/1.1").Split(' ')[1];
                while (await leitor.ReadLineAsync() is { Length: > 0 }) { }

                var (estado, corpo) = caminho switch
                {
                    "/api/saude" => ("200 OK", "{\"api\":true,\"baseDados\":true}"),
                    "/api/sistema/certificado" => ("200 OK", $"{{\"https\":true,\"porta\":{PortaHttps},\"soHttps\":{(soHttps ? "true" : "false")},\"certificado\":\"{Convert.ToBase64String(ca)}\",\"impressaoDigital\":\"{Impressao()}\"}}"),
                    _ when soHttps && !cifrado => ("308 Permanent Redirect", ""),
                    "/api/postos/7" => ("200 OK", "{\"numero\":7,\"terminalId\":1,\"nome\":\"Caixa Bar\"}"),
                    _ => ("404 Not Found", "{}"),
                };
                var local = estado.StartsWith("308", StringComparison.Ordinal) ? $"Location: https://localhost:{PortaHttps}{caminho}\r\n" : "";
                var bytes = Encoding.UTF8.GetBytes($"HTTP/1.1 {estado}\r\n{local}Content-Type: application/json\r\nContent-Length: {corpo.Length}\r\nConnection: close\r\n\r\n{corpo}");
                await s.WriteAsync(bytes, 0, bytes.Length);
                await s.FlushAsync();
            }
            catch (Exception ex) when (ex is IOException or AuthenticationException or ObjectDisposedException or SocketException)
            {
                // O cliente recusou o certificado ou desligou: é o que alguns testes querem.
            }
    }

    private string Impressao()
    {
        using var sha = SHA256.Create();
        return BitConverter.ToString(sha.ComputeHash(ca)).Replace("-", "");
    }

    public void Dispose()
    {
        http.Stop();
        https.Stop();
        servidor.Dispose();
    }
}
