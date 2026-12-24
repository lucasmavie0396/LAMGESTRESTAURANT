using ClosedXML.Excel;
using LAMGestRestaurant.Application.Catalogo;

namespace LAMGestRestaurant.Infrastructure.Importacao;

/// <summary>
/// Escreve o modelo de importação: folha a preencher (com listas e validações), «Instruções», «Exemplos» e a folha escondida
/// «Listas», de onde saem os valores a escolher.
/// </summary>
public sealed class EscritorModeloImportacao : IEscritorModeloImportacao
{
    private const int MaximoTitulo = 32, MaximoMensagem = 255; // limites do Excel nas mensagens de validação
    private static readonly XLColor Azul = XLColor.FromHtml("#1E3A8A"), Cinzento = XLColor.FromHtml("#64748B"), Vermelho = XLColor.FromHtml("#FECACA"), Linha = XLColor.FromHtml("#CBD5E1");

    public byte[] Escrever(ModeloImportacao modelo)
    {
        using var livro = new XLWorkbook();
        var dados = livro.AddWorksheet(modelo.Folha);
        var instrucoes = livro.AddWorksheet("Instruções");
        var exemplos = livro.AddWorksheet("Exemplos");
        var listas = livro.AddWorksheet("Listas");
        listas.Hide();
        dados.SetTabColor(Azul);

        Cabecalho(dados, modelo.Colunas);
        for (var n = 1; n <= modelo.Colunas.Count; n++)
            Validar(dados.Range(2, n, modelo.Linhas + 1, n), modelo.Colunas[n - 1], listas, n);
        dados.Range(1, 1, modelo.Linhas + 1, modelo.Colunas.Count).SetAutoFilter();

        Cabecalho(exemplos, modelo.Colunas);
        for (var l = 0; l < modelo.Exemplos.Count; l++)
            for (var n = 1; n <= modelo.Colunas.Count; n++)
                if (modelo.Exemplos[l].TryGetValue(modelo.Colunas[n - 1].Titulo, out var valor))
                {
                    if (valor is decimal numero) exemplos.Cell(l + 2, n).SetValue(numero);
                    else exemplos.Cell(l + 2, n).SetValue((string)valor);
                }

        Instrucoes(instrucoes, modelo);
        dados.SetTabActive();
        using var destino = new MemoryStream();
        livro.SaveAs(destino);
        return destino.ToArray();
    }

    private static void Cabecalho(IXLWorksheet folha, IReadOnlyList<ColunaModelo> colunas)
    {
        for (var n = 1; n <= colunas.Count; n++)
        {
            var c = colunas[n - 1];
            var coluna = folha.Column(n);
            coluna.Width = c.Largura;
            coluna.Style.NumberFormat.Format = c.Tipo switch
            {
                TipoColunaModelo.Valor => "#,##0.00",
                TipoColunaModelo.Quantidade => "#,##0.###",
                TipoColunaModelo.Numero => "0",
                _ => "@", // texto: os códigos não perdem os zeros à esquerda
            };
            Titulo(folha.Cell(1, n).SetValue(c.Titulo), c.Obrigatoria ? Azul : Cinzento);
        }
        folha.Row(1).Height = 32;
        folha.SheetView.FreezeRows(1);
    }

