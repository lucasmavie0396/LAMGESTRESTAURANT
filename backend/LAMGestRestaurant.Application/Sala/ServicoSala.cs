using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sala;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Sala;

/// <summary><see cref="TabelaPrecoId"/>: tabela de preço das mesas da zona (vazio = preço normal).</summary>
/// <summary><see cref="Postos"/>: postos (terminais) onde as mesas da zona aparecem; vazio = todos.</summary>
/// <summary><see cref="PlantaColunas"/> × <see cref="PlantaLinhas"/>: quadrícula da planta da sala; <see cref="PlantaVersao"/>: a enviar ao gravar a planta.</summary>
public record ZonaDto(int Id, string Nome, int Ordem, bool Activo, int NumeroMesas, int? TabelaPrecoId = null, string? TabelaPreco = null,
    IReadOnlyList<int>? Postos = null, int PlantaColunas = Zona.PlantaPadraoColunas, int PlantaLinhas = Zona.PlantaPadraoLinhas, int PlantaVersao = 0,
    TipoZona Tipo = TipoZona.Restaurante);

public record GuardarZona(
    [Required(ErrorMessage = "Indique o nome da zona.")]
    [StringLength(200, ErrorMessage = "O nome não pode exceder 200 caracteres.")]
    string Nome,
    [Range(0, 9999, ErrorMessage = "Ordem inválida.")] int Ordem,
    /// <summary>Tabela de preço das mesas desta zona (vazio = preço normal).</summary>
    int? TabelaPrecoId = null,
    /// <summary>Postos onde a zona aparece (vazio = todos). Null na edição mantém os actuais.</summary>
    IReadOnlyList<int>? Postos = null,
    /// <summary>Restaurante ou Servicos (salão, spa: as mesas são os lugares da agenda). Null na edição mantém o actual.</summary>
    TipoZona? Tipo = null);

public record MesaDto(
    int Id,
    string Nome,
    int ZonaId,
    string ZonaNome,
    int Capacidade,
    EstadoMesa Estado,
    DateTime? OcupadaDesdeUtc,
    bool Activo,
    int PedidosAbertos,
    /// <summary>0 numa mesa de outro responsável para quem não tem pos.mesas-outros (não vê o conteúdo).</summary>
    decimal TotalAberto,
    byte[] RowVersion,
    /// <summary>Utilizador responsável pelo pedido aberto (quem abriu a mesa, ou a quem foi passada).</summary>
    int? ResponsavelId = null,
    string? Responsavel = null,
    /// <summary>Posição e tamanho na planta da zona (casas); sem posição, a mesa só aparece na lista.</summary>
    int? PlantaX = null,
    int? PlantaY = null,
    int PlantaLargura = Mesa.PlantaPadraoTamanho,
    int PlantaAltura = Mesa.PlantaPadraoTamanho,
    bool PlantaRedonda = false,
    /// <summary>Quadrícula da planta da zona (para desenhar a planta sem pedir as zonas).</summary>
    int ZonaColunas = Zona.PlantaPadraoColunas,
    int ZonaLinhas = Zona.PlantaPadraoLinhas,
    /// <summary>Nome do cliente do pedido aberto (escrito ao abrir a mesa, ou o do cliente associado).</summary>
    string? NomeCliente = null,
    /// <summary>Nome da reserva desta mesa para as próximas/últimas horas (sugerido ao abrir a mesa).</summary>
    string? NomeReserva = null,
    /// <summary>Servicos = lugar da agenda de marcações (não se reserva como mesa).</summary>
    TipoZona ZonaTipo = TipoZona.Restaurante,
    /// <summary>Reserva da zona ou de todo o estabelecimento que cobre a mesa agora ou nas próximas 4 h.</summary>
    Reservas.ReservaDaMesa? Reserva = null);

/// <summary>Posição de uma mesa na planta (<see cref="X"/> e <see cref="Y"/> null = retirar da planta).</summary>
public record PosicaoMesa(
    int MesaId,
    int? X,
    int? Y,
    [Range(1, GuardarPlanta.TamanhoMaximo, ErrorMessage = "A largura da mesa deve estar entre 1 e 8 casas.")] int Largura,
    [Range(1, GuardarPlanta.TamanhoMaximo, ErrorMessage = "A altura da mesa deve estar entre 1 e 8 casas.")] int Altura,
    bool Redonda);

/// <summary>Planta de uma zona: tamanho da quadrícula e posição das mesas. <see cref="Versao"/>: a lida (409 se outra pessoa gravou entretanto).</summary>
public record GuardarPlanta(
    int Versao,
    [Range(8, 60, ErrorMessage = "A planta deve ter entre 8 e 60 colunas.")] int Colunas,
    [Range(6, 40, ErrorMessage = "A planta deve ter entre 6 e 40 linhas.")] int Linhas,
    [Required] IReadOnlyList<PosicaoMesa> Mesas,
    /// <summary>Elementos de referência (substituem os que a zona tinha); null = ficam os que estão.</summary>
    IReadOnlyList<GuardarElementoPlanta>? Elementos = null,
    /// <summary>Imagem de fundo (endereço devolvido por POST /api/imagens/carregar?uso=planta); null = sem fundo.</summary>
    [StringLength(500)] string? FundoUrl = null)
{
    public const int TamanhoMaximo = 8;
    public const int ElementosMaximos = 300;
}

public record GuardarElementoPlanta(
    TipoElementoPlanta Tipo,
    int X,
    int Y,
    [Range(1, 60, ErrorMessage = "O tamanho do elemento deve estar entre 1 e 60 casas.")] int Largura,
    [Range(1, 60, ErrorMessage = "O tamanho do elemento deve estar entre 1 e 60 casas.")] int Altura,
    [StringLength(60, ErrorMessage = "O texto do elemento tem no máximo 60 caracteres.")] string? Texto);

