using System.Net;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Caixa esquecido aberto desde um dia anterior, fora de qualquer dia de operação: «Fechar o dia em atraso» fecha o caixa e cria
/// o dia dessa data já fechado. Dia fechado por engano: só o administrador o reabre (o último), com motivo; o fecho anterior fica guardado.
/// As datas destes testes são únicas e longe de hoje (os outros testes do dia usam a data de hoje).
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class DiaAtrasoReaberturaTests(AplicacaoTeste app)
{
    private const string Url = "/api/caixa/dias";

    [Fact]
    public async Task Caixa_esquecido_fecha_com_o_dia_da_data_em_que_foi_aberto()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var conta = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Prato, 2));
        await c.PagarAsync(c.Gerente, conta.Id, "DINHEIRO", conta.Total).Esperar(HttpStatusCode.Created);

        var esquecida = await c.AbrirMesaAsync(c.Gerente, c.Mesa1, (c.Bebida, 1)); // mesa desse dia, por receber
        var deHoje = await c.AbrirMesaAsync(c.Gerente, c.Mesa2, (c.Bebida, 1));

        // O caixa ficou aberto desde uma data antiga (única nesta base), sem dia de operação.
        var data = new DateOnly(1980, 1, 1).AddDays(Random.Shared.Next(0, 3000));
        await using (var db = app.CriarContexto())
        {
            Assert.Null((await db.SessoesCaixa.SingleAsync(s => s.Id == c.Sessao.Id)).DiaOperacaoId);
            await db.SessoesCaixa.Where(s => s.Id == c.Sessao.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.AbertaEmUtc, data.ToDateTime(new TimeOnly(10, 0), DateTimeKind.Utc)));
            await db.Pedidos.Where(p => p.Id == esquecida.Id)
                .ExecuteUpdateAsync(s => s.SetProperty(x => x.CriadoEmUtc, data.ToDateTime(new TimeOnly(11, 0), DateTimeKind.Utc)));
        }
        var estado = await c.Gerente.Obter<EstadoDiaDto>($"{Url}/estado");
        var atraso = Assert.Single(estado.CaixasEmAtraso!, x => x.SessaoId == c.Sessao.Id);
        Assert.Equal((data, false), (atraso.Data, atraso.DataOcupada));

        // Quem não tem «Abrir e fechar o dia» não fecha; sem a contagem é recusado e o caixa continua aberto (tudo ou nada).
        var (caixa, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
        var sessao = await c.Gerente.Obter<SessaoCaixaDto>($"/api/caixa/sessoes/{c.Sessao.Id}");
        await caixa.Post($"{Url}/atraso", new FecharDiaEmAtraso(sessao.Id, [], null, sessao.RowVersion)).Esperar(HttpStatusCode.Forbidden);
        var semContagem = await c.Gerente.Post($"{Url}/atraso", new FecharDiaEmAtraso(sessao.Id, [], null, sessao.RowVersion))
            .Esperar(HttpStatusCode.UnprocessableEntity);
        Assert.Contains("Indique o valor contado", await semContagem.Content.ReadAsStringAsync());
        Assert.Equal(EstadoSessaoCaixa.Aberta, (await c.Gerente.Obter<SessaoCaixaDto>($"/api/caixa/sessoes/{sessao.Id}")).Estado);

        var contagens = sessao.PorMetodo.Where(m => m.Contar).Select(m => new ContagemMetodo(m.MetodoPagamentoId, 0m)).ToList();
        // Com uma mesa desse dia aberta não fecha (nem o caixa); a mesa aberta hoje não impede.
        var comMesa = await (await c.Gerente.Post($"{Url}/atraso", new FecharDiaEmAtraso(sessao.Id, contagens, null, sessao.RowVersion))
            .Esperar(HttpStatusCode.UnprocessableEntity)).Content.ReadAsStringAsync();
        Assert.Contains($"conta {esquecida.Numero}", comMesa);
        Assert.DoesNotContain(deHoje.Numero, comMesa);
        Assert.Equal(EstadoSessaoCaixa.Aberta, (await c.Gerente.Obter<SessaoCaixaDto>($"/api/caixa/sessoes/{sessao.Id}")).Estado);
        Assert.Empty(Assert.Single((await c.Gerente.Obter<EstadoDiaDto>($"{Url}/estado")).CaixasEmAtraso!, x => x.SessaoId == c.Sessao.Id).Mesas!);

        // Com a opção «fechar com mesas abertas», a mesa desse dia transita depois de confirmada (sem confirmar, nem o caixa fecha).
        ResumoDia resumo;
        await MesasAbertasAsync(true);
        try
        {
            var mesas = Assert.Single((await c.Gerente.Obter<EstadoDiaDto>($"{Url}/estado")).CaixasEmAtraso!, x => x.SessaoId == c.Sessao.Id).Mesas!;
            Assert.Contains(mesas, m => m.PedidoId == esquecida.Id && m.Confirmar);
            Assert.DoesNotContain(mesas, m => m.PedidoId == deHoje.Id);
            Assert.All((await caixa.Obter<EstadoDiaDto>($"{Url}/estado")).CaixasEmAtraso!, x => Assert.Empty(x.Mesas!)); // sem permissão do dia não vê contas
            var porConfirmar = await (await c.Gerente.Post($"{Url}/atraso", new FecharDiaEmAtraso(sessao.Id, contagens, null, sessao.RowVersion))
                .Esperar(HttpStatusCode.UnprocessableEntity)).Content.ReadAsStringAsync();
            Assert.Contains($"(conta {esquecida.Numero})", porConfirmar);
            Assert.Equal(EstadoSessaoCaixa.Aberta, (await c.Gerente.Obter<SessaoCaixaDto>($"/api/caixa/sessoes/{sessao.Id}")).Estado);
            resumo = await (await c.Gerente.Post($"{Url}/atraso", new FecharDiaEmAtraso(sessao.Id, contagens, "Esquecido aberto", sessao.RowVersion,
                [.. mesas.Select(m => m.PedidoId)])).Esperar(HttpStatusCode.OK)).Ler<ResumoDia>();
            Assert.Equal(EstadoPedido.Aberto, (await c.Gerente.Obter<PedidoDto>($"/api/pedidos/{esquecida.Id}")).Estado);
        }
        finally
        {
            await MesasAbertasAsync(false);
        }
        Assert.Equal((data, EstadoDia.Fechado, true), (resumo.Data, resumo.Estado, resumo.FechadoEmAtraso));
        Assert.StartsWith("FD", resumo.Numero);
        Assert.Equal(conta.Total, resumo.VendasLiquidas);
        Assert.Equal(sessao.Id, Assert.Single(resumo.Caixas).SessaoId);

        // O caixa fechou e ficou no dia; já não aparece em atraso nem bloqueia o posto.
        var fechada = await c.Gerente.Obter<SessaoCaixaDto>($"/api/caixa/sessoes/{sessao.Id}");
        Assert.Equal(EstadoSessaoCaixa.Fechada, fechada.Estado);
        Assert.DoesNotContain((await c.Gerente.Obter<EstadoDiaDto>($"{Url}/estado")).CaixasEmAtraso!, x => x.SessaoId == sessao.Id);
        Assert.Null((await c.Gerente.Obter<EstadoVendaDia>($"{Url}/venda?terminalId={sessao.TerminalId}")).Bloqueio);
        await c.Gerente.Post($"{Url}/atraso", new FecharDiaEmAtraso(sessao.Id, contagens, null, fechada.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);

        await using (var db = app.CriarContexto())
        {
            var dia = await db.DiasOperacao.SingleAsync(d => d.Data == data && d.Estado == EstadoDia.Fechado);
            Assert.True(dia.FechadoEmAtraso);
            Assert.Equal(dia.Id, (await db.SessoesCaixa.SingleAsync(s => s.Id == sessao.Id)).DiaOperacaoId);
            Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "caixa.dia-fechar-atraso" && a.EntidadeId == dia.Id.ToString()));
            var documento = TextoDocumento.De(await c.Gerente.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=FechoDia&diaId={dia.Id}"));
            Assert.Contains("Fechado em atraso", documento);
        }
    }

    private async Task MesasAbertasAsync(bool permitir)
    {
        await using var db = app.CriarContexto();
        await db.Configuracoes.Where(x => x.Chave == Domain.Sistema.ChavesConfiguracao.FecharDiaComMesasAbertas)
            .ExecuteUpdateAsync(s => s.SetProperty(x => x.Valor, permitir ? "true" : "false"));
    }

    [Fact]
    public async Task So_o_administrador_reabre_o_ultimo_dia_e_o_fecho_anterior_fica_guardado()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var (gerente, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Gerente);
        await CenarioVenda.LimparMesasAbertasAsync(app);
        // Dois dias fechados numa data futura e única (o último é o mais recente da base).
        var data = new DateOnly(2090, 1, 1).AddDays(Random.Shared.Next(0, 3000));
        var marca = Guid.NewGuid().ToString("N")[..8];
        await using var db = app.CriarContexto();
        Assert.False(await db.DiasOperacao.AnyAsync(d => d.Estado == EstadoDia.Aberto), "Outro teste deixou um dia aberto.");
        var utilizador = await db.Users.Select(u => u.Id).FirstAsync();
        DiaOperacao Fechado(DateOnly d, string numero) => new()
        {
            Data = d, Estado = EstadoDia.Fechado, UtilizadorAberturaId = utilizador, AbertoEmUtc = DateTime.UtcNow.AddHours(-8),
            UtilizadorFechoId = utilizador, FechadoEmUtc = DateTime.UtcNow.AddHours(-1), Numero = numero,
        };
        var anterior = Fechado(data.AddDays(-1), $"FD-T{marca}A");
        var ultimo = Fechado(data, $"FD-T{marca}B");
        db.DiasOperacao.AddRange(anterior, ultimo);
        await db.SaveChangesAsync();
        try
        {
            var estado = await admin.Obter<EstadoDiaDto>($"{Url}/estado");
            Assert.Equal(ultimo.Id, estado.UltimoFechado!.Id);
            var versao = estado.UltimoFechado.RowVersion;

            // O Gerente não tem a permissão; sem motivo é recusado; só o último dia se reabre.
            await gerente.Post($"{Url}/{ultimo.Id}/reabrir", new ReabrirDia("Fechado por engano", versao)).Esperar(HttpStatusCode.Forbidden);
            await admin.Post($"{Url}/{ultimo.Id}/reabrir", new ReabrirDia("", versao)).Esperar(HttpStatusCode.BadRequest);
            var naoUltimo = await admin.Post($"{Url}/{anterior.Id}/reabrir", new ReabrirDia("Fechado por engano", anterior.RowVersion))
                .Esperar(HttpStatusCode.UnprocessableEntity);
            Assert.Contains("Só se reabre o último dia", await naoUltimo.Content.ReadAsStringAsync());

            var reaberto = await (await admin.Post($"{Url}/{ultimo.Id}/reabrir", new ReabrirDia("Fechado por engano a meio do turno", versao))
                .Esperar(HttpStatusCode.OK)).Ler<DiaOperacaoDto>();
            Assert.Equal((EstadoDia.Aberto, (string?)null, 1, "Fechado por engano a meio do turno"),
                (reaberto.Estado, reaberto.Numero, reaberto.Reaberturas, reaberto.MotivoReabertura));
            await admin.Post($"{Url}/{ultimo.Id}/reabrir", new ReabrirDia("Outra vez", reaberto.RowVersion)).Esperar(HttpStatusCode.UnprocessableEntity);
            var guardado = await db.FechosDiaAnteriores.AsNoTracking().SingleAsync(f => f.DiaOperacaoId == ultimo.Id);
            Assert.Equal($"FD-T{marca}B", guardado.Numero);
            Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "caixa.dia-reabrir" && a.EntidadeId == ultimo.Id.ToString()));

            // Fecha de novo com número novo; o resumo e o documento dizem que substitui o fecho anterior.
            var resumo = await (await admin.Post($"{Url}/{ultimo.Id}/fechar", new FecharDia(null, reaberto.RowVersion)).Esperar(HttpStatusCode.OK)).Ler<ResumoDia>();
            Assert.NotEqual($"FD-T{marca}B", resumo.Numero);
            Assert.Equal($"FD-T{marca}B", Assert.Single(resumo.FechosAnteriores!).Numero);
            var documento = TextoDocumento.De(await admin.Obter<DocumentoImpressao>($"/api/relatorios/documento?tipo=FechoDia&diaId={ultimo.Id}"));
            Assert.Contains("Substitui o 1.º fecho", documento);
        }
        finally
        {
            // Datas futuras: anuladas no fim, para não impedirem o «Abrir Dia» de hoje nos outros testes.
            var ids = new[] { anterior.Id, ultimo.Id };
            await db.DiasOperacao.Where(d => ids.Contains(d.Id)).ExecuteUpdateAsync(s => s
                .SetProperty(d => d.Estado, EstadoDia.Anulado).SetProperty(d => d.MotivoAnulacao, "Teste"));
        }
    }
}
