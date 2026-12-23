using LAMGestRestaurant.Licenciamento;
using Microsoft.Data.SqlClient;

namespace LAMGest.GeradorLicencas.Tests;

/// <summary>Regras da cobrança (sem base de dados).</summary>
public class RegrasCobrancaTests
{
    private static readonly DateOnly Hoje = new(2026, 11, 25);

    [Fact]
    public void Pagamento_em_dia_continua_do_fim_do_periodo_anterior()
    {
        Assert.Equal(new DateOnly(2027, 1, 10), RegrasCobranca.NovaValidade(new DateOnly(2026, 12, 10), Hoje, 1)); // adiantado
        Assert.Equal(new DateOnly(2027, 2, 28), RegrasCobranca.NovaValidade(new DateOnly(2026, 11, 30), Hoje, 3)); // trimestre (fim de mês)
    }

    [Fact]
    public void Pagamento_dentro_da_tolerancia_nao_oferece_dias_e_depois_do_bloqueio_conta_de_hoje()
    {
        // Expirou há 7 dias (ainda na tolerância do sistema): continua do fim do período.
        Assert.Equal(new DateOnly(2026, 12, 18), RegrasCobranca.NovaValidade(new DateOnly(2026, 11, 18), Hoje, 1));
        // Expirou há 8 dias (o sistema já bloqueou): conta a partir do pagamento.
        Assert.Equal(new DateOnly(2026, 12, 25), RegrasCobranca.NovaValidade(new DateOnly(2026, 11, 17), Hoje, 1));
        // Primeiro pagamento.
        Assert.Equal(new DateOnly(2027, 11, 25), RegrasCobranca.NovaValidade(null, Hoje, 12));
        Assert.Throws<ArgumentException>(() => RegrasCobranca.NovaValidade(null, Hoje, 0));
    }

    [Fact]
    public void Quinzenal_conta_15_dias_metade_do_mes_e_so_3_dias_de_tolerancia()
    {
        Assert.Equal(Hoje.AddDays(15), RegrasCobranca.NovaValidade(null, Hoje, 0, 1));
        Assert.Equal(Hoje.AddDays(-3 + 30), RegrasCobranca.NovaValidade(Hoje.AddDays(-3), Hoje, 0, 2, 3)); // ainda na tolerância
        Assert.Equal(Hoje.AddDays(15), RegrasCobranca.NovaValidade(Hoje.AddDays(-4), Hoje, 0, 1, 3));      // já bloqueado
        Assert.Throws<ArgumentException>(() => RegrasCobranca.NovaValidade(null, Hoje, 1, 1));
        Assert.Equal((1250m, 3750m), (RegrasCobranca.ValorSugerido(2500m, 0, 1), RegrasCobranca.ValorSugerido(2500m, 0, 3)));
        Assert.Equal((3, (int?)null), (RegrasCobranca.ToleranciaDe(Plano.Quinzenal), RegrasCobranca.ToleranciaDe(Plano.Mensal)));
        Assert.Equal("Em atraso há 4 dias (sistema bloqueado)", RegrasCobranca.Descrever(Situacao.EmAtraso, Hoje.AddDays(-4), Hoje, 3));
        Assert.Equal(("1 quinzena", "2 quinzenas", "1 mês"), (RegrasCobranca.DescreverPeriodo(0, 1), RegrasCobranca.DescreverPeriodo(0, 2), RegrasCobranca.DescreverPeriodo(1, 0)));
    }

