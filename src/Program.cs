// ZIM Play - launcher leve de Minecraft Java
// C# WinForms + .NET Framework: roda no Windows 7, 8, 10 e 11.
// Sem navegador embutido, sem anuncio, sem rastreio.
// Jogo: somente fontes oficiais da Mojang, com conferencia SHA-1.
// Conta Microsoft: somente pelo caminho oficial (codigo curto no navegador
// da Microsoft). A senha nunca passa pelo launcher e nunca e guardada.
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.IO;
using System.IO.Compression;
using System.Net;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Reflection;
using System.Web.Script.Serialization;
using System.Windows.Forms;

[assembly: AssemblyTitle("ZIM Play")]
[assembly: AssemblyProduct("ZIM Play")]
[assembly: AssemblyVersion("4.1.0.0")]
[assembly: AssemblyFileVersion("4.1.0.0")]

namespace ZimPlay
{
    static class Program
    {
        public const string VersaoLauncher = "4.1.0";
        [STAThread]
        static void Main(string[] args)
        {
            // Teste escondido da comparacao de versoes (nao abre janela):
            // ZIMPlay.exe --comparar-versao 4.0.0 4.1.0  -> imprime -1
            if (args != null && args.Length == 3 && args[0] == "--comparar-versao")
            {
                Console.WriteLine(Atualizador.CompararVersoes(args[1], args[2]));
                return;
            }
            ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; // TLS 1.2 (Windows 7)
            Application.EnableVisualStyles();
            Application.SetCompatibleTextRenderingDefault(false);
            Application.Run(new Janela());
        }
    }

    // ---------- ajudantes de JSON (aceitam qualquer colecao: Object[], ArrayList...) ----------
    static class J
    {
        public static readonly JavaScriptSerializer Ser = new JavaScriptSerializer { MaxJsonLength = int.MaxValue };
        public static Dictionary<string, object> Obj(object o)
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
        public static ArrayList Lista(object o)
        {
            if (o == null) return new ArrayList();
            ArrayList lista = o as ArrayList;
            if (lista != null) return lista;
            object[] vetor = o as object[];
            if (vetor != null) return new ArrayList(vetor);
            ICollection colecao = o as ICollection;
            if (colecao != null) return new ArrayList(colecao);
            IEnumerable en = o as IEnumerable;
            if (en != null && !(o is string))
            {
                lista = new ArrayList();
                foreach (object item in en) lista.Add(item);
                return lista;
            }
            return new ArrayList { o };
        }
        public static string Txt(Dictionary<string, object> d, string chave)
        {
            object v;
            return d != null && d.TryGetValue(chave, out v) && v != null ? v.ToString() : null;
        }
        public static object Pegar(Dictionary<string, object> d, string chave)
        {
            object v;
            return d != null && d.TryGetValue(chave, out v) ? v : null;
        }
        public static Dictionary<string, object> Ler(string texto)
        {
            return Obj(Ser.DeserializeObject(texto));
        }
    }

