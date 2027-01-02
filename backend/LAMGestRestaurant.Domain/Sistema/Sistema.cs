using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Domain.Sistema;

/// <summary>Configuração chave/valor. As chaves conhecidas estão em ChavesConfiguracao.</summary>
public class Configuracao : Entidade
{
    public string Chave { get; set; } = string.Empty;
    public string Valor { get; set; } = string.Empty;
    public string? Descricao { get; set; }
    public DateTime? AlteradoEmUtc { get; set; }
    public int? AlteradoPorId { get; set; }
}

public static class ChavesConfiguracao
{
    public const string NomeEstabelecimento = "estabelecimento.nome";
    public const string Endereco = "estabelecimento.endereco";
    public const string Telefone = "estabelecimento.telefone";
    public const string Nuit = "estabelecimento.nuit";
    public const string LogotipoUrl = "estabelecimento.logotipo";
    /// <summary>Foto de fundo do ecrã de entrada (/api/imagens/{id}); vazio = o fundo azul de sempre. Servida sem sessão por /api/entrada/fundo/{id}.</summary>
    public const string FundoEntrada = "estabelecimento.fundo-entrada";
    public const string Moeda = "geral.moeda";
    public const string SimboloMoeda = "geral.simbolo-moeda";
    public const string FusoHorario = "geral.fuso-horario";
    /// <summary>Hora (0 a 8) a que termina o dia comercial: com 6, as vendas até às 06:00 contam no dia anterior. 0 = meia-noite.</summary>
    public const string FimDiaComercial = "geral.fim-dia-comercial";
    /// <summary>
    /// Último estado do cliente publicado pela LAM Company (texto assinado «LAMGESTS1.…», ver FormatoLicenca.DadosEstadoCliente): com
    /// «suspenso», as vendas e gravações ficam bloqueadas. Não é semeada nem editável nas Configurações: só a verificação da licença a grava.
    /// </summary>
    public const string LicencaEstadoRemoto = "licenca.estado-remoto";
    /// <summary>Data e hora (UTC, ISO 8601) da última consulta bem-sucedida do estado do cliente pela internet.</summary>
    public const string LicencaVerificadaEm = "licenca.verificada-em";
    public const string TaxaEntregaPadrao = "delivery.taxa-padrao";
    public const string PermitirStockNegativo = "stock.permitir-negativo";
    public const string FidelizacaoActiva = "fidelizacao.activa";
    public const string PontosPorMoeda = "fidelizacao.valor-por-ponto";
    public const string RodapeRecibo = "recibo.rodape";
    public const string ImprimirReciboAoPagar = "impressao.recibo-automatico";
    /// <summary>Aceitar gorjetas nos pagamentos («true»/«false»): o troco (todo ou parte) ou um valor a mais fica como gorjeta.</summary>
    public const string Gorjetas = "pagamentos.gorjetas";
    /// <summary>Valor máximo (preço de venda) de refeições do pessoal por funcionário e dia comercial; 0 = sem limite.</summary>
    public const string ConsumoLimiteFuncionarioDia = "consumo-interno.limite-funcionario-dia";
    /// <summary>Texto legal impresso nas linhas com IVA a 0 % (ex.: artigo do Código do IVA que justifica a isenção).</summary>
    public const string MotivoIsencao = "facturacao.motivo-isencao";
    /// <summary>Prazo de pagamento por omissão das facturas, em dias.</summary>
    public const string PrazoFacturaDias = "facturacao.prazo-dias";
    /// <summary>Validade por omissão das cotações, em dias.</summary>
    public const string ValidadeCotacaoDias = "facturacao.validade-cotacao-dias";