    [Fact]
    public void Mudar_ja_de_plano_recua_periodos_inteiros_a_partir_do_fim_pago()
    {
        var hoje = new DateOnly(2026, 12, 23);
        var fim = new DateOnly(2027, 4, 1);
        Assert.Equal((new DateOnly(2027, 1, 1), 3, 0), RegrasCobranca.FimEncurtado(fim, Plano.Mensal, hoje));
        Assert.Equal((new DateOnly(2027, 1, 1), 3, 0), RegrasCobranca.FimEncurtado(fim, Plano.Trimestral, hoje));
        Assert.Equal((fim.AddDays(-90), 0, 6), RegrasCobranca.FimEncurtado(fim, Plano.Quinzenal, hoje));
        Assert.Null(RegrasCobranca.FimEncurtado(fim, Plano.Anual, hoje)); // plano mais longo: só no fim do pago
        Assert.Null(RegrasCobranca.FimEncurtado(hoje, Plano.Quinzenal, hoje));
        Assert.Null(RegrasCobranca.FimEncurtado(null, Plano.Mensal, hoje));
    }

    [Theory]
    [InlineData(EstadoCliente.Activo, null, Situacao.SemLicenca)]
    [InlineData(EstadoCliente.Activo, "2027-01-10", Situacao.EmDia)]
    [InlineData(EstadoCliente.Activo, "2026-12-02", Situacao.AVencer)]
    [InlineData(EstadoCliente.Activo, "2026-11-25", Situacao.AVencer)]
    [InlineData(EstadoCliente.Activo, "2026-11-24", Situacao.EmAtraso)]
    [InlineData(EstadoCliente.Suspenso, "2027-01-10", Situacao.Suspenso)]
    [InlineData(EstadoCliente.Cancelado, null, Situacao.Cancelado)]
    public void Situacao_do_cliente(EstadoCliente estado, string? validaAte, Situacao esperada) =>
        Assert.Equal(esperada, RegrasCobranca.SituacaoDe(estado, validaAte is null ? null : DateOnly.Parse(validaAte, System.Globalization.CultureInfo.InvariantCulture), Hoje));

    [Fact]
    public void Textos_da_situacao_e_valores()
    {
        Assert.Equal("Em atraso há 1 dia (bloqueia dentro de 7 dias)", RegrasCobranca.Descrever(Situacao.EmAtraso, Hoje.AddDays(-1), Hoje));
        Assert.Equal("Em atraso há 10 dias (sistema bloqueado)", RegrasCobranca.Descrever(Situacao.EmAtraso, Hoje.AddDays(-10), Hoje));
        Assert.Equal("Vence em 1 dia", RegrasCobranca.Descrever(Situacao.AVencer, Hoje.AddDays(1), Hoje));
        Assert.True(RegrasCobranca.LerValor("2 500,50", out var v) && v == 2500.50m);
        Assert.True(RegrasCobranca.LerValor("2500", out v) && v == 2500m);
        Assert.False(RegrasCobranca.LerValor("2500,555", out _));
        Assert.False(RegrasCobranca.LerValor("abc", out _));
        Assert.Equal(7500m, RegrasCobranca.ValorSugerido(2500m, 3));
        Assert.Contains("válida até 10/01/2027", RegrasCobranca.Mensagem("Sol", new DateOnly(2027, 1, 10), "LAMGEST1.x"));
    }

    [Theory]
    [InlineData("MZullo_Rest")]
    [InlineData("LAMGestRestaurantDB")]
    [InlineData("master")]
    [InlineData("base; DROP")]
    public void Nunca_usa_a_base_de_outro_sistema(string nome) => Assert.Throws<ArgumentException>(() => BaseLicencas.ValidarNome(nome));
}

/// <summary>
/// Base das licenças num SQL Server de testes (LAMGEST_TESTES_SQL, por omissão .\SYSON), numa base própria apagada no fim;
/// a chave de assinatura é de teste, numa pasta temporária.
/// </summary>
public sealed class BaseLicencasTests : IDisposable
{
    private static readonly DateOnly Hoje = DateOnly.FromDateTime(DateTime.Today);
    private readonly string pasta = Path.Combine(Path.GetTempPath(), "lamgest-cobranca-" + Guid.NewGuid().ToString("N"));
    private readonly ArmazemLicencas armazem;
    private readonly BaseLicencas db;
    private readonly string publica;

