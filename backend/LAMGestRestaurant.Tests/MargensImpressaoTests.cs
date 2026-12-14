using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Infrastructure.Impressao;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Margens esquerda/direita afinadas na impressora (e na impressão pelo navegador): desenho, validação, página de teste e auditoria.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class MargensImpressaoTests(AplicacaoTeste app)
{
    private const string Impressoras = "/api/configuracoes/impressoras";

    private sealed class Medidor : IMedidorTexto
    {
        public double Largura(string texto, EstiloTexto estilo) => texto.Length * 1.5;
        public double Altura(EstiloTexto estilo) => 3;
    }

    private static DocumentoImpressao Documento(double? esquerda, double? direita) =>
        new("Teste", [new LinhaImpressao("Frango", "450,00 MT"), LinhaImpressao.Traco], MargemEsquerdaMm: esquerda, MargemDireitaMm: direita);

    private static (double X, double Fim) Limites(PaginaDisposta pagina)
    {
        var linha = pagina.Operacoes.OfType<OpLinha>().Single();
        return (pagina.Operacoes.OfType<OpTexto>().First(t => t.Texto == "Frango").X, linha.X2);
    }

    [Fact]
    public void Margens_afinadas_deslocam_o_texto_nos_taloes_e_no_A4()
    {
        // Na área que a impressora imprime (72 mm no rolo de 80): a partir do seu início.
        var (x, fim) = Limites(Assert.Single(Disposicao.Dispor(Documento(3, 2), 80, null, new Medidor(), 72)));
        Assert.Equal(3, x, 3);
        Assert.Equal(70, fim, 3);
        // Só uma margem: a outra fica a do sistema.
        (x, fim) = Limites(Assert.Single(Disposicao.Dispor(Documento(null, 4), 80, null, new Medidor(), 72)));
        Assert.Equal(Disposicao.MargemImpressora, x, 3);
        Assert.Equal(68, fim, 3);
        // PDF/pré-visualização no papel inteiro: a área de 72 mm fica centrada (começa nos 4 mm).
        (x, fim) = Limites(Assert.Single(Disposicao.Dispor(Documento(3, 2), 80, null, new Medidor())));
        Assert.Equal(7, x, 3);
        Assert.Equal(74, fim, 3);
        // A4: da borda da folha.
        var a4 = Assert.Single(Disposicao.Dispor(Documento(20, 10), 210, null, new Medidor()));
        Assert.Equal(20, a4.Operacoes.OfType<OpTexto>().First(t => t.Texto == "Frango").X, 3);
        Assert.Contains(a4.Operacoes.OfType<OpLinha>(), l => Math.Abs(l.X1 - 20) < 0.001 && Math.Abs(l.X2 - 200) < 0.001);
        // Sem margens: igual a antes. Margens que deixariam menos de 20 mm de texto (rolo de 58): ignoradas.
        Assert.Equal(Disposicao.MargemImpressora, Limites(Assert.Single(Disposicao.Dispor(Documento(null, null), 80, null, new Medidor(), 72))).X, 3);
        Assert.Equal(Disposicao.MargemImpressora, Limites(Assert.Single(Disposicao.Dispor(Documento(15, 15), 58, null, new Medidor(), 48))).X, 3);
    }

    [Fact]
    public async Task Margens_da_impressora_validadas_guardadas_na_pagina_de_teste_e_na_auditoria()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        GuardarImpressora Dados(string nome, decimal? esq, decimal? dir) =>
            new(nome, FuncaoImpressora.Caixa, ImpressorasTeste.Caixa, 80, null, c.Sessao.TerminalId, MargemEsquerdaMm: esq, MargemDireitaMm: dir);

        var nome = Unico("Margens ");
        await g.Post(Impressoras, Dados(nome, 21, null)).Esperar(HttpStatusCode.UnprocessableEntity);
        await g.Post(Impressoras, Dados(nome, -1, null)).Esperar(HttpStatusCode.UnprocessableEntity);
        await g.Post(Impressoras, Dados(nome, 12, 9)).Esperar(HttpStatusCode.UnprocessableEntity); // juntas mais de 20 mm
        var impressora = await (await g.Post(Impressoras, Dados(nome, 1.55m, 2m)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        try
        {
            Assert.Equal((1.6m, 2m), (impressora.MargemEsquerdaMm, impressora.MargemDireitaMm)); // uma casa decimal
            Assert.Contains(await g.Obter<List<ImpressoraDto>>(Impressoras), i => i.Id == impressora.Id && i.MargemEsquerdaMm == 1.6m);

            // Página de teste: leva as margens no documento (o agente e o servidor desenham-nas) e mostra-as.
            await g.Post($"{Impressoras}/{impressora.Id}/teste", new { }).Esperar(HttpStatusCode.Accepted);
            var teste = (await app.Impressoras.EsperarAsync("esq. 1,6 mm / dir. 2 mm")).First();
            Assert.Equal((1.6, 2.0), (teste.Documento.MargemEsquerdaMm, teste.Documento.MargemDireitaMm));
            Assert.Contains("|< esquerda", teste.Texto);

            // Vazio = as do sistema: o documento deixa de levar margens.
            await g.Put($"{Impressoras}/{impressora.Id}", Dados(nome, null, null)).Esperar(HttpStatusCode.OK);
            await g.Post($"{Impressoras}/{impressora.Id}/teste", new { }).Esperar(HttpStatusCode.Accepted);
            await Task.Delay(300);
            var semMargens = (await app.Impressoras.EsperarAsync(nome, 2)).Last();
            Assert.Null(semMargens.Documento.MargemEsquerdaMm);
            Assert.Contains("as do sistema", semMargens.Texto);

            await using var db = app.CriarContexto();
            Assert.True(await db.RegistosAuditoria.AnyAsync(r => r.Accao == "impressora.criar" && r.EntidadeId == impressora.Id.ToString() && r.Detalhes!.Contains("MargemEsquerdaMm")));
        }
        finally
        {
            await g.Post($"{Impressoras}/{impressora.Id}/activo", new { activo = false });
        }
    }

    [Fact]
    public async Task Margens_da_impressao_pelo_navegador_validadas_e_nas_configuracoes_publicas()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        Task<HttpResponseMessage> Definir(string esq, string dir) => g.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string>
        {
            [ChavesConfiguracao.NavegadorMargemEsquerda] = esq, [ChavesConfiguracao.NavegadorMargemDireita] = dir,
        }));
        try
        {
            foreach (var errado in new[] { "abc", "21", "-1", "1,5,5" })
                await Definir(errado, "").Esperar(HttpStatusCode.UnprocessableEntity);
            await Definir("1.5", "2,5").Esperar(HttpStatusCode.OK);
            var publicas = await g.Obter<ConfiguracoesPublicas>("/api/configuracoes/publicas");
            Assert.Equal((1.5m, 2.5m), (publicas.MargemEsquerdaNavegador, publicas.MargemDireitaNavegador));
        }
        finally
        {
            await Definir("", "").Esperar(HttpStatusCode.OK);
        }
        var limpas = await g.Obter<ConfiguracoesPublicas>("/api/configuracoes/publicas");
        Assert.Null(limpas.MargemEsquerdaNavegador);
    }
}
