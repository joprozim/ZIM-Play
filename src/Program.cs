// ZIM Play - launcher leve de Minecraft Java (etapa 1)
// C# WinForms + .NET Framework: roda no Windows 7, 8, 10 e 11.
// Sem navegador embutido, sem anuncio, sem rastreio.
// Downloads do jogo: somente fontes oficiais da Mojang, com conferencia SHA-1.
// Login Microsoft oficial chega na etapa 2; aqui o nome e so para teste offline.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Web.Script.Serialization;
using System.Windows.Forms;

namespace ZimPlay
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2 (Windows 7)
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Janela());
        }
    }

    class Janela : Form
    {
        ComboBox versao;
        TextBox nome;
        Button jogar;
        ProgressBar barra;
        Label status, ram, conta;
        CheckBox fecharAoAbrir;
        string raiz;

        public Janela()
        {
            raiz = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ZIMPlay-dados");
            Text = "ZIM Play";
            Width = 760; Height = 520;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Color.FromArgb(11, 18, 32);
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 11F);
            MinimumSize = new Size(640, 460);

            Label titulo = Rotulo("ZIM Play", 28, 22, 34, true, Color.FromArgb(46, 230, 168));
            Label sub = Rotulo("Minecraft Java leve, sem pesar no PC", 30, 78, 13, false, Color.FromArgb(159, 179, 200));
            conta = Rotulo("Conta Microsoft: chega na etapa 2 (login oficial, sem senha aqui)", 30, 112, 11, false, Color.FromArgb(125, 211, 252));

            Rotulo("Seu nome no jogo (teste offline por enquanto):", 30, 150, 11, false, Color.White);
            nome = new TextBox { Left = 30, Top = 178, Width = 300, Text = "Jogador", Font = new Font("Segoe UI", 13F) };
            Controls.Add(nome);

            Rotulo("Versao do Minecraft (as leves pro seu PC vem primeiro):", 370, 150, 11, false, Color.White);
            versao = new ComboBox { Left = 370, Top = 178, Width = 330, DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 13F) };
            versao.Items.AddRange(new object[] {
                "1.16.5  - leve, otima pro Windows 7",
                "1.12.2  - leve, classica dos mods",
                "1.8.9   - a mais leve de todas"
            });
            versao.SelectedIndex = 0;
            Controls.Add(versao);

            jogar = new Button {
                Text = "JOGAR", Left = 30, Top = 240, Width = 670, Height = 92,
                Font = new Font("Segoe UI", 30F, FontStyle.Bold),
                BackColor = Color.FromArgb(46, 230, 168), ForeColor = Color.FromArgb(6, 32, 24),
                FlatStyle = FlatStyle.Flat
            };
            jogar.FlatAppearance.BorderSize = 0;
            jogar.Click += delegate { Comecar(); };
            Controls.Add(jogar);

            fecharAoAbrir = new CheckBox {
                Text = "Fechar o ZIM Play quando o jogo abrir (libera memoria)",
                Left = 30, Top = 348, Width = 520, Checked = true, ForeColor = Color.White
            };
            Controls.Add(fecharAoAbrir);

            barra = new ProgressBar { Left = 30, Top = 388, Width = 670, Height = 22, Minimum = 0, Maximum = 100 };
            Controls.Add(barra);
            status = Rotulo("Pronto. Escolha a versao e aperte JOGAR.", 30, 418, 11, false, Color.FromArgb(159, 179, 200));
            ram = Rotulo("", 520, 418, 10, false, Color.FromArgb(159, 179, 200));
            AtualizarRam();
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 2000 };
            t.Tick += delegate { AtualizarRam(); };
            t.Start();
        }

        Label Rotulo(string texto, int x, int y, float tam, bool negrito, Color cor)
        {
            Label l = new Label {
                Text = texto, Left = x, Top = y, AutoSize = true,
                Font = new Font("Segoe UI", tam, negrito ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = cor
            };
            Controls.Add(l);
            return l;
        }

        void AtualizarRam()
        {
            long mb = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
            ram.Text = "ZIM Play usando: " + mb + " MB de RAM (meta: menos de 50)";
        }

        void Avisar(string texto, int pct)
        {
            BeginInvoke((MethodInvoker)delegate {
                status.Text = texto;
                if (pct >= 0) barra.Value = Math.Max(0, Math.Min(100, pct));
            });
        }

        string VersaoEscolhida()
        {
            string s = versao.SelectedItem.ToString();
            return s.Substring(0, s.IndexOf(' '));
        }

        void Comecar()
        {
            string v = VersaoEscolhida();
            string jogador = nome.Text.Trim();
            if (jogador.Length == 0) jogador = "Jogador";
            jogar.Enabled = false;
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    Motor motor = new Motor(raiz, Avisar);
                    Process jogo = motor.PrepararEAbrir(v, jogador);
                    Avisar("Jogo aberto. Bom jogo!", 100);
                    BeginInvoke((MethodInvoker)delegate {
                        jogar.Enabled = true;
                        if (fecharAoAbrir.Checked) Close();
                    });
                }
                catch (Exception ex)
                {
                    Avisar("Deu ruim: " + ex.Message, -1);
                    BeginInvoke((MethodInvoker)delegate {
                        jogar.Enabled = true;
                        MessageBox.Show("Nao consegui abrir o jogo.\n\nMotivo: " + ex.Message +
                            "\n\nConfira sua internet e tente de novo. Seus mundos nao foram apagados.",
                            "ZIM Play", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }
    }

    class Motor
    {
        readonly string raiz;
        readonly Action<string, int> avisar;
        readonly JavaScriptSerializer json = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };

        public Motor(string raiz, Action<string, int> avisar)
        {
            this.raiz = raiz; this.avisar = avisar;
            Directory.CreateDirectory(raiz);
        }

        string BaixarTexto(string url)
        {
            using (WebClient wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "ZIMPlay/0.1";
                return Encoding.UTF8.GetString(wc.DownloadData(url));
            }
        }

        Dictionary<string, object> LerJson(string url)
        {
            return Obj(json.DeserializeObject(BaixarTexto(url)));
        }

        static string Sha1(string caminho)
        {
            using (FileStream fs = File.OpenRead(caminho))
            using (SHA1 sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }

        void BaixarConferindo(string url, string destino, string shaEsperado, string rotulo, int pct)
        {
            if (File.Exists(destino) && (shaEsperado == null || Sha1(destino) == shaEsperado)) return;
            Directory.CreateDirectory(Path.GetDirectoryName(destino));
            avisar(rotulo, pct);
            string tmp = destino + ".baixando";
            using (WebClient wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "ZIMPlay/0.1";
                wc.DownloadFile(url, tmp);
            }
            if (shaEsperado != null && Sha1(tmp) != shaEsperado)
            {
                File.Delete(tmp);
                throw new Exception("o arquivo " + Path.GetFileName(destino) + " veio quebrado no download. Tente de novo.");
            }
            if (File.Exists(destino)) File.Delete(destino);
            File.Move(tmp, destino);
        }

        static Dictionary<string, object> Obj(object o)
        {
            Dictionary<string, object> d = o as Dictionary<string, object>;
            if (d != null) return d;
            IDictionary bruto = o as IDictionary;
            if (bruto != null)
            {
                d = new Dictionary<string, object>();
                foreach (DictionaryEntry par in bruto)
                    d[par.Key == null ? "" : par.Key.ToString()] = par.Value;
                return d;
            }
            return new Dictionary<string, object>();
        }
        // O JavaScriptSerializer nem sempre devolve o mesmo tipo de lista:
        // no Windows 7 do Noob veio Object[] e o cast direto para ArrayList
        // quebrava ao apertar JOGAR. Aqui aceitamos qualquer colecao.
        static ArrayList Lista(object o)
        {
            if (o == null) return new ArrayList();
            ArrayList lista = o as ArrayList;
            if (lista != null) return lista;
            object[] vetor = o as object[];
            if (vetor != null) return new ArrayList(vetor);
            ICollection colecao = o as ICollection;
            if (colecao != null) return new ArrayList(colecao);
            IEnumerable enumeravel = o as IEnumerable;
            if (enumeravel != null && !(o is string))
            {
                lista = new ArrayList();
                foreach (object item in enumeravel) lista.Add(item);
                return lista;
            }
            return new ArrayList { o };
        }
        static string Txt(Dictionary<string, object> d, string chave)
        {
            object v; return d.TryGetValue(chave, out v) && v != null ? v.ToString() : null;
        }

        int JavaNecessario(string versao)
        {
            // 1.16.5 e anteriores: Java 8. 1.17-1.20.4: Java 17. 1.20.5+: Java 21.
            string[] p = versao.Split('.');
            int menor = p.Length > 1 ? int.Parse(p[1]) : 0;
            int patch = p.Length > 2 ? int.Parse(p[2]) : 0;
            if (menor <= 16) return 8;
            if (menor < 20 || (menor == 20 && patch <= 4)) return 17;
            return 21;
        }

        string GarantirJava(int versaoJava)
        {
            string pasta = Path.Combine(raiz, "java", versaoJava.ToString());
            string exe = Path.Combine(pasta, "bin", "javaw.exe");
            if (File.Exists(exe)) return exe;
            avisar("Baixando o Java " + versaoJava + " certo pra essa versao (fonte oficial Adoptium)...", 8);
            string api = "https://api.adoptium.net/v3/binary/latest/" + versaoJava +
                "/ga/windows/x64/jre/hotspot/normal/eclipse";
            string zip = Path.Combine(raiz, "java" + versaoJava + ".zip");
            using (WebClient wc = new WebClient())
            {
                wc.Headers[HttpRequestHeader.UserAgent] = "ZIMPlay/0.1";
                wc.DownloadFile(api, zip);
            }
            string extraido = Path.Combine(raiz, "java", "extraindo" + versaoJava);
            if (Directory.Exists(extraido)) Directory.Delete(extraido, true);
            ZipFile.ExtractToDirectory(zip, extraido);
            File.Delete(zip);
            string[] dirs = Directory.GetDirectories(extraido);
            Directory.CreateDirectory(Path.GetDirectoryName(pasta));
            if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
            Directory.Move(dirs.Length > 0 ? dirs[0] : extraido, pasta);
            if (!File.Exists(exe)) throw new Exception("o Java baixado nao veio completo. Tente de novo.");
            return exe;
        }

        bool RegraPermiteWindows(object regrasObj)
        {
            if (regrasObj == null) return true;
            bool permitido = false;
            foreach (object r in Lista(regrasObj))
            {
                Dictionary<string, object> regra = Obj(r);
                bool aplica = true;
                object osObj;
                if (regra.TryGetValue("os", out osObj) && osObj != null)
                {
                    string osNome = Txt(Obj(osObj), "name");
                    aplica = osNome == null || osNome == "windows";
                }
                if (aplica) permitido = Txt(regra, "action") == "allow";
            }
            return permitido;
        }

        public Process PrepararEAbrir(string versao, string jogador)
        {
            avisar("Procurando a versao " + versao + " na Mojang...", 3);
            Dictionary<string, object> manifesto = LerJson(
                "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json");
            string urlVersao = null;
            foreach (object item in Lista(manifesto["versions"]))
            {
                Dictionary<string, object> v = Obj(item);
                if (Txt(v, "id") == versao) { urlVersao = Txt(v, "url"); break; }
            }
            if (urlVersao == null) throw new Exception("versao " + versao + " nao encontrada na lista oficial.");

            Dictionary<string, object> dados = LerJson(urlVersao);
            string pastaVersao = Path.Combine(raiz, "versions", versao);
            string pastaJogo = Path.Combine(raiz, "jogo");
            Directory.CreateDirectory(pastaVersao);
            Directory.CreateDirectory(pastaJogo);

            // Cliente do jogo
            Dictionary<string, object> cliente = Obj(Obj(dados["downloads"])["client"]);
            string jarJogo = Path.Combine(pastaVersao, versao + ".jar");
            BaixarConferindo(Txt(cliente, "url"), jarJogo, Txt(cliente, "sha1"),
                "Baixando o Minecraft " + versao + " da Mojang...", 15);

            // Bibliotecas + nativas
            List<string> classpath = new List<string>();
            string pastaNativas = Path.Combine(pastaVersao, "nativas");
            Directory.CreateDirectory(pastaNativas);
            ArrayList libs = Lista(dados["libraries"]);
            for (int i = 0; i < libs.Count; i++)
            {
                Dictionary<string, object> lib = Obj(libs[i]);
                object regras;
                if (lib.TryGetValue("rules", out regras) && !RegraPermiteWindows(regras)) continue;
                Dictionary<string, object> downloads = Obj(lib["downloads"]);
                int pct = 20 + (int)(30.0 * i / Math.Max(1, libs.Count));
                object artefato;
                if (downloads.TryGetValue("artifact", out artefato) && artefato != null)
                {
                    Dictionary<string, object> a = Obj(artefato);
                    string destino = Path.Combine(raiz, "libraries",
                        Txt(a, "path").Replace('/', Path.DirectorySeparatorChar));
                    BaixarConferindo(Txt(a, "url"), destino, Txt(a, "sha1"),
                        "Baixando pecas do jogo (" + (i + 1) + "/" + libs.Count + ")...", pct);
                    classpath.Add(destino);
                }
                object classifs;
                if (downloads.TryGetValue("classifiers", out classifs) && classifs != null)
                {
                    Dictionary<string, object> c = Obj(classifs);
                    object nat;
                    if (c.TryGetValue("natives-windows", out nat) && nat != null)
                    {
                        Dictionary<string, object> n = Obj(nat);
                        string destino = Path.Combine(raiz, "libraries",
                            Txt(n, "path").Replace('/', Path.DirectorySeparatorChar));
                        BaixarConferindo(Txt(n, "url"), destino, Txt(n, "sha1"),
                            "Baixando pecas do Windows...", pct);
                        using (ZipArchive zip = ZipFile.OpenRead(destino))
                            foreach (ZipArchiveEntry e in zip.Entries)
                                if (e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                                    e.ExtractToFile(Path.Combine(pastaNativas, e.Name), true);
                    }
                }
            }
            classpath.Add(jarJogo);

            // Recursos (sons, texturas, idiomas)
            Dictionary<string, object> indice = Obj(dados["assetIndex"]);
            string idIndice = Txt(indice, "id");
            string caminhoIndice = Path.Combine(raiz, "assets", "indexes", idIndice + ".json");
            BaixarConferindo(Txt(indice, "url"), caminhoIndice, Txt(indice, "sha1"),
                "Baixando a lista de recursos...", 55);
            Dictionary<string, object> objetos = Obj(
                Obj(json.DeserializeObject(File.ReadAllText(caminhoIndice)))["objects"]);
            int feitos = 0;
            foreach (KeyValuePair<string, object> par in objetos)
            {
                string hash = Txt(Obj(par.Value), "hash");
                string destino = Path.Combine(raiz, "assets", "objects",
                    hash.Substring(0, 2), hash);
                int pct = 55 + (int)(35.0 * feitos / Math.Max(1, objetos.Count));
                BaixarConferindo("https://resources.download.minecraft.net/" +
                    hash.Substring(0, 2) + "/" + hash, destino, hash,
                    "Baixando sons e texturas (" + feitos + "/" + objetos.Count + ")...", pct);
                feitos++;
            }

            string java = GarantirJava(JavaNecessario(versao));
            avisar("Abrindo o Minecraft " + versao + "...", 97);

            string uuid = Guid.NewGuid().ToString("N");
            string argumentos = MontarArgumentos(dados, versao, jogador, uuid,
                pastaJogo, pastaNativas, classpath, idIndice);

            ProcessStartInfo psi = new ProcessStartInfo {
                FileName = java,
                Arguments = argumentos,
                WorkingDirectory = pastaJogo,
                UseShellExecute = false
            };
            Process p = Process.Start(psi);
            if (p == null) throw new Exception("o jogo nao quis abrir.");
            return p;
        }

        string MontarArgumentos(Dictionary<string, object> dados, string versao,
            string jogador, string uuid, string pastaJogo, string pastaNativas,
            List<string> classpath, string idIndice)
        {
            StringBuilder sb = new StringBuilder();
            sb.Append("-Xmx1536M -Djava.library.path=\"").Append(pastaNativas).Append("\" ");
            sb.Append("-cp \"").Append(string.Join(";", classpath.ToArray())).Append("\" ");
            sb.Append(Txt(dados, "mainClass")).Append(' ');

            string modelo = Txt(dados, "minecraftArguments");
            if (modelo == null)
            {
                // Formato novo (1.13+): lista de argumentos do jogo
                List<string> partes = new List<string>();
                Dictionary<string, object> args = Obj(dados["arguments"]);
                foreach (object a in Lista(args["game"]))
                    if (a is string) partes.Add((string)a);
                modelo = string.Join(" ", partes.ToArray());
            }
            modelo = modelo
                .Replace("${auth_player_name}", jogador)
                .Replace("${version_name}", versao)
                .Replace("${game_directory}", "\"" + pastaJogo + "\"")
                .Replace("${assets_root}", "\"" + Path.Combine(raiz, "assets") + "\"")
                .Replace("${assets_index_name}", idIndice)
                .Replace("${auth_uuid}", uuid)
                .Replace("${auth_access_token}", "0")
                .Replace("${user_type}", "legacy")
                .Replace("${version_type}", "release")
                .Replace("${user_properties}", "{}")
                .Replace("${auth_session}", "0");
            sb.Append(modelo);
            return sb.ToString();
        }
    }
}
