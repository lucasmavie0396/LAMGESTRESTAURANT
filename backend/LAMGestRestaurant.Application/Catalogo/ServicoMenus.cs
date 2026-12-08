using System.ComponentModel.DataAnnotations;
using System.Security.Cryptography;
using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Domain.Catalogo;
using LAMGestRestaurant.Domain.Sistema;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Catalogo;

public record MenuDto(
    int Id, string Nome, string? Titulo, string? Rodape, ModeloMenu Modelo, PapelMenu Papel,
    bool MostrarDescricoes, bool MostrarFotografias, bool MostrarQr, bool EsconderIndisponiveis,
    int? TabelaPrecoId, string? TabelaPreco, bool Publico, string ChavePublica, bool Activo,
    IReadOnlyList<int> Categorias, IReadOnlyList<int> ProdutosOcultos,
    string? CorDestaque = null, bool LetraGrande = false, int? PratoDoDiaId = null);

public record GuardarMenu(
    [Required(ErrorMessage = "Indique o nome do menu.")][StringLength(100, ErrorMessage = "O nome não pode exceder 100 caracteres.")] string Nome,
    [StringLength(150, ErrorMessage = "O título não pode exceder 150 caracteres.")] string? Titulo,
    [StringLength(300, ErrorMessage = "A nota do rodapé não pode exceder 300 caracteres.")] string? Rodape,
    ModeloMenu Modelo,
    PapelMenu Papel,
    bool MostrarDescricoes,
    bool MostrarFotografias,
    bool MostrarQr,
    bool EsconderIndisponiveis,
    int? TabelaPrecoId,
    bool Publico,
    IReadOnlyList<int>? Categorias,
    IReadOnlyList<int>? ProdutosOcultos,
    /// <summary>«#RRGGBB» no lugar da cor do modelo; vazio = a do modelo.</summary>
    string? CorDestaque = null,
    bool LetraGrande = false,
    /// <summary>Produto da caixa «Prato do dia» no topo; vazio = sem destaque.</summary>
    int? PratoDoDiaId = null);

/// <summary>Produto no menu, com o preço de hoje (da tabela do menu ou o normal).</summary>
public record ItemMenu(int Id, string Nome, string? Descricao, decimal Preco, string? Imagem);

/// <summary>Uma categoria escolhida com os seus produtos; <see cref="Caminho"/> são as categorias acima dela (ex.: «Pratos»).</summary>
public record SeccaoMenu(int CategoriaId, string Nome, string? Descricao, IReadOnlyList<string> Caminho, IReadOnlyList<ItemMenu> Itens);

/// <summary>O menu pronto a desenhar. <see cref="ChavePublica"/> só vem quando o menu é público (para o QR).</summary>
public record MenuGerado(
    int Id, string Nome, string? Titulo, string? Rodape, ModeloMenu Modelo, PapelMenu Papel,
    bool MostrarDescricoes, bool MostrarFotografias, bool MostrarQr,
    string Estabelecimento, string? Logotipo, string SimboloMoeda, string? ChavePublica, IReadOnlyList<SeccaoMenu> Seccoes,
    string? CorDestaque = null, bool LetraGrande = false, ItemMenu? PratoDoDia = null);

/// <summary>Ficheiro de imagem servido sem sessão (logotipo ou fotografia de um produto de um menu público).</summary>
public record ImagemMenu(byte[] Dados, string Tipo);

/// <summary>
/// Menus do restaurante: categorias escolhidas, produtos de fora, modelo e opções. O conteúdo gera-se na hora, com os preços
/// do catálogo; os menus públicos abrem-se sem sessão pela chave (QR nas mesas, televisor). Não se apagam: desactivam-se.
/// </summary>
public class ServicoMenus(IAppDbContext db, IAuditoria auditoria, ConfiguracoesSistema config)
{
    public async Task<IReadOnlyList<MenuDto>> ListarAsync(bool incluirInactivos, CancellationToken ct)
    {
        var menus = await db.Menus.AsNoTracking().Where(m => incluirInactivos || m.Activo).OrderBy(m => m.Nome)
            .Select(m => new
            {
                Menu = m,
                Tabela = m.TabelaPreco != null ? m.TabelaPreco.Nome : null,
                Categorias = m.Categorias.Select(c => c.CategoriaId).ToList(),
                Ocultos = m.ProdutosOcultos.Select(p => p.ProdutoId).ToList(),
            })
            .ToListAsync(ct);
        return [.. menus.Select(x => new MenuDto(x.Menu.Id, x.Menu.Nome, x.Menu.Titulo, x.Menu.Rodape, x.Menu.Modelo, x.Menu.Papel,
            x.Menu.MostrarDescricoes, x.Menu.MostrarFotografias, x.Menu.MostrarQr, x.Menu.EsconderIndisponiveis,
            x.Menu.TabelaPrecoId, x.Tabela, x.Menu.Publico, x.Menu.ChavePublica, x.Menu.Activo, x.Categorias, x.Ocultos,
            x.Menu.CorDestaque, x.Menu.LetraGrande, x.Menu.PratoDoDiaId))];
    }

