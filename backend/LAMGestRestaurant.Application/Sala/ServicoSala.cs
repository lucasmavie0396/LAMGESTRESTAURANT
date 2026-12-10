using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Comum;
using LAMGestRestaurant.Domain.Sala;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Sala;

/// <summary><see cref="TabelaPrecoId"/>: tabela de preço das mesas da zona (vazio = preço normal).</summary>
/// <summary><see cref="Postos"/>: postos (terminais) onde as mesas da zona aparecem; vazio = todos.</summary>
public record ZonaDto(int Id, string Nome, int Ordem, bool Activo, int NumeroMesas, int? TabelaPrecoId = null, string? TabelaPreco = null,
    IReadOnlyList<int>? Postos = null);

public record GuardarZona(
    [Required(ErrorMessage = "Indique o nome da zona.")]
    [StringLength(200, ErrorMessage = "O nome não pode exceder 200 caracteres.")]
    string Nome,
    [Range(0, 9999, ErrorMessage = "Ordem inválida.")] int Ordem,
    /// <summary>Tabela de preço das mesas desta zona (vazio = preço normal).</summary>
    int? TabelaPrecoId = null,
    /// <summary>Postos onde a zona aparece (vazio = todos). Null na edição mantém os actuais.</summary>
    IReadOnlyList<int>? Postos = null);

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
    string? Responsavel = null);

public record GuardarMesa(
    [Required(ErrorMessage = "Indique o nome/número da mesa.")]
    [StringLength(30, ErrorMessage = "O nome não pode exceder 30 caracteres.")]
    string Nome,
    [Range(1, int.MaxValue, ErrorMessage = "Seleccione a zona.")] int ZonaId,
    [Range(1, 100, ErrorMessage = "A capacidade deve estar entre 1 e 100 lugares.")] int Capacidade,
    byte[]? RowVersion);

