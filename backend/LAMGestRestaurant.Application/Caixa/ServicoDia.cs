using System.ComponentModel.DataAnnotations;
using System.Text.Json;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sistema;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Caixa;

/// <summary><see cref="Data"/>: dia de operação (por omissão, hoje no fuso configurado).</summary>
public record AbrirDia(DateOnly? Data, [StringLength(1000)] string? Observacoes);

/// <summary><see cref="MesasConfirmadas"/>: contas de mesa (pedidos) que quem fecha viu e confirmou que passam para o dia seguinte.</summary>
public record FecharDia([StringLength(1000)] string? Observacoes, byte[]? RowVersion, IReadOnlyList<int>? MesasConfirmadas = null);

public record AnularDia([Required(ErrorMessage = "Indique o motivo."), StringLength(500, MinimumLength = 3, ErrorMessage = "Indique o motivo (3 a 500 caracteres).")] string Motivo,
    byte[]? RowVersion);

public record DiaOperacaoDto(int Id, DateOnly Data, EstadoDia Estado, string? Numero, string AbertoPor, DateTime AbertoEmUtc,
    string? FechadoPor, DateTime? FechadoEmUtc, int Caixas, int CaixasAbertos, byte[] RowVersion,
    string? AnuladoPor = null, DateTime? AnuladoEmUtc = null, string? MotivoAnulacao = null,
    bool FechadoEmAtraso = false, int Reaberturas = 0, string? ReabertoPor = null, DateTime? ReabertoEmUtc = null, string? MotivoReabertura = null);

/// <summary>«Fechar o dia em atraso»: fecha o caixa esquecido (contagem como no fecho normal) e cria o dia da data dele, já fechado.</summary>
public record FecharDiaEmAtraso(int SessaoId, [Required] IReadOnlyList<ContagemMetodo> Contagens, [StringLength(1000)] string? Observacoes, byte[]? RowVersion,
    IReadOnlyList<int>? MesasConfirmadas = null);

public record ReabrirDia([Required(ErrorMessage = "Indique o motivo."), StringLength(500, MinimumLength = 3, ErrorMessage = "Indique o motivo (3 a 500 caracteres).")] string Motivo,
    byte[]? RowVersion);

/// <summary>
/// Caixa esquecido aberto desde um dia anterior, fora de qualquer dia de operação (aberto antes do «Abrir Dia» ou sem ele).
/// <see cref="DataOcupada"/>: já existe um dia com essa data, e então fecha-se o caixa normalmente.
/// <see cref="Mesas"/>: contas de mesa abertas até esse dia que passam para o seguinte, a confirmar por quem fecha (só com a opção ligada e permissão para fechar o dia).
/// </summary>
public record CaixaEmAtraso(int SessaoId, string Terminal, string AbertaPor, DateTime AbertaEmUtc, DateOnly Data, bool DataOcupada,
    IReadOnlyList<PedidoAbertoDoDia>? Mesas = null);

/// <summary>Fecho anterior de um dia reaberto: o número e o total que tinha, quem o reabriu, quando e porquê.</summary>
public record FechoAnteriorDia(string? Numero, DateTime? FechadoEmUtc, string? FechadoPor, decimal? VendasLiquidas, DateTime ReabertoEmUtc, string ReabertoPor,
    string Motivo);

/// <summary>
/// Estado para o menu Caixa: se os caixas exigem o dia aberto, o dia aberto (se houver) e o último fechado.
/// <see cref="Hoje"/> e <see cref="AgoraUtc"/> são a data e a hora do servidor: o ecrã compara-as com as do posto e com o último dia,
/// para avisar antes de abrir um dia com a data do servidor errada.
/// </summary>
public record EstadoDiaDto(bool Exigir, DiaOperacaoDto? Aberto, DiaOperacaoDto? UltimoFechado, DateOnly Hoje, DateTime AgoraUtc = default, int FimDiaComercial = 0,
    IReadOnlyList<CaixaEmAtraso>? CaixasEmAtraso = null);

/// <summary>
/// Um caixa (sessão) do dia. <see cref="Recebido"/>: pagamentos válidos (todos os métodos). Esperado, contado e diferença
/// (todos os métodos, como no fecho de caixa) só existem depois de o caixa fechar. <see cref="PodeFechar"/>: caixa aberto que o utilizador
/// actual pode contar e fechar a partir da janela «Fechar Dia» (mesmas regras do fecho de caixa).
/// </summary>
public record CaixaDoDia(int SessaoId, string Terminal, string Operador, DateTime AbertaEmUtc, DateTime? FechadaEmUtc, bool Aberta,
    int Pedidos, decimal Recebido, decimal Fundo, decimal? Esperado, decimal? Contado, decimal? Diferenca, bool PodeFechar = false);

/// <summary>Pagamentos de um método: um valor por caixa (pela ordem de <see cref="ResumoDia.Caixas"/>) e o total.</summary>
public record MetodoDoDia(string Metodo, IReadOnlyList<decimal> PorCaixa, decimal Total);

/// <summary>Movimentos manuais e automáticos do caixa por tipo; <see cref="Valor"/> é negativo nas saídas.</summary>
public record MovimentoDoDia(TipoMovimentoCaixa Tipo, int Quantidade, decimal Valor);

public record ProdutoDoDia(string Produto, decimal Quantidade, decimal Total);

public record CategoriaDoDia(string Categoria, decimal Quantidade, decimal Total, IReadOnlyList<ProdutoDoDia> Produtos);

/// <summary>Ocorrências a conferir. <see cref="PedidosEmAberto"/>: pedidos ainda abertos no momento do cálculo (todos os postos).</summary>
public record ControloDia(int Descontos, decimal ValorDescontos, int ItensAnulados, decimal ValorItensAnulados, int Estornos, decimal ValorEstornos,
    int PagamentosAnulados, decimal ValorPagamentosAnulados, int PedidosEmAberto);