    public BaseLicencasTests()
    {
        armazem = new ArmazemLicencas(pasta);
        publica = armazem.CriarChave();
        db = new BaseLicencas(new LigacaoBase(Environment.GetEnvironmentVariable("LAMGEST_TESTES_SQL") ?? @".\SYSON",
            $"LicTeste_{Guid.NewGuid():N}_Testes"), "TESTE\\operador");
        db.Preparar();
    }

    public void Dispose()
    {
        db.ApagarBaseDeTestes();
        if (Directory.Exists(pasta))
            Directory.Delete(pasta, recursive: true);
    }

    [Fact]
    public void Pagamento_emite_a_licenca_ate_ao_fim_do_periodo_e_o_cliente_fica_em_dia()
    {
        db.Preparar(); // repetir não altera nada
        var id = db.CriarCliente(" Restaurante Sol ", "400123456", "84 000 0000", Plano.Mensal, 2500m, null);
        Assert.Throws<InvalidOperationException>(() => db.CriarCliente("Outro", "400123456", null, Plano.Mensal, 0, null)); // NUIT único

        var (pagamento, licenca) = db.RegistarPagamento(armazem, id, Hoje, 7500m, 3, "M-Pesa ABC", Hoje);
        Assert.Equal(Hoje.AddMonths(3), pagamento.PeriodoAte);
        using var chave = ChavesLicenca.Publica(publica);
        var dados = FormatoLicenca.Ler(licenca!.Texto, chave, out _)!;
        Assert.Equal(("Restaurante Sol", "400123456", Hoje.AddMonths(3)), (dados.Nome, dados.Nuit, dados.ValidaAte));

        var c = db.Cliente(id);
        Assert.Equal((Hoje.AddMonths(3), Hoje, Situacao.EmDia), (c.ValidaAte, c.UltimoPagamento, RegrasCobranca.SituacaoDe(c.Estado, c.ValidaAte, Hoje)));
        Assert.Equal(pagamento.Id, Assert.Single(db.Licencas(id)).PagamentoId);

        // O pagamento seguinte continua do fim do período.
        var (_, segunda) = db.RegistarPagamento(armazem, id, Hoje, 2500m, 1, null, Hoje);
        Assert.Equal(Hoje.AddMonths(3).AddMonths(1), segunda!.Dados.ValidaAte);
        Assert.Equal(2, db.Pagamentos(id).Count);
        Assert.Contains(db.Historico(id), h => h.Accao == "pagamento.registar" && h.Utilizador == "TESTE\\operador");
    }

