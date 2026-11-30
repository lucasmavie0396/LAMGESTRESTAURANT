using System.Net;
using System.Text;
using LAMGestRestaurant.Api.Controllers;
using LAMGestRestaurant.Application.Pessoal;
using LAMGestRestaurant.Application.Seguranca;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Pessoal;
using LAMGestRestaurant.Tests.Infraestrutura;
using static LAMGestRestaurant.Tests.Infraestrutura.ExtensoesHttp;

namespace LAMGestRestaurant.Tests;

/// <summary>
/// Assiduidade: cálculo do dia (atraso acima da tolerância, turno da noite, falta, justificação) e o leitor ZKTeco pelo
/// protocolo ADMS (fica inactivo até ser activado; as marcações só contam depois), importação de ficheiro e correcções.
/// </summary>
[Collection(ColeccaoBaseDados.Nome)]
public class AssiduidadeTests(AplicacaoTeste app)
{
    private static readonly TimeZoneInfo Maputo = TimeZoneInfo.FindSystemTimeZoneById("Africa/Maputo");
    private static readonly DateTime Depois = new(2030, 1, 1);
    private static HorarioFuncionario Horario(int h1, int h2, int intervalo = 60) => new() { Entrada = new TimeOnly(h1, 0), Saida = new TimeOnly(h2, 0), IntervaloMinutos = intervalo };

    [Fact]
    public void Dia_com_atraso_acima_da_tolerancia_horas_trabalhadas_e_extra()
    {
        var d = new DateOnly(2026, 12, 1);
        var dia = ServicoAssiduidade.CalcularDia(d, Horario(8, 17), 10, [d.ToDateTime(new TimeOnly(8, 25)), d.ToDateTime(new TimeOnly(18, 0))], null, Depois, Maputo);
        Assert.Equal((SituacaoDia.Atraso, 25, 9 * 60 + 35 - 60, 0), (dia.Situacao, dia.MinutosAtraso, dia.MinutosTrabalhados, dia.MinutosSaidaAntecipada));
        Assert.Equal(35, dia.MinutosExtra);
        // Dentro da tolerância não conta atraso.
        Assert.Equal(0, ServicoAssiduidade.CalcularDia(d, Horario(8, 17), 10, [d.ToDateTime(new TimeOnly(8, 9)), d.ToDateTime(new TimeOnly(17, 0))], null, Depois, Maputo).MinutosAtraso);
    }

    [Fact]
    public void Turno_da_noite_fica_no_dia_em_que_comecou_falta_e_justificacao()
    {
        var d = new DateOnly(2026, 12, 4);
        var noite = Horario(18, 2, 0);
        var (de, ate) = ServicoAssiduidade.Janela(d, noite);
        var saida = d.AddDays(1).ToDateTime(new TimeOnly(2, 10));
        Assert.True(saida >= de && saida < ate);
        var dia = ServicoAssiduidade.CalcularDia(d, noite, 10, [d.ToDateTime(new TimeOnly(17, 55)), saida], null, Depois, Maputo);
        Assert.Equal((SituacaoDia.Normal, 8 * 60 + 15), (dia.Situacao, dia.MinutosTrabalhados));

        Assert.Equal(SituacaoDia.Falta, ServicoAssiduidade.CalcularDia(d, Horario(8, 17), 10, [], null, Depois, Maputo).Situacao);
        Assert.Equal(SituacaoDia.Justificada, ServicoAssiduidade.CalcularDia(d, Horario(8, 17), 10, [], TipoJustificacao.Ferias, Depois, Maputo).Situacao);
        Assert.Equal(SituacaoDia.Folga, ServicoAssiduidade.CalcularDia(d, null, 10, [], null, Depois, Maputo).Situacao);
    }

