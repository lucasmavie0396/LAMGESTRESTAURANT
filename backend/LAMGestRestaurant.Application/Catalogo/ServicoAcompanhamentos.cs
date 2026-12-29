using System.ComponentModel.DataAnnotations;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Stock;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Vendas;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Catalogo;

public record OpcaoAcompanhamentoLinhaDto(int ArtigoId, string Artigo, decimal Quantidade, int UnidadeMedidaId, string Unidade, int? ArmazemId = null, string? Armazem = null);
public record OpcaoAcompanhamentoDto(int Id, string Nome, IReadOnlyList<OpcaoAcompanhamentoLinhaDto> Linhas);
public record ProdutoDoGrupo(int Id, string Nome);
/// <summary>Categoria do grupo: nome com a principal («Pratos › Peixe») e quantos pratos activos abrange (com as subcategorias).</summary>
public record CategoriaDoGrupo(int Id, string Nome, int Pratos);
public record GrupoAcompanhamentosDto(int Id, string Nome, int Minimo, int Maximo, bool Activo,
    IReadOnlyList<OpcaoAcompanhamentoDto> Opcoes, IReadOnlyList<ProdutoDoGrupo> Produtos,
    IReadOnlyList<CategoriaDoGrupo>? Categorias = null, IReadOnlyList<ProdutoDoGrupo>? Excepcoes = null);

/// <summary>Opção a gravar: com Id, altera a existente; sem Id, cria. As que deixam de vir ficam inactivas (o histórico mantém-se).</summary>
public record GuardarOpcaoAcompanhamento(
    int? Id,
    [Required(ErrorMessage = "Indique o nome da opção.")]
    [StringLength(100, MinimumLength = 1, ErrorMessage = "O nome da opção tem no máximo 100 caracteres.")] string Nome,
    IReadOnlyList<NovaLinhaReceita>? Linhas);

public record GuardarGrupoAcompanhamentos(
    [Required(ErrorMessage = "Indique o nome do grupo.")]
    [StringLength(100, MinimumLength = 2, ErrorMessage = "O nome deve ter entre 2 e 100 caracteres.")] string Nome,
    [Range(0, 20, ErrorMessage = "O mínimo deve estar entre 0 e 20.")] int Minimo,
    [Range(1, 20, ErrorMessage = "O máximo deve estar entre 1 e 20.")] int Maximo,
    [Required, MinLength(1, ErrorMessage = "Indique pelo menos uma opção.")] IReadOnlyList<GuardarOpcaoAcompanhamento> Opcoes,
    IReadOnlyList<int>? ProdutoIds,
    /// <summary>Categorias (com as subcategorias) cujos pratos pedem o grupo.</summary>
    IReadOnlyList<int>? CategoriaIds = null,
    /// <summary>Pratos dessas categorias que não pedem o grupo.</summary>
    IReadOnlyList<int>? ExcepcaoIds = null);

/// <summary>Grupo de acompanhamentos de um prato, como o POS o mostra (só opções activas).</summary>
public record GrupoPos(int Id, string Nome, int Minimo, int Maximo, IReadOnlyList<OpcaoPos> Opcoes);
public record OpcaoPos(int Id, string Nome);
public record GruposProduto(int ProdutoId, IReadOnlyList<GrupoPos> Grupos);

