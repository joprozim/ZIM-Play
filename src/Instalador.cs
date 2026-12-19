// Instalador do ZIM Play - bonito, em português simples, sem pedir
// administrador: instala na pasta do próprio usuário, cria atalhos e
// desinstalador. O mesmo arquivo, copiado para a pasta de instalação
// como "Desinstalar ZIM Play.exe", vira o desinstalador (--desinstalar).
// O ZIMPlay.exe vai embutido aqui dentro como recurso.
using System;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows.Forms;
using Microsoft.Win32;

[assembly: AssemblyTitle("Instalar ZIM Play")]
[assembly: AssemblyProduct("ZIM Play")]

namespace ZimPlayInstalador
{
    static class Program
    {
        [STAThread]
        static void Main(string[] args)
        {
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            bool desinstalar = args != null && args.Length > 0 &&
                args[0] == "--desinstalar";
            Application.Run(new JanelaInstalador(desinstalar));
        }
    }

    static class Marca
    {
        public static readonly Color Fundo = Color.FromArgb(11, 18, 32);
        public static readonly Color Cartao = Color.FromArgb(18, 28, 46);
        public static readonly Color Verde = Color.FromArgb(46, 230, 168);
        public static readonly Color VerdeEscuro = Color.FromArgb(16, 160, 110);
        public static readonly Color TextoFraco = Color.FromArgb(159, 179, 200);

        public static Icon Icone()
        {
            try
            {
                Stream s = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("zimplay.ico");
                if (s != null) return new Icon(s);
            }
            catch { }
            return null;
        }

        public static void DesenharSelo(Graphics g, Rectangle r)
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            using (GraphicsPath caminho = Arredondado(r, 16))
            using (LinearGradientBrush verde = new LinearGradientBrush(r,
                Verde, VerdeEscuro, 90f))
                g.FillPath(verde, caminho);
            TextRenderer.DrawText(g, "Z",
                new Font("Segoe UI", r.Height * 0.52f, FontStyle.Bold), r,
                Color.FromArgb(5, 38, 28),
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
        }

        public static GraphicsPath Arredondado(Rectangle r, int raio)
        {
            GraphicsPath p = new GraphicsPath();
            int d = raio * 2;
            p.AddArc(r.X, r.Y, d, d, 180, 90);
            p.AddArc(r.Right - d, r.Y, d, d, 270, 90);
            p.AddArc(r.Right - d, r.Bottom - d, d, d, 0, 90);
            p.AddArc(r.X, r.Bottom - d, d, d, 90, 90);
            p.CloseFigure();
            return p;
        }
    }

    class JanelaInstalador : Form
    {
        readonly bool desinstalar;
        TextBox pasta;
        CheckBox atalhoArea, atalhoMenu, abrirDepois, apagarDados;
        Label status;
        Button acao;
        bool terminou;

        public JanelaInstalador(bool desinstalar)
        {
            this.desinstalar = desinstalar;
            Text = desinstalar ? "Desinstalar ZIM Play" : "Instalar ZIM Play";
            Icon icone = Marca.Icone();
            if (icone != null) Icon = icone;
            ClientSize = new Size(560, 470);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Marca.Fundo;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 11F);
            FormBorderStyle = FormBorderStyle.FixedSingle;
            MaximizeBox = false;

            Panel topo = new Panel { Dock = DockStyle.Top, Height = 104 };
            topo.Paint += delegate(object s, PaintEventArgs e)
            {
                Marca.DesenharSelo(e.Graphics, new Rectangle(28, 24, 56, 56));
            };
            Controls.Add(topo);
            Rotulo(topo, desinstalar ? "Desinstalar o ZIM Play" : "Instalar o ZIM Play",
                100, 26, 19, true, Color.White);
            Rotulo(topo, desinstalar
                ? "Seus mundos e ajustes ficam guardados, se você quiser."
                : "Leve, bonito e feito para PC fraco. Sem administrador.",
                102, 62, 10, false, Marca.TextoFraco);

            if (desinstalar) MontarDesinstalar();
            else MontarInstalar();

            status = Rotulo(this, "", 28, 392, 10, false, Marca.TextoFraco);
            status.Width = 504;
        }

        void MontarInstalar()
        {
            Rotulo(this, "Onde instalar:", 28, 122, 11, true, Color.White);
            pasta = new TextBox
            {
                Left = 28, Top = 150, Width = 392, Height = 30,
                BackColor = Marca.Cartao, ForeColor = Color.White,
                BorderStyle = BorderStyle.FixedSingle,
                Text = Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "Programs", "ZIM Play")
            };
            Controls.Add(pasta);
            Button procurar = Botao("Procurar...", 432, 149, 100, 32, false);
            procurar.Click += delegate
            {
                using (FolderBrowserDialog dlg = new FolderBrowserDialog())
                {
                    dlg.Description = "Escolha a pasta do ZIM Play";
                    if (dlg.ShowDialog() == DialogResult.OK)
                        pasta.Text = Path.Combine(dlg.SelectedPath, "ZIM Play");
                }
            };