public record ElementoPlantaDto(int Id, TipoElementoPlanta Tipo, int X, int Y, int Largura, int Altura, string? Texto);

/// <summary>Planta de uma zona para desenhar (POS, página Mesas, reservas e editor). As mesas vêm em /api/mesas.</summary>
public record PlantaZonaDto(int ZonaId, int Colunas, int Linhas, int Versao, string? FundoUrl, IReadOnlyList<ElementoPlantaDto> Elementos);

public record GuardarMesa(
    [Required(ErrorMessage = "Indique o nome/número da mesa.")]
    [StringLength(30, ErrorMessage = "O nome não pode exceder 30 caracteres.")]
    string Nome,
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione a zona.")] int ZonaId,
    [Range(1, 100, ErrorMessage = "A capacidade deve estar entre 1 e 100 lugares.")] int Capacidade,
    byte[]? RowVersion);

public record AlterarEstadoMesa(EstadoMesa Estado, byte[]? RowVersion);

public record ApagarMesa(byte[]? RowVersion);

/// <summary>Resultado de apagar uma mesa ou zona: <see cref="Apagada"/> = saiu de vez; false = ficou retirada (já tinha sido usada).</summary>
public record ResultadoApagar(bool Apagada);

/// <summary>Criação de várias mesas numa zona: nomes <see cref="Prefixo"/> + número (ex.: V9, V10…).</summary>
public record CriarMesasSerie(
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione a zona.")] int ZonaId,
    [StringLength(20, ErrorMessage = "O prefixo não pode exceder 20 caracteres.")] string? Prefixo,
    [Range(1, 99999, ErrorMessage = "O primeiro número deve estar entre 1 e 99999.")] int Inicio,
    [Range(1, 100, ErrorMessage = "Pode criar entre 1 e 100 mesas de cada vez.")] int Quantidade,
    [Range(1, 100, ErrorMessage = "A capacidade deve estar entre 1 e 100 lugares.")] int Capacidade);

/// <summary>
/// Sugestão para a criação em série: o prefixo da zona e o número seguinte (maior entre o último guardado na zona
/// e a maior mesa existente com esse prefixo). <see cref="ZonaDoPrefixo"/>: outra zona que já usa o prefixo.
/// </summary>
public record SugestaoSerieMesas(string Prefixo, int ProximoNumero, string? UltimaMesa, string? ZonaDoPrefixo);