    static class Rede
    {
        public static string BaixarTexto(string url)
        {
            using (WebClient wc = Novo())
                return Encoding.UTF8.GetString(wc.DownloadData(url));
        }
        public static WebClient Novo()
        {
            WebClient wc = new WebClient();
            wc.Headers[HttpRequestHeader.UserAgent] = "ZIMPlay/" + Program.VersaoLauncher + " (launcher leve; contato pelo GitHub joprozim/ZIM-Play)";
            return wc;
        }
        public static Dictionary<string, object> PostJson(string url, string corpoJson, string token)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/json";
            req.UserAgent = "ZIMPlay/" + Program.VersaoLauncher;
            req.Accept = "application/json";
            if (token != null) req.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            byte[] dados = Encoding.UTF8.GetBytes(corpoJson);
            req.ContentLength = dados.Length;
            using (Stream s = req.GetRequestStream()) s.Write(dados, 0, dados.Length);
            return LerResposta(req);
        }
        public static Dictionary<string, object> PostForm(string url, Dictionary<string, string> campos)
        {
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> par in campos)
            {
                if (sb.Length > 0) sb.Append('&');
                sb.Append(Uri.EscapeDataString(par.Key)).Append('=').Append(Uri.EscapeDataString(par.Value));
            }
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "POST";
            req.ContentType = "application/x-www-form-urlencoded";
            req.UserAgent = "ZIMPlay/" + Program.VersaoLauncher;
            byte[] dados = Encoding.UTF8.GetBytes(sb.ToString());
            req.ContentLength = dados.Length;
            using (Stream s = req.GetRequestStream()) s.Write(dados, 0, dados.Length);
            return LerResposta(req);
        }
        public static Dictionary<string, object> GetJson(string url, string token)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "ZIMPlay/" + Program.VersaoLauncher;
            req.Accept = "application/json";
            if (token != null) req.Headers[HttpRequestHeader.Authorization] = "Bearer " + token;
            return LerResposta(req);
        }
        static Dictionary<string, object> LerResposta(HttpWebRequest req)
        {
            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
                using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                    return J.Ler(sr.ReadToEnd());
            }
            catch (WebException ex)
            {
                string corpo = "";
                if (ex.Response != null)
                    using (StreamReader sr = new StreamReader(ex.Response.GetResponseStream(), Encoding.UTF8))
                        corpo = sr.ReadToEnd();
                Dictionary<string, object> erro = new Dictionary<string, object>();
                try { erro = J.Ler(corpo); } catch { }
                erro["_http"] = ex.Response == null ? 0 : (int)((HttpWebResponse)ex.Response).StatusCode;
                erro["_corpo"] = corpo;
                return erro;
            }
        }
        public static string Sha1(string caminho)
        {
            using (FileStream fs = File.OpenRead(caminho))
            using (SHA1 sha = SHA1.Create())
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }
        public static string Sha256(string caminho)
        {
            using (FileStream fs = File.OpenRead(caminho))
            using (SHA256 sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(fs)).Replace("-", "").ToLowerInvariant();
        }
        // Leitura leve com prazo: conferir atualizacao nunca trava a abertura.
        public static string BaixarTextoComPrazo(string url, int prazoMs)
        {
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(url);
            req.Method = "GET";
            req.UserAgent = "ZIMPlay/" + Program.VersaoLauncher;
            req.Accept = "application/json, text/plain";
            req.Timeout = prazoMs;
            req.ReadWriteTimeout = prazoMs;
            using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse())
            using (StreamReader sr = new StreamReader(resp.GetResponseStream(), Encoding.UTF8))
                return sr.ReadToEnd();
        }
    }

    // ---------- dados guardados (portatil: pasta ao lado do programa) ----------
    class Conta
    {
        public string Nome = "Jogador";
        public string Uuid = "";
        public string Tipo = "offline"; // offline | microsoft
        public string RefreshProtegido = ""; // so a chave temporaria, protegida pelo Windows (DPAPI)
        public string SkinUrl = "";
        [ScriptIgnore] public string AccessToken = "";
        public override string ToString()
        {
            return Nome + (Tipo == "microsoft" ? "  (Microsoft)" : "  (teste offline)");
        }
    }

    class Instancia
    {
        public string Nome = "Principal";
        public string Versao = "1.16.5";
        public string Loader = "vanilla"; // vanilla | fabric
        public string Servidor = "";
        public long SegundosJogados = 0;
        public override string ToString()
        {
            return Nome + "  -  " + Versao + (Loader == "fabric" ? " + Fabric (leve)" : "");
        }
    }

    class Config
    {
        public List<Conta> Contas = new List<Conta>();
        public List<Instancia> Instancias = new List<Instancia>();
        public int ContaAtual = 0;
        public int InstanciaAtual = 0;
        public bool FecharAoAbrir = true;
        public bool MostrarSnapshots = false;
        public bool Sons = false;
        public string PapelDeFundo = "";
        public string ClientIdMicrosoft = ""; // ID publico do app proprio, aprovado pela Mojang
        public bool PresetLeveAplicado = false;
    }

    static class Cofre
    {
        // Protege a chave temporaria com a protecao do proprio Windows (DPAPI).
        // Nunca guardamos senha.
        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptProtectData(ref DATA_BLOB pDataIn, string szDataDescr,
            IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DATA_BLOB pDataOut);
        [DllImport("crypt32.dll", SetLastError = true)]
        static extern bool CryptUnprotectData(ref DATA_BLOB pDataIn, IntPtr ppszDataDescr,
            IntPtr pOptionalEntropy, IntPtr pvReserved, IntPtr pPromptStruct, int dwFlags, ref DATA_BLOB pDataOut);
        [DllImport("kernel32.dll")]
        static extern IntPtr LocalFree(IntPtr hMem);
        [StructLayout(LayoutKind.Sequential)]
        struct DATA_BLOB { public int cbData; public IntPtr pbData; }

        public static string Proteger(string texto)
        {
            if (string.IsNullOrEmpty(texto)) return "";
            byte[] dados = Encoding.UTF8.GetBytes(texto);
            DATA_BLOB entrada = new DATA_BLOB();
            DATA_BLOB saida = new DATA_BLOB();
            entrada.cbData = dados.Length;
            entrada.pbData = Marshal.AllocHGlobal(dados.Length);
            try
            {
                Marshal.Copy(dados, 0, entrada.pbData, dados.Length);
                if (!CryptProtectData(ref entrada, "ZIM Play", IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref saida))
                    throw new Exception("o Windows nao conseguiu proteger a chave da conta.");
                byte[] resultado = new byte[saida.cbData];
                Marshal.Copy(saida.pbData, resultado, 0, saida.cbData);
                return Convert.ToBase64String(resultado);
            }
            finally
            {
                Marshal.FreeHGlobal(entrada.pbData);
                if (saida.pbData != IntPtr.Zero) LocalFree(saida.pbData);
            }
        }
        public static string Desproteger(string protegido)
        {
            if (string.IsNullOrEmpty(protegido)) return "";
            byte[] dados = Convert.FromBase64String(protegido);
            DATA_BLOB entrada = new DATA_BLOB();
            DATA_BLOB saida = new DATA_BLOB();
            entrada.cbData = dados.Length;
            entrada.pbData = Marshal.AllocHGlobal(dados.Length);
            try
            {
                Marshal.Copy(dados, 0, entrada.pbData, dados.Length);
                if (!CryptUnprotectData(ref entrada, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, 0, ref saida))
                    return "";
                byte[] resultado = new byte[saida.cbData];
                Marshal.Copy(saida.pbData, resultado, 0, saida.cbData);
                return Encoding.UTF8.GetString(resultado);
            }
            finally
            {
                Marshal.FreeHGlobal(entrada.pbData);
                if (saida.pbData != IntPtr.Zero) LocalFree(saida.pbData);
            }
        }
    }

    // ---------- login Microsoft oficial (codigo curto) ----------
    // Caminho oficial: Microsoft (codigo curto) -> Xbox Live -> XSTS -> Minecraft.
    // Precisa de um aplicativo proprio registrado na Microsoft e aprovado pela
    // Mojang (https://aka.ms/mce-reviewappid). Sem isso, o login nao funciona
    // para nenhum launcher de terceiros - nao usamos o ID de outro programa.
    static class ContaMicrosoft
    {
        public static Conta EntrarComCodigo(string clientId, Action<string, string> mostrarCodigo)
        {
            Dictionary<string, object> inicio = Rede.PostForm(
                "https://login.microsoftonline.com/consumers/oauth2/v2.0/devicecode",
                new Dictionary<string, string> {
                    { "client_id", clientId },
                    { "scope", "XboxLive.signin offline_access" }
                });
            string codigoAparelho = J.Txt(inicio, "device_code");
            string codigoCurto = J.Txt(inicio, "user_code");
            string endereco = J.Txt(inicio, "verification_uri");
            if (codigoAparelho == null)
                throw new Exception(ExplicarErro(inicio, "a Microsoft nao aceitou comecar o login."));
            mostrarCodigo(codigoCurto, endereco == null ? "https://www.microsoft.com/link" : endereco);

            int espera = 5;
            object intervalo = J.Pegar(inicio, "interval");
            if (intervalo != null) int.TryParse(intervalo.ToString(), out espera);
            DateTime limite = DateTime.Now.AddMinutes(15);
            Dictionary<string, object> tokenMs = null;
            while (DateTime.Now < limite)
            {
                Thread.Sleep(Math.Max(2, espera) * 1000);
                Dictionary<string, object> resp = Rede.PostForm(
                    "https://login.microsoftonline.com/consumers/oauth2/v2.0/token",
                    new Dictionary<string, string> {
                        { "grant_type", "urn:ietf:params:oauth:grant-type:device_code" },
                        { "client_id", clientId },
                        { "device_code", codigoAparelho }
                    });
                if (J.Txt(resp, "access_token") != null) { tokenMs = resp; break; }
                string erro = J.Txt(resp, "error");
                if (erro == "authorization_pending") continue;
                if (erro == "slow_down") { espera += 2; continue; }
                throw new Exception(ExplicarErro(resp, "o login foi cancelado ou o codigo venceu. Tente de novo."));
            }
            if (tokenMs == null) throw new Exception("o codigo venceu. Aperte o botao de entrar e tente de novo.");
            return Completar(tokenMs);
        }

        public static Conta Renovar(string clientId, Conta conta)
        {
            string refresh = Cofre.Desproteger(conta.RefreshProtegido);
            if (refresh.Length == 0) throw new Exception("a chave guardada venceu. Entre de novo com o codigo curto.");
            Dictionary<string, object> resp = Rede.PostForm(
                "https://login.microsoftonline.com/consumers/oauth2/v2.0/token",
                new Dictionary<string, string> {
                    { "grant_type", "refresh_token" },
                    { "client_id", clientId },
                    { "refresh_token", refresh },
                    { "scope", "XboxLive.signin offline_access" }
                });
            if (J.Txt(resp, "access_token") == null)
                throw new Exception(ExplicarErro(resp, "nao consegui renovar seu login. Entre de novo com o codigo curto."));
            Conta nova = Completar(resp);
            conta.Nome = nova.Nome; conta.Uuid = nova.Uuid; conta.SkinUrl = nova.SkinUrl;
            conta.AccessToken = nova.AccessToken;
            if (nova.RefreshProtegido.Length > 0) conta.RefreshProtegido = nova.RefreshProtegido;
            return conta;
        }

        static Conta Completar(Dictionary<string, object> tokenMs)
        {
            string acessoMs = J.Txt(tokenMs, "access_token");
            string refresh = J.Txt(tokenMs, "refresh_token");

            // Xbox Live
            string corpoXbox = "{\"Properties\":{\"AuthMethod\":\"RPS\",\"SiteName\":\"user.auth.xboxlive.com\",\"RpsTicket\":\"d=" +
                acessoMs + "\"},\"RelyingParty\":\"http://auth.xboxlive.com\",\"TokenType\":\"JWT\"}";
            Dictionary<string, object> xbox = Rede.PostJson(
                "https://user.auth.xboxlive.com/user/authenticate", corpoXbox, null);
            string tokenXbox = J.Txt(xbox, "Token");
            if (tokenXbox == null) throw new Exception(ExplicarErro(xbox, "a Xbox Live nao aceitou o login. Confira se sua conta tem perfil Xbox."));

            // XSTS (permissao para o Minecraft)
            string corpoXsts = "{\"Properties\":{\"SandboxId\":\"RETAIL\",\"UserTokens\":[\"" + tokenXbox +
                "\"]},\"RelyingParty\":\"rp://api.minecraftservices.com/\",\"TokenType\":\"JWT\"}";
            Dictionary<string, object> xsts = Rede.PostJson(
                "https://xsts.auth.xboxlive.com/xsts/authorize", corpoXsts, null);
            string tokenXsts = J.Txt(xsts, "Token");
            string uhs = null;
            foreach (object item in J.Lista(J.Pegar(J.Obj(J.Pegar(xsts, "DisplayClaims")), "xui")))
                uhs = J.Txt(J.Obj(item), "uhs");
            if (tokenXsts == null || uhs == null)
                throw new Exception(ExplicarErro(xsts, "a Xbox nao liberou o acesso ao Minecraft para esta conta."));

            // Minecraft
            Dictionary<string, object> mc = Rede.PostJson(
                "https://api.minecraftservices.com/authentication/login_with_xbox",
                "{\"identityToken\":\"XBL3.0 x=" + uhs + ";" + tokenXsts + "\"}", null);
            string acessoMc = J.Txt(mc, "access_token");
            if (acessoMc == null)
            {
                string corpo = J.Txt(mc, "_corpo") ?? "";
                if (corpo.IndexOf("Invalid app registration", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new Exception("o aplicativo do ZIM Play ainda nao foi aprovado pela Mojang. " +
                        "Isso leva dias e nao depende de voce: assim que aprovarem, o login passa a funcionar.");
                throw new Exception(ExplicarErro(mc, "o Minecraft nao aceitou o login."));
            }

            Dictionary<string, object> perfil = Rede.GetJson(
                "https://api.minecraftservices.com/minecraft/profile", acessoMc);
            string nome = J.Txt(perfil, "name");
            if (nome == null)
                throw new Exception("esta conta Microsoft nao tem Minecraft Java comprado. " +
                    "Confira se entrou com a conta certa.");
            Conta conta = new Conta();
            conta.Nome = nome;
            conta.Uuid = J.Txt(perfil, "id") ?? "";
            conta.Tipo = "microsoft";
            conta.AccessToken = acessoMc;
            if (!string.IsNullOrEmpty(refresh)) conta.RefreshProtegido = Cofre.Proteger(refresh);
            foreach (object item in J.Lista(J.Pegar(perfil, "skins")))
            {
                Dictionary<string, object> skin = J.Obj(item);
                if (J.Txt(skin, "state") == "ACTIVE") conta.SkinUrl = J.Txt(skin, "url") ?? "";
            }
            return conta;
        }

        static string ExplicarErro(Dictionary<string, object> resp, string padrao)
        {
            string descricao = J.Txt(resp, "error_description");
            string erro = J.Txt(resp, "error");
            if (erro == "access_denied") return "voce cancelou o login na pagina da Microsoft.";
            if (descricao != null && descricao.IndexOf("AADSTS700016", StringComparison.Ordinal) >= 0)
                return "o ID do aplicativo nao foi encontrado na Microsoft. Confira o ID colado nas configuracoes.";
            return padrao;
        }

        public static void TrocarSkin(Conta conta, string caminhoPng, bool modeloFino)
        {
            if (conta.Tipo != "microsoft" || string.IsNullOrEmpty(conta.AccessToken))
                throw new Exception("entre com sua conta Microsoft primeiro para trocar a skin.");
            string limite = "----ZIMPlay" + Guid.NewGuid().ToString("N");
            HttpWebRequest req = (HttpWebRequest)WebRequest.Create(
                "https://api.minecraftservices.com/minecraft/profile/skins");
            req.Method = "POST";
            req.ContentType = "multipart/form-data; boundary=" + limite;
            req.Headers[HttpRequestHeader.Authorization] = "Bearer " + conta.AccessToken;
            req.UserAgent = "ZIMPlay/" + Program.VersaoLauncher;
            using (MemoryStream ms = new MemoryStream())
            {
                Escrever(ms, "--" + limite + "\r\nContent-Disposition: form-data; name=\"variant\"\r\n\r\n" +
                    (modeloFino ? "slim" : "classic") + "\r\n");
                Escrever(ms, "--" + limite + "\r\nContent-Disposition: form-data; name=\"file\"; filename=\"skin.png\"\r\nContent-Type: image/png\r\n\r\n");
                byte[] png = File.ReadAllBytes(caminhoPng);
                ms.Write(png, 0, png.Length);
                Escrever(ms, "\r\n--" + limite + "--\r\n");
                byte[] corpo = ms.ToArray();
                req.ContentLength = corpo.Length;
                using (Stream s = req.GetRequestStream()) s.Write(corpo, 0, corpo.Length);
            }
            try
            {
                using (HttpWebResponse resp = (HttpWebResponse)req.GetResponse()) { }
            }
            catch (WebException ex)
            {
                int codigo = ex.Response == null ? 0 : (int)((HttpWebResponse)ex.Response).StatusCode;
                throw new Exception("a Mojang nao aceitou essa skin (erro " + codigo +
                    "). Confira se a imagem e um PNG de skin de Minecraft (64x64).");
            }
        }
        static void Escrever(Stream s, string texto)
        {
            byte[] b = Encoding.UTF8.GetBytes(texto);
            s.Write(b, 0, b.Length);
        }
    }

    static class Arquivos
    {
        public static string LimparNome(string nome)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) nome = nome.Replace(c, '-');
            nome = nome.Trim();
            return nome.Length == 0 ? "Instancia" : nome;
        }
        public static void CopiarPasta(string origem, string destino, Action<string> avisar)
        {
            Directory.CreateDirectory(destino);
            foreach (string arquivo in Directory.GetFiles(origem))
            {
                string alvo = Path.Combine(destino, Path.GetFileName(arquivo));
                if (!File.Exists(alvo)) File.Copy(arquivo, alvo);
            }
            foreach (string pasta in Directory.GetDirectories(origem))
            {
                if (avisar != null) avisar("Copiando " + Path.GetFileName(pasta) + "...");
                CopiarPasta(pasta, Path.Combine(destino, Path.GetFileName(pasta)), avisar);
            }
        }
        public static long TamanhoPasta(string pasta)
        {
            long total = 0;
            if (!Directory.Exists(pasta)) return 0;
            foreach (string f in Directory.GetFiles(pasta, "*", SearchOption.AllDirectories))
                try { total += new FileInfo(f).Length; } catch { }
            return total;
        }
        public static string TamanhoBonito(long bytes)
        {
            if (bytes < 1024) return bytes + " B";
            if (bytes < 1024 * 1024) return (bytes / 1024) + " KB";
            if (bytes < 1024L * 1024 * 1024) return (bytes / (1024 * 1024)) + " MB";
            return (bytes / (1024.0 * 1024 * 1024)).ToString("0.0") + " GB";
        }
    }

    class Motor
    {
        readonly string raiz;
        readonly Instancia instancia;
        readonly Conta conta;
        readonly Action<string, int> avisar;
        public bool Reparar = false;
        public bool SomenteConferir = false;

        public Motor(string raiz, Instancia instancia, Conta conta, Action<string, int> avisar)
        {
            this.raiz = raiz; this.instancia = instancia; this.conta = conta; this.avisar = avisar;
            Directory.CreateDirectory(raiz);
        }

        public string PastaJogo
        {
            get
            {
                // A instancia Principal continua usando a pasta antiga, para
                // nao perder os mundos de quem ja jogava na etapa 1.
                if (instancia.Nome == "Principal") return Path.Combine(raiz, "jogo");
                return Path.Combine(raiz, "instancias", Arquivos.LimparNome(instancia.Nome));
            }
        }

        void BaixarConferindo(string url, string destino, string shaEsperado, string rotulo, int pct)
        {
            if (File.Exists(destino) && (shaEsperado == null || Rede.Sha1(destino) == shaEsperado)) return;
            if (File.Exists(destino) && shaEsperado != null)
                avisar("Arquivo quebrado encontrado, baixando de novo: " + Path.GetFileName(destino), pct);
            Directory.CreateDirectory(Path.GetDirectoryName(destino));
            avisar(rotulo, pct);
            string tmp = destino + ".baixando";
            using (WebClient wc = Rede.Novo()) wc.DownloadFile(url, tmp);
            if (shaEsperado != null && Rede.Sha1(tmp) != shaEsperado)
            {
                File.Delete(tmp);
                throw new Exception("o arquivo " + Path.GetFileName(destino) + " veio quebrado no download. Tente de novo.");
            }
            if (File.Exists(destino)) File.Delete(destino);
            File.Move(tmp, destino);
        }

        int JavaNecessario(string versao)
        {
            string[] p = versao.Split('.');
            int menor = 0, patch = 0;
            if (p.Length > 1) int.TryParse(p[1], out menor);
            if (p.Length > 2) int.TryParse(p[2], out patch);
            if (menor <= 16) return 8;
            if (menor < 20 || (menor == 20 && patch <= 4)) return 17;
            return 21;
        }

        string GarantirJava(int versaoJava)
        {
            string pasta = Path.Combine(raiz, "java", versaoJava.ToString());
            string exe = Path.Combine(pasta, "bin", "javaw.exe");
            if (File.Exists(exe) && !Reparar) return exe;
            if (File.Exists(exe)) return exe;
            avisar("Baixando o Java " + versaoJava + " certo pra essa versao (fonte oficial Adoptium)...", 8);
            string api = "https://api.adoptium.net/v3/binary/latest/" + versaoJava +
                "/ga/windows/x64/jre/hotspot/normal/eclipse";
            string zip = Path.Combine(raiz, "java" + versaoJava + ".zip");
            using (WebClient wc = Rede.Novo()) wc.DownloadFile(api, zip);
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
            foreach (object r in J.Lista(regrasObj))
            {
                Dictionary<string, object> regra = J.Obj(r);
                bool aplica = true;
                object osObj = J.Pegar(regra, "os");
                if (osObj != null)
                {
                    string osNome = J.Txt(J.Obj(osObj), "name");
                    aplica = osNome == null || osNome == "windows";
                }
                if (aplica) permitido = J.Txt(regra, "action") == "allow";
            }
            return permitido;
        }

        public Process PrepararEAbrir()
        {
            string versao = instancia.Versao;
            avisar("Procurando a versao " + versao + " na Mojang...", 3);
            Dictionary<string, object> manifesto = J.Ler(Rede.BaixarTexto(
                "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"));
            string urlVersao = null;
            foreach (object item in J.Lista(manifesto["versions"]))
            {
                Dictionary<string, object> v = J.Obj(item);
                if (J.Txt(v, "id") == versao) { urlVersao = J.Txt(v, "url"); break; }
            }
            if (urlVersao == null) throw new Exception("versao " + versao + " nao encontrada na lista oficial.");

            Dictionary<string, object> dados = J.Ler(Rede.BaixarTexto(urlVersao));
            string pastaVersao = Path.Combine(raiz, "versions", versao);
            string pastaJogo = PastaJogo;
            Directory.CreateDirectory(pastaVersao);
            Directory.CreateDirectory(pastaJogo);
            Directory.CreateDirectory(Path.Combine(pastaJogo, "saves"));
            Directory.CreateDirectory(Path.Combine(pastaJogo, "mods"));
            Directory.CreateDirectory(Path.Combine(pastaJogo, "resourcepacks"));

            Dictionary<string, object> cliente = J.Obj(J.Obj(dados["downloads"])["client"]);
            string jarJogo = Path.Combine(pastaVersao, versao + ".jar");
            BaixarConferindo(J.Txt(cliente, "url"), jarJogo, J.Txt(cliente, "sha1"),
                "Baixando o Minecraft " + versao + " da Mojang...", 15);

            List<string> classpath = new List<string>();
            string pastaNativas = Path.Combine(pastaVersao, "nativas");
            Directory.CreateDirectory(pastaNativas);
            ArrayList libs = J.Lista(dados["libraries"]);
            for (int i = 0; i < libs.Count; i++)
            {
                Dictionary<string, object> lib = J.Obj(libs[i]);
                object regras = J.Pegar(lib, "rules");
                if (regras != null && !RegraPermiteWindows(regras)) continue;
                Dictionary<string, object> downloads = J.Obj(lib["downloads"]);
                int pct = 20 + (int)(30.0 * i / Math.Max(1, libs.Count));
                object artefato = J.Pegar(downloads, "artifact");
                if (artefato != null)
                {
                    Dictionary<string, object> a = J.Obj(artefato);
                    string destino = Path.Combine(raiz, "libraries",
                        J.Txt(a, "path").Replace('/', Path.DirectorySeparatorChar));
                    BaixarConferindo(J.Txt(a, "url"), destino, J.Txt(a, "sha1"),
                        "Baixando pecas do jogo (" + (i + 1) + "/" + libs.Count + ")...", pct);
                    classpath.Add(destino);
                }
                object classifs = J.Pegar(downloads, "classifiers");
                if (classifs != null)
                {
                    object nat = J.Pegar(J.Obj(classifs), "natives-windows");
                    if (nat != null)
                    {
                        Dictionary<string, object> n = J.Obj(nat);
                        string destino = Path.Combine(raiz, "libraries",
                            J.Txt(n, "path").Replace('/', Path.DirectorySeparatorChar));
                        BaixarConferindo(J.Txt(n, "url"), destino, J.Txt(n, "sha1"),
                            "Baixando pecas do Windows...", pct);
                        using (ZipArchive zip = ZipFile.OpenRead(destino))
                            foreach (ZipArchiveEntry e in zip.Entries)
                                if (e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                                    e.ExtractToFile(Path.Combine(pastaNativas, e.Name), true);
                    }
                }
            }

            string classePrincipal = J.Txt(dados, "mainClass");
            if (instancia.Loader == "fabric")
                classePrincipal = PrepararFabric(versao, classpath);
            classpath.Add(jarJogo);

            Dictionary<string, object> indice = J.Obj(dados["assetIndex"]);
            string idIndice = J.Txt(indice, "id");
            string caminhoIndice = Path.Combine(raiz, "assets", "indexes", idIndice + ".json");
            BaixarConferindo(J.Txt(indice, "url"), caminhoIndice, J.Txt(indice, "sha1"),
                "Baixando a lista de recursos...", 55);
            Dictionary<string, object> objetos = J.Obj(
                J.Obj(J.Ser.DeserializeObject(File.ReadAllText(caminhoIndice)))["objects"]);
            int feitos = 0;
            foreach (KeyValuePair<string, object> par in objetos)
            {
                string hash = J.Txt(J.Obj(par.Value), "hash");
                string destino = Path.Combine(raiz, "assets", "objects",
                    hash.Substring(0, 2), hash);
                int pct = 55 + (int)(35.0 * feitos / Math.Max(1, objetos.Count));
                BaixarConferindo("https://resources.download.minecraft.net/" +
                    hash.Substring(0, 2) + "/" + hash, destino, hash,
                    "Baixando sons e texturas (" + feitos + "/" + objetos.Count + ")...", pct);
                feitos++;
            }

            if (SomenteConferir)
            {
                avisar("Conferencia pronta: arquivos do jogo inteiros e certinhos.", 100);
                return null;
            }
            string java = GarantirJava(JavaNecessario(versao));
            avisar("Abrindo o Minecraft " + versao + "...", 97);
            string argumentos = MontarArgumentos(dados, classePrincipal, pastaJogo, pastaNativas, classpath, idIndice);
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

        // Fabric oficial: perfil publicado pelo proprio Fabric (meta.fabricmc.net)
        string PrepararFabric(string versao, List<string> classpath)
        {
            avisar("Preparando o Fabric (leve) para a " + versao + "...", 52);
            ArrayList loaders = J.Lista(J.Ser.DeserializeObject(Rede.BaixarTexto(
                "https://meta.fabricmc.net/v2/versions/loader/" + versao)));
            string loaderVersao = null;
            foreach (object item in loaders)
            {
                Dictionary<string, object> loader = J.Obj(J.Pegar(J.Obj(item), "loader"));
                object estavel = J.Pegar(loader, "stable");
                if (estavel != null && estavel.ToString().ToLowerInvariant() == "true")
                { loaderVersao = J.Txt(loader, "version"); break; }
                if (loaderVersao == null) loaderVersao = J.Txt(loader, "version");
            }
            if (loaderVersao == null)
                throw new Exception("o Fabric nao tem versao para o Minecraft " + versao +
                    ". Use a 1.16.5 para o pacote leve, ou jogue sem mods nesta versao.");
            Dictionary<string, object> perfil = J.Ler(Rede.BaixarTexto(
                "https://meta.fabricmc.net/v2/versions/loader/" + versao + "/" + loaderVersao + "/profile/json"));
            foreach (object item in J.Lista(J.Pegar(perfil, "libraries")))
            {
                Dictionary<string, object> lib = J.Obj(item);
                string nome = J.Txt(lib, "name");
                string baseUrl = J.Txt(lib, "url") ?? "https://maven.fabricmc.net/";
                if (!baseUrl.EndsWith("/")) baseUrl += "/";
                string caminho = CaminhoMaven(nome);
                string destino = Path.Combine(raiz, "libraries",
                    caminho.Replace('/', Path.DirectorySeparatorChar));
                BaixarConferindo(baseUrl + caminho, destino, null,
                    "Baixando peca do Fabric...", 53);
                classpath.Add(destino);
            }
            string classe = J.Txt(perfil, "mainClass");
            return classe ?? "net.fabricmc.loader.impl.launch.knot.KnotClient";
        }

        public static string CaminhoMaven(string coordenada)
        {
            string[] p = coordenada.Split(':');
            if (p.Length < 3) return coordenada.Replace(':', '/') + ".jar";
            return p[0].Replace('.', '/') + "/" + p[1] + "/" + p[2] + "/" + p[1] + "-" + p[2] + ".jar";
        }

        long MemoriaTotalMB()
        {
            try
            {
                using (Process p = Process.Start(new ProcessStartInfo {
                    FileName = "wmic", Arguments = "computersystem get TotalPhysicalMemory",
                    UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true }))
                {
                    string saida = p.StandardOutput.ReadToEnd();
                    p.WaitForExit(3000);
                    foreach (string linha in saida.Split('\n'))
                    {
                        long bytes;
                        if (long.TryParse(linha.Trim(), out bytes) && bytes > 0)
                            return bytes / (1024 * 1024);
                    }
                }
            }
            catch { }
            return 4096;
        }

        string MontarArgumentos(Dictionary<string, object> dados, string classePrincipal,
            string pastaJogo, string pastaNativas, List<string> classpath, string idIndice)
        {
            long totalMb = MemoriaTotalMB();
            long xmx = totalMb <= 3072 ? 1024 : (totalMb <= 6144 ? 1536 : 2560);
            StringBuilder sb = new StringBuilder();
            sb.Append("-Xmx").Append(xmx).Append("M -Xms256M ");
            sb.Append("-XX:+UseG1GC -XX:MaxGCPauseMillis=50 ");
            sb.Append("-Djava.library.path=\"").Append(pastaNativas).Append("\" ");
            sb.Append("-cp \"").Append(string.Join(";", classpath.ToArray())).Append("\" ");
            sb.Append(classePrincipal).Append(' ');

            string modelo = J.Txt(dados, "minecraftArguments");
            if (modelo == null)
            {
                List<string> partes = new List<string>();
                Dictionary<string, object> args = J.Obj(dados["arguments"]);
                foreach (object a in J.Lista(args["game"]))
                    if (a is string) partes.Add((string)a);
                modelo = string.Join(" ", partes.ToArray());
            }
            bool microsoft = conta.Tipo == "microsoft" && !string.IsNullOrEmpty(conta.AccessToken);
            string uuid = microsoft ? conta.Uuid : Guid.NewGuid().ToString("N");
            modelo = modelo
                .Replace("${auth_player_name}", conta.Nome)
                .Replace("${version_name}", instancia.Versao)
                .Replace("${game_directory}", "\"" + pastaJogo + "\"")
                .Replace("${assets_root}", "\"" + Path.Combine(raiz, "assets") + "\"")
                .Replace("${assets_index_name}", idIndice)
                .Replace("${auth_uuid}", uuid)
                .Replace("${auth_access_token}", microsoft ? conta.AccessToken : "0")
                .Replace("${user_type}", microsoft ? "msa" : "legacy")
                .Replace("${version_type}", "release")
                .Replace("${user_properties}", "{}")
                .Replace("${auth_session}", microsoft ? conta.AccessToken : "0");
            sb.Append(modelo);
            if (!string.IsNullOrEmpty(instancia.Servidor))
            {
                string servidor = instancia.Servidor.Trim();
                string porta = "25565";
                int doisPontos = servidor.LastIndexOf(':');
                if (doisPontos > 0)
                {
                    porta = servidor.Substring(doisPontos + 1);
                    servidor = servidor.Substring(0, doisPontos);
                }
                sb.Append(" --server ").Append(servidor).Append(" --port ").Append(porta);
            }
            return sb.ToString();
        }
    }

    // ---------- loja de mods (Modrinth, fonte oficial dos mods) ----------
    static class Modrinth
    {
        public class Resultado
        {
            public string Slug, Titulo, Descricao, Tipo;
            public override string ToString()
            {
                return Titulo + "  -  " + (Descricao.Length > 90 ? Descricao.Substring(0, 90) + "..." : Descricao);
            }
        }
        public static List<Resultado> Buscar(string texto, string tipo, string versaoMc)
        {
            string facets = "[[\"project_type:" + tipo + "\"],[\"versions:" + versaoMc + "\"]" +
                (tipo == "mod" ? ",[\"categories:fabric\"]" : "") + "]";
            string url = "https://api.modrinth.com/v2/search?limit=25&query=" +
                Uri.EscapeDataString(texto) + "&facets=" + Uri.EscapeDataString(facets);
            Dictionary<string, object> resp = J.Ler(Rede.BaixarTexto(url));
            List<Resultado> lista = new List<Resultado>();
            foreach (object item in J.Lista(J.Pegar(resp, "hits")))
            {
                Dictionary<string, object> h = J.Obj(item);
                lista.Add(new Resultado {
                    Slug = J.Txt(h, "slug") ?? J.Txt(h, "project_id"),
                    Titulo = J.Txt(h, "title") ?? "?",
                    Descricao = J.Txt(h, "description") ?? "",
                    Tipo = tipo
                });
            }
            return lista;
        }

        // Instala a versao certa do projeto e as dependencias obrigatorias.
        // Devolve o nome do arquivo e o tamanho, para avisar o peso.
        public static string Instalar(string slug, string tipo, string versaoMc,
            string pastaDestino, Action<string, int> avisar)
        {
            HashSet<string> feitos = new HashSet<string>();
            return InstalarInterno(slug, tipo, versaoMc, pastaDestino, avisar, feitos);
        }
        static string InstalarInterno(string slug, string tipo, string versaoMc,
            string pastaDestino, Action<string, int> avisar, HashSet<string> feitos)
        {
            if (!feitos.Add(slug)) return "";
            string url = "https://api.modrinth.com/v2/project/" + Uri.EscapeDataString(slug) +
                "/version?game_versions=" + Uri.EscapeDataString("[\"" + versaoMc + "\"]") +
                (tipo == "mod" ? "&loaders=" + Uri.EscapeDataString("[\"fabric\"]") : "");
            ArrayList versoes = J.Lista(J.Ser.DeserializeObject(Rede.BaixarTexto(url)));
            if (versoes.Count == 0)
                throw new Exception("nao achei " + slug + " para o Minecraft " + versaoMc +
                    (tipo == "mod" ? " com Fabric" : "") + ".");
            Dictionary<string, object> escolhida = null;
            foreach (object item in versoes)
            {
                Dictionary<string, object> v = J.Obj(item);
                if (J.Txt(v, "version_type") == "release") { escolhida = v; break; }
                if (escolhida == null) escolhida = v;
            }
            // dependencias obrigatorias primeiro
            foreach (object depObj in J.Lista(J.Pegar(escolhida, "dependencies")))
            {
                Dictionary<string, object> dep = J.Obj(depObj);
                if (J.Txt(dep, "dependency_type") != "required") continue;
                string depId = J.Txt(dep, "project_id");
                if (depId != null)
                {
                    try { InstalarInterno(depId, tipo, versaoMc, pastaDestino, avisar, feitos); }
                    catch { /* dependencia opcional na pratica: segue sem travar */ }
                }
            }
            Dictionary<string, object> arquivo = null;
            foreach (object fObj in J.Lista(J.Pegar(escolhida, "files")))
            {
                Dictionary<string, object> f = J.Obj(fObj);
                object principal = J.Pegar(f, "primary");
                if (principal != null && principal.ToString().ToLowerInvariant() == "true")
                { arquivo = f; break; }
                if (arquivo == null) arquivo = f;
            }
            if (arquivo == null) throw new Exception(slug + " nao tem arquivo para baixar.");
            string nomeArquivo = J.Txt(arquivo, "filename");
            string endereco = J.Txt(arquivo, "url");
            long tamanho = 0;
            object tamObj = J.Pegar(arquivo, "size");
            if (tamObj != null) long.TryParse(tamObj.ToString(), out tamanho);
            string sha1 = J.Txt(J.Obj(J.Pegar(arquivo, "hashes")), "sha1");
            Directory.CreateDirectory(pastaDestino);
            string destino = Path.Combine(pastaDestino, nomeArquivo);
            avisar("Baixando " + nomeArquivo + " (" + Arquivos.TamanhoBonito(tamanho) +
                ", " + Peso(tamanho) + ") do Modrinth...", 60);
            if (!File.Exists(destino) || (sha1 != null && Rede.Sha1(destino) != sha1))
            {
                string tmp = destino + ".baixando";
                using (WebClient wc = Rede.Novo()) wc.DownloadFile(endereco, tmp);
                if (sha1 != null && Rede.Sha1(tmp) != sha1)
                {
                    File.Delete(tmp);
                    throw new Exception(nomeArquivo + " veio quebrado no download. Tente de novo.");
                }
                if (File.Exists(destino)) File.Delete(destino);
                File.Move(tmp, destino);
            }
            return nomeArquivo + " (" + Arquivos.TamanhoBonito(tamanho) + ", " + Peso(tamanho) + ")";
        }
        public static string Peso(long bytes)
        {
            if (bytes < 2 * 1024 * 1024) return "leve";
            if (bytes < 15 * 1024 * 1024) return "medio";
            return "pesado, pode cair o FPS";
        }
    }

    // ---------- atualizacao do proprio ZIM Play ----------
    // Detecta sozinho ao abrir, mas NUNCA baixa sozinho: a pessoa le o que
    // chegou e aperta Atualizar. Fonte unica: o GitHub oficial do projeto.
    class InfoAtualizacao
    {
        public string Versao;
        public string UrlArquivo;
        public string Sha256;
        public string Novidades;
    }

    static class Atualizador
    {
        const string UrlVersao = "https://raw.githubusercontent.com/joprozim/ZIM-Play/main/versao.json";
        const string UrlNovidades = "https://raw.githubusercontent.com/joprozim/ZIM-Play/main/NOVIDADES.md";

        // Compara 4.1.0 com 4.0.9 do jeito certo (numero por numero).
        // Devolve -1 se a primeira e mais velha, 0 se igual, 1 se mais nova.
        public static int CompararVersoes(string a, string b)
        {
            int[] pa = Partes(a), pb = Partes(b);
            for (int i = 0; i < Math.Max(pa.Length, pb.Length); i++)
            {
                int va = i < pa.Length ? pa[i] : 0;
                int vb = i < pb.Length ? pb[i] : 0;
                if (va != vb) return va < vb ? -1 : 1;
            }
            return 0;
        }
        static int[] Partes(string versao)
        {
            if (string.IsNullOrEmpty(versao)) return new int[0];
            string limpa = versao.Trim().TrimStart('v', 'V');
            int corte = limpa.IndexOfAny(new char[] { '-', '+', ' ' });
            if (corte >= 0) limpa = limpa.Substring(0, corte);
            string[] pedacos = limpa.Split('.');
            int[] numeros = new int[pedacos.Length];
            for (int i = 0; i < pedacos.Length; i++)
            {
                int n;
                numeros[i] = int.TryParse(pedacos[i], out n) ? n : 0;
            }
            return numeros;
        }

        // Devolve null quando ja esta na mais nova. Erro de rede vira excecao
        // para quem chamou decidir: na abertura, silencio; no botao, aviso.
        public static InfoAtualizacao Conferir()
        {
            string texto = Rede.BaixarTextoComPrazo(
                UrlVersao + "?t=" + DateTime.UtcNow.Ticks, 8000);
            Dictionary<string, object> dados = J.Ler(texto);
            InfoAtualizacao info = new InfoAtualizacao();
            info.Versao = J.Txt(dados, "versao");
            info.UrlArquivo = J.Txt(dados, "arquivo_url");
            info.Sha256 = J.Txt(dados, "sha256");
            if (string.IsNullOrEmpty(info.Versao) || string.IsNullOrEmpty(info.UrlArquivo))
                throw new Exception("O registro de versao do GitHub veio incompleto.");
            if (CompararVersoes(info.Versao, Program.VersaoLauncher) <= 0)
                return null;
            ValidarUrlOficial(info.UrlArquivo);
            info.Novidades = LerNovidadesDaVersao(info.Versao);
            return info;
        }

        static void ValidarUrlOficial(string url)
        {
            Uri uri;
            if (!Uri.TryCreate(url, UriKind.Absolute, out uri) ||
                uri.Scheme != "https" ||
                !string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) ||
                !uri.AbsolutePath.StartsWith("/joprozim/ZIM-Play/releases/download/",
                    StringComparison.OrdinalIgnoreCase) ||
                !uri.AbsolutePath.EndsWith("/ZIMPlay.exe", StringComparison.OrdinalIgnoreCase))
                throw new Exception("O endereco da atualizacao nao e o oficial do ZIM Play. Nao baixei nada.");
        }

        // Pega so a secao da versao nova no NOVIDADES.md, para explicar bem.
        static string LerNovidadesDaVersao(string versao)
        {
            try
            {
                string texto = Rede.BaixarTextoComPrazo(
                    UrlNovidades + "?t=" + DateTime.UtcNow.Ticks, 8000);
                string[] linhas = texto.Replace("\r\n", "\n").Split('\n');
                StringBuilder secao = new StringBuilder();
                bool dentro = false;
                foreach (string linha in linhas)
                {
                    if (linha.StartsWith("## "))
                    {
                        if (dentro) break;
                        dentro = linha.IndexOf(versao, StringComparison.Ordinal) >= 0;
                        if (dentro) continue;
                    }
                    if (dentro) secao.AppendLine(linha.TrimStart('-', ' '));
                }
                string resultado = secao.ToString().Trim();
                if (resultado.Length > 0) return resultado;
            }
            catch { }
            return "Esta versao ainda nao tem a explicacao escrita no NOVIDADES.md.\n" +
                   "Por seguranca, so atualize se voce confia e quer mesmo.";
        }

        // Baixa para arquivo temporario ao lado do programa, confere e troca.
        // Mundos, contas e configuracoes ficam na pasta ZIMPlay-dados e nao
        // sao tocados. Se algo falhar, a versao atual continua funcionando.
        public static void BaixarETrocar(InfoAtualizacao info, Action<string, int> avisar)
        {
            ValidarUrlOficial(info.UrlArquivo);
            string caminhoAtual = Application.ExecutablePath;
            string pasta = Path.GetDirectoryName(caminhoAtual);
            string temporario = Path.Combine(pasta, "ZIMPlay-novo.exe.baixando");
            string reserva = Path.Combine(pasta, "ZIMPlay-antigo.exe");
            try
            {
                if (File.Exists(temporario)) File.Delete(temporario);
                using (WebClient wc = Rede.Novo())
                {
                    wc.DownloadProgressChanged += delegate(object s, DownloadProgressChangedEventArgs e)
                    {
                        avisar("Baixando a atualizacao " + info.Versao + "... " +
                               e.ProgressPercentage + "%", e.ProgressPercentage);
                    };
                    wc.DownloadFile(info.UrlArquivo, temporario);
                }
                avisar("Conferindo o arquivo baixado...", 95);
                ConferirArquivoNovo(temporario, info);

                // Troca segura: o Windows deixa renomear o programa aberto.
                if (File.Exists(reserva)) File.Delete(reserva);
                File.Move(caminhoAtual, reserva);
                try
                {
                    File.Move(temporario, caminhoAtual);
                }
                catch
                {
                    // Volta atras: a versao atual nao pode sumir.
                    try { File.Move(reserva, caminhoAtual); } catch { }
                    throw;
                }
                avisar("Atualizacao pronta. Abrindo a versao " + info.Versao + "...", 100);
                Process.Start(caminhoAtual);
            }
            catch
            {
                try { if (File.Exists(temporario)) File.Delete(temporario); } catch { }
                throw;
            }
        }

        static void ConferirArquivoNovo(string caminho, InfoAtualizacao info)
        {
            FileInfo arquivo = new FileInfo(caminho);
            if (!arquivo.Exists || arquivo.Length < 10000)
                throw new Exception("O arquivo baixado veio pequeno demais. Nao troquei nada.");
            using (FileStream fs = File.OpenRead(caminho))
            {
                if (fs.ReadByte() != 'M' || fs.ReadByte() != 'Z')
                    throw new Exception("O arquivo baixado nao e um programa do Windows. Nao troquei nada.");
            }
            if (!string.IsNullOrEmpty(info.Sha256) &&
                !string.Equals(Rede.Sha256(caminho), info.Sha256.Trim(),
                    StringComparison.OrdinalIgnoreCase))
                throw new Exception("A conferencia do arquivo nao bateu. Nao troquei nada.");
            string versaoArquivo = FileVersionInfo.GetVersionInfo(caminho).FileVersion;
            if (string.IsNullOrEmpty(versaoArquivo) ||
                CompararVersoes(versaoArquivo, info.Versao) != 0)
                throw new Exception("O programa baixado diz ser a versao " +
                    (versaoArquivo ?? "?") + ", nao a " + info.Versao + ". Nao troquei nada.");
        }
    }

    class Janela : Form
    {
        ComboBox comboConta, comboInstancia, comboVersao;
        TextBox nomeOffline, servidor;
        Button jogar;
        ProgressBar barra;
        Label status, ram, tempoJogado;
        CheckBox fecharAoAbrir, snapshots;
        PictureBox fotoSkin;
        Panel fundo;
        Panel faixaAtualizacao;
        Label textoAtualizacao;
        Button botaoAtualizar;
        InfoAtualizacao atualizacaoDisponivel;
        bool conferindoAtualizacao;
        string raiz;
        Config config;
        string caminhoConfig;
        DateTime inicioSessao;
        Instancia instanciaSessao;

        static readonly Color Verde = Color.FromArgb(46, 230, 168);
        static readonly Color FundoEscuro = Color.FromArgb(11, 18, 32);
        static readonly Color TextoFraco = Color.FromArgb(159, 179, 200);
        static readonly Color Azul = Color.FromArgb(125, 211, 252);

        public Janela()
        {
            string baseDir = AppDomain.CurrentDomain.BaseDirectory;
            raiz = Path.Combine(baseDir, "ZIMPlay-dados");
            try { Directory.CreateDirectory(raiz); }
            catch
            {
                raiz = Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.ApplicationData), "ZIMPlay-dados");
                Directory.CreateDirectory(raiz);
            }
            caminhoConfig = Path.Combine(raiz, "zimplay.json");
            config = CarregarConfig();

            Text = "ZIM Play " + Program.VersaoLauncher;
            Width = 920; Height = 730;
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = FundoEscuro;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 11F);
            MinimumSize = new Size(820, 650);

            fundo = new Panel { Dock = DockStyle.Fill, BackColor = FundoEscuro };
            Controls.Add(fundo);

            Rotulo("ZIM Play", 28, 16, 34, true, Verde);
            Rotulo("Minecraft Java leve, sem pesar no PC", 30, 70, 13, false, TextoFraco);
            fotoSkin = new PictureBox {
                Left = 820, Top = 16, Width = 64, Height = 64,
                SizeMode = PictureBoxSizeMode.StretchImage, BackColor = Color.FromArgb(20, 32, 54)
            };
            fundo.Controls.Add(fotoSkin);
            Rotulo("Seu personagem", 806, 84, 9, false, TextoFraco);

            Rotulo("Conta:", 30, 108, 11, false, Color.White);
            comboConta = Caixa(30, 134, 330);
            comboConta.SelectedIndexChanged += delegate { TrocarConta(); };
            Botao("Entrar com Microsoft", 370, 132, 190, delegate { EntrarMicrosoft(); });
            Botao("Contas", 570, 132, 110, delegate { GerenciarContas(); });

            Rotulo("Nome no teste offline (sem conta Microsoft):", 30, 176, 10, false, TextoFraco);
            nomeOffline = new TextBox { Left = 30, Top = 200, Width = 330, Font = new Font("Segoe UI", 12F) };
            fundo.Controls.Add(nomeOffline);
            Botao("Trocar skin", 370, 198, 150, delegate { TrocarSkin(); });

            Rotulo("Instancia (cada uma com seus mundos e mods):", 30, 240, 11, false, Color.White);
            comboInstancia = Caixa(30, 266, 430);
            comboInstancia.SelectedIndexChanged += delegate { TrocarInstancia(); };
            Botao("Nova", 470, 264, 90, delegate { NovaInstancia(); });
            Botao("Importar", 570, 264, 110, delegate { Importar(); });
            Botao("Backup de mundo", 690, 264, 170, delegate { BackupMundo(); });

            Rotulo("Versao do Minecraft (as leves pro seu PC vem primeiro):", 30, 308, 11, false, Color.White);
            comboVersao = Caixa(30, 334, 430);
            comboVersao.Items.AddRange(new object[] {
                "1.16.5  - leve, otima pro Windows 7",
                "1.12.2  - leve, classica dos mods",
                "1.8.9   - a mais leve de todas"
            });
            comboVersao.SelectedIndexChanged += delegate { TrocarVersao(); };
            snapshots = new CheckBox {
                Text = "Mostrar versoes de teste (snapshots)",
                Left = 470, Top = 338, Width = 300, ForeColor = Color.White,
                Checked = config.MostrarSnapshots
            };
            snapshots.CheckedChanged += delegate {
                config.MostrarSnapshots = snapshots.Checked; SalvarConfig();
                if (snapshots.Checked) CarregarVersoesDaMojang();
            };
            fundo.Controls.Add(snapshots);

            Rotulo("Servidor favorito (opcional, entra direto):", 30, 376, 10, false, TextoFraco);
            servidor = new TextBox { Left = 30, Top = 400, Width = 430, Font = new Font("Segoe UI", 12F) };
            servidor.TextChanged += delegate {
                InstanciaAtual().Servidor = servidor.Text.Trim(); SalvarConfig();
            };
            fundo.Controls.Add(servidor);
            tempoJogado = Rotulo("", 470, 404, 10, false, TextoFraco);

            jogar = new Button {
                Text = "JOGAR", Left = 30, Top = 444, Width = 830, Height = 84,
                Font = new Font("Segoe UI", 30F, FontStyle.Bold),
                BackColor = Verde, ForeColor = Color.FromArgb(6, 32, 24),
                FlatStyle = FlatStyle.Flat
            };
            jogar.FlatAppearance.BorderSize = 0;
            jogar.Click += delegate { Comecar(false); };
            fundo.Controls.Add(jogar);

            // Botoes das etapas 3 e 4 (ligados nas proximas atualizacoes desta leva)
            Botao("Deixar leve (FPS)", 30, 540, 170, delegate { DeixarLeve(); });
            Botao("Loja de mods", 210, 540, 150, delegate { LojaMods(); });
            Botao("Mods e reparo", 370, 540, 150, delegate { ModsEReparo(); });
            Botao("Visual", 530, 540, 110, delegate { Visual(); });
            botaoAtualizar = Botao("Atualizar", 650, 540, 130, delegate { Atualizar(); });

            // Faixa de atualizacao: aparece sozinha quando tem versao nova.
            faixaAtualizacao = new Panel {
                Left = 30, Top = 582, Width = 830, Height = 42,
                BackColor = Color.FromArgb(8, 74, 54), Visible = false
            };
            textoAtualizacao = new Label {
                Left = 14, Top = 10, Width = 520, AutoSize = false, Height = 24,
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                ForeColor = Color.White, BackColor = Color.Transparent
            };
            faixaAtualizacao.Controls.Add(textoAtualizacao);
            Button atualizarAgora = new Button {
                Text = "Atualizar", Left = 548, Top = 5, Width = 140, Height = 32,
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                BackColor = Verde, ForeColor = Color.FromArgb(6, 32, 24),
                FlatStyle = FlatStyle.Flat
            };
            atualizarAgora.FlatAppearance.BorderSize = 0;
            atualizarAgora.Click += delegate { MostrarExplicacaoAtualizacao(); };
            faixaAtualizacao.Controls.Add(atualizarAgora);
            Button deixarDepois = new Button {
                Text = "Depois", Left = 698, Top = 5, Width = 118, Height = 32,
                Font = new Font("Segoe UI", 11F),
                BackColor = Color.FromArgb(20, 42, 66), ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            deixarDepois.FlatAppearance.BorderColor = Verde;
            deixarDepois.Click += delegate {
                faixaAtualizacao.Visible = false;
                Avisar("Tudo bem. A atualizacao fica esperando no botao Atualizar.", -1);
            };
            faixaAtualizacao.Controls.Add(deixarDepois);
            fundo.Controls.Add(faixaAtualizacao);

            fecharAoAbrir = new CheckBox {
                Text = "Fechar o ZIM Play quando o jogo abrir (libera memoria)",
                Left = 30, Top = 632, Width = 520, Checked = config.FecharAoAbrir,
                ForeColor = Color.White
            };
            fecharAoAbrir.CheckedChanged += delegate {
                config.FecharAoAbrir = fecharAoAbrir.Checked; SalvarConfig();
            };
            fundo.Controls.Add(fecharAoAbrir);

            barra = new ProgressBar { Left = 30, Top = 660, Width = 830, Height = 20, Minimum = 0, Maximum = 100 };
            fundo.Controls.Add(barra);
            status = Rotulo("Pronto. Escolha a conta, a instancia e aperte JOGAR.", 30, 686, 10, false, TextoFraco);
            ram = Rotulo("", 600, 686, 9, false, TextoFraco);

            RecarregarCombos();
            AplicarPapelDeFundo();
            AtualizarRam();
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 2000 };
            t.Tick += delegate { AtualizarRam(); };
            t.Start();
            if (config.MostrarSnapshots) CarregarVersoesDaMojang();
            // Detecta atualizacao sozinho, em segundo plano e sem travar:
            // se nao tiver internet ou versao nova, ninguem ve nada.
            Shown += delegate { ConferirAtualizacao(false); };
        }

        // ----- pecinhas da tela -----
        Label Rotulo(string texto, int x, int y, float tam, bool negrito, Color cor)
        {
            Label l = new Label {
                Text = texto, Left = x, Top = y, AutoSize = true,
                Font = new Font("Segoe UI", tam, negrito ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = cor, BackColor = Color.Transparent
            };
            fundo.Controls.Add(l);
            return l;
        }
        ComboBox Caixa(int x, int y, int largura)
        {
            ComboBox c = new ComboBox {
                Left = x, Top = y, Width = largura,
                DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 12F)
            };
            fundo.Controls.Add(c);
            return c;
        }
        Button Botao(string texto, int x, int y, int largura, EventHandler clique)
        {
            Button b = new Button {
                Text = texto, Left = x, Top = y, Width = largura, Height = 34,
                Font = new Font("Segoe UI", 11F),
                BackColor = Color.FromArgb(20, 42, 66), ForeColor = Color.White,
                FlatStyle = FlatStyle.Flat
            };
            b.FlatAppearance.BorderColor = Verde;
            b.Click += clique;
            fundo.Controls.Add(b);
            return b;
        }
        void SomClique()
        {
            if (config.Sons) System.Media.SystemSounds.Asterisk.Play();
        }
        void Avisar(string texto, int pct)
        {
            if (IsDisposed) return;
            BeginInvoke((MethodInvoker)delegate {
                status.Text = texto;
                if (pct >= 0) barra.Value = Math.Max(0, Math.Min(100, pct));
            });
        }
        void AtualizarRam()
        {
            long mb = Process.GetCurrentProcess().WorkingSet64 / (1024 * 1024);
            ram.Text = "ZIM Play: " + mb + " MB de RAM (meta < 50)";
        }
        void Erro(string titulo, Exception ex)
        {
            MessageBox.Show(titulo + "\n\nMotivo: " + ex.Message +
                "\n\nSeus mundos nao foram apagados.",
                "ZIM Play", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }

        // ----- configuracao -----
        Config CarregarConfig()
        {
            try
            {
                if (File.Exists(caminhoConfig))
                {
                    Config c = J.Ser.Deserialize<Config>(File.ReadAllText(caminhoConfig));
                    if (c != null && c.Contas.Count > 0 && c.Instancias.Count > 0) return c;
                }
            }
            catch { }
            Config novo = new Config();
            novo.Contas.Add(new Conta());
            novo.Instancias.Add(new Instancia());
            return novo;
        }
        void SalvarConfig()
        {
            try { File.WriteAllText(caminhoConfig, J.Ser.Serialize(config)); }
            catch { }
        }
        Conta ContaAtual()
        {
            int i = Math.Max(0, Math.Min(config.ContaAtual, config.Contas.Count - 1));
            return config.Contas[i];
        }
        Instancia InstanciaAtual()
        {
            int i = Math.Max(0, Math.Min(config.InstanciaAtual, config.Instancias.Count - 1));
            return config.Instancias[i];
        }
        void RecarregarCombos()
        {
            comboConta.Items.Clear();
            foreach (Conta c in config.Contas) comboConta.Items.Add(c);
            comboConta.SelectedIndex = Math.Max(0, Math.Min(config.ContaAtual, config.Contas.Count - 1));
            comboInstancia.Items.Clear();
            foreach (Instancia i in config.Instancias) comboInstancia.Items.Add(i);
            comboInstancia.SelectedIndex = Math.Max(0, Math.Min(config.InstanciaAtual, config.Instancias.Count - 1));
            nomeOffline.Text = ContaAtual().Tipo == "offline" ? ContaAtual().Nome : "";
            nomeOffline.Enabled = ContaAtual().Tipo == "offline";
            servidor.Text = InstanciaAtual().Servidor;
            SelecionarVersaoNaCaixa(InstanciaAtual().Versao);
            AtualizarTempoJogado();
            MostrarSkin();
        }
        void SelecionarVersaoNaCaixa(string versao)
        {
            for (int i = 0; i < comboVersao.Items.Count; i++)
                if (comboVersao.Items[i].ToString().StartsWith(versao + " ") ||
                    comboVersao.Items[i].ToString() == versao)
                { comboVersao.SelectedIndex = i; return; }
            comboVersao.Items.Insert(0, versao);
            comboVersao.SelectedIndex = 0;
        }
        string VersaoDaCaixa()
        {
            if (comboVersao.SelectedItem == null) return InstanciaAtual().Versao;
            string s = comboVersao.SelectedItem.ToString();
            int espaco = s.IndexOf(' ');
            return espaco > 0 ? s.Substring(0, espaco) : s;
        }
        void AtualizarTempoJogado()
        {
            long seg = InstanciaAtual().SegundosJogados;
            tempoJogado.Text = seg < 60 ? "Tempo jogado aqui: comecando agora" :
                "Tempo jogado aqui: " + (seg / 3600) + "h " + ((seg % 3600) / 60) + "min";
        }
        void TrocarConta()
        {
            if (comboConta.SelectedIndex < 0) return;
            config.ContaAtual = comboConta.SelectedIndex;
            nomeOffline.Text = ContaAtual().Tipo == "offline" ? ContaAtual().Nome : "";
            nomeOffline.Enabled = ContaAtual().Tipo == "offline";
            SalvarConfig();
            MostrarSkin();
        }
        void TrocarInstancia()
        {
            if (comboInstancia.SelectedIndex < 0) return;
            config.InstanciaAtual = comboInstancia.SelectedIndex;
            servidor.Text = InstanciaAtual().Servidor;
            SelecionarVersaoNaCaixa(InstanciaAtual().Versao);
            AtualizarTempoJogado();
            SalvarConfig();
        }
        void TrocarVersao()
        {
            if (comboVersao.SelectedIndex < 0) return;
            InstanciaAtual().Versao = VersaoDaCaixa();
            SalvarConfig();
            RecarregarInstancias();
        }
        void RecarregarInstancias()
        {
            int atual = config.InstanciaAtual;
            comboInstancia.Items.Clear();
            foreach (Instancia i in config.Instancias) comboInstancia.Items.Add(i);
            comboInstancia.SelectedIndex = Math.Max(0, Math.Min(atual, config.Instancias.Count - 1));
        }

        void CarregarVersoesDaMojang()
        {
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    Dictionary<string, object> manifesto = J.Ler(Rede.BaixarTexto(
                        "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"));
                    List<string> versoes = new List<string>();
                    foreach (object item in J.Lista(manifesto["versions"]))
                    {
                        Dictionary<string, object> v = J.Obj(item);
                        string tipo = J.Txt(v, "type");
                        if (tipo == "release" || (config.MostrarSnapshots && tipo == "snapshot"))
                            versoes.Add(J.Txt(v, "id"));
                        if (versoes.Count >= 80) break;
                    }
                    BeginInvoke((MethodInvoker)delegate {
                        string escolhida = InstanciaAtual().Versao;
                        comboVersao.Items.Clear();
                        comboVersao.Items.Add("1.16.5  - leve, otima pro Windows 7");
                        comboVersao.Items.Add("1.12.2  - leve, classica dos mods");
                        comboVersao.Items.Add("1.8.9   - a mais leve de todas");
                        foreach (string v in versoes)
                            if (v != "1.16.5" && v != "1.12.2" && v != "1.8.9")
                                comboVersao.Items.Add(v);
                        SelecionarVersaoNaCaixa(escolhida);
                        Avisar("Lista de versoes atualizada direto da Mojang. No Windows 7, va ate a 1.16.5.", -1);
                    });
                }
                catch (Exception ex)
                {
                    Avisar("Nao consegui buscar a lista de versoes: " + ex.Message, -1);
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        // ----- conta Microsoft -----
        void EntrarMicrosoft()
        {
            SomClique();
            string clientId = config.ClientIdMicrosoft;
            string doAmbiente = Environment.GetEnvironmentVariable("ZIMPLAY_MS_CLIENT_ID");
            if (!string.IsNullOrEmpty(doAmbiente)) clientId = doAmbiente;
            if (string.IsNullOrEmpty(clientId))
            {
                DialogResult r = MessageBox.Show(
                    "Para entrar com a conta Microsoft, o ZIM Play precisa de um aplicativo proprio " +
                    "registrado na Microsoft e aprovado pela Mojang. Isso e regra da Microsoft para " +
                    "todo launcher de terceiros, e a aprovacao leva dias.\n\n" +
                    "Sua senha nunca passa pelo ZIM Play: o login acontece na pagina da Microsoft, " +
                    "com um codigo curto.\n\n" +
                    "Quer colar agora o ID do aplicativo (se ja tiver um aprovado)?\n" +
                    "Se nao tiver, aperte Nao e continue no teste offline por enquanto.",
                    "Conta Microsoft", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (r != DialogResult.Yes) return;
                string colado = PerguntarTexto("ID do aplicativo Microsoft",
                    "Cole aqui o ID publico do aplicativo aprovado pela Mojang:");
                if (string.IsNullOrEmpty(colado)) return;
                config.ClientIdMicrosoft = colado.Trim();
                SalvarConfig();
                clientId = config.ClientIdMicrosoft;
            }
            string idFinal = clientId;
            Avisar("Pedindo um codigo curto para a Microsoft...", 5);
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    Conta conta = ContaMicrosoft.EntrarComCodigo(idFinal, delegate(string codigo, string endereco) {
                        BeginInvoke((MethodInvoker)delegate {
                            try { Clipboard.SetText(codigo); } catch { }
                            MessageBox.Show(
                                "Seu codigo curto e:\n\n        " + codigo + "\n\n" +
                                "Ele ja foi copiado. Vou abrir a pagina da Microsoft: cole o codigo, " +
                                "entre com sua conta la (a senha fica so na Microsoft) e volte aqui.\n\n" +
                                "Pode fazer pelo celular tambem: " + endereco,
                                "Entrar com Microsoft", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            try { Process.Start(endereco); } catch { }
                        });
                    });
                    BeginInvoke((MethodInvoker)delegate {
                        config.Contas.Add(conta);
                        config.ContaAtual = config.Contas.Count - 1;
                        SalvarConfig();
                        RecarregarCombos();
                        Avisar("Bem-vindo, " + conta.Nome + "! Conta Microsoft ligada.", 100);
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate {
                        Avisar("Login nao deu certo: " + ex.Message, -1);
                        Erro("Nao consegui entrar com a conta Microsoft.", ex);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void GerenciarContas()
        {
            SomClique();
            List<string> opcoes = new List<string>();
            foreach (Conta c in config.Contas) opcoes.Add(c.ToString());
            opcoes.Add("+ Nova conta de teste offline");
            if (config.Contas.Count > 1) opcoes.Add("Apagar a conta escolhida na tela");
            int escolha = EscolherDaLista("Contas", "Escolha uma conta para usar:", opcoes);
            if (escolha < 0) return;
            if (escolha < config.Contas.Count)
            {
                config.ContaAtual = escolha;
            }
            else if (opcoes[escolha].StartsWith("+"))
            {
                string nome = PerguntarTexto("Nova conta de teste", "Nome no jogo (teste offline):");
                if (string.IsNullOrEmpty(nome)) return;
                config.Contas.Add(new Conta { Nome = nome.Trim() });
                config.ContaAtual = config.Contas.Count - 1;
            }
            else
            {
                if (MessageBox.Show("Apagar a conta \"" + ContaAtual().Nome + "\" deste launcher?\n" +
                    "Isso nao apaga a conta na Microsoft nem os mundos.",
                    "Contas", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                config.Contas.RemoveAt(config.ContaAtual);
                config.ContaAtual = 0;
            }
            SalvarConfig();
            RecarregarCombos();
        }

        void MostrarSkin()
        {
            Conta conta = ContaAtual();
            if (conta.Tipo != "microsoft" || string.IsNullOrEmpty(conta.SkinUrl))
            {
                fotoSkin.Image = null;
                return;
            }
            string url = conta.SkinUrl;
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    using (WebClient wc = Rede.Novo())
                    {
                        byte[] dados = wc.DownloadData(url);
                        using (MemoryStream ms = new MemoryStream(dados))
                        using (Bitmap skin = new Bitmap(ms))
                        {
                            Bitmap rosto = new Bitmap(64, 64);
                            using (Graphics g = Graphics.FromImage(rosto))
                            {
                                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                                g.DrawImage(skin, new Rectangle(0, 0, 64, 64), new Rectangle(8, 8, 8, 8), GraphicsUnit.Pixel);
                                if (skin.Width >= 64 && skin.Height >= 64)
                                    g.DrawImage(skin, new Rectangle(0, 0, 64, 64), new Rectangle(40, 8, 8, 8), GraphicsUnit.Pixel);
                            }
                            BeginInvoke((MethodInvoker)delegate { fotoSkin.Image = rosto; });
                        }
                    }
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        void TrocarSkin()
        {
            SomClique();
            if (ContaAtual().Tipo != "microsoft")
            {
                MessageBox.Show("A skin so existe na conta Microsoft de verdade.\n" +
                    "Entre com sua conta primeiro, ai da para trocar a roupa do personagem aqui, sem site em ingles.",
                    "Trocar skin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (OpenFileDialog dlg = new OpenFileDialog {
                Title = "Escolha a imagem PNG da skin (64x64)",
                Filter = "Imagem PNG|*.png" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                bool fino = MessageBox.Show("O modelo do seu personagem e o fino (bracos fininhos)?\n" +
                    "Sim = fino. Nao = classico.",
                    "Trocar skin", MessageBoxButtons.YesNo, MessageBoxIcon.Question) == DialogResult.Yes;
                string caminho = dlg.FileName;
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        GarantirLoginValido();
                        ContaMicrosoft.TrocarSkin(ContaAtual(), caminho, fino);
                        BeginInvoke((MethodInvoker)delegate {
                            Avisar("Skin trocada! Pode demorar um pouquinho para aparecer no jogo.", 100);
                            MostrarSkin();
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate { Erro("Nao consegui trocar a skin.", ex); });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
        }

        void GarantirLoginValido()
        {
            Conta conta = ContaAtual();
            if (conta.Tipo != "microsoft") return;
            if (!string.IsNullOrEmpty(conta.AccessToken)) return;
            string clientId = config.ClientIdMicrosoft;
            string doAmbiente = Environment.GetEnvironmentVariable("ZIMPLAY_MS_CLIENT_ID");
            if (!string.IsNullOrEmpty(doAmbiente)) clientId = doAmbiente;
            if (string.IsNullOrEmpty(clientId))
                throw new Exception("falta o ID do aplicativo Microsoft aprovado pela Mojang. " +
                    "Aperte \"Entrar com Microsoft\" para ver a explicacao.");
            ContaMicrosoft.Renovar(clientId, conta);
            SalvarConfig();
        }

        // ----- instancias, importar, backup -----
        string PastaDaInstancia(Instancia instancia)
        {
            if (instancia.Nome == "Principal") return Path.Combine(raiz, "jogo");
            return Path.Combine(raiz, "instancias", Arquivos.LimparNome(instancia.Nome));
        }

        void NovaInstancia()
        {
            SomClique();
            string nome = PerguntarTexto("Nova instancia",
                "Nome da instancia (ex.: Mods leves, Mundo do amigo):");
            if (string.IsNullOrEmpty(nome)) return;
            nome = nome.Trim();
            foreach (Instancia i in config.Instancias)
                if (string.Equals(i.Nome, nome, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("Ja existe uma instancia com esse nome.", "ZIM Play");
                    return;
                }
            Instancia nova = new Instancia { Nome = nome, Versao = VersaoDaCaixa() };
            config.Instancias.Add(nova);
            config.InstanciaAtual = config.Instancias.Count - 1;
            Directory.CreateDirectory(PastaDaInstancia(nova));
            SalvarConfig();
            RecarregarCombos();
            Avisar("Instancia \"" + nome + "\" criada, separada das outras.", -1);
        }

        void Importar()
        {
            SomClique();
            List<string> opcoes = new List<string> {
                "Importar mundos e ajustes do Minecraft oficial ou do Prism",
                "Importar uma instancia exportada do ZIM Play (.zip)",
                "Exportar esta instancia (.zip) para guardar ou passar pra um amigo"
            };
            int escolha = EscolherDaLista("Importar e exportar", "O que voce quer fazer?", opcoes);
            if (escolha == 0) ImportarDeOutroLauncher();
            else if (escolha == 1) ImportarZip();
            else if (escolha == 2) ExportarZip();
        }

        void ImportarDeOutroLauncher()
        {
            MessageBox.Show("Escolha a pasta do outro launcher:\n\n" +
                "- Oficial: a pasta .minecraft\n" +
                "- Prism: a pasta da instancia (a que tem .minecraft dentro)\n\n" +
                "Vou copiar mundos, ajustes, texturas e mods para esta instancia, sem apagar nada de la.",
                "Importar", MessageBoxButtons.OK, MessageBoxIcon.Information);
            using (FolderBrowserDialog dlg = new FolderBrowserDialog {
                Description = "Escolha a pasta .minecraft ou a pasta da instancia do Prism" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string origem = dlg.SelectedPath;
                string dentro = Path.Combine(origem, ".minecraft");
                if (Directory.Exists(dentro)) origem = dentro;
                if (!Directory.Exists(Path.Combine(origem, "saves")) &&
                    !File.Exists(Path.Combine(origem, "options.txt")))
                {
                    MessageBox.Show("Nessa pasta nao achei mundos nem ajustes do Minecraft.\n" +
                        "Confira se escolheu a pasta certa.", "Importar",
                        MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    return;
                }
                string destino = PastaDaInstancia(InstanciaAtual());
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        foreach (string parte in new string[] { "saves", "resourcepacks", "mods", "shaderpacks", "config" })
                        {
                            string de = Path.Combine(origem, parte);
                            if (Directory.Exists(de))
                                Arquivos.CopiarPasta(de, Path.Combine(destino, parte),
                                    delegate(string t) { Avisar(t, 50); });
                        }
                        foreach (string arquivo in new string[] { "options.txt", "servers.dat" })
                        {
                            string de = Path.Combine(origem, arquivo);
                            string para = Path.Combine(destino, arquivo);
                            if (File.Exists(de) && !File.Exists(para)) File.Copy(de, para);
                        }
                        Avisar("Importacao pronta! Seus mundos ja estao nesta instancia.", 100);
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate { Erro("A importacao nao deu certo.", ex); });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
        }

        void ExportarZip()
        {
            using (SaveFileDialog dlg = new SaveFileDialog {
                Title = "Guardar a instancia exportada",
                Filter = "Arquivo ZIP|*.zip",
                FileName = Arquivos.LimparNome(InstanciaAtual().Nome) + ".zip" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string destino = dlg.FileName;
                string origem = PastaDaInstancia(InstanciaAtual());
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        Avisar("Empacotando a instancia...", 40);
                        if (File.Exists(destino)) File.Delete(destino);
                        ZipFile.CreateFromDirectory(origem, destino);
                        Avisar("Instancia exportada: " + destino, 100);
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate { Erro("Nao consegui exportar.", ex); });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
        }

        void ImportarZip()
        {
            using (OpenFileDialog dlg = new OpenFileDialog {
                Title = "Escolha a instancia exportada (.zip)",
                Filter = "Arquivo ZIP|*.zip" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string nome = PerguntarTexto("Importar instancia", "Nome da nova instancia:");
                if (string.IsNullOrEmpty(nome)) return;
                Instancia nova = new Instancia { Nome = nome.Trim(), Versao = VersaoDaCaixa() };
                string destino = PastaDaInstancia(nova);
                string zip = dlg.FileName;
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        Avisar("Desempacotando a instancia...", 40);
                        Directory.CreateDirectory(destino);
                        ZipFile.ExtractToDirectory(zip, destino);
                        BeginInvoke((MethodInvoker)delegate {
                            config.Instancias.Add(nova);
                            config.InstanciaAtual = config.Instancias.Count - 1;
                            SalvarConfig();
                            RecarregarCombos();
                            Avisar("Instancia importada: " + nova.Nome, 100);
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate { Erro("Nao consegui importar esse zip.", ex); });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
        }

        void BackupMundo()
        {
            SomClique();
            string pastaSaves = Path.Combine(PastaDaInstancia(InstanciaAtual()), "saves");
            if (!Directory.Exists(pastaSaves) || Directory.GetDirectories(pastaSaves).Length == 0)
            {
                MessageBox.Show("Ainda nao tem mundo nesta instancia.\n" +
                    "Jogue um pouquinho, crie um mundo, e volte aqui para fazer o backup.",
                    "Backup de mundo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            List<string> mundos = new List<string>();
            foreach (string pasta in Directory.GetDirectories(pastaSaves))
                mundos.Add(Path.GetFileName(pasta) + "  (" +
                    Arquivos.TamanhoBonito(Arquivos.TamanhoPasta(pasta)) + ")");
            int escolha = EscolherDaLista("Backup de mundo",
                "Escolha o mundo para copiar com seguranca:", mundos);
            if (escolha < 0) return;
            string nomeMundo = Path.GetFileName(Directory.GetDirectories(pastaSaves)[escolha]);
            string pastaBackup = Path.Combine(raiz, "backups");
            Directory.CreateDirectory(pastaBackup);
            string destino = Path.Combine(pastaBackup,
                Arquivos.LimparNome(nomeMundo) + "-" + DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".zip");
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    Avisar("Fazendo backup do mundo " + nomeMundo + "...", 40);
                    ZipFile.CreateFromDirectory(Path.Combine(pastaSaves, nomeMundo), destino);
                    Avisar("Backup pronto: " + destino, 100);
                    BeginInvoke((MethodInvoker)delegate {
                        MessageBox.Show("Backup pronto!\n\n" + destino +
                            "\n\nSe um mod quebrar seu mundo, esse arquivo guarda ele do jeitinho de agora.",
                            "Backup de mundo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate { Erro("O backup nao deu certo.", ex); });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        // ----- jogar -----
        void Comecar(bool reparo)
        {
            SomClique();
            Instancia instancia = InstanciaAtual();
            instancia.Versao = VersaoDaCaixa();
            instancia.Servidor = servidor.Text.Trim();
            Conta conta = ContaAtual();
            if (conta.Tipo == "offline")
            {
                string nome = nomeOffline.Text.Trim();
                conta.Nome = nome.Length == 0 ? "Jogador" : nome;
            }
            SalvarConfig();
            if (instancia.Versao.CompareTo("1.16.5") > 0 && Environment.OSVersion.Version.Major < 10)
            {
                DialogResult r = MessageBox.Show(
                    "No Windows 7, o Minecraft vai bem ate a 1.16.5. A versao " + instancia.Versao +
                    " pede Java e Windows mais novos e pode nem abrir aqui.\n\nQuer tentar mesmo assim?",
                    "Windows 7", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) return;
            }
            jogar.Enabled = false;
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    GarantirLoginValido();
                    List<string> avisosMods = ConferirMods(instancia);
                    if (avisosMods.Count > 0)
                    {
                        bool continuar = true;
                        ManualResetEvent respondeu = new ManualResetEvent(false);
                        BeginInvoke((MethodInvoker)delegate {
                            DialogResult r = MessageBox.Show(
                                "Achei possivel problema nos mods:\n\n- " +
                                string.Join("\n- ", avisosMods.ToArray()) +
                                "\n\nQuer abrir o jogo mesmo assim?",
                                "Aviso de mod", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
                            continuar = r == DialogResult.Yes;
                            respondeu.Set();
                        });
                        respondeu.WaitOne();
                        if (!continuar)
                        {
                            BeginInvoke((MethodInvoker)delegate { jogar.Enabled = true; });
                            Avisar("Jogo nao aberto. Arrume os mods e tente de novo.", -1);
                            return;
                        }
                    }
                    Motor motor = new Motor(raiz, instancia, conta, Avisar);
                    motor.Reparar = reparo;
                    Process jogo = motor.PrepararEAbrir();
                    inicioSessao = DateTime.Now;
                    instanciaSessao = instancia;
                    Avisar("Jogo aberto. Bom jogo!", 100);
                    BeginInvoke((MethodInvoker)delegate {
                        jogar.Enabled = true;
                        if (fecharAoAbrir.Checked)
                        {
                            // Some da tela e encolhe na memoria, mas fica de olho
                            // para contar o tempo jogado. Ao fechar o jogo, fecha junto.
                            Hide();
                            EncolherMemoria();
                        }
                    });
                    jogo.WaitForExit();
                    long segundos = (long)(DateTime.Now - inicioSessao).TotalSeconds;
                    if (segundos > 5 && instanciaSessao != null)
                    {
                        instanciaSessao.SegundosJogados += segundos;
                        SalvarConfig();
                    }
                    BeginInvoke((MethodInvoker)delegate {
                        AtualizarTempoJogado();
                        if (fecharAoAbrir.Checked) Close();
                        else Avisar("Jogo fechado. Tempo jogado guardado.", -1);
                    });
                }
                catch (Exception ex)
                {
                    Avisar("Deu ruim: " + ex.Message, -1);
                    BeginInvoke((MethodInvoker)delegate {
                        jogar.Enabled = true;
                        Show();
                        Erro("Nao consegui abrir o jogo.", ex);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        [DllImport("psapi.dll")]
        static extern bool EmptyWorkingSet(IntPtr hProcess);
        void EncolherMemoria()
        {
            try { EmptyWorkingSet(Process.GetCurrentProcess().Handle); } catch { }
            GC.Collect();
        }

        List<string> ConferirMods(Instancia instancia)
        {
            List<string> avisos = new List<string>();
            string pastaMods = Path.Combine(PastaDaInstancia(instancia), "mods");
            if (!Directory.Exists(pastaMods)) return avisos;
            HashSet<string> ids = new HashSet<string>();
            foreach (string jar in Directory.GetFiles(pastaMods, "*.jar"))
            {
                try
                {
                    using (ZipArchive zip = ZipFile.OpenRead(jar))
                    {
                        ZipArchiveEntry entrada = zip.GetEntry("fabric.mod.json");
                        if (entrada == null) continue;
                        string texto;
                        using (StreamReader sr = new StreamReader(entrada.Open(), Encoding.UTF8))
                            texto = sr.ReadToEnd();
                        Dictionary<string, object> mod = J.Ler(texto);
                        string id = J.Txt(mod, "id");
                        if (id != null && !ids.Add(id))
                            avisos.Add("dois mods iguais (" + id + "). Apague um deles na pasta mods.");
                        Dictionary<string, object> depende = J.Obj(J.Pegar(mod, "depends"));
                        string mc = J.Txt(depende, "minecraft");
                        if (mc != null && mc.IndexOf(instancia.Versao, StringComparison.Ordinal) < 0 &&
                            mc.IndexOf("*", StringComparison.Ordinal) < 0 &&
                            mc.IndexOf(">=", StringComparison.Ordinal) < 0 &&
                            mc.IndexOf("~", StringComparison.Ordinal) < 0)
                            avisos.Add(Path.GetFileName(jar) + " pede Minecraft " + mc +
                                ", mas esta instancia e " + instancia.Versao + ".");
                    }
                }
                catch
                {
                    avisos.Add(Path.GetFileName(jar) + " parece quebrado (nao consegui ler o arquivo).");
                }
            }
            return avisos;
        }

        // ----- janelinhas de ajuda -----
        string PerguntarTexto(string titulo, string pergunta)
        {
            using (Form f = new Form {
                Text = titulo, Width = 460, Height = 190,
                StartPosition = FormStartPosition.CenterParent,
                BackColor = FundoEscuro, ForeColor = Color.White,
                Font = new Font("Segoe UI", 11F), FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false })
            {
                Label l = new Label { Text = pergunta, Left = 16, Top = 14, Width = 420, Height = 44 };
                TextBox t = new TextBox { Left = 16, Top = 62, Width = 420, Font = new Font("Segoe UI", 12F) };
                Button ok = new Button { Text = "OK", Left = 256, Top = 104, Width = 84, Height = 34, DialogResult = DialogResult.OK };
                Button cancelar = new Button { Text = "Cancelar", Left = 352, Top = 104, Width = 84, Height = 34, DialogResult = DialogResult.Cancel };
                f.Controls.AddRange(new Control[] { l, t, ok, cancelar });
                f.AcceptButton = ok;
                f.CancelButton = cancelar;
                return f.ShowDialog(this) == DialogResult.OK ? t.Text : null;
            }
        }

        int EscolherDaLista(string titulo, string pergunta, List<string> opcoes)
        {
            using (Form f = new Form {
                Text = titulo, Width = 620, Height = 460,
                StartPosition = FormStartPosition.CenterParent,
                BackColor = FundoEscuro, ForeColor = Color.White,
                Font = new Font("Segoe UI", 11F), FormBorderStyle = FormBorderStyle.FixedDialog,
                MaximizeBox = false, MinimizeBox = false })
            {
                Label l = new Label { Text = pergunta, Left = 16, Top = 12, Width = 580, Height = 28 };
                ListBox lista = new ListBox {
                    Left = 16, Top = 46, Width = 580, Height = 320,
                    Font = new Font("Segoe UI", 12F),
                    BackColor = Color.FromArgb(16, 28, 48), ForeColor = Color.White
                };
                foreach (string o in opcoes) lista.Items.Add(o);
                if (lista.Items.Count > 0) lista.SelectedIndex = 0;
                Button ok = new Button { Text = "Escolher", Left = 416, Top = 378, Width = 90, Height = 34, DialogResult = DialogResult.OK };
                Button cancelar = new Button { Text = "Cancelar", Left = 516, Top = 378, Width = 90, Height = 34, DialogResult = DialogResult.Cancel };
                lista.DoubleClick += delegate { f.DialogResult = DialogResult.OK; f.Close(); };
                f.Controls.AddRange(new Control[] { l, lista, ok, cancelar });
                f.AcceptButton = ok;
                f.CancelButton = cancelar;
                return f.ShowDialog(this) == DialogResult.OK ? lista.SelectedIndex : -1;
            }
        }

        // ----- etapa 3: mods e FPS -----
        void AplicarPresetLeve()
        {
            string pasta = PastaDaInstancia(InstanciaAtual());
            Directory.CreateDirectory(pasta);
            string caminho = Path.Combine(pasta, "options.txt");
            Dictionary<string, string> opcoes = new Dictionary<string, string>();
            if (File.Exists(caminho))
                foreach (string linha in File.ReadAllLines(caminho))
                {
                    int igual = linha.IndexOf(':');
                    if (igual > 0) opcoes[linha.Substring(0, igual)] = linha.Substring(igual + 1);
                }
            // Ajustes pensados para PC fraco: ver menos longe, grafico rapido,
            // sem nuvem, particula pouca, sem sincronia vertical travando.
            opcoes["renderDistance"] = "6";
            opcoes["simulationDistance"] = "5";
            opcoes["graphicsMode"] = "0";
            opcoes["clouds"] = "false";
            opcoes["particles"] = "2";
            opcoes["enableVsync"] = "false";
            opcoes["maxFps"] = "120";
            opcoes["entityDistanceScaling"] = "0.75";
            opcoes["biomeBlendRadius"] = "1";
            opcoes["ao"] = "false";
            opcoes["mipmapLevels"] = "2";
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> par in opcoes)
                sb.Append(par.Key).Append(':').Append(par.Value).Append('\n');
            File.WriteAllText(caminho, sb.ToString());
            config.PresetLeveAplicado = true;
            SalvarConfig();
        }

        void DeixarLeve()
        {
            SomClique();
            Instancia instancia = InstanciaAtual();
            if (instancia.Versao != "1.16.5")
            {
                DialogResult r = MessageBox.Show(
                    "O pacote leve (Fabric + Sodium + Lithium + FerriteCore) funciona na 1.16.5, " +
                    "que e a melhor versao pro seu Windows 7.\n\n" +
                    "Na " + instancia.Versao + " esses mods nao existem do mesmo jeito.\n\n" +
                    "Quer trocar esta instancia para 1.16.5 e deixar leve?",
                    "Deixar leve", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (r != DialogResult.Yes) return;
                instancia.Versao = "1.16.5";
                SelecionarVersaoNaCaixa("1.16.5");
            }
            instancia.Loader = "fabric";
            SalvarConfig();
            RecarregarInstancias();
            string pastaMods = Path.Combine(PastaDaInstancia(instancia), "mods");
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    AplicarPresetLeve();
                    string[] pacote = new string[] { "fabric-api", "sodium", "lithium", "ferrite-core" };
                    List<string> instalados = new List<string>();
                    foreach (string slug in pacote)
                    {
                        Avisar("Instalando " + slug + " (pacote leve)...", 40);
                        instalados.Add(Modrinth.Instalar(slug, "mod", "1.16.5", pastaMods, Avisar));
                    }
                    BeginInvoke((MethodInvoker)delegate {
                        Avisar("Pacote leve pronto! Aperte JOGAR e veja o FPS com F3.", 100);
                        MessageBox.Show("Pronto, deixei leve!\n\nInstalado:\n- " +
                            string.Join("\n- ", instalados.ToArray()) +
                            "\n\nTambem ajustei os graficos pro seu PC (ver 6 pedacos longe, grafico rapido, sem nuvem).\n" +
                            "Aperte JOGAR e, dentro do jogo, aperte F3 para ver o FPS.",
                            "Deixar leve", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate { Erro("Nao consegui montar o pacote leve.", ex); });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void LojaMods()
        {
            SomClique();
            Instancia instancia = InstanciaAtual();
            using (Form f = new Form {
                Text = "Loja de mods do ZIM Play (Modrinth)",
                Width = 720, Height = 560,
                StartPosition = FormStartPosition.CenterParent,
                BackColor = FundoEscuro, ForeColor = Color.White,
                Font = new Font("Segoe UI", 11F) })
            {
                Label aviso = new Label {
                    Text = "Procurando para Minecraft " + instancia.Versao +
                        (instancia.Loader == "fabric" ? " com Fabric" : " (aperte Deixar leve antes para mods)") +
                        ". So fonte oficial, com conferencia de arquivo.",
                    Left = 16, Top = 12, Width = 680, Height = 28 };
                ComboBox tipo = new ComboBox {
                    Left = 16, Top = 46, Width = 170,
                    DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 12F) };
                tipo.Items.AddRange(new object[] { "Mod", "Textura", "Shader" });
                tipo.SelectedIndex = 0;
                TextBox busca = new TextBox { Left = 196, Top = 46, Width = 330, Font = new Font("Segoe UI", 12F) };
                Button procurar = new Button { Text = "Procurar", Left = 536, Top = 44, Width = 110, Height = 34 };
                ListBox lista = new ListBox {
                    Left = 16, Top = 92, Width = 680, Height = 340,
                    Font = new Font("Segoe UI", 11F),
                    BackColor = Color.FromArgb(16, 28, 48), ForeColor = Color.White };
                Button instalar = new Button { Text = "Instalar o escolhido", Left = 416, Top = 444, Width = 190, Height = 38, Enabled = false };
                Button fechar = new Button { Text = "Fechar", Left = 616, Top = 444, Width = 90, Height = 38, DialogResult = DialogResult.Cancel };
                Label estado = new Label { Text = "Digite o nome e aperte Procurar. Ex.: sodium, mapa, mochila",
                    Left = 16, Top = 490, Width = 680, Height = 28, ForeColor = TextoFraco };
                List<Modrinth.Resultado> resultados = new List<Modrinth.Resultado>();

                procurar.Click += delegate {
                    string tipoApi = tipo.SelectedIndex == 0 ? "mod" :
                        (tipo.SelectedIndex == 1 ? "resourcepack" : "shader");
                    estado.Text = "Procurando no Modrinth...";
                    procurar.Enabled = false;
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            List<Modrinth.Resultado> achados =
                                Modrinth.Buscar(busca.Text.Trim(), tipoApi, instancia.Versao);
                            f.BeginInvoke((MethodInvoker)delegate {
                                resultados = achados;
                                lista.Items.Clear();
                                foreach (Modrinth.Resultado r in achados) lista.Items.Add(r);
                                estado.Text = achados.Count == 0
                                    ? "Nada achado para esta versao. Tente outro nome."
                                    : achados.Count + " achados. Escolha um e aperte Instalar.";
                                instalar.Enabled = achados.Count > 0;
                                procurar.Enabled = true;
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Deu ruim na busca: " + ex.Message;
                                procurar.Enabled = true;
                            });
                        }
                    });
                    th.IsBackground = true;
                    th.Start();
                };
                instalar.Click += delegate {
                    if (lista.SelectedIndex < 0 || lista.SelectedIndex >= resultados.Count) return;
                    Modrinth.Resultado escolhido = resultados[lista.SelectedIndex];
                    string pasta = escolhido.Tipo == "mod" ? "mods" :
                        (escolhido.Tipo == "resourcepack" ? "resourcepacks" : "shaderpacks");
                    if (escolhido.Tipo == "mod" && instancia.Loader != "fabric")
                    {
                        if (MessageBox.Show("Mod precisa do Fabric. Quer ligar o Fabric nesta instancia?",
                            "Loja de mods", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                            return;
                        instancia.Loader = "fabric";
                        SalvarConfig();
                        RecarregarInstancias();
                    }
                    if (escolhido.Tipo == "shader")
                        MessageBox.Show("Shader e pesado e precisa do Iris ou OptiFine para funcionar.\n" +
                            "Em PC fraco pode cair muito o FPS. Vou baixar mesmo assim para a pasta shaderpacks.",
                            "Aviso de peso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    estado.Text = "Instalando " + escolhido.Titulo + "...";
                    instalar.Enabled = false;
                    string destino = Path.Combine(PastaDaInstancia(instancia), pasta);
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            string feito = Modrinth.Instalar(escolhido.Slug, escolhido.Tipo,
                                instancia.Versao, destino, delegate(string t, int pct) {
                                    f.BeginInvoke((MethodInvoker)delegate { estado.Text = t; });
                                });
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Instalado: " + feito;
                                instalar.Enabled = true;
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Nao deu certo: " + ex.Message;
                                instalar.Enabled = true;
                            });
                        }
                    });
                    th.IsBackground = true;
                    th.Start();
                };
                f.Controls.AddRange(new Control[] { aviso, tipo, busca, procurar, lista, instalar, fechar, estado });
                f.AcceptButton = procurar;
                f.CancelButton = fechar;
                f.ShowDialog(this);
            }
        }

        void ModsEReparo()
        {
            SomClique();
            Instancia instancia = InstanciaAtual();
            string pastaMods = Path.Combine(PastaDaInstancia(instancia), "mods");
            Directory.CreateDirectory(pastaMods);
            List<string> opcoes = new List<string> {
                "Reparo: conferir e baixar de novo so o que quebrou (sem apagar mundos)",
                "Conferir mods instalados (avisa mod quebrado ou de outra versao)",
                "Abrir a pasta de mods",
                "Colocar um mod baixado na mao (.jar) - serve para CurseForge tambem",
                "Ajuda com OptiFine na 1.12.2 (voce baixa do site oficial dele)"
            };
            foreach (string jar in Directory.GetFiles(pastaMods, "*.jar"))
                opcoes.Add("Mod instalado: " + Path.GetFileName(jar) + " (" +
                    Arquivos.TamanhoBonito(new FileInfo(jar).Length) + ")");
            int escolha = EscolherDaLista("Mods e reparo", "Instancia: " + instancia.Nome, opcoes);
            if (escolha == 0)
            {
                jogar.Enabled = false;
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        GarantirLoginValido();
                        Motor motor = new Motor(raiz, instancia, ContaAtual(), Avisar);
                        motor.Reparar = true;
                        motor.SomenteConferir = true;
                        motor.PrepararEAbrir();
                        BeginInvoke((MethodInvoker)delegate {
                            jogar.Enabled = true;
                            MessageBox.Show("Reparo pronto: conferi tudo e baixei de novo so o que estava quebrado.\n" +
                                "Seus mundos continuam do mesmo jeito.",
                                "Reparo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate {
                            jogar.Enabled = true;
                            Erro("O reparo nao deu certo.", ex);
                        });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
            else if (escolha == 1)
            {
                List<string> avisos = ConferirMods(instancia);
                MessageBox.Show(avisos.Count == 0
                    ? "Nenhum problema achado nos mods desta instancia. Pode jogar tranquilo."
                    : "Achei isto:\n\n- " + string.Join("\n- ", avisos.ToArray()),
                    "Conferir mods", MessageBoxButtons.OK,
                    avisos.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
            }
            else if (escolha == 2)
            {
                try { Process.Start(pastaMods); } catch { }
            }
            else if (escolha == 3)
            {
                using (OpenFileDialog dlg = new OpenFileDialog {
                    Title = "Escolha o arquivo .jar do mod",
                    Filter = "Mod do Minecraft|*.jar" })
                {
                    if (dlg.ShowDialog() != DialogResult.OK) return;
                    string destino = Path.Combine(pastaMods, Path.GetFileName(dlg.FileName));
                    File.Copy(dlg.FileName, destino, true);
                    if (instancia.Loader != "fabric")
                    {
                        instancia.Loader = "fabric";
                        SalvarConfig();
                        RecarregarInstancias();
                    }
                    Avisar("Mod colocado: " + Path.GetFileName(destino) +
                        ". Confira se ele e da versao " + instancia.Versao + ".", -1);
                }
            }
            else if (escolha == 4)
            {
                DialogResult r = MessageBox.Show(
                    "O OptiFine nao pode ser redistribuido por outros programas, entao voce baixa direto do site oficial dele.\n\n" +
                    "1. Aperte Sim para abrir o site oficial do OptiFine\n" +
                    "2. Baixe a versao para Minecraft 1.12.2\n" +
                    "3. Volte aqui, aperte Mods e reparo e escolha \"Colocar um mod baixado na mao\"\n\n" +
                    "Aviso honesto: na 1.12.2 o OptiFine funciona junto do Forge. Sem Forge, ele sozinho nao carrega como mod.",
                    "OptiFine 1.12.2", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (r == DialogResult.Yes)
                    try { Process.Start("https://optifine.net/downloads"); } catch { }
            }
        }
        // ----- etapa 4: visual e extras -----
        void Visual()
        {
            SomClique();
            List<string> opcoes = new List<string> {
                "Trocar o papel de fundo (sua imagem atras do launcher)",
                "Tirar o papel de fundo",
                config.Sons ? "Desligar os sons leves" : "Ligar os sons leves (clique)",
                "Ver a cara do ZIM OS: escuro, verde e simples (ja esta assim)"
            };
            int escolha = EscolherDaLista("Visual", "Do seu jeito, sem pesar:", opcoes);
            if (escolha == 0)
            {
                using (OpenFileDialog dlg = new OpenFileDialog {
                    Title = "Escolha uma imagem para o fundo",
                    Filter = "Imagens|*.jpg;*.jpeg;*.png;*.bmp" })
                {
                    if (dlg.ShowDialog() != DialogResult.OK) return;
                    try
                    {
                        // Encolhe a foto sozinho para nao pesar na memoria nem no disco
                        using (Bitmap original = new Bitmap(dlg.FileName))
                        {
                            int largura = Math.Min(920, original.Width);
                            int altura = (int)(original.Height * (largura / (double)original.Width));
                            using (Bitmap pequena = new Bitmap(original, largura, altura))
                            {
                                string destino = Path.Combine(raiz, "papel-de-fundo.jpg");
                                pequena.Save(destino, System.Drawing.Imaging.ImageFormat.Jpeg);
                                config.PapelDeFundo = destino;
                            }
                        }
                        SalvarConfig();
                        AplicarPapelDeFundo();
                        Avisar("Papel de fundo trocado, ja encolhido para nao pesar.", -1);
                    }
                    catch (Exception ex) { Erro("Nao consegui usar essa imagem.", ex); }
                }
            }
            else if (escolha == 1)
            {
                config.PapelDeFundo = "";
                SalvarConfig();
                AplicarPapelDeFundo();
            }
            else if (escolha == 2)
            {
                config.Sons = !config.Sons;
                SalvarConfig();
                SomClique();
                Avisar(config.Sons ? "Sons leves ligados." : "Sons desligados.", -1);
            }
            else if (escolha == 3)
            {
                MessageBox.Show("O ZIM Play usa a mesma cara do ZIM OS: fundo escuro, verde vivo, " +
                    "botao JOGAR gigante e tudo em portugues simples.\n" +
                    "Sem navegador embutido, sem anuncio, sem rastreio.",
                    "Visual", MessageBoxButtons.OK, MessageBoxIcon.Information);
            }
        }

        void AplicarPapelDeFundo()
        {
            try
            {
                if (!string.IsNullOrEmpty(config.PapelDeFundo) && File.Exists(config.PapelDeFundo))
                {
                    fundo.BackgroundImage = Image.FromFile(config.PapelDeFundo);
                    fundo.BackgroundImageLayout = ImageLayout.Stretch;
                }
                else
                {
                    fundo.BackgroundImage = null;
                    fundo.BackColor = FundoEscuro;
                }
            }
            catch
            {
                fundo.BackgroundImage = null;
                fundo.BackColor = FundoEscuro;
            }
        }

        void Atualizar()
        {
            SomClique();
            if (atualizacaoDisponivel != null)
            {
                MostrarExplicacaoAtualizacao();
                return;
            }
            ConferirAtualizacao(true);
        }

        // manual=true: a pessoa apertou o botao, entao merece resposta.
        // manual=false: conferencia da abertura, silenciosa se der errado.
        void ConferirAtualizacao(bool manual)
        {
            if (conferindoAtualizacao) return;
            conferindoAtualizacao = true;
            if (manual) Avisar("Conferindo se tem atualizacao nova...", 10);
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    InfoAtualizacao info = Atualizador.Conferir();
                    BeginInvoke((MethodInvoker)delegate {
                        conferindoAtualizacao = false;
                        if (info == null)
                        {
                            if (manual)
                            {
                                Avisar("Voce ja esta na versao mais nova (" +
                                    Program.VersaoLauncher + ").", 100);
                                MessageBox.Show("Voce ja esta na versao mais nova do ZIM Play: " +
                                    Program.VersaoLauncher + ".\nNada para atualizar.",
                                    "Atualizar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            return;
                        }
                        atualizacaoDisponivel = info;
                        textoAtualizacao.Text = "Tem atualizacao nova do ZIM Play: " + info.Versao +
                            "  (a sua e " + Program.VersaoLauncher + ")";
                        faixaAtualizacao.Visible = true;
                        faixaAtualizacao.BringToFront();
                        botaoAtualizar.Text = "Atualizar (nova!)";
                        botaoAtualizar.BackColor = Verde;
                        botaoAtualizar.ForeColor = Color.FromArgb(6, 32, 24);
                        Avisar("Tem atualizacao nova: " + info.Versao +
                            ". Aperte Atualizar para ver o que chegou.", -1);
                        if (manual) MostrarExplicacaoAtualizacao();
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate {
                        conferindoAtualizacao = false;
                        if (manual)
                        {
                            Avisar("Nao consegui conferir a atualizacao.", -1);
                            Erro("Nao consegui conferir se tem atualizacao. " +
                                "Confira sua internet e tente de novo.", ex);
                        }
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        // Regra do Noob: explicar muito bem o que chegou ANTES de baixar.
        void MostrarExplicacaoAtualizacao()
        {
            InfoAtualizacao info = atualizacaoDisponivel;
            if (info == null) { ConferirAtualizacao(true); return; }
            using (Form janela = new Form())
            {
                janela.Text = "Atualizacao do ZIM Play";
                janela.Width = 640; janela.Height = 520;
                janela.StartPosition = FormStartPosition.CenterParent;
                janela.BackColor = FundoEscuro;
                janela.ForeColor = Color.White;
                janela.Font = new Font("Segoe UI", 11F);
                janela.MinimizeBox = false; janela.MaximizeBox = false;

                Label titulo = new Label {
                    Text = "Tem atualizacao nova do ZIM Play!",
                    Left = 24, Top = 18, AutoSize = true,
                    Font = new Font("Segoe UI", 18F, FontStyle.Bold), ForeColor = Verde
                };
                janela.Controls.Add(titulo);
                Label versoes = new Label {
                    Text = "Versao nova: " + info.Versao + "     A sua: " + Program.VersaoLauncher,
                    Left = 24, Top = 58, AutoSize = true, ForeColor = TextoFraco
                };
                janela.Controls.Add(versoes);
                Label pergunta = new Label {
                    Text = "O que chegou, as melhorias e os problemas arrumados:",
                    Left = 24, Top = 88, AutoSize = true
                };
                janela.Controls.Add(pergunta);
                TextBox texto = new TextBox {
                    Left = 24, Top = 116, Width = 576, Height = 280,
                    Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                    BackColor = Color.FromArgb(16, 28, 48), ForeColor = Color.White,
                    Font = new Font("Segoe UI", 11F),
                    Text = info.Novidades.Replace("\n", "\r\n")
                };
                janela.Controls.Add(texto);
                Label aviso = new Label {
                    Text = "Nada e baixado sozinho. Seus mundos, contas e ajustes nao sao apagados.",
                    Left = 24, Top = 406, AutoSize = true, ForeColor = TextoFraco
                };
                janela.Controls.Add(aviso);
                Button sim = new Button {
                    Text = "Atualizar agora", Left = 300, Top = 436, Width = 180, Height = 40,
                    Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                    BackColor = Verde, ForeColor = Color.FromArgb(6, 32, 24),
                    FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.Yes
                };
                sim.FlatAppearance.BorderSize = 0;
                janela.Controls.Add(sim);
                Button depois = new Button {
                    Text = "Depois", Left = 492, Top = 436, Width = 108, Height = 40,
                    Font = new Font("Segoe UI", 11F),
                    BackColor = Color.FromArgb(20, 42, 66), ForeColor = Color.White,
                    FlatStyle = FlatStyle.Flat, DialogResult = DialogResult.No
                };
                depois.FlatAppearance.BorderColor = Verde;
                janela.Controls.Add(depois);
                janela.AcceptButton = sim;
                janela.CancelButton = depois;

                if (janela.ShowDialog(this) != DialogResult.Yes)
                {
                    Avisar("Tudo bem. A atualizacao fica esperando no botao Atualizar.", -1);
                    return;
                }
            }
            BaixarAtualizacao(info);
        }

        void BaixarAtualizacao(InfoAtualizacao info)
        {
            jogar.Enabled = false;
            botaoAtualizar.Enabled = false;
            Avisar("Baixando a atualizacao " + info.Versao + "...", 0);
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    Atualizador.BaixarETrocar(info, Avisar);
                    BeginInvoke((MethodInvoker)delegate {
                        // A versao nova ja abriu; esta aqui fecha.
                        Close();
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate {
                        jogar.Enabled = true;
                        botaoAtualizar.Enabled = true;
                        Avisar("A atualizacao nao deu certo. Voce continua na versao " +
                            Program.VersaoLauncher + ".", -1);
                        Erro("Nao consegui atualizar. A versao atual continua funcionando " +
                            "e seus mundos nao foram apagados. Tente de novo depois.", ex);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }
    }
}