    /// <summary>O fecho de caixa impresso inclui os produtos vendidos por categoria.</summary>
    public const string FechoImprimeProdutos = "impressao.fecho-produtos";
    /// <summary>O fecho do dia mostra os produtos vendidos por categoria, no ecrã e no documento (ficam sempre gravados no fecho).</summary>
    public const string FechoDiaProdutos = "impressao.fecho-dia-produtos";
    /// <summary>O fecho de caixa impresso mostra só o valor contado (sem recebimentos, esperado nem diferença).</summary>
    public const string FechoContagemCega = "impressao.fecho-contagem-cega";
    /// <summary>O fecho de caixa e o fecho do dia imprimem-se sozinhos ao confirmar (impressora de caixa do terminal).</summary>
    public const string FechoAutomatico = "impressao.fecho-automatico";
    /// <summary>Os caixas só abrem com o dia aberto (menu Caixa → «Abrir Dia»).</summary>
    public const string ExigirDiaAberto = "caixa.exigir-dia";
    /// <summary>Sessão de caixa por posto: um caixa aberto por posto, onde todos os operadores desse posto recebem. Desligado: cada operador abre o seu.</summary>
    public const string SessaoPorPosto = "caixa.sessao-por-posto";
    /// <summary>O fecho do dia mostra as vendas por posto (terminal do caixa onde a conta foi paga).</summary>
    public const string FechoPorPosto = "impressao.fecho-por-posto";
    /// <summary>O fecho do dia e o fecho de caixa mostram as vendas por zona da mesa.</summary>
    public const string FechoPorZona = "impressao.fecho-por-zona";
    /// <summary>«Fechar Dia» com pedidos sem mesa (take away, entregas) ainda abertos: transitam para o dia seguinte. Desligado, o fecho é recusado. As mesas têm a sua própria opção.</summary>
    public const string FecharDiaComContasAbertas = "caixa.fechar-dia-contas-abertas";
    /// <summary>«Fechar Dia» com mesas abertas: transitam para o dia seguinte, depois de confirmadas uma a uma por quem fecha. Desligado (de origem), o fecho é recusado.</summary>
    public const string FecharDiaComMesasAbertas = "caixa.fechar-dia-mesas-abertas";
    /// <summary>Os documentos em papel de 80 mm levam o logótipo.</summary>
    public const string Logotipo80mm = "impressao.logotipo-80mm";
    /// <summary>A conta (pedido de conta) acaba com «Dados para factura»: linhas para o cliente escrever o nome comercial e o NUIT.</summary>
    public const string ContaDadosFactura = "impressao.conta-dados-factura";
    /// <summary>A conta e o recibo (talões de 58 e 80 mm) acabam com uma linha do provedor do sistema e os contactos.</summary>
    public const string PublicidadeProvedor = "impressao.publicidade-provedor";
    /// <summary>Visor do cliente: mensagem sem venda e mensagem depois de pago (todos os postos).</summary>
    public const string VisorBoasVindas = "visor.boas-vindas";
    public const string VisorAgradecimento = "visor.agradecimento";

    /// <summary>
    /// Etiquetas da balança (EAN-13): [2 algarismos de prefixo][código do produto na balança][peso ou preço][controlo].
    /// Prefixos aceites (separados por vírgulas; «2» = de 20 a 29), algarismos do código (4 a 6), conteúdo (peso em gramas ou preço)
    /// e casas decimais do preço.
    /// </summary>
    public const string BalancaEtiquetas = "balanca.etiquetas";
    public const string BalancaPrefixos = "balanca.etiqueta-prefixos";
    public const string BalancaDigitosCodigo = "balanca.etiqueta-digitos-codigo";
    public const string BalancaConteudo = "balanca.etiqueta-conteudo";
    public const string BalancaDecimaisPreco = "balanca.etiqueta-decimais-preco";

    /// <summary>Prefixo das cópias por documento: o resto da chave é o documento (ex.: impressao.copias.conta).</summary>
    public const string PrefixoCopias = "impressao.copias.";
    public const string CopiasTalao = PrefixoCopias + "talao";
    public const string CopiasAnulacao = PrefixoCopias + "anulacao";
    public const string CopiasConta = PrefixoCopias + "conta";
    public const string CopiasVendaDinheiro = PrefixoCopias + "venda-dinheiro";
    public const string CopiasFactura = PrefixoCopias + "factura";
    public const string CopiasRecibo = PrefixoCopias + "recibo";
    public const string CopiasCotacao = PrefixoCopias + "cotacao";
    public const string CopiasNotaCredito = PrefixoCopias + "nota-credito";
    public const string CopiasFecho = PrefixoCopias + "fecho";
    public const string CopiasRelatorios = PrefixoCopias + "relatorios";
    public const string CopiasReserva = PrefixoCopias + "reserva";
    public static readonly IReadOnlyList<string> Copias =
        [CopiasTalao, CopiasAnulacao, CopiasConta, CopiasVendaDinheiro, CopiasFactura, CopiasRecibo, CopiasCotacao, CopiasNotaCredito, CopiasFecho, CopiasRelatorios, CopiasReserva];

