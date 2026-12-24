using LAMGestRestaurant.Application.Comum;
using LAMGestRestaurant.Application.Stock;
using LAMGestRestaurant.Domain.Comum;
using Microsoft.EntityFrameworkCore;

namespace LAMGestRestaurant.Application.Catalogo;

/// <summary>Formato e validação de uma coluna do modelo Excel. <see cref="Codigo"/>: texto sem repetidos (vermelho se repetir).</summary>
public enum TipoColunaModelo { Texto, Codigo, CodigoBarras, Valor, Quantidade, Numero }

/// <summary>
/// Coluna do modelo Excel. <paramref name="Lista"/>: valores a escolher; com <paramref name="ListaAberta"/> pode escrever-se outro
/// (ex.: categoria nova); com <paramref name="ListaFixa"/> só valem esses (Sim/Não); sem nenhuma, o Excel avisa mas deixa continuar. <paramref name="Maximo"/>: caracteres ou maior número.
/// </summary>
public sealed record ColunaModelo(string Titulo, bool Obrigatoria, double Largura, TipoColunaModelo Tipo, string Descricao, string Regras, string Exemplo,
    decimal? Maximo = null, IReadOnlyList<string>? Lista = null, bool ListaAberta = false, bool ListaFixa = false);

/// <summary>Conteúdo do modelo. <paramref name="Exemplos"/>: linhas preenchidas, valores pelo título da coluna (texto ou decimal).</summary>
public sealed record ModeloImportacao(string Folha, int Linhas, IReadOnlyList<ColunaModelo> Colunas, IReadOnlyList<string> Instrucoes,
    IReadOnlyList<IReadOnlyDictionary<string, object>> Exemplos);

/// <summary>Escrita do modelo de importação num ficheiro Excel (.xlsx).</summary>
public interface IEscritorModeloImportacao
{
    byte[] Escrever(ModeloImportacao modelo);
}

