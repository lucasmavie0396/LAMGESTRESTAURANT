using System.Net;
using LAMGestRestaurant.Application.Agenda;
using LAMGestRestaurant.Application.Catalogo;
using LAMGestRestaurant.Application.Clientes;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Reservas;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Sistema;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Agenda de marcações do salão ou spa: disponibilidade, atribuição automática, conta no POS e relatórios.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class MarcacoesTests(AplicacaoTeste app)
{
    private static readonly TimeZoneInfo Fuso = TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo");

    /// <summary>Uma segunda-feira daqui a pelo menos uma semana.</summary>
    private static readonly DateOnly Segunda = ProximaSegunda();

    private static DateOnly ProximaSegunda()
    {
        var d = DateOnly.FromDateTime(DateTime.UtcNow).AddDays(7);
        while (d.DayOfWeek != DayOfWeek.Monday) d = d.AddDays(1);
        return d;
    }

    private static DateTime As(string hora, int dias = 0) =>
        TimeZoneInfo.ConvertTimeToUtc(Segunda.AddDays(dias).ToDateTime(TimeOnly.ParseExact(hora, "HH:mm")), Fuso);

    private sealed record Salao(CenarioVenda C, ProdutoDto Corte, ProdutoDto Massagem, MesaDto Cadeira1, MesaDto Cadeira2, ZonaDto Zona, ProfissionalDto Ana, ProfissionalDto Rosa)
    {
        public HttpClient Cliente => C.Gerente;
    }

    private static readonly HorarioProfissionalDto[] Semana = [.. Enumerable.Range(1, 5).Select(d => new HorarioProfissionalDto(d, "09:00", "17:00", "12:00", "13:00"))];

    /// <summary>Zona de serviços com duas cadeiras; Ana faz corte e massagem, Rosa só massagem (segunda a sexta, 9h às 17h, pausa às 12h).</summary>
    private async Task<Salao> CriarAsync()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var g = c.Gerente;
        var zona = await (await g.Post("/api/zonas", new GuardarZona(Unico("Spa "), 0, Tipo: TipoZona.Servicos)).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
        async Task<MesaDto> Lugar() => await (await g.Post("/api/mesas", new GuardarMesa(Unico("Cad", 10), zona.Id, 1, null)).Esperar(HttpStatusCode.Created)).Ler<MesaDto>();
        MesaDto l1 = await Lugar(), l2 = await Lugar();
        async Task<(ProdutoDto, ServicoAgendaDto)> Servico(string nome, decimal preco, int minutos)
        {
            var p = await (await g.Post("/api/produtos", new GuardarProduto(Unico("S", 10), null, Unico(nome + " "), null, c.Prato.CategoriaId,
                TipoProduto.Outro, preco, 0m, c.Prato.TaxaImpostoId, null, false, true, null)).Esperar(HttpStatusCode.Created)).Ler<ProdutoDto>();
            return (p, await (await g.Put("/api/agenda/servicos", new GuardarServicoAgenda(p.Id, minutos, [l1.Id, l2.Id])).Esperar(HttpStatusCode.OK)).Ler<ServicoAgendaDto>());
        }
        var (corte, sCorte) = await Servico("Corte", 600m, 30);
        var (massagem, sMassagem) = await Servico("Massagem", 1500m, 60);
        async Task<ProfissionalDto> Profissional(string nome, params int[] servicos) =>
            await (await g.Post("/api/agenda/profissionais", new GuardarProfissional(Unico(nome + " "), null, 0, servicos, Semana, null)).Esperar(HttpStatusCode.OK)).Ler<ProfissionalDto>();
        return new Salao(c, corte, massagem, l1, l2, zona, await Profissional("Ana", sCorte.Id, sMassagem.Id), await Profissional("Rosa", sMassagem.Id));
    }

    private static GuardarMarcacao Dados(DateTime inicio, params ServicoPedido[] servicos) => new(null, "Marta Sitoe", "84 000 0000", inicio, servicos, null);

    private static Task<HttpResponseMessage> Marcar(Salao s, GuardarMarcacao dados, string? chave = null) =>
        s.Cliente.PostComChave("/api/marcacoes", chave ?? CenarioVenda.Chave(), dados);

    private static async Task<MarcacaoAgendaDto> MarcarOk(Salao s, GuardarMarcacao dados) => await (await Marcar(s, dados).Esperar(HttpStatusCode.Created)).Ler<MarcacaoAgendaDto>();

    private static async Task Recusado(Task<HttpResponseMessage> pedido, HttpStatusCode estado, string texto) =>
        Assert.Contains(texto, await (await pedido.Esperar(estado)).Content.ReadAsStringAsync());

    [Fact]
    public async Task Servicos_seguidos_com_profissional_escolhido_ou_atribuido_e_sem_sobreposicoes()
    {
        var s = await CriarAsync();
        var chave = CenarioVenda.Chave();
        var dados = Dados(As("09:00"), new(s.Corte.Id, s.Ana.Id), new(s.Massagem.Id, s.Rosa.Id));
        var m = await (await Marcar(s, dados, chave).Esperar(HttpStatusCode.Created)).Ler<MarcacaoAgendaDto>();
        Assert.Equal((As("09:00"), As("10:30"), 2100m, EstadoMarcacao.Pendente), (m.InicioUtc, m.FimUtc, m.TotalPrevisto, m.Estado));
        Assert.Equal([(s.Ana.Nome, As("09:00"), As("09:30")), (s.Rosa.Nome, As("09:30"), As("10:30"))], m.Servicos.Select(x => (x.Profissional, x.InicioUtc, x.FimUtc)));
        // O cliente não muda de cadeira entre serviços se não for preciso.
        Assert.Single(m.Servicos.Select(x => x.LugarId).Distinct());
        // Reenvio com a mesma chave: a mesma marcação.
        Assert.Equal(m.Id, (await (await Marcar(s, dados, chave).Esperar(HttpStatusCode.OK)).Ler<MarcacaoAgendaDto>()).Id);

        // Ana ocupada até às 9:30; às 9:30 (encostada) já pode.
        await Recusado(Marcar(s, Dados(As("09:15"), new ServicoPedido(s.Corte.Id, s.Ana.Id))), HttpStatusCode.Conflict, "já tem uma marcação nesse horário");
        await MarcarOk(s, Dados(As("09:30"), new ServicoPedido(s.Corte.Id, s.Ana.Id)));
        // Às 9:30 Ana e Rosa estão ocupadas: ninguém livre para a massagem.
        await Recusado(Marcar(s, Dados(As("09:30"), new ServicoPedido(s.Massagem.Id))), HttpStatusCode.Conflict, "Não há profissional livre");
        // Sem escolher: às 11:00 fica quem tem menos trabalho e não fica como pedido do cliente.
        var livre = await MarcarOk(s, Dados(As("11:00"), new ServicoPedido(s.Massagem.Id)));
        Assert.False(livre.Servicos[0].ProfissionalEscolhido);

        // Rosa não faz cortes.
        await Recusado(Marcar(s, Dados(As("14:00"), new ServicoPedido(s.Corte.Id, s.Rosa.Id))), HttpStatusCode.UnprocessableEntity, "não faz o serviço");
        // O lugar também não se sobrepõe, mesmo com outra profissional.
        await MarcarOk(s, Dados(As("14:00"), new ServicoPedido(s.Massagem.Id, s.Ana.Id, s.Cadeira1.Id)));
        await Recusado(Marcar(s, Dados(As("14:30"), new ServicoPedido(s.Massagem.Id, s.Rosa.Id, s.Cadeira1.Id))), HttpStatusCode.Conflict, "já está ocupado nesse horário");
        Assert.Equal(s.Cadeira2.Id, (await MarcarOk(s, Dados(As("14:30"), new ServicoPedido(s.Massagem.Id, s.Rosa.Id)))).Servicos[0].LugarId);
        // Passado.
        await Recusado(Marcar(s, Dados(DateTime.UtcNow.AddDays(-1), new ServicoPedido(s.Corte.Id))), HttpStatusCode.UnprocessableEntity, "já passaram");
    }

    [Fact]
    public async Task Horario_pausa_ausencias_e_vagas()
    {
        var s = await CriarAsync();
        var corte = new ServicoPedido(s.Corte.Id, s.Ana.Id);
        foreach (var hora in new[] { "08:45", "12:15", "16:45" })
            await Recusado(Marcar(s, Dados(As(hora), corte)), HttpStatusCode.UnprocessableEntity, "não atende");
        await Recusado(Marcar(s, Dados(As("10:00", dias: 5), corte)), HttpStatusCode.UnprocessableEntity, "não atende"); // sábado
        // Encaixe na pausa, só com a confirmação.
        await MarcarOk(s, Dados(As("12:15"), corte) with { ForaHorario = true });

        // Ausência: recusada por cima de marcações; depois bloqueia, mesmo com «fora do horário».
        await Recusado(s.Cliente.Post("/api/agenda/ausencias", new NovoBloqueioAgenda(s.Ana.Id, As("12:00"), As("13:00"), null)), HttpStatusCode.UnprocessableEntity, "1 marcação por cumprir");
        var ausencia = await (await s.Cliente.Post("/api/agenda/ausencias", new NovoBloqueioAgenda(s.Ana.Id, As("09:00"), As("11:00"), "Formação")).Esperar(HttpStatusCode.OK)).Ler<BloqueioAgendaDto>();
        await Recusado(Marcar(s, Dados(As("10:45"), corte) with { ForaHorario = true }), HttpStatusCode.Conflict, "Formação");

        async Task<List<string>> Vagas(params ServicoPedido[] servicos) =>
            [.. (await (await s.Cliente.Post("/api/marcacoes/vagas", new ProcurarVagas(Segunda, servicos)).Esperar(HttpStatusCode.OK)).Ler<List<VagaDto>>())
                .Select(v => TimeZoneInfo.ConvertTimeFromUtc(v.InicioUtc, Fuso).ToString("HH:mm"))];
        var vagas = await Vagas(corte);
        Assert.Equal(["11:00", "11:15", "11:30", "13:00"], vagas.Take(4));
        Assert.Equal("16:30", vagas[^1]);
        // Dois serviços seguidos têm de caber inteiros.
        Assert.Equal("15:30", (await Vagas(corte, new ServicoPedido(s.Massagem.Id, s.Ana.Id)))[^1]);

        await s.Cliente.Post($"/api/agenda/ausencias/{ausencia.Id}/anular", new { }).Esperar(HttpStatusCode.NoContent);
        Assert.Equal("09:00", (await Vagas(corte))[0]);
        // Com marcações por cumprir não se desactiva o profissional.
        await Recusado(s.Cliente.Post($"/api/agenda/profissionais/{s.Ana.Id}/activo", new { activo = false }), HttpStatusCode.UnprocessableEntity, "por cumprir");
    }

    [Fact]
    public async Task Duas_pessoas_a_marcar_a_mesma_hora_so_uma_consegue()
    {
        var s = await CriarAsync();
        var respostas = await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Marcar(s, Dados(As("10:00"), new ServicoPedido(s.Corte.Id, s.Ana.Id)))));
        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
        Assert.Equal(5, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
    }

    [Fact]
    public async Task Remarcar_cancelar_e_faltar_libertam_a_hora_e_a_versao_antiga_e_recusada()
    {
        var s = await CriarAsync();
        var corte = new ServicoPedido(s.Corte.Id, s.Ana.Id);
        var m = await MarcarOk(s, Dados(As("10:00"), corte));
        // Remarcar 15 minutos para a frente: a própria marcação não estorva.
        var r = await (await s.Cliente.Put($"/api/marcacoes/{m.Id}", Dados(As("10:15"), corte, new(s.Massagem.Id, s.Ana.Id)) with { RowVersion = m.RowVersion }).Esperar(HttpStatusCode.OK)).Ler<MarcacaoAgendaDto>();
        Assert.Equal((As("10:15"), As("11:45"), 2), (r.InicioUtc, r.FimUtc, r.Servicos.Count));
        await s.Cliente.Put($"/api/marcacoes/{m.Id}", Dados(As("15:00"), corte) with { RowVersion = m.RowVersion }).Esperar(HttpStatusCode.Conflict);
        // Mudar só os serviços também muda a versão.
        var r2 = await (await s.Cliente.Put($"/api/marcacoes/{m.Id}", Dados(As("10:15"), corte) with { RowVersion = r.RowVersion }).Esperar(HttpStatusCode.OK)).Ler<MarcacaoAgendaDto>();
        await s.Cliente.Post($"/api/marcacoes/{m.Id}/estado", new AlterarEstadoMarcacao(EstadoMarcacao.Confirmada, null, r.RowVersion)).Esperar(HttpStatusCode.Conflict);

        await Recusado(s.Cliente.Post($"/api/marcacoes/{m.Id}/estado", new AlterarEstadoMarcacao(EstadoMarcacao.Faltou, null, r2.RowVersion)), HttpStatusCode.UnprocessableEntity, "ainda não chegou");
        await Recusado(s.Cliente.Post($"/api/marcacoes/{m.Id}/estado", new AlterarEstadoMarcacao(EstadoMarcacao.Cancelada, "", r2.RowVersion)), HttpStatusCode.UnprocessableEntity, "motivo");
        await s.Cliente.Post($"/api/marcacoes/{m.Id}/estado", new AlterarEstadoMarcacao(EstadoMarcacao.Cancelada, "Adoeceu", r2.RowVersion)).Esperar(HttpStatusCode.OK);
        await MarcarOk(s, Dados(As("10:15"), corte));
        // O lugar com marcações por cumprir não se apaga nem a zona deixa de ser de serviços.
        var lugar = await s.Cliente.Obter<MesaDto>($"/api/mesas/{s.Cadeira1.Id}");
        Assert.Equal(TipoZona.Servicos, lugar.ZonaTipo);
        await Recusado(s.Cliente.Put($"/api/zonas/{s.Zona.Id}", new GuardarZona(s.Zona.Nome, 0, Tipo: TipoZona.Restaurante)), HttpStatusCode.UnprocessableEntity, "marcações por cumprir");
        // E não se reserva como mesa de restaurante.
        await Recusado(s.Cliente.Post("/api/reservas", new GuardarReserva(null, "Rui", null, As("15:00"), 60, 1, s.Cadeira2.Id, null, null)), HttpStatusCode.UnprocessableEntity, "Use as Marcações");
        Assert.True((await s.Cliente.Obter<ConfiguracoesPublicas>("/api/configuracoes/publicas")).Marcacoes);
    }

    [Fact]
    public async Task Chegada_abre_a_conta_com_os_servicos_e_o_relatorio_conta_a_receita_paga()
    {
        var s = await CriarAsync();
        var cliente = await (await s.Cliente.Post("/api/clientes", new GuardarCliente(TipoCliente.Particular, Unico("Marta "), null, null, null, null, null, null, null))).Ler<ClienteDto>();
        var m = await MarcarOk(s, Dados(As("10:00"), new(s.Corte.Id, s.Ana.Id), new(s.Massagem.Id, s.Rosa.Id)) with { ClienteId = cliente.Id, NomeCliente = cliente.Nome });
        var faltosa = await MarcarOk(s, Dados(As("10:00", 1), new ServicoPedido(s.Corte.Id, s.Ana.Id)) with { NomeCliente = "Faltosa" });

        var aberta = await (await s.Cliente.Post($"/api/marcacoes/{m.Id}/conta", new AbrirContaMarcacao(m.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<MarcacaoAgendaDto>();
        Assert.Equal(EstadoMarcacao.Chegada, aberta.Estado);
        // Repetir (com a versão antiga) devolve a mesma conta.
        Assert.Equal(aberta.PedidoId, (await (await s.Cliente.Post($"/api/marcacoes/{m.Id}/conta", new AbrirContaMarcacao(m.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<MarcacaoAgendaDto>()).PedidoId);
        var pedido = await s.Cliente.Obter<PedidoDto>($"/api/pedidos/{aberta.PedidoId}");
        Assert.Equal((cliente.Id, m.Servicos[0].LugarId, 2100m, 2), (pedido.ClienteId, pedido.MesaId, pedido.Total, pedido.Itens.Count));

        var periodo = $"desde={Segunda:yyyy-MM-dd}&ate={Segunda.AddDays(1):yyyy-MM-dd}";
        async Task<LinhaMarcacoesProfissional> Ana() => (await s.Cliente.Obter<RelatorioMarcacoes>($"/api/relatorios/marcacoes?{periodo}")).PorProfissional.Single(p => p.ProfissionalId == s.Ana.Id);
        Assert.Equal(0m, (await Ana()).Receita); // por pagar não conta
        await s.C.PagarAsync(s.Cliente, pedido.Id, "DINHEIRO", 2100m).Esperar(HttpStatusCode.Created);

        // Paga: a marcação aparece concluída e a receita vai para quem fez cada serviço.
        Assert.Equal(EstadoMarcacao.Concluida, (await s.Cliente.Obter<MarcacaoAgendaDto>($"/api/marcacoes/{m.Id}")).Estado);
        await app.ComServicos(async sp =>
        {
            var db = sp.GetRequiredService<Infrastructure.Dados.AppDbContext>();
            await db.Marcacoes.Where(x => x.Id == faltosa.Id).ExecuteUpdateAsync(u => u.SetProperty(x => x.Estado, EstadoMarcacao.Faltou));
            return true;
        });
        var rel = await s.Cliente.Obter<RelatorioMarcacoes>($"/api/relatorios/marcacoes?{periodo}");
        var ana = rel.PorProfissional.Single(p => p.ProfissionalId == s.Ana.Id);
        // Dois dias de 7 horas; só os 30 minutos da marcação cumprida ocupam a agenda.
        Assert.Equal((1, 1, 30, 840, 3.6m, 600m), (ana.Servicos, ana.Faltas, ana.MinutosMarcados, ana.MinutosHorario, ana.OcupacaoPercentagem, ana.Receita));
        Assert.Equal(1500m, rel.PorProfissional.Single(p => p.ProfissionalId == s.Rosa.Id).Receita);
        Assert.Equal((1, 1, 1500m), rel.PorServico.Where(x => x.Servico == s.Massagem.Nome).Select(x => (x.Marcados, x.Realizados, x.Receita)).Single());
        Assert.Equal((1, 2100m), rel.PorCliente.Where(x => x.Cliente == cliente.Nome).Select(x => (x.Visitas, x.Receita)).Single());
        Assert.Single(await s.Cliente.Obter<List<MarcacaoAgendaDto>>($"/api/marcacoes/cliente/{cliente.Id}"));
        var texto = TextoDocumento.De(await s.Cliente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo={TipoDocumentoRelatorio.Marcacoes}&{periodo}"));
        Assert.Contains("MARCAÇÕES", texto);
        Assert.Contains(s.Ana.Nome, texto);

        // Cliente cuja última visita foi há 90 dias: aparece nos que não voltam; com nova marcação, deixa de aparecer.
        await app.ComServicos(async sp =>
        {
            var db = sp.GetRequiredService<Infrastructure.Dados.AppDbContext>();
            await db.Marcacoes.Where(x => x.Id == m.Id).ExecuteUpdateAsync(u => u
                .SetProperty(x => x.InicioUtc, DateTime.UtcNow.AddDays(-90)).SetProperty(x => x.FimUtc, DateTime.UtcNow.AddDays(-90).AddHours(1)));
            return true;
        });
        async Task<bool> Ausente(int dias) => (await s.Cliente.Obter<RelatorioMarcacoes>($"/api/relatorios/marcacoes?{periodo}&diasAusencia={dias}")).ClientesAusentes.Any(x => x.ClienteId == cliente.Id);
        Assert.True(await Ausente(60));
        Assert.False(await Ausente(120));
        await MarcarOk(s, Dados(As("11:00", 2), new ServicoPedido(s.Corte.Id)) with { ClienteId = cliente.Id });
        Assert.False(await Ausente(60));
    }

    [Fact]
    public async Task Conta_anulada_pode_abrir_se_outra_vez_e_lugar_ocupado_avisa()
    {
        var s = await CriarAsync();
        var m1 = await MarcarOk(s, Dados(As("10:00"), new ServicoPedido(s.Corte.Id, s.Ana.Id, s.Cadeira1.Id)));
        var m2 = await MarcarOk(s, Dados(As("11:00"), new ServicoPedido(s.Corte.Id, s.Ana.Id, s.Cadeira1.Id)));
        var a1 = await (await s.Cliente.Post($"/api/marcacoes/{m1.Id}/conta", new AbrirContaMarcacao(m1.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<MarcacaoAgendaDto>();
        await Recusado(s.Cliente.Post($"/api/marcacoes/{m2.Id}/conta", new AbrirContaMarcacao(m2.RowVersion)), HttpStatusCode.Conflict, "já tem um pedido aberto");

        var p = await s.Cliente.Obter<PedidoDto>($"/api/pedidos/{a1.PedidoId}");
        await s.Cliente.Post($"/api/pedidos/{p.Id}/cancelar", new ComMotivo("Aberta por engano", p.RowVersion)).Esperar(HttpStatusCode.OK);
        var a2 = await (await s.Cliente.Post($"/api/marcacoes/{m1.Id}/conta", new AbrirContaMarcacao(a1.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<MarcacaoAgendaDto>();
        Assert.NotEqual(a1.PedidoId, a2.PedidoId);
    }

    [Fact]
    public async Task Permissoes_notas_de_saude_e_alteracao_do_profissional()
    {
        var s = await CriarAsync();
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        var (gerente, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Gerente);
        var periodo = $"desde={Segunda:yyyy-MM-dd}&ate={Segunda:yyyy-MM-dd}";
        Assert.Equal(HttpStatusCode.Forbidden, (await garcom.GetAsync($"/api/marcacoes?{periodo}")).StatusCode);
        Assert.Equal(HttpStatusCode.OK, (await gerente.GetAsync($"/api/marcacoes?{periodo}")).StatusCode);

        var cliente = await (await s.Cliente.Post("/api/clientes", new GuardarCliente(TipoCliente.Particular, Unico("Nota "), null, null, null, null, null, null, null))).Ler<ClienteDto>();
        var url = $"/api/clientes/{cliente.Id}/notas-saude";
        Assert.Equal(HttpStatusCode.Forbidden, (await gerente.GetAsync(url)).StatusCode);
        var notas = await s.Cliente.Obter<NotasSaudeDto>(url);
        var gravadas = await (await s.Cliente.Put(url, new GuardarNotasSaude("Alergia a amoníaco", notas.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<NotasSaudeDto>();
        Assert.Equal("Alergia a amoníaco", gravadas.Texto);
        await s.Cliente.Put(url, new GuardarNotasSaude("Outra", notas.RowVersion)).Esperar(HttpStatusCode.Conflict);
        // Nem na ficha do cliente nem na auditoria aparece o conteúdo.
        Assert.DoesNotContain("amoníaco", await gerente.GetStringAsync($"/api/clientes/{cliente.Id}"));
        Assert.False(await app.ComServicos(sp => sp.GetRequiredService<Infrastructure.Dados.AppDbContext>().RegistosAuditoria.AnyAsync(r => r.Detalhes!.Contains("amoníaco") || r.Detalhes!.Contains("amon\\u00EDaco"))));

        // Horário mal feito e edição do horário (os mesmos dias da semana voltam a gravar-se).
        await Recusado(s.Cliente.Post("/api/agenda/profissionais", new GuardarProfissional(Unico("X "), null, 0, null, [new(1, "09:00", "17:00", "08:00", "10:00")], null)),
            HttpStatusCode.UnprocessableEntity, "A pausa tem de estar dentro do horário");
        var editada = await (await s.Cliente.Put($"/api/agenda/profissionais/{s.Ana.Id}", new GuardarProfissional(s.Ana.Nome, null, 1, s.Ana.Servicos, [new(1, "14:00", "18:00")], s.Ana.RowVersion))
            .Esperar(HttpStatusCode.OK)).Ler<ProfissionalDto>();
        Assert.Equal([new HorarioProfissionalDto(1, "14:00", "18:00")], editada.Horarios);
        await MarcarOk(s, Dados(As("17:30"), new ServicoPedido(s.Corte.Id, s.Ana.Id)));
    }
}
