using System.Globalization;
using LAMGestRestaurant.Licenciamento;

namespace LAMGest.GeradorLicencas;

internal static class Program
{
    /// <summary>
    /// Sem argumentos: abre o gerador. Linha de comandos (automatização e verificação):
    /// --criar-chaves &lt;ficheiro da chave pública&gt;  cria a chave deste computador e grava a pública;
    /// --chave-publica &lt;ficheiro&gt;  grava a chave pública actual (para confirmar que é a embutida no sistema);
    /// --emitir &lt;nome&gt; &lt;nuit&gt; &lt;aaaa-mm-dd&gt; &lt;ficheiro&gt;  emite uma licença e grava-a no ficheiro.
    /// --pasta &lt;dir&gt; (primeiro argumento) usa outra pasta de dados.
    /// </summary>
    [STAThread]
    private static int Main(string[] args)
    {
        var pasta = ArmazemLicencas.PastaPadrao;
        if (args is ["--pasta", var p, .. var resto])
        {
            pasta = p;
            args = resto;
        }
        // A captura usa uma chave de exemplo; tudo o resto só emite licenças que a chave embutida no sistema aceita.
        var armazem = args is ["--captura", ..] ? new ArmazemLicencas(pasta)
            : new ArmazemLicencas(pasta, ChavesLicenca.ExportarPublica(ChavesLicenca.PublicaEmbutida()));
        // O gerador e a emissão pela linha de comandos só abrem com o código de acesso (a chave pública e a captura de ecrã não o pedem).
        if (args is [] or ["--emitir", ..] or ["--criar-chaves", ..])
        {
            ApplicationConfiguration.Initialize();
            using var janelaCodigo = new JanelaCodigo();
            if (janelaCodigo.ShowDialog() != DialogResult.OK)
                return 3;
        }
        try
        {
            switch (args)
            {
                case ["--criar-chaves", var ficheiro]:
                    File.WriteAllText(ficheiro, armazem.CriarChave());
                    return 0;
                case ["--chave-publica", var ficheiro]:
                    File.WriteAllText(ficheiro, armazem.ChavePublica());
                    return 0;
                case ["--emitir", var nome, var nuit, var ate, var ficheiro]:
                    var l = armazem.Emitir(nome, nuit, DateOnly.ParseExact(ate, "yyyy-MM-dd", CultureInfo.InvariantCulture), DateOnly.FromDateTime(DateTime.Today));
                    File.WriteAllText(ficheiro, l.Texto);
                    return 0;
                case ["--captura", var imagem]:
                    // Verificação visual: janela com dados de exemplo (use com --pasta numa pasta temporária). Usa uma base de testes
                    // (LAMGEST_TESTES_SQL ou .\SYSON) que apaga no fim.
                    ApplicationConfiguration.Initialize();
                    if (!armazem.TemChave)
                        armazem.CriarChave();
                    var hoje = DateOnly.FromDateTime(DateTime.Today);
                    var teste = new BaseLicencas(new LigacaoBase(Environment.GetEnvironmentVariable("LAMGEST_TESTES_SQL") ?? @".\SYSON", "LAMGestLicencas_Captura_Testes"), "LAMCOMPANY\\operador");
                    try
                    {
                        teste.Preparar();
                        var sol = teste.CriarCliente("Restaurante Sol Nascente", "400123456", "84 000 0000", Plano.Mensal, 2500m, null);
                        teste.RegistarPagamento(armazem, sol, hoje.AddMonths(-1), 2500m, 1, "M-Pesa 1", hoje);
                        teste.RegistarPagamento(armazem, sol, hoje, 2500m, 1, "M-Pesa 2", hoje);
                        var mare = teste.CriarCliente("Bar Maré Alta", "400765432", null, Plano.Trimestral, 3000m, null);
                        teste.EmitirSemPagamento(armazem, mare, hoje.AddDays(-1), "Período de teste", hoje.AddDays(-30));
                        var lua = teste.CriarCliente("Pizzaria Lua", "400111222", null, Plano.Mensal, 2000m, null);
                        teste.EmitirSemPagamento(armazem, lua, hoje.AddDays(5), "Período de teste", hoje);
                        teste.MudarEstado(lua, EstadoCliente.Suspenso, "Falta de pagamento");
                        var praia = teste.CriarCliente("Zona Praia", "400333444", null, Plano.Semestral, 2500m, null);
                        teste.RegistarPagamento(armazem, praia, hoje, 15000m, 6, "Transferência", hoje);
                        teste.MudarPlano(armazem, praia, Plano.Quinzenal, 2600m, ja: true, hoje);
                        teste.MudarEstado(praia, EstadoCliente.Cancelado, "Restaurante fechou", bloquear: true);
                        using var janela = new JanelaPrincipal(armazem, teste) { StartPosition = FormStartPosition.Manual, Location = new Point(-3000, -3000), ShowInTaskbar = false };
                        janela.Show();
                        janela.SeleccionarPrimeiro();
                        foreach (var (separador, sufixo) in new[] { (0, ""), (1, "-pagamentos"), (2, "-licencas"), (3, "-acesso-remoto") })
                        {
                            janela.MostrarSeparador(separador);
                            Application.DoEvents();
                            using var bmp = new Bitmap(janela.Width, janela.Height);
                            janela.DrawToBitmap(bmp, new Rectangle(Point.Empty, janela.Size));
                            bmp.Save(Path.ChangeExtension(imagem, null) + sufixo + ".png", System.Drawing.Imaging.ImageFormat.Png);
                        }
                        janela.SeleccionarCliente(praia);
                        foreach (var (separador, sufixo) in new[] { (0, "-cancelado"), (1, "-cancelado-pagamentos"), (2, "-cancelado-licencas"), (4, "-cancelado-historico") })
                        {
                            janela.MostrarSeparador(separador);
                            Application.DoEvents();
                            using var bmp = new Bitmap(janela.Width, janela.Height);
                            janela.DrawToBitmap(bmp, new Rectangle(Point.Empty, janela.Size));
                            bmp.Save(Path.ChangeExtension(imagem, null) + sufixo + ".png", System.Drawing.Imaging.ImageFormat.Png);
                        }
                        // Acesso remoto: com a conta Cloudflare de exemplo (token fictício), antes e depois de criar o link.
                        ContaCloudflare.Criar("lamgest.co.mz", "0123456789abcdef0123456789abcdef", "token-de-exemplo-nao-e-real", ContaCloudflare.PortaPadrao).Gravar(pasta);
                        void FotoRemoto(string sufixo)
                        {
                            janela.SeleccionarCliente(sol);
                            janela.MostrarSeparador(3);
                            Application.DoEvents();
                            using var bmp = new Bitmap(janela.Width, janela.Height);
                            janela.DrawToBitmap(bmp, new Rectangle(Point.Empty, janela.Size));
                            bmp.Save(Path.ChangeExtension(imagem, null) + sufixo + ".png", System.Drawing.Imaging.ImageFormat.Png);
                        }
                        FotoRemoto("-acesso-remoto-pronto");
                        teste.RegistarAcessoRemoto(sol, new TunelRestaurante("exemplo", "restaurante-sol-nascente.lamgest.co.mz", "-"));
                        FotoRemoto("-acesso-remoto-link");
                    }
                    finally
                    {
                        teste.ApagarBaseDeTestes();
                    }
                    // Janelas pequenas: fotografadas e fechadas logo que aparecem.
                    void Fotografar(string sufixo, Action abrir)
                    {
                        using var relogio = new System.Windows.Forms.Timer { Interval = 700 };
                        relogio.Tick += (_, _) =>
                        {
                            relogio.Stop();
                            if (Application.OpenForms.Cast<Form>().LastOrDefault() is not { } f)
                                return;
                            using var bmp = new Bitmap(f.Width, f.Height);
                            f.DrawToBitmap(bmp, new Rectangle(Point.Empty, f.Size));
                            bmp.Save(Path.ChangeExtension(imagem, null) + sufixo + ".png", System.Drawing.Imaging.ImageFormat.Png);
                            f.DialogResult = DialogResult.Cancel;
                        };
                        relogio.Start();
                        abrir();
                    }
                    Fotografar("-ligacao", () => Dialogos.Ligacao(null, null));
                    var exemplo = new ClienteResumo(1, "Restaurante Sol Nascente", "400123456", null, Plano.Trimestral, 2500m, EstadoCliente.Activo, null, hoje.AddDays(5), hoje);
                    Fotografar("-pagamento", () => Dialogos.Pagamento(null!, exemplo));
                    Fotografar("-pagamento-quinzenal", () => Dialogos.Pagamento(null!, exemplo with { Plano = Plano.Quinzenal }));
                    var semestral = exemplo with { Plano = Plano.Semestral, ValidaAte = hoje.AddDays(99) };
                    Fotografar("-mudar-plano", () => Dialogos.MudarPlano(null!, semestral, hoje, p => p.ToString()));
                    Fotografar("-mudar-plano-ja", () => Dialogos.MudarPlano(null!, semestral, hoje, p => p.ToString(), ja: true));
                    Fotografar("-reactivar", () => Dialogos.MotivoComOpcoes(null!, "Reactivar o contrato de «Restaurante Sol Nascente»",
                        "Plano mensal, última licença até 01/12/2026. O cliente volta a poder receber licenças; o histórico mantém-se.",
                        ["Reactivar e registar já o pagamento", "Só reactivar"]));
                    Fotografar("-motivo", () => Dialogos.Texto(null!, "Suspender «Restaurante Sol Nascente»", "Motivo (ex.: falta de pagamento de Novembro). O gerador deixa de emitir licenças para este cliente."));
                    Fotografar("-sem-pagamento", () => Dialogos.SemPagamento(null!, exemplo));
                    Fotografar("-sem-pagamento-curta", () => Dialogos.SemPagamento(null!, semestral));
                    Fotografar("-conta-cloudflare", () => Dialogos.ContaCloudflare(null!, ContaCloudflare.Ler(pasta), _ => null));
                    return 0;
                case []:
                    break;
                default:
                    return 2;
            }
        }
        catch (Exception ex) when (ex is InvalidOperationException or ArgumentException or IOException)
        {
            Console.Error.WriteLine(ex.Message);
            return 1;
        }

        if (!armazem.TemChave && !PrimeiraUtilizacao(armazem))
            return 0;
        if (armazem.TemChave && !armazem.ChaveLegivel)
            ChaveIlegivel(armazem);
        if (AbrirBase(armazem) is not { } baseLicencas)
            return 0;
        Application.Run(new JanelaPrincipal(armazem, baseLicencas));
        return 0;
    }