    public async Task<MenuDto> CriarAsync(GuardarMenu dados)
    {
        var nome = dados.Nome.Trim();
        if (await db.Menus.AnyAsync(m => m.Nome == nome))
            throw new ConflitoException("Já existe um menu com este nome.", "nome");
        var (categorias, ocultos) = await ValidarAsync(dados);
        await using var transacao = await db.Database.BeginTransactionAsync();
        var menu = new Menu { ChavePublica = NovaChave() };
        Aplicar(menu, dados, nome);
        menu.Categorias = [.. categorias.Select(id => new MenuCategoria { CategoriaId = id })];
        menu.ProdutosOcultos = [.. ocultos.Select(id => new MenuProdutoOculto { ProdutoId = id })];
        db.Menus.Add(menu);
        await db.SaveChangesAsync();
        auditoria.Registar("menu.criar", "Menu", menu.Id, Resumo(menu, categorias.Count, ocultos.Count));
        await db.SaveChangesAsync();
        await transacao.CommitAsync();
        return await ObterAsync(menu.Id);
    }

    public async Task<MenuDto> EditarAsync(int id, GuardarMenu dados)
    {
        var menu = await db.Menus.Include(m => m.Categorias).Include(m => m.ProdutosOcultos).AsSplitQuery().FirstOrDefaultAsync(m => m.Id == id)
                   ?? throw new NaoEncontradoException("Menu não encontrado.");
        var nome = dados.Nome.Trim();
        if (await db.Menus.AnyAsync(m => m.Id != id && m.Nome == nome))
            throw new ConflitoException("Já existe um menu com este nome.", "nome");
        var (categorias, ocultos) = await ValidarAsync(dados, menu.TabelaPrecoId);
        Aplicar(menu, dados, nome);
        db.MenusCategorias.RemoveRange(menu.Categorias.Where(c => !categorias.Contains(c.CategoriaId)));
        db.MenusCategorias.AddRange(categorias.Where(c => menu.Categorias.All(x => x.CategoriaId != c)).Select(c => new MenuCategoria { MenuId = id, CategoriaId = c }));
        db.MenusProdutosOcultos.RemoveRange(menu.ProdutosOcultos.Where(p => !ocultos.Contains(p.ProdutoId)));
        db.MenusProdutosOcultos.AddRange(ocultos.Where(p => menu.ProdutosOcultos.All(x => x.ProdutoId != p)).Select(p => new MenuProdutoOculto { MenuId = id, ProdutoId = p }));
        auditoria.Registar("menu.editar", "Menu", id, Resumo(menu, categorias.Count, ocultos.Count));
        await db.SaveChangesAsync();
        return await ObterAsync(id);
    }

    public async Task<MenuDto> DefinirActivoAsync(int id, bool activo)
    {
        var menu = await db.Menus.FindAsync(id) ?? throw new NaoEncontradoException("Menu não encontrado.");
        menu.Activo = activo;
        auditoria.Registar(activo ? "menu.activar" : "menu.desactivar", "Menu", id, new { menu.Nome });
        await db.SaveChangesAsync();
        return await ObterAsync(id);
    }

    /// <summary>Troca a chave do endereço público: os QR já impressos deixam de abrir o menu.</summary>
    public async Task<MenuDto> NovaChaveAsync(int id)
    {
        var menu = await db.Menus.FindAsync(id) ?? throw new NaoEncontradoException("Menu não encontrado.");
        menu.ChavePublica = NovaChave();
        auditoria.Registar("menu.nova-chave", "Menu", id, new { menu.Nome });
        await db.SaveChangesAsync();
        return await ObterAsync(id);
    }