/// <summary>
/// Resumo do dia de todos os caixas. Vendas: pedidos pagos nos caixas do dia (bruto = soma das linhas, antes de descontos;
/// líquido = total dos pedidos; IVA incluído). <see cref="TotalRecebido"/>: pagamentos que trazem dinheiro (sem Cartão Evento,
/// já recebido na recarga, nem Fatura a Crédito). <see cref="Pendencias"/>: o que impede o fecho: caixas ainda abertos e, conforme as configurações, as mesas
/// com conta aberta (<see cref="ChavesConfiguracao.FecharDiaComMesasAbertas"/>, desligada de origem) e os pedidos abertos sem mesa
/// (<see cref="ChavesConfiguracao.FecharDiaComContasAbertas"/>).
/// </summary>
public record ResumoDia(int DiaId, string? Numero, DateOnly Data, EstadoDia Estado, string AbertoPor, DateTime AbertoEmUtc, string? FechadoPor,
    DateTime? FechadoEmUtc, string? Observacoes, int Pedidos, decimal VendasBrutas, decimal Descontos, decimal TaxasEntrega, decimal VendasLiquidas,
    decimal Impostos, decimal TicketMedio, decimal TotalRecebido, decimal TotalEntrado, decimal TotalSaido, decimal? Diferenca,
    IReadOnlyList<CaixaDoDia> Caixas, IReadOnlyList<MetodoDoDia> Metodos, IReadOnlyList<MovimentoDoDia> Movimentos,
    IReadOnlyList<CategoriaDoDia> Categorias, ControloDia Controlo, IReadOnlyList<string> Pendencias,
    /// <summary>Pedidos (contas) ainda abertos. No fecho transitam para o dia seguinte os que as configurações permitirem.</summary>
    IReadOnlyList<PedidoAbertoDoDia>? PedidosAbertos = null,
    /// <summary>Vendas por posto e por zona (calculadas sempre; só se mostram com as opções do fecho ligadas).</summary>
    IReadOnlyList<Relatorios.LinhaValor>? PorPosto = null,
    IReadOnlyList<Relatorios.LinhaValor>? PorZona = null,
    /// <summary>Gorjetas dos caixas do dia (não são vendas; entram com os pagamentos e contam no esperado dos caixas).</summary>
    decimal Gorjetas = 0,
    /// <summary>Gorjetas por empregado (o empregado da mesa, senão o responsável da conta, senão quem recebeu).</summary>
    IReadOnlyList<Relatorios.LinhaValor>? GorjetasPorEmpregado = null,
    /// <summary>Consumo interno do dia comercial (não é venda): pedidos, valor de venda, custo e por tipo.</summary>
    ConsumoInternoDia? ConsumoInterno = null,
    /// <summary>Dia criado e fechado depois da data, a partir de um caixa esquecido aberto.</summary>
    bool FechadoEmAtraso = false,
    /// <summary>Fechos anteriores, se o dia foi reaberto (o documento diz que este fecho os substitui).</summary>
    IReadOnlyList<FechoAnteriorDia>? FechosAnteriores = null,
    /// <summary>Sinais de reservas nos caixas do dia (não são vendas; o dinheiro está nas entradas e saídas do caixa).</summary>
    Reservas.ResumoSinais? Sinais = null,
    /// <summary>Falso: os produtos vendidos estão escondidos pela configuração (<see cref="Categorias"/> vem vazia, mas continua gravada no fecho).</summary>
    bool MostrarProdutos = true);

/// <summary>Consumo interno de um dia: fora das vendas e do caixa.</summary>
public record ConsumoInternoDia(int Pedidos, decimal Valor, decimal Custo, IReadOnlyList<Relatorios.LinhaConsumo> PorTipo);

/// <summary>Conta ainda aberta no momento do resumo/fecho do dia. <see cref="Impede"/>: tem de ser recebida (ou cancelada) antes de fechar o dia. <see cref="Confirmar"/>: mesa que passa para o dia seguinte, se quem fecha o confirmar.</summary>
public record PedidoAbertoDoDia(int PedidoId, string Numero, string Local, string? Responsavel, decimal Total, decimal Pago, bool Impede = false, bool Confirmar = false);