public sealed partial class ServicoImportacaoProdutos
{
    /// <summary>
    /// Modelo Excel com os dados deste sistema: uma coluna por tabela de preço activa e listas com as categorias, taxas, unidades,
    /// armazéns e impressoras que existem no momento.
    /// </summary>
    public async Task<byte[]> ModeloAsync(CancellationToken ct)
    {
        var categorias = await db.Categorias.AsNoTracking().Where(c => c.Activo).OrderBy(c => c.Nome).Select(c => new { c.Nome, c.CategoriaPaiId }).ToListAsync(ct);
        var taxas = await db.TaxasImposto.AsNoTracking().Where(t => t.Activo).OrderByDescending(t => t.Percentagem).ThenBy(t => t.Nome).Select(t => t.Nome).ToListAsync(ct);
        var unidades = await db.UnidadesMedida.AsNoTracking().Where(u => u.Activo).OrderBy(u => u.Codigo).Select(u => u.Codigo).ToListAsync(ct);
        var armazens = await db.Armazens.AsNoTracking().Where(a => a.Activo).OrderBy(a => a.Nome).Select(a => a.Nome).ToListAsync(ct);
        var impressoras = await db.Impressoras.AsNoTracking()
            .Where(i => i.Activo && i.Funcao != FuncaoImpressora.Caixa && i.Funcao != FuncaoImpressora.Etiquetas).OrderBy(i => i.Nome).Select(i => i.Nome).ToListAsync(ct);
        var tabelas = await db.TabelasPreco.AsNoTracking().Where(t => t.Activo).OrderBy(t => t.Nome).Select(t => t.Nome).ToListAsync(ct);
        var padrao = (await ServicoMudancaUnidade.PadraoAsync(db, ct))?.Codigo ?? "un";

        string[] simNao = ["Sim", "Não"];
        ColunaModelo SimOuNao(string titulo, string descricao, string exemplo) => new(titulo, false, 12, TipoColunaModelo.Texto, descricao, "Sim ou Não.", exemplo, Lista: simNao, ListaFixa: true);

        List<ColunaModelo> colunas =
        [
            new(TCodigo, true, 14, TipoColunaModelo.Codigo, "Código interno do produto.", "Até 30 caracteres: letras, algarismos e . _ -  Não pode repetir.", "P0001", 30),
            new(TBarras, false, 18, TipoColunaModelo.CodigoBarras, "Número lido pelo leitor no POS. Escreva GERAR para o sistema criar um código EAN-13 interno, como o botão «Gerar» do produto.",
                "Até 50 caracteres: letras, algarismos e -  Não pode repetir (GERAR pode).", "7891234567890 ou GERAR", 50),
            new(TNome, true, 34, TipoColunaModelo.Texto, "Nome que aparece no POS e nos documentos.", "Até 150 caracteres.", "Frango grelhado", 150),
            new(TDescricao, false, 34, TipoColunaModelo.Texto, "Texto livre.", "Até 1000 caracteres.", "Meio frango com batata frita", 1000),
            new(TCategoria, true, 20, TipoColunaModelo.Texto, "Categoria principal: escolha da lista ou escreva uma nova, sempre da mesma forma. Se não existir, é criada.", "Até 100 caracteres.", "Pratos", 100,
                categorias.Where(c => c.CategoriaPaiId is null).Select(c => c.Nome).ToList(), true),
            new(TSubcategoria, false, 20, TipoColunaModelo.Texto, "Subcategoria dentro da categoria. Se não existir nessa categoria, é criada.", "Até 100 caracteres.", "Grelhados", 100,
                categorias.Where(c => c.CategoriaPaiId is not null).Select(c => c.Nome).ToList(), true),
            new(TTipo, true, 13, TipoColunaModelo.Texto, "Tipo de produto.", "Restaurante, Bar ou Outro.", "Restaurante", Lista: ["Restaurante", "Bar", "Outro"], ListaFixa: true),
            new(TPreco, true, 15, TipoColunaModelo.Valor, "Preço de venda com imposto incluído.", "Número, zero ou positivo, até 2 casas decimais.", "450,50", MaximoValor),
            .. tabelas.Select(t => new ColunaModelo(TituloTabela(t), false, 15, TipoColunaModelo.Valor, $"Preço na tabela «{t}», com imposto incluído. Vazio = preço de venda.",
                "Número, zero ou positivo, até 2 casas decimais. Não altere o título.", "500,00", MaximoValor)),
            new(TCusto, false, 13, TipoColunaModelo.Valor, "Custo unitário. Vazio = 0.", "Número, zero ou positivo.", "180,00", MaximoValor),
            new(TTaxa, false, 15, TipoColunaModelo.Texto, "Nome da taxa, igual ao de Configurações → Geral. Vazio = sem taxa.", "Escolha da lista.", taxas.FirstOrDefault() ?? "", Lista: taxas),
            SimOuNao(TCozinha, "Se é preparado na cozinha ou no bar. Vazio = Sim.", "Sim"),
            SimOuNao(TDisponivel, "Se pode ser vendido já. Vazio = Sim.", "Sim"),
            SimOuNao(TControla, "Se a venda baixa o stock. Vazio = Sim.", "Sim"),
            new(TStock, false, 13, TipoColunaModelo.Quantidade, "Quantidade em armazém, na unidade do produto. Vazio = sem entrada inicial.", "Número, zero ou positivo, até 3 casas decimais. Só se controla stock.", "24", MaximoQuantidade),
            new(TMinimo, false, 13, TipoColunaModelo.Quantidade, "Quantidade que dispara o alerta de stock baixo. Vazio = 0.", "Número, zero ou positivo. Só se controla stock.", "6", MaximoQuantidade),
            new(TUnidade, false, 12, TipoColunaModelo.Texto, $"Código ou nome da unidade de Stock → Unidades. Vazio = {padrao}.", "Escolha da lista.", padrao, Lista: unidades),
            new(TArmazem, false, 20, TipoColunaModelo.Texto, "Armazém do produto: usado quando o centro de produção não define armazém. Vazio = principal.", "Escolha da lista.", armazens.FirstOrDefault() ?? "", Lista: armazens),
            SimOuNao(TPedeQuantidade, "Se o POS pede a quantidade ao lançar (vendido a peso: unidade kg e Sim). Vazio = Não.", "Não"),
            SimOuNao(TPedePreco, "Preço livre: se o POS pede o preço ao lançar, com o preço de venda como sugestão. Vazio = Não.", "Não"),
            new(TBalanca, false, 13, TipoColunaModelo.Numero, "Código do produto na balança (PLU), lido das etiquetas com peso ou preço.", "Número de 1 a 999999. Não pode repetir.", "12", MaximoBalanca),
            new(TImpressora, false, 22, TipoColunaModelo.Texto, "Impressora que imprime os pedidos deste produto. Vazio = a da categoria.",
                impressoras.Count > 0 ? "Escolha da lista." : "Ainda não há impressoras de Bar ou Cozinha em Configurações → Impressoras: deixe vazio.", impressoras.FirstOrDefault() ?? "", Lista: impressoras),
        ];

        List<string> instrucoes =
        [
            $"Preencha só a folha «{Folha}», uma linha por produto, a partir da linha 2 (até {LinhasMaximas} produtos).",
            "Não altere os títulos da linha 1: uma coluna com outro título é ignorada (o sistema avisa quais são).",
            "Este modelo traz as categorias, taxas, unidades, armazéns, impressoras e tabelas de preço que existiam quando foi descarregado. Se mudar alguma no sistema, descarregue-o de novo.",
            "Escreva os números sem o «MT»; use o separador decimal do seu Excel (ex.: 450,50).",
            "Veja a folha «Exemplos» para saber como fica uma linha preenchida. Essa folha não conta como dados.",
            "Um código repetido fica a vermelho (excepto GERAR): corrija-o antes de usar o ficheiro.",
            "A importação só cria produtos novos: um código que já exista no sistema é recusado.",
            "No LAMGest, em Produtos → Importar Excel, carregue o ficheiro: o sistema mostra os erros de cada linha e só grava quando não houver nenhum.",
        ];

        var (taxa, kg) = (taxas.FirstOrDefault(), unidades.FirstOrDefault(u => string.Equals(u, "kg", StringComparison.OrdinalIgnoreCase)));
        List<Dictionary<string, object>> exemplos =
        [
            new() { [TCodigo] = "P0001", [TBarras] = GerarBarras, [TNome] = "Frango grelhado", [TDescricao] = "Meio frango com batata frita", [TCategoria] = "Pratos", [TSubcategoria] = "Grelhados",
                [TTipo] = "Restaurante", [TPreco] = 450.5m, [TCusto] = 180m, [TCozinha] = "Sim", [TDisponivel] = "Sim", [TControla] = "Não" },
            new() { [TCodigo] = "P0002", [TBarras] = "7891234567890", [TNome] = "Água mineral 500 ml", [TCategoria] = "Bebidas", [TTipo] = "Bar", [TPreco] = 50m, [TCusto] = 20m,
                [TCozinha] = "Não", [TDisponivel] = "Sim", [TControla] = "Sim", [TStock] = 24m, [TMinimo] = 6m, [TUnidade] = padrao },
            new() { [TCodigo] = "P0003", [TNome] = "Serviço de aluguer de sala", [TCategoria] = "Serviços", [TTipo] = "Outro", [TPreco] = 1000m, [TCozinha] = "Não", [TControla] = "Não", [TPedePreco] = "Sim" },
        ];
        if (kg is not null)
            exemplos.Add(new() { [TCodigo] = "P0004", [TNome] = "Carne de vaca (kg)", [TCategoria] = "Talho", [TTipo] = "Outro", [TPreco] = 620m, [TCusto] = 480m, [TCozinha] = "Não",
                [TControla] = "Sim", [TStock] = 12.5m, [TMinimo] = 2m, [TUnidade] = kg, [TPedeQuantidade] = "Sim", [TBalanca] = 12m });
        if (taxa is not null)
            exemplos.ForEach(e => e[TTaxa] = taxa);
        foreach (var t in tabelas)
            exemplos[0].TryAdd(TituloTabela(t), 500m);

        // Uma tabela com o nome de outra coluna (ex.: «de venda») não a repete.
        var unicas = colunas.DistinctBy(c => c.Titulo, StringComparer.OrdinalIgnoreCase).ToList();
        return escritor.Escrever(new ModeloImportacao(Folha, LinhasMaximas, unicas, instrucoes, exemplos));
    }
}