    /// <summary>
    /// Impressora e papel de cada documento (o resto da chave é o documento, como nas cópias: conta, venda-dinheiro…).
    /// Impressora: Id, ou vazio = automática (a de caixa do terminal). Papel: 58, 80, 210 (A4) ou vazio = o da impressora.
    /// Os talões de pedido e de anulação seguem a impressora do produto, da categoria ou da estação: não entram aqui.
    /// </summary>
    public const string PrefixoImpressora = "impressao.impressora.";
    public const string PrefixoPapel = "impressao.papel.";
    public static readonly IReadOnlyList<string> DocumentosComDestino =
        ["conta", "venda-dinheiro", "factura", "recibo", "cotacao", "nota-credito", "fecho", "relatorios", "reserva"];

    /// <summary>Condições impressas no recibo de reserva (texto do cliente; vazio = não saem).</summary>
    public const string ReservaCondicoes = "reservas.condicoes";

    /// <summary>QR codes de pagamento: o conteúdo lido da foto do QR (vazio = sem QR) e a legenda (número, titular).</summary>
    public const string QrMpesa = "pagamento.qr-mpesa";
    public const string QrMpesaLegenda = "pagamento.qr-mpesa-legenda";
    public const string QrEmola = "pagamento.qr-emola";
    public const string QrEmolaLegenda = "pagamento.qr-emola-legenda";
    /// <summary>Documentos que levam os QR codes de pagamento no rodapé.</summary>
    public const string QrConta = "impressao.qr.conta";
    public const string QrVendaDinheiro = "impressao.qr.venda-dinheiro";
    public const string QrFactura = "impressao.qr.factura";
    /// <summary>Lado dos QR codes de pagamento nos talões de 58/80 mm, em mm (15 a 32; em A4 têm sempre 35 mm).</summary>
    public const string QrTamanho = "impressao.qr-tamanho";
    /// <summary>Margens esquerda/direita (mm) da impressão pelo navegador (postos sem impressora configurada); vazio = as do sistema.</summary>
    public const string NavegadorMargemEsquerda = "impressao.navegador-margem-esquerda";
    public const string NavegadorMargemDireita = "impressao.navegador-margem-direita";

    /// <summary>Data (UTC, ISO 8601) em que o sistema entrou em produção; sem ela está em modo de testes. Não se altera pelas Configurações.</summary>
    public const string ProducaoDesde = "sistema.producao-desde";
    /// <summary>
    /// Permissões (códigos separados por vírgula) já distribuídas pelos perfis padrão. Numa actualização, só as que não
    /// estão aqui são dadas aos perfis padrão que as têm por omissão; as escolhas do administrador nas outras mantêm-se.
    /// </summary>
    public const string PermissoesDistribuidas = "seguranca.permissoes-distribuidas";
    public const string EtiquetaLargura = "etiqueta.largura-mm";
    public const string EtiquetaAltura = "etiqueta.altura-mm";
    /// <summary>Campos da etiqueta, pela ordem (nome, categoria, codigo, preco, unidade, codigo-barras).</summary>
    public const string EtiquetaCampos = "etiqueta.campos";

    public const string PosMesa = "pos.mesa";
    public const string PosTakeAway = "pos.take-away";
    public const string PosDelivery = "pos.delivery";
    public const string PosBalcao = "pos.balcao";
    public const string PosCodigoBarras = "pos.codigo-barras";
    /// <summary>Os botões dos produtos no POS mostram o stock disponível.</summary>
    public const string PosMostrarStock = "pos.mostrar-stock";
    /// <summary>Ao sair do pedido (outra mesa, outro menu, terminar sessão) os produtos por enviar seguem para a cozinha/bar.</summary>
    public const string PosEnviarAoSair = "pos.enviar-ao-sair";
    /// <summary>Id da tabela de preço do botão «Retalho» do balcão (vazio = sem botão).</summary>
    public const string PosTabelaRetalho = "pos.tabela-retalho";
    /// <summary>Sugestões rápidas dos comentários dos produtos no POS, uma por linha.</summary>
    public const string PosSugestoesComentario = "pos.sugestoes-comentario";
    /// <summary>Nome do cliente ao abrir uma mesa: «nao» (não pede), «opcional» (pede, pode ficar em branco) ou «obrigatorio».</summary>
    public const string PosNomeClienteMesa = "pos.nome-cliente-mesa";
    public static readonly IReadOnlyList<string> ModosNomeClienteMesa = ["nao", "opcional", "obrigatorio"];
    /// <summary>
    /// Endereço do servidor fora do restaurante (VPN), ex.: http://100.101.102.103:8080. Os tablets emparelhados no Wi-Fi do restaurante
    /// recebem-no e usam-no quando a rede local não responde (dados móveis). Vazio = só rede local.
    /// </summary>
    public const string EnderecoExternoTablets = "tablets.endereco-externo";
    /// <summary>
    /// Rede do servidor por onde os tablets se ligam, em CIDR (ex.: 192.168.50.0/24), quando o servidor tem mais do que uma (cabo e Wi-Fi).
    /// Vazio = automática: serve qualquer rede em que o servidor esteja ligado.
    /// </summary>
    public const string RedeTablets = "tablets.rede";
    /// <summary>A <see cref="RedeTablets"/> fica atrás de um router: o servidor não tem placa nela e os tablets usam o endereço dele na rede dos postos.</summary>
    public const string RedeTabletsPorRouter = "tablets.rede-por-router";
    /// <summary>Id do terminal do próprio servidor (posto que abre por localhost), escolhido pelo instalador. Não se edita no ecrã.</summary>
    public const string PostoServidor = "postos.servidor";
    /// <summary>Identificador único deste servidor (gerado na primeira execução; distingue as lojas do mesmo dono). Não se altera.</summary>
    public const string LojaIdentificador = "loja.identificador";
    /// <summary>Cor desta loja no topo do ecrã e no seletor de lojas (#rrggbb).</summary>
    public const string LojaCor = "loja.cor";
    public static readonly IReadOnlyList<string> ModosPos = [PosMesa, PosTakeAway, PosDelivery, PosBalcao];
}