/// <summary>
/// Acompanhamentos dos pratos (ex.: arroz, batata, salada): escolhidos no POS ao lançar o prato, saem no talão,
/// gastam stock pelos artigos da opção e não mudam o preço. Nunca se vendem sozinhos.
/// Um prato pede o grupo se estiver nos pratos do grupo, ou se a categoria dele (ou a principal dela) estiver nas categorias do
/// grupo e o prato não estiver nas excepções.
/// </summary>
public class ServicoAcompanhamentos(IAppDbContext db, IAuditoria auditoria)
{
    public async Task<IReadOnlyList<GrupoAcompanhamentosDto>> ListarAsync(bool incluirInactivos, CancellationToken ct)
    {
        var q = db.GruposAcompanhamentos.AsNoTracking();
        if (!incluirInactivos) q = q.Where(g => g.Activo);
        var grupos = await q.OrderBy(g => g.Nome)
            .Include(g => g.Opcoes).ThenInclude(o => o.Itens).ThenInclude(i => i.Artigo)
            .Include(g => g.Opcoes).ThenInclude(o => o.Itens).ThenInclude(i => i.UnidadeMedida)
            .Include(g => g.Opcoes).ThenInclude(o => o.Itens).ThenInclude(i => i.Armazem)
            .Include(g => g.Produtos).ThenInclude(p => p.Produto)
            .Include(g => g.Categorias).ThenInclude(c => c.Categoria).ThenInclude(c => c.CategoriaPai)
            .Include(g => g.Excepcoes).ThenInclude(e => e.Produto)
            .AsSplitQuery()
            .ToListAsync(ct);
        // Pratos activos por categoria, para mostrar quantos cada categoria abrange (com as subcategorias).
        var catIds = grupos.SelectMany(g => g.Categorias).Select(c => c.CategoriaId).Distinct().ToList();
        var pratos = catIds.Count == 0 ? [] : await db.Categorias.AsNoTracking().Where(c => catIds.Contains(c.Id))
            .Select(c => new { c.Id, N = db.Produtos.Count(p => p.Activo && (p.CategoriaId == c.Id || p.Categoria.CategoriaPaiId == c.Id)) })
            .ToDictionaryAsync(x => x.Id, x => x.N, ct);
        return [.. grupos.Select(g => ParaDto(g, pratos))];
    }

    public async Task<GrupoAcompanhamentosDto> CriarAsync(GuardarGrupoAcompanhamentos dados)
    {
        await ValidarAsync(dados, null);
        await using var transacao = await db.Database.BeginTransactionAsync();
        var grupo = new GrupoAcompanhamentos();
        db.GruposAcompanhamentos.Add(grupo);
        Aplicar(grupo, dados);
        await SincronizarProdutosAsync(grupo, dados.ProdutoIds);
        await SincronizarCategoriasAsync(grupo, dados);
        await db.SaveChangesAsync();
        auditoria.Registar("acompanhamentos.criar", "GrupoAcompanhamentos", grupo.Id, Resumo(dados));
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterAsync(grupo.Id);
    }

    public async Task<GrupoAcompanhamentosDto> EditarAsync(int id, GuardarGrupoAcompanhamentos dados)
    {
        await ValidarAsync(dados, id);
        await using var transacao = await db.Database.BeginTransactionAsync();
        var grupo = await db.GruposAcompanhamentos
            .Include(g => g.Opcoes).ThenInclude(o => o.Itens)
            .Include(g => g.Produtos)
            .Include(g => g.Categorias)
            .Include(g => g.Excepcoes)
            .AsSplitQuery()
            .FirstOrDefaultAsync(g => g.Id == id) ?? throw new NaoEncontradoException("Grupo de acompanhamentos não encontrado.");
        if (dados.Opcoes.Any(o => o.Id is int oid && grupo.Opcoes.All(x => x.Id != oid)))
            throw new RegraNegocioException("Uma das opções não pertence a este grupo. Actualize o ecrã.");
        Aplicar(grupo, dados);
        await SincronizarProdutosAsync(grupo, dados.ProdutoIds);
        await SincronizarCategoriasAsync(grupo, dados);
        auditoria.Registar("acompanhamentos.editar", "GrupoAcompanhamentos", id, Resumo(dados));
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterAsync(id);
    }

    public async Task DefinirActivoAsync(int id, bool activo)
    {
        var grupo = await db.GruposAcompanhamentos.FirstOrDefaultAsync(g => g.Id == id) ?? throw new NaoEncontradoException("Grupo de acompanhamentos não encontrado.");
        grupo.Activo = activo;
        auditoria.Registar(activo ? "acompanhamentos.activar" : "acompanhamentos.desactivar", "GrupoAcompanhamentos", id, new { grupo.Nome });
        await db.SaveChangesAsync();
    }

    /// <summary>Grupos activos do prato, pela ordem do nome, com as opções activas (o que o POS mostra ao lançar o prato).</summary>
    public async Task<IReadOnlyList<GrupoPos>> DoProdutoAsync(int produtoId, CancellationToken ct) =>
        await GruposPosQuery([produtoId]).Select(x => x.Grupo).ToListAsync(ct);

    /// <summary>Grupos de todos os pratos activos que pedem acompanhamentos (cópia do tablet para anotar pedidos sem servidor).</summary>
    public async Task<IReadOnlyList<GruposProduto>> DeTodosAsync(CancellationToken ct)
    {
        var ids = await db.Produtos.AsNoTracking().Where(p => p.Activo).Select(p => p.Id).ToListAsync(ct);
        return [.. (await DosProdutosAsync(ids)).Select(x => new GruposProduto(x.Key, x.Value))];
    }

