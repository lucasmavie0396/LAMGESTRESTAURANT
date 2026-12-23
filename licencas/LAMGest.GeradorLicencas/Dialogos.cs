using System.Globalization;

namespace LAMGest.GeradorLicencas;

/// <summary>Janelas pequenas do gerador: motivo, pagamento, licença sem pagamento e ligação à base.</summary>
internal static class Dialogos
{
    private static Form Janela(string titulo, int largura, int altura) => new()
    {
        Text = titulo, FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent, MinimizeBox = false, MaximizeBox = false,
        ClientSize = new Size(largura, altura), Font = new Font("Segoe UI", 9.75f), ShowInTaskbar = false,
    };

    private static (Button Ok, Button Cancelar) Botoes(Form f, int y)
    {
        var ok = new Button { Text = "OK", DialogResult = DialogResult.OK, Location = new Point(f.ClientSize.Width - 184, y), Width = 80, Height = 30 };
        var cancelar = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, Location = new Point(f.ClientSize.Width - 96, y), Width = 84, Height = 30 };
        f.Controls.AddRange([ok, cancelar]);
        f.AcceptButton = ok;
        f.CancelButton = cancelar;
        return (ok, cancelar);
    }

    private static Label Rotulo(string texto, int x, int y, int largura = 170) =>
        new() { Text = texto, Location = new Point(x, y + 4), Size = new Size(largura, 22) };

    /// <summary>Pede um texto obrigatório (motivo). Null = cancelado.</summary>
    public static string? Texto(IWin32Window dono, string titulo, string mensagem)
    {
        using var f = Janela(titulo, 520, 210);
        var m = new Label { Text = mensagem, Location = new Point(12, 12), Size = new Size(496, 90) };
        var t = new TextBox { Location = new Point(12, 110), Width = 496, MaxLength = 500 };
        f.Controls.AddRange([m, t]);
        Botoes(f, 160);
        while (f.ShowDialog(dono) == DialogResult.OK)
        {
            if (t.Text.Trim().Length >= 3)
                return t.Text.Trim();
            MessageBox.Show(f, "Indique o motivo (pelo menos 3 caracteres).", titulo, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return null;
    }

    /// <summary>Motivo e uma escolha entre duas ou mais opções (cancelar, reactivar). Null = desistiu.</summary>
    public static (string Motivo, int Opcao)? MotivoComOpcoes(IWin32Window dono, string titulo, string mensagem, string[] opcoes, int marcada = 0)
    {
        using var f = Janela(titulo, 560, 176 + opcoes.Length * 30);
        var m = new Label { Text = mensagem, Location = new Point(12, 12), Size = new Size(536, 64) };
        f.Controls.Add(m);
        var botoes = opcoes.Select((o, i) => new RadioButton { Text = o, Location = new Point(16, 80 + i * 30), Size = new Size(532, 26), Checked = i == marcada }).ToArray();
        f.Controls.AddRange(botoes);
        var y = 86 + opcoes.Length * 30;
        var t = new TextBox { Location = new Point(80, y), Width = 468, MaxLength = 500 };
        f.Controls.AddRange([Rotulo("Motivo", 12, y, 64), t]);
        Botoes(f, y + 46);
        f.Shown += (_, _) => t.Focus();
        while (f.ShowDialog(dono) == DialogResult.OK)
        {
            if (t.Text.Trim().Length >= 3)
                return (t.Text.Trim(), Math.Max(0, Array.FindIndex(botoes, b => b.Checked)));
            MessageBox.Show(f, "Indique o motivo (pelo menos 3 caracteres).", titulo, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return null;
    }

    /// <summary>Mudança de plano: plano novo, valor por mês e quando começa (no fim do período pago, ou já com uma licença mais curta).</summary>
    public static (Plano Plano, decimal ValorMensal, bool Ja)? MudarPlano(IWin32Window dono, ClienteResumo cliente, DateOnly hoje, Func<Plano, string> nomePlano, bool ja = false)
    {
        using var f = Janela($"Mudar plano de «{cliente.Nome}»", 600, 400);
        static string Dia(DateOnly d) => d.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        var planos = Enum.GetValues<Plano>().Where(p => p != cliente.Plano).ToArray();
        var pago = cliente.ValidaAte is { } v && v > hoje;
        var actual = new Label { Location = new Point(200, 16), Size = new Size(388, 22), Font = new Font("Segoe UI", 9.75f, FontStyle.Bold),
            Text = nomePlano(cliente.Plano) + (cliente.ValidaAte is { } a ? $", licença até {Dia(a)}" : ", sem licença") };
        var plano = new ComboBox { Location = new Point(200, 48), Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
        plano.Items.AddRange([.. planos.Select(nomePlano)]);
        var valor = new TextBox { Location = new Point(200, 84), Width = 160, Text = cliente.ValorMensal.ToString("0.00", CultureInfo.GetCultureInfo("pt-PT")) };
        var fim = new RadioButton { Location = new Point(16, 126), Size = new Size(572, 26), Checked = true,
            Text = pago ? "No fim do período pago (a licença actual fica como está)" : "A partir do próximo pagamento" };
        var jaAgora = new RadioButton { Location = new Point(16, 156), Size = new Size(572, 26), Text = "Já, com uma licença nova mais curta que substitui a actual" };
        var resultado = new Label { Location = new Point(16, 194), Size = new Size(572, 146), ForeColor = Color.FromArgb(30, 64, 175) };
        f.Controls.AddRange([Rotulo("Plano actual", 12, 12), actual, Rotulo("Plano novo", 12, 48), plano, Rotulo("Valor por mês (MT)", 12, 84), valor, fim, jaAgora, resultado]);
        Botoes(f, 354);
        void Actualizar()
        {
            var novo = planos[plano.SelectedIndex];
            var corte = cliente.Estado == EstadoCliente.Activo ? RegrasCobranca.FimEncurtado(cliente.ValidaAte, novo, hoje) : null;
            jaAgora.Enabled = corte is not null;
            if (corte is null)
                fim.Checked = true;
            var depois = $"Cada pagamento passa a ser de {RegrasCobranca.DescreverPeriodo(RegrasCobranca.PeriodoDe(novo).Meses, RegrasCobranca.PeriodoDe(novo).Quinzenas)}.";
            resultado.Text = jaAgora.Checked && corte is { } k
                ? $"A licença passa a terminar em {Dia(k.Fim)}. {depois}\nPor usar: {RegrasCobranca.DescreverPeriodo(k.Meses, k.Quinzenas)}, " +
                  $"{RegrasCobranca.Valor(RegrasCobranca.ValorSugerido(cliente.ValorMensal, k.Meses, k.Quinzenas))} ao valor actual por mês (só informação: a devolução ou o " +
                  "crédito combina-se com o cliente).\nO sistema do cliente tem de estar actualizado: uma versão antiga recusa a licença mais curta."
                : (pago ? $"A licença vale até {Dia(cliente.ValidaAte!.Value)}. " : "") + depois +
                  (corte is null && pago && cliente.Estado == EstadoCliente.Activo ? "\nNão dá para mudar já: até ao fim do pago não sobra nenhum período inteiro do plano novo." : "");
        }
        plano.SelectedIndexChanged += (_, _) => Actualizar();
        jaAgora.CheckedChanged += (_, _) => Actualizar();
        plano.SelectedIndex = Math.Max(0, Array.IndexOf(planos, Plano.Mensal));
        jaAgora.Checked = ja && jaAgora.Enabled;
        while (f.ShowDialog(dono) == DialogResult.OK)
        {
            if (RegrasCobranca.LerValor(valor.Text, out var mensal))
                return (planos[plano.SelectedIndex], mensal, jaAgora.Checked);
            MessageBox.Show(f, "Indique o valor por mês (ex.: 2500 ou 2500,50).", f.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return null;
    }

    /// <summary>
    /// Conta Cloudflare dos links dos restaurantes: domínio, ID da conta, token da API (vazio = manter o guardado) e porta do LAMGest.
    /// Devolve a conta já verificada na Cloudflare (null = cancelado).
    /// </summary>
    public static ContaCloudflare? ContaCloudflare(IWin32Window dono, ContaCloudflare? actual, Func<ContaCloudflare, string?> verificar)
    {
        using var f = Janela("Conta Cloudflare (acesso remoto dos restaurantes)", 760, 400);
        var ajuda = new Label
        {
            Location = new Point(12, 12), Size = new Size(736, 130), ForeColor = Color.FromArgb(71, 85, 105),
            Text = "Cada restaurante recebe um endereço neste domínio (ex.: omeurestaurante.lamgest.co.mz). O domínio tem de estar na conta " +
                   "Cloudflare. Token da API: painel da Cloudflare → My Profile → API Tokens → Create Token, com as permissões " +
                   "«Account · Cloudflare Tunnel · Edit» e «Zone · DNS · Edit» (só neste domínio). Fica guardado cifrado neste computador.",
        };
        var dominio = new TextBox { Location = new Point(200, 152), Width = 260, Text = actual?.Dominio ?? "", PlaceholderText = "lamgest.co.mz" };
        var conta = new TextBox { Location = new Point(200, 188), Width = 540, Text = actual?.ContaId ?? "", PlaceholderText = "Account ID (32 caracteres)" };
        var token = new TextBox { Location = new Point(200, 224), Width = 540, UseSystemPasswordChar = true,
            PlaceholderText = actual is null ? "Token da API" : "(guardado; escreva só para o trocar)" };
        var porta = new NumericUpDown { Location = new Point(200, 260), Width = 100, Minimum = 1, Maximum = 65535,
            Value = actual?.Porta ?? GeradorLicencas.ContaCloudflare.PortaPadrao };
        f.Controls.AddRange([ajuda, Rotulo("Domínio", 12, 152), dominio, Rotulo("ID da conta", 12, 188), conta, Rotulo("Token da API", 12, 224), token,
            Rotulo("Porta do LAMGest", 12, 260), porta,
            new Label { Text = "(porta HTTP do LAMGest nos restaurantes; normalmente 8080)", Location = new Point(200, 296), AutoSize = true, ForeColor = Color.FromArgb(71, 85, 105) }]);
        Botoes(f, 356);
        while (f.ShowDialog(dono) == DialogResult.OK)
        {
            try
            {
                var tokenApi = token.Text.Trim().Length > 0 ? token.Text.Trim() : actual?.TokenApi() ?? "";
                var nova = GeradorLicencas.ContaCloudflare.Criar(dominio.Text, conta.Text, tokenApi, (int)porta.Value);
                f.UseWaitCursor = true;
                var erro = verificar(nova);
                f.UseWaitCursor = false;
                if (erro is null)
                    return nova;
                MessageBox.Show(f, erro, f.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
            catch (ArgumentException ex)
            {
                MessageBox.Show(f, ex.Message, f.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            }
        }
        return null;
    }

    /// <summary>Pagamento: data, meses ou quinzenas, valor (sugerido pelo valor por mês) e referência; mostra até quando fica a licença.</summary>
    public static (DateOnly Data, decimal Valor, int Meses, int Quinzenas, string? Referencia)? Pagamento(IWin32Window dono, ClienteResumo cliente)
    {
        using var f = Janela($"Pagamento de «{cliente.Nome}»", 520, 290);
        var data = new DateTimePicker { Location = new Point(190, 12), Width = 150, Format = DateTimePickerFormat.Short, MaxDate = DateTime.Today, Value = DateTime.Today };
        var meses = new NumericUpDown { Location = new Point(190, 48), Width = 80, Minimum = 1, Maximum = 36,
            Value = Math.Max(1, (int)cliente.Plano) };
        var unidade = new ComboBox { Location = new Point(278, 48), Width = 160, DropDownStyle = ComboBoxStyle.DropDownList };
        unidade.Items.AddRange(["meses", $"quinzenas ({RegrasCobranca.DiasQuinzena} dias)"]);
        unidade.SelectedIndex = cliente.Plano == Plano.Quinzenal ? 1 : 0;
        int Meses() => unidade.SelectedIndex == 0 ? (int)meses.Value : 0;
        int Quinzenas() => unidade.SelectedIndex == 1 ? (int)meses.Value : 0;
        var valor = new TextBox { Location = new Point(190, 84), Width = 150 };
        var referencia = new TextBox { Location = new Point(190, 120), Width = 310, MaxLength = 100, PlaceholderText = "M-Pesa, transferência, recibo…" };
        var previsao = new Label { Location = new Point(12, 162), Size = new Size(496, 60), Font = new Font("Segoe UI", 9.75f, FontStyle.Bold) };
        f.Controls.AddRange([Rotulo("Data do pagamento", 12, 12), data, Rotulo("Período pago", 12, 48), meses, unidade, Rotulo("Valor recebido (MT)", 12, 84), valor,
            Rotulo("Referência", 12, 120), referencia, previsao]);
        Botoes(f, 240);

        var valorEditado = false;
        string Sugerido() => RegrasCobranca.ValorSugerido(cliente.ValorMensal, Meses(), Quinzenas()).ToString("0.00", CultureInfo.GetCultureInfo("pt-PT"));
        valor.Text = Sugerido();
        valor.TextChanged += (_, _) => valorEditado = valor.Focused;
        void Actualizar()
        {
            if (!valorEditado)
                valor.Text = Sugerido();
            var ate = RegrasCobranca.NovaValidade(cliente.ValidaAte, DateOnly.FromDateTime(data.Value), Meses(), Quinzenas(), cliente.Tolerancia);
            previsao.Text = $"A licença fica válida até {ate.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}" +
                            (cliente.ValidaAte is { } v ? $" (a actual vale até {v.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)})." : ".");
        }
        meses.ValueChanged += (_, _) => Actualizar();
        unidade.SelectedIndexChanged += (_, _) => Actualizar();
        data.ValueChanged += (_, _) => Actualizar();
        Actualizar();

        while (f.ShowDialog(dono) == DialogResult.OK)
        {
            if (RegrasCobranca.LerValor(valor.Text, out var v) && v > 0)
                return (DateOnly.FromDateTime(data.Value), v, Meses(), Quinzenas(), string.IsNullOrWhiteSpace(referencia.Text) ? null : referencia.Text.Trim());
            MessageBox.Show(f, "Indique o valor recebido (ex.: 2500 ou 2500,50).", f.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return null;
    }

    /// <summary>Desbloqueio do relógio: o pedido que o sistema do cliente mostra e o motivo.</summary>
    public static (string Pedido, string Motivo)? Desbloqueio(IWin32Window dono, ClienteResumo cliente)
    {
        using var f = Janela($"Desbloquear relógio — «{cliente.Nome}»", 540, 250);
        var pedido = new TextBox { Location = new Point(190, 12), Width = 330, Text = cliente.Nuit + "-", PlaceholderText = "NUIT-AAAAMMDDHHmm" };
        var motivo = new TextBox { Location = new Point(190, 48), Width = 330, MaxLength = 500, PlaceholderText = "ex.: relógio adiantado por engano em 30/11" };
        var aviso = new Label { Location = new Point(12, 88), Size = new Size(516, 100), ForeColor = Color.FromArgb(71, 85, 105),
            Text = "Use só quando o cliente se enganou na data (relógio adiantado e depois acertado) e o sistema mostra «relógio atrasado». " +
                   "Confirme primeiro com o cliente que a data do servidor já está certa. O pedido aparece na mensagem do sistema e em " +
                   $"Configurações → Licença. O código vale {ArmazemLicencas.DiasDesbloqueio} dias e uma só vez." };
        f.Controls.AddRange([Rotulo("Pedido do cliente", 12, 12), pedido, Rotulo("Motivo", 12, 48), motivo, aviso]);
        Botoes(f, 205);
        while (f.ShowDialog(dono) == DialogResult.OK)
        {
            if (motivo.Text.Trim().Length >= 3 && pedido.Text.Trim().Length > 10)
                return (pedido.Text.Trim(), motivo.Text.Trim());
            MessageBox.Show(f, "Indique o pedido do cliente e o motivo.", f.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return null;
    }

    /// <summary>
    /// Licença sem pagamento: validade e motivo (teste, oferta, contrato pago por fora). Com uma data anterior à da licença em uso, avisa
    /// e pede para confirmar que a substitui.
    /// </summary>
    public static (DateOnly ValidaAte, string Motivo, bool Substituir)? SemPagamento(IWin32Window dono, ClienteResumo cliente)
    {
        using var f = Janela($"Licença sem pagamento — «{cliente.Nome}»", 520, 264);
        var ate = new DateTimePicker { Location = new Point(190, 12), Width = 150, Format = DateTimePickerFormat.Short, MinDate = DateTime.Today.AddDays(1), Value = DateTime.Today.AddDays(30) };
        var motivo = new TextBox { Location = new Point(190, 48), Width = 310, MaxLength = 500, PlaceholderText = "ex.: período de teste" };
        var aviso = new Label { Location = new Point(12, 88), Size = new Size(496, 114) };
        bool Substitui() => cliente.ValidaAte is { } v && DateOnly.FromDateTime(ate.Value) < v;
        var fimActual = cliente.ValidaAte?.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture);
        void Actualizar()
        {
            aviso.ForeColor = Substitui() ? Color.Firebrick : Color.FromArgb(71, 85, 105);
            aviso.Text = Substitui()
                ? $"Termina antes da licença em uso (até {fimActual}): vai substituí-la, e o período já pago fica encurtado. O sistema do cliente tem de " +
                  "estar actualizado; uma versão antiga recusa a licença mais curta."
                : "Use só para testes, ofertas ou contratos pagos por fora: fica no histórico como licença sem pagamento." +
                  (fimActual is null ? "" : $" A licença em uso vale até {fimActual}; com uma data anterior, a nova substitui-a.");
        }
        ate.ValueChanged += (_, _) => Actualizar();
        Actualizar();
        f.Controls.AddRange([Rotulo("Válida até", 12, 12), ate, Rotulo("Motivo", 12, 48), motivo, aviso]);
        Botoes(f, 214);
        while (f.ShowDialog(dono) == DialogResult.OK)
        {
            if (motivo.Text.Trim().Length >= 3)
            {
                if (Substitui() && MessageBox.Show(f, $"Encurtar a licença de «{cliente.Nome}» de {fimActual} para {ate.Value.ToString("dd/MM/yyyy", CultureInfo.InvariantCulture)}?",
                        f.Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.Yes)
                    continue;
                return (DateOnly.FromDateTime(ate.Value), motivo.Text.Trim(), Substitui());
            }
            MessageBox.Show(f, "Indique o motivo.", f.Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        return null;
    }

    /// <summary>
    /// Instância do SQL Server (as deste computador aparecem na lista), autenticação do Windows ou utilizador do SQL Server (ex.: sa)
    /// e nome da base. Só fecha com OK depois de ligar e preparar a base; devolve a ligação já testada.
    /// </summary>
    public static LigacaoBase? Ligacao(IWin32Window? dono, LigacaoBase? actual, string? erroAnterior = null)
    {
        // Disposição automática (tabela): nada fica cortado com outras escalas de ecrã.
        using var f = new Form
        {
            Text = "Base de dados das licenças", FormBorderStyle = FormBorderStyle.FixedDialog, StartPosition = FormStartPosition.CenterParent,
            MinimizeBox = false, MaximizeBox = false, Font = new Font("Segoe UI", 9.75f), ShowInTaskbar = dono is null,
            AutoSize = true, AutoSizeMode = AutoSizeMode.GrowAndShrink, Padding = new Padding(12),
        };
        var detectadas = LigacaoBase.InstanciasLocais();
        var instancia = new ComboBox { Width = 320, DropDownStyle = ComboBoxStyle.DropDown };
        instancia.Items.AddRange([.. detectadas]);
        instancia.Text = actual?.Instancia ?? detectadas.FirstOrDefault() ?? @".\SQLEXPRESS";
        var cinzento = Color.FromArgb(71, 85, 105);
        var encontradas = new Label { AutoSize = true, ForeColor = cinzento, Margin = new Padding(3, 0, 3, 6),
            Text = detectadas.Count == 0 ? "Nenhuma instância encontrada neste computador: escreva o nome." : $"Encontradas neste computador: {string.Join(", ", detectadas)}" };
        var windows = new RadioButton { Text = "Autenticação do Windows (a sua conta)", AutoSize = true };
        var sql = new RadioButton { Text = "Utilizador do SQL Server (ex.: sa)", AutoSize = true };
        var utilizador = new TextBox { Width = 220, Text = actual?.Utilizador ?? "sa" };
        var senha = new TextBox { Width = 220, UseSystemPasswordChar = true, PlaceholderText = actual?.SenhaCifrada is null ? "" : "(guardada: vazio mantém)" };
        var nome = new TextBox { Width = 320, Text = actual?.Base ?? LigacaoBase.BasePadrao };
        var aviso = new Label { AutoSize = true, MaximumSize = new Size(520, 0), Margin = new Padding(3, 10, 3, 6), ForeColor = erroAnterior is null ? cinzento : Color.Firebrick,
            Text = erroAnterior ?? "A base é criada se não existir: é preciso permissão para criar bases (se a sua conta do Windows não a tiver, use o sa). " +
                   "A palavra-passe fica guardada cifrada pelo Windows, só para a sua conta. Nunca use a base de um sistema de cliente." };
        (actual?.Utilizador is null ? windows : sql).Checked = true;
        void Actualizar() => utilizador.Enabled = senha.Enabled = sql.Checked;
        windows.CheckedChanged += (_, _) => Actualizar();
        Actualizar();

        var tabela = new TableLayoutPanel { AutoSize = true, ColumnCount = 2, Dock = DockStyle.Fill };
        void Linha(string? rotulo, Control c)
        {
            tabela.Controls.Add(rotulo is null ? new Label { AutoSize = true } : new Label { Text = rotulo, AutoSize = true, Anchor = AnchorStyles.Left, Margin = new Padding(3, 7, 12, 3) });
            tabela.Controls.Add(c);
        }
        Linha("Instância do SQL Server", instancia);
        Linha(null, encontradas);
        Linha("Entrar com", windows);
        Linha(null, sql);
        Linha("Utilizador", utilizador);
        Linha("Palavra-passe", senha);
        Linha("Nome da base", nome);
        tabela.Controls.Add(aviso);
        tabela.SetColumnSpan(aviso, 2);
        var ok = new Button { Text = "Ligar", DialogResult = DialogResult.OK, AutoSize = true, MinimumSize = new Size(90, 32) };
        var cancelar = new Button { Text = "Cancelar", DialogResult = DialogResult.Cancel, AutoSize = true, MinimumSize = new Size(90, 32) };
        var botoes = new FlowLayoutPanel { AutoSize = true, FlowDirection = FlowDirection.RightToLeft, Dock = DockStyle.Fill, Margin = new Padding(0, 6, 0, 0) };
        botoes.Controls.AddRange([cancelar, ok]);
        tabela.Controls.Add(botoes);
        tabela.SetColumnSpan(botoes, 2);
        f.Controls.Add(tabela);
        f.AcceptButton = ok;
        f.CancelButton = cancelar;

        while (f.ShowDialog(dono) == DialogResult.OK)
        {
            try
            {
                BaseLicencas.ValidarNome(nome.Text);
                if (instancia.Text.Trim().Length == 0)
                    throw new ArgumentException("Indique a instância do SQL Server.");
                LigacaoBase escolha;
                if (windows.Checked)
                    escolha = new LigacaoBase(instancia.Text.Trim(), nome.Text.Trim());
                else if (utilizador.Text.Trim().Length == 0)
                    throw new ArgumentException("Indique o utilizador do SQL Server (ex.: sa).");
                else if (senha.Text.Length == 0 && actual?.SenhaCifrada is not null && string.Equals(actual.Utilizador, utilizador.Text.Trim(), StringComparison.OrdinalIgnoreCase))
                    escolha = new LigacaoBase(instancia.Text.Trim(), nome.Text.Trim(), actual.Utilizador, actual.SenhaCifrada);
                else
                    escolha = LigacaoBase.ComUtilizador(instancia.Text.Trim(), nome.Text.Trim(), utilizador.Text, senha.Text);
                f.Cursor = Cursors.WaitCursor;
                new BaseLicencas(escolha).Preparar();
                return escolha;
            }
            catch (Exception ex) when (ex is ArgumentException or InvalidOperationException or Microsoft.Data.SqlClient.SqlException)
            {
                aviso.ForeColor = Color.Firebrick;
                aviso.Text = BaseLicencas.ExplicarErro(ex);
            }
            finally
            {
                f.Cursor = Cursors.Default;
            }
        }
        return null;
    }
}