/// <summary>
/// Impressora instalada no Windows do servidor (local ou partilhada), usada pelo servidor para imprimir sem diálogo:
/// Caixa → recibos; Bar e Cozinha → talões de preparação enviados pelo POS.
/// </summary>
public class Impressora : Entidade, IDesactivavel
{
    public const int Largura58 = 58, Largura80 = 80, LarguraA4 = 210;

    public string Nome { get; set; } = string.Empty;
    public FuncaoImpressora Funcao { get; set; }
    /// <summary>Reservado para impressão directa por rede (ESC/POS); hoje só Windows.</summary>
    public LigacaoImpressora Ligacao { get; set; } = LigacaoImpressora.Windows;
    /// <summary>Nome exacto da impressora no Windows do servidor.</summary>
    public string NomeWindows { get; set; } = string.Empty;
    /// <summary>58 ou 80 (talão térmico) ou 210 (A4).</summary>
    public int LarguraPapelMm { get; set; } = Largura80;
    public ModoImpressora Modo { get; set; } = ModoImpressora.Directo;
    /// <summary>Cozinha/Bar: só os itens desta estação (vazio = todos os itens da função).</summary>
    public int? EstacaoPreparacaoId { get; set; }
    public EstacaoPreparacao? EstacaoPreparacao { get; set; }
    /// <summary>Caixa: recibos dos pagamentos feitos neste terminal (vazio = impressora de recibos por omissão).</summary>
    public int? TerminalId { get; set; }
    public Caixa.Terminal? Terminal { get; set; }
    /// <summary>Onde está instalada: vazio = Windows do servidor; preenchido = posto (computador) com o agente de impressão.</summary>
    public int? PostoId { get; set; }
    public Caixa.Terminal? Posto { get; set; }
    /// <summary>Talões de 58/80 mm: corta o papel no fim de cada documento (comando ESC/POS).</summary>
    public bool CortarPapel { get; set; } = true;
    /// <summary>Impressora de pagamentos (caixa): abre a gaveta do dinheiro ligada a ela em cada pagamento confirmado.</summary>
    public bool AbrirGaveta { get; set; }
    /// <summary>Cozinha/Bar/Produção em impressão directa: apita ao imprimir um pedido (novo, anulação ou alteração; não nas reimpressões).</summary>
    public bool BipPedido { get; set; }
    public TipoBip TipoBip { get; set; } = TipoBip.Interno;
    /// <summary>Quantos bips (1 a 9).</summary>
    public int VezesBip { get; set; } = VezesBipPadrao;
    public bool Activo { get; set; } = true;

    public const int VezesBipPadrao = 3, VezesBipMaximo = 9;
    /// <summary>Margens esquerda e direita (mm) para afinar a posição do texto; null = as do sistema. Talões: a partir da área que a impressora imprime.</summary>
    public decimal? MargemEsquerdaMm { get; set; }
    public decimal? MargemDireitaMm { get; set; }
    public const int MargemMaximaMm = 20;
    /// <summary>Talões: pelo driver do Windows ou em ESC/POS directo (impressoras com o driver «Generic / Text Only»).</summary>
    public EnvioImpressora Envio { get; set; } = EnvioImpressora.Driver;
    /// <summary>ESC/POS directo: caracteres por linha (24 a 64); null = 32 no papel de 58 mm, 48 no de 80 mm.</summary>
    public int? Colunas { get; set; }
    public const int ColunasMinimo = 24, ColunasMaximo = 64;

