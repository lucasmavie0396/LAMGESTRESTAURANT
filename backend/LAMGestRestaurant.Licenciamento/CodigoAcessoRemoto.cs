namespace LAMGestRestaurant.Licenciamento;

/// <summary>
/// Código de acesso remoto que a LAM Company envia ao restaurante (criado pelo gerador de licenças): junta o endereço do
/// restaurante e o token do túnel Cloudflare num só texto, para colar em Configurações → Acesso remoto.
/// Formato: «LAMGEST-REMOTO:» + endereço + «:» + token. Espaços e quebras de linha (de copiar/colar) são ignorados.
/// </summary>
public static class CodigoAcessoRemoto
{
    public const string Prefixo = "LAMGEST-REMOTO:";

    public static string Criar(string endereco, string token) => Prefixo + endereco.Trim() + ":" + token.Trim();

    /// <summary>Endereço e token do código, ou null se o texto não for um código de acesso remoto.</summary>
    public static (string Endereco, string Token)? Ler(string? codigo)
    {
        var texto = string.Concat((codigo ?? "").Where(c => !char.IsWhiteSpace(c)));
        if (!texto.StartsWith(Prefixo, StringComparison.OrdinalIgnoreCase))
            return null;
        var partes = texto[Prefixo.Length..].Split(':');
        return partes is [var endereco, var token] && endereco.Length > 0 && token.Length > 0 ? (endereco, token) : null;
    }
}