    /// <summary>Grupos activos (com opções activas) por produto.</summary>
    internal async Task<Dictionary<int, List<GrupoPos>>> DosProdutosAsync(IReadOnlyCollection<int> produtoIds) =>
        (await GruposPosQuery(produtoIds).ToListAsync())
            .GroupBy(x => x.ProdutoId).ToDictionary(g => g.Key, g => g.Select(x => x.Grupo).ToList());

    private sealed record ProdutoGrupoPos(int ProdutoId, GrupoPos Grupo);

    /// <summary>Grupos (activos, com opções activas) de cada prato: pelos pratos do grupo ou pela categoria, sem as excepções.</summary>
    private IQueryable<ProdutoGrupoPos> GruposPosQuery(IReadOnlyCollection<int> produtoIds) =>
        from p in db.Produtos.AsNoTracking()
        where produtoIds.Contains(p.Id)
        from g in db.GruposAcompanhamentos
        where g.Activo && g.Opcoes.Any(o => o.Activo)
            && (g.Produtos.Any(x => x.ProdutoId == p.Id)
                || (g.Categorias.Any(c => c.CategoriaId == p.CategoriaId || c.CategoriaId == p.Categoria.CategoriaPaiId)
                    && !g.Excepcoes.Any(e => e.ProdutoId == p.Id)))
        orderby g.Nome
        select new ProdutoGrupoPos(p.Id, new GrupoPos(g.Id, g.Nome, g.Minimo, g.Maximo,
            g.Opcoes.Where(o => o.Activo).OrderBy(o => o.Ordem).Select(o => new OpcaoPos(o.Id, o.Nome)).ToList()));

    /// <summary>
    /// Valida as escolhas de um prato no POS e devolve as linhas a gravar (pela ordem do grupo e da opção).
    /// Cada opção tem de ser de um grupo activo do prato; cada grupo respeita o mínimo e o máximo.
    /// </summary>
    internal static List<PedidoItemAcompanhamento> Escolher(string produto, IReadOnlyList<GrupoPos> grupos, IReadOnlyList<int>? escolhidas)
    {
        var ids = escolhidas ?? [];
        if (ids.Distinct().Count() != ids.Count)
            throw new RegraNegocioException($"{produto}: cada acompanhamento só pode ser escolhido uma vez.");
        var porOpcao = grupos.SelectMany(g => g.Opcoes.Select(o => (Grupo: g, Opcao: o))).ToDictionary(x => x.Opcao.Id);
        if (ids.Any(id => !porOpcao.ContainsKey(id)))
            throw new RegraNegocioException($"{produto}: acompanhamento inexistente ou inactivo. Actualize o ecrã.");
        var linhas = new List<PedidoItemAcompanhamento>();
        foreach (var g in grupos)
        {
            var doGrupo = g.Opcoes.Where(o => ids.Contains(o.Id)).ToList();
            if (doGrupo.Count < g.Minimo)
                throw new RegraNegocioException(g.Minimo == 1
                    ? $"{produto}: escolha o {g.Nome.ToLowerInvariant()}."
                    : $"{produto}: escolha pelo menos {g.Minimo} em «{g.Nome}».");
            if (doGrupo.Count > g.Maximo)
                throw new RegraNegocioException($"{produto}: no máximo {g.Maximo} em «{g.Nome}».");
            linhas.AddRange(doGrupo.Select(o => new PedidoItemAcompanhamento { OpcaoAcompanhamentoId = o.Id, Nome = o.Nome }));
        }
        return linhas;
    }

    private async Task<GrupoAcompanhamentosDto> ObterAsync(int id) =>
        (await ListarAsync(true, default)).First(g => g.Id == id);