            atalhoArea = Opcao("Criar atalho na área de trabalho", 196, true);
            atalhoMenu = Opcao("Criar atalho no menu Iniciar", 230, true);
            abrirDepois = Opcao("Abrir o ZIM Play quando terminar", 264, true);
            Rotulo(this,
                "Seus mundos, contas e ajustes ficam guardados na sua pasta\n" +
                "de usuário, separados do programa. Atualizar não apaga nada.",
                28, 306, 10, false, Marca.TextoFraco);

            acao = Botao("INSTALAR", 28, 344, 504, 44, true);
            acao.Click += delegate { if (terminou) Close(); else Instalar(); };
        }

        void MontarDesinstalar()
        {
            Rotulo(this,
                "Isso remove o programa e os atalhos do ZIM Play.\n\n" +
                "Por padrão, seus mundos, contas e ajustes CONTINUAM\n" +
                "guardados, para você não perder nada se instalar de novo.",
                28, 130, 11, false, Color.White);
            apagarDados = Opcao("Apagar também meus mundos, contas e ajustes", 226, false);
            acao = Botao("DESINSTALAR", 28, 344, 504, 44, true);
            acao.Click += delegate { if (terminou) Close(); else Desinstalar(); };
        }

        Label Rotulo(Control pai, string texto, int x, int y, float tamanho,
            bool negrito, Color cor)
        {
            Label l = new Label
            {
                Text = texto, Left = x, Top = y, AutoSize = true,
                Font = new Font("Segoe UI", tamanho,
                    negrito ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = cor
            };
            pai.Controls.Add(l);
            return l;
        }

        CheckBox Opcao(string texto, int y, bool marcado)
        {
            CheckBox c = new CheckBox
            {
                Text = texto, Left = 28, Top = y, AutoSize = true,
                Checked = marcado, ForeColor = Color.White
            };
            Controls.Add(c);
            return c;
        }

        Button Botao(string texto, int x, int y, int largura, int altura, bool destaque)
        {
            Button b = new Button
            {
                Text = texto, Left = x, Top = y, Width = largura, Height = altura,
                FlatStyle = FlatStyle.Flat, Cursor = Cursors.Hand,
                Font = new Font("Segoe UI", destaque ? 14F : 10F, FontStyle.Bold),
                BackColor = destaque ? Marca.Verde : Marca.Cartao,
                ForeColor = destaque ? Color.FromArgb(5, 38, 28) : Color.White
            };
            b.FlatAppearance.BorderSize = 0;
            Controls.Add(b);
            return b;
        }

        void Instalar()
        {
            string destino = pasta.Text.Trim();
            if (destino.Length == 0)
            {
                status.Text = "Escolha uma pasta para instalar.";
                return;
            }
            acao.Enabled = false;
            try
            {
                status.Text = "Instalando...";
                Application.DoEvents();
                Directory.CreateDirectory(destino);
                string exe = Path.Combine(destino, "ZIMPlay.exe");
                using (Stream s = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("ZIMPlay.exe"))
                {
                    if (s == null) throw new Exception(
                        "o programa não veio dentro do instalador.");
                    using (FileStream f = File.Create(exe)) s.CopyTo(f);
                }
                // Marca de versão instalada: dados vão para a pasta do
                // usuário, separados do programa (atualizar não apaga).
                File.WriteAllText(Path.Combine(destino, "zimplay-instalado.txt"),
                    "ZIM Play instalado. Mundos e ajustes ficam na pasta do usuario.\r\n");
                string desinstalador = Path.Combine(destino, "Desinstalar ZIM Play.exe");
                string eu = Assembly.GetExecutingAssembly().Location;
                if (!string.Equals(Path.GetFullPath(eu),
                        Path.GetFullPath(desinstalador),
                        StringComparison.OrdinalIgnoreCase))
                    File.Copy(eu, desinstalador, true);

                if (atalhoArea.Checked)
                    CriarAtalho(Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                        "ZIM Play.lnk"), exe, destino);
                if (atalhoMenu.Checked)
                {
                    string menu = Path.Combine(
                        Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                        "Programs");
                    Directory.CreateDirectory(menu);
                    CriarAtalho(Path.Combine(menu, "ZIM Play.lnk"), exe, destino);
                }
                RegistrarDesinstalacao(destino, exe, desinstalador);

                status.Text = "Pronto! ZIM Play instalado em " + destino;
                acao.Text = "FECHAR";
                acao.Enabled = true;
                terminou = true;
                if (abrirDepois.Checked)
                    Process.Start(new ProcessStartInfo(exe)
                        { WorkingDirectory = destino });
            }
            catch (Exception ex)
            {
                status.Text = "Não consegui instalar: " + ex.Message +
                    "\nTente outra pasta.";
                acao.Enabled = true;
            }
        }

        void RegistrarDesinstalacao(string destino, string exe, string desinstalador)
        {
            try
            {
                string versao = "";
                try { versao = FileVersionInfo.GetVersionInfo(exe).FileVersion; }
                catch { }
                using (RegistryKey chave = Registry.CurrentUser.CreateSubKey(
                    @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ZIMPlay"))
                {
                    chave.SetValue("DisplayName", "ZIM Play");
                    chave.SetValue("DisplayVersion", versao ?? "");
                    chave.SetValue("Publisher", "ZIM");
                    chave.SetValue("InstallLocation", destino);
                    chave.SetValue("DisplayIcon", exe + ",0");
                    chave.SetValue("UninstallString",
                        "\"" + desinstalador + "\" --desinstalar");
                    chave.SetValue("NoModify", 1);
                    chave.SetValue("NoRepair", 1);
                }
            }
            catch { }
        }

        static void CriarAtalho(string caminho, string alvo, string pastaTrabalho)
        {
            Type tipo = Type.GetTypeFromProgID("WScript.Shell");
            object shell = Activator.CreateInstance(tipo);
            object atalho = tipo.InvokeMember("CreateShortcut",
                BindingFlags.InvokeMethod, null, shell, new object[] { caminho });
            Type t = atalho.GetType();
            t.InvokeMember("TargetPath", BindingFlags.SetProperty, null, atalho,
                new object[] { alvo });
            t.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, atalho,
                new object[] { pastaTrabalho });
            t.InvokeMember("IconLocation", BindingFlags.SetProperty, null, atalho,
                new object[] { alvo + ",0" });
            t.InvokeMember("Description", BindingFlags.SetProperty, null, atalho,
                new object[] { "ZIM Play - Minecraft Java leve" });
            t.InvokeMember("Save", BindingFlags.InvokeMethod, null, atalho, null);
        }

        void Desinstalar()
        {
            if (MessageBox.Show(this,
                    "Tem certeza que quer desinstalar o ZIM Play?",
                    "Desinstalar ZIM Play",
                    MessageBoxButtons.YesNo, MessageBoxIcon.Question)
                != DialogResult.Yes) return;
            acao.Enabled = false;
            try
            {
                status.Text = "Desinstalando...";
                Application.DoEvents();
                string destino = AppDomain.CurrentDomain.BaseDirectory;
                Apagar(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory),
                    "ZIM Play.lnk"));
                Apagar(Path.Combine(
                    Environment.GetFolderPath(Environment.SpecialFolder.StartMenu),
                    "Programs", "ZIM Play.lnk"));
                try
                {
                    Registry.CurrentUser.DeleteSubKeyTree(
                        @"Software\Microsoft\Windows\CurrentVersion\Uninstall\ZIMPlay",
                        false);
                }
                catch { }
                if (apagarDados.Checked)
                {
                    // Dados da versao instalavel: %AppData%\ZIMPlay
                    // (e a pasta antiga ZIMPlay-dados, se ainda existir).
                    foreach (string nomePasta in new string[] { "ZIMPlay", "ZIMPlay-dados" })
                    {
                        string dados = Path.Combine(
                            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData),
                            nomePasta);
                        try { if (Directory.Exists(dados)) Directory.Delete(dados, true); }
                        catch { }
                    }
                }
                Apagar(Path.Combine(destino, "ZIMPlay.exe"));
                Apagar(Path.Combine(destino, "zimplay-instalado.txt"));
                status.Text = apagarDados.Checked
                    ? "ZIM Play desinstalado, com mundos e ajustes apagados."
                    : "ZIM Play desinstalado. Seus mundos e ajustes ficaram guardados.";
                acao.Text = "FECHAR";
                acao.Enabled = true;
                terminou = true;
                // Apaga a si mesmo ao fechar (o arquivo está em uso agora).
                string eu = Assembly.GetExecutingAssembly().Location;
                Process.Start(new ProcessStartInfo("cmd.exe",
                    "/c ping 127.0.0.1 -n 3 > nul & del /q \"" + eu + "\"")
                { CreateNoWindow = true, UseShellExecute = false });
            }
            catch (Exception ex)
            {
                status.Text = "Não consegui desinstalar tudo: " + ex.Message;
                acao.Enabled = true;
            }
        }

        static void Apagar(string caminho)
        {
            try { if (File.Exists(caminho)) File.Delete(caminho); }
            catch { }
        }
    }
}
