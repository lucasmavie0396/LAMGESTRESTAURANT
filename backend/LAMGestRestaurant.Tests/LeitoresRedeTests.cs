using System.Net;
using LAMGestRestaurant.Application.Pessoal;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Pessoal;
using LAMGestRestaurant.Infrastructure.Assiduidade;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Leitores de impressão digital pela rede: o servidor liga-se ao IP do leitor (protocolo ZKTeco por TCP) e lê as marcações.
/// Contra um leitor simulado: palavra-passe de comunicação, leitura por blocos, só entram as novas, hora e nada apagado no leitor.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class LeitoresRedeTests(AplicacaoTeste app)
{
    [Fact]
    public void Protocolo_hora_e_chave_de_sessao()
    {
        var t = new DateTime(2026, 11, 10, 8, 20, 0);
        Assert.Equal(863_252_400u, ProtocoloZk.CodificarHora(t));
        Assert.Equal(t, ProtocoloZk.DescodificarHora(ProtocoloZk.CodificarHora(t)));
        // Valores calculados à mão pelo algoritmo dos leitores (bits invertidos + sessão, «ZKSO», troca de metades, marca 50).
        Assert.Equal(new byte[] { 0x61, 0x7D, 0x32, 0x79 }, ProtocoloZk.ChaveSessao(0, 0));
        Assert.Equal(new byte[] { 0x61, 0xFD, 0x32, 0x79 }, ProtocoloZk.ChaveSessao(1, 0));
    }

    [Fact]
    public async Task Cliente_le_por_blocos_com_palavra_passe_e_avisa_erros()
    {
        await using var leitor = new LeitorZkSimulado { Chave = 123456, PorBlocos = true };
        var inicio = new DateTime(2026, 11, 1, 7, 0, 0);
        for (var i = 0; i < 2000; i++) leitor.Marcacoes.Add(((1 + i % 7).ToString(), inicio.AddMinutes(i))); // 80 000 bytes: 2 blocos
        var cliente = new ClienteZkTcp();

        var lidas = await cliente.MarcacoesAsync(new EnderecoLeitorRede("127.0.0.1", leitor.Porta, 123456), default);
        Assert.Equal(2000, lidas.Count);
        Assert.Equal(new MarcacaoLida("1", inicio), lidas[0]);
        Assert.Equal(new MarcacaoLida("5", inicio.AddMinutes(1999)), lidas[^1]);
        var info = await cliente.InfoAsync(new EnderecoLeitorRede("127.0.0.1", leitor.Porta, 123456), default);
        Assert.Equal((leitor.Serie, "MB360 (simulado)", 2000), (info.NumeroSerie, info.Modelo, info.Registos));

        var errada = await Assert.ThrowsAsync<FalhaLeitorRedeException>(() => cliente.InfoAsync(new EnderecoLeitorRede("127.0.0.1", leitor.Porta, 1), default));
        Assert.Contains("errada", errada.Message);
        var sem = await Assert.ThrowsAsync<FalhaLeitorRedeException>(() => cliente.InfoAsync(new EnderecoLeitorRede("127.0.0.1", leitor.Porta, 0), default));
        Assert.Contains("pede palavra-passe", sem.Message);
        // Só leitura: nenhum comando além de ligar, ler e sair.
        Assert.All(leitor.Comandos, c => Assert.Contains(c, new[] { ProtocoloZk.Ligar, ProtocoloZk.Autenticar, ProtocoloZk.Opcoes, ProtocoloZk.Versao,
            ProtocoloZk.Tamanhos, ProtocoloZk.LerHora, ProtocoloZk.PrepararBuffer, ProtocoloZk.LerBuffer, ProtocoloZk.LibertarDados, ProtocoloZk.Sair }));

        int livre;
        using (var s = new System.Net.Sockets.TcpListener(IPAddress.Loopback, 0)) { s.Start(); livre = ((IPEndPoint)s.LocalEndpoint).Port; s.Stop(); }
        var desligado = await Assert.ThrowsAsync<FalhaLeitorRedeException>(() => cliente.InfoAsync(new EnderecoLeitorRede("127.0.0.1", livre, 0), default));
        Assert.Contains("Sem resposta", desligado.Message);
    }

    [Fact]
    public async Task Leitor_pela_rede_le_marcacoes_novas_e_acerta_a_hora()
    {
        var (gerente, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var funcionario = await (await gerente.Post("/api/funcionarios", new GuardarFuncionario(Unico("Rede "), FuncaoFuncionario.Cozinheiro, null, null, null, null, null))
            .Esperar(HttpStatusCode.OK)).Ler<FuncionarioDto>();
        var numero = Random.Shared.Next(100_000, 999_999).ToString();
        var dia = new DateOnly(2026, 11, 10); // terça-feira
        await gerente.Put($"/api/assiduidade/horarios/{funcionario.Id}", new GuardarHorario(numero, 10, [new HorarioDia(1, "08:00", "17:00", 60)])).Esperar(HttpStatusCode.OK);

        await using var simulado = new LeitorZkSimulado { Chave = 4321 };
        simulado.Marcacoes.Add((numero, dia.ToDateTime(new TimeOnly(8, 20))));
        simulado.Marcacoes.Add((numero, dia.ToDateTime(new TimeOnly(17, 5))));

        var leitor = await (await gerente.Post("/api/assiduidade/leitores/rede", new GuardarLeitorRede("Porta das traseiras", "127.0.0.1", simulado.Porta, 4321))
            .Esperar(HttpStatusCode.OK)).Ler<LeitorAssiduidadeDto>();
        Assert.Equal((simulado.Serie, "MB360 (simulado)", ModoLeitor.Rede, true, true, (string?)null),
            (leitor.NumeroSerie, leitor.Modelo, leitor.Modo, leitor.Activo, leitor.TemChave, leitor.UltimoErro));
        await gerente.Post("/api/assiduidade/leitores/rede", new GuardarLeitorRede("Outra", "127.0.0.1", simulado.Porta, null)).Esperar(HttpStatusCode.UnprocessableEntity);

        var leitura = await (await gerente.Post($"/api/assiduidade/leitores/{leitor.Id}/ler", new { }).Esperar(HttpStatusCode.OK)).Ler<LeituraLeitorRede>();
        Assert.Equal((2, 2), (leitura.Lidas, leitura.Novas));
        simulado.Marcacoes.Add((numero, dia.AddDays(1).ToDateTime(new TimeOnly(7, 58))));
        leitura = await (await gerente.Post($"/api/assiduidade/leitores/{leitor.Id}/ler", new { }).Esperar(HttpStatusCode.OK)).Ler<LeituraLeitorRede>();
        Assert.Equal((3, 1), (leitura.Lidas, leitura.Novas));
        Assert.Equal(3, leitura.Leitor.Marcacoes);

        var d0 = (await gerente.Obter<FolhaPonto>($"/api/assiduidade/folha?desde={dia:yyyy-MM-dd}&ate={dia:yyyy-MM-dd}&funcionarioId={funcionario.Id}")).Funcionarios.Single().Dias.Single();
        Assert.Equal((SituacaoDia.Atraso, 20), (d0.Situacao, d0.MinutosAtraso));

        // Teste (relógio do leitor atrasado) e acertar a hora pelo servidor.
        var teste = await (await gerente.Post($"/api/assiduidade/leitores/{leitor.Id}/testar", new { }).Esperar(HttpStatusCode.OK)).Ler<TesteLeitorRede>();
        Assert.True(teste.DiferencaHoraSegundos < -86400);
        await gerente.Post($"/api/assiduidade/leitores/{leitor.Id}/acertar-hora", new { }).Esperar(HttpStatusCode.OK);
        Assert.True(Math.Abs((simulado.Hora - TimeZoneInfo.ConvertTimeFromUtc(DateTime.UtcNow, TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo"))).TotalMinutes) < 2);

        // Palavra-passe errada: o erro fica no leitor e a resposta explica-o.
        await gerente.Put($"/api/assiduidade/leitores/{leitor.Id}/rede", new GuardarLeitorRede("Porta das traseiras", "127.0.0.1", simulado.Porta, 1)).Esperar(HttpStatusCode.OK);
        await gerente.Post($"/api/assiduidade/leitores/{leitor.Id}/ler", new { }).Esperar(HttpStatusCode.UnprocessableEntity);
        var comErro = Assert.Single(await gerente.Obter<List<LeitorAssiduidadeDto>>("/api/assiduidade/leitores"), l => l.Id == leitor.Id);
        Assert.Contains("errada", comErro.UltimoErro);

        // Só quem gere as configurações acrescenta leitores; o garçom nem lê.
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        Assert.Equal(HttpStatusCode.Forbidden, (await garcom.Post("/api/assiduidade/leitores/rede", new GuardarLeitorRede("X", "127.0.0.1", 4370, null))).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await garcom.Post($"/api/assiduidade/leitores/{leitor.Id}/ler", new { })).StatusCode);
    }
}
