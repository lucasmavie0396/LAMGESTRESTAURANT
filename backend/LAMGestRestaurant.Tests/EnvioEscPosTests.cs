using System.Net;
using System.Text;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Infrastructure.Impressao;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Talões em ESC/POS directo (impressoras com o driver «Generic / Text Only»): texto, imagem, validação e página de teste.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class EnvioEscPosTests(AplicacaoTeste app)
{
    private const string Impressoras = "/api/configuracoes/impressoras";
    private static readonly Encoding Pc850 = CodePagesEncodingProvider.Instance.GetEncoding(850)!;

    private static DocumentoImpressao Talao(int? colunas = null) => new("Recibo",
    [
        new("Restaurante", Alinhamento: Alinhamento.Centro, Negrito: true, Grande: true),
        LinhaImpressao.Traco,
        new("1 x Feijoada à moçambicana", "450,00 MT"),
        new("TOTAL", "450,00 MT", Negrito: true),
    ], Cortar: true, Envio: EnvioTalao.EscPosTexto, Colunas: colunas);

    /// <summary>Linhas de texto do talão (sem os comandos ESC/GS), lidas em PC850.</summary>
    private static List<string> Linhas(byte[] bytes)
    {
        var limpo = new List<byte>();
        for (var i = 0; i < bytes.Length; i++)
        {
            if (bytes[i] == 0x1B && i + 1 < bytes.Length)
            {
                i += bytes[i + 1] switch { 0x40 => 1, 0x64 or 0x45 or 0x74 => 2, 0x70 => 4, _ => 1 };
                continue;
            }
            if (bytes[i] == 0x1D && i + 1 < bytes.Length)
            {
                if (bytes[i + 1] == 0x76) // GS v 0: salta a imagem
                {
                    var porLinha = bytes[i + 4] | bytes[i + 5] << 8;
                    var linhas = bytes[i + 6] | bytes[i + 7] << 8;
                    i += 7 + porLinha * linhas;
                }
                else i += bytes[i + 1] == 0x56 ? 3 : 2;
                continue;
            }
            limpo.Add(bytes[i]);
        }
        return [.. Pc850.GetString([.. limpo]).Split('\n').Where(l => l.Trim().Length > 0)];
    }

    [Fact]
    public void Talao_em_texto_tem_colunas_fixas_acentos_em_PC850_negrito_letra_grande_e_corte()
    {
        var bytes = EscPos.TalaoTexto(Talao(), 80);
        Assert.Equal([0x1B, 0x40, 0x1B, 0x74, 0x02], bytes[..5]); // iniciar + PC850
        Assert.Equal(EscPos.Cortar, bytes[^EscPos.Cortar.Length..]);
        Assert.True(Contem(bytes, [0x1D, 0x21, 0x11]));  // letra grande
        Assert.True(Contem(bytes, [0x1B, 0x45, 0x01]));  // negrito
        Assert.True(Contem(bytes, Pc850.GetBytes("moçambicana")));
        Assert.Contains((byte)0x87, bytes); // «ç» em PC850

        var linhas = Linhas(bytes);
        Assert.Contains(new string('-', 48), linhas);
        // Valor encostado à direita na coluna 48.
        var item = Assert.Single(linhas, l => l.StartsWith("1 x Feijoada"));
        Assert.Equal(48, item.Length);
        Assert.EndsWith("450,00 MT", item);
        Assert.Equal(48, Assert.Single(linhas, l => l.StartsWith("TOTAL")).Length);
        // Letra grande centrada: cada letra ocupa duas colunas (11 letras = 22 colunas).
        Assert.Contains(linhas, l => l.Trim() == "Restaurante" && l.IndexOf('R') == (48 - 22) / 2);
    }

    [Fact]
    public void Caracteres_por_linha_seguem_o_papel_ou_a_impressora_e_o_texto_longo_quebra()
    {
        var em58 = Linhas(EscPos.TalaoTexto(Talao(), 58));
        Assert.Contains(new string('-', 32), em58);
        Assert.All(em58, l => Assert.True(l.Length <= 32, l));
        var em42 = Linhas(EscPos.TalaoTexto(Talao(42), 80));
        Assert.Contains(new string('-', 42), em42);
        // No rolo de 58: «Restaurante» em letra grande (22 colunas) ainda cabe; o item com valor passa a duas linhas se preciso.
        Assert.Contains(em58, l => l.Contains("450,00 MT"));
        Assert.Equal(64, EscPos.Colunas(Talao(200), 80));
        // Caracteres tipográficos que não existem em PC850 passam a simples, um por um.
        Assert.Equal("a - \"b\" .", EscPos.Normalizar("a – “b” …"));
    }

    [Fact]
    public void Imagem_ESC_POS_em_bandas_e_talao_desenhado_na_largura_das_colunas()
    {
        var r = new Raster(576, 300);
        r[0, 0] = true;
        r[575, 299] = true;
        var bytes = EscPos.Imagem(r);
        // Duas bandas (240 + 60 linhas) de 72 bytes por linha.
        Assert.Equal([0x1D, 0x76, 0x30, 0x00, 72, 0, 240, 0], bytes[..8]);
        Assert.Equal(0x80, bytes[8]);
        var segunda = 8 + 72 * 240;
        Assert.Equal([0x1D, 0x76, 0x30, 0x00, 72, 0, 60, 0], bytes[segunda..(segunda + 8)]);
        Assert.Equal(0x01, bytes[^1]);
        Assert.Equal(8 * 2 + 72 * 300, bytes.Length);

        if (!OperatingSystem.IsWindows()) return;
        var imagem = ImpressaoWindows.ImagemTalao(Talao() with { Envio = EnvioTalao.EscPosImagem }, 80, null);
        Assert.Equal(576, imagem.Largura);
        var pretos = 0;
        for (var y = 0; y < imagem.Altura; y++)
            for (var x = 0; x < imagem.Largura; x++)
                if (imagem[x, y]) pretos++;
        Assert.InRange(pretos, 500, imagem.Largura * imagem.Altura / 3);
        Assert.Equal(384, ImpressaoWindows.ImagemTalao(Talao(), 58, null).Largura);
        // A4 e etiquetas nunca vão em ESC/POS directo.
        Assert.False(EscPos.Directo(Talao(), 210));
        Assert.True(EscPos.Directo(Talao(), 80));
        Assert.False(EscPos.Directo(Talao() with { Envio = EnvioTalao.Driver }, 80));
    }

    [Fact]
    public async Task Envio_da_impressora_validado_guardado_e_levado_no_documento()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        GuardarImpressora Dados(string nome, EnvioImpressora envio, int? colunas, int papel = 80) =>
            new(nome, FuncaoImpressora.Caixa, ImpressorasTeste.Caixa, papel, null, c.Sessao.TerminalId, Envio: envio, Colunas: colunas);

        var nome = Unico("EscPos ");
        await g.Post(Impressoras, Dados(nome, EnvioImpressora.EscPosTexto, 10)).Esperar(HttpStatusCode.UnprocessableEntity);
        await g.Post(Impressoras, Dados(nome, EnvioImpressora.EscPosTexto, 65)).Esperar(HttpStatusCode.UnprocessableEntity);
        var impressora = await (await g.Post(Impressoras, Dados(nome, EnvioImpressora.EscPosTexto, 42)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        try
        {
            Assert.Equal((EnvioImpressora.EscPosTexto, (int?)42), (impressora.Envio, impressora.Colunas));
            await g.Post($"{Impressoras}/{impressora.Id}/teste", new { }).Esperar(HttpStatusCode.Accepted);
            var teste = (await app.Impressoras.EsperarAsync("ESC/POS texto, 42 car.")).First();
            Assert.Equal((EnvioTalao.EscPosTexto, (int?)42), (teste.Documento.Envio, teste.Documento.Colunas));

            // A4: sempre pelo driver (o envio escolhido não se aplica).
            var a4 = await (await g.Put($"{Impressoras}/{impressora.Id}", Dados(nome, EnvioImpressora.EscPosImagem, 42, 210)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
            Assert.Equal((EnvioImpressora.Driver, (int?)null), (a4.Envio, a4.Colunas));
        }
        finally
        {
            await g.Post($"{Impressoras}/{impressora.Id}/activo", new { activo = false });
        }
    }

    private static bool Contem(byte[] bytes, byte[] parte)
    {
        for (var i = 0; i + parte.Length <= bytes.Length; i++)
            if (bytes.AsSpan(i, parte.Length).SequenceEqual(parte)) return true;
        return false;
    }
}
