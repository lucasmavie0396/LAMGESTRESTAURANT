using System.ComponentModel.DataAnnotations;
using System.Globalization;
using System.Text;
using LAMGestRestaurant.Application.Caixa;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Caixa;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Sistema;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Sistema;

public record ConfiguracaoDto(string Chave, string Valor, string? Descricao);

/// <summary>Configurações sem segredos, usadas por qualquer terminal (nome, moeda, fuso, logótipo para impressão pelo navegador).</summary>
public record ConfiguracoesPublicas(string NomeEstabelecimento, string Moeda, string SimboloMoeda, string FusoHorario, string? Logotipo,
    OpcoesPos? Pos = null, bool Logotipo80mm = true, IReadOnlyDictionary<string, int>? Copias = null,
    /// <summary>Endereço do servidor para os tablets fora do restaurante (VPN); null = só rede local.</summary>
    string? EnderecoExterno = null,
    /// <summary>Hora (0 a 8) a que termina o dia comercial (os relatórios contam os dias desta hora à mesma hora do dia seguinte).</summary>
    int FimDiaComercial = 0,
    /// <summary>Tabela de preço do botão «Retalho» do balcão (null = sem botão).</summary>
    int? TabelaRetalhoId = null,
    /// <summary>Impressora e papel escolhidos para cada documento (conta, factura, fecho…), para as janelas de impressão e a impressão pelo navegador.</summary>
    IReadOnlyDictionary<string, DestinoConfigurado>? Destinos = null,
    /// <summary>O ecrã de pagamento pergunta se o troco é gorjeta e aceita gorjetas nos outros métodos.</summary>
    bool Gorjetas = false,
    /// <summary>Margens esquerda/direita (mm) da impressão pelo navegador; null = as do sistema.</summary>
    decimal? MargemEsquerdaNavegador = null,
    decimal? MargemDireitaNavegador = null,
    /// <summary>Há pelo menos uma zona de serviços activa: mostra a agenda de marcações no menu.</summary>
    bool Marcacoes = false);

/// <summary>Impressora (null = automática: a de caixa do terminal) e papel (58, 80, 210; null = o da impressora) de um documento.</summary>
public record DestinoConfigurado(int? ImpressoraId, int? Papel);

/// <summary>Botões activos no ecrã POS e leitura de código de barras.</summary>
/// <summary>
/// <see cref="MostrarStock"/>: stock nos botões dos produtos. <see cref="Sugestoes"/>: comentários rápidos dos produtos.
/// <see cref="EnviarAoSair"/>: enviar para a cozinha/bar o que está por enviar ao sair do pedido.
/// </summary>
/// <summary><see cref="NomeClienteMesa"/>: «nao», «opcional» ou «obrigatorio» (nome do cliente ao abrir uma mesa).</summary>
public record OpcoesPos(bool Mesa, bool TakeAway, bool Delivery, bool Balcao, bool CodigoBarras, bool MostrarStock = false, IReadOnlyList<string>? Sugestoes = null,
    bool EnviarAoSair = true, string NomeClienteMesa = "nao");

public record GuardarMetodoPagamento(
    [Required(ErrorMessage = "Indique o nome.")][StringLength(100, ErrorMessage = "O nome não pode exceder 100 caracteres.")] string Nome,
    bool PermiteTroco,
    bool ExigeReferencia,
    bool ContaNaGaveta,
    [Range(0, 999, ErrorMessage = "A ordem deve estar entre 0 e 999.")] int Ordem);

public record GuardarTaxa(
    [Required(ErrorMessage = "Indique o nome.")][StringLength(200)] string Nome,
    [Range(typeof(decimal), "0", "100", ParseLimitsInInvariantCulture = true, ConvertValueInInvariantCulture = true,
        ErrorMessage = "A percentagem deve estar entre 0 e 100.")] decimal Percentagem);