    [Fact]
    public void Modulos_do_cliente_vao_assinados_em_todas_as_licencas_dele()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Mensal, 2500m, null, [ModulosLicenca.Reservas, ModulosLicenca.Cartoes]);
        Assert.Equal(["cartoes", "reservas"], db.Cliente(id).ModulosExcluidos);
        var (_, licenca) = db.RegistarPagamento(armazem, id, Hoje, 2500m, 1, null, Hoje);
        using var chave = ChavesLicenca.Publica(publica);
        Assert.Equal(["cartoes", "reservas"], FormatoLicenca.Ler(licenca!.Texto, chave, out _)!.ModulosExcluidos);

        // Volta a incluir todos: a licença seguinte não leva a lista (igual às antigas); a mudança fica no histórico.
        db.AlterarCliente(id, "Sol", null, Plano.Mensal, 2500m, null, []);
        Assert.Null(db.Cliente(id).ModulosExcluidos);
        var semPag = db.EmitirSemPagamento(armazem, id, Hoje.AddMonths(2), "teste", Hoje);
        Assert.Null(FormatoLicenca.Ler(semPag.Texto, chave, out _)!.ModulosExcluidos);
        Assert.Contains(db.Historico(id), h => h.Accao == "cliente.alterar" && h.Detalhe.Contains("sem Cartões Evento, Reservas → todos os módulos"));

        Assert.Throws<ArgumentException>(() => db.AlterarCliente(id, "Sol", null, Plano.Mensal, 2500m, null, ["inventado"]));
        Assert.Throws<ArgumentException>(() => db.AlterarCliente(id, "Sol", null, Plano.Mensal, 2500m, null, [.. ModulosLicenca.Todos.Select(m => m.Codigo)]));
    }

    [Fact]
    public void Cliente_suspenso_nao_recebe_licencas_ate_ser_reactivado()
    {
        var id = db.CriarCliente("Bar Maré", "400765432", null, Plano.Mensal, 2000m, null);
        db.MudarEstado(id, EstadoCliente.Suspenso, "Falta de pagamento de Novembro");
        Assert.Contains("suspenso", Assert.Throws<InvalidOperationException>(() => db.RegistarPagamento(armazem, id, Hoje, 2000m, 1, null, Hoje)).Message);
        Assert.Throws<InvalidOperationException>(() => db.EmitirSemPagamento(armazem, id, Hoje.AddDays(10), "Teste", Hoje));
        Assert.Empty(db.Pagamentos(id)); // nada ficou a meio
        Assert.Throws<ArgumentException>(() => db.MudarEstado(id, EstadoCliente.Activo, ""));

        db.MudarEstado(id, EstadoCliente.Activo, "Pagamento regularizado");
        Assert.NotNull(db.RegistarPagamento(armazem, id, Hoje, 2000m, 1, null, Hoje).Licenca);
        Assert.Equal(["cliente.criar", "cliente.suspender", "cliente.reactivar", "pagamento.registar", "licenca.emitir"],
            db.Historico(id).Select(h => h.Accao).Reverse());
    }

    private DadosLicenca Dados(LicencaEmitida l)
    {
        using var chave = ChavesLicenca.Publica(publica);
        return FormatoLicenca.Ler(l.Texto, chave, out _)!;
    }

    [Fact]
    public void Mudar_de_plano_no_fim_do_pago_nao_toca_na_licenca_e_o_quinzenal_passa_a_15_dias()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Semestral, 2500m, null);
        db.RegistarPagamento(armazem, id, Hoje, 15000m, 6, null, Hoje);
        Assert.Null(db.MudarPlano(armazem, id, Plano.Quinzenal, 2600m, ja: false, Hoje));
        var c = db.Cliente(id);
        Assert.Equal((Plano.Quinzenal, 2600m, Hoje.AddMonths(6), 7, (DateOnly?)null), (c.Plano, c.ValorMensal, c.ValidaAte, c.Tolerancia, c.Limite));
        Assert.Throws<InvalidOperationException>(() => db.MudarPlano(armazem, id, Plano.Quinzenal, 2600m, false, Hoje));

        var (p, l) = db.RegistarPagamento(armazem, id, Hoje, 1300m, 0, null, Hoje, quinzenas: 1);
        Assert.Equal((Hoje.AddMonths(6).AddDays(15), 0, 1), (p.PeriodoAte, p.Meses, p.Quinzenas));
        Assert.Equal((3, (bool?)null), (Dados(l!).Tolerancia, Dados(l!).Substitui));
        Assert.Equal(3, db.Cliente(id).Tolerancia);
        Assert.Equal(1, db.Pagamentos(id)[0].Quinzenas);
    }

    [Fact]
    public void Mudar_de_plano_ja_emite_a_licenca_curta_que_substitui_e_o_pagamento_seguinte_continua_dela()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Semestral, 2500m, null);
        var (_, longa) = db.RegistarPagamento(armazem, id, Hoje, 15000m, 6, null, Hoje);
        var fim = RegrasCobranca.FimEncurtado(Hoje.AddMonths(6), Plano.Mensal, Hoje)!.Value.Fim;
        var curta = Dados(db.MudarPlano(armazem, id, Plano.Mensal, 2500m, ja: true, Hoje)!);
        Assert.Equal((fim, true), (curta.ValidaAte, curta.Substitui));
        Assert.True(curta.Ordem > Dados(longa!).Ordem);

        var c = db.Cliente(id);
        Assert.Equal((fim, fim, curta.Ordem), (c.ValidaAte, c.Limite, c.LimiteOrdem));
        Assert.True(Assert.Single(db.Pagamentos(id)).Substituido);
        Assert.Equal([false, true], db.Licencas(id).Select(l => l.Substituida));
        Assert.Contains(db.Historico(id), h => h.Accao == "cliente.mudar-plano" && h.Detalhe.Contains("não usado"));

        // O estado publicado corta a licença longa e não a curta nem as seguintes.
        var (_, seguinte) = db.RegistarPagamento(armazem, id, Hoje, 2500m, 1, null, Hoje);
        Assert.Equal(fim.AddMonths(1), seguinte!.Dados.ValidaAte);
        using var chave = ChavesLicenca.Publica(publica);
        var texto = armazem.EstadoCliente(c.Nuit, true, c.Limite, c.LimiteOrdem);
        Assert.True(texto.Length < 255);
        var publicado = FormatoLicenca.LerEstado(texto, chave, out _)!;
        Assert.Equal((fim, fim, fim.AddMonths(1)), (publicado.FimDe(Dados(longa!)), publicado.FimDe(curta), publicado.FimDe(Dados(seguinte))));
    }

    [Fact]
    public void Licenca_sem_pagamento_mais_curta_so_como_substituta_e_para_qualquer_data()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Semestral, 2500m, null);
        var (_, longa) = db.RegistarPagamento(armazem, id, Hoje, 15000m, 6, null, Hoje);
        Assert.Contains("substituir", Assert.Throws<InvalidOperationException>(() => db.EmitirSemPagamento(armazem, id, Hoje.AddDays(40), "Acordo", Hoje)).Message);
        Assert.Single(db.Licencas(id));

        var curta = Dados(db.EmitirSemPagamento(armazem, id, Hoje.AddDays(40), "Acordo com o cliente", Hoje, substituir: true));
        var c = db.Cliente(id);
        Assert.Equal((true, Hoje.AddDays(40)), (curta.Substitui, curta.ValidaAte));
        Assert.Equal((Plano.Semestral, Hoje.AddDays(40), Hoje.AddDays(40), curta.Ordem), (c.Plano, c.ValidaAte, c.Limite, c.LimiteOrdem));
        Assert.True(curta.Ordem > Dados(longa!).Ordem);
        Assert.Contains(db.Historico(id), h => h.Accao == "licenca.encurtar" && h.Detalhe.Contains("Acordo"));

        // Uma mais longa não substitui nada (é a renovação normal), mesmo que se confirme.
        Assert.Null(Dados(db.EmitirSemPagamento(armazem, id, Hoje.AddDays(60), "Oferta", Hoje, substituir: true)).Substitui);
        Assert.Equal([false, false, true], db.Licencas(id).Select(l => l.Substituida));
    }

    [Fact]
    public void Contrato_cancelado_reactiva_se_e_pode_ter_ficado_bloqueado()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Mensal, 2500m, null);
        db.RegistarPagamento(armazem, id, Hoje, 2500m, 1, null, Hoje);
        db.MudarEstado(id, EstadoCliente.Cancelado, "Fechou");
        Assert.False(db.Cliente(id).DeveBloquear); // trabalha até ao fim do pago
        Assert.Throws<InvalidOperationException>(() => db.MudarPlano(armazem, id, Plano.Anual, 2500m, false, Hoje));
        db.MudarEstado(id, EstadoCliente.Activo, "Voltou");
        db.MudarEstado(id, EstadoCliente.Cancelado, "Fechou outra vez", bloquear: true);
        Assert.True(db.Cliente(id).DeveBloquear);
        db.MudarEstado(id, EstadoCliente.Activo, "Voltou de vez");
        var c = db.Cliente(id);
        Assert.Equal((false, Hoje.AddMonths(1)), (c.DeveBloquear, c.ValidaAte)); // os dias que faltavam mantêm-se
        Assert.Equal(Hoje.AddMonths(1).AddMonths(1), db.RegistarPagamento(armazem, id, Hoje, 2500m, 1, null, Hoje).Licenca!.Dados.ValidaAte);
    }

    [Fact]
    public void Apagar_so_tira_da_lista_e_o_cliente_repoe_se_com_tudo()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Mensal, 2500m, null);
        db.RegistarPagamento(armazem, id, Hoje, 2500m, 1, null, Hoje);
        Assert.Contains("Cancele o contrato", Assert.Throws<InvalidOperationException>(() => db.ApagarCliente(id, "teste")).Message);
        db.MudarEstado(id, EstadoCliente.Cancelado, "Fechou");
        db.RegistarAcessoRemoto(id, new TunelRestaurante("t", "sol.lamgest.test", "-"));
        Assert.Contains("acesso remoto", Assert.Throws<InvalidOperationException>(() => db.ApagarCliente(id, "teste")).Message);
        db.ApagarAcessoRemoto(id, "Fechou");
        Assert.Throws<ArgumentException>(() => db.ApagarCliente(id, " "));
        db.ApagarCliente(id, "Restaurante fechou");

        Assert.Empty(db.Clientes());
        Assert.True(Assert.Single(db.Clientes(incluirApagados: true)).Apagado);
        Assert.Equal(id, db.ClienteApagado("400123456")!.Id);
        Assert.Contains("Apagados", Assert.Throws<InvalidOperationException>(() => db.CriarCliente("Novo", "400123456", null, Plano.Mensal, 0, null)).Message);
        Assert.Throws<InvalidOperationException>(() => db.MudarEstado(id, EstadoCliente.Activo, "Voltou"));

        db.ReporCliente(id);
        Assert.Throws<InvalidOperationException>(() => db.ReporCliente(id));
        Assert.Equal(EstadoCliente.Cancelado, Assert.Single(db.Clientes()).Estado);
        Assert.Single(db.Pagamentos(id));
        Assert.Single(db.Licencas(id));

        // Quem nunca teve licença nem pagamento sai sem cancelar.
        var engano = db.CriarCliente("Engano", "400999999", null, Plano.Mensal, 0, null);
        db.ApagarCliente(engano, "Criado por engano");
        Assert.Single(db.Clientes());
    }

    /// <summary>Uma base da versão anterior (sem as colunas novas) actualiza-se ao abrir, sem perder nada.</summary>
    [Fact]
    public void Base_da_versao_anterior_actualiza_se_sem_perder_dados()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Trimestral, 2500m, null);
        db.RegistarPagamento(armazem, id, Hoje, 7500m, 3, null, Hoje);
        using (var c = new SqlConnection(new SqlConnectionStringBuilder
        {
            DataSource = Environment.GetEnvironmentVariable("LAMGEST_TESTES_SQL") ?? @".\SYSON", InitialCatalog = db.NomeBase, IntegratedSecurity = true, TrustServerCertificate = true,
        }.ConnectionString))
        {
            c.Open();
            new SqlCommand("""
                ALTER TABLE dbo.Clientes DROP CONSTRAINT DF_Clientes_CanceladoBloqueado;
                ALTER TABLE dbo.Clientes DROP COLUMN ApagadoEmUtc, CanceladoBloqueado, LimiteValidade, LimiteOrdem;
                ALTER TABLE dbo.Pagamentos DROP CONSTRAINT DF_Pagamentos_Quinzenas, DF_Pagamentos_Substituido;
                ALTER TABLE dbo.Pagamentos DROP COLUMN Quinzenas, Substituido;
                ALTER TABLE dbo.Licencas DROP CONSTRAINT DF_Licencas_Substituida;
                ALTER TABLE dbo.Licencas DROP COLUMN Substituida, Tolerancia;
                DELETE dbo.Esquema; INSERT dbo.Esquema (Versao) VALUES (1);
                """, c).ExecuteNonQuery();
        }
        db.Preparar();
        db.Preparar();
        var cliente = Assert.Single(db.Clientes());
        Assert.Equal((Plano.Trimestral, Hoje.AddMonths(3), 7), (cliente.Plano, cliente.ValidaAte, cliente.Tolerancia));
        Assert.Equal((3, 0, false), (db.Pagamentos(id)[0].Meses, db.Pagamentos(id)[0].Quinzenas, db.Pagamentos(id)[0].Substituido));
    }

    [Fact]
    public void Pagamento_anulado_fica_marcado_e_nao_conta_como_ultimo_pagamento()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Mensal, 2500m, null);
        var (p, _) = db.RegistarPagamento(armazem, id, Hoje, 2500m, 1, "errado", Hoje);
        Assert.Throws<ArgumentException>(() => db.AnularPagamento(p.Id, ""));
        db.AnularPagamento(p.Id, "Valor registado no cliente errado");
        Assert.Throws<InvalidOperationException>(() => db.AnularPagamento(p.Id, "outra vez"));
        var anulado = Assert.Single(db.Pagamentos(id));
        Assert.Equal((true, "Valor registado no cliente errado"), (anulado.Anulado, anulado.MotivoAnulacao));
        Assert.Null(db.Cliente(id).UltimoPagamento);
        // A licença emitida continua registada (vale no cliente até à data dela).
        Assert.Single(db.Licencas(id));
    }

    [Fact]
    public void Pagamento_antigo_com_o_periodo_terminado_fica_registado_sem_licenca()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Mensal, 2500m, null);
        var (p, licenca) = db.RegistarPagamento(armazem, id, Hoje.AddMonths(-2), 2500m, 1, null, Hoje);
        Assert.Null(licenca);
        Assert.Equal(Hoje.AddMonths(-1), p.PeriodoAte);
        Assert.Empty(db.Licencas(id));
        Assert.Throws<ArgumentException>(() => db.RegistarPagamento(armazem, id, Hoje.AddDays(1), 2500m, 1, null, Hoje)); // data futura
    }

    [Fact]
    public void Codigo_de_desbloqueio_do_relogio_vale_so_para_o_pedido_do_cliente_e_fica_no_historico()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Mensal, 0m, null);
        Assert.Throws<ArgumentException>(() => db.EmitirDesbloqueio(armazem, id, "400123456-2026", "Relógio adiantado", Hoje)); // pedido incompleto
        Assert.Throws<ArgumentException>(() => db.EmitirDesbloqueio(armazem, id, "400999999-202611301015", "Relógio adiantado", Hoje)); // outro NUIT
        Assert.Throws<ArgumentException>(() => db.EmitirDesbloqueio(armazem, id, "400123456-202611301015", " ", Hoje)); // sem motivo

        var codigo = db.EmitirDesbloqueio(armazem, id, " 400123456-202611301015 ", "Relógio adiantado em 30/11", Hoje);
        using var chave = ChavesLicenca.Publica(publica);
        var dados = FormatoLicenca.LerDesbloqueio(codigo, chave, out _)!;
        Assert.Equal(("400123456", "400123456-202611301015", Hoje.AddDays(ArmazemLicencas.DiasDesbloqueio)), (dados.Nuit, dados.Pedido, dados.ValidoAte));
        Assert.Null(FormatoLicenca.Ler(codigo, chave, out _)); // não é uma licença
        Assert.Contains(db.Historico(id), h => h.Accao == "relogio.desbloquear" && h.Detalhe.Contains("202611301015"));
    }

    [Fact]
    public void Licenca_sem_pagamento_exige_motivo()
    {
        var id = db.CriarCliente("Sol", "400123456", null, Plano.Mensal, 0m, null);
        Assert.Throws<ArgumentException>(() => db.EmitirSemPagamento(armazem, id, Hoje.AddDays(30), " ", Hoje));
        var l = db.EmitirSemPagamento(armazem, id, Hoje.AddDays(30), "Período de teste", Hoje);
        var registo = Assert.Single(db.Licencas(id));
        Assert.Equal((l.Dados.Id, (int?)null, "Período de teste"), (registo.LicencaId, registo.PagamentoId, registo.Observacoes));
    }

    [Fact]
    public void Importa_o_registo_antigo_uma_vez_por_NUIT()
    {
        armazem.Emitir("Sol Antigo", "400123456", Hoje.AddYears(1), Hoje);
        armazem.Emitir("Sol Nascente", "400123456", Hoje.AddYears(2), Hoje);
        armazem.Emitir("Maré", "400765432", Hoje.AddYears(1), Hoje);
        Assert.Equal(3, db.Importar(armazem.Registo()));
        Assert.Equal(0, db.Importar(armazem.Registo())); // repetir não duplica
        var clientes = db.Clientes();
        Assert.Equal(2, clientes.Count);
        var sol = clientes.Single(c => c.Nuit == "400123456");
        Assert.Equal(("Sol Nascente", Hoje.AddYears(2), Plano.Anual), (sol.Nome, sol.ValidaAte, sol.Plano));
        Assert.True(db.TemLicencas());
    }

    [Fact]
    public void O_historico_so_recebe_linhas_novas()
    {
        db.CriarCliente("Sol", "400123456", null, Plano.Mensal, 0m, null);
        using var c = new SqlConnection(new SqlConnectionStringBuilder
        {
            DataSource = Environment.GetEnvironmentVariable("LAMGEST_TESTES_SQL") ?? @".\SYSON", InitialCatalog = db.NomeBase, IntegratedSecurity = true, TrustServerCertificate = true,
        }.ConnectionString);
        c.Open();
        Assert.Throws<SqlException>(() => new SqlCommand("DELETE dbo.Historico", c).ExecuteNonQuery());
        Assert.Throws<SqlException>(() => new SqlCommand("UPDATE dbo.Historico SET Detalhe = 'x'", c).ExecuteNonQuery());
    }

    [Fact]
    public void Utilizador_do_SQL_Server_guarda_a_senha_cifrada_e_erros_tem_explicacao_clara()
    {
        var instancia = Environment.GetEnvironmentVariable("LAMGEST_TESTES_SQL") ?? @".\SYSON";
        var ligacao = LigacaoBase.ComUtilizador(instancia, "LicTesteLogin_Testes", " lamgest_nao_existe ", "senha-de-teste");
        Assert.Equal("lamgest_nao_existe", ligacao.Utilizador);
        Assert.DoesNotContain("senha-de-teste", ligacao.SenhaCifrada);
        Assert.Equal("senha-de-teste", ligacao.Senha());

        var gravada = Path.Combine(pasta, "ligacao");
        ligacao.Gravar(gravada);
        Assert.DoesNotContain("senha-de-teste", File.ReadAllText(Path.Combine(gravada, "base.json")));
        Assert.Equal("senha-de-teste", LigacaoBase.Ler(gravada)!.Senha());

        var ex = Assert.Throws<SqlException>(() => new BaseLicencas(ligacao).Preparar());
        Assert.Contains("recusou o utilizador", BaseLicencas.ExplicarErro(ex));
        Assert.Equal("utilizador lamgest_nao_existe", new BaseLicencas(ligacao).Autenticacao);
        Assert.Equal("autenticação do Windows", db.Autenticacao);
    }

    [Fact]
    public void Encontra_as_instancias_deste_computador()
    {
        var instancias = LigacaoBase.InstanciasLocais();
        Assert.All(instancias, i => Assert.True(i == "." || i.StartsWith(@".\", StringComparison.Ordinal)));
        if (Environment.GetEnvironmentVariable("LAMGEST_TESTES_SQL") is null) // máquina de desenvolvimento
            Assert.Contains(@".\SYSON", instancias, StringComparer.OrdinalIgnoreCase);
    }

    [Fact]
    public void Copia_de_seguranca_da_base()
    {
        var ficheiro = db.Copia();
        try
        {
            Assert.EndsWith(".bak", ficheiro);
            Assert.True(File.Exists(ficheiro) || ficheiro.StartsWith(@"\\", StringComparison.Ordinal));
        }
        finally
        {
            try { File.Delete(ficheiro); } catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
        }
    }
}