    private static void Titulo(IXLCell celula, XLColor fundo)
    {
        celula.Style.Font.SetBold().Font.SetFontColor(XLColor.White).Fill.SetBackgroundColor(fundo);
        celula.Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Center);
    }

    private static void Validar(IXLRange zona, ColunaModelo c, IXLWorksheet listas, int n)
    {
        var primeira = zona.FirstCell().Address.ToStringRelative();
        var coluna = zona.RangeAddress.ToStringFixed();
        var v = zona.CreateDataValidation();
        v.IgnoreBlanks = true;
        var erro = c.Regras;
        if (c.Lista is { Count: > 0 } lista)
        {
            var valores = lista.Distinct(StringComparer.OrdinalIgnoreCase).ToList();
            listas.Cell(1, n).SetValue(c.Titulo);
            for (var i = 0; i < valores.Count; i++)
                listas.Cell(i + 2, n).SetValue(valores[i]);
            v.List(listas.Range(2, n, valores.Count + 1, n), true);
            v.ShowErrorMessage = !c.ListaAberta;
            if (!c.ListaFixa)
            {
                // O sistema pode ter mudado depois de descarregar o modelo: avisa, mas deixa continuar.
                v.ErrorStyle = XLErrorStyle.Warning;
                erro = "Este valor não está na lista. Confirme que existe no sistema.";
            }
        }
        else if (c.Tipo is TipoColunaModelo.Codigo)
            v.Custom($"AND(LEN({primeira})<={c.Maximo:0},COUNTIF({coluna},{primeira})=1)");
        else if (c.Tipo is TipoColunaModelo.CodigoBarras)
            v.Custom($"AND(LEN({primeira})<={c.Maximo:0},OR(UPPER({primeira})=\"{ServicoImportacaoProdutos.GerarBarras}\",COUNTIF({coluna},{primeira})=1))");
        else if (c.Tipo is TipoColunaModelo.Numero)
            v.Custom($"AND(ISNUMBER({primeira}),{primeira}=INT({primeira}),{primeira}>=1,{primeira}<={c.Maximo:0},COUNTIF({coluna},{primeira})=1)");
        else if (c.Tipo is TipoColunaModelo.Valor or TipoColunaModelo.Quantidade)
            v.Decimal.Between(0, (double)c.Maximo!.Value);
        else
            v.TextLength.EqualOrLessThan((int)(c.Maximo ?? 200));

        v.InputTitle = v.ErrorTitle = Cortar(c.Titulo, MaximoTitulo);
        v.InputMessage = Cortar((c.Obrigatoria ? "Obrigatório. " : "") + c.Descricao, MaximoMensagem);
        v.ErrorMessage = Cortar(erro, MaximoMensagem);

        if (c.Tipo is TipoColunaModelo.Codigo or TipoColunaModelo.CodigoBarras or TipoColunaModelo.Numero)
            zona.AddConditionalFormat().WhenIsTrue($"AND({primeira}<>\"\",UPPER({primeira})<>\"{ServicoImportacaoProdutos.GerarBarras}\",COUNTIF({coluna},{primeira})>1)").Fill.SetBackgroundColor(Vermelho);
    }

    private static void Instrucoes(IXLWorksheet folha, ModeloImportacao modelo)
    {
        folha.ShowGridLines = false;
        double[] larguras = [24, 13, 58, 52, 28];
        for (var i = 0; i < larguras.Length; i++)
            folha.Column(i + 1).Width = larguras[i];
        folha.Style.Alignment.SetWrapText().Alignment.SetVertical(XLAlignmentVerticalValues.Top);
        void Seccao(int linha, string texto) => folha.Range(linha, 1, linha, 5).Merge().FirstCell().SetValue(texto).Style.Font.SetBold().Font.SetFontSize(13).Font.SetFontColor(Azul);

        folha.Range(1, 1, 1, 5).Merge().FirstCell().SetValue("Modelo de produtos — LAMGest Restaurant").Style.Font.SetBold().Font.SetFontSize(16).Font.SetFontColor(Azul);
        Seccao(3, "Como preencher");
        var l = 4;
        for (var i = 0; i < modelo.Instrucoes.Count; i++, l++)
        {
            folha.Range(l, 1, l, 5).Merge().FirstCell().SetValue($"{i + 1}. {modelo.Instrucoes[i]}");
            if (modelo.Instrucoes[i].Length > 150) folha.Row(l).Height = 30; // as células unidas não crescem sozinhas
        }
        Seccao(++l, "Cores dos títulos");
        Titulo(folha.Cell(++l, 1).SetValue("Azul escuro"), Azul);
        folha.Range(l, 2, l, 5).Merge().FirstCell().SetValue("Coluna obrigatória: não pode ficar vazia.");
        Titulo(folha.Cell(++l, 1).SetValue("Cinzento"), Cinzento);
        folha.Range(l, 2, l, 5).Merge().FirstCell().SetValue("Coluna opcional: pode ficar vazia.");
        l += 2;
        Seccao(l++, "Colunas");
        var inicio = l;
        string[] titulos = ["Coluna", "Obrigatória", "O que escrever", "Regras", "Exemplo"];
        for (var i = 0; i < titulos.Length; i++)
            Titulo(folha.Cell(l, i + 1).SetValue(titulos[i]), Azul);
        foreach (var c in modelo.Colunas)
        {
            l++;
            string[] valores = [c.Titulo, c.Obrigatoria ? "Sim" : "Não", c.Descricao, c.Regras, c.Exemplo];
            for (var i = 0; i < valores.Length; i++)
                folha.Cell(l, i + 1).SetValue(valores[i]);
            folha.Cell(l, 1).Style.Font.SetBold();
            folha.Row(l).Height = 15 * Math.Max(Math.Max(Math.Ceiling(c.Descricao.Length / 60d), Math.Ceiling(c.Regras.Length / 54d)), Math.Ceiling(c.Titulo.Length / 22d));
        }
        var tabela = folha.Range(inicio, 1, l, 5);
        tabela.Style.Border.SetInsideBorder(XLBorderStyleValues.Thin).Border.SetInsideBorderColor(Linha)
            .Border.SetOutsideBorder(XLBorderStyleValues.Thin).Border.SetOutsideBorderColor(Linha);
        folha.PageSetup.SetPageOrientation(XLPageOrientation.Landscape).FitToPages(1, 0);
        folha.PageSetup.PaperSize = XLPaperSize.A4Paper;
    }

    private static string Cortar(string texto, int maximo) => texto.Length <= maximo ? texto : texto[..(maximo - 1)] + "…";
}