    /// <summary>O menu pronto a desenhar, para quem tem sessão (pré-visualização, impressão).</summary>
    public async Task<MenuGerado> GerarAsync(int id, CancellationToken ct)
    {
        var menu = await CarregarAsync(m => m.Id == id, ct) ?? throw new NaoEncontradoException("Menu não encontrado.");
        return await GerarAsync(menu, null, ct);
    }

    /// <summary>
    /// O menu como ficaria com estes dados, sem gravar (pré-visualização do editor). Com <paramref name="id"/> de um menu público,
    /// o QR usa a chave dele.
    /// </summary>
    public async Task<MenuGerado> PreVisualizarAsync(GuardarMenu dados, int? id, CancellationToken ct)
    {
        var chave = id is int i ? await db.Menus.Where(m => m.Id == i).Select(m => m.ChavePublica).FirstOrDefaultAsync(ct) : null;
        var menu = new Menu
        {
            Id = id ?? 0,
            ChavePublica = chave ?? string.Empty,
            Categorias = [.. (dados.Categorias ?? []).Distinct().Select(c => new MenuCategoria { CategoriaId = c })],
            ProdutosOcultos = [.. (dados.ProdutosOcultos ?? []).Distinct().Select(p => new MenuProdutoOculto { ProdutoId = p })],
        };
        Aplicar(menu, dados, dados.Nome.Trim());
        menu.Publico = dados.Publico && chave is not null;
        return await GerarAsync(menu, null, ct);
    }

    /// <summary>O menu de um endereço público (sem sessão); nulo se a chave não existe ou o menu não é público.</summary>
    public async Task<MenuGerado?> GerarPublicoAsync(string chave, CancellationToken ct)
    {
        var menu = await PublicoAsync(chave, ct);
        return menu is null ? null : await GerarAsync(menu, chave, ct);
    }

    /// <summary>Logotipo do estabelecimento, para a página pública de um menu.</summary>
    public async Task<ImagemMenu?> LogotipoPublicoAsync(string chave, CancellationToken ct)
    {
        if (await PublicoAsync(chave, ct) is null) return null;
        return EnderecoImagem.TentarId(await config.TextoAsync(ChavesConfiguracao.LogotipoUrl), out var id) ? await ImagemAsync(id, ct) : null;
    }

    /// <summary>Fotografia de um produto que está no menu público (as outras imagens não se servem sem sessão).</summary>
    public async Task<ImagemMenu?> ImagemPublicaAsync(string chave, Guid id, CancellationToken ct)
    {
        if (await PublicoAsync(chave, ct) is not { } menu) return null;
        var endereco = $"/api/imagens/{id:N}";
        var (seccoes, _) = await ConteudoAsync(menu, ct);
        var prato = await PratoDoDiaAsync(menu, ct);
        return seccoes.Any(s => s.Itens.Any(i => i.Imagem == endereco)) || prato?.Imagem == endereco ? await ImagemAsync(id, ct) : null;
    }

    private async Task<MenuGerado> GerarAsync(Menu menu, string? chavePublica, CancellationToken ct)
    {
        var (seccoes, _) = await ConteudoAsync(menu, ct);
        var prato = await PratoDoDiaAsync(menu, ct);
        var logotipo = await config.TextoAsync(ChavesConfiguracao.LogotipoUrl);
        var temLogotipo = EnderecoImagem.TentarId(logotipo, out _);
        if (chavePublica is not null)
        {
            // Sem sessão, as imagens vêm pelo endereço do menu (que só serve as deste menu).
            seccoes = [.. seccoes.Select(s => s with
            {
                Itens = [.. s.Itens.Select(i => EnderecoImagem.TentarId(i.Imagem, out var img) ? i with { Imagem = $"/api/menus/publico/{chavePublica}/imagens/{img:N}" } : i)],
            })];
            if (prato is not null && EnderecoImagem.TentarId(prato.Imagem, out var foto))
                prato = prato with { Imagem = $"/api/menus/publico/{chavePublica}/imagens/{foto:N}" };
            logotipo = temLogotipo ? $"/api/menus/publico/{chavePublica}/logotipo" : null;
        }
        else if (!temLogotipo)
        {
            logotipo = null;
        }
        return new MenuGerado(menu.Id, menu.Nome, menu.Titulo, menu.Rodape, menu.Modelo, menu.Papel,
            menu.MostrarDescricoes, menu.MostrarFotografias, menu.MostrarQr,
            await config.TextoAsync(ChavesConfiguracao.NomeEstabelecimento), logotipo,
            await config.TextoAsync(ChavesConfiguracao.SimboloMoeda, "MT"),
            menu.Publico ? menu.ChavePublica : null, seccoes, menu.CorDestaque, menu.LetraGrande, prato);
    }