    /// <summary>Consegue imprimir neste papel? Em PDF, qualquer um; directa, só papel igual ou mais estreito que o seu (A4 só nas de A4).</summary>
    public bool Aceita(int larguraPapelMm) => Modo == ModoImpressora.Pdf || larguraPapelMm <= LarguraPapelMm;
}

/// <summary>
/// Trabalho de impressão para uma impressora instalada num posto: o servidor guarda-o e o agente do posto vai buscá-lo e imprime-o.
/// Fica como histórico (quando foi entregue, concluído ou o erro).
/// </summary>
public class TrabalhoImpressaoPosto : Entidade
{
    public int TerminalId { get; set; }
    public Caixa.Terminal? Terminal { get; set; }
    public int ImpressoraId { get; set; }
    public string NomeWindows { get; set; } = string.Empty;
    public int LarguraPapelMm { get; set; }
    public string Titulo { get; set; } = string.Empty;
    /// <summary>DocumentoImpressao em JSON (o agente desenha-o com a mesma disposição do servidor).</summary>
    public string Documento { get; set; } = string.Empty;
    /// <summary>Leva o logótipo do estabelecimento (o agente pede-o ao servidor).</summary>
    public bool ComLogotipo { get; set; }
    public int? UtilizadorId { get; set; }
    public DateTime CriadoEmUtc { get; set; }
    public DateTime? EntregueEmUtc { get; set; }
    public DateTime? ConcluidoEmUtc { get; set; }
    public string? Erro { get; set; }
}

/// <summary>
/// Licença activada no sistema (histórico: cada activação é uma linha nova; vale a mais recente).
/// O texto assinado é guardado tal como foi emitido e volta a ser verificado sempre que o estado é calculado.
/// </summary>
/// <summary>
/// Outra loja (outro servidor LAMGest do mesmo dono), alcançável pela VPN. Serve o seletor de lojas no ecrã de entrada e no topo.
/// <see cref="Identificador"/> é o identificador único desse servidor (confirmado ao acrescentar).
/// </summary>
public class LojaLigada : Entidade
{
    public string Identificador { get; set; } = string.Empty;
    public string Nome { get; set; } = string.Empty;
    public string? Nuit { get; set; }
    /// <summary>Endereço do servidor dessa loja na VPN, ex.: http://100.70.1.11:8080.</summary>
    public string Endereco { get; set; } = string.Empty;
    public string? Cor { get; set; }
    public DateTime AdicionadaEmUtc { get; set; }
}

public class LicencaSistema : Entidade
{
    /// <summary>Id da emissão (único: a mesma licença não se activa duas vezes).</summary>
    public Guid LicencaId { get; set; }
    public string NomeComercial { get; set; } = string.Empty;
    public string Nuit { get; set; } = string.Empty;
    public DateOnly EmitidaEm { get; set; }
    public DateOnly ValidaAte { get; set; }
    public string Texto { get; set; } = string.Empty;
    public DateTime ActivadaEmUtc { get; set; }
    public int? ActivadaPorId { get; set; }
    /// <summary>Hora mais recente vista pelo sistema com esta licença: um relógio atrasado (para prolongar a licença) é detectado.</summary>
    public DateTime UltimaVerificacaoUtc { get; set; }
    /// <summary>Retirada com o código de instalação (corrigir um erro): fica no histórico, mas deixa de valer.</summary>
    public DateTime? RetiradaEmUtc { get; set; }
    public int? RetiradaPorId { get; set; }
    public string? MotivoRetirada { get; set; }
}

/// <summary>Registo de auditoria só de inserção.</summary>
public class RegistoAuditoria
{
    public long Id { get; set; }
    public DateTime DataUtc { get; set; }
    public int? UtilizadorId { get; set; }
    public string? NomeUtilizador { get; set; }
    public string Accao { get; set; } = string.Empty;
    public string? Entidade { get; set; }
    public string? EntidadeId { get; set; }
    /// <summary>JSON com os detalhes estritamente necessários (sem palavras-passe nem dados sensíveis).</summary>
    public string? Detalhes { get; set; }
    public string? EnderecoIp { get; set; }
}