    [Fact]
    public async Task Leitor_ZKTeco_envia_marcacoes_que_contam_depois_de_activado()
    {
        var (gerente, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Administrador);
        var funcionario = await (await gerente.Post("/api/funcionarios", new GuardarFuncionario(Unico("Ponto "), FuncaoFuncionario.Cozinheiro, null, null, null, null, null))
            .Esperar(HttpStatusCode.OK)).Ler<FuncionarioDto>();
        var numero = Random.Shared.Next(100_000, 999_999).ToString();
        var sn = "TST" + Guid.NewGuid().ToString("N")[..10].ToUpperInvariant();
        var dia = new DateOnly(2026, 11, 10); // terça-feira
        var leitorHttp = app.CreateClient();

        // O leitor pede as opções e envia duas marcações (hora local); ainda não está activado.
        var opcoes = await leitorHttp.GetStringAsync($"/iclock/cdata?SN={sn}&options=all");
        Assert.Contains($"GET OPTION FROM: {sn}", opcoes);
        var corpo = $"{numero}\t{dia:yyyy-MM-dd} 08:20:00\t0\t1\t0\t0\n{numero}\t{dia:yyyy-MM-dd} 17:05:00\t1\t1\t0\t0\n";
        var r = await leitorHttp.PostAsync($"/iclock/cdata?SN={sn}&table=ATTLOG&Stamp=1", new StringContent(corpo, Encoding.ASCII, "text/plain"));
        Assert.Equal("OK: 2", await r.Content.ReadAsStringAsync());
        await leitorHttp.PostAsync($"/iclock/cdata?SN={sn}&table=ATTLOG&Stamp=1", new StringContent(corpo, Encoding.ASCII, "text/plain")); // reenvio
        Assert.Equal("OK", await leitorHttp.GetStringAsync($"/iclock/getrequest?SN={sn}"));

        // Horário (terça 08:00–17:00) e o número do leitor: as marcações recebidas passam a ser do funcionário.
        await gerente.Put($"/api/assiduidade/horarios/{funcionario.Id}", new GuardarHorario(numero, 10, [new HorarioDia(1, "08:00", "17:00", 60)])).Esperar(HttpStatusCode.OK);
        var url = $"/api/assiduidade/folha?desde={dia:yyyy-MM-dd}&ate={dia:yyyy-MM-dd}&funcionarioId={funcionario.Id}";
        Assert.Equal(SituacaoDia.Falta, (await gerente.Obter<FolhaPonto>(url)).Funcionarios.Single().Dias.Single().Situacao); // leitor inactivo

        var leitor = Assert.Single(await gerente.Obter<List<LeitorAssiduidadeDto>>("/api/assiduidade/leitores"), l => l.NumeroSerie == sn);
        Assert.False(leitor.Activo);
        Assert.Equal(2, leitor.Marcacoes);
        await gerente.Put($"/api/assiduidade/leitores/{leitor.Id}", new AlterarLeitor("Entrada da cozinha", true)).Esperar(HttpStatusCode.OK);
        var d0 = (await gerente.Obter<FolhaPonto>(url)).Funcionarios.Single().Dias.Single();
        Assert.Equal((SituacaoDia.Atraso, 20, 2, 8 * 60 + 45 - 60), (d0.Situacao, d0.MinutosAtraso, d0.Marcacoes, d0.MinutosTrabalhados));

        // Importação de ficheiro (a repetida não entra) e marcação manual anulada.
        var csv = $"Numero;Data\n{numero};{dia:yyyy-MM-dd} 17:05:00\n{numero};{dia.AddDays(1):dd/MM/yyyy} 07:58\nlixo\n";
        using var form = new MultipartFormDataContent { { new ByteArrayContent(Encoding.UTF8.GetBytes(csv)), "ficheiro", "marcacoes.csv" } };
        var importacao = await (await gerente.PostAsync("/api/assiduidade/importar", form).Esperar(HttpStatusCode.OK)).Ler<ResultadoImportacaoMarcacoes>();
        Assert.Equal((1, 1), (importacao.Novas, importacao.Repetidas));
        var manual = await (await gerente.Post("/api/assiduidade/marcacoes", new NovaMarcacao(funcionario.Id, dia.AddDays(1).ToDateTime(new TimeOnly(17, 0)), "Esqueceu-se de marcar"))
            .Esperar(HttpStatusCode.OK)).Ler<MarcacaoDto>();
        Assert.Equal(OrigemMarcacao.Manual, manual.Origem);
        await gerente.Post($"/api/assiduidade/marcacoes/{manual.Id}/anular", new AnularMarcacao("Engano")).Esperar(HttpStatusCode.NoContent);
        var marcacoes = await gerente.Obter<List<MarcacaoDto>>($"/api/assiduidade/marcacoes?desde={dia:yyyy-MM-dd}&ate={dia.AddDays(1):yyyy-MM-dd}&funcionarioId={funcionario.Id}");
        Assert.Equal(4, marcacoes.Count);
        Assert.True(marcacoes.Single(m => m.Id == manual.Id).Anulada);

        // O garçom não vê a assiduidade.
        var (garcom, _) = await app.ClienteAutenticadoAsync(PerfisPadrao.Garcom);
        Assert.Equal(HttpStatusCode.Forbidden, (await garcom.GetAsync(url)).StatusCode);
    }
}