    /// <summary>
    /// Secções do menu pela ordem do catálogo: uma categoria aparece se está escolhida, activa e todas as de cima também; os
    /// produtos activos dela entram, menos os de fora e (se o menu o pedir) os esgotados. Secções sem produtos não aparecem.
    /// </summary>
    private async Task<(IReadOnlyList<SeccaoMenu> Seccoes, int Produtos)> ConteudoAsync(Menu menu, CancellationToken ct)
    {
        var escolhidas = menu.Categorias.Select(c => c.CategoriaId).ToHashSet();
        var ocultos = menu.ProdutosOcultos.Select(p => p.ProdutoId).ToHashSet();
        var categorias = await db.Categorias.AsNoTracking().Where(c => c.Activo)
            .OrderBy(c => c.Ordem).ThenBy(c => c.Nome)
            .Select(c => new { c.Id, c.Nome, c.Descricao, c.CategoriaPaiId })
            .ToListAsync(ct);
        var filhas = categorias.ToLookup(c => c.CategoriaPaiId);
        var visiveis = new List<(int Id, string Nome, string? Descricao, IReadOnlyList<string> Caminho)>();
        void Percorrer(int? pai, IReadOnlyList<string> caminho)
        {
            foreach (var c in filhas[pai])
            {
                if (!escolhidas.Contains(c.Id)) continue;
                visiveis.Add((c.Id, c.Nome, c.Descricao, caminho));
                Percorrer(c.Id, [.. caminho, c.Nome]);
            }
        }
        Percorrer(null, []);

        var ids = visiveis.Select(v => v.Id).ToList();
        var produtos = await db.Produtos.AsNoTracking()
            .Where(p => p.Activo && ids.Contains(p.CategoriaId) && (!menu.EsconderIndisponiveis || p.Disponivel))
            .OrderBy(p => p.Nome)
            .Select(p => new { p.Id, p.Nome, p.Descricao, p.PrecoVenda, p.ImagemUrl, p.CategoriaId })
            .ToListAsync(ct);
        var precos = menu.TabelaPrecoId is int tabela
            ? await db.PrecosProdutos.AsNoTracking().Where(p => p.TabelaPrecoId == tabela).ToDictionaryAsync(p => p.ProdutoId, p => p.Preco, ct)
            : [];
        var porCategoria = produtos.Where(p => !ocultos.Contains(p.Id)).ToLookup(p => p.CategoriaId);
        var seccoes = visiveis
            .Select(v => new SeccaoMenu(v.Id, v.Nome, v.Descricao, v.Caminho,
                [.. porCategoria[v.Id].Select(p => new ItemMenu(p.Id, p.Nome, p.Descricao, precos.GetValueOrDefault(p.Id, p.PrecoVenda), p.ImagemUrl))]))
            .Where(s => s.Itens.Count > 0)
            .ToList();
        return (seccoes, seccoes.Sum(s => s.Itens.Count));
    }

    /// <summary>O produto da caixa «Prato do dia», com o preço de hoje; nulo se não há, está inactivo ou (se o menu os esconde) esgotado.</summary>
    private async Task<ItemMenu?> PratoDoDiaAsync(Menu menu, CancellationToken ct)
    {
        if (menu.PratoDoDiaId is not int id) return null;
        var p = await db.Produtos.AsNoTracking().Where(x => x.Id == id && x.Activo && (!menu.EsconderIndisponiveis || x.Disponivel))
            .Select(x => new { x.Id, x.Nome, x.Descricao, x.PrecoVenda, x.ImagemUrl }).FirstOrDefaultAsync(ct);
        if (p is null) return null;
        var preco = menu.TabelaPrecoId is int tabela
            ? await db.PrecosProdutos.AsNoTracking().Where(x => x.TabelaPrecoId == tabela && x.ProdutoId == id).Select(x => (decimal?)x.Preco).FirstOrDefaultAsync(ct)
            : null;
        return new ItemMenu(p.Id, p.Nome, p.Descricao, preco ?? p.PrecoVenda, p.ImagemUrl);
    }

    private async Task<Menu?> PublicoAsync(string chave, CancellationToken ct) =>
        string.IsNullOrEmpty(chave) || chave.Length != 32 ? null : await CarregarAsync(m => m.ChavePublica == chave && m.Publico && m.Activo, ct);

