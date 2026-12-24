using System.Net;
using System.Net.Http.Headers;
using ClosedXML.Excel;
using DocumentFormat.OpenXml;
using DocumentFormat.OpenXml.Packaging;
using DocumentFormat.OpenXml.Validation;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Importação de produtos: o modelo gerado pelo sistema e o modelo antigo (Modelos/), que os clientes já têm preenchido.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ImportacaoProdutosTests(AplicacaoTeste app)
{
    private const string Analisar = "/api/produtos/importacao/analisar", Importar = "/api/produtos/importacao";

    private static string CaminhoModelo()
    {
        for (var pasta = new DirectoryInfo(AppContext.BaseDirectory); pasta is not null; pasta = pasta.Parent)
        {
            var ficheiro = Path.Combine(pasta.FullName, "LAMGestRestaurant.Tests", "Modelos", "Modelo-Importacao-Produtos-antigo.xlsx");
            if (File.Exists(ficheiro))
                return ficheiro;
        }
        throw new FileNotFoundException("Modelo de importação não encontrado.");
    }

    /// <summary>Colunas do modelo: Código, Barras, Nome, Descrição, Categoria, Subcategoria, Tipo, Preço, Custo, Taxa, Cozinha, Disponível, Controla, Stock, Mínimo.</summary>
    private static MultipartFormDataContent Modelo(params object?[][] linhas)
    {
        using var livro = new XLWorkbook(CaminhoModelo());
        var folha = livro.Worksheet("Produtos");
        for (var l = 0; l < linhas.Length; l++)
            for (var c = 0; c < linhas[l].Length; c++)
                switch (linhas[l][c])
                {
                    case string s: folha.Cell(l + 2, c + 1).SetValue(s); break;
                    case double d: folha.Cell(l + 2, c + 1).SetValue(d); break;
                    case int n: folha.Cell(l + 2, c + 1).SetValue(n); break;
                }
        using var m = new MemoryStream();
        livro.SaveAs(m);
        return Ficheiro(m.ToArray());
    }

    private static MultipartFormDataContent Ficheiro(byte[] dados)
    {
        var conteudo = new ByteArrayContent(dados);
        conteudo.Headers.ContentType = new MediaTypeHeaderValue("application/vnd.openxmlformats-officedocument.spreadsheetml.sheet");
        return new MultipartFormDataContent { { conteudo, "ficheiro", "produtos.xlsx" } };
    }

    private static async Task<XLWorkbook> ModeloGeradoAsync(HttpClient c)
    {
        var resposta = await c.GetAsync("/api/produtos/importacao/modelo").Esperar(HttpStatusCode.OK);
        var dados = await resposta.Content.ReadAsByteArrayAsync();
        // O Excel recusa (ou «repara») um ficheiro fora do formato, mesmo que o ClosedXML o leia.
        using (var documento = SpreadsheetDocument.Open(new MemoryStream(dados), false))
            Assert.Empty(new OpenXmlValidator(FileFormatVersions.Office2013).Validate(documento).Select(e => $"{e.Path?.XPath}: {e.Description}"));
        if (Environment.GetEnvironmentVariable("MODELO_IMPORTACAO_COPIA") is { Length: > 0 } copia)
            await File.WriteAllBytesAsync(copia, dados);
        return new XLWorkbook(new MemoryStream(dados));
    }

    /// <summary>O modelo gerado com linhas preenchidas pelo título da coluna.</summary>
    private static MultipartFormDataContent Preencher(XLWorkbook livro, params (string Titulo, object Valor)[][] linhas)
    {
        var folha = livro.Worksheet("Produtos");
        var colunas = folha.Row(1).CellsUsed().ToDictionary(x => x.GetText(), x => x.Address.ColumnNumber);
        for (var l = 0; l < linhas.Length; l++)
            foreach (var (titulo, valor) in linhas[l])
                folha.Cell(l + 2, colunas[titulo]).SetValue(XLCellValue.FromObject(valor));
        using var m = new MemoryStream();
        livro.SaveAs(m);
        return Ficheiro(m.ToArray());
    }

    [Fact]
    public async Task Modelo_gerado_traz_os_dados_do_sistema_e_importa_preco_livre_balanca_e_tabelas()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var tabela = await (await admin.Post("/api/tabelas-preco", new { nome = Unico("Esplanada ", 40), descricao = (string?)null }).Esperar(HttpStatusCode.OK)).Ler<TabelaPrecoDto>();
        try
        {
            var coluna = $"Preço {tabela.Nome} (MT)";
            using var livro = await ModeloGeradoAsync(admin);
            Assert.Equal(["Produtos", "Instruções", "Exemplos", "Listas"], livro.Worksheets.Select(w => w.Name));
            var titulos = livro.Worksheet("Produtos").Row(1).CellsUsed().Select(x => x.GetText()).ToList();
            foreach (var esperado in new[] { coluna, "Pede preço", "Código na balança", "Impressora dos pedidos" })
                Assert.Contains(esperado, titulos);
            var listas = livro.Worksheet("Listas").CellsUsed().Select(x => x.GetText()).ToList();
            foreach (var esperado in new[] { "IVA 16%", "kg", "Sim", "Restaurante" })
                Assert.Contains(esperado, listas);
            var plu = Random.Shared.Next(100_000, 999_999);

            // Os exemplos do próprio modelo são linhas válidas (com outro código na balança: o do exemplo pode já existir).
            var exemplos = livro.Worksheet("Exemplos");
            var folha = livro.Worksheet("Produtos");
            for (var l = 2; l <= 5; l++)
                for (var n = 1; n <= titulos.Count; n++)
                    folha.Cell(l, n).SetValue(titulos[n - 1] == "Código na balança" && !exemplos.Cell(l, n).IsEmpty() ? plu : exemplos.Cell(l, n).Value);
            var analise = await (await admin.PostAsync(Analisar, Preencher(livro)).Esperar(HttpStatusCode.OK)).Ler<AnaliseImportacao>();
            Assert.Equal((4, 0, 0), (analise.Total, analise.ComErros, analise.ColunasIgnoradas.Count));

            var codigo = Cod();
            using var novo = await ModeloGeradoAsync(admin);
            (string, object)[] Com(string cod, object balanca) => [("Código", cod), ("Nome", "Carne importada"), ("Categoria", "Importados"), ("Tipo", "Outro"), ("Preço de venda (MT)", 620.5),
                (coluna, 700), ("Unidade", "kg"), ("Pede quantidade", "Sim"), ("Pede preço", "Sim"), ("Código na balança", balanca)];
            await admin.PostAsync(Importar, Preencher(novo, Com(codigo, plu))).Esperar(HttpStatusCode.OK);
            var p = (await ProdutoAsync(admin, codigo))!;
            Assert.Equal((620.5m, "kg", true, true, plu), (p.PrecoVenda, p.Unidade, p.PedeQuantidade, p.PedePreco, p.CodigoBalanca!.Value));
            await using (var db = app.CriarContexto())
                Assert.Equal(700m, await db.PrecosProdutos.Where(x => x.ProdutoId == p.Id && x.TabelaPrecoId == tabela.Id).Select(x => x.Preco).SingleAsync());

            // Balança: já usada, repetida no ficheiro e fora dos limites. Título desconhecido: avisa quais as colunas que não lê.
            using var errado = await ModeloGeradoAsync(admin);
            errado.Worksheet("Produtos").Cell(1, titulos.Count + 1).SetValue("Preço Esplanda (MT)");
            var livre = plu == 999_998 ? 999_997 : 999_998;
            var erros = await (await admin.PostAsync(Analisar, Preencher(errado, Com(Cod(), plu), Com(Cod(), livre), Com(Cod(), livre), Com(Cod(), 1_000_000), Com(Cod(), 1.5)))
                .Esperar(HttpStatusCode.OK)).Ler<AnaliseImportacao>();
            Assert.Equal(["Preço Esplanda (MT)"], erros.ColunasIgnoradas);
            string Erro(int linha) => Assert.Single(erros.Linhas.Single(x => x.Linha == linha).Erros);
            Assert.Contains($"código na balança {plu}", Erro(2));
            Assert.Empty(erros.Linhas.Single(x => x.Linha == 3).Erros);
            Assert.Contains("repetido no ficheiro (linha 3)", Erro(4));
            Assert.Contains("1 a 999999", Erro(5));
            Assert.Contains("1 a 999999", Erro(6));
        }
        finally
        {
            await using var db = app.CriarContexto();
            await db.TabelasPreco.Where(t => t.Id == tabela.Id).ExecuteUpdateAsync(s => s.SetProperty(t => t.Activo, false));
        }
    }

    private static object?[] Linha(string codigo, string nome = "Produto", object? preco = null, string? barras = null, string categoria = "Importados", string tipo = "Bar") =>
        [codigo, barras, nome, null, categoria, null, tipo, preco ?? 10.5];

    private static string Cod() => Unico("I", 10).ToUpperInvariant();

    private async Task<ProdutoDto?> ProdutoAsync(HttpClient c, string codigo) =>
        (await c.Obter<Pagina<ProdutoDto>>($"/api/produtos?pesquisa={codigo}&tamanho=5")).Itens.FirstOrDefault(p => p.Codigo == codigo);

    [Fact]
    public async Task Modelo_preenchido_cria_os_produtos_categorias_e_stock_inicial()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var (prato, bebida) = (Cod(), Cod());
        var barras = "78" + Random.Shared.NextInt64(100_000_000_000, 999_999_999_999);
        var categoria = Unico("Cat", 10);
        var conteudo = () => Modelo(
            [prato.ToLowerInvariant(), null, "Frango importado", "Com batata", categoria, "Grelhados", "Restaurante", 450.5, 180, "IVA 16%", "Sim", "Sim", "Não"],
            // Texto com vírgula decimal (colado de outro lado) e código de barras escrito como número.
            [bebida, barras, "Água importada", null, categoria, null, "bar", "50,75", "20", "Isento", "não", null, null, 24, 6]);

        var analise = await (await admin.PostAsync(Analisar, conteudo()).Esperar(HttpStatusCode.OK)).Ler<AnaliseImportacao>();
        Assert.Equal((2, 0), (analise.Total, analise.ComErros));
        Assert.Equal([categoria, $"{categoria} › Grelhados"], analise.CategoriasNovas);
        Assert.Equal(2, analise.Linhas[0].Linha);
        Assert.Null(await ProdutoAsync(admin, prato)); // analisar não grava

        var resultado = await (await admin.PostAsync(Importar, conteudo()).Esperar(HttpStatusCode.OK)).Ler<ResultadoImportacao>();
        Assert.Equal(2, resultado.Importados);

        var p = (await ProdutoAsync(admin, prato))!;
        Assert.Equal(("Frango importado", "Com batata", TipoProduto.Restaurante, 450.5m, 180m), (p.Nome, p.Descricao, p.Tipo, p.PrecoVenda, p.Custo));
        Assert.Equal(("Grelhados", 16m, true, true, false), (p.CategoriaNome, p.TaxaImpostoPercentagem!.Value, p.EnviaCozinha, p.Disponivel, p.ControlaStock));
        Assert.Null(p.ArtigoId);

        var b = (await ProdutoAsync(admin, bebida))!;
        Assert.Equal((barras, 50.75m, TipoProduto.Bar, false, true, true), (b.CodigoBarras, b.PrecoVenda, b.Tipo, b.EnviaCozinha, b.Disponivel, b.ControlaStock));
        await using var db = app.CriarContexto();
        Assert.Equal(24m, await db.StockSaldos.Where(s => s.ArtigoId == b.ArtigoId).SumAsync(s => s.Quantidade));
        Assert.Equal(6m, await db.Artigos.Where(a => a.Id == b.ArtigoId).Select(a => a.StockMinimo).SingleAsync());

        // Importar o mesmo ficheiro de novo não duplica: os códigos já existem.
        var repetida = await (await admin.PostAsync(Analisar, conteudo()).Esperar(HttpStatusCode.OK)).Ler<AnaliseImportacao>();
        Assert.Equal(2, repetida.ComErros);
        Assert.Empty(repetida.CategoriasNovas);
        await admin.PostAsync(Importar, conteudo()).Esperar(HttpStatusCode.UnprocessableEntity);
    }

    [Fact]
    public async Task Erros_aparecem_linha_a_linha_e_nada_e_gravado()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var (boa, repetida) = (Cod(), Cod());
        var categoria = Unico("Cat", 10);
        var conteudo = () => Modelo(
            Linha(boa, categoria: categoria),
            Linha(repetida, categoria: categoria),
            Linha(repetida, categoria: categoria),
            Linha("com espaço", categoria: categoria),
            Linha(Cod(), nome: "", categoria: categoria),
            Linha(Cod(), tipo: "Cozinha", categoria: categoria),
            Linha(Cod(), preco: "1.234,50", categoria: categoria),
            Linha(Cod(), preco: -1, categoria: categoria),
            Linha(Cod(), categoria: ""),
            [Cod(), null, "Taxa", null, categoria, null, "Bar", 1, null, "IVA 99%"],
            [Cod(), null, "Sem stock", null, categoria, null, "Bar", 1, null, null, null, null, "Não", 5],
            [Cod(), null, "Sim/Não", null, categoria, null, "Bar", 1, null, null, "Talvez"]);

        var analise = await (await admin.PostAsync(Analisar, conteudo()).Esperar(HttpStatusCode.OK)).Ler<AnaliseImportacao>();
        Assert.Equal((12, 10), (analise.Total, analise.ComErros));
        string Erro(int linha) => Assert.Single(analise.Linhas.Single(l => l.Linha == linha).Erros);
        Assert.Empty(analise.Linhas.Single(l => l.Linha == 2).Erros);
        Assert.Contains("repetido no ficheiro (linha 3)", Erro(4));
        Assert.Contains("só pode ter", Erro(5));
        Assert.Contains("Indique o nome", Erro(6));
        Assert.Contains("Restaurante, Bar ou Outro", Erro(7));
        Assert.Contains("não é um número válido", Erro(8));
        Assert.Contains("entre 0 e", Erro(9));
        Assert.Contains("Indique a categoria", Erro(10));
        Assert.Contains("não existe", Erro(11));
        Assert.Contains("não controla stock", Erro(12));
        Assert.Contains("Sim ou Não", Erro(13));

        // Tudo ou nada: nem a linha boa nem a categoria entram.
        await admin.PostAsync(Importar, conteudo()).Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Null(await ProdutoAsync(admin, boa));
        Assert.DoesNotContain(await admin.Obter<List<CategoriaDto>>("/api/categorias"), c => c.Nome == categoria);
    }

    [Fact]
    public async Task Colunas_de_unidade_armazem_e_quantidade()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var armazem = await (await admin.Post("/api/stock/armazens", new Application.Stock.GuardarArmazem(Unico("Arm ", 20))).Esperar(HttpStatusCode.OK)).Ler<Application.Stock.ArmazemDto>();
        var codigo = Cod();
        object?[] Com(string cod, string unidade, string nomeArmazem, string pede) =>
            [cod, null, "Arroz", null, "Importados", null, "Outro", 90, null, null, "Não", null, null, 10, null, unidade, nomeArmazem, pede];

        var errada = await (await admin.PostAsync(Analisar, Modelo(Com(Cod(), "saca", "Não existe", "Talvez"))).Esperar(HttpStatusCode.OK)).Ler<AnaliseImportacao>();
        Assert.Equal(3, Assert.Single(errada.Linhas).Erros.Count);

        await admin.PostAsync(Importar, Modelo(Com(codigo, "kg", armazem.Nome, "Sim"))).Esperar(HttpStatusCode.OK);
        var p = (await ProdutoAsync(admin, codigo))!;
        Assert.Equal(("kg", armazem.Id, true), (p.Unidade, p.ArmazemId, p.PedeQuantidade));
        await using var db = app.CriarContexto();
        Assert.Equal(10m, await db.StockSaldos.Where(s => s.ArtigoId == p.ArtigoId && s.ArmazemId == armazem.Id).Select(s => s.Quantidade).SingleAsync());
    }

    [Fact]
    public async Task GERAR_cria_codigos_de_barras_EAN13_e_coluna_da_impressora_dos_pedidos()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        const string UrlImpressoras = "/api/configuracoes/impressoras";
        var cozinha = await (await admin.Post(UrlImpressoras, new Application.Impressao.GuardarImpressora(Unico("Coz ", 20), FuncaoImpressora.Cozinha, ImpressorasTeste.Cozinha, 80, null, null))
            .Esperar(HttpStatusCode.OK)).Ler<Application.Impressao.ImpressoraDto>();
        try
        {
            object?[] Com(string cod, string barras, string impressora) =>
                [cod, barras, "Sopa", null, "Importados", null, "Restaurante", 80, null, null, null, null, "Não", null, null, null, null, null, impressora];

            var errada = await (await admin.PostAsync(Analisar, Modelo(Com(Cod(), "gerar", "Não existe"))).Esperar(HttpStatusCode.OK)).Ler<AnaliseImportacao>();
            Assert.Contains("A impressora «Não existe» não existe, está inactiva ou não é de Bar/Cozinha.", Assert.Single(errada.Linhas).Erros);

            // Várias linhas com GERAR não contam como repetidas; cada uma recebe um EAN-13 interno diferente.
            var (c1, c2, c3) = (Cod(), Cod(), Cod());
            var r = await (await admin.PostAsync(Importar, Modelo(Com(c1, "GERAR", cozinha.Nome), Com(c2, "gerar", ""), Com(c3, "", ""))).Esperar(HttpStatusCode.OK)).Ler<ResultadoImportacao>();
            Assert.Equal(3, r.Importados);
            var p1 = (await ProdutoAsync(admin, c1))!;
            var p2 = (await ProdutoAsync(admin, c2))!;
            foreach (var g in new[] { p1.CodigoBarras!, p2.CodigoBarras! })
            {
                Assert.Matches("^20[0-9]{11}$", g);
                Assert.Equal(g, ServicoCatalogo.Ean13(g[..12]));
            }
            Assert.NotEqual(p1.CodigoBarras, p2.CodigoBarras);
            Assert.Null((await ProdutoAsync(admin, c3))!.CodigoBarras);
            Assert.Equal(cozinha.Id, p1.ImpressoraId);
            Assert.Null(p2.ImpressoraId);
        }
        finally
        {
            await admin.Post($"{UrlImpressoras}/{cozinha.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
        }
    }

    [Fact]
    public async Task Exige_permissoes_e_recusa_ficheiros_invalidos()
    {
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        await garcom.GetAsync("/api/produtos/importacao/modelo").Esperar(HttpStatusCode.Forbidden);
        Assert.Equal(HttpStatusCode.Forbidden, (await garcom.PostAsync(Importar, Modelo(Linha(Cod())))).StatusCode);

        // Quem gere produtos mas não ajusta stock não lança stock inicial.
        var gestor = await app.ClienteComPermissoesAsync(Permissoes.ProdutosGerir);
        var analise = await (await gestor.PostAsync(Analisar, Modelo([Cod(), null, "Com stock", null, "Importados", null, "Bar", 1, null, null, null, null, null, 3]))
            .Esperar(HttpStatusCode.OK)).Ler<AnaliseImportacao>();
        Assert.Contains("permissão de ajustes de stock", Assert.Single(Assert.Single(analise.Linhas).Erros));

        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        await admin.PostAsync(Analisar, Ficheiro("isto não é excel"u8.ToArray())).Esperar(HttpStatusCode.UnprocessableEntity);

        using var semTitulos = new XLWorkbook();
        semTitulos.AddWorksheet("Produtos").Cell(1, 1).SetValue("Outra coisa");
        using var m = new MemoryStream();
        semTitulos.SaveAs(m);
        await admin.PostAsync(Analisar, Ficheiro(m.ToArray())).Esperar(HttpStatusCode.UnprocessableEntity);

        var vazio = await (await admin.PostAsync(Analisar, Modelo()).Esperar(HttpStatusCode.OK)).Ler<AnaliseImportacao>();
        Assert.Equal(0, vazio.Total);
        await admin.PostAsync(Importar, Modelo()).Esperar(HttpStatusCode.UnprocessableEntity);
    }
}
