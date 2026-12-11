using System.Security.Cryptography;
using System.Text;

namespace LAMGest.GeradorLicencas;

/// <summary>
/// Código que abre o gerador (o mesmo do LAMGest-Setup.exe). Só a derivação PBKDF2 (SHA-256, 200 000 iterações, com sal) fica no programa:
/// o código em si não aparece no ficheiro nem no repositório. Protege contra quem abra o gerador neste computador sem autorização;
/// a chave de assinatura continua protegida pelo Windows (só abre com a conta de quem a criou).
/// </summary>
public static class CodigoAcesso
{
    private static readonly byte[] Sal = Convert.FromBase64String("gdGMZRGW6Sq3qCsQk0keIw==");
    private static readonly byte[] Derivado = Convert.FromBase64String("aZl34N6/GEWRCc58+gnzuxeFY+fQFFwp+L85VlM4GQE=");
    private const int Iteracoes = 200_000;
    public const int Tentativas = 5;

    public static bool Valido(string? codigo)
    {
        if (string.IsNullOrEmpty(codigo))
            return false;
        var tentativa = Rfc2898DeriveBytes.Pbkdf2(Encoding.UTF8.GetBytes(codigo), Sal, Iteracoes, HashAlgorithmName.SHA256, Derivado.Length);
        return CryptographicOperations.FixedTimeEquals(tentativa, Derivado);
    }
}

/// <summary>Janela do código ao abrir o gerador: ao fim de <see cref="CodigoAcesso.Tentativas"/> tentativas erradas, fecha.</summary>
internal sealed class JanelaCodigo : Form
{
    private readonly TextBox codigo = new() { UseSystemPasswordChar = true, Width = 250 };
    private readonly Button entrar = new() { Text = "Entrar", AutoSize = true, MinimumSize = new Size(100, 30) };
    private readonly Label mensagem = new() { AutoSize = true, MaximumSize = new Size(400, 0), ForeColor = Color.FromArgb(185, 28, 28) };
    private int erradas;

    public JanelaCodigo()
    {
        Text = "LAMGest — Licenças e cobrança";
        Font = new Font("Segoe UI", 9.75f);
        FormBorderStyle = FormBorderStyle.FixedDialog;
        MaximizeBox = MinimizeBox = false;
        StartPosition = FormStartPosition.CenterScreen;
        AutoSize = true;
        AutoSizeMode = AutoSizeMode.GrowAndShrink;
        if (Environment.ProcessPath is { } exe && Icon.ExtractAssociatedIcon(exe) is { } icone)
            Icon = icone;
        var tabela = new FlowLayoutPanel { FlowDirection = FlowDirection.TopDown, AutoSize = true, Padding = new Padding(20), WrapContents = false };
        tabela.Controls.Add(new Label { Text = "Código de acesso do gerador de licenças", AutoSize = true, Font = new Font(Font, FontStyle.Bold) });
        tabela.Controls.Add(new Label { Text = "Só a LAM Company pode abrir este programa.", AutoSize = true, ForeColor = Color.FromArgb(71, 85, 105), Margin = new Padding(0, 4, 0, 10) });
        var linha = new FlowLayoutPanel { AutoSize = true, WrapContents = false };
        linha.Controls.AddRange([codigo, entrar]);
        tabela.Controls.Add(linha);
        tabela.Controls.Add(mensagem);
        Controls.Add(tabela);
        AcceptButton = entrar;
        entrar.Click += async (_, _) => await EntrarAsync();
        Shown += (_, _) => codigo.Focus();
    }

    private async Task EntrarAsync()
    {
        entrar.Enabled = codigo.Enabled = false;
        mensagem.ForeColor = Color.FromArgb(71, 85, 105);
        mensagem.Text = "A verificar…";
        var texto = codigo.Text;
        var valido = await Task.Run(() => CodigoAcesso.Valido(texto)); // PBKDF2: não bloqueia a janela
        if (valido)
        {
            DialogResult = DialogResult.OK;
            Close();
            return;
        }
        erradas++;
        if (erradas >= CodigoAcesso.Tentativas)
        {
            MessageBox.Show(this, "Código errado demasiadas vezes. O gerador vai fechar.", Text, MessageBoxButtons.OK, MessageBoxIcon.Stop);
            DialogResult = DialogResult.Abort;
            Close();
            return;
        }
        mensagem.ForeColor = Color.FromArgb(185, 28, 28);
        mensagem.Text = $"Código errado. Restam {CodigoAcesso.Tentativas - erradas} tentativa(s).";
        codigo.Clear();
        entrar.Enabled = codigo.Enabled = true;
        codigo.Focus();
    }
}