    private async Task ValidarAsync(GuardarGrupoAcompanhamentos dados, int? id)
    {
        var nome = dados.Nome.Trim();
        if (dados.Maximo < dados.Minimo)
            throw new RegraNegocioException("O máximo não pode ser menor que o mínimo.");
        if (dados.Minimo > dados.Opcoes.Count)
            throw new RegraNegocioException("O mínimo é maior que o número de opções.");
        if (await db.GruposAcompanhamentos.AnyAsync(g => g.Nome == nome && g.Id != id))
            throw new RegraNegocioException($"Já existe o grupo «{nome}».");
        if (dados.Opcoes.Select(o => o.Nome.Trim().ToLowerInvariant()).Distinct().Count() != dados.Opcoes.Count)
            throw new RegraNegocioException("Há opções com o mesmo nome.");
        var linhas = dados.Opcoes.SelectMany(o => o.Linhas ?? []).ToList();
        foreach (var o in dados.Opcoes)
            if ((o.Linhas ?? []).GroupBy(l => l.ArtigoId).Any(g => g.Count() > 1))
                throw new RegraNegocioException($"«{o.Nome.Trim()}»: cada artigo só pode aparecer uma vez. Some as quantidades numa única linha.");
        if (linhas.Count == 0)
            return;
        var artigoIds = linhas.Select(l => l.ArtigoId).Distinct().ToList();
        var artigos = await db.Artigos.AsNoTracking().Include(a => a.UnidadeMedida).Where(a => artigoIds.Contains(a.Id) && a.Activo).ToDictionaryAsync(a => a.Id);
        var unidades = await db.UnidadesMedida.AsNoTracking().ToDictionaryAsync(u => u.Id);
        foreach (var l in linhas)
        {
            if (!artigos.TryGetValue(l.ArtigoId, out var artigo))
                throw new RegraNegocioException("Artigo inexistente ou inactivo num acompanhamento.");
            if (!unidades.TryGetValue(l.UnidadeMedidaId, out var unidade))
                throw new RegraNegocioException("Unidade de medida inválida.");
            if (unidade.Dimensao != artigo.UnidadeMedida.Dimensao)
                throw new RegraNegocioException($"{artigo.Nome} é gerido em {artigo.UnidadeMedida.Codigo}: não pode usar {unidade.Codigo}.");
        }
        await ServicoReceitas.ValidarArmazensAsync(db, linhas);
    }

    private void Aplicar(GrupoAcompanhamentos grupo, GuardarGrupoAcompanhamentos dados)
    {
        grupo.Nome = dados.Nome.Trim();
        grupo.Minimo = dados.Minimo;
        grupo.Maximo = dados.Maximo;
        // As opções retiradas ficam inactivas: podem estar em pedidos.
        foreach (var antiga in grupo.Opcoes.Where(o => dados.Opcoes.All(n => n.Id != o.Id)))
            antiga.Activo = false;
        foreach (var (n, ordem) in dados.Opcoes.Select((n, i) => (n, i)))
        {
            var opcao = n.Id is int oid ? grupo.Opcoes.First(o => o.Id == oid) : new OpcaoAcompanhamento();
            if (n.Id is null) grupo.Opcoes.Add(opcao);
            opcao.Nome = n.Nome.Trim();
            opcao.Ordem = ordem;
            opcao.Activo = true;
            // Os artigos da opção actualizam-se no lugar (índice único opção + artigo); os retirados apagam-se
            // (são configuração, não histórico: o stock já gasto está nos movimentos).
            var linhas = n.Linhas ?? [];
            foreach (var retirado in opcao.Itens.Where(i => linhas.All(l => l.ArtigoId != i.ArtigoId)).ToList())
            {
                db.Entry(retirado).State = EntityState.Deleted; // relação obrigatória: apaga-se pela entrada, não tirando da lista
            }
            foreach (var l in linhas)
            {
                var item = opcao.Itens.FirstOrDefault(i => i.ArtigoId == l.ArtigoId);
                if (item is null) opcao.Itens.Add(item = new OpcaoAcompanhamentoItem { ArtigoId = l.ArtigoId });
                item.Quantidade = decimal.Round(l.Quantidade, 3, MidpointRounding.AwayFromZero);
                item.UnidadeMedidaId = l.UnidadeMedidaId;
                item.ArmazemId = l.ArmazemId;
            }
        }
    }

    private async Task SincronizarProdutosAsync(GrupoAcompanhamentos grupo, IReadOnlyList<int>? produtoIds)
    {
        var ids = (produtoIds ?? []).Distinct().ToList();
        var existentes = await db.Produtos.Where(p => ids.Contains(p.Id)).Select(p => p.Id).ToListAsync();
        if (existentes.Count != ids.Count)
            throw new RegraNegocioException("Um dos pratos não existe. Actualize o ecrã.");
        foreach (var retirado in grupo.Produtos.Where(p => !ids.Contains(p.ProdutoId)).ToList())
        {
            db.Entry(retirado).State = EntityState.Deleted;
        }
        foreach (var id in ids.Where(id => grupo.Produtos.All(p => p.ProdutoId != id)))
            grupo.Produtos.Add(new ProdutoGrupoAcompanhamentos { ProdutoId = id });
    }