    /// <summary>
    /// Liga à base das licenças (pergunta a instância na primeira vez) e cria-a se for preciso. Com a base ainda vazia e o registo
    /// antigo (registo.json) com licenças, importa-as.
    /// </summary>
    private static BaseLicencas? AbrirBase(ArmazemLicencas armazem)
    {
        var ligacao = LigacaoBase.Ler(armazem.Pasta) ?? Dialogos.Ligacao(null, null);
        while (ligacao is not null)
        {
            try
            {
                var b = new BaseLicencas(ligacao);
                b.Preparar();
                ligacao.Gravar(armazem.Pasta);
                if (!b.TemLicencas() && armazem.Registo().Count > 0)
                {
                    var n = b.Importar(armazem.Registo());
                    MessageBox.Show($"{n} licenças do registo antigo foram importadas para a base {b.NomeBase}.\n\n" +
                        "Preencha em cada cliente o plano e o valor por mês.", "LAMGest — Licenças", MessageBoxButtons.OK, MessageBoxIcon.Information);
                }
                return b;
            }
            catch (Exception ex) when (ex is Microsoft.Data.SqlClient.SqlException or ArgumentException or InvalidOperationException
                                           or System.Security.Cryptography.CryptographicException or FormatException)
            {
                // Volta à janela da ligação com o motivo (ex.: sem permissão para criar a base → entrar com o sa).
                ligacao = Dialogos.Ligacao(null, ligacao, "Não consegui abrir a base de dados das licenças: " + BaseLicencas.ExplicarErro(ex));
            }
        }
        return null;
    }