/// <summary>
/// Dia de operação (menu Caixa): «Abrir Dia» liberta a abertura dos caixas (se <see cref="ChavesConfiguracao.ExigirDiaAberto"/>);
/// «Fechar Dia» exige os caixas do dia todos fechados, calcula no servidor o resumo de todos os caixas e grava-o com um número
/// (série FD), para o documento se reimprimir sempre igual. Cada data só se usa uma vez. Um caixa esquecido aberto fora de qualquer dia
/// fecha-se com o seu dia («Fechar o dia em atraso»); o último dia fechado pode ser reaberto pelo administrador, com motivo, e o fecho
/// anterior fica guardado (<see cref="FechoDiaAnterior"/>).
/// </summary>
public class ServicoDia(
    IAppDbContext db,
    IUtilizadorActual actual,
    IAuditoria auditoria,
    IConsultaUtilizadores utilizadores,
    ConfiguracoesSistema config,
    ServicoNumeracao numeracao,
    ServicoCaixa caixa,
    TimeProvider relogio)
{
    public const string SerieFechoDia = "FD";

    public async Task<EstadoDiaDto> EstadoAsync(CancellationToken ct)
    {
        var exigir = await config.BoolAsync(ChavesConfiguracao.ExigirDiaAberto, padrao: true);
        var aberto = await db.DiasOperacao.AsNoTracking().Where(d => d.Estado == EstadoDia.Aberto).Select(d => d.Id).FirstOrDefaultAsync(ct);
        var fechado = await db.DiasOperacao.AsNoTracking().Where(d => d.Estado == EstadoDia.Fechado).OrderByDescending(d => d.Data)
            .Select(d => d.Id).FirstOrDefaultAsync(ct);
        var dias = await DtosAsync([aberto, fechado], ct);
        return new EstadoDiaDto(exigir, dias.GetValueOrDefault(aberto), dias.GetValueOrDefault(fechado), await HojeAsync(), relogio.GetUtcNow().UtcDateTime,
            await config.HoraFimDiaAsync(), await CaixasEmAtrasoAsync(ct));
    }

    /// <summary>Caixas abertos desde um dia anterior que não pertencem a nenhum dia de operação.</summary>
    private async Task<IReadOnlyList<CaixaEmAtraso>> CaixasEmAtrasoAsync(CancellationToken ct)
    {
        var orfas = await db.SessoesCaixa.AsNoTracking().Where(s => s.Estado == EstadoSessaoCaixa.Aberta && s.DiaOperacaoId == null)
            .OrderBy(s => s.AbertaEmUtc).Select(s => new { s.Id, Terminal = s.Terminal.Nome, s.UtilizadorAberturaId, s.AbertaEmUtc }).ToListAsync(ct);
        if (orfas.Count == 0) return [];
        var hoje = await HojeAsync();
        var fuso = await config.FusoAsync();
        var horaFim = await config.HoraFimDiaAsync();
        var antigas = orfas.Select(s => (s, Data: ConfiguracoesSistema.DiaComercialDe(s.AbertaEmUtc, fuso, horaFim))).Where(x => x.Data < hoje).ToList();
        if (antigas.Count == 0) return [];
        var datas = antigas.Select(x => x.Data).Distinct().ToList();
        var ocupadas = await db.DiasOperacao.AsNoTracking().Where(d => d.Estado != EstadoDia.Anulado && datas.Contains(d.Data)).Select(d => d.Data).ToListAsync(ct);
        // As mesas que transitam (com valores e responsáveis) só se mostram a quem pode fechar o dia.
        var mesas = actual.TemPermissao(Seguranca.Permissoes.CaixaDia) && await config.BoolAsync(ChavesConfiguracao.FecharDiaComMesasAbertas)
            ? await db.Pedidos.AsNoTracking().Where(p => p.Estado == EstadoPedido.Aberto && p.MesaId != null).OrderBy(p => p.CriadoEmUtc)
                .Select(p => new { p.Id, p.Numero, p.Tipo, Mesa = p.Mesa!.Nome, Responsavel = p.UtilizadorResponsavelId ?? p.CriadoPorId, p.Total, p.TotalPago, p.CriadoEmUtc })
                .ToListAsync(ct)
            : [];
        var nomes = await utilizadores.NomesAsync(antigas.Select(x => x.s.UtilizadorAberturaId).Concat(mesas.Select(m => m.Responsavel).OfType<int>()).Distinct(), ct);
        return [.. antigas.Select(x => new CaixaEmAtraso(x.s.Id, x.s.Terminal, nomes.GetValueOrDefault(x.s.UtilizadorAberturaId, "?"), x.s.AbertaEmUtc, x.Data,
            ocupadas.Contains(x.Data),
            [.. mesas.Where(m => ConfiguracoesSistema.DiaComercialDe(m.CriadoEmUtc, fuso, horaFim) <= x.Data).Select(m => new PedidoAbertoDoDia(m.Id, m.Numero,
                Impressao.ComposicaoImpressao.DescreverTipo(m.Tipo, m.Mesa), m.Responsavel is int r ? nomes.GetValueOrDefault(r) : null, m.Total, m.TotalPago, Confirmar: true))]))];
    }

    /// <summary>
    /// Fecha o caixa esquecido (com a contagem, como no fecho normal) e cria o dia de operação da data em que foi aberto, já fechado,
    /// com o número e o resumo de sempre. Tudo numa transacção: se o dia não puder fechar, o caixa também não fecha.
    /// O dia regista a hora real do fecho, quem o fez e que foi fechado em atraso (também na auditoria).
    /// </summary>
    public async Task<ResumoDia> FecharEmAtrasoAsync(FecharDiaEmAtraso dados)
    {
        var utilizadorId = actual.Id ?? throw new RegraNegocioException("Sessão de utilizador inválida.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var sessao = await db.SessoesCaixa.AsNoTracking().Where(s => s.Id == dados.SessaoId)
            .Select(s => new { s.Id, s.Estado, s.DiaOperacaoId, s.AbertaEmUtc, s.UtilizadorAberturaId }).FirstOrDefaultAsync()
            ?? throw new NaoEncontradoException("Caixa não encontrado.");
        if (sessao.Estado != EstadoSessaoCaixa.Aberta)
            throw new RegraNegocioException("Este caixa já está fechado.");
        if (sessao.DiaOperacaoId is not null)
            throw new RegraNegocioException("Este caixa pertence a um dia de operação: feche-o no menu Caixa e depois use «Fechar Dia».");
        var fuso = await config.FusoAsync();
        var horaFim = await config.HoraFimDiaAsync();
        var data = ConfiguracoesSistema.DiaComercialDe(sessao.AbertaEmUtc, fuso, horaFim);
        if (data >= await HojeAsync())
            throw new RegraNegocioException("Este caixa é de hoje: feche-o normalmente no menu Caixa.");
        if (await db.DiasOperacao.AnyAsync(d => d.Data == data && d.Estado != EstadoDia.Anulado))
            throw new RegraNegocioException($"Já existe o dia {data:dd/MM/yyyy}: feche este caixa normalmente (menu Caixa → Fechar caixa).");
        // Outros caixas esquecidos da mesma data entram no mesmo dia; os que ainda estão abertos fecham-se antes.
        var outras = (await db.SessoesCaixa.Where(s => s.DiaOperacaoId == null && s.Id != sessao.Id)
                .Select(s => new { s.Id, s.Estado, s.AbertaEmUtc, Terminal = s.Terminal.Nome }).ToListAsync())
            .Where(s => ConfiguracoesSistema.DiaComercialDe(s.AbertaEmUtc, fuso, horaFim) == data).ToList();
        if (outras.FirstOrDefault(s => s.Estado == EstadoSessaoCaixa.Aberta) is { } aberta)
            throw new RegraNegocioException($"O caixa {aberta.Terminal} (sessão n.º {aberta.Id}) também ficou aberto desde {data:dd/MM/yyyy}: " +
                "feche-o primeiro no menu Caixa → Fechar caixa, e depois feche aqui o dia.");

        await caixa.FecharAsync(sessao.Id, new FecharCaixa(dados.Contagens, dados.Observacoes, dados.RowVersion));

        var agora = relogio.GetUtcNow().UtcDateTime;
        var dia = new DiaOperacao
        {
            Data = data,
            Estado = EstadoDia.Fechado,
            UtilizadorAberturaId = sessao.UtilizadorAberturaId,
            AbertoEmUtc = outras.Select(s => s.AbertaEmUtc).Append(sessao.AbertaEmUtc).Min(),
            ObservacoesAbertura = "Dia criado no fecho em atraso do caixa esquecido aberto.",
            FechadoEmAtraso = true,
        };
        db.DiasOperacao.Add(dia);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new ConflitoException($"O dia {data:dd/MM/yyyy} acabou de ser criado noutro posto. Actualize o ecrã.");
        }
        var ids = outras.Select(s => s.Id).Append(sessao.Id).ToList();
        await db.SessoesCaixa.Where(s => ids.Contains(s.Id)).ExecuteUpdateAsync(s => s.SetProperty(x => x.DiaOperacaoId, dia.Id));

        var resumo = await CalcularAsync(dia, default);
        if (resumo.Pendencias.Count > 0)
            throw new RegraNegocioException("Não é possível fechar o dia. Resolva primeiro: " + string.Join("; ", resumo.Pendencias) + ".");
        var transitam = MesasQueTransitam(resumo, dados.MesasConfirmadas);
        dia.FechadoEmUtc = agora;
        dia.UtilizadorFechoId = utilizadorId;
        dia.ObservacoesFecho = string.IsNullOrWhiteSpace(dados.Observacoes) ? null : dados.Observacoes.Trim();
        dia.Numero = await numeracao.ProximoAsync(SerieFechoDia);
        var nomes = await utilizadores.NomesAsync([utilizadorId]);
        resumo = resumo with
        {
            Numero = dia.Numero, Estado = EstadoDia.Fechado, FechadoEmUtc = agora, FechadoPor = nomes.GetValueOrDefault(utilizadorId),
            Observacoes = dia.ObservacoesFecho, FechadoEmAtraso = true,
        };
        dia.Resumo = JsonSerializer.Serialize(resumo);
        auditoria.Registar("caixa.dia-fechar-atraso", "DiaOperacao", dia.Id, new
        {
            Data = data.ToString("yyyy-MM-dd"), dia.Numero, Sessoes = ids, resumo.Pedidos, resumo.VendasLiquidas, resumo.Diferenca, MesasTransitadas = transitam,
        });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await VisivelAsync(resumo);
    }

    /// <summary>
    /// Reabre o último dia fechado (fechado por engano). Só sem nenhum dia aberto e sem dias posteriores; o fecho anterior (número,
    /// resumo, quem fechou) fica guardado em <see cref="FechoDiaAnterior"/> e na auditoria, e o próximo fecho tem número novo.
    /// </summary>
    public async Task<DiaOperacaoDto> ReabrirAsync(int id, ReabrirDia dados)
    {
        var utilizadorId = actual.Id ?? throw new RegraNegocioException("Sessão de utilizador inválida.");
        var motivo = (dados.Motivo ?? "").Trim();
        if (motivo.Length < 3)
            throw new RegraNegocioException("Indique o motivo da reabertura.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var dia = await db.DiasOperacao.FirstOrDefaultAsync(d => d.Id == id) ?? throw new NaoEncontradoException("Dia não encontrado.");
        if (dia.Estado != EstadoDia.Fechado)
            throw new RegraNegocioException(dia.Estado == EstadoDia.Aberto ? "Este dia já está aberto." : "Um dia anulado não se reabre.");
        db.VerificarVersao(dia, dados.RowVersion);
        if (await db.DiasOperacao.Where(d => d.Estado == EstadoDia.Aberto).Select(d => (DateOnly?)d.Data).FirstOrDefaultAsync() is DateOnly aberto)
            throw new RegraNegocioException($"O dia {aberto:dd/MM/yyyy} está aberto: feche-o (ou anule-o, se não tiver caixas) antes de reabrir outro.");
        if (await db.DiasOperacao.Where(d => d.Estado != EstadoDia.Anulado && d.Data > dia.Data).MaxAsync(d => (DateOnly?)d.Data) is DateOnly depois)
            throw new RegraNegocioException($"Só se reabre o último dia: depois de {dia.Data:dd/MM/yyyy} já houve o dia {depois:dd/MM/yyyy}.");

        var agora = relogio.GetUtcNow().UtcDateTime;
        db.FechosDiaAnteriores.Add(new FechoDiaAnterior
        {
            DiaOperacaoId = dia.Id, Numero = dia.Numero, Resumo = dia.Resumo, FechadoEmUtc = dia.FechadoEmUtc, UtilizadorFechoId = dia.UtilizadorFechoId,
            ObservacoesFecho = dia.ObservacoesFecho, ReabertoEmUtc = agora, UtilizadorReaberturaId = utilizadorId, MotivoReabertura = motivo,
        });
        var numeroAnterior = dia.Numero;
        dia.Estado = EstadoDia.Aberto;
        dia.Numero = null;
        dia.Resumo = null;
        dia.FechadoEmUtc = null;
        dia.UtilizadorFechoId = null;
        dia.ObservacoesFecho = null;
        dia.Reaberturas++;
        dia.ReabertoEmUtc = agora;
        dia.UtilizadorReaberturaId = utilizadorId;
        dia.MotivoReabertura = motivo;
        auditoria.Registar("caixa.dia-reabrir", "DiaOperacao", dia.Id, new { Data = dia.Data.ToString("yyyy-MM-dd"), NumeroAnterior = numeroAnterior, Motivo = motivo });
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            throw new ConflitoException("Entretanto foi aberto outro dia. Actualize o ecrã.");
        }
        await transacao.CommitAsync();
        return (await DtosAsync([dia.Id], default))[dia.Id];
    }

    /// <summary>Fechos anteriores do dia (reaberto), do mais antigo para o mais recente.</summary>
    private async Task<IReadOnlyList<FechoAnteriorDia>?> FechosAnterioresAsync(int diaId, CancellationToken ct)
    {
        var fechos = await db.FechosDiaAnteriores.AsNoTracking().Where(f => f.DiaOperacaoId == diaId).OrderBy(f => f.Id).ToListAsync(ct);
        if (fechos.Count == 0) return null;
        var nomes = await utilizadores.NomesAsync(fechos.SelectMany(f => f.UtilizadorFechoId is int u ? [u, f.UtilizadorReaberturaId] : new[] { f.UtilizadorReaberturaId }).Distinct(), ct);
        return [.. fechos.Select(f => new FechoAnteriorDia(f.Numero, f.FechadoEmUtc, f.UtilizadorFechoId is int u ? nomes.GetValueOrDefault(u) : null,
            f.Resumo is null ? null : JsonSerializer.Deserialize<ResumoDia>(f.Resumo)?.VendasLiquidas, f.ReabertoEmUtc,
            nomes.GetValueOrDefault(f.UtilizadorReaberturaId, "?"), f.MotivoReabertura))];
    }

    /// <summary>Se o posto pode vender agora (dia de operação e caixa do dia comercial em curso). Ver <see cref="DiaVenda"/>.</summary>
    public Task<EstadoVendaDia> VendaAsync(int? terminalId, CancellationToken ct) => DiaVenda.EstadoAsync(db, config, relogio, terminalId, utilizadores, ct);

    public async Task<Pagina<DiaOperacaoDto>> ListarAsync(DateOnly? desde, DateOnly? ate, int pagina, int tamanho, CancellationToken ct)
    {
        (pagina, tamanho) = Pagina<DiaOperacaoDto>.Normalizar(pagina, tamanho);
        var consulta = db.DiasOperacao.AsNoTracking();
        if (desde is DateOnly d1) consulta = consulta.Where(d => d.Data >= d1);
        if (ate is DateOnly d2) consulta = consulta.Where(d => d.Data <= d2);
        var total = await consulta.CountAsync(ct);
        var ids = await consulta.OrderByDescending(d => d.Data).Skip((pagina - 1) * tamanho).Take(tamanho)
            .Select(d => d.Id).ToListAsync(ct);
        var dias = await DtosAsync(ids, ct);
        return new Pagina<DiaOperacaoDto>([.. ids.Select(id => dias[id])], total, pagina, tamanho);
    }

    public async Task<DiaOperacaoDto> AbrirAsync(AbrirDia dados)
    {
        var utilizadorId = actual.Id ?? throw new RegraNegocioException("Sessão de utilizador inválida.");
        var hoje = await HojeAsync();
        var data = dados.Data ?? hoje;
        if (data > hoje)
            throw new RegraNegocioException("Não pode abrir um dia futuro.");
        if (await db.DiasOperacao.Where(d => d.Estado == EstadoDia.Aberto).Select(d => (DateOnly?)d.Data).FirstOrDefaultAsync() is DateOnly aberto)
            throw new ConflitoException($"O dia {aberto:dd/MM/yyyy} ainda está aberto. Feche-o antes de abrir outro.");
        if (await db.DiasOperacao.Where(d => d.Estado != EstadoDia.Anulado).MaxAsync(d => (DateOnly?)d.Data) is DateOnly ultimo && data <= ultimo)
            throw new ConflitoException(data == ultimo
                ? $"O dia {data:dd/MM/yyyy} já foi aberto e fechado. Um dia fechado não se reabre."
                : $"O último dia de operação foi {ultimo:dd/MM/yyyy}: só pode abrir uma data posterior.");

        await using var transacao = await db.Database.BeginTransactionAsync();
        var dia = new DiaOperacao
        {
            Data = data,
            UtilizadorAberturaId = utilizadorId,
            AbertoEmUtc = relogio.GetUtcNow().UtcDateTime,
            ObservacoesAbertura = string.IsNullOrWhiteSpace(dados.Observacoes) ? null : dados.Observacoes.Trim(),
        };
        db.DiasOperacao.Add(dia);
        try
        {
            await db.SaveChangesAsync();
        }
        catch (DbUpdateException)
        {
            // Dois «Abrir Dia» ao mesmo tempo: os índices únicos (data e dia aberto) rejeitam o segundo.
            throw new ConflitoException("Já há um dia aberto.");
        }
        auditoria.Registar("caixa.dia-abrir", "DiaOperacao", dia.Id, new { Data = data.ToString("yyyy-MM-dd") });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return (await DtosAsync([dia.Id], default))[dia.Id];
    }

    /// <summary>
    /// Anula um dia aberto por engano (ex.: com a data do servidor adiantada): só um dia aberto, sem nenhum caixa, para nunca
    /// esconder vendas. O dia fica registado como «Anulado» (com quem, quando e porquê) e deixa de impedir a abertura das datas
    /// seguintes nem ocupa a sua data.
    /// </summary>
    public async Task<DiaOperacaoDto> AnularAsync(int id, AnularDia dados)
    {
        var utilizadorId = actual.Id ?? throw new RegraNegocioException("Sessão de utilizador inválida.");
        await using var transacao = await db.Database.BeginTransactionAsync();
        var dia = await db.DiasOperacao.FirstOrDefaultAsync(d => d.Id == id) ?? throw new NaoEncontradoException("Dia não encontrado.");
        if (dia.Estado != EstadoDia.Aberto)
            throw new RegraNegocioException("Só se anula um dia que ainda está aberto.");
        db.VerificarVersao(dia, dados.RowVersion);
        if (await db.SessoesCaixa.AnyAsync(s => s.DiaOperacaoId == dia.Id))
            throw new RegraNegocioException("Este dia já tem caixas abertos ou fechados: não se anula. Feche-o normalmente com «Fechar Dia».");
        var motivo = (dados.Motivo ?? "").Trim();
        if (motivo.Length < 3)
            throw new RegraNegocioException("Indique o motivo da anulação.");

        dia.Estado = EstadoDia.Anulado;
        dia.AnuladoEmUtc = relogio.GetUtcNow().UtcDateTime;
        dia.UtilizadorAnulacaoId = utilizadorId;
        dia.MotivoAnulacao = motivo;
        auditoria.Registar("caixa.dia-anular", "DiaOperacao", dia.Id, new { Data = dia.Data.ToString("yyyy-MM-dd"), Motivo = motivo });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return (await DtosAsync([dia.Id], default))[dia.Id];
    }

    /// <summary>Resumo do dia: o gravado no fecho, ou calculado agora (ponto de situação) se o dia está aberto.</summary>
    public async Task<ResumoDia> ResumoAsync(int id, CancellationToken ct)
    {
        var dia = await db.DiasOperacao.AsNoTracking().FirstOrDefaultAsync(d => d.Id == id, ct) ?? throw new NaoEncontradoException("Dia não encontrado.");
        if (dia.Estado == EstadoDia.Fechado && dia.Resumo is not null)
            return await VisivelAsync(JsonSerializer.Deserialize<ResumoDia>(dia.Resumo)!);
        return await VisivelAsync(await CalcularAsync(dia, ct));
    }

    /// <summary>Os produtos e as vendas por posto e por zona ficam gravados no fecho; só se mostram com as opções do fecho ligadas.</summary>
    private async Task<ResumoDia> VisivelAsync(ResumoDia r)
    {
        var produtos = await config.BoolAsync(ChavesConfiguracao.FechoDiaProdutos, padrao: true);
        return r with
        {
            MostrarProdutos = produtos,
            Categorias = produtos ? r.Categorias : [],
            PorPosto = await config.BoolAsync(ChavesConfiguracao.FechoPorPosto) ? r.PorPosto : null,
            PorZona = await config.BoolAsync(ChavesConfiguracao.FechoPorZona) ? r.PorZona : null,
        };
    }

    public async Task<ResumoDia> FecharAsync(int id, FecharDia dados)
    {
        await using var transacao = await db.Database.BeginTransactionAsync();
        var dia = await db.DiasOperacao.FirstOrDefaultAsync(d => d.Id == id) ?? throw new NaoEncontradoException("Dia não encontrado.");
        if (dia.Estado != EstadoDia.Aberto)
            throw new RegraNegocioException(dia.Estado == EstadoDia.Anulado ? "Este dia foi anulado." : "Este dia já está fechado.");
        db.VerificarVersao(dia, dados.RowVersion);

        var resumo = await CalcularAsync(dia, default);
        if (resumo.Pendencias.Count > 0)
            throw new RegraNegocioException("Não é possível fechar o dia. Resolva primeiro: " + string.Join("; ", resumo.Pendencias) + ".");
        var transitam = MesasQueTransitam(resumo, dados.MesasConfirmadas);

        dia.Estado = EstadoDia.Fechado;
        dia.FechadoEmUtc = relogio.GetUtcNow().UtcDateTime;
        dia.UtilizadorFechoId = actual.Id;
        dia.ObservacoesFecho = string.IsNullOrWhiteSpace(dados.Observacoes) ? null : dados.Observacoes.Trim();
        dia.Numero = await numeracao.ProximoAsync(SerieFechoDia);
        var nomes = await utilizadores.NomesAsync(actual.Id is int u ? [u] : []);
        resumo = resumo with
        {
            Numero = dia.Numero, Estado = EstadoDia.Fechado, FechadoEmUtc = dia.FechadoEmUtc,
            FechadoPor = actual.Id is int f ? nomes.GetValueOrDefault(f) : null, Observacoes = dia.ObservacoesFecho,
        };
        dia.Resumo = JsonSerializer.Serialize(resumo);
        auditoria.Registar("caixa.dia-fechar", "DiaOperacao", dia.Id, new
        {
            Data = dia.Data.ToString("yyyy-MM-dd"), dia.Numero, Caixas = resumo.Caixas.Count, resumo.Pedidos, resumo.VendasLiquidas, resumo.Diferenca, MesasTransitadas = transitam,
        });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await VisivelAsync(resumo);
    }

    /// <summary>
    /// Mesas que passam para o dia seguinte, para a auditoria. Recusa se alguma não foi confirmada por quem fecha (ex.: aberta noutro
    /// posto depois de a janela ter sido lida).
    /// </summary>
    private static IReadOnlyList<string>? MesasQueTransitam(ResumoDia resumo, IReadOnlyList<int>? confirmadas)
    {
        var mesas = (resumo.PedidosAbertos ?? []).Where(p => p.Confirmar).ToList();
        var porConfirmar = mesas.Where(p => confirmadas?.Contains(p.PedidoId) != true).ToList();
        if (porConfirmar.Count > 0)
            throw new RegraNegocioException("Confirme primeiro que estas mesas passam para o dia seguinte: " +
                string.Join("; ", porConfirmar.Select(p => $"{p.Local} (conta {p.Numero})")) + ".");
        return mesas.Count == 0 ? null : [.. mesas.Select(p => FormattableString.Invariant($"{p.Local}, conta {p.Numero}: {p.Total - p.Pago:0.00} por pagar"))];
    }

    // ---------- Cálculo ----------

    private async Task<ResumoDia> CalcularAsync(DiaOperacao dia, CancellationToken ct)
    {
        var sessoes = await db.SessoesCaixa.AsNoTracking().Where(s => s.DiaOperacaoId == dia.Id).OrderBy(s => s.AbertaEmUtc).ThenBy(s => s.Id)
            .Select(s => new { s.Id, Terminal = s.Terminal.Nome, s.UtilizadorAberturaId, s.AbertaEmUtc, s.FechadaEmUtc, s.Estado, s.FundoInicial })
            .ToListAsync(ct);
        var ids = sessoes.Select(s => s.Id).ToList();

        var pagamentos = await db.Pagamentos.AsNoTracking().Where(p => ids.Contains(p.SessaoCaixaId))
            .Select(p => new { p.SessaoCaixaId, p.PedidoId, p.MetodoPagamentoId, Metodo = p.MetodoPagamento.Nome, p.MetodoPagamento.Codigo, p.MetodoPagamento.Ordem, p.Valor, p.Estado,
                p.Gorjeta, Empregado = p.Pedido.Garcom != null ? p.Pedido.Garcom.Nome : null, Responsavel = p.Pedido.UtilizadorResponsavelId ?? p.UtilizadorId, PedidoEstado = p.Pedido.Estado })
            .ToListAsync(ct);
        var validos = pagamentos.Where(p => p.Estado == EstadoPagamento.Valido).ToList();
        var fecho = await db.FechoCaixaLinhas.AsNoTracking().Where(l => ids.Contains(l.SessaoCaixaId))
            .GroupBy(l => l.SessaoCaixaId)
            .Select(g => new { SessaoId = g.Key, Esperado = g.Sum(l => l.ValorEsperado), Contado = g.Sum(l => l.ValorContado), Diferenca = g.Sum(l => l.Diferenca) })
            .ToDictionaryAsync(x => x.SessaoId, ct);
        var movimentos = await db.MovimentosCaixa.AsNoTracking().Where(m => ids.Contains(m.SessaoCaixaId))
            .GroupBy(m => m.Tipo).Select(g => new { Tipo = g.Key, Quantidade = g.Count(), Valor = g.Sum(m => m.Valor) })
            .ToListAsync(ct);
        var pedidos = await db.Pedidos.AsNoTracking()
            .Where(p => p.SessaoCaixaId != null && ids.Contains(p.SessaoCaixaId.Value) && (p.Estado == EstadoPedido.Pago || p.Estado == EstadoPedido.Estornado))
            .Select(p => new { p.Estado, p.Subtotal, p.Desconto, p.TaxaEntrega, p.Impostos, p.Total, p.SessaoCaixaId,
                Zona = p.ZonaId != null ? db.Zonas.Where(z => z.Id == p.ZonaId).Select(z => z.Nome).FirstOrDefault() : null })
            .ToListAsync(ct);
        var pagos = pedidos.Where(p => p.Estado == EstadoPedido.Pago).ToList();
        var produtos = await db.PedidoItens.AsNoTracking()
            .Where(i => !i.Cancelado && i.Pedido.SessaoCaixaId != null && ids.Contains(i.Pedido.SessaoCaixaId.Value) && i.Pedido.Estado == EstadoPedido.Pago)
            .GroupBy(i => new { Categoria = i.Produto.Categoria.Nome, i.NomeProduto })
            .Select(g => new { g.Key.Categoria, g.Key.NomeProduto, Quantidade = g.Sum(i => i.Quantidade), Total = g.Sum(i => i.Total) })
            .ToListAsync(ct);
        var anulados = await db.PedidoItens.AsNoTracking()
            .Where(i => i.Cancelado && i.Pedido.SessaoCaixaId != null && ids.Contains(i.Pedido.SessaoCaixaId.Value))
            .GroupBy(_ => 1).Select(g => new { Quantidade = g.Count(), Total = g.Sum(i => i.Total) })
            .FirstOrDefaultAsync(ct);
        var abertos = await db.Pedidos.AsNoTracking().Where(p => p.Estado == EstadoPedido.Aberto).OrderBy(p => p.CriadoEmUtc)
            .Select(p => new { p.Id, p.Numero, p.Tipo, p.MesaId, Mesa = p.Mesa != null ? p.Mesa.Nome : null, p.UtilizadorResponsavelId, p.CriadoPorId, p.Total, p.TotalPago, p.CriadoEmUtc })
            .ToListAsync(ct);
        var emAberto = abertos.Count;
        // Mesas e pedidos sem mesa (take away, entregas) só transitam se a configuração de cada um o permitir.
        // No fecho em atraso não contam os pedidos abertos depois desse dia (as mesas de hoje não prendem um dia antigo).
        var semMesaTransita = await config.BoolAsync(ChavesConfiguracao.FecharDiaComContasAbertas, padrao: true);
        var mesaTransita = await config.BoolAsync(ChavesConfiguracao.FecharDiaComMesasAbertas);
        var fuso = await config.FusoAsync();
        var horaFim = await config.HoraFimDiaAsync();
        var doDia = abertos.Where(p => !dia.FechadoEmAtraso || ConfiguracoesSistema.DiaComercialDe(p.CriadoEmUtc, fuso, horaFim) <= dia.Data).ToList();
        var impedem = doDia.Where(p => p.MesaId is not null ? !mesaTransita : !semMesaTransita).Select(p => p.Id).ToHashSet();
        var aConfirmar = doDia.Where(p => p.MesaId is not null && mesaTransita).Select(p => p.Id).ToHashSet();

        var nomes = await utilizadores.NomesAsync(sessoes.Select(s => s.UtilizadorAberturaId).Append(dia.UtilizadorAberturaId)
            .Concat(abertos.Select(p => p.UtilizadorResponsavelId ?? p.CriadoPorId).OfType<int>())
            .Concat(dia.UtilizadorFechoId is int uf ? [uf] : [])
            .Concat(validos.Where(p => p.Gorjeta > 0 && p.Empregado is null).Select(p => p.Responsavel)).Distinct(), ct);

        HashSet<int> podeFechar = [];
        if (actual.TemPermissao(Seguranca.Permissoes.CaixaOperar))
            foreach (var s in sessoes.Where(s => s.Estado == EstadoSessaoCaixa.Aberta))
                if (await caixa.PodeOperarAsync(s.UtilizadorAberturaId))
                    podeFechar.Add(s.Id);

        var caixas = sessoes.Select(s =>
        {
            var f = fecho.GetValueOrDefault(s.Id);
            var aberta = s.Estado == EstadoSessaoCaixa.Aberta;
            var daSessao = validos.Where(p => p.SessaoCaixaId == s.Id).ToList();
            return new CaixaDoDia(s.Id, s.Terminal, nomes.GetValueOrDefault(s.UtilizadorAberturaId, "?"), s.AbertaEmUtc, s.FechadaEmUtc, aberta,
                daSessao.Select(p => p.PedidoId).Distinct().Count(), daSessao.Sum(p => p.Valor), s.FundoInicial,
                aberta ? null : f?.Esperado ?? 0m, aberta ? null : f?.Contado ?? 0m, aberta ? null : f?.Diferenca ?? 0m, podeFechar.Contains(s.Id));
        }).ToList();

        var metodos = validos.GroupBy(p => new { p.MetodoPagamentoId, p.Metodo, p.Ordem }).OrderBy(g => g.Key.Ordem)
            .Select(g => new MetodoDoDia(g.Key.Metodo, [.. sessoes.Select(s => g.Where(p => p.SessaoCaixaId == s.Id).Sum(p => p.Valor))], g.Sum(p => p.Valor)))
            .ToList();

        static bool Saida(TipoMovimentoCaixa t) => t != TipoMovimentoCaixa.Entrada;
        var porTipo = new[] { TipoMovimentoCaixa.Entrada, TipoMovimentoCaixa.Saida, TipoMovimentoCaixa.Despesa, TipoMovimentoCaixa.Reembolso }
            .Select(t => movimentos.FirstOrDefault(m => m.Tipo == t) is { } m ? new MovimentoDoDia(t, m.Quantidade, Saida(t) ? -m.Valor : m.Valor) : null)
            .OfType<MovimentoDoDia>().ToList();

        var categorias = produtos.GroupBy(p => p.Categoria).OrderByDescending(g => g.Sum(p => p.Total))
            .Select(g => new CategoriaDoDia(g.Key, g.Sum(p => p.Quantidade), g.Sum(p => p.Total),
                [.. g.OrderByDescending(p => p.Total).ThenBy(p => p.NomeProduto).Select(p => new ProdutoDoDia(p.NomeProduto, p.Quantidade, p.Total))]))
            .ToList();

        var listaAbertos = abertos.Select(p => new PedidoAbertoDoDia(p.Id, p.Numero, Impressao.ComposicaoImpressao.DescreverTipo(p.Tipo, p.Mesa),
            (p.UtilizadorResponsavelId ?? p.CriadoPorId) is int r ? nomes.GetValueOrDefault(r) : null, p.Total, p.TotalPago, impedem.Contains(p.Id), aConfirmar.Contains(p.Id))).ToList();
        var semDinheiro = new[] { Cartoes.ServicoCartoes.CodigoMetodo, Facturacao.ServicoDocumentos.CodigoFacturaCredito, Reservas.ServicoSinais.CodigoMetodo };
        var recebido = validos.Where(p => !semDinheiro.Contains(p.Codigo)).Sum(p => p.Valor);
        var sinais = await Reservas.ServicoSinais.ResumoAsync(db, ids, ct);
        // Gorjetas: as dos pedidos estornados foram devolvidas ao cliente (no reembolso) e não contam.
        var comGorjeta = validos.Where(p => p.Gorjeta > 0 && p.PedidoEstado != EstadoPedido.Estornado).ToList();
        var gorjetas = comGorjeta.Sum(p => p.Gorjeta);
        var estornos = pedidos.Where(p => p.Estado == EstadoPedido.Estornado).ToList();
        var anuladosPag = pagamentos.Where(p => p.Estado == EstadoPagamento.Anulado).ToList();
        var liquidas = pagos.Sum(p => p.Total);
        // Consumo interno do dia comercial (não pertence a nenhum caixa).
        var (inicioDia, fimDia) = await config.IntervaloUtcAsync(dia.Data, dia.Data);
        var consumos = await db.Pedidos.AsNoTracking()
            .Where(p => p.Estado == EstadoPedido.ConsumoInterno && p.FechadoEmUtc >= inicioDia && p.FechadoEmUtc < fimDia)
            .Select(p => new { Tipo = p.TipoConsumo!.Value, p.Total, Custo = p.CustoConsumo ?? 0m })
            .ToListAsync(ct);
        var consumoInterno = consumos.Count == 0 ? null : new ConsumoInternoDia(consumos.Count, consumos.Sum(c => c.Total), consumos.Sum(c => c.Custo),
            [.. consumos.GroupBy(c => c.Tipo).Select(g => new Relatorios.LinhaConsumo(Vendas.ServicoConsumoInterno.Descrever(g.Key), g.Count(), g.Sum(c => c.Total), g.Sum(c => c.Custo)))
                .OrderByDescending(l => l.Valor)]);

        return new ResumoDia(
            dia.Id, dia.Numero, dia.Data, dia.Estado, nomes.GetValueOrDefault(dia.UtilizadorAberturaId, "?"), dia.AbertoEmUtc,
            dia.UtilizadorFechoId is int fp ? nomes.GetValueOrDefault(fp) : null, dia.FechadoEmUtc, dia.ObservacoesFecho,
            pagos.Count, pagos.Sum(p => p.Subtotal), pagos.Sum(p => p.Desconto), pagos.Sum(p => p.TaxaEntrega), liquidas, pagos.Sum(p => p.Impostos),
            pagos.Count == 0 ? 0m : decimal.Round(liquidas / pagos.Count, 2, MidpointRounding.AwayFromZero),
            recebido,
            recebido + gorjetas + porTipo.Where(m => m.Valor > 0).Sum(m => m.Valor),
            porTipo.Where(m => m.Valor < 0).Sum(m => m.Valor),
            caixas.Count == 0 || caixas.Any(c => c.Aberta) ? null : caixas.Sum(c => c.Diferenca ?? 0m),
            caixas, metodos, porTipo, categorias,
            new ControloDia(pagos.Count(p => p.Desconto > 0), pagos.Sum(p => p.Desconto), anulados?.Quantidade ?? 0, anulados?.Total ?? 0m,
                estornos.Count, estornos.Sum(p => p.Total), anuladosPag.Count, anuladosPag.Sum(p => p.Valor), emAberto),
            // As contas primeiro: recebem-se antes de fechar os caixas.
            [.. listaAbertos.Where(p => impedem.Contains(p.PedidoId))
                    .Select(p => $"conta {p.Numero} ({p.Local}{(p.Responsavel is null ? "" : $", {p.Responsavel}")}) ainda aberta: {p.Total - p.Pago:N2} por pagar"),
                .. caixas.Where(c => c.Aberta).Select(c => $"caixa {c.Terminal} de {c.Operador} (sessão n.º {c.SessaoId}) ainda aberto")],
            listaAbertos,
            Relatorios.ServicoRelatorios.PorGrupo(pagos.Select(p => (sessoes.FirstOrDefault(s => s.Id == p.SessaoCaixaId)?.Terminal ?? Relatorios.ServicoRelatorios.SemPosto, p.Total))),
            Relatorios.ServicoRelatorios.PorGrupo(pagos.Select(p => (p.Zona ?? Relatorios.ServicoRelatorios.SemZona, p.Total))),
            gorjetas,
            Relatorios.ServicoRelatorios.PorGrupo(comGorjeta.Select(p => (p.Empregado ?? nomes.GetValueOrDefault(p.Responsavel, "?"), p.Gorjeta))),
            consumoInterno) with { FechadoEmAtraso = dia.FechadoEmAtraso, FechosAnteriores = await FechosAnterioresAsync(dia.Id, ct), Sinais = sinais };
    }

    /// <summary>Dia comercial em curso (com a hora de fim do dia: às 03:00 com o fim às 06:00 ainda é o dia anterior).</summary>
    private Task<DateOnly> HojeAsync() => config.DiaComercialAsync(relogio);

    private async Task<Dictionary<int, DiaOperacaoDto>> DtosAsync(IReadOnlyList<int> ids, CancellationToken ct)
    {
        var lista = ids.Where(i => i != 0).Distinct().ToList();
        var dias = await db.DiasOperacao.AsNoTracking().Where(d => lista.Contains(d.Id))
            .Select(d => new
            {
                d.Id, d.Data, d.Estado, d.Numero, d.UtilizadorAberturaId, d.AbertoEmUtc, d.UtilizadorFechoId, d.FechadoEmUtc, d.RowVersion,
                Caixas = d.Sessoes.Count, Abertos = d.Sessoes.Count(s => s.Estado == EstadoSessaoCaixa.Aberta),
                d.UtilizadorAnulacaoId, d.AnuladoEmUtc, d.MotivoAnulacao, d.FechadoEmAtraso, d.Reaberturas, d.UtilizadorReaberturaId, d.ReabertoEmUtc, d.MotivoReabertura,
            })
            .ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(dias.Select(d => d.UtilizadorAberturaId)
            .Concat(dias.Where(d => d.UtilizadorFechoId != null).Select(d => d.UtilizadorFechoId!.Value))
            .Concat(dias.Where(d => d.UtilizadorAnulacaoId != null).Select(d => d.UtilizadorAnulacaoId!.Value))
            .Concat(dias.Where(d => d.UtilizadorReaberturaId != null).Select(d => d.UtilizadorReaberturaId!.Value)).Distinct(), ct);
        return dias.ToDictionary(d => d.Id, d => new DiaOperacaoDto(d.Id, d.Data, d.Estado, d.Numero, nomes.GetValueOrDefault(d.UtilizadorAberturaId, "?"),
            d.AbertoEmUtc, d.UtilizadorFechoId is int f ? nomes.GetValueOrDefault(f) : null, d.FechadoEmUtc, d.Caixas, d.Abertos, d.RowVersion,
            d.UtilizadorAnulacaoId is int a ? nomes.GetValueOrDefault(a) : null, d.AnuladoEmUtc, d.MotivoAnulacao,
            d.FechadoEmAtraso, d.Reaberturas, d.UtilizadorReaberturaId is int r ? nomes.GetValueOrDefault(r) : null, d.ReabertoEmUtc, d.MotivoReabertura));
    }
}