/// <summary>
/// Configurações do sistema. Só são aceites as chaves conhecidas, cada uma validada pelo seu tipo; as alterações
/// ficam auditadas (valor anterior e novo). Taxas de imposto alteradas só afectam vendas futuras (os itens
/// vendidos guardam a taxa aplicada).
/// </summary>
public class ServicoConfiguracoes(IAppDbContext db, IAuditoria auditoria, TimeProvider relogio, IUtilizadorActual actual)
{
    private static readonly Dictionary<string, Func<string, string?>> Validadores = CriarValidadores();

    private static Dictionary<string, Func<string, string?>> CriarValidadores()
    {
        var validadores = ValidadoresBase();
        foreach (var chave in new[] { ChavesConfiguracao.FechoImprimeProdutos, ChavesConfiguracao.FechoDiaProdutos, ChavesConfiguracao.FechoContagemCega, ChavesConfiguracao.FechoAutomatico, ChavesConfiguracao.ExigirDiaAberto, ChavesConfiguracao.FecharDiaComContasAbertas, ChavesConfiguracao.FecharDiaComMesasAbertas, ChavesConfiguracao.SessaoPorPosto, ChavesConfiguracao.FechoPorPosto, ChavesConfiguracao.FechoPorZona, ChavesConfiguracao.Logotipo80mm, ChavesConfiguracao.ContaDadosFactura, ChavesConfiguracao.PublicidadeProvedor, ChavesConfiguracao.PosCodigoBarras, ChavesConfiguracao.PosMostrarStock, ChavesConfiguracao.PosEnviarAoSair, ChavesConfiguracao.BalancaEtiquetas, ChavesConfiguracao.QrConta, ChavesConfiguracao.QrVendaDinheiro, ChavesConfiguracao.QrFactura, ChavesConfiguracao.RedeTabletsPorRouter }.Concat(ChavesConfiguracao.ModosPos))
            validadores[chave] = v => v is "true" or "false" ? null : "Use true ou false.";
        validadores[ChavesConfiguracao.EtiquetaLargura] = v => Decimal(v, Impressao.ServicoEtiquetas.LarguraMinima) && Impressao.ServicoEtiquetas.Mm(v) <= Impressao.ServicoEtiquetas.LarguraMaxima
            ? null : "A largura da etiqueta é de 20 a 150 mm.";
        validadores[ChavesConfiguracao.EtiquetaAltura] = v => Decimal(v, Impressao.ServicoEtiquetas.AlturaMinima) && Impressao.ServicoEtiquetas.Mm(v) <= Impressao.ServicoEtiquetas.AlturaMaxima
            ? null : "A altura da etiqueta é de 10 a 150 mm.";
        validadores[ChavesConfiguracao.EtiquetaCampos] = Impressao.ServicoEtiquetas.ValidarCampos;
        validadores[ChavesConfiguracao.EnderecoExternoTablets] = ValidarEnderecoExterno;
        validadores[ChavesConfiguracao.RedeTablets] = v => v.Length == 0 || Caixa.RedeLocal.LerRede(v) is not null
            ? null : "Rede dos tablets inválida: escolha uma das redes do servidor ou indique uma rede local (ex.: 192.168.50.0/24).";
        validadores[ChavesConfiguracao.LojaCor] = v => System.Text.RegularExpressions.Regex.IsMatch(v, "^#[0-9a-fA-F]{6}$") ? null : "Cor inválida (use #rrggbb).";
        validadores[ChavesConfiguracao.ReservaCondicoes] = v => Texto(v, 1000);
        validadores[ChavesConfiguracao.PosNomeClienteMesa] = v => ChavesConfiguracao.ModosNomeClienteMesa.Contains(v) ? null : "Use nao, opcional ou obrigatorio.";
        validadores[ChavesConfiguracao.PosSugestoesComentario] = v => Texto(v, 1000) ?? (Sugestoes(v).Any(s => s.Length > 60) ? "Cada sugestão tem no máximo 60 caracteres." : null);
        validadores[ChavesConfiguracao.BalancaPrefixos] = v => Caixa.FormatoEtiquetaBalanca.LerPrefixos(v) is null
            ? "Prefixos de 1 ou 2 algarismos começados por 2, separados por vírgulas (ex.: 2 ou 21,28)." : null;
        validadores[ChavesConfiguracao.BalancaDigitosCodigo] = v => v is "4" or "5" or "6" ? null : "O código do produto na etiqueta tem 4, 5 ou 6 algarismos.";
        validadores[ChavesConfiguracao.BalancaConteudo] = v => v is "peso" or "preco" ? null : "Use peso ou preco.";
        validadores[ChavesConfiguracao.BalancaDecimaisPreco] = v => v is "0" or "1" or "2" ? null : "Casas decimais do preço: 0, 1 ou 2.";
        foreach (var chave in ChavesConfiguracao.Copias)
            validadores[chave] = v => int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var n) && n is >= 1 and <= 10 ? null : "O número de cópias é de 1 a 10.";
        foreach (var documento in ChavesConfiguracao.DocumentosComDestino)
        {
            validadores[ChavesConfiguracao.PrefixoImpressora + documento] = v => v.Length == 0 || int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var id) && id > 0
                ? null : "Escolha a impressora (ou Automática).";
            validadores[ChavesConfiguracao.PrefixoPapel + documento] = v => v is "" or "58" or "80" or "210" ? null : "O papel é de 58 mm, 80 mm ou A4.";
        }
        foreach (var qr in new[] { ChavesConfiguracao.QrMpesa, ChavesConfiguracao.QrEmola })
            validadores[qr] = v => v.Length > 300 ? "O QR code tem no máximo 300 caracteres: carregue o QR de pagamento do M-Pesa ou do e-Mola."
                : v.Any(char.IsControl) ? "O conteúdo do QR code tem caracteres inválidos." : null;
        validadores[ChavesConfiguracao.QrTamanho] = v => int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var mm)
            && mm >= Impressao.DocumentoImpressao.LadoQrMinimo && mm <= Impressao.DocumentoImpressao.LadoQrMaximo
            ? null : $"O tamanho dos QR codes é de {(int)Impressao.DocumentoImpressao.LadoQrMinimo} a {(int)Impressao.DocumentoImpressao.LadoQrMaximo} mm.";
        foreach (var margem in new[] { ChavesConfiguracao.NavegadorMargemEsquerda, ChavesConfiguracao.NavegadorMargemDireita })
            validadores[margem] = v => v.Length == 0 || MargemNavegador(v) is not null ? null
                : $"A margem é de 0 a {Domain.Sistema.Impressora.MargemMaximaMm} mm (ex.: 1.5).";
        foreach (var legenda in new[] { ChavesConfiguracao.QrMpesaLegenda, ChavesConfiguracao.QrEmolaLegenda })
            validadores[legenda] = v => Texto(v, 60);
        return validadores;
    }

    private static Dictionary<string, Func<string, string?>> ValidadoresBase() => new()
    {
        [ChavesConfiguracao.NomeEstabelecimento] = v => Texto(v, 200),
        [ChavesConfiguracao.Endereco] = v => Texto(v, 1000),
        [ChavesConfiguracao.Telefone] = v => Texto(v, 200),
        [ChavesConfiguracao.Nuit] = v => v.Length == 0 || (v.Length == 9 && v.All(char.IsDigit)) ? null : "O NUIT tem 9 algarismos.",
        [ChavesConfiguracao.LogotipoUrl] = v => v.Length == 0 || EnderecoImagem.TentarId(v, out _) ? null : "Logótipo inválido: carregue a imagem nas configurações.",
        [ChavesConfiguracao.FundoEntrada] = v => v.Length == 0 || EnderecoImagem.TentarId(v, out _) ? null : "Foto de fundo inválida: carregue a imagem nas configurações.",
        [ChavesConfiguracao.Moeda] = v => v.Length == 3 && v.All(char.IsLetter) ? null : "Código de moeda ISO com 3 letras (ex.: MZN).",
        [ChavesConfiguracao.SimboloMoeda] = v => v.Length is >= 1 and <= 5 ? null : "Símbolo com 1 a 5 caracteres.",
        [ChavesConfiguracao.FusoHorario] = v => FusoValido(v) ? null : "Fuso horário desconhecido (ex.: Africa/Maputo).",
        [ChavesConfiguracao.PosTabelaRetalho] = v => v.Length == 0 || int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out _) ? null : "Escolha a tabela de preço do retalho.",
        [ChavesConfiguracao.FimDiaComercial] = v => int.TryParse(v, NumberStyles.None, CultureInfo.InvariantCulture, out var h) && h is >= 0 and <= 8 ? null : "O dia comercial termina entre as 0 e as 8 horas.",
        [ChavesConfiguracao.TaxaEntregaPadrao] = v => Decimal(v, 0) ? null : "Taxa de entrega inválida (use ponto decimal, zero ou positiva).",
        [ChavesConfiguracao.PermitirStockNegativo] = v => v is "true" or "false" ? null : "Use true ou false.",
        [ChavesConfiguracao.FidelizacaoActiva] = v => v is "true" or "false" ? null : "Use true ou false.",
        [ChavesConfiguracao.PontosPorMoeda] = v => Decimal(v, 0.01m) ? null : "O valor por ponto tem de ser positivo.",
        [ChavesConfiguracao.RodapeRecibo] = v => Texto(v, 1000),
        [ChavesConfiguracao.VisorBoasVindas] = v => Texto(v, 100),
        [ChavesConfiguracao.VisorAgradecimento] = v => Texto(v, 100),
        [ChavesConfiguracao.ImprimirReciboAoPagar] = v => v is "true" or "false" ? null : "Use true ou false.",
        [ChavesConfiguracao.Gorjetas] = v => v is "true" or "false" ? null : "Use true ou false.",
        [ChavesConfiguracao.ConsumoLimiteFuncionarioDia] = v => Decimal(v, 0) ? null : "Limite inválido (use ponto decimal; 0 = sem limite).",
        [ChavesConfiguracao.MotivoIsencao] = v => v.Length is >= 3 and <= 300 ? null : "Indique o motivo da isenção (3 a 300 caracteres).",
        [ChavesConfiguracao.PrazoFacturaDias] = v => int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var d) && d is >= 0 and <= 365 ? null : "Prazo entre 0 e 365 dias.",
        [ChavesConfiguracao.ValidadeCotacaoDias] = v => int.TryParse(v, System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out var d) && d is >= 1 and <= 365 ? null : "Validade entre 1 e 365 dias.",
    };

    public async Task<IReadOnlyList<ConfiguracaoDto>> ListarAsync(CancellationToken ct) =>
        await db.Configuracoes.AsNoTracking().OrderBy(c => c.Chave).Select(c => new ConfiguracaoDto(c.Chave, c.Valor, c.Descricao)).ToListAsync(ct);

    /// <summary>Id da foto de fundo do ecrã de entrada (null = sem foto). Lido sem sessão: só esta imagem é servida assim.</summary>
    public async Task<Guid?> FundoEntradaAsync(CancellationToken ct)
    {
        var valor = await db.Configuracoes.AsNoTracking().Where(c => c.Chave == ChavesConfiguracao.FundoEntrada).Select(c => c.Valor).FirstOrDefaultAsync(ct);
        return EnderecoImagem.TentarId(valor, out var id) ? id : null;
    }

    public async Task<ConfiguracoesPublicas> PublicasAsync(CancellationToken ct)
    {
        var mapa = await db.Configuracoes.AsNoTracking().ToDictionaryAsync(c => c.Chave, c => c.Valor, ct);
        string Ler(string k, string p) => mapa.TryGetValue(k, out var v) && !string.IsNullOrWhiteSpace(v) ? v : p;
        bool Sim(string k) => !bool.TryParse(Ler(k, ""), out var v) || v;
        return new ConfiguracoesPublicas(Ler(ChavesConfiguracao.NomeEstabelecimento, "LAMGest Restaurant"), Ler(ChavesConfiguracao.Moeda, "MZN"),
            Ler(ChavesConfiguracao.SimboloMoeda, "MT"), Ler(ChavesConfiguracao.FusoHorario, "Africa/Maputo"),
            EnderecoImagem.TentarId(Ler(ChavesConfiguracao.LogotipoUrl, ""), out _) ? Ler(ChavesConfiguracao.LogotipoUrl, "") : null,
            new OpcoesPos(Sim(ChavesConfiguracao.PosMesa), Sim(ChavesConfiguracao.PosTakeAway), Sim(ChavesConfiguracao.PosDelivery), Sim(ChavesConfiguracao.PosBalcao), Sim(ChavesConfiguracao.PosCodigoBarras),
                Ler(ChavesConfiguracao.PosMostrarStock, "false") == "true", Sugestoes(mapa.GetValueOrDefault(ChavesConfiguracao.PosSugestoesComentario) ?? ""),
                Sim(ChavesConfiguracao.PosEnviarAoSair), Ler(ChavesConfiguracao.PosNomeClienteMesa, "nao")),
            Sim(ChavesConfiguracao.Logotipo80mm),
            ChavesConfiguracao.Copias.ToDictionary(k => k[ChavesConfiguracao.PrefixoCopias.Length..],
                k => int.TryParse(Ler(k, "1"), NumberStyles.None, CultureInfo.InvariantCulture, out var n) ? Math.Clamp(n, 1, 10) : 1),
            Ler(ChavesConfiguracao.EnderecoExternoTablets, "") is { Length: > 0 } externo ? externo : null,
            int.TryParse(Ler(ChavesConfiguracao.FimDiaComercial, "0"), NumberStyles.None, CultureInfo.InvariantCulture, out var fim) ? Math.Clamp(fim, 0, 8) : 0,
            int.TryParse(Ler(ChavesConfiguracao.PosTabelaRetalho, ""), NumberStyles.None, CultureInfo.InvariantCulture, out var retalho) ? retalho : null,
            ChavesConfiguracao.DocumentosComDestino.ToDictionary(d => d, d => new DestinoConfigurado(
                int.TryParse(Ler(ChavesConfiguracao.PrefixoImpressora + d, ""), NumberStyles.None, CultureInfo.InvariantCulture, out var impressora) ? impressora : null,
                Impressao.ServicoImpressao.Papel(Ler(ChavesConfiguracao.PrefixoPapel + d, "")))),
            Ler(ChavesConfiguracao.Gorjetas, "false") == "true",
            MargemNavegador(Ler(ChavesConfiguracao.NavegadorMargemEsquerda, "")), MargemNavegador(Ler(ChavesConfiguracao.NavegadorMargemDireita, "")),
            await db.Zonas.AnyAsync(z => z.Activo && !z.Retirada && z.Tipo == Domain.Comum.TipoZona.Servicos, ct));
    }

    /// <summary>Margem da impressão pelo navegador (mm, ponto ou vírgula decimal); null se vazia ou fora de 0 a 20.</summary>
    private static decimal? MargemNavegador(string texto) =>
        decimal.TryParse(texto.Trim().Replace(',', '.'), ConfiguracoesSistema.EstiloDecimal, CultureInfo.InvariantCulture, out var v)
            && v >= 0 && v <= Domain.Sistema.Impressora.MargemMaximaMm ? Math.Round(v, 1, MidpointRounding.AwayFromZero) : null;

    public async Task<IReadOnlyList<ConfiguracaoDto>> GuardarAsync(IReadOnlyDictionary<string, string> valores)
    {
        var erros = new List<string>();
        foreach (var (chave, valor) in valores)
        {
            if (!Validadores.TryGetValue(chave, out var validar)) erros.Add($"Configuração desconhecida: {chave}.");
            else if (validar((valor ?? "").Trim()) is string erro) erros.Add($"{chave}: {erro}");
        }
        if (erros.Count > 0) throw new RegraNegocioException(string.Join(" ", erros));
        // O NUIT vem da licença: mudá-lo deixaria o sistema sem licença válida.
        if (valores.TryGetValue(ChavesConfiguracao.Nuit, out var novoNuit)
            && await db.Licencas.OrderByDescending(l => l.ActivadaEmUtc).ThenByDescending(l => l.Id).Select(l => l.Nuit).FirstOrDefaultAsync() is { } licenciado
            && (novoNuit ?? "").Trim() != licenciado)
            throw new RegraNegocioException($"O NUIT é o da licença ({licenciado}). Para o mudar, active uma licença emitida para o novo NUIT.");

        var existentes = await db.Configuracoes.ToDictionaryAsync(c => c.Chave);
        // O POS tem de ficar com pelo menos uma forma de vender.
        if (ChavesConfiguracao.ModosPos.Any(valores.ContainsKey)
            && ChavesConfiguracao.ModosPos.All(k => (valores.TryGetValue(k, out var novo) ? novo?.Trim() : existentes.GetValueOrDefault(k)?.Valor) == "false"))
            throw new RegraNegocioException("Deixe pelo menos um botão activo no POS (Mesa, Take Away, Delivery ou Balcão).");
        await ValidarDestinosAsync(valores, existentes);
        // Mudar entre «caixa por operador» e «caixa por posto» com caixas abertos misturaria as duas regras.
        if (valores.TryGetValue(ChavesConfiguracao.SessaoPorPosto, out var porPosto)
            && (porPosto ?? "").Trim() != (existentes.GetValueOrDefault(ChavesConfiguracao.SessaoPorPosto)?.Valor ?? "false")
            && await db.SessoesCaixa.AnyAsync(s => s.Estado == Domain.Comum.EstadoSessaoCaixa.Aberta))
            throw new RegraNegocioException("Feche todos os caixas antes de mudar entre caixa por operador e caixa por posto.");
        var alteracoes = new List<object>();
        var agora = relogio.GetUtcNow().UtcDateTime;
        foreach (var (chave, valorBruto) in valores)
        {
            var valor = (valorBruto ?? "").Trim();
            if (!existentes.TryGetValue(chave, out var c))
                c = db.Configuracoes.Add(new Configuracao { Chave = chave }).Entity;
            if (c.Valor == valor) continue;
            alteracoes.Add(new { chave, Anterior = c.Valor, Novo = valor });
            c.Valor = valor;
            c.AlteradoEmUtc = agora;
            c.AlteradoPorId = actual.Id;
        }
        if (alteracoes.Count > 0)
        {
            auditoria.Registar("configuracoes.alterar", "Configuracao", null, alteracoes);
            await db.SaveChangesAsync();
        }
        return await ListarAsync(default);
    }

    public async Task<TaxaImposto> GuardarTaxaAsync(int? id, GuardarTaxa dados)
    {
        var nome = dados.Nome.Trim();
        if (await db.TaxasImposto.AnyAsync(t => t.Id != id && t.Nome == nome))
            throw new ConflitoException("Já existe uma taxa com este nome.");
        var taxa = id is int e ? await db.TaxasImposto.FindAsync(e) ?? throw new NaoEncontradoException("Taxa não encontrada.") : db.TaxasImposto.Add(new TaxaImposto()).Entity;
        var anterior = taxa.Percentagem;
        taxa.Nome = nome;
        taxa.Percentagem = dados.Percentagem;
        await db.SaveChangesAsync();
        auditoria.Registar(id is null ? "taxa.criar" : "taxa.editar", "TaxaImposto", taxa.Id, new { nome, Anterior = id is null ? (decimal?)null : anterior, Nova = dados.Percentagem });
        await db.SaveChangesAsync();
        return taxa;
    }

    public async Task DefinirTaxaActivaAsync(int id, bool activa)
    {
        var taxa = await db.TaxasImposto.FindAsync(id) ?? throw new NaoEncontradoException("Taxa não encontrada.");
        if (!activa && await db.Produtos.AnyAsync(p => p.TaxaImpostoId == id && p.Activo))
            throw new RegraNegocioException("Há produtos activos com esta taxa. Altere-os primeiro.");
        taxa.Activo = activa;
        auditoria.Registar(activa ? "taxa.activar" : "taxa.desactivar", "TaxaImposto", id, null);
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Cria ou edita um modo de pagamento. O código (usado nos relatórios e na auditoria) é gerado a partir do nome na criação
    /// e não muda depois. Modos de pagamento nunca são eliminados: desactivam-se (mantêm o histórico de pagamentos).
    /// </summary>
    public async Task<MetodoPagamentoDto> GuardarMetodoAsync(int? id, GuardarMetodoPagamento dados)
    {
        var nome = dados.Nome.Trim();
        if (dados.PermiteTroco && !dados.ContaNaGaveta)
            throw new RegraNegocioException("Só um modo de pagamento que conta na gaveta (dinheiro físico) pode dar troco.");
        if (await db.MetodosPagamento.AnyAsync(m => m.Id != id && m.Nome == nome))
            throw new ConflitoException("Já existe um modo de pagamento com este nome.");

        var metodo = id is int e
            ? await db.MetodosPagamento.FindAsync(e) ?? throw new NaoEncontradoException("Modo de pagamento não encontrado.")
            : db.MetodosPagamento.Add(new MetodoPagamento { Codigo = await CodigoLivreAsync(nome) }).Entity;
        var anterior = id is null ? null : new { metodo.Nome, metodo.PermiteTroco, metodo.ExigeReferencia, metodo.ContaNaGaveta, metodo.Ordem };
        metodo.Nome = nome;
        metodo.PermiteTroco = dados.PermiteTroco;
        metodo.ExigeReferencia = dados.ExigeReferencia;
        metodo.ContaNaGaveta = dados.ContaNaGaveta;
        metodo.Ordem = dados.Ordem;
        await using var transacao = await db.Database.BeginTransactionAsync();
        await db.SaveChangesAsync();
        auditoria.Registar(id is null ? "metodo-pagamento.criar" : "metodo-pagamento.editar", "MetodoPagamento", metodo.Id,
            new { metodo.Codigo, Anterior = anterior, Novo = dados });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return new MetodoPagamentoDto(metodo.Id, metodo.Codigo, metodo.Nome, metodo.PermiteTroco, metodo.ExigeReferencia, metodo.ContaNaGaveta, metodo.Activo, metodo.Ordem);
    }

    /// <summary>Código em maiúsculas sem acentos nem espaços (ex.: «Cartão VISA» → CARTAOVISA), único.</summary>
    private async Task<string> CodigoLivreAsync(string nome)
    {
        var semAcentos = new string(nome.Normalize(NormalizationForm.FormD)
            .Where(c => CharUnicodeInfo.GetUnicodeCategory(c) != UnicodeCategory.NonSpacingMark && char.IsAsciiLetterOrDigit(c))
            .ToArray()).ToUpperInvariant();
        var baseCodigo = semAcentos.Length == 0 ? "METODO" : semAcentos[..Math.Min(semAcentos.Length, 20)];
        var codigo = baseCodigo;
        for (var n = 2; await db.MetodosPagamento.AnyAsync(m => m.Codigo == codigo); n++)
            codigo = $"{baseCodigo[..Math.Min(baseCodigo.Length, 17)]}{n}";
        return codigo;
    }

    public async Task DefinirMetodoActivoAsync(int id, bool activo)
    {
        var metodo = await db.MetodosPagamento.FindAsync(id) ?? throw new NaoEncontradoException("Método não encontrado.");
        if (!activo && !await db.MetodosPagamento.AnyAsync(m => m.Id != id && m.Activo))
            throw new RegraNegocioException("Tem de existir pelo menos um método de pagamento activo.");
        metodo.Activo = activo;
        auditoria.Registar(activo ? "metodo-pagamento.activar" : "metodo-pagamento.desactivar", "MetodoPagamento", id, new { metodo.Codigo });
        await db.SaveChangesAsync();
    }

    /// <summary>
    /// Impressora e papel por documento: a impressora tem de existir, estar activa e não ser de etiquetas; e tem de aceitar o papel
    /// (A4 só numa impressora A4 ou em PDF; 80 mm não numa de 58 mm).
    /// </summary>
    private async Task ValidarDestinosAsync(IReadOnlyDictionary<string, string> valores, Dictionary<string, Configuracao> existentes)
    {
        string Valor(string chave) => (valores.TryGetValue(chave, out var novo) ? novo : existentes.GetValueOrDefault(chave)?.Valor)?.Trim() ?? "";
        foreach (var documento in ChavesConfiguracao.DocumentosComDestino)
        {
            var (chaveImpressora, chavePapel) = (ChavesConfiguracao.PrefixoImpressora + documento, ChavesConfiguracao.PrefixoPapel + documento);
            if (!valores.ContainsKey(chaveImpressora) && !valores.ContainsKey(chavePapel)
                || !int.TryParse(Valor(chaveImpressora), NumberStyles.None, CultureInfo.InvariantCulture, out var id))
                continue;
            var impressora = await db.Impressoras.AsNoTracking().FirstOrDefaultAsync(i => i.Id == id && i.Activo && i.Funcao != Domain.Comum.FuncaoImpressora.Etiquetas)
                ?? throw new RegraNegocioException($"{chaveImpressora}: a impressora escolhida não existe, está inactiva ou é de etiquetas.");
            var papel = Impressao.ServicoImpressao.Papel(Valor(chavePapel));
            if (papel is int largura && !impressora.Aceita(largura))
                throw new RegraNegocioException($"{chavePapel}: a impressora «{impressora.Nome}» ({NomePapel(impressora.LarguraPapelMm)}) não imprime em {NomePapel(largura)}.");
        }
    }

    private static string NomePapel(int mm) => mm >= Impressora.LarguraA4 ? "A4" : $"{mm} mm";

    private static string? Texto(string v, int max) => v.Length <= max ? null : $"Máximo {max} caracteres.";

    /// <summary>Endereço externo dos tablets: vazio, ou http(s)://servidor[:porta] sem caminho.</summary>
    public static string? ValidarEnderecoExterno(string v) =>
        v.Length == 0 || (v.Length <= 200 && Uri.TryCreate(v, UriKind.Absolute, out var u) && u.Scheme is "http" or "https" && u.AbsolutePath == "/" && u.Query.Length == 0 && !v.EndsWith('/'))
            ? null : "Indique o endereço completo, sem barra no fim (ex.: http://100.101.102.103:8080).";

    /// <summary>Sugestões de comentários: uma por linha, sem linhas vazias nem repetidas.</summary>
    public static IReadOnlyList<string> Sugestoes(string texto) =>
        [.. texto.Split('\n').Select(s => s.Trim()).Where(s => s.Length > 0).Distinct().Take(30)];
    // Só ponto decimal, sem separadores de milhares: com NumberStyles.Number, "50,5" seria lido como 505.
    private static bool Decimal(string v, decimal minimo) =>
        decimal.TryParse(v, ConfiguracoesSistema.EstiloDecimal, CultureInfo.InvariantCulture, out var d) && d >= minimo;
    private static bool FusoValido(string v)
    {
        try { TimeZoneInfo.FindSystemTimeZoneById(v); return true; }
        catch (Exception) { return false; }
    }
}