    private Task<Menu?> CarregarAsync(System.Linq.Expressions.Expression<Func<Menu, bool>> filtro, CancellationToken ct) =>
        db.Menus.AsNoTracking().Include(m => m.Categorias).Include(m => m.ProdutosOcultos).AsSplitQuery().FirstOrDefaultAsync(filtro, ct);

    private async Task<ImagemMenu?> ImagemAsync(Guid id, CancellationToken ct) =>
        await db.ImagensProduto.AsNoTracking().Where(i => i.Id == id).Select(i => new ImagemMenu(i.Dados, i.TipoConteudo)).FirstOrDefaultAsync(ct);

    private async Task<MenuDto> ObterAsync(int id) => (await ListarAsync(true, default)).Single(m => m.Id == id);

    private async Task<(List<int> Categorias, List<int> Ocultos)> ValidarAsync(GuardarMenu dados, int? tabelaActual = null)
    {
        if (!Enum.IsDefined(dados.Modelo)) throw new RegraNegocioException("Modelo de menu desconhecido.", "modelo");
        if (!Enum.IsDefined(dados.Papel)) throw new RegraNegocioException("Tamanho de papel desconhecido.", "papel");
        var categorias = (dados.Categorias ?? []).Distinct().ToList();
        var ocultos = (dados.ProdutosOcultos ?? []).Distinct().ToList();
        if (categorias.Count == 0)
            throw new RegraNegocioException("Escolha pelo menos uma categoria para o menu.", "categorias");
        if (await db.Categorias.CountAsync(c => categorias.Contains(c.Id)) != categorias.Count)
            throw new RegraNegocioException("Categoria inexistente.", "categorias");
        if (await db.Produtos.CountAsync(p => ocultos.Contains(p.Id)) != ocultos.Count)
            throw new RegraNegocioException("Produto inexistente.", "produtosOcultos");
        if (dados.CorDestaque is { Length: > 0 } cor && !System.Text.RegularExpressions.Regex.IsMatch(cor, "^#[0-9A-Fa-f]{6}$"))
            throw new RegraNegocioException("Cor inválida (use o formato #RRGGBB).", "corDestaque");
        if (dados.PratoDoDiaId is int prato && !await db.Produtos.AnyAsync(p => p.Id == prato && p.Activo))
            throw new RegraNegocioException("O prato do dia não existe ou está desactivado.", "pratoDoDiaId");
        if (dados.TabelaPrecoId is int t && t != tabelaActual && !await db.TabelasPreco.AnyAsync(x => x.Id == t && x.Activo))
            throw new RegraNegocioException("A tabela de preço não existe ou está desactivada.", "tabelaPrecoId");
        return (categorias, ocultos);
    }

    private static void Aplicar(Menu menu, GuardarMenu dados, string nome)
    {
        menu.Nome = nome;
        menu.Titulo = Limpar(dados.Titulo);
        menu.Rodape = Limpar(dados.Rodape);
        menu.Modelo = dados.Modelo;
        menu.Papel = dados.Papel;
        menu.MostrarDescricoes = dados.MostrarDescricoes;
        menu.MostrarFotografias = dados.MostrarFotografias;
        menu.MostrarQr = dados.MostrarQr;
        menu.EsconderIndisponiveis = dados.EsconderIndisponiveis;
        menu.TabelaPrecoId = dados.TabelaPrecoId;
        menu.Publico = dados.Publico;
        menu.CorDestaque = string.IsNullOrWhiteSpace(dados.CorDestaque) ? null : dados.CorDestaque.Trim().ToUpperInvariant();
        menu.LetraGrande = dados.LetraGrande;
        menu.PratoDoDiaId = dados.PratoDoDiaId;
    }

    private static object Resumo(Menu menu, int categorias, int ocultos) => new
    {
        menu.Nome, Modelo = menu.Modelo.ToString(), Papel = menu.Papel.ToString(), menu.TabelaPrecoId, menu.Publico,
        menu.CorDestaque, menu.LetraGrande, menu.PratoDoDiaId,
        Categorias = categorias, ProdutosOcultos = ocultos,
    };

    private static string NovaChave() => Convert.ToHexString(RandomNumberGenerator.GetBytes(16)).ToLowerInvariant();

    private static string? Limpar(string? s) => string.IsNullOrWhiteSpace(s) ? null : s.Trim();
}
