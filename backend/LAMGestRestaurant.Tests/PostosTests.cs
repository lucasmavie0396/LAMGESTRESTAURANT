using System.Net;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Api.Seguranca;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Cartoes;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Impressao;
using LAMGestRestaurant.Application.Relatorios;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Application.Vendas;
using LAMGestRestaurant.Application.Sala;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Cartoes;
using LAMGestRestaurant.Tests.Infraestrutura;
using Microsoft.EntityFrameworkCore;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>Configurações → Postos (online, caixa, agente, tablets) e extrato/relatório dos cartões por datas ou por caixa.</summary>
[Collection(ColeccaoBaseDados.Nome)]
public class PostosTests(AplicacaoTeste app)
{
    private const string Postos = "/api/configuracoes/postos";

    private static DateOnly Hoje() =>
        DateOnly.FromDateTime(TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo")));

    [Fact]
    public async Task Posto_fica_online_com_o_sinal_do_navegador_e_mostra_caixa_e_operador()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var terminal = c.Sessao.TerminalId;
        var antes = Assert.Single(await c.Gerente.Obter<List<PostoEstadoDto>>(Postos), p => p.Id == terminal);
        Assert.False(antes.Online);
        Assert.Single(antes.CaixasAbertos); // a sessão do cenário

        // Qualquer utilizador com sessão pode enviar o sinal do seu posto; só a gestão vê a lista.
        var pos = await app.ClienteComPermissoesAsync(Permissoes.PosUsar);
        var ecra = await (await pos.PostAsync($"/api/terminais/{terminal}/presenca", null).Esperar(HttpStatusCode.OK)).Ler<EcraPostoDto>();
        Assert.Equal(new EcraPostoDto(false, 100), ecra); // por omissão: sem modo táctil, tamanho normal
        await pos.GetAsync(Postos).Esperar(HttpStatusCode.Forbidden);
        await pos.PostAsync("/api/terminais/999999/presenca", null).Esperar(HttpStatusCode.NotFound);

        var depois = Assert.Single(await c.Gerente.Obter<List<PostoEstadoDto>>(Postos), p => p.Id == terminal);
        Assert.True(depois.Online);
        Assert.NotNull(depois.VistoPor);
        Assert.NotNull(depois.VistoEmUtc);

        // Há mais de 2 minutos: offline. Desactivado: recusa o sinal.
        await using (var db = app.CriarContexto())
        {
            var t = await db.Terminais.SingleAsync(x => x.Id == terminal);
            t.VistoEmUtc = DateTime.UtcNow.AddMinutes(-3);
            await db.SaveChangesAsync();
        }
        Assert.False(Assert.Single(await c.Gerente.Obter<List<PostoEstadoDto>>(Postos), p => p.Id == terminal).Online);

        var outro = await (await c.Gerente.Post("/api/terminais", new GuardarTerminal(Unico("Desligado "), null)).Esperar(HttpStatusCode.Created)).Ler<TerminalDto>();
        await c.Gerente.Post($"/api/terminais/{outro.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
        await pos.PostAsync($"/api/terminais/{outro.Id}/presenca", null).Esperar(HttpStatusCode.UnprocessableEntity);

        var rede = await c.Gerente.Obter<RedeServidor>($"{Postos}/rede");
        Assert.All(rede.Enderecos, e => Assert.StartsWith("http", e));
    }

    [Fact]
    public async Task Ecra_do_posto_modo_tactil_e_tamanho_chegam_ao_navegador_no_sinal_de_presenca()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var terminal = c.Sessao.TerminalId;
        await c.Gerente.Put($"{Postos}/{terminal}/ecra", new EcraPostoDto(true, 70)).Esperar(HttpStatusCode.UnprocessableEntity);
        await c.Gerente.Put($"{Postos}/{terminal}/ecra", new EcraPostoDto(true, 75)).Esperar(HttpStatusCode.NoContent);
        await c.Gerente.Put($"{Postos}/{terminal}/ecra", new EcraPostoDto(true, 110)).Esperar(HttpStatusCode.NoContent);

        var pos = await app.ClienteComPermissoesAsync(Permissoes.PosUsar);
        await pos.Put($"{Postos}/{terminal}/ecra", new EcraPostoDto(false, 100)).Esperar(HttpStatusCode.Forbidden);
        var ecra = await (await pos.PostAsync($"/api/terminais/{terminal}/presenca", null).Esperar(HttpStatusCode.OK)).Ler<EcraPostoDto>();
        Assert.Equal(new EcraPostoDto(true, 110), ecra);
        Assert.Equal(new EcraPostoDto(true, 110), Assert.Single(await c.Gerente.Obter<List<PostoEstadoDto>>(Postos), p => p.Id == terminal).Ecra);

        await using var db = app.CriarContexto();
        Assert.True(await db.RegistosAuditoria.AnyAsync(a => a.Accao == "posto.ecra" && a.EntidadeId == terminal.ToString()));
    }