    /// <summary>Categorias e excepções do grupo; um prato não pode estar ao mesmo tempo nos pratos e nas excepções.</summary>
    private async Task SincronizarCategoriasAsync(GrupoAcompanhamentos grupo, GuardarGrupoAcompanhamentos dados)
    {
        var categorias = (dados.CategoriaIds ?? []).Distinct().ToList();
        if (await db.Categorias.CountAsync(c => categorias.Contains(c.Id)) != categorias.Count)
            throw new RegraNegocioException("Uma das categorias não existe. Actualize o ecrã.");
        var excepcoes = (dados.ExcepcaoIds ?? []).Distinct().ToList();
        if (excepcoes.Count > 0 && categorias.Count == 0)
            throw new RegraNegocioException("As excepções só servem com categorias escolhidas.");
        if (await db.Produtos.CountAsync(p => excepcoes.Contains(p.Id)) != excepcoes.Count)
            throw new RegraNegocioException("Um dos pratos das excepções não existe. Actualize o ecrã.");
        var nosDois = excepcoes.Intersect(dados.ProdutoIds ?? []).ToList();
        if (nosDois.Count > 0)
        {
            var nome = await db.Produtos.Where(p => p.Id == nosDois[0]).Select(p => p.Nome).FirstAsync();
            throw new RegraNegocioException($"{nome} está nos pratos e nas excepções: escolha um dos dois.");
        }
        foreach (var retirada in grupo.Categorias.Where(c => !categorias.Contains(c.CategoriaId)).ToList())
            db.Entry(retirada).State = EntityState.Deleted;
        foreach (var id in categorias.Where(id => grupo.Categorias.All(c => c.CategoriaId != id)))
            grupo.Categorias.Add(new CategoriaGrupoAcompanhamentos { CategoriaId = id });
        foreach (var retirada in grupo.Excepcoes.Where(e => !excepcoes.Contains(e.ProdutoId)).ToList())
            db.Entry(retirada).State = EntityState.Deleted;
        foreach (var id in excepcoes.Where(id => grupo.Excepcoes.All(e => e.ProdutoId != id)))
            grupo.Excepcoes.Add(new ExcepcaoGrupoAcompanhamentos { ProdutoId = id });
    }

    private static object Resumo(GuardarGrupoAcompanhamentos d) =>
        new { Nome = d.Nome.Trim(), d.Minimo, d.Maximo, Opcoes = d.Opcoes.Select(o => o.Nome.Trim()).ToList(), Pratos = d.ProdutoIds?.Count ?? 0,
            Categorias = d.CategoriaIds ?? [], Excepcoes = d.ExcepcaoIds ?? [] };

    private static string NomeCategoria(Categoria c) => c.CategoriaPai is { } pai ? $"{pai.Nome} › {c.Nome}" : c.Nome;

    private static GrupoAcompanhamentosDto ParaDto(GrupoAcompanhamentos g, IReadOnlyDictionary<int, int> pratos) => new(
        g.Id, g.Nome, g.Minimo, g.Maximo, g.Activo,
        [.. g.Opcoes.Where(o => o.Activo).OrderBy(o => o.Ordem).Select(o => new OpcaoAcompanhamentoDto(o.Id, o.Nome,
            [.. o.Itens.OrderBy(i => i.Artigo.Nome).Select(i => new OpcaoAcompanhamentoLinhaDto(i.ArtigoId, i.Artigo.Nome, i.Quantidade, i.UnidadeMedidaId, i.UnidadeMedida.Codigo, i.ArmazemId, i.Armazem?.Nome))]))],
        [.. g.Produtos.OrderBy(p => p.Produto.Nome).Select(p => new ProdutoDoGrupo(p.ProdutoId, p.Produto.Nome))],
        [.. g.Categorias.Select(c => new CategoriaDoGrupo(c.CategoriaId, NomeCategoria(c.Categoria), pratos.GetValueOrDefault(c.CategoriaId))).OrderBy(c => c.Nome)],
        [.. g.Excepcoes.OrderBy(e => e.Produto.Nome).Select(e => new ProdutoDoGrupo(e.ProdutoId, e.Produto.Nome))]);
}
