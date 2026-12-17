using LAMGestRestaurant.Domain.Comum;

namespace LAMGestRestaurant.Domain.Catalogo;

/// <summary>Aspecto do menu: o conteúdo é o mesmo, muda só o desenho.</summary>
/// <remarks>Guardado como texto: os novos acrescentam-se no fim.</remarks>
public enum ModeloMenu { Classico, Escuro, Fotografias, Cafe, Ecra, Minimalista, Giz, Costa, Rustico, Jornal, Triptico, BarraLateral, ListaPrecos, FotosLista, Gourmet, Capulana, Bistro }

/// <summary>Tamanho da folha (ou ecrã 16:9, para um televisor).</summary>
public enum PapelMenu { A4, A5, A3, Ecra }

/// <summary>
/// Menu do restaurante (ex.: «Almoço», «Bar»): escolhe as categorias que aparecem e os produtos que ficam de fora. É gerado na
/// hora com os preços do catálogo (ou de uma tabela de preço), por isso nunca mostra um preço antigo. Com <see cref="Publico"/>,
/// pode ser aberto sem sessão pelo endereço com a <see cref="ChavePublica"/> (QR nas mesas, televisor). Não se apaga: desactiva-se.
/// </summary>
public class Menu : EntidadeAuditavel, IDesactivavel
{
    public string Nome { get; set; } = string.Empty;
    /// <summary>Texto por baixo do nome do estabelecimento (ex.: «Ementa de jantar»).</summary>
    public string? Titulo { get; set; }
    /// <summary>Nota no fim do menu (ex.: «Preços em MT, IVA incluído»).</summary>
    public string? Rodape { get; set; }
    public ModeloMenu Modelo { get; set; } = ModeloMenu.Classico;
    public PapelMenu Papel { get; set; } = PapelMenu.A4;
    public bool MostrarDescricoes { get; set; } = true;
    public bool MostrarFotografias { get; set; }
    public bool MostrarQr { get; set; }
    /// <summary>Esconde os produtos marcados como esgotados (indisponíveis) no POS.</summary>
    public bool EsconderIndisponiveis { get; set; } = true;
    /// <summary>Preços de uma tabela de preço (vazio = preço normal); produto sem preço na tabela mostra o preço normal.</summary>
    public int? TabelaPrecoId { get; set; }
    public TabelaPreco? TabelaPreco { get; set; }
    /// <summary>Pode ser aberto sem sessão (QR, televisor) pelo endereço com a chave.</summary>
    public bool Publico { get; set; }
    /// <summary>Chave do endereço público (32 caracteres); trocá-la invalida os QR antigos.</summary>
    public string ChavePublica { get; set; } = string.Empty;
    /// <summary>Cor de destaque no lugar da do modelo («#RRGGBB»; vazio = a do modelo).</summary>
    public string? CorDestaque { get; set; }
    /// <summary>Letra maior (menus de parede, A3).</summary>
    public bool LetraGrande { get; set; }
    /// <summary>Ajusta o tamanho da letra à folha: encolhe um pouco para caber em menos páginas, ou cresce quando sobra espaço.</summary>
    public bool AjustarPagina { get; set; }
    /// <summary>
    /// O primeiro dos <see cref="PratosDoDia"/> (vazio = nenhum). Era o único prato do dia antes de haver vários; continua
    /// preenchido para quem ainda o lê.
    /// </summary>
    public int? PratoDoDiaId { get; set; }
    public bool Activo { get; set; } = true;
    public List<MenuCategoria> Categorias { get; set; } = [];
    public List<MenuProdutoOculto> ProdutosOcultos { get; set; } = [];
    /// <summary>Produtos da caixa «Prato(s) do dia» no topo, pela <see cref="MenuPratoDoDia.Ordem"/>.</summary>
    public List<MenuPratoDoDia> PratosDoDia { get; set; } = [];

    /// <summary>Máximo de pratos do dia num menu (a caixa não pode tomar o menu todo).</summary>
    public const int MaxPratosDoDia = 6;
}

/// <summary>Produto na caixa «Prato(s) do dia» de um menu; <see cref="Ordem"/> 0 = o primeiro.</summary>
public class MenuPratoDoDia : Entidade
{
    public int MenuId { get; set; }
    public int ProdutoId { get; set; }
    public int Ordem { get; set; }
}

/// <summary>Categoria (ou subcategoria) que aparece no menu.</summary>
public class MenuCategoria : Entidade
{
    public int MenuId { get; set; }
    public int CategoriaId { get; set; }
}

/// <summary>Produto que não aparece no menu, mesmo estando numa categoria escolhida.</summary>
public class MenuProdutoOculto : Entidade
{
    public int MenuId { get; set; }
    public int ProdutoId { get; set; }
}