    [Fact]
    public async Task Varios_postos_ligam_tablets_cada_um_com_codigo_de_emparelhamento_guardado_em_hash()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var a = await (await c.Gerente.Post("/api/terminais", new GuardarTerminal(Unico("Tablets A "), null)).Esperar(HttpStatusCode.Created)).Ler<TerminalDto>();
        var b = await (await c.Gerente.Post("/api/terminais", new GuardarTerminal(Unico("Tablets B "), null)).Esperar(HttpStatusCode.Created)).Ler<TerminalDto>();
        try
        {
            var codigoA = await (await c.Gerente.Post($"{Postos}/{a.Id}/tablets", new DefinirTablets(true)).Esperar(HttpStatusCode.OK)).Ler<CodigoTablets>();
            var qr = await (await c.Gerente.Post($"{Postos}/qr", new TextoQr($"lamgest://emparelhar?codigo={codigoA.Codigo}")).Esperar(HttpStatusCode.OK)).Ler<RespostaQr>();
            Assert.StartsWith("<svg", qr.Svg);
            await c.Gerente.Post($"{Postos}/qr", new TextoQr(" ")).Esperar(HttpStatusCode.UnprocessableEntity);
            Assert.Matches("^[A-HJ-NP-Z2-9]{4}-[A-HJ-NP-Z2-9]{4}$", codigoA.Codigo);
            await using (var scope = app.Services.CreateAsyncScope())
            {
                var servico = scope.ServiceProvider.GetRequiredService<ServicoPostos>();
                Assert.True(await servico.CodigoValidoAsync(codigoA.Codigo));
                Assert.True(await servico.CodigoValidoAsync(codigoA.Codigo.Replace("-", "").ToLowerInvariant()));
                Assert.False(await servico.CodigoValidoAsync("AAAA-BBBB"));
            }
            // A app de venda emparelha sem sessão e recebe o posto; com um código errado é recusada.
            var anonimo = app.CreateClient();
            var emparelhado = await (await anonimo.Post("/api/tablets/emparelhar", new Emparelhar(codigoA.Codigo, "Tablet Sala", "Sunmi V2", "1.9")).Esperar(HttpStatusCode.OK)).Ler<PostoEmparelhado>();
            Assert.Equal((a.Id, a.Nome), (emparelhado.TerminalId, emparelhado.Nome));
            await anonimo.Post("/api/tablets/emparelhar", new Emparelhar("AAAA-BBBB")).Esperar(HttpStatusCode.UnprocessableEntity);
            await using (var db = app.CriarContexto())
                Assert.DoesNotContain(codigoA.Codigo.Replace("-", ""), (await db.Terminais.SingleAsync(t => t.Id == a.Id)).TabletsCodigoHash!); // só o hash

            // Ligar B não retira A: cada posto tem o seu código e o tablet fica no posto cujo código leu.
            var codigoB = await (await c.Gerente.Post($"{Postos}/{b.Id}/tablets", new DefinirTablets(true)).Esperar(HttpStatusCode.OK)).Ler<CodigoTablets>();
            Assert.NotEqual(codigoA.Codigo, codigoB.Codigo);
            var lista = await c.Gerente.Obter<List<PostoEstadoDto>>(Postos);
            Assert.Equal([a.Id, b.Id], lista.Where(p => p.LigacaoTablets && (p.Id == a.Id || p.Id == b.Id)).Select(p => p.Id).Order());
            var emparelhadoB = await (await anonimo.Post("/api/tablets/emparelhar", new Emparelhar(codigoB.Codigo, "Tablet Esplanada", "Sunmi V2", "1.9")).Esperar(HttpStatusCode.OK)).Ler<PostoEmparelhado>();
            Assert.Equal(b.Id, emparelhadoB.TerminalId);
            Assert.Equal(a.Id, (await (await anonimo.Post("/api/tablets/emparelhar", new Emparelhar(codigoA.Codigo, "Tablet Sala 2", "Sunmi V2", "1.9")).Esperar(HttpStatusCode.OK)).Ler<PostoEmparelhado>()).TerminalId);

            // Zonas por posto: o tablet de A só vê a zona de A; o de B só a de B.
            var zonaA = await (await c.Gerente.Post("/api/zonas", new GuardarZona(Unico("Sala A "), 0, null, [a.Id])).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
            var zonaB = await (await c.Gerente.Post("/api/zonas", new GuardarZona(Unico("Esplanada B "), 0, null, [b.Id])).Esperar(HttpStatusCode.Created)).Ler<ZonaDto>();
            var (tabletA, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
            tabletA.DefaultRequestHeaders.Add(AparelhosHttp.Cabecalho, emparelhado.Token);
            var (tabletB, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Caixa);
            tabletB.DefaultRequestHeaders.Add(AparelhosHttp.Cabecalho, emparelhadoB.Token);
            var zonasA = (await tabletA.Obter<List<ZonaDto>>("/api/zonas")).Select(z => z.Id).ToList();
            var zonasB = (await tabletB.Obter<List<ZonaDto>>("/api/zonas")).Select(z => z.Id).ToList();
            Assert.Contains(zonaA.Id, zonasA);
            Assert.DoesNotContain(zonaB.Id, zonasA);
            Assert.Contains(zonaB.Id, zonasB);
            Assert.DoesNotContain(zonaA.Id, zonasB);

            await using (var scope = app.Services.CreateAsyncScope())
            {
                var servico = scope.ServiceProvider.GetRequiredService<ServicoPostos>();
                Assert.True(await servico.CodigoValidoAsync(codigoA.Codigo));
                Assert.True(await servico.CodigoValidoAsync(codigoB.Codigo));
                // Código novo: o anterior deixa de valer.
                var novo = await (await c.Gerente.PostAsync($"{Postos}/{b.Id}/tablets/codigo", null).Esperar(HttpStatusCode.OK)).Ler<CodigoTablets>();
                Assert.False(await servico.CodigoValidoAsync(codigoB.Codigo));
                Assert.True(await servico.CodigoValidoAsync(novo.Codigo));
                Assert.True(await servico.CodigoValidoAsync(codigoA.Codigo)); // o de A não muda
            }
            // Retirar A não mexe em B; A deixa de gerar códigos.
            await c.Gerente.Post($"{Postos}/{a.Id}/tablets", new DefinirTablets(false)).Esperar(HttpStatusCode.NoContent);
            await c.Gerente.PostAsync($"{Postos}/{a.Id}/tablets/codigo", null).Esperar(HttpStatusCode.UnprocessableEntity);
            Assert.Contains(await c.Gerente.Obter<List<PostoEstadoDto>>(Postos), p => p.Id == b.Id && p.LigacaoTablets);
            await (await app.ClienteComPermissoesAsync(Permissoes.CaixaOperar)).Post($"{Postos}/{a.Id}/tablets", new DefinirTablets(true)).Esperar(HttpStatusCode.Forbidden);
        }
        finally
        {
            await c.Gerente.Post($"{Postos}/{a.Id}/tablets", new DefinirTablets(false)).Esperar(HttpStatusCode.NoContent);
            await c.Gerente.Post($"{Postos}/{b.Id}/tablets", new DefinirTablets(false)).Esperar(HttpStatusCode.NoContent);
        }
        Assert.DoesNotContain(await c.Gerente.Obter<List<PostoEstadoDto>>(Postos), p => p.LigacaoTablets && (p.Id == a.Id || p.Id == b.Id));
    }

    [Theory]
    [InlineData("192.168.1.50", null)]
    [InlineData("10.0.0.7", null)]                       // na outra rede do servidor, esteja o posto onde estiver
    [InlineData("127.0.0.1", null)]                      // na própria máquina
    [InlineData("::ffff:192.168.1.50", null)]            // IPv4 em formato IPv6
    [InlineData("8.8.8.8", "IP 8.8.8.8")]                // de fora da rede local
    [InlineData("192.168.50.31", "IP 192.168.50.31")]    // Wi-Fi de outro router, por indicar
    public void Sem_rede_escolhida_o_tablet_serve_em_qualquer_rede_do_servidor(string tablet, string? erro)
    {
        Subrede[] redes = [new(IPAddress.Parse("192.168.1.10"), IPAddress.Parse("255.255.255.0")), new(IPAddress.Parse("10.0.0.5"), IPAddress.Parse("255.255.255.0"))];
        var resultado = RedeLocal.ErroEmparelhamento(IPAddress.Parse(tablet), redes);
        if (erro is null) Assert.Null(resultado);
        else Assert.Contains(erro, resultado);
    }

    [Theory]
    [InlineData("192.168.50.31", null)]                          // no Wi-Fi escolhido, com o posto no cabo
    [InlineData("::ffff:192.168.50.31", null)]
    [InlineData("127.0.0.1", null)]                              // na própria máquina
    [InlineData("192.168.1.50", "rede dos tablets (192.168.50.0/24)")] // no cabo, que é a rede do posto mas não a escolhida
    [InlineData("8.8.8.8", "rede dos tablets (192.168.50.0/24)")]
    public void Com_uma_rede_escolhida_o_tablet_nao_precisa_de_estar_na_rede_do_posto(string tablet, string? erro)
    {
        Subrede[] redes = [new(IPAddress.Parse("192.168.1.10"), IPAddress.Parse("255.255.255.0")), new(IPAddress.Parse("192.168.50.10"), IPAddress.Parse("255.255.255.0"))];
        Assert.Equal("192.168.50.0/24", redes[1].Rede);
        var resultado = RedeLocal.ErroEmparelhamento(IPAddress.Parse(tablet), redes, redes[1].Rede);
        if (erro is null) Assert.Null(resultado);
        else Assert.Contains(erro, resultado);
    }

    [Theory]
    [InlineData("192.168.50.31", true)]   // o router encaminha: o servidor vê o IP do tablet
    [InlineData("192.168.1.2", true)]     // o router faz NAT: o servidor vê o IP do router
    [InlineData("192.168.60.31", false)]
    [InlineData("8.8.8.8", false)]
    public void Rede_atras_de_um_router_com_o_servidor_so_no_cabo(string origem, bool aceite)
    {
        Subrede[] redes = [new(IPAddress.Parse("192.168.1.10"), IPAddress.Parse("255.255.255.0"))];
        Assert.Equal(aceite, RedeLocal.ErroEmparelhamento(IPAddress.Parse(origem), redes, "192.168.50.0/24", porRouter: true) is null);
    }

    [Theory]
    [InlineData("192.168.50.0/24", true)]
    [InlineData("10.0.0.0/8", true)]
    [InlineData("172.16.4.0/22", true)]
    [InlineData("", false)]
    [InlineData("192.168.50.10/24", false)]  // é um endereço, não uma rede
    [InlineData("41.220.1.0/24", false)]     // pública
    [InlineData("0.0.0.0/0", false)]
    [InlineData("Wi-Fi", false)]
    public void Rede_dos_tablets_so_aceita_redes_locais(string texto, bool valida) => Assert.Equal(valida, RedeLocal.LerRede(texto) is not null);

    [Fact]
    public async Task Rede_escolhida_para_os_tablets_filtra_os_enderecos_do_servidor()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        Task<HttpResponseMessage> Escolher(string rede) =>
            admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { ["tablets.rede"] = rede }));
        var antes = await admin.Obter<RedeServidor>($"{Postos}/rede");
        Assert.Null(antes.RedeTablets);
        Assert.NotNull(antes.Redes);
        try
        {
            await Escolher("41.220.1.0/24").Esperar(HttpStatusCode.UnprocessableEntity);
            foreach (var rede in antes.Redes)
            {
                await Escolher(rede.Rede).Esperar(HttpStatusCode.OK);
                var depois = await admin.Obter<RedeServidor>($"{Postos}/rede");
                Assert.Equal(rede.Rede, depois.RedeTablets);
                Assert.Equal(rede.Endereco.Split(", ").Order(), depois.Enderecos.Select(e => new Uri(e).Host).Order());
                Assert.Equal(antes.Redes, depois.Redes); // as outras continuam na lista para escolher
            }

            // Rede escolhida que o servidor não tem agora (cabo ou Wi-Fi desligado): nenhum endereço, em vez de um que os tablets não usam.
            await Escolher("10.254.253.0/24").Esperar(HttpStatusCode.OK);
            var desligada = await admin.Obter<RedeServidor>($"{Postos}/rede");
            Assert.Equal("10.254.253.0/24", desligada.RedeTablets);
            Assert.Empty(desligada.Enderecos);
            var app2 = await admin.Obter<AppVendaServidor>($"{Postos}/app-venda");
            Assert.Equal("10.254.253.0/24", app2.RedeTablets);
            Assert.Empty(app2.Enderecos);

            // A mesma rede atrás de um router: os tablets usam os endereços do servidor na rede dos postos.
            await admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { ["tablets.rede-por-router"] = "true" })).Esperar(HttpStatusCode.OK);
            var router = await admin.Obter<RedeServidor>($"{Postos}/rede");
            Assert.True(router.PorRouter);
            Assert.Equal(antes.Enderecos, router.Enderecos);
            Assert.Equal(antes.Enderecos.Count, (await admin.Obter<AppVendaServidor>($"{Postos}/app-venda")).Enderecos.Count);
        }
        finally
        {
            await admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { ["tablets.rede-por-router"] = "false" })).Esperar(HttpStatusCode.OK);
            await Escolher("").Esperar(HttpStatusCode.OK);
        }
        Assert.Equal(antes.Enderecos, (await admin.Obter<RedeServidor>($"{Postos}/rede")).Enderecos);
    }

    [Fact]
    public async Task Emparelhar_segue_a_rede_escolhida_e_nao_a_do_posto()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var posto = c.Sessao.TerminalId;
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        Subrede[] redes = [new(IPAddress.Parse("192.168.1.10"), IPAddress.Parse("255.255.255.0")), new(IPAddress.Parse("192.168.50.10"), IPAddress.Parse("255.255.255.0"))];
        try
        {
            await using (var db = app.CriarContexto())
            {
                (await db.Terminais.SingleAsync(t => t.Id == posto)).VistoEndereco = "192.168.1.20"; // posto por cabo
                await db.SaveChangesAsync();
            }
            var codigo = await (await c.Gerente.Post($"{Postos}/{posto}/tablets", new DefinirTablets(true)).Esperar(HttpStatusCode.OK)).Ler<CodigoTablets>();
            async Task<PostoEmparelhado> EmparelharAsync(string ip)
            {
                await using var scope = app.Services.CreateAsyncScope();
                return await scope.ServiceProvider.GetRequiredService<ServicoPostos>()
                    .EmparelharAsync(new Emparelhar(codigo.Codigo, "Tablet Wi-Fi", "Sunmi V2", "1.9"), IPAddress.Parse(ip), redes);
            }
            // Sem nada escolhido já serve: o servidor está nas duas redes.
            Assert.Equal(posto, (await EmparelharAsync("192.168.50.31")).TerminalId);

            await admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { ["tablets.rede"] = "192.168.50.0/24" })).Esperar(HttpStatusCode.OK);
            Assert.Equal(posto, (await EmparelharAsync("192.168.50.31")).TerminalId);
            await Assert.ThrowsAnyAsync<Exception>(() => EmparelharAsync("192.168.1.50"));
        }
        finally
        {
            await admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { ["tablets.rede"] = "" })).Esperar(HttpStatusCode.OK);
            await c.Gerente.Post($"{Postos}/{posto}/tablets", new DefinirTablets(false)).Esperar(HttpStatusCode.NoContent);
        }
    }

    [Theory]
    [InlineData("192.168.0.1", true)]
    [InlineData("10.1.2.3", true)]
    [InlineData("172.20.0.1", true)]
    [InlineData("172.32.0.1", false)]
    [InlineData("41.220.1.1", false)]
    public void So_enderecos_privados_servem_aos_tablets(string ip, bool privado) => Assert.Equal(privado, RedeLocal.Privado(IPAddress.Parse(ip)));

    [Fact]
    public async Task Recibo_impresso_no_PDA_nao_sai_tambem_na_impressora_do_posto()
    {
        var c = await CenarioVenda.CriarAsync(app);
        var impressora = await (await c.Gerente.Post("/api/configuracoes/impressoras",
            new GuardarImpressora(Unico("Caixa PDA "), FuncaoImpressora.Caixa, ImpressorasTeste.Caixa, 80, null, c.Sessao.TerminalId)).Esperar(HttpStatusCode.OK)).Ler<ImpressoraDto>();
        try
        {
            async Task<PedidoDto> PagarAsync(MesaDto mesa, bool noDispositivo)
            {
                var pedido = await c.AbrirMesaAsync(c.Gerente, mesa, (c.Bebida, 1));
                return await (await c.Gerente.PostComChave($"/api/pedidos/{pedido.Id}/pagamentos/multiplos", CenarioVenda.Chave(),
                    new RegistarPagamentos(c.Sessao.Id, [new LinhaPagamento(c.Metodos["DINHEIRO"], pedido.Total, pedido.Total, null)], noDispositivo))
                    .Esperar(HttpStatusCode.Created)).Ler<PedidoDto>();
            }
            var noPda = await PagarAsync(c.Mesa1, true);
            var noPosto = await PagarAsync(c.Mesa2, false);
            await app.Impressoras.EsperarAsync(noPosto.ReciboNumero!); // a fila é sequencial: o anterior já teria saído
            Assert.Empty(app.Impressoras.Com(noPda.ReciboNumero!));
        }
        finally
        {
            await c.Gerente.Post($"/api/configuracoes/impressoras/{impressora.Id}/activo", new { activo = false }).Esperar(HttpStatusCode.NoContent);
        }
    }

    [Fact]
    public async Task Extrato_e_relatorio_dos_cartoes_por_datas_ou_por_caixa()
    {
        var c1 = await CenarioVenda.CriarAsync(app);
        var c2 = await CenarioVenda.CriarAsync(app); // outro operador, outro caixa
        var hoje = Hoje();
        var cartao = await (await c1.Gerente.PostComChave("/api/cartoes", CenarioVenda.Chave(), new RegistarCartao(null, "Caixas", 300m, c1.Metodos["DINHEIRO"]))
            .Esperar(HttpStatusCode.Created)).Ler<CartaoDto>();
        await c2.Gerente.PostComChave($"/api/cartoes/{cartao.Id}/recargas", CenarioVenda.Chave(), new RecarregarCartao(200m, c2.Metodos["DINHEIRO"]))
            .Esperar(HttpStatusCode.Created);
        var url = $"/api/cartoes/{cartao.Id}/movimentos";

        var tudo = await c1.Gerente.Obter<ExtratoCartaoDto>(url);
        Assert.Equal((2, 500m, 0m), (tudo.Total, tudo.Entradas, tudo.Saidas));
        Assert.Null(tudo.SaldoInicial);

        var porCaixa = await c1.Gerente.Obter<ExtratoCartaoDto>($"{url}?sessaoCaixaId={c2.Sessao.Id}");
        var recarga = Assert.Single(porCaixa.Itens);
        Assert.Equal((TipoMovimentoCartao.Recarga, 200m, c2.Sessao.Id), (recarga.Tipo, recarga.Valor, recarga.SessaoCaixaId));
        var sessoes = await c1.Gerente.Obter<List<SessaoCartoesDto>>($"/api/cartoes/{cartao.Id}/sessoes");
        Assert.Equal([c1.Sessao.Id, c2.Sessao.Id], sessoes.Select(s => s.Id).Order());
        Assert.All(sessoes, s => Assert.Equal(1, s.Movimentos));

        var dia = await c1.Gerente.Obter<ExtratoCartaoDto>($"{url}?desde={hoje:yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}");
        Assert.Equal((2, 0m, 500m), (dia.Total, dia.SaldoInicial, dia.SaldoFinal));
        var amanha = await c1.Gerente.Obter<ExtratoCartaoDto>($"{url}?desde={hoje.AddDays(1):yyyy-MM-dd}&ate={hoje.AddDays(2):yyyy-MM-dd}");
        Assert.Equal((0, 500m, 500m), (amanha.Total, amanha.SaldoInicial, amanha.SaldoFinal));
        await c1.Gerente.GetAsync($"{url}?desde={hoje:yyyy-MM-dd}&ate={hoje.AddDays(-1):yyyy-MM-dd}").Esperar(HttpStatusCode.UnprocessableEntity);

        // Relatório de cartões só do caixa 2: só a recarga.
        var relatorio = await c1.Gerente.Obter<RelatorioCartoes>($"/api/relatorios/cartoes?sessaoCaixaId={c2.Sessao.Id}");
        Assert.Equal((0m, 200m, 1), (relatorio.Resumo.Carregado, relatorio.Resumo.Recarregado, relatorio.Movimentos.Count));
        Assert.Contains(await c1.Gerente.Obter<List<SessaoCartoesDto>>($"/api/relatorios/cartoes/sessoes?desde={hoje:yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}"),
            s => s.Id == c2.Sessao.Id);
        var documento = TextoDocumento.De(await c1.Gerente.Obter<DocumentoImpressao>(
            $"/api/relatorios/documento?tipo={TipoDocumentoRelatorio.CartoesEvento}&sessaoId={c2.Sessao.Id}&desde={hoje:yyyy-MM-dd}&ate={hoje:yyyy-MM-dd}"));
        Assert.Contains($"Caixa n.º {c2.Sessao.Id}", documento);
    }

    private sealed record RespostaQr(string Svg);

    [Theory]
    [InlineData("100.64.0.1", true)]
    [InlineData("100.101.102.103", true)]
    [InlineData("100.127.255.254", true)]
    [InlineData("100.63.0.1", false)]
    [InlineData("100.128.0.1", false)]
    [InlineData("192.168.1.10", false)]
    public void Enderecos_da_vpn_dos_tablets(string ip, bool vpn) => Assert.Equal(vpn, RedeLocal.Vpn(IPAddress.Parse(ip)));

    [Theory]
    [InlineData("26.9.69.107", true, true)]    // placa da Radmin VPN
    [InlineData("26.9.69.107", false, false)]  // 26.x noutra placa não é VPN (é um bloco público)
    [InlineData("100.101.102.103", false, true)]
    [InlineData("192.168.1.10", false, false)]
    public void Placa_da_Radmin_VPN_conta_como_vpn_dos_tablets(string ip, bool radmin, bool vpn) =>
        Assert.Equal(vpn, PlacasDeRede.Vpn((new Subrede(IPAddress.Parse(ip), IPAddress.Parse("255.0.0.0")), true, radmin)));

    [Fact]
    public async Task Endereco_externo_dos_tablets_valida_e_e_lido_pela_app_sem_sessao()
    {
        var (admin, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var anonimo = app.CreateClient();
        try
        {
            Assert.Null((await anonimo.Obter<LigacaoTablets>("/api/tablets/ligacao")).EnderecoExterno);
            foreach (var errado in new[] { "100.101.102.103:8080", "ftp://100.1.2.3", "http://100.1.2.3:8080/pos", "http://100.1.2.3:8080/" })
                await admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { ["tablets.endereco-externo"] = errado }))
                    .Esperar(HttpStatusCode.UnprocessableEntity);

            await admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { ["tablets.endereco-externo"] = "http://100.101.102.103:8080" }))
                .Esperar(HttpStatusCode.OK);
            Assert.Equal("http://100.101.102.103:8080", (await anonimo.Obter<LigacaoTablets>("/api/tablets/ligacao")).EnderecoExterno);
            Assert.NotNull((await admin.Obter<RedeServidor>("/api/configuracoes/postos/rede")).EnderecosVpn);
        }
        finally
        {
            await admin.Put("/api/configuracoes", new GuardarConfiguracoes(new Dictionary<string, string> { ["tablets.endereco-externo"] = "" }))
                .Esperar(HttpStatusCode.OK);
        }
        Assert.Null((await anonimo.Obter<LigacaoTablets>("/api/tablets/ligacao")).EnderecoExterno);
    }
}
