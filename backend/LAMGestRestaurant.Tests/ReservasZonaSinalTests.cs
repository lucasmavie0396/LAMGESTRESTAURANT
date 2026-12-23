using System.Net;
using LAMGestRestaurant.Application.Agenda;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Reservas;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Domain.Sistema;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Reserva de uma zona ou de todo o estabelecimento, sinal no caixa e na conta, recibo e relatórios.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class ReservasZonaSinalTests(AplicacaoTeste app)
{
    private const string Url = "/api/reservas";
    private static int _dia = 400;

    /// <summary>A base é partilhada: cada teste usa um dia só seu, longe dos outros (12:00 em Maputo).</summary>
    private static DateTime Dia() => DateTime.UtcNow.Date.AddDays(Interlocked.Add(ref _dia, 10)).AddHours(10);

    private static GuardarReserva Dados(DateTime inicio, AmbitoReserva ambito, int? zona = null, int? mesa = null, int pessoas = 4, int minutos = 240, ReceberSinal? sinal = null,
        decimal? combinado = null, string nome = "Ana Mondlane") =>
        new(null, nome, "840000000", inicio, minutos, pessoas, mesa, null, null, ambito, zona, "Casamento", combinado, sinal);

    private static async Task<ReservaDto> CriarAsync(CenarioVenda c, GuardarReserva dados) =>
        await (await c.Gerente.PostComChave(Url, CenarioVenda.Chave(), dados).Esperar(HttpStatusCode.OK)).Ler<ReservaDto>();

    private static async Task RecusadaAsync(Task<HttpResponseMessage> pedido, HttpStatusCode estado, params string[] textos)
    {
        var corpo = System.Text.RegularExpressions.Regex.Unescape(await (await pedido.Esperar(estado)).Content.ReadAsStringAsync());
        Assert.All(textos, t => Assert.Contains(t, corpo));
    }

    private static string Texto(DocumentoImpressao d) => TextoDocumento.De(d).Replace(" | ", " ");

    private sealed record Recibo(string? Impressora, int? LarguraPapelMm, DocumentoImpressao Documento);

    private static async Task<string> ReciboAsync(CenarioVenda c, int id) =>
        Texto((await (await c.Gerente.Post($"{Url}/{id}/recibo", new { semImpressora = true }).Esperar(HttpStatusCode.OK)).Ler<Recibo>()).Documento);

    [Fact]
    public async Task Zona_e_estabelecimento_bloqueiam_nos_dois_sentidos_e_a_lotacao_pede_confirmacao()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var outra = await CenarioVenda.CriarAsync(app);
        var zona = c.Mesa1.ZonaId;
        var dia = Dia();

        // Zona reservada: a mesa dela e a casa toda ficam ocupadas; a outra zona não.
        var daZona = await CriarAsync(c, Dados(dia, AmbitoReserva.Zona, zona));
        Assert.Equal((AmbitoReserva.Zona, zona, c.Mesa1.ZonaNome, (int?)null, "Casamento"), (daZona.Ambito, daZona.ZonaId, daZona.ZonaNome, daZona.MesaId, daZona.Evento));
        await RecusadaAsync(c.Gerente.Post(Url, Dados(dia.AddHours(1), AmbitoReserva.Mesa, mesa: c.Mesa1.Id)), HttpStatusCode.Conflict, "Ana Mondlane", "Zona ");
        await RecusadaAsync(c.Gerente.Post(Url, Dados(dia.AddHours(1), AmbitoReserva.Zona, zona)), HttpStatusCode.Conflict, "Ana Mondlane");
        await c.Gerente.Post(Url, Dados(dia.AddHours(4), AmbitoReserva.Mesa, mesa: c.Mesa1.Id)).Esperar(HttpStatusCode.OK); // começa quando a zona fica livre
        await c.Gerente.Post(Url, Dados(dia, AmbitoReserva.Mesa, mesa: outra.Mesa1.Id, nome: "Beto")).Esperar(HttpStatusCode.OK);
        var casa = Dados(dia.AddHours(1), AmbitoReserva.Estabelecimento, minutos: 120);
        await RecusadaAsync(c.Gerente.Post(Url, casa), HttpStatusCode.Conflict, "Ana Mondlane", "Beto");

        // Mesa primeiro, zona depois: também recusa.
        var dia2 = Dia();
        await c.Gerente.Post(Url, Dados(dia2, AmbitoReserva.Mesa, mesa: c.Mesa2.Id, nome: "Carla")).Esperar(HttpStatusCode.OK);
        await RecusadaAsync(c.Gerente.Post(Url, Dados(dia2, AmbitoReserva.Zona, zona)), HttpStatusCode.Conflict, "Carla", "Mesa ");

        // Casa toda, por três dias: bloqueia mesas, zonas e reservas ainda sem mesa, e aparece em cada um dos dias.
        var dia3 = Dia();
        var tudo = await CriarAsync(c, Dados(dia3, AmbitoReserva.Estabelecimento, minutos: 3 * 1440, nome: "Empresa Sol"));
        foreach (var r in new[] { Dados(dia3, AmbitoReserva.Mesa, mesa: outra.Mesa1.Id), Dados(dia3.AddDays(1), AmbitoReserva.Zona, zona), Dados(dia3.AddDays(2), AmbitoReserva.Mesa) })
            await RecusadaAsync(c.Gerente.Post(Url, r), HttpStatusCode.Conflict, "Empresa Sol", "Todo o estabelecimento");
        Assert.Contains(await c.Gerente.Obter<List<ReservaDto>>($"{Url}?desde={dia3.AddDays(2):yyyy-MM-dd}&ate={dia3.AddDays(2):yyyy-MM-dd}"), r => r.Id == tudo.Id);

        // Mais pessoas do que lugares (duas mesas de 4): avisa e aceita com confirmação.
        var cheia = Dados(Dia(), AmbitoReserva.Zona, zona, pessoas: 50);
        await RecusadaAsync(c.Gerente.Post(Url, cheia), HttpStatusCode.UnprocessableEntity, "só tem 8 lugares");
        await c.Gerente.Post(Url, cheia with { ConfirmarLotacao = true }).Esperar(HttpStatusCode.OK);

        // Com reservas por cumprir, a zona não passa a zona de serviços.
        await RecusadaAsync(c.Gerente.Put($"/api/zonas/{zona}", new GuardarZona(c.Mesa1.ZonaNome, 0, Tipo: TipoZona.Servicos)), HttpStatusCode.UnprocessableEntity, "reservas por cumprir");
    }

    [Fact]
    public async Task Estabelecimento_reservado_fecha_a_agenda_e_marcacoes_impedem_a_reserva()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var zona = await (await g.Post("/api/zonas", new GuardarZona(Unico("Spa "), 0, Tipo: TipoZona.Servicos)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        var lugar = await (await g.Post("/api/mesas", new GuardarMesa(Unico("Cad", 10), zona.Id, 1, null)).Esperar(HttpStatusCode.Created)).Ler<MesaDto>();
        var p = await (await g.Post("/api/produtos", new GuardarProduto(Unico("S", 10), null, Unico("Corte "), null, c.Prato.CategoriaId, TipoProduto.Outro, 600m, 0m,
            c.Prato.TaxaImpostoId, null, false, true, null)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();
        var servico = await (await g.Put("/api/agenda/servicos", new GuardarServicoAgenda(p.Id, 30, [lugar.Id])).Esperar(HttpStatusCode.OK)).Ler<ServicoAgendaDto>();
        HorarioProfissionalDto[] semana = [.. Enumerable.Range(0, 7).Select(d => new HorarioProfissionalDto(d, "08:00", "20:00", null, null))];
        var ana = await (await g.Post("/api/agenda/profissionais", new GuardarProfissional(Unico("Ana "), null, 0, [servico.Id], semana, null)).Esperar(HttpStatusCode.OK)).Ler<ProfissionalDto>();
        Task<HttpResponseMessage> Marcar(DateTime inicio) => g.PostComChave("/api/marcacoes", CenarioVenda.Chave(),
            new GuardarMarcacao(null, "Marta Sitoe", null, inicio, [new ServicoPedido(p.Id, ana.Id)], null));

        await RecusadaAsync(g.Post(Url, Dados(Dia(), AmbitoReserva.Zona, zona.Id)), HttpStatusCode.UnprocessableEntity, "Use as Marcações");

        var dia = Dia();
        await Marcar(dia).Esperar(HttpStatusCode.Created);
        await RecusadaAsync(g.Post(Url, Dados(dia, AmbitoReserva.Estabelecimento)), HttpStatusCode.Conflict, "Marta Sitoe", "marcação");
        await g.Post(Url, Dados(dia.AddHours(1), AmbitoReserva.Estabelecimento, nome: "Empresa Lua")).Esperar(HttpStatusCode.OK);
        await RecusadaAsync(Marcar(dia.AddHours(2)), HttpStatusCode.Conflict, "Empresa Lua");
        await Marcar(dia.AddHours(5)).Esperar(HttpStatusCode.Created); // a casa já está livre
    }

    [Fact]
    public async Task Mesa_de_zona_reservada_mostra_a_reserva_e_pede_confirmacao_para_abrir()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var reserva = await CriarAsync(c, Dados(DateTime.UtcNow.AddMinutes(30), AmbitoReserva.Zona, c.Mesa1.ZonaId));

        var mesa = await c.Gerente.Obter<MesaDto>($"/api/mesas/{c.Mesa1.Id}");
        Assert.Equal((reserva.Id, "Ana Mondlane", AmbitoReserva.Zona, true), (mesa.Reserva!.Id, mesa.Reserva.NomeCliente, mesa.Reserva.Ambito, mesa.Reserva.Confirmar));
        Assert.Equal("Ana Mondlane", mesa.NomeReserva);
        var novo = new NovoPedido(TipoPedido.Mesa, c.Mesa1.Id, null, null, 2, null, null, null, false, [new NovoItem(c.Bebida.Id, 1, null)]);
        await RecusadaAsync(c.Gerente.PostComChave("/api/pedidos", CenarioVenda.Chave(), novo), HttpStatusCode.UnprocessableEntity, "incluída na reserva de Ana Mondlane");
        await c.Gerente.PostComChave("/api/pedidos", CenarioVenda.Chave(), novo with { ConfirmarMesaReservada = true }).Esperar(HttpStatusCode.Created);
    }

    [Fact]
    public async Task Sinal_entra_no_caixa_uma_so_vez_desconta_na_conta_e_o_resto_devolve_se()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var (dinheiro, metodo) = (c.Metodos["DINHEIRO"], c.Metodos[ServicoSinais.CodigoMetodo]);
        var dados = Dados(Dia(), AmbitoReserva.Zona, c.Mesa1.ZonaId, combinado: 5000m, sinal: new ReceberSinal(600m, dinheiro));

        await c.Gerente.Post(Url, dados).Esperar(HttpStatusCode.UnprocessableEntity); // há dinheiro: a chave é obrigatória
        await RecusadaAsync(c.Gerente.PostComChave(Url, CenarioVenda.Chave(), dados with { Sinal = new ReceberSinal(6000m, dinheiro) }), HttpStatusCode.UnprocessableEntity, "valor combinado");
        await c.Gerente.PostComChave(Url, CenarioVenda.Chave(), dados with { Sinal = new ReceberSinal(100m, metodo) }).Esperar(HttpStatusCode.UnprocessableEntity);
        var chave = CenarioVenda.Chave();
        var r = await (await c.Gerente.PostComChave(Url, chave, dados).Esperar(HttpStatusCode.OK)).Ler<ReservaDto>();
        Assert.Equal(r.Id, (await (await c.Gerente.PostComChave(Url, chave, dados).Esperar(HttpStatusCode.OK)).Ler<ReservaDto>()).Id);
        Assert.Equal((600m, 600m), (r.SinalRecebido, r.SaldoSinal));
        Assert.Matches(@"^RR-\d{4}-\d{6}$", r.NumeroRecibo);
        Assert.Equal(1600m, await app.EsperadoAsync(c.Sessao.Id, dinheiro));

        // Segundo sinal, por M-Pesa (exige referência), e recibo com os dois.
        await c.Gerente.PostComChave($"{Url}/{r.Id}/sinais", CenarioVenda.Chave(), new ReceberSinal(400m, c.Metodos["MPESA"])).Esperar(HttpStatusCode.UnprocessableEntity);
        r = await (await c.Gerente.PostComChave($"{Url}/{r.Id}/sinais", CenarioVenda.Chave(), new ReceberSinal(400m, c.Metodos["MPESA"], "MP123")).Esperar(HttpStatusCode.OK)).Ler<ReservaDto>();
        Assert.Equal(1000m, r.SaldoSinal);
        var recibo = await ReciboAsync(c, r.Id);
        foreach (var t in new[] { "RECIBO DE RESERVA", r.NumeroRecibo!, "Valor combinado 5 000,00", "Sinal recebido antes 600,00", "SINAL RECEBIDO 400,00", "MP123", "Falta pagar 4 000,00", "Não serve de factura" })
            Assert.Contains(t, recibo);

        // Na conta: desconta o sinal, não entra outra vez no caixa e não se dá troco dele.
        Assert.Contains(await c.Gerente.Obter<List<ReservaComSinal>>("/api/sinais-reservas"), x => x.Id == r.Id && x.Saldo == 1000m);
        var pedido = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2)); // 901,00
        Task<HttpResponseMessage> Pagar(decimal valor) => c.PagarAsync(c.Gerente, pedido.Id, ServicoSinais.CodigoMetodo, valor, referencia: $"{r.Id}");
        pedido = await (await Pagar(300m).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        await c.Gerente.Post($"/api/pagamentos/{Assert.Single(pedido.Pagamentos).Id}/anular", new { motivo = "Engano" }).Esperar(HttpStatusCode.OK);
        pedido = await (await Pagar(901m).Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
        Assert.Equal(EstadoPedido.Pago, pedido.Estado);
        Assert.Equal(1600m, await app.EsperadoAsync(c.Sessao.Id, dinheiro));
        r = (await c.Gerente.Obter<List<ReservaDto>>($"{Url}?desde={r.InicioUtc:yyyy-MM-dd}&ate={r.InicioUtc:yyyy-MM-dd}")).Single(x => x.Id == r.Id);
        Assert.Equal((EstadoReserva.Chegada, 99m), (r.Estado, r.SaldoSinal));

        // Concluir com sinal por usar obriga a decidir; devolver sai da gaveta.
        await RecusadaAsync(c.Gerente.Post($"{Url}/{r.Id}/estado", new AlterarEstadoReserva(EstadoReserva.Concluida, null, r.RowVersion)), HttpStatusCode.UnprocessableEntity, "devolver ou reter");
        r = await (await c.Gerente.Post($"{Url}/{r.Id}/estado", new AlterarEstadoReserva(EstadoReserva.Concluida, null, r.RowVersion,
            new AcertarSinal(DestinoSinal.Devolver, "Sobrou do sinal", dinheiro))).Esperar(HttpStatusCode.OK)).Ler<ReservaDto>();
        Assert.Equal((0m, 901m), (r.SaldoSinal, r.SinalRecebido));
        Assert.Equal(1501m, await app.EsperadoAsync(c.Sessao.Id, dinheiro));
        Assert.Equal([TipoMovimentoSinal.Recebido, TipoMovimentoSinal.Recebido, TipoMovimentoSinal.Descontado, TipoMovimentoSinal.DescontoAnulado, TipoMovimentoSinal.Descontado, TipoMovimentoSinal.Devolvido],
            (await c.Gerente.Obter<List<MovimentoSinalDto>>($"{Url}/{r.Id}/sinais")).Select(m => m.Tipo));

        // Fecho de caixa: secção própria, sem contar o sinal nas vendas em dinheiro.
        var sessao = await c.Gerente.Obter<SessaoCaixaDto>($"/api/caixa/sessoes/{c.Sessao.Id}");
        Assert.DoesNotContain(sessao.PorMetodo, m => m.MetodoPagamentoId == metodo);
        await c.Gerente.Post($"/api/caixa/sessoes/{c.Sessao.Id}/fechar", new FecharCaixa([.. sessao.PorMetodo.Where(m => m.Contar)
            .Select(m => new ContagemMetodo(m.MetodoPagamentoId, m.MetodoPagamentoId == dinheiro ? 1501m : m.MetodoPagamentoId == c.Metodos["MPESA"] ? 400m : 0m))], null, sessao.RowVersion)).Esperar(HttpStatusCode.OK);
        var fecho = Texto(await c.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=FechoCaixa&sessaoId={c.Sessao.Id}"));
        foreach (var t in new[] { "Sinais de reservas", "Recebidos (2) 1 000,00", "Devolvidos -99,00", "Descontados em contas (já recebidos antes) 901,00" })
            Assert.Contains(t, fecho);
    }

    [Fact]
    public async Task Cancelar_retem_o_sinal_com_motivo_e_so_com_permissao()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var dinheiro = c.Metodos["DINHEIRO"];
        var r = await CriarAsync(c, Dados(Dia(), AmbitoReserva.Mesa, mesa: c.Mesa1.Id, sinal: new ReceberSinal(250m, dinheiro)));
        var cancelar = new AlterarEstadoReserva(EstadoReserva.Cancelada, "Cliente desistiu", r.RowVersion, new AcertarSinal(DestinoSinal.Reter, "Aviso em cima da hora"));

        var semAnular = await app.ClienteComPermissoesAsync(Permissoes.ReservasGerir);
        await semAnular.Post($"{Url}/{r.Id}/estado", cancelar).Esperar(HttpStatusCode.Forbidden);
        await semAnular.PostComChave(Url, CenarioVenda.Chave(), Dados(Dia(), AmbitoReserva.Mesa, sinal: new ReceberSinal(10m, dinheiro))).Esperar(HttpStatusCode.UnprocessableEntity); // sem caixa aberto
        var cancelada = await (await c.Gerente.Post($"{Url}/{r.Id}/estado", cancelar).Esperar(HttpStatusCode.OK)).Ler<ReservaDto>();
        Assert.Equal((EstadoReserva.Cancelada, 0m), (cancelada.Estado, cancelada.SaldoSinal));
        Assert.Equal(1250m, await app.EsperadoAsync(c.Sessao.Id, dinheiro)); // fica para a casa
        Assert.Contains("RESERVA CANCELADA", await ReciboAsync(c, r.Id));

        await using var db = app.CriarContexto();
        Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "reserva.sinal-reter" && a.EntidadeId == r.Id.ToString()));

        var hoje = DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo")));
        var rel = await c.Gerente.Obter<RelatorioSinais>($"/api/relatorios/sinais-reservas?desde={hoje:yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}");
        Assert.True(rel.Retido >= 250m && rel.Recebido >= 250m);
        Assert.Contains(rel.Linhas, l => l.ReservaId == r.Id && l.Tipo == TipoMovimentoSinal.Retido && l.Motivo == "Aviso em cima da hora");
        Assert.Contains("Retidos", Texto(await c.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=SinaisReservas&desde={hoje:yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}")));
        await semAnular.GetAsync("/api/relatorios/documento?tipo=SinaisReservas").Esperar(HttpStatusCode.Forbidden);
    }

    [Fact]
    public async Task Recibo_sai_na_impressora_do_terminal_no_papel_configurado()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var impressora = await (await c.Gerente.Post("/api/configuracoes/impressoras",
            new GuardarImpressora(Unico("Pagamentos "), FuncaoImpressora.Caixa, ImpressorasTeste.Caixa, 80, null, c.Sessao.TerminalId)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        Task Papel(string papel) => c.Gerente.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.PrefixoPapel + "reserva"] = papel })).Esperar(HttpStatusCode.OK);
        try
        {
            // Sem indicar o terminal, sai no do caixa onde o sinal entrou.
            var r = await CriarAsync(c, Dados(Dia(), AmbitoReserva.Zona, c.Mesa1.ZonaId, sinal: new ReceberSinal(300m, c.Metodos["DINHEIRO"])));
            await c.Gerente.Post($"{Url}/{r.Id}/recibo", new ImprimirReciboNoTerminal(null)).Esperar(HttpStatusCode.OK);
            Assert.Equal((ImpressorasTeste.Caixa, 80), Assert.Single((await app.Impressoras.EsperarAsync(r.NumeroRecibo!)).Select(x => (x.Impressora, x.LarguraPapelMm))));
            await Papel("58");
            await c.Gerente.Post($"{Url}/{r.Id}/recibo", new ImprimirReciboNoTerminal(null)).Esperar(HttpStatusCode.OK);
            Assert.Equal(58, (await app.Impressoras.EsperarAsync(r.NumeroRecibo!, quantos: 2))[^1].LarguraPapelMm);
        }
        finally
        {
            await Papel("");
            await c.Gerente.Post($"/api/configuracoes/impressoras/{impressora.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
        }
    }

    [Fact]
    public async Task Comprovativo_sem_sinal_condicoes_agenda_e_relatorio_por_tipo_de_reserva()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var dia = Dia();
        var r = await CriarAsync(c, Dados(dia, AmbitoReserva.Zona, c.Mesa1.ZonaId, pessoas: 7, combinado: 1200m));
        await CriarAsync(c, Dados(dia.AddDays(1), AmbitoReserva.Estabelecimento, pessoas: 5, nome: "Empresa Mar"));

        Task Condicoes(string texto) => c.Gerente.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { [ChavesConfiguracao.ReservaCondicoes] = texto })).Esperar(HttpStatusCode.OK);
        await Condicoes("Cancelar com 48 h.\nLoiça partida paga-se.");
        try
        {
            var texto = await ReciboAsync(c, r.Id);
            foreach (var t in new[] { "COMPROVATIVO DE RESERVA", $"Reserva n.º {r.Id}", $"Zona {r.ZonaNome}", "Casamento", "Valor combinado 1 200,00", "Cancelar com 48 h.", "Loiça partida paga-se." })
                Assert.Contains(t, texto);
            Assert.DoesNotContain("Falta pagar", texto);
        }
        finally
        {
            await Condicoes("");
        }

        var periodo = $"desde={dia:yyyy-MM-dd}&ate={dia.AddDays(1):yyyy-MM-dd}";
        var sala = await app.ClienteComPermissoesAsync(Permissoes.ReservasGerir);
        var agenda = Texto(await sala.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=AgendaReservas&{periodo}"));
        foreach (var t in new[] { "AGENDA DE RESERVAS", "Ana Mondlane", "Empresa Mar", "Todo o estabelecimento", "12:00–16:00", "por confirmar" })
            Assert.Contains(t, agenda);
        var rel = await c.Gerente.Obter<RelatorioReservas>($"/api/relatorios/reservas?{periodo}");
        Assert.Equal([(AmbitoReserva.Zona, 1, 7, 1200m), (AmbitoReserva.Estabelecimento, 1, 5, 0m)], rel.PorAmbito!.Select(x => (x.Ambito, x.Reservas, x.Pessoas, x.ValorCombinado)));
        Assert.Contains("Por tipo de reserva", Texto(await c.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=Reservas&{periodo}")));
    }
}