public record AlterarEstadoMesa(EstadoMesa Estado, byte[]? RowVersion);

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
public class ServicoSala(IAppDbContext db, IAuditoria auditoria, IUtilizadorActual actual, IConsultaUtilizadores utilizadores)
{
    /// <summary>Zonas; com <paramref name="terminalId"/> (o posto que pede), só as que aparecem nesse posto.</summary>
    /// <param name="zonasAparelho">Zonas próprias do tablet que pede (vazio/null = as do posto).</param>
    public async Task<IReadOnlyList<ZonaDto>> ListarZonasAsync(bool incluirInactivas, CancellationToken ct, int? terminalId = null, IReadOnlyList<int>? zonasAparelho = null) =>
        await db.Zonas.AsNoTracking()
            .Where(z => incluirInactivas || z.Activo)
            .Where(z => zonasAparelho != null && zonasAparelho.Count > 0
                ? zonasAparelho.Contains(z.Id)
                : terminalId == null || !z.Postos.Any() || z.Postos.Any(p => p.TerminalId == terminalId))
            .OrderBy(z => z.Ordem).ThenBy(z => z.Nome)
            .Select(z => new ZonaDto(z.Id, z.Nome, z.Ordem, z.Activo, db.Mesas.Count(m => m.ZonaId == z.Id && m.Activo), z.TabelaPrecoId,
                z.TabelaPreco != null ? z.TabelaPreco.Nome : null, z.Postos.Select(p => p.TerminalId).OrderBy(p => p).ToList()))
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
        if (await db.Zonas.AnyAsync(z => z.Nome == nome))
            throw new ConflitoException("Já existe uma zona com este nome.");
        await ValidarTabelaAsync(dados.TabelaPrecoId);
        var postos = await ValidarPostosAsync(dados.Postos ?? []);
        await using var transacao = await db.Database.BeginTransactionAsync();
        var zona = new Zona { Nome = nome, Ordem = dados.Ordem, TabelaPrecoId = dados.TabelaPrecoId, Postos = [.. postos.Select(p => new ZonaPosto { TerminalId = p })] };
        db.Zonas.Add(zona);
        await db.SaveChangesAsync();
        auditoria.Registar("zona.criar", "Zona", zona.Id, new { zona.Nome, zona.TabelaPrecoId, Postos = postos });
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return (await ListarZonasAsync(true, default)).Single(z => z.Id == zona.Id);
    }

    public async Task<ZonaDto> EditarZonaAsync(int id, GuardarZona dados)
    {
        var zona = await db.Zonas.Include(z => z.Postos).FirstOrDefaultAsync(z => z.Id == id) ?? throw new NaoEncontradoException("Zona não encontrada.");
        var nome = dados.Nome.Trim();
        if (await db.Zonas.AnyAsync(z => z.Id != id && z.Nome == nome))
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
        zona.Nome = nome;
        zona.Ordem = dados.Ordem;
        if (zona.TabelaPrecoId != dados.TabelaPrecoId)
            auditoria.Registar("zona.tabela-precos", "Zona", id, new { zona.Nome, Anterior = zona.TabelaPrecoId, Nova = dados.TabelaPrecoId });
        zona.TabelaPrecoId = dados.TabelaPrecoId;
        auditoria.Registar("zona.editar", "Zona", id, new { zona.Nome });
        await db.SaveChangesAsync();
        return (await ListarZonasAsync(true, default)).Single(z => z.Id == id);
    }

    private async Task ValidarTabelaAsync(int? tabelaId)
    {
        if (tabelaId is int t && !await db.TabelasPreco.AnyAsync(x => x.Id == t && x.Activo))
            throw new RegraNegocioException("Tabela de preço inexistente ou inactiva.");
    }

    public async Task DefinirZonaActivaAsync(int id, bool activa)
    {
        var zona = await db.Zonas.FindAsync(id) ?? throw new NaoEncontradoException("Zona não encontrada.");
        if (!activa && await db.Mesas.AnyAsync(m => m.ZonaId == id && m.Activo))
            throw new RegraNegocioException("A zona tem mesas activas. Desactive-as ou mude-as de zona primeiro.");
        zona.Activo = activa;
        auditoria.Registar(activa ? "zona.activar" : "zona.desactivar", "Zona", id, new { zona.Nome });
        await db.SaveChangesAsync();
    }

    /// <summary>Mesas; com <paramref name="terminalId"/> (o posto que pede), só as das zonas que aparecem nesse posto.</summary>
    public async Task<IReadOnlyList<MesaDto>> ListarMesasAsync(int? zonaId, bool incluirInactivas, CancellationToken ct, int? terminalId = null, IReadOnlyList<int>? zonasAparelho = null) =>
        await Projectar(db.Mesas.AsNoTracking()
                .Where(m => (incluirInactivas || m.Activo) && (zonaId == null || m.ZonaId == zonaId))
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
        var zona = await db.Zonas.AsNoTracking().FirstOrDefaultAsync(z => z.Id == zonaId, ct)
            ?? throw new NaoEncontradoException("Zona não encontrada.");
        var mesas = await db.Mesas.AsNoTracking().Select(m => new { m.Nome, m.ZonaId, Zona = m.Zona.Nome }).ToListAsync(ct);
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
        var existentes = await db.Mesas.Where(m => nomes.Contains(m.Nome)).Select(m => m.Nome).ToListAsync();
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
        var mesa = await db.Mesas.FindAsync(id) ?? throw new NaoEncontradoException("Mesa não encontrada.");
        db.VerificarVersao(mesa, dados.RowVersion);
        var nome = dados.Nome.Trim();
        await ValidarMesa(id, nome, dados.ZonaId);
        mesa.Nome = nome;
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
        var mesa = await db.Mesas.FindAsync(id) ?? throw new NaoEncontradoException("Mesa não encontrada.");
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

    private Task<bool> TemPedidoAberto(int mesaId) =>
        db.Pedidos.AnyAsync(p => p.MesaId == mesaId && p.Estado == EstadoPedido.Aberto);

    private async Task ValidarMesa(int id, string nome, int zonaId)
    {
        if (await db.Mesas.AnyAsync(m => m.Id != id && m.Nome == nome))
            throw new ConflitoException($"Já existe uma mesa com o nome {nome}.");
        if (!await db.Zonas.AnyAsync(z => z.Id == zonaId && z.Activo))
            throw new RegraNegocioException("Zona inexistente ou inactiva.");
    }

    private async Task<List<MesaDto>> Projectar(IQueryable<Mesa> consulta, CancellationToken ct = default)
    {
        var mesas = await consulta
            .OrderBy(m => m.Zona.Ordem).ThenBy(m => m.Zona.Nome).ThenBy(m => m.Nome.Length).ThenBy(m => m.Nome)
            .Select(m => new
            {
                Dto = new MesaDto(
                    m.Id, m.Nome, m.ZonaId, m.Zona.Nome, m.Capacidade, m.Estado, m.OcupadaDesdeUtc, m.Activo,
                    db.Pedidos.Count(p => p.MesaId == m.Id && p.Estado == EstadoPedido.Aberto),
                    db.Pedidos.Where(p => p.MesaId == m.Id && p.Estado == EstadoPedido.Aberto).Sum(p => (decimal?)p.Total) ?? 0m,
                    m.RowVersion, null, null),
                Responsavel = db.Pedidos.Where(p => p.MesaId == m.Id && p.Estado == EstadoPedido.Aberto).Select(p => p.UtilizadorResponsavelId).FirstOrDefault(),
            })
            .ToListAsync(ct);
        var nomes = await utilizadores.NomesAsync(mesas.Where(m => m.Responsavel != null).Select(m => m.Responsavel!.Value).Distinct(), ct);
        var veOutros = actual.TemPermissao(Seguranca.Permissoes.PosMesasOutros);
        return [.. mesas.Select(m => m.Responsavel is int r
            ? m.Dto with
            {
                ResponsavelId = r, Responsavel = nomes.GetValueOrDefault(r),
                TotalAberto = r == actual.Id || veOutros ? m.Dto.TotalAberto : 0m,
            }
            : m.Dto)];
    }
}