/// <summary>
/// Zonas e mesas. Os estados Ocupada/Reservada são geridos pelos pedidos e reservas;
/// manualmente só se alterna entre Livre e Indisponível.
/// </summary>
public class ServicoSala(IAppDbContext db, IAuditoria auditoria, IUtilizadorActual actual, IConsultaUtilizadores utilizadores, INotificador notificador,
    TimeProvider relogio)
{
    /// <summary>Zonas; com <paramref name="terminalId"/> (o posto que pede), só as que aparecem nesse posto.</summary>
    /// <param name="zonasAparelho">Zonas próprias do tablet que pede (vazio/null = as do posto).</param>
    public async Task<IReadOnlyList<ZonaDto>> ListarZonasAsync(bool incluirInactivas, CancellationToken ct, int? terminalId = null, IReadOnlyList<int>? zonasAparelho = null) =>
        await db.Zonas.AsNoTracking()
            .Where(z => !z.Retirada && (incluirInactivas || z.Activo))
            .Where(z => zonasAparelho != null && zonasAparelho.Count > 0
                ? zonasAparelho.Contains(z.Id)
                : terminalId == null || !z.Postos.Any() || z.Postos.Any(p => p.TerminalId == terminalId))
            .OrderBy(z => z.Ordem).ThenBy(z => z.Nome)
            .Select(z => new ZonaDto(z.Id, z.Nome, z.Ordem, z.Activo, db.Mesas.Count(m => m.ZonaId == z.Id && m.Activo), z.TabelaPrecoId,
                z.TabelaPreco != null ? z.TabelaPreco.Nome : null, z.Postos.Select(p => p.TerminalId).OrderBy(p => p).ToList(),
                z.PlantaColunas, z.PlantaLinhas, z.PlantaVersao, z.Tipo))
            .ToListAsync(ct);

    /// <summary>A zona aparece neste posto? (sem posto conhecido, ou zona sem postos escolhidos: sim)</summary>
    /// <remarks>Com zonas próprias do tablet (<paramref name="zonasAparelho"/>), só essas.</remarks>
    public static async Task<bool> ZonaNoPostoAsync(IAppDbContext db, int zonaId, int? terminalId, IReadOnlyList<int>? zonasAparelho = null) =>
        zonasAparelho is { Count: > 0 } ? zonasAparelho.Contains(zonaId)
            : terminalId is not int t || !await db.Zonas.AnyAsync(z => z.Id == zonaId && z.Postos.Any() && !z.Postos.Any(p => p.TerminalId == t));

    private async Task<List<int>> ValidarPostosAsync(IReadOnlyList<int> postos)
    {
        var ids = postos.Distinct().ToList();
        if (ids.Count > 0 && await db.Terminais.CountAsync(t => ids.Contains(t.Id)) != ids.Count)
            throw new RegraNegocioException("Posto inexistente.");
        return ids;
    }

    public async Task<ZonaDto> CriarZonaAsync(GuardarZona dados)
    {
        var nome = dados.Nome.Trim();
        if (await db.Zonas.AnyAsync(z => z.Nome == nome && !z.Retirada))
            throw new ConflitoException("Já existe uma zona com este nome.");
        await ValidarTabelaAsync(dados.TabelaPrecoId);
        var postos = await ValidarPostosAsync(dados.Postos ?? []);
        await using var transacao = await db.Database.BeginTransactionAsync();
        var zona = new Zona { Nome = nome, Tipo = dados.Tipo ?? TipoZona.Restaurante, Ordem = dados.Ordem, TabelaPrecoId = dados.TabelaPrecoId, Postos = [.. postos.Select(p => new ZonaPosto { TerminalId = p })] };
        db.Zonas.Add(zona);
        await db.SaveChangesAsync();
        auditoria.Registar("zona.criar", "Zona", zona.Id, new { zona.Nome, zona.TabelaPrecoId, Postos = postos });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return (await ListarZonasAsync(true, default)).Single(z => z.Id == zona.Id);
    }

    public async Task<ZonaDto> EditarZonaAsync(int id, GuardarZona dados)
    {
        var zona = await db.Zonas.Include(z => z.Postos).FirstOrDefaultAsync(z => z.Id == id && !z.Retirada) ?? throw new NaoEncontradoException("Zona não encontrada.");
        var nome = dados.Nome.Trim();
        if (await db.Zonas.AnyAsync(z => z.Id != id && z.Nome == nome && !z.Retirada))
            throw new ConflitoException("Já existe uma zona com este nome.");
        await ValidarTabelaAsync(dados.TabelaPrecoId);
        if (dados.Postos is not null)
        {
            var postos = await ValidarPostosAsync(dados.Postos);
            var actuais = zona.Postos.Select(p => p.TerminalId).OrderBy(p => p).ToList();
            if (!actuais.SequenceEqual(postos.Order()))
            {
                db.ZonasPostos.RemoveRange(zona.Postos.Where(p => !postos.Contains(p.TerminalId)));
                zona.Postos.AddRange(postos.Where(p => !actuais.Contains(p)).Select(p => new ZonaPosto { TerminalId = p }));
                auditoria.Registar("zona.postos", "Zona", id, new { zona.Nome, Anteriores = actuais, Novos = postos });
            }
        }
        if (dados.Tipo is { } tipo && tipo != zona.Tipo)
        {
            if (tipo == TipoZona.Restaurante && await TemMarcacoesPorCumprir(s => s.Mesa!.ZonaId == id))
                throw new RegraNegocioException("A zona tem marcações por cumprir. Remarque-as ou cancele-as primeiro.");
            auditoria.Registar("zona.tipo", "Zona", id, new { zona.Nome, De = zona.Tipo.ToString(), Para = tipo.ToString() });
            if (tipo == TipoZona.Servicos && await ZonaReservadaAsync(id))
                throw new RegraNegocioException("A zona tem reservas por cumprir. Altere-as ou cancele-as primeiro.");
            zona.Tipo = tipo;
        }
        zona.Nome = nome;
        zona.Ordem = dados.Ordem;
        if (zona.TabelaPrecoId != dados.TabelaPrecoId)
            auditoria.Registar("zona.tabela-precos", "Zona", id, new { zona.Nome, Anterior = zona.TabelaPrecoId, Nova = dados.TabelaPrecoId });
        zona.TabelaPrecoId = dados.TabelaPrecoId;
        auditoria.Registar("zona.editar", "Zona", id, new { zona.Nome });
        await db.SaveChangesAsync();
        return (await ListarZonasAsync(true, default)).Single(z => z.Id == id);
    }

    private Task<bool> TemMarcacoesPorCumprir(System.Linq.Expressions.Expression<Func<Domain.Agenda.MarcacaoServico, bool>> quais) =>
        db.MarcacoesServicos.Where(quais).AnyAsync(s => s.Marcacao.Estado == EstadoMarcacao.Pendente || s.Marcacao.Estado == EstadoMarcacao.Confirmada);

    private async Task ValidarTabelaAsync(int? tabelaId)
    {
        if (tabelaId is int t && !await db.TabelasPreco.AnyAsync(x => x.Id == t && x.Activo))
            throw new RegraNegocioException("Tabela de preço inexistente ou inactiva.");
    }

    public async Task DefinirZonaActivaAsync(int id, bool activa)
    {
        var zona = await db.Zonas.FirstOrDefaultAsync(z => z.Id == id && !z.Retirada) ?? throw new NaoEncontradoException("Zona não encontrada.");
        if (!activa && await db.Mesas.AnyAsync(m => m.ZonaId == id && m.Activo))
            throw new RegraNegocioException("A zona tem mesas activas. Desactive-as ou mude-as de zona primeiro.");
        if (!activa && await ZonaReservadaAsync(id))
            throw new RegraNegocioException("A zona tem reservas por cumprir. Altere-as ou cancele-as primeiro.");
        zona.Activo = activa;
        auditoria.Registar(activa ? "zona.activar" : "zona.desactivar", "Zona", id, new { zona.Nome });
        await db.SaveChangesAsync();
    }

    /// <summary>Mesas; com <paramref name="terminalId"/> (o posto que pede), só as das zonas que aparecem nesse posto.</summary>
    public async Task<IReadOnlyList<MesaDto>> ListarMesasAsync(int? zonaId, bool incluirInactivas, CancellationToken ct, int? terminalId = null, IReadOnlyList<int>? zonasAparelho = null) =>
        await Projectar(db.Mesas.AsNoTracking()
                .Where(m => !m.Retirada && (incluirInactivas || m.Activo) && (zonaId == null || m.ZonaId == zonaId))
                .Where(m => zonasAparelho != null && zonasAparelho.Count > 0
                    ? zonasAparelho.Contains(m.ZonaId)
                    : terminalId == null || !db.Zonas.Any(z => z.Id == m.ZonaId && z.Postos.Any() && !z.Postos.Any(p => p.TerminalId == terminalId))), ct);

    public async Task<MesaDto> ObterMesaAsync(int id) =>
        (await Projectar(db.Mesas.AsNoTracking().Where(m => m.Id == id))).FirstOrDefault()
        ?? throw new NaoEncontradoException("Mesa não encontrada.");

    public async Task<MesaDto> CriarMesaAsync(GuardarMesa dados)
    {
        var nome = dados.Nome.Trim();
        await ValidarMesa(0, nome, dados.ZonaId);
        await using var transacao = await db.Database.BeginTransactionAsync();
        var mesa = new Mesa { Nome = nome, ZonaId = dados.ZonaId, Capacidade = dados.Capacidade };
        db.Mesas.Add(mesa);
        await db.SaveChangesAsync();
        auditoria.Registar("mesa.criar", "Mesa", mesa.Id, new { mesa.Nome, mesa.ZonaId, mesa.Capacidade });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterMesaAsync(mesa.Id);
    }

    /// <summary>
    /// Prefixo e número seguinte para criar mesas em série na zona. Sem <paramref name="prefixo"/>, usa o guardado
    /// na zona ou, na primeira vez, o deduzido das mesas existentes da zona (ex.: "V8" → "V").
    /// </summary>
    public async Task<SugestaoSerieMesas> SugerirSerieAsync(int zonaId, string? prefixo, CancellationToken ct)
    {
        var zona = await db.Zonas.AsNoTracking().FirstOrDefaultAsync(z => z.Id == zonaId && !z.Retirada, ct)
            ?? throw new NaoEncontradoException("Zona não encontrada.");
        var mesas = await db.Mesas.AsNoTracking().Where(m => !m.Retirada).Select(m => new { m.Nome, m.ZonaId, Zona = m.Zona.Nome }).ToListAsync(ct);
        if (prefixo is null)
        {
            prefixo = zona.PrefixoMesas;
            if (prefixo is null)
            {
                var daZona = mesas.Where(m => m.ZonaId == zonaId)
                    .Select(m => Separar(m.Nome)).Where(s => s is not null).Select(s => s!.Value)
                    .OrderByDescending(s => s.Numero).FirstOrDefault();
                prefixo = daZona.Prefixo ?? string.Empty;
            }
        }
        prefixo = NormalizarPrefixo(prefixo);

        var comPrefixo = mesas.Select(m => (Mesa: m, Partes: Separar(m.Nome)))
            .Where(x => x.Partes is { } p && string.Equals(p.Prefixo, prefixo, StringComparison.OrdinalIgnoreCase))
            .Select(x => (x.Mesa.Nome, x.Mesa.ZonaId, x.Mesa.Zona, x.Partes!.Value.Numero))
            .ToList();
        var maior = comPrefixo.OrderByDescending(x => x.Numero).FirstOrDefault();
        var guardado = string.Equals(zona.PrefixoMesas, prefixo, StringComparison.OrdinalIgnoreCase) ? zona.UltimoNumeroMesa : 0;
        var ultimo = Math.Max(guardado, maior.Numero);
        // Só números (prefixo vazio) é a numeração geral do restaurante: não é de nenhuma zona.
        var outraZona = prefixo.Length == 0 ? null : comPrefixo.Where(x => x.ZonaId != zonaId).Select(x => x.Zona).FirstOrDefault();
        var ultimaDaZona = comPrefixo.Where(x => x.ZonaId == zonaId).OrderByDescending(x => x.Numero).Select(x => x.Nome).FirstOrDefault();
        return new SugestaoSerieMesas(prefixo, ultimo + 1, ultimaDaZona, outraZona);
    }

    /// <summary>Cria várias mesas de uma vez (tudo ou nada) e guarda na zona o prefixo e o último número.</summary>
    public async Task<IReadOnlyList<MesaDto>> CriarMesasSerieAsync(CriarMesasSerie dados)
    {
        var prefixo = NormalizarPrefixo(dados.Prefixo);
        var zona = await db.Zonas.FirstOrDefaultAsync(z => z.Id == dados.ZonaId && z.Activo)
            ?? throw new RegraNegocioException("Zona inexistente ou inactiva.");
        var fim = dados.Inicio + dados.Quantidade - 1;
        var nomes = Enumerable.Range(dados.Inicio, dados.Quantidade).Select(n => prefixo + n).ToList();
        if (nomes.Any(n => n.Length > 30))
            throw new RegraNegocioException("O nome das mesas não pode exceder 30 caracteres. Use um prefixo mais curto.");
        var existentes = await db.Mesas.Where(m => nomes.Contains(m.Nome) && !m.Retirada).Select(m => m.Nome).ToListAsync();
        if (existentes.Count > 0)
            throw new ConflitoException(existentes.Count == 1
                ? $"Já existe uma mesa com o nome {existentes[0]}."
                : $"Já existem mesas com os nomes {string.Join(", ", existentes.OrderBy(n => n.Length).ThenBy(n => n))}.");

        await using var transacao = await db.Database.BeginTransactionAsync();
        var mesas = nomes.Select(n => new Mesa { Nome = n, ZonaId = zona.Id, Capacidade = dados.Capacidade }).ToList();
        db.Mesas.AddRange(mesas);
        var mesmoPrefixo = string.Equals(zona.PrefixoMesas, prefixo, StringComparison.OrdinalIgnoreCase);
        zona.UltimoNumeroMesa = mesmoPrefixo ? Math.Max(zona.UltimoNumeroMesa, fim) : fim;
        zona.PrefixoMesas = prefixo;
        await db.SaveChangesAsync();
        foreach (var mesa in mesas)
            auditoria.Registar("mesa.criar", "Mesa", mesa.Id, new { mesa.Nome, mesa.ZonaId, mesa.Capacidade, Serie = true });
        auditoria.Registar("zona.mesas-serie", "Zona", zona.Id,
            new { zona.Nome, Prefixo = prefixo, dados.Inicio, Fim = fim, dados.Quantidade, dados.Capacidade });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        var ids = mesas.Select(m => m.Id).ToList();
        return await Projectar(db.Mesas.AsNoTracking().Where(m => ids.Contains(m.Id)));
    }

    /// <summary>O prefixo mantém espaços no fim ("Mesa " → "Mesa 1"); só se tiram os do início.</summary>
    private static string NormalizarPrefixo(string? prefixo) => (prefixo ?? string.Empty).TrimStart();

    /// <summary>"V12" → ("V", 12); "Mesa 3" → ("Mesa ", 3); nomes sem número no fim → null.</summary>
    internal static (string Prefixo, int Numero)? Separar(string nome)
    {
        var i = nome.Length;
        while (i > 0 && char.IsAsciiDigit(nome[i - 1])) i--;
        var digitos = nome[i..];
        if (digitos.Length == 0 || digitos.Length > 6 || (digitos.Length > 1 && digitos[0] == '0')) return null;
        return (nome[..i], int.Parse(digitos, System.Globalization.CultureInfo.InvariantCulture));
    }

    public async Task<MesaDto> EditarMesaAsync(int id, GuardarMesa dados)
    {
        var mesa = await db.Mesas.FirstOrDefaultAsync(m => m.Id == id && !m.Retirada) ?? throw new NaoEncontradoException("Mesa não encontrada.");
        db.VerificarVersao(mesa, dados.RowVersion);
        var nome = dados.Nome.Trim();
        await ValidarMesa(id, nome, dados.ZonaId);
        mesa.Nome = nome;
        if (mesa.ZonaId != dados.ZonaId)
        {
            // Noutra zona, a posição da planta antiga não serve: a mesa fica por desenhar na zona nova.
            mesa.PlantaX = mesa.PlantaY = null;
        }
        mesa.ZonaId = dados.ZonaId;
        mesa.Capacidade = dados.Capacidade;
        auditoria.Registar("mesa.editar", "Mesa", id, new { mesa.Nome, mesa.ZonaId, mesa.Capacidade });
        await db.SaveChangesAsync();
        return await ObterMesaAsync(id);
    }

    public async Task<MesaDto> AlterarEstadoAsync(int id, AlterarEstadoMesa dados)
    {
        var mesa = await db.Mesas.FindAsync(id) ?? throw new NaoEncontradoException("Mesa não encontrada.");
        db.VerificarVersao(mesa, dados.RowVersion);
        if (dados.Estado is not (EstadoMesa.Livre or EstadoMesa.Indisponivel))
            throw new RegraNegocioException("Os estados Ocupada e Reservada são definidos pelos pedidos e reservas.");
        if (mesa.Estado is EstadoMesa.Ocupada || await TemPedidoAberto(id))
            throw new RegraNegocioException("A mesa tem um pedido em aberto. Feche ou transfira o pedido primeiro.");
        if (mesa.Estado is EstadoMesa.Reservada && dados.Estado is EstadoMesa.Livre)
            throw new RegraNegocioException("A mesa está reservada. Altere a reserva para a libertar.");

        var anterior = mesa.Estado;
        mesa.Estado = dados.Estado;
        mesa.OcupadaDesdeUtc = null;
        auditoria.Registar("mesa.estado", "Mesa", id, new { mesa.Nome, Anterior = anterior.ToString(), Novo = dados.Estado.ToString() });
        await db.SaveChangesAsync();
        return await ObterMesaAsync(id);
    }

    public async Task<MesaDto> DefinirMesaActivaAsync(int id, bool activa, byte[]? versao)
    {
        var mesa = await db.Mesas.FirstOrDefaultAsync(m => m.Id == id && !m.Retirada) ?? throw new NaoEncontradoException("Mesa não encontrada.");
        db.VerificarVersao(mesa, versao);
        if (!activa && (mesa.Estado is EstadoMesa.Ocupada or EstadoMesa.Reservada || await TemPedidoAberto(id)))
            throw new RegraNegocioException("Só é possível desactivar uma mesa livre ou indisponível, sem pedidos em aberto.");
        if (activa && !await db.Zonas.AnyAsync(z => z.Id == mesa.ZonaId && z.Activo))
            throw new RegraNegocioException("A zona da mesa está inactiva.");
        mesa.Activo = activa;
        auditoria.Registar(activa ? "mesa.activar" : "mesa.desactivar", "Mesa", id, new { mesa.Nome });
        await db.SaveChangesAsync();
        return await ObterMesaAsync(id);
    }

    /// <summary>
    /// Apaga uma mesa livre ou indisponível, sem pedido em aberto nem reserva por cumprir. Nunca usada (sem pedidos nem
    /// reservas): sai da base. Já usada: fica <see cref="Mesa.Retirada"/> (o histórico das vendas aponta para ela) e o nome fica livre.
    /// </summary>
    /// <returns>true = apagada de vez; false = retirada.</returns>
    public async Task<bool> ApagarMesaAsync(int id, byte[]? versao)
    {
        var mesa = await db.Mesas.FirstOrDefaultAsync(m => m.Id == id && !m.Retirada) ?? throw new NaoEncontradoException("Mesa não encontrada.");
        db.VerificarVersao(mesa, versao);
        if (mesa.Estado is EstadoMesa.Ocupada or EstadoMesa.Reservada || await TemPedidoAberto(id))
            throw new RegraNegocioException("Só é possível apagar uma mesa livre ou indisponível, sem pedido em aberto.");
        if (await db.Reservas.AnyAsync(r => r.MesaId == id && (r.Estado == EstadoReserva.Pendente || r.Estado == EstadoReserva.Confirmada || r.Estado == EstadoReserva.Chegada)))
            throw new RegraNegocioException("A mesa tem reservas por cumprir. Mude-as de mesa ou cancele-as primeiro.");
        if (await TemMarcacoesPorCumprir(s => s.MesaId == id))
            throw new RegraNegocioException("O lugar tem marcações por cumprir. Remarque-as ou cancele-as primeiro.");
        var deServicos = await db.ServicosAgenda.Include(s => s.Lugares).Where(s => s.Lugares.Any(l => l.MesaId == id)).ToListAsync();
        // Sem este lugar, o serviço passaria a poder fazer-se em qualquer um: tem de ser o utilizador a decidir onde.
        if (deServicos.Any(s => s.Activo && s.Lugares.Count == 1))
            throw new RegraNegocioException("Há serviços da agenda que só se fazem neste lugar. Mude-os de lugar primeiro.");
        db.Entry(mesa).Context.RemoveRange(deServicos.SelectMany(s => s.Lugares).Where(l => l.MesaId == id).ToList());

        var usada = await db.Pedidos.AnyAsync(p => p.MesaId == id) || await db.Reservas.AnyAsync(r => r.MesaId == id)
            || await db.MarcacoesServicos.AnyAsync(s => s.MesaId == id);
        if (usada)
        {
            mesa.Retirada = true;
            mesa.Activo = false;
            mesa.PlantaX = mesa.PlantaY = null;
        }
        else db.Mesas.Remove(mesa);
        auditoria.Registar(usada ? "mesa.retirar" : "mesa.apagar", "Mesa", id, new { mesa.Nome, mesa.ZonaId });
        await db.SaveChangesAsync();
        await notificador.MesasAlteradasAsync();
        return !usada;
    }

    /// <summary>
    /// Apaga uma zona sem mesas (apagar ou mudar de zona as mesas primeiro). Nunca usada (sem mesas antigas, vendas nem
    /// promoções): sai da base, com a planta. Já usada: fica <see cref="Zona.Retirada"/> e o nome fica livre.
    /// Em ambos os casos sai das zonas escolhidas nos aparelhos.
    /// </summary>
    /// <returns>true = apagada de vez; false = retirada.</returns>
    public async Task<bool> ApagarZonaAsync(int id)
    {
        var zona = await db.Zonas.FirstOrDefaultAsync(z => z.Id == id && !z.Retirada) ?? throw new NaoEncontradoException("Zona não encontrada.");
        var mesas = await db.Mesas.CountAsync(m => m.ZonaId == id && !m.Retirada);
        if (mesas > 0)
            throw new RegraNegocioException(mesas == 1
                ? "A zona ainda tem 1 mesa. Apague-a ou mude-a de zona primeiro."
                : $"A zona ainda tem {mesas} mesas. Apague-as ou mude-as de zona primeiro.");

        if (await ZonaReservadaAsync(id))
            throw new RegraNegocioException("A zona tem reservas por cumprir. Altere-as ou cancele-as primeiro.");

        await using var transacao = await db.Database.BeginTransactionAsync();
        var usada = await db.Mesas.AnyAsync(m => m.ZonaId == id) || await db.Reservas.AnyAsync(r => r.ZonaId == id) || await db.Pedidos.AnyAsync(p => p.ZonaId == id)
            || await db.Promocoes.AnyAsync(p => p.Zonas.Any(z => z.ZonaId == id));
        var texto = id.ToString(System.Globalization.CultureInfo.InvariantCulture);
        foreach (var aparelho in await db.Aparelhos.Where(a => a.Zonas != null && a.Zonas.Contains(texto)).ToListAsync())
        {
            var restantes = aparelho.Zonas!.Split(',').Where(z => z != texto).ToList();
            if (restantes.Count == aparelho.Zonas.Split(',').Length) continue;
            aparelho.Zonas = restantes.Count == 0 ? null : string.Join(',', restantes);
        }
        if (usada)
        {
            zona.Retirada = true;
            zona.Activo = false;
        }
        else db.Zonas.Remove(zona);
        auditoria.Registar(usada ? "zona.retirar" : "zona.apagar", "Zona", id, new { zona.Nome });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
        return !usada;
    }

    private Task<bool> ZonaReservadaAsync(int zonaId) => db.Reservas.AnyAsync(r => r.ZonaId == zonaId
        && (r.Estado == EstadoReserva.Pendente || r.Estado == EstadoReserva.Confirmada || r.Estado == EstadoReserva.Chegada));

    private Task<bool> TemPedidoAberto(int mesaId) =>
        db.Pedidos.AnyAsync(p => p.MesaId == mesaId && p.Estado == EstadoPedido.Aberto);

    private async Task ValidarMesa(int id, string nome, int zonaId)
    {
        if (await db.Mesas.AnyAsync(m => m.Id != id && m.Nome == nome && !m.Retirada))
            throw new ConflitoException($"Já existe uma mesa com o nome {nome}.");
        if (!await db.Zonas.AnyAsync(z => z.Id == zonaId && z.Activo && !z.Retirada))
            throw new RegraNegocioException("Zona inexistente ou inactiva.");
    }

    /// <summary>
    /// Grava a planta de uma zona: tamanho da quadrícula e posição, tamanho e forma das mesas indicadas (as outras ficam como estão).
    /// Recusa mesas de outra zona, fora da quadrícula ou sobrepostas, e uma planta gravada entretanto noutro posto.
    /// </summary>
    public async Task<ZonaDto> GuardarPlantaAsync(int zonaId, GuardarPlanta dados)
    {
        var zona = await db.Zonas.FirstOrDefaultAsync(z => z.Id == zonaId) ?? throw new NaoEncontradoException("Zona não encontrada.");
        if (zona.PlantaVersao != dados.Versao)
            throw new ConflitoException("A planta desta zona foi alterada noutro posto. Feche o desenho e abra-o de novo para ver a versão actual.");
        var ids = dados.Mesas.Select(m => m.MesaId).ToList();
        if (ids.Distinct().Count() != ids.Count)
            throw new RegraNegocioException("A mesma mesa aparece duas vezes.");
        var mesas = await db.Mesas.Where(m => m.ZonaId == zonaId).ToListAsync();
        if (ids.Any(id => mesas.All(m => m.Id != id)))
            throw new RegraNegocioException("Só pode desenhar mesas desta zona.");

        var novas = dados.Mesas.ToDictionary(p => p.MesaId);
        var colocadas = new List<(Mesa Mesa, int X, int Y, int L, int A)>();
        foreach (var mesa in mesas.Where(m => m.Activo || novas.ContainsKey(m.Id)))
        {
            var (x, y, l, a) = novas.TryGetValue(mesa.Id, out var p) ? (p.X, p.Y, p.Largura, p.Altura) : (mesa.PlantaX, mesa.PlantaY, mesa.PlantaLargura, mesa.PlantaAltura);
            if (x is null != y is null)
                throw new RegraNegocioException($"A mesa {mesa.Nome} tem só uma das coordenadas.");
            if (x is not int cx || y is not int cy)
                continue;
            if (cx < 0 || cy < 0 || cx + l > dados.Colunas || cy + a > dados.Linhas)
                throw new RegraNegocioException($"A mesa {mesa.Nome} fica fora da planta ({dados.Colunas} × {dados.Linhas} casas). Mova-a ou aumente a planta.");
            if (colocadas.FirstOrDefault(o => cx < o.X + o.L && o.X < cx + l && cy < o.Y + o.A && o.Y < cy + a).Mesa is { } outra)
                throw new RegraNegocioException($"As mesas {outra.Nome} e {mesa.Nome} estão sobrepostas na planta.");
            colocadas.Add((mesa, cx, cy, l, a));
        }

        var elementos = dados.Elementos?.Select(e => e with { Texto = string.IsNullOrWhiteSpace(e.Texto) ? null : e.Texto.Trim() }).ToList();
        if (elementos is not null)
        {
            if (elementos.Count > GuardarPlanta.ElementosMaximos)
                throw new RegraNegocioException($"A planta pode ter no máximo {GuardarPlanta.ElementosMaximos} elementos.");
            foreach (var e in elementos)
            {
                if (!Enum.IsDefined(e.Tipo))
                    throw new RegraNegocioException("Tipo de elemento desconhecido.");
                if (e.Tipo == TipoElementoPlanta.Texto && e.Texto is null)
                    throw new RegraNegocioException("Escreva o texto do elemento «Texto».");
                if (e.X < 0 || e.Y < 0 || e.X + e.Largura > dados.Colunas || e.Y + e.Altura > dados.Linhas)
                    throw new RegraNegocioException($"Há um elemento ({NomeElemento(e.Tipo)}) fora da planta. Mova-o ou aumente a planta.");
                // Os elementos podem encostar às mesas, mas não as tapar (a mesa tem de continuar a poder ser escolhida).
                if (colocadas.FirstOrDefault(o => e.X < o.X + o.L && o.X < e.X + e.Largura && e.Y < o.Y + o.A && o.Y < e.Y + e.Altura).Mesa is { } tapada)
                    throw new RegraNegocioException($"O elemento {NomeElemento(e.Tipo)} está por cima da mesa {tapada.Nome}.");
            }
        }
        var fundo = string.IsNullOrWhiteSpace(dados.FundoUrl) ? null : dados.FundoUrl.Trim();
        if (fundo is not null && !fundo.StartsWith("/api/imagens/", StringComparison.Ordinal))
            throw new RegraNegocioException("A imagem de fundo tem de ser carregada no sistema.");

        await using var transacao = await db.Database.BeginTransactionAsync();
        if (elementos is not null)
        {
            // Dados de apresentação (não são registos de negócio): a planta gravada substitui os elementos anteriores.
            db.ElementosPlanta.RemoveRange(await db.ElementosPlanta.Where(e => e.ZonaId == zonaId).ToListAsync());
            db.ElementosPlanta.AddRange(elementos.Select(e => new ElementoPlanta
            {
                ZonaId = zonaId, Tipo = e.Tipo, X = e.X, Y = e.Y, Largura = e.Largura, Altura = e.Altura, Texto = e.Texto,
            }));
        }
        zona.PlantaFundoUrl = fundo;
        foreach (var mesa in mesas)
            if (novas.TryGetValue(mesa.Id, out var p)
                && (mesa.PlantaX, mesa.PlantaY, mesa.PlantaLargura, mesa.PlantaAltura, mesa.PlantaRedonda) != (p.X, p.Y, p.Largura, p.Altura, p.Redonda))
            {
                mesa.PlantaX = p.X;
                mesa.PlantaY = p.Y;
                mesa.PlantaLargura = p.Largura;
                mesa.PlantaAltura = p.Altura;
                mesa.PlantaRedonda = p.Redonda;
            }
        zona.PlantaColunas = dados.Colunas;
        zona.PlantaLinhas = dados.Linhas;
        zona.PlantaVersao++;
        // Sem mesas desenhadas, elementos nem fundo: a planta foi apagada (as mesas ficam, só sem lugar na planta).
        var apagada = colocadas.Count == 0 && fundo is null && (elementos?.Count ?? await db.ElementosPlanta.CountAsync(e => e.ZonaId == zonaId)) == 0;
        auditoria.Registar(apagada ? "zona.planta-apagada" : "zona.planta", "Zona", zonaId, new
        {
            zona.Nome, dados.Colunas, dados.Linhas, Desenhadas = colocadas.Count, Elementos = elementos?.Count, Fundo = fundo is not null, zona.PlantaVersao,
        });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        await notificador.MesasAlteradasAsync();
        return (await ListarZonasAsync(true, default)).Single(z => z.Id == zonaId);
    }

    /// <summary>Plantas das zonas activas (quadrícula, fundo e elementos), para desenhar com as mesas de /api/mesas.</summary>
    public async Task<IReadOnlyList<PlantaZonaDto>> ListarPlantasAsync(CancellationToken ct) =>
        await db.Zonas.AsNoTracking()
            .Where(z => z.Activo)
            .OrderBy(z => z.Ordem).ThenBy(z => z.Nome)
            .Select(z => new PlantaZonaDto(z.Id, z.PlantaColunas, z.PlantaLinhas, z.PlantaVersao, z.PlantaFundoUrl,
                z.ElementosPlanta.OrderBy(e => e.Id).Select(e => new ElementoPlantaDto(e.Id, e.Tipo, e.X, e.Y, e.Largura, e.Altura, e.Texto)).ToList()))
            .ToListAsync(ct);

    private static string NomeElemento(TipoElementoPlanta tipo) => tipo switch
    {
        TipoElementoPlanta.Parede => "parede",
        TipoElementoPlanta.Balcao => "balcão",
        TipoElementoPlanta.Porta => "porta",
        TipoElementoPlanta.Janela => "janela",
        TipoElementoPlanta.CasaBanho => "casa de banho",
        TipoElementoPlanta.Cozinha => "cozinha",
        TipoElementoPlanta.Planta => "planta (vaso)",
        _ => "texto",
    };

    private async Task<List<MesaDto>> Projectar(IQueryable<Mesa> consulta, CancellationToken ct = default)
    {
        var agora = relogio.GetUtcNow().UtcDateTime;
        var (desde, ate) = (agora.AddHours(-4), agora.AddHours(4));
        var mesas = await consulta
            .OrderBy(m => m.Zona.Ordem).ThenBy(m => m.Zona.Nome).ThenBy(m => m.Nome.Length).ThenBy(m => m.Nome)
            .Select(m => new
            {
                Dto = new MesaDto(
                    m.Id, m.Nome, m.ZonaId, m.Zona.Nome, m.Capacidade, m.Estado, m.OcupadaDesdeUtc, m.Activo,
                    db.Pedidos.Count(p => p.MesaId == m.Id && p.Estado == EstadoPedido.Aberto),
                    db.Pedidos.Where(p => p.MesaId == m.Id && p.Estado == EstadoPedido.Aberto).Sum(p => (decimal?)p.Total) ?? 0m,
                    m.RowVersion, null, null, m.PlantaX, m.PlantaY, m.PlantaLargura, m.PlantaAltura, m.PlantaRedonda,
                    m.Zona.PlantaColunas, m.Zona.PlantaLinhas,
                    db.Pedidos.Where(p => p.MesaId == m.Id && p.Estado == EstadoPedido.Aberto).OrderBy(p => p.ContaMesa)
                        .Select(p => p.NomeEntrega ?? (p.Cliente != null ? p.Cliente.Nome : null)).FirstOrDefault(),
                    db.Reservas.Where(r => r.MesaId == m.Id && r.InicioUtc >= desde && r.InicioUtc <= ate
                            && (r.Estado == EstadoReserva.Pendente || r.Estado == EstadoReserva.Confirmada || r.Estado == EstadoReserva.Chegada))
                        .OrderBy(r => r.InicioUtc)
                        .Select(r => r.NomeCliente != "" ? r.NomeCliente : (r.Cliente != null ? r.Cliente.Nome : null)).FirstOrDefault(),
                    m.Zona.Tipo, null),
                Responsavel = db.Pedidos.Where(p => p.MesaId == m.Id && p.Estado == EstadoPedido.Aberto).OrderBy(p => p.ContaMesa).Select(p => p.UtilizadorResponsavelId).FirstOrDefault(),
            })
            .ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(mesas.Where(m => m.Responsavel != null).Select(m => m.Responsavel!.Value).Distinct(), ct);
        var veOutros = actual.TemPermissao(Seguranca.Permissoes.PosMesasOutros);
        var coberturas = await Reservas.ServicoReservas.CoberturasAsync(db, agora, ct);
        MesaDto Coberta(MesaDto m) => coberturas.FirstOrDefault(c => c.ZonaId == null || c.ZonaId == m.ZonaId).Reserva is { } reserva
            ? m with { Reserva = reserva, NomeReserva = m.NomeReserva ?? reserva.NomeCliente } : m;
        return [.. mesas.Select(m => new { Dto = Coberta(m.Dto), m.Responsavel }).Select(m => m.Responsavel is int r
            ? m.Dto with
            {
                ResponsavelId = r, Responsavel = nomes.GetValueOrDefault(r),
                TotalAberto = r == actual.Id || veOutros ? m.Dto.TotalAberto : 0m,
            }
            : m.Dto)];
    }
}