    /// <summary>
    /// A chave existe mas já não abre com esta conta do Windows: explica e oferece repor a cópia (.pem). Sem a cópia, o gerador abre na
    /// mesma (para consultar clientes e pagamentos), mas não emite licenças até a chave ser reposta (menu Chave).
    /// </summary>
    private static void ChaveIlegivel(ArmazemLicencas armazem)
    {
        if (MessageBox.Show(ArmazemLicencas.MensagemChaveIlegivel + "\n\nRepor agora a partir da cópia de segurança (.pem)?",
                "LAMGest — Gerador de licenças", MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
            return;
        while (true)
        {
            using var dialogo = new OpenFileDialog { Filter = "Cópia da chave (*.pem)|*.pem" };
            if (dialogo.ShowDialog() != DialogResult.OK || Palavra.Pedir(null!, "Palavra-passe da cópia:", false) is not { } senha)
                return;
            try
            {
                armazem.ImportarCopia(dialogo.FileName, senha);
                MessageBox.Show("Chave reposta. Já pode emitir licenças.", "LAMGest — Gerador de licenças", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            catch (InvalidOperationException ex)
            {
                MessageBox.Show(ex.Message, "LAMGest — Gerador de licenças", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
    }

    /// <summary>Sem chave neste computador: repor uma cópia (normal) ou criar uma chave nova (só na primeira instalação do fabricante).</summary>
    private static bool PrimeiraUtilizacao(ArmazemLicencas armazem)
    {
        var resposta = MessageBox.Show(
            "Este computador ainda não tem a chave de assinatura das licenças.\n\n" +
            "Sim — repor a partir de uma cópia de segurança (.pem).\n" +
            "Não — criar uma chave NOVA (só se for a primeira vez: o sistema LAMGest tem de ser compilado com a nova chave pública, " +
            "e as licenças assinadas com outra chave deixam de servir).",
            "LAMGest — Gerador de licenças", MessageBoxButtons.YesNoCancel, MessageBoxIcon.Question);
        try
        {
            if (resposta == DialogResult.Yes)
            {
                using var dialogo = new OpenFileDialog { Filter = "Cópia da chave (*.pem)|*.pem" };
                if (dialogo.ShowDialog() != DialogResult.OK || Palavra.Pedir(null!, "Palavra-passe da cópia:", false) is not { } senha)
                    return false;
                armazem.ImportarCopia(dialogo.FileName, senha);
                return true;
            }
            if (resposta == DialogResult.No)
            {
                var publica = armazem.CriarChave();
                Clipboard.SetText(publica);
                MessageBox.Show("Chave criada. A chave pública foi copiada: grave-a em backend\\LAMGestRestaurant.Licenciamento\\chave-publica.txt e volte a gerar o Setup.\n\n" +
                    "Faça já uma cópia de segurança (menu Chave).", "LAMGest — Gerador de licenças", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return true;
            }
        }
        catch (InvalidOperationException ex)
        {
            MessageBox.Show(ex.Message, "LAMGest — Gerador de licenças", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return false;
    }
}
