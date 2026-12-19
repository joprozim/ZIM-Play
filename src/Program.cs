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
using System.Drawing.Drawing2D;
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
[assembly: AssemblyVersion("6.0.0.0")]
[assembly: AssemblyFileVersion("6.0.0.0")]

namespace ZimPlay
{
    static class Program
    {
        public const string VersaoLauncher = "6.0.0";
        [STAThread]
        static void Main(string[] args)
        {
            // Teste escondido da comparacao de versoes (nao abre janela):
            // ZIMPlay.exe --comparar-versao 4.0.0 5.0.0  -> imprime -1
            if (args != null && args.Length == 3 && args[0] == "--comparar-versao")
            {
                Console.WriteLine(Atualizador.CompararVersoes(args[1], args[2]));
                return;
            }
            // Rede no Windows 7: Mojang, Fabric e Modrinth só aceitam
            // conexão segura nova (TLS 1.2). Sem forçar isso, o .NET
            // antigo tenta o jeito velho e a conexão "falha" sem motivo
            // claro. Também desligamos a conferência de lista de
            // certificados revogados, que no Windows 7 velho trava ou
            // derruba a conexão; os arquivos continuam conferidos por
            // hash (SHA-1/SHA-256) antes de serem usados.
            try
            {
                ServicePointManager.SecurityProtocol =
                    (SecurityProtocolType)(3072 | 768 | 192); // TLS 1.2, 1.1 e 1.0
            }
            catch
            {
                try { ServicePointManager.SecurityProtocol = (SecurityProtocolType)3072; }
                catch { }
            }
            try { ServicePointManager.Expect100Continue = false; } catch { }
            try { ServicePointManager.DefaultConnectionLimit = 16; } catch { }
            try { ServicePointManager.CheckCertificateRevocationList = false; } catch { }
            // Limpeza da atualizacao: apaga a versao antiga que sobrou ao
            // lado (ZIMPlay-antigo.exe) e temporarios, em segundo plano.
            Atualizador.LimparRestos();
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

    // WebClient com prazo generoso e descompactação: no Windows 7, sem
    // prazo a conexão pode ficar pendurada para sempre numa internet
    // fraca, e o download nunca termina nem dá erro.
    class ClienteRede : WebClient
    {
        protected override WebRequest GetWebRequest(Uri endereco)
        {
            HttpWebRequest req = (HttpWebRequest)base.GetWebRequest(endereco);
            req.Timeout = 10 * 60 * 1000;
            req.ReadWriteTimeout = 10 * 60 * 1000;
            req.AutomaticDecompression =
                DecompressionMethods.GZip | DecompressionMethods.Deflate;
            req.KeepAlive = true;
            return req;
        }
    }

    static class Rede
    {
        // Falha passageira (internet piscou, servidor ocupado) tenta de
        // novo sozinho até 3 vezes. Erro de verdade (arquivo não existe,
        // pedido recusado) não adianta repetir: mostra na hora.
        public static bool PodeTentarDeNovo(WebException ex)
        {
            if (ex.Response != null)
            {
                int codigo = (int)((HttpWebResponse)ex.Response).StatusCode;
                return codigo == 408 || codigo == 429 || codigo >= 500;
            }
            return ex.Status == WebExceptionStatus.Timeout ||
                   ex.Status == WebExceptionStatus.ConnectFailure ||
                   ex.Status == WebExceptionStatus.NameResolutionFailure ||
                   ex.Status == WebExceptionStatus.SecureChannelFailure ||
                   ex.Status == WebExceptionStatus.ConnectionClosed ||
                   ex.Status == WebExceptionStatus.ReceiveFailure ||
                   ex.Status == WebExceptionStatus.SendFailure;
        }
        public static string BaixarTexto(string url)
        {
            for (int tentativa = 1; ; tentativa++)
            {
                try
                {
                    using (WebClient wc = Novo())
                        return Encoding.UTF8.GetString(wc.DownloadData(url));
                }
                catch (WebException ex)
                {
                    if (tentativa >= 3 || !PodeTentarDeNovo(ex))
                        throw new Exception(Traduzir(ex, url));
                    Thread.Sleep(1200 * tentativa);
                }
            }
        }
        public static void BaixarArquivo(string url, string destinoTmp)
        {
            for (int tentativa = 1; ; tentativa++)
            {
                try
                {
                    using (WebClient wc = Novo()) wc.DownloadFile(url, destinoTmp);
                    return;
                }
                catch (WebException ex)
                {
                    try { if (File.Exists(destinoTmp)) File.Delete(destinoTmp); } catch { }
                    if (tentativa >= 3 || !PodeTentarDeNovo(ex))
                        throw new Exception(Traduzir(ex, url));
                    Thread.Sleep(1500 * tentativa);
                }
            }
        }
        // Traduz erro de rede para português simples, dizendo o que fazer.
        // Nada de "400 Bad Request" cru na tela da pessoa.
        public static string Traduzir(WebException ex, string url)
        {
            string servidor = "o servidor";
            try { servidor = new Uri(url).Host; } catch { }
            int codigo = 0;
            if (ex.Response != null)
                codigo = (int)((HttpWebResponse)ex.Response).StatusCode;
            if (codigo == 400)
                return servidor + " recusou o pedido (erro 400). " +
                    "Isso costuma acontecer quando o carregador ou mod escolhido não existe " +
                    "para esta versão do Minecraft. Confira a versão e o carregador na aba Carregadores.";
            if (codigo == 401 || codigo == 403)
                return servidor + " não liberou o acesso (erro " + codigo + "). " +
                    "Pode ser login vencido ou o site pedindo entrar pela página oficial dele.";
            if (codigo == 404)
                return "não achei esse arquivo em " + servidor + " (erro 404). " +
                    "Ele pode não existir para esta versão do Minecraft. Tente outra versão ou outro carregador.";
            if (codigo == 429)
                return servidor + " pediu para esperar um pouco (muitos pedidos seguidos). " +
                    "Espere um minuto e tente de novo.";
            if (codigo >= 500)
                return servidor + " está com problema agora (erro " + codigo + "). " +
                    "Não é culpa do seu PC: espere um pouco e tente de novo.";
            if (ex.Status == WebExceptionStatus.Timeout)
                return "a internet demorou demais para responder (" + servidor + "). " +
                    "Confira sua conexão e tente de novo.";
            if (ex.Status == WebExceptionStatus.NameResolutionFailure ||
                ex.Status == WebExceptionStatus.ConnectFailure)
                return "não consegui falar com " + servidor + ". " +
                    "Confira se a internet está funcionando e tente de novo.";
            if (ex.Status == WebExceptionStatus.SecureChannelFailure)
                return "a conexão segura com " + servidor + " falhou. " +
                    "Confira a data e a hora do Windows (data errada quebra site seguro) e tente de novo.";
            return "a rede falhou falando com " + servidor + " (" + ex.Message + "). " +
                "Confira a internet e tente de novo.";
        }
        public static string TraduzirGeral(Exception ex)
        {
            WebException web = ex as WebException;
            if (web != null) return Traduzir(web, "");
            string m = ex.Message;
            if (m.IndexOf("400") >= 0 && m.IndexOf("Bad Request", StringComparison.OrdinalIgnoreCase) >= 0)
                return "o servidor recusou o pedido (erro 400). Isso costuma acontecer quando o " +
                    "carregador ou mod escolhido não existe para esta versão do Minecraft. " +
                    "Confira a versão e o carregador na aba Carregadores.";
            if (m.IndexOf("404") >= 0)
                return "arquivo não encontrado no servidor (erro 404). Ele pode não existir " +
                    "para esta versão. Tente outra versão ou outro carregador.";
            if (m.IndexOf("403") >= 0)
                return "o servidor não liberou o acesso (erro 403). Pode ser login vencido " +
                    "ou o site pedindo entrar pela página oficial dele.";
            if (m.IndexOf("timed out", StringComparison.OrdinalIgnoreCase) >= 0 ||
                m.IndexOf("tempo limite", StringComparison.OrdinalIgnoreCase) >= 0)
                return "a internet demorou demais para responder. Confira sua conexão e tente de novo.";
            return m;
        }
        public static WebClient Novo()
        {
            WebClient wc = new ClienteRede();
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
        public List<string> CapasUrl = new List<string>();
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
        public string Loader = "vanilla"; // vanilla | fabric | quilt | forge | neoforge | optifine
        public string LoaderVersao = "";
        public bool PacoteLeve = false; // pacote leve (FPS) ligado nesta instância
        public string PerfilGrafico = ""; // "" | leve | equilibrado | bonito | personalizado
        public string Servidor = "";
        public long SegundosJogados = 0;
        public string Grupo = ""; // grupo da instancia (ex.: Leves, Modpacks)
        public string Icone = ""; // caminho da foto/icone escolhido
        public int MemoriaMB = 0; // 0 = usa a memoria das Configuracoes
        public string JavaCaminho = ""; // vazio = Java automatico/configuracoes
        public string ModpackSlug = ""; // modpack do Modrinth, se veio de la
        public string ModpackTitulo = "";
        public string ModpackVersaoId = "";
        public string ModpackNumero = "";
        public override string ToString()
        {
            string nomeLoader = Loader == "fabric" && PacoteLeve ? " + pacote leve LIGADO" :
                Loader == "fabric" ? " + Fabric" :
                Loader == "quilt" ? " + Quilt" :
                Loader == "forge" ? " + Forge" :
                Loader == "neoforge" ? " + NeoForge" :
                Loader == "optifine" ? " + OptiFine" :
                Loader == "legacyfabric" ? " + Legacy Fabric" :
                Loader == "liteloader" ? " + LiteLoader" : "";
            return Nome + "  -  " + Versao + nomeLoader;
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
        public int MemoriaMB = 0; // 0 = automático pelo tamanho da RAM do PC
        public string JavaCaminho = ""; // vazio = Java automático do ZIM Play
        public bool ConferirAtualizacaoAoAbrir = true;
        public bool Avisos = true;
        public string Idioma = "Português (Brasil)";
        public string TemaNome = "escuro-verde"; // escuro-verde|escuro-azul|escuro-roxo|claro
        public bool BackupAutomatico = false;
        public bool DiscordMostrar = true;
        public string DiscordClientId = ""; // ID do aplicativo ZIM Play no Discord (registrar uma vez)
        public List<string> Servidores = new List<string>(); // "nome|endereco"
        public List<string> SkinsSalvas = new List<string>(); // caminhos de PNG guardados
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
                    throw new Exception("o Windows não conseguiu proteger a chave da conta.");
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
                throw new Exception(ExplicarErro(inicio, "a Microsoft não aceitou começar o login."));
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
                throw new Exception(ExplicarErro(resp, "o login foi cancelado ou o código venceu. Tente de novo."));
            }
            if (tokenMs == null) throw new Exception("o código venceu. Aperte o botão de entrar e tente de novo.");
            return Completar(tokenMs);
        }

        public static Conta Renovar(string clientId, Conta conta)
        {
            string refresh = Cofre.Desproteger(conta.RefreshProtegido);
            if (refresh.Length == 0) throw new Exception("a chave guardada venceu. Entre de novo com o código curto.");
            Dictionary<string, object> resp = Rede.PostForm(
                "https://login.microsoftonline.com/consumers/oauth2/v2.0/token",
                new Dictionary<string, string> {
                    { "grant_type", "refresh_token" },
                    { "client_id", clientId },
                    { "refresh_token", refresh },
                    { "scope", "XboxLive.signin offline_access" }
                });
            if (J.Txt(resp, "access_token") == null)
                throw new Exception(ExplicarErro(resp, "não consegui renovar seu login. Entre de novo com o código curto."));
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
            if (tokenXbox == null) throw new Exception(ExplicarErro(xbox, "a Xbox Live não aceitou o login. Confira se sua conta tem perfil Xbox."));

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
                throw new Exception(ExplicarErro(xsts, "a Xbox não liberou o acesso ao Minecraft para esta conta."));

            // Minecraft
            Dictionary<string, object> mc = Rede.PostJson(
                "https://api.minecraftservices.com/authentication/login_with_xbox",
                "{\"identityToken\":\"XBL3.0 x=" + uhs + ";" + tokenXsts + "\"}", null);
            string acessoMc = J.Txt(mc, "access_token");
            if (acessoMc == null)
            {
                string corpo = J.Txt(mc, "_corpo") ?? "";
                if (corpo.IndexOf("Invalid app registration", StringComparison.OrdinalIgnoreCase) >= 0)
                    throw new Exception("o aplicativo do ZIM Play ainda não foi aprovado pela Mojang. " +
                        "Isso leva dias e não depende de você: assim que aprovarem, o login passa a funcionar.");
                throw new Exception(ExplicarErro(mc, "o Minecraft não aceitou o login."));
            }

            Dictionary<string, object> perfil = Rede.GetJson(
                "https://api.minecraftservices.com/minecraft/profile", acessoMc);
            string nome = J.Txt(perfil, "name");
            if (nome == null)
                throw new Exception("esta conta Microsoft não tem Minecraft Java comprado. " +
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
            if (erro == "access_denied") return "você cancelou o login na página da Microsoft.";
            if (descricao != null && descricao.IndexOf("AADSTS700016", StringComparison.Ordinal) >= 0)
                return "o ID do aplicativo não foi encontrado na Microsoft. Confira o ID colado nas configurações.";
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
                throw new Exception("a Mojang não aceitou essa skin (erro " + codigo +
                    "). Confira se a imagem é um PNG de skin de Minecraft (64x64).");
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
            return nome.Length == 0 ? "Instância" : nome;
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

    partial class Motor
    {
        readonly string raiz;
        readonly Instancia instancia;
        readonly Conta conta;
        readonly Action<string, int> avisar;
        public bool Reparar = false;
        public bool SomenteConferir = false;
        public int MemoriaMB = 0;
        public string JavaCaminho = "";
        string modeloArgumentos; // quando o carregador manda o modelo dele
        List<string> argumentosJvmExtra = new List<string>();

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
                return Path.Combine(raiz, "instâncias", Arquivos.LimparNome(instancia.Nome));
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
            Rede.BaixarArquivo(url, tmp);
            if (shaEsperado != null && Rede.Sha1(tmp) != shaEsperado)
            {
                File.Delete(tmp);
                throw new Exception("o arquivo " + Path.GetFileName(destino) + " veio quebrado no download. Tente de novo.");
            }
            if (File.Exists(destino)) File.Delete(destino);
            File.Move(tmp, destino);
        }

        public static int JavaNecessario(string versao, Dictionary<string, object> dados)
        {
            // A própria Mojang diz o Java certo de cada versão.
            if (dados != null)
            {
                object maior = J.Pegar(J.Obj(J.Pegar(dados, "javaVersion")), "majorVersion");
                int java;
                if (maior != null && int.TryParse(maior.ToString(), out java) && java > 0)
                    return java == 16 ? 17 : java; // Java 17 roda o que pede 16
            }
            string[] p = versao.Split('.');
            int primeiro = 1, menor = 0, patch = 0;
            if (p.Length > 0) int.TryParse(p[0], out primeiro);
            if (p.Length > 1) int.TryParse(p[1], out menor);
            if (p.Length > 2) int.TryParse(p[2], out patch);
            if (primeiro > 1) return 25; // versões novas (26.x em diante)
            if (menor <= 16) return 8;
            if (menor < 20 || (menor == 20 && patch <= 4)) return 17;
            return 21;
        }
        public static bool VersaoMaiorQue(string versao, string limite)
        {
            return Atualizador.CompararVersoes(
                versao.Split('-')[0].Split(' ')[0], limite) > 0;
        }

        public string GarantirJavaPublico(int versaoJava) { return GarantirJava(versaoJava); }
        string GarantirJava(int versaoJava)
        {
            if (!string.IsNullOrEmpty(JavaCaminho) && File.Exists(JavaCaminho))
                return JavaCaminho;
            string pasta = Path.Combine(raiz, "java", versaoJava.ToString());
            string exe = Path.Combine(pasta, "bin", "javaw.exe");
            if (File.Exists(exe) && !Reparar) return exe;
            if (File.Exists(exe)) return exe;
            avisar("Baixando o Java " + versaoJava + " certo pra essa versão (fonte oficial Adoptium)...", 8);
            string arquitetura = Environment.Is64BitOperatingSystem ? "x64" : "x86";
            string api = "https://api.adoptium.net/v3/binary/latest/" + versaoJava +
                "/ga/windows/" + arquitetura + "/jre/hotspot/normal/eclipse";
            string zip = Path.Combine(raiz, "java" + versaoJava + ".zip");
            try { Rede.BaixarArquivo(api, zip); }
            catch (Exception ex)
            {
                throw new Exception("não consegui baixar o Java " + versaoJava + ". " +
                    ex.Message +
                    (versaoJava > 8 && !Environment.Is64BitOperatingSystem
                        ? " Neste Windows de 32 bits, o Java novo nem existe: use versões até a 1.16.5."
                        : ""));
            }
            string extraido = Path.Combine(raiz, "java", "extraindo" + versaoJava);
            if (Directory.Exists(extraido)) Directory.Delete(extraido, true);
            ZipFile.ExtractToDirectory(zip, extraido);
            File.Delete(zip);
            string[] dirs = Directory.GetDirectories(extraido);
            Directory.CreateDirectory(Path.GetDirectoryName(pasta));
            if (Directory.Exists(pasta)) Directory.Delete(pasta, true);
            Directory.Move(dirs.Length > 0 ? dirs[0] : extraido, pasta);
            if (!File.Exists(exe)) throw new Exception("o Java baixado não veio completo. Tente de novo.");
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
            avisar("Procurando a versão " + versao + " na Mojang...", 3);
            Dictionary<string, object> manifesto = J.Ler(Rede.BaixarTexto(
                "https://piston-meta.mojang.com/mc/game/version_manifest_v2.json"));
            string urlVersao = null;
            foreach (object item in J.Lista(manifesto["versions"]))
            {
                Dictionary<string, object> v = J.Obj(item);
                if (J.Txt(v, "id") == versao) { urlVersao = J.Txt(v, "url"); break; }
            }
            if (urlVersao == null) throw new Exception("versão " + versao + " não encontrada na lista oficial.");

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
                int pct = 20 + (int)(30.0 * i / Math.Max(1, libs.Count));
                Dictionary<string, object> downloads = J.Obj(J.Pegar(lib, "downloads"));
                // Cuidado (era o erro 404 na 1.10.2): tem peca antiga que SO
                // existe como arquivo do Windows (classifiers/natives), sem
                // jar principal -- ex.: jinput-platform. Montar o endereco
                // do jar principal na mao da 404, porque ele nao existe.
                // So monta endereco quando a Mojang nao mandou "downloads"
                // nenhum (perfil de carregador); com downloads, baixa so o
                // que ela listou: artifact (se tiver) e natives.
                if (J.Pegar(lib, "downloads") == null && J.Txt(lib, "name") != null)
                {
                    string caminhoLib = CaminhoMaven(J.Txt(lib, "name"));
                    string baseLib = J.Txt(lib, "url") ?? "https://libraries.minecraft.net/";
                    if (!baseLib.EndsWith("/")) baseLib += "/";
                    string destinoLib = Path.Combine(raiz, "libraries",
                        caminhoLib.Replace('/', Path.DirectorySeparatorChar));
                    BaixarConferindo(baseLib + caminhoLib, destinoLib, null,
                        "Baixando peças do jogo...", pct);
                    classpath.Add(destinoLib);
                    continue;
                }
                object artefato = J.Pegar(downloads, "artifact");
                if (artefato != null)
                {
                    Dictionary<string, object> a = J.Obj(artefato);
                    string destino = Path.Combine(raiz, "libraries",
                        J.Txt(a, "path").Replace('/', Path.DirectorySeparatorChar));
                    BaixarConferindo(J.Txt(a, "url"), destino, J.Txt(a, "sha1"),
                        "Baixando peças do jogo (" + (i + 1) + "/" + libs.Count + ")...", pct);
                    classpath.Add(destino);
                }
                object classifs = J.Pegar(downloads, "classifiers");
                if (classifs != null)
                {
                    object nat = J.Pegar(J.Obj(classifs), "natives-windows");
                    if (nat == null) nat = J.Pegar(J.Obj(classifs), "natives-windows-64");
                    if (nat == null) nat = J.Pegar(J.Obj(classifs), "natives-windows-32");
                    if (nat != null)
                    {
                        Dictionary<string, object> n = J.Obj(nat);
                        string destino = Path.Combine(raiz, "libraries",
                            J.Txt(n, "path").Replace('/', Path.DirectorySeparatorChar));
                        BaixarConferindo(J.Txt(n, "url"), destino, J.Txt(n, "sha1"),
                            "Baixando peças do Windows...", pct);
                        using (ZipArchive zip = ZipFile.OpenRead(destino))
                            foreach (ZipArchiveEntry e in zip.Entries)
                                if (e.Name.EndsWith(".dll", StringComparison.OrdinalIgnoreCase))
                                    e.ExtractToFile(Path.Combine(pastaNativas, e.Name), true);
                    }
                }
            }

            string classePrincipal = J.Txt(dados, "mainClass");
            if (instancia.Loader == "fabric" || instancia.Loader == "quilt")
                classePrincipal = PrepararFabricQuilt(instancia.Loader, versao, classpath);
            else if (instancia.Loader == "forge" || instancia.Loader == "neoforge")
                classePrincipal = PrepararInstalador(instancia.Loader, versao, dados, classpath);
            else if (instancia.Loader == "optifine")
                classePrincipal = PrepararOptiFine(versao, classpath);
            else if (instancia.Loader == "legacyfabric")
                classePrincipal = PrepararLegacyFabric(versao, classpath);
            else if (instancia.Loader == "liteloader")
                classePrincipal = PrepararLiteLoader(versao, classpath);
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

            object virtualObj = J.Pegar(indice, "virtual");
            bool ehVirtual = virtualObj != null &&
                virtualObj.ToString().ToLowerInvariant() == "true";
            if (ehVirtual)
            {
                string pastaVirtual = Path.Combine(raiz, "assets", "virtual", idIndice);
                foreach (KeyValuePair<string, object> par in objetos)
                {
                    string hashV = J.Txt(J.Obj(par.Value), "hash");
                    string origemV = Path.Combine(raiz, "assets", "objects",
                        hashV.Substring(0, 2), hashV);
                    string destinoV = Path.Combine(pastaVirtual,
                        par.Key.Replace('/', Path.DirectorySeparatorChar));
                    Directory.CreateDirectory(Path.GetDirectoryName(destinoV));
                    if (!File.Exists(destinoV) && File.Exists(origemV))
                        File.Copy(origemV, destinoV);
                }
            }
            if (SomenteConferir)
            {
                avisar("Conferência pronta: arquivos do jogo inteiros e certinhos.", 100);
                return null;
            }
            string java = GarantirJava(JavaNecessario(versao, dados));
            avisar("Abrindo o Minecraft " + versao + "...", 97);
            string argumentos = MontarArgumentos(dados, classePrincipal, pastaJogo, pastaNativas, classpath, idIndice);
            // Log do jogo: usa java.exe (irmao do javaw.exe) com a saida
            // guardada em logs/zimplay-ultimo.log, para explicar erro em
            // portugues depois. Sem janela preta na tela da pessoa.
            string javaConsole = java;
            try
            {
                string irmao = Path.Combine(Path.GetDirectoryName(java), "java.exe");
                if (File.Exists(irmao)) javaConsole = irmao;
            }
            catch { }
            ProcessStartInfo psi = new ProcessStartInfo {
                FileName = javaConsole,
                Arguments = argumentos,
                WorkingDirectory = pastaJogo,
                UseShellExecute = false,
                CreateNoWindow = true,
                RedirectStandardOutput = true,
                RedirectStandardError = true
            };
            Process p = Process.Start(psi);
            LogJogo.Comecar(p, pastaJogo);
            if (p == null) throw new Exception("o jogo não quis abrir.");
            return p;
        }

        // ---------- carregadores (Fabric, Quilt, Forge, NeoForge, OptiFine) ----------
        // Fabric e Quilt: perfil oficial publicado por eles (meta), um clique.
        // NeoForge: instalador oficial do maven deles, um clique.
        // Forge e OptiFine: pedem para baixar pela página oficial (anúncio/regra
        // deles). A pessoa baixa lá e escolhe o arquivo aqui; o ZIM Play instala
        // localmente sem redistribuir nada.
        string PrepararFabricQuilt(string tipo, string versao, List<string> classpath)
        {
            string nome = tipo == "fabric" ? "Fabric" : "Quilt";
            avisar("Preparando o " + nome + " para a " + versao + "...", 52);
            string api = tipo == "fabric"
                ? "https://meta.fabricmc.net/v2/versions/loader/" + versao
                : "https://meta.quiltmc.org/v3/versions/loader/" + versao;
            ArrayList loaders;
            try
            {
                loaders = J.Lista(J.Ser.DeserializeObject(Rede.BaixarTexto(api)));
            }
            catch (Exception)
            {
                // Era exatamente este o erro 400 da 1.12.2: o Fabric não existe
                // para versões antigas. Agora explica e mostra o caminho.
                throw new Exception("o " + nome + " não existe para o Minecraft " + versao + ". " +
                    (tipo == "fabric"
                        ? "O Fabric começa na 1.14. Para a " + versao + ", o caminho é Forge + OptiFine " +
                          "(aba Carregadores), ou trocar para a 1.16.5 e usar o botão Deixar leve."
                        : "O Quilt começa na 1.14. Para a " + versao + ", use Forge + OptiFine " +
                          "na aba Carregadores, ou jogue sem carregador."));
            }
            string loaderVersao = null;
            foreach (object item in loaders)
            {
                Dictionary<string, object> loader = J.Obj(J.Pegar(J.Obj(item), "loader"));
                object estavel = J.Pegar(loader, "stable");
                if (estavel != null && estavel.ToString().ToLowerInvariant() == "true")
                { loaderVersao = J.Txt(loader, "version"); break; }
                if (loaderVersao == null) loaderVersao = J.Txt(loader, "version");
            }
            if (loaderVersao == null || loaders.Count == 0)
                throw new Exception("o " + nome + " não tem versão para o Minecraft " + versao +
                    ". Veja as opções na aba Carregadores.");
            instancia.LoaderVersao = loaderVersao;
            string urlPerfil = tipo == "fabric"
                ? "https://meta.fabricmc.net/v2/versions/loader/" + versao + "/" + loaderVersao + "/profile/json"
                : "https://meta.quiltmc.org/v3/versions/loader/" + versao + "/" + loaderVersao + "/profile/json";
            Dictionary<string, object> perfil = J.Ler(Rede.BaixarTexto(urlPerfil));
            foreach (object item in J.Lista(J.Pegar(perfil, "libraries")))
            {
                Dictionary<string, object> lib = J.Obj(item);
                string nomeLib = J.Txt(lib, "name");
                string baseUrl = J.Txt(lib, "url") ??
                    (tipo == "fabric" ? "https://maven.fabricmc.net/" : "https://maven.quiltmc.org/repository/release/");
                if (!baseUrl.EndsWith("/")) baseUrl += "/";
                string caminho = CaminhoMaven(nomeLib);
                string destino = Path.Combine(raiz, "libraries",
                    caminho.Replace('/', Path.DirectorySeparatorChar));
                BaixarConferindo(baseUrl + caminho, destino, null,
                    "Baixando peça do " + nome + "...", 53);
                classpath.Add(destino);
            }
            string classe = J.Txt(perfil, "mainClass");
            return classe ?? (tipo == "fabric"
                ? "net.fabricmc.loader.impl.launch.knot.KnotClient"
                : "org.quiltmc.loader.impl.launch.knot.KnotClient");
        }

        public string PastaPerfilLoader()
        {
            return Path.Combine(raiz, "loaders", Arquivos.LimparNome(instancia.Nome));
        }

        // Instala um instalador oficial (Forge/NeoForge) numa pasta própria da
        // instância, usando o próprio instalador deles. Nada é redistribuído.
        public static void InstalarPerfil(string raiz, Instancia instancia, string instaladorJar,
            string javaExe, Action<string, int> avisar)
        {
            string pasta = Path.Combine(raiz, "loaders", Arquivos.LimparNome(instancia.Nome));
            Directory.CreateDirectory(Path.Combine(pasta, "versions"));
            Directory.CreateDirectory(Path.Combine(pasta, "libraries"));
            string perfis = Path.Combine(pasta, "launcher_profiles.json");
            if (!File.Exists(perfis))
                File.WriteAllText(perfis, "{\"profiles\":{},\"selectedProfile\":\"ZIM Play\"}");
            avisar("Instalando o carregador com o instalador oficial dele...", 30);
            ProcessStartInfo psi = new ProcessStartInfo {
                FileName = javaExe,
                Arguments = "-jar \"" + instaladorJar + "\" --installClient \"" + pasta + "\"",
                WorkingDirectory = pasta,
                UseShellExecute = false,
                RedirectStandardOutput = true,
                RedirectStandardError = true,
                CreateNoWindow = true
            };
            using (Process proc = Process.Start(psi))
            {
                string saida = proc.StandardOutput.ReadToEnd();
                string erros = proc.StandardError.ReadToEnd();
                proc.WaitForExit(300000);
                if (AcharJsonPerfil(pasta, instancia.Versao) == null)
                    throw new Exception("o instalador não terminou de instalar. " +
                        "Confira se o arquivo é o instalador certo para o Minecraft " +
                        instancia.Versao + " e tente de novo. " +
                        (erros.Length > 0 ? "Detalhe: " + erros.Substring(0, Math.Min(300, erros.Length)) : ""));
            }
            avisar("Carregador instalado nesta instância.", 60);
        }

        public static string AcharJsonPerfil(string pastaPerfil, string versaoMc)
        {
            string pastaVersoes = Path.Combine(pastaPerfil, "versions");
            if (!Directory.Exists(pastaVersoes)) return null;
            string melhor = null;
            foreach (string dir in Directory.GetDirectories(pastaVersoes))
            {
                string nomeDir = Path.GetFileName(dir);
                if (nomeDir == versaoMc) continue; // vanilla não é perfil de carregador
                foreach (string json in Directory.GetFiles(dir, "*.json"))
                    melhor = json;
            }
            return melhor;
        }

        string PrepararInstalador(string tipo, string versao,
            Dictionary<string, object> dados, List<string> classpath)
        {
            string nome = tipo == "forge" ? "Forge" : "NeoForge";
            string pastaPerfil = PastaPerfilLoader();
            string jsonPerfil = AcharJsonPerfil(pastaPerfil, versao);
            if (jsonPerfil == null && tipo == "neoforge")
            {
                // NeoForge permite baixar o instalador oficial do maven deles.
                string instalador = BaixarInstaladorNeoForge(versao);
                string java = GarantirJava(JavaNecessario(versao, dados));
                InstalarPerfil(raiz, instancia, instalador, java, avisar);
                jsonPerfil = AcharJsonPerfil(pastaPerfil, versao);
            }
            if (jsonPerfil == null)
                throw new Exception("o " + nome + " ainda não foi instalado nesta instância. " +
                    "Abra a aba Carregadores: lá você baixa o instalador na página oficial do " +
                    nome + " e escolhe o arquivo aqui. O ZIM Play instala sozinho depois disso, " +
                    "sem apagar seus mundos.");
            avisar("Preparando o " + nome + " para a " + versao + "...", 52);
            Dictionary<string, object> perfil = J.Ler(File.ReadAllText(jsonPerfil));
            foreach (object item in J.Lista(J.Pegar(perfil, "libraries")))
            {
                Dictionary<string, object> lib = J.Obj(item);
                object regras = J.Pegar(lib, "rules");
                if (regras != null && !RegraPermiteWindows(regras)) continue;
                Dictionary<string, object> downloads = J.Obj(J.Pegar(lib, "downloads"));
                Dictionary<string, object> artefato = J.Obj(J.Pegar(downloads, "artifact"));
                string caminhoRel = J.Txt(artefato, "path");
                if (caminhoRel == null && J.Txt(lib, "name") != null)
                    caminhoRel = CaminhoMaven(J.Txt(lib, "name"));
                if (caminhoRel == null) continue;
                string noPerfil = Path.Combine(pastaPerfil, "libraries",
                    caminhoRel.Replace('/', Path.DirectorySeparatorChar));
                string destino = Path.Combine(raiz, "libraries",
                    caminhoRel.Replace('/', Path.DirectorySeparatorChar));
                string url = J.Txt(artefato, "url");
                if (File.Exists(noPerfil))
                {
                    classpath.Add(noPerfil);
                }
                else if (!string.IsNullOrEmpty(url))
                {
                    BaixarConferindo(url, destino, J.Txt(artefato, "sha1"),
                        "Baixando peça do " + nome + "...", 53);
                    classpath.Add(destino);
                }
                else if (!string.IsNullOrEmpty(J.Txt(lib, "url")))
                {
                    // Perfil antigo do Forge: so nome + endereco base.
                    string baseLib = J.Txt(lib, "url");
                    if (!baseLib.EndsWith("/")) baseLib += "/";
                    BaixarConferindo(baseLib + caminhoRel.Replace('\\', '/'), destino, null,
                        "Baixando peça do " + nome + "...", 53);
                    classpath.Add(destino);
                }
                else if (File.Exists(destino))
                {
                    classpath.Add(destino);
                }
                else
                {
                    throw new Exception("faltou uma peça do " + nome + " (" +
                        Path.GetFileName(caminhoRel) + "). Abra a aba Carregadores e " +
                        "instale o carregador de novo nesta instância.");
                }
            }
            string modelo = J.Txt(perfil, "minecraftArguments");
            if (modelo != null) modeloArgumentos = modelo;
            Dictionary<string, object> args = J.Obj(J.Pegar(perfil, "arguments"));
            if (modelo == null && J.Pegar(args, "game") != null)
            {
                List<string> partes = new List<string>();
                foreach (object a in J.Lista(J.Pegar(args, "game")))
                    if (a is string) partes.Add((string)a);
                if (partes.Count > 0) modeloArgumentos = string.Join(" ", partes.ToArray());
            }
            foreach (object a in J.Lista(J.Pegar(args, "jvm")))
            {
                if (!(a is string)) continue;
                string arg = (string)a;
                if (arg == "-cp" || arg == "${classpath}") continue;
                argumentosJvmExtra.Add(arg
                    .Replace("${library_directory}", Path.Combine(pastaPerfil, "libraries"))
                    .Replace("${classpath_separator}", ";")
                    .Replace("${version_name}", Path.GetFileNameWithoutExtension(jsonPerfil))
                    .Replace("${natives_directory}", Path.Combine(raiz, "versions", versao, "nativas")));
            }
            string classe = J.Txt(perfil, "mainClass");
            if (classe == null)
                throw new Exception("o perfil do " + nome + " veio incompleto. " +
                    "Instale de novo pela aba Carregadores.");
            return classe;
        }

        string BaixarInstaladorNeoForge(string versao)
        {
            // NeoForge: 1.20.4 -> 20.4.x, 1.21.1 -> 21.1.x, 26.1 -> 26.1.x
            string[] p = versao.Split('.');
            string prefixo;
            if (p.Length >= 3 && p[0] == "1") prefixo = p[1] + "." + p[2] + ".";
            else if (p.Length >= 2) prefixo = p[0] + "." + p[1] + ".";
            else prefixo = versao + ".";
            avisar("Procurando o NeoForge para a " + versao + " no site oficial dele...", 25);
            string xml;
            try
            {
                xml = Rede.BaixarTexto(
                    "https://maven.neoforged.net/releases/net/neoforged/neoforge/maven-metadata.xml");
            }
            catch (Exception ex)
            {
                throw new Exception("não consegui falar com o site do NeoForge. " + ex.Message);
            }
            string escolhida = null;
            foreach (System.Text.RegularExpressions.Match m in
                System.Text.RegularExpressions.Regex.Matches(xml, "<version>([^<]+)</version>"))
            {
                string v = m.Groups[1].Value;
                if (v.StartsWith(prefixo) && v.IndexOf('-') < 0) escolhida = v;
            }
            if (escolhida == null)
                throw new Exception("o NeoForge não existe para o Minecraft " + versao + ". " +
                    "Ele começa na 1.20.2. Para versões mais antigas, use Forge ou Fabric " +
                    "na aba Carregadores.");
            instancia.LoaderVersao = escolhida;
            string destino = Path.Combine(raiz, "instaladores",
                "neoforge-" + escolhida + "-installer.jar");
            Directory.CreateDirectory(Path.GetDirectoryName(destino));
            if (!File.Exists(destino))
            {
                avisar("Baixando o instalador oficial do NeoForge " + escolhida + "...", 28);
                string url = "https://maven.neoforged.net/releases/net/neoforged/neoforge/" +
                    escolhida + "/neoforge-" + escolhida + "-installer.jar";
                Rede.BaixarArquivo(url, destino + ".baixando");
                File.Move(destino + ".baixando", destino);
            }
            return destino;
        }

        string PrepararOptiFine(string versao, List<string> classpath)
        {
            string pastaMods = Path.Combine(PastaJogo, "mods");
            string jarOpti = null;
            if (Directory.Exists(pastaMods))
                foreach (string jar in Directory.GetFiles(pastaMods, "*.jar"))
                    if (Path.GetFileName(jar).ToLowerInvariant().IndexOf("optifine") >= 0)
                        jarOpti = jar;
            if (jarOpti == null)
                throw new Exception("o OptiFine ainda não está nesta instância. " +
                    "Abra a aba Carregadores: lá você baixa o OptiFine na página oficial dele " +
                    "(regra deles, não pode redistribuir) e escolhe o arquivo aqui.");
            if (VersaoMaiorQue(versao, "1.12.2"))
                throw new Exception("nesta versão o OptiFine sozinho não carrega: ele precisa " +
                    "do Forge junto. Na aba Carregadores, instale o Forge nesta instância e " +
                    "deixe o OptiFine na pasta de mods. Na 1.12.2 ele funciona sozinho.");
            // 1.12.2 e antigas: OptiFine carrega pelo LaunchWrapper oficial.
            string launch = Path.Combine(raiz, "libraries", "net", "minecraft",
                "launchwrapper", "1.12", "launchwrapper-1.12.jar");
            BaixarConferindo(
                "https://libraries.minecraft.net/net/minecraft/launchwrapper/1.12/launchwrapper-1.12.jar",
                launch, null, "Preparando o OptiFine...", 52);
            classpath.Add(launch);
            classpath.Add(jarOpti);
            modeloArgumentos = null; // usa o modelo da Mojang + tweak abaixo
            argumentosJvmExtra.Add("-Doptifine=true");
            return "net.minecraft.launchwrapper.Launch";
        }

        public static string CaminhoMaven(string coordenada)
        {
            // grupo:artefato:versão[:classificador][@extensão]
            string extensao = "jar";
            int arroba = coordenada.IndexOf('@');
            if (arroba > 0)
            {
                extensao = coordenada.Substring(arroba + 1);
                coordenada = coordenada.Substring(0, arroba);
            }
            string[] p = coordenada.Split(':');
            if (p.Length < 3) return coordenada.Replace(':', '/') + "." + extensao;
            string arquivo = p[1] + "-" + p[2] + (p.Length > 3 ? "-" + p[3] : "") + "." + extensao;
            return p[0].Replace('.', '/') + "/" + p[1] + "/" + p[2] + "/" + arquivo;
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
            long xmx = MemoriaMB > 0 ? MemoriaMB :
                (totalMb <= 3072 ? 1024 : (totalMb <= 6144 ? 1536 : 2560));
            StringBuilder sb = new StringBuilder();
            sb.Append("-Xmx").Append(xmx).Append("M -Xms256M ");
            sb.Append("-XX:+UseG1GC -XX:MaxGCPauseMillis=50 ");
            sb.Append("-Djava.library.path=\"").Append(pastaNativas).Append("\" ");
            foreach (string extra in argumentosJvmExtra)
            {
                if (extra.IndexOf(' ') >= 0 && !extra.StartsWith("\""))
                    sb.Append("\"").Append(extra).Append("\" ");
                else sb.Append(extra).Append(' ');
            }
            sb.Append("-cp \"").Append(string.Join(";", classpath.ToArray())).Append("\" ");
            sb.Append(classePrincipal).Append(' ');

            string modelo = modeloArgumentos ?? J.Txt(dados, "minecraftArguments");
            if (modelo == null)
            {
                List<string> partes = new List<string>();
                Dictionary<string, object> args = J.Obj(dados["arguments"]);
                foreach (object a in J.Lista(args["game"]))
                    if (a is string) partes.Add((string)a);
                modelo = string.Join(" ", partes.ToArray());
            }
            if (modelo == null || modelo.IndexOf("${auth_player_name}") < 0)
            {
                string basico = J.Txt(dados, "minecraftArguments");
                if (basico == null)
                {
                    List<string> partesBasicas = new List<string>();
                    Dictionary<string, object> argsBasicos = J.Obj(J.Pegar(dados, "arguments"));
                    foreach (object a in J.Lista(J.Pegar(argsBasicos, "game")))
                        if (a is string) partesBasicas.Add((string)a);
                    basico = string.Join(" ", partesBasicas.ToArray());
                }
                modelo = (basico + " " + (modelo ?? "")).Trim();
            }
            if (instancia.Loader == "optifine" &&
                modelo.IndexOf("tweakClass") < 0)
                modelo += " --tweakClass optifine.OptiFineTweaker";
            if (instancia.Loader == "liteloader" &&
                modelo.IndexOf("LiteLoaderTweaker") < 0)
                modelo += " --tweakClass com.mumfrey.liteloader.launch.LiteLoaderTweaker";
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
                .Replace("${auth_session}", microsoft ? conta.AccessToken : "0")
                .Replace("${clientid}", "zimplay")
                .Replace("${auth_xuid}", "0")
                .Replace("${launcher_name}", "ZIM Play")
                .Replace("${launcher_version}", Program.VersaoLauncher)
                .Replace("${natives_directory}", "\"" + pastaNativas + "\"")
                .Replace("${library_directory}", "\"" + Path.Combine(raiz, "libraries") + "\"")
                .Replace("${classpath_separator}", ";")
                .Replace("${game_assets}", "\"" + Path.Combine(raiz, "assets") + "\"")
                .Replace("${resolution_width}", "854")
                .Replace("${resolution_height}", "480");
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
    // Loja completa: busca com categoria e ordem, detalhes com foto e
    // descricao, dependencias, aviso de peso, compatibilidade com a
    // versao e o carregador da instancia, lista do que ja tem e
    // atualizacao dos instalados. So fonte oficial (Modrinth).
    // ---------- otimização gráfica em QUALQUER versão ----------
    // Mexe só no options.txt da instância escolhida: não apaga mundos,
    // não baixa nada e funciona da 1.7 até a mais nova, porque escreve
    // as chaves novas E as antigas (o jogo ignora a que não conhece).
    // Antes da primeira mexida guarda uma cópia do options.txt original
    // para a pessoa voltar atrás com um clique.
    static class Otimizacao
    {
        public static Dictionary<string, string> LerOpcoes(string pastaInstancia)
        {
            Dictionary<string, string> opcoes = new Dictionary<string, string>();
            string caminho = Path.Combine(pastaInstancia, "options.txt");
            if (File.Exists(caminho))
                foreach (string linha in File.ReadAllLines(caminho))
                {
                    int igual = linha.IndexOf(':');
                    if (igual > 0)
                        opcoes[linha.Substring(0, igual)] = linha.Substring(igual + 1);
                }
            return opcoes;
        }

        static void GravarOpcoes(string pastaInstancia, Dictionary<string, string> opcoes)
        {
            Directory.CreateDirectory(pastaInstancia);
            string caminho = Path.Combine(pastaInstancia, "options.txt");
            string copia = Path.Combine(pastaInstancia, "options-antes-do-zimplay.txt");
            // Cópia de segurança só na primeira vez: é o "voltar atrás".
            if (File.Exists(caminho) && !File.Exists(copia))
            {
                try { File.Copy(caminho, copia); } catch { }
            }
            StringBuilder sb = new StringBuilder();
            foreach (KeyValuePair<string, string> par in opcoes)
                sb.Append(par.Key).Append(':').Append(par.Value).Append('\n');
            File.WriteAllText(caminho, sb.ToString());
        }

        public static bool TemCopia(string pastaInstancia)
        {
            return File.Exists(Path.Combine(pastaInstancia, "options-antes-do-zimplay.txt"));
        }

        public static void VoltarAtras(string pastaInstancia)
        {
            string copia = Path.Combine(pastaInstancia, "options-antes-do-zimplay.txt");
            if (!File.Exists(copia))
                throw new Exception("não achei a cópia das opções de antes. " +
                    "Ela só existe depois da primeira otimização nesta instância.");
            File.Copy(copia, Path.Combine(pastaInstancia, "options.txt"), true);
        }

        // Valores de cada perfil. Leve = mais feio, mas roda liso em PC
        // fraco. Bonito = capricho visual, pede PC mais forte.
        public static Dictionary<string, string> ValoresDoPerfil(string perfil)
        {
            Dictionary<string, string> v = new Dictionary<string, string>();
            if (perfil == "leve")
            {
                v["renderDistance"] = "4";
                v["simulationDistance"] = "4";
                v["graphicsMode"] = "0";        // rápido (1.16+)
                v["fancyGraphics"] = "false";   // rápido (versões antigas)
                v["clouds"] = "false";
                v["particles"] = "2";           // mínima
                v["enableVsync"] = "false";
                v["maxFps"] = "60";
                v["entityDistanceScaling"] = "0.5";
                v["biomeBlendRadius"] = "0";
                v["ao"] = "false";
                v["smoothLighting"] = "0";
                v["entityShadows"] = "false";
                v["mipmapLevels"] = "0";
            }
            else if (perfil == "bonito")
            {
                v["renderDistance"] = "12";
                v["simulationDistance"] = "8";
                v["graphicsMode"] = "2";        // muito bonito (1.16+)
                v["fancyGraphics"] = "true";
                v["clouds"] = "true";
                v["particles"] = "0";           // todas
                v["enableVsync"] = "true";
                v["maxFps"] = "260";
                v["entityDistanceScaling"] = "1.0";
                v["biomeBlendRadius"] = "2";
                v["ao"] = "true";
                v["smoothLighting"] = "2";
                v["entityShadows"] = "true";
                v["mipmapLevels"] = "4";
            }
            else // equilibrado
            {
                v["renderDistance"] = "8";
                v["simulationDistance"] = "6";
                v["graphicsMode"] = "1";        // bonito (1.16+)
                v["fancyGraphics"] = "true";
                v["clouds"] = "true";
                v["particles"] = "1";           // poucas
                v["enableVsync"] = "false";
                v["maxFps"] = "120";
                v["entityDistanceScaling"] = "0.75";
                v["biomeBlendRadius"] = "1";
                v["ao"] = "true";
                v["smoothLighting"] = "1";
                v["entityShadows"] = "true";
                v["mipmapLevels"] = "2";
            }
            return v;
        }

        public static void AplicarPerfil(string pastaInstancia, string perfil)
        {
            Dictionary<string, string> opcoes = LerOpcoes(pastaInstancia);
            foreach (KeyValuePair<string, string> par in ValoresDoPerfil(perfil))
                opcoes[par.Key] = par.Value;
            GravarOpcoes(pastaInstancia, opcoes);
        }

        // Ajuste fino, um por um, por cima do que já está no options.txt.
        public static void AplicarValores(string pastaInstancia,
            Dictionary<string, string> valores)
        {
            Dictionary<string, string> opcoes = LerOpcoes(pastaInstancia);
            foreach (KeyValuePair<string, string> par in valores)
                opcoes[par.Key] = par.Value;
            GravarOpcoes(pastaInstancia, opcoes);
        }
    }

    // ---------- skin do personagem ----------
    // Conta Microsoft: a imagem oficial que a Mojang devolve no login.
    // Teste offline: se o nome digitado for de um jogador de verdade,
    // buscamos a skin pública dele nos endereços oficiais da Mojang
    // (api.mojang.com + sessionserver.mojang.com + textures.minecraft.net),
    // sem contornar login nenhum e sem site estranho. Se o nome não
    // existir, quem chama explica em português e fica o personagem nosso.
    static class Skin
    {
        public static bool NomeValido(string nome)
        {
            if (string.IsNullOrEmpty(nome) || nome.Length < 3 || nome.Length > 16)
                return false;
            foreach (char c in nome)
                if (!((c >= 'a' && c <= 'z') || (c >= 'A' && c <= 'Z') ||
                      (c >= '0' && c <= '9') || c == '_'))
                    return false;
            return true;
        }

        // Devolve o endereço oficial da imagem da skin, ou null se o nome
        // não for de um jogador de verdade.
        public static string UrlPeloNome(string nome)
        {
            string uuid = null;
            string[] enderecos = new string[] {
                "https://api.mojang.com/users/profiles/minecraft/" + nome,
                "https://api.minecraftservices.com/minecraft/profile/lookup/name/" + nome
            };
            foreach (string endereco in enderecos)
            {
                try
                {
                    Dictionary<string, object> perfil =
                        J.Ler(Rede.BaixarTextoComPrazo(endereco, 8000));
                    uuid = J.Txt(perfil, "id");
                    if (!string.IsNullOrEmpty(uuid)) break;
                }
                catch { }
            }
            if (string.IsNullOrEmpty(uuid)) return null;
            Dictionary<string, object> sessao = J.Ler(Rede.BaixarTextoComPrazo(
                "https://sessionserver.mojang.com/session/minecraft/profile/" + uuid, 8000));
            foreach (object item in J.Lista(J.Pegar(sessao, "properties")))
            {
                Dictionary<string, object> prop = J.Obj(item);
                if (J.Txt(prop, "name") != "textures") continue;
                string valor = J.Txt(prop, "value");
                if (string.IsNullOrEmpty(valor)) continue;
                string json = Encoding.UTF8.GetString(Convert.FromBase64String(valor));
                Dictionary<string, object> dados = J.Ler(json);
                Dictionary<string, object> texturas = J.Obj(J.Pegar(dados, "textures"));
                Dictionary<string, object> skin = J.Obj(J.Pegar(texturas, "SKIN"));
                string url = J.Txt(skin, "url");
                Uri uri;
                if (!string.IsNullOrEmpty(url) &&
                    Uri.TryCreate(url, UriKind.Absolute, out uri) &&
                    string.Equals(uri.Host, "textures.minecraft.net",
                        StringComparison.OrdinalIgnoreCase))
                    return url.Replace("http://", "https://");
            }
            return null;
        }

        // Monta o personagem de frente a partir da imagem da skin
        // (64x64 nova ou 64x32 antiga): cabeça, tronco, braços e pernas
        // com as camadas de roupa por cima, em blocos bem nítidos.
        public static Bitmap MontarPersonagem(Bitmap skin)
        {
            int escala = 6;
            Bitmap desenho = new Bitmap(16 * escala, 32 * escala);
            using (Graphics g = Graphics.FromImage(desenho))
            {
                g.InterpolationMode = System.Drawing.Drawing2D.InterpolationMode.NearestNeighbor;
                g.PixelOffsetMode = System.Drawing.Drawing2D.PixelOffsetMode.Half;
                bool nova = skin.Height >= 64;
                // pernas (direita do personagem fica à esquerda na tela)
                Parte(g, skin, escala, 4, 20, 4, 12, 4, 20);          // perna direita
                if (nova) Parte(g, skin, escala, 4, 36, 4, 12, 4, 20); // calça direita
                if (nova)
                {
                    Parte(g, skin, escala, 20, 52, 4, 12, 8, 20);      // perna esquerda
                    Parte(g, skin, escala, 4, 52, 4, 12, 8, 20);       // calça esquerda
                }
                else
                {
                    Parte(g, skin, escala, 4, 20, 4, 12, 8, 20);
                }
                // tronco
                Parte(g, skin, escala, 20, 20, 8, 12, 4, 8);
                if (nova) Parte(g, skin, escala, 20, 36, 8, 12, 4, 8); // jaqueta
                // braços
                Parte(g, skin, escala, 44, 20, 4, 12, 0, 8);           // braço direito
                if (nova) Parte(g, skin, escala, 44, 36, 4, 12, 0, 8);  // manga direita
                if (nova)
                {
                    Parte(g, skin, escala, 36, 52, 4, 12, 12, 8);      // braço esquerdo
                    Parte(g, skin, escala, 52, 52, 4, 12, 12, 8);      // manga esquerda
                }
                else
                {
                    Parte(g, skin, escala, 44, 20, 4, 12, 12, 8);
                }
                // cabeça e chapéu/cabelo por cima
                Parte(g, skin, escala, 8, 8, 8, 8, 4, 0);
                Parte(g, skin, escala, 40, 8, 8, 8, 4, 0);
            }
            return desenho;
        }

        static void Parte(Graphics g, Bitmap skin, int escala,
            int origemX, int origemY, int largura, int altura,
            int destinoX, int destinoY)
        {
            if (origemX + largura > skin.Width || origemY + altura > skin.Height) return;
            g.DrawImage(skin,
                new Rectangle(destinoX * escala, destinoY * escala,
                    largura * escala, altura * escala),
                new Rectangle(origemX, origemY, largura, altura),
                GraphicsUnit.Pixel);
        }
    }

    static class Modrinth
    {
        public class Resultado
        {
            public string Slug, Titulo, Descricao, Tipo, Autor, Categorias, IconeUrl, Corpo;
            public long Downloads, Seguidores;
            public override string ToString()
            {
                string desc = Descricao == null ? "" : Descricao;
                return Titulo + "  -  " +
                    (desc.Length > 72 ? desc.Substring(0, 72) + "..." : desc);
            }
        }
        public class VersaoProjeto
        {
            public string Id, Numero, Arquivo, Url, Sha1;
            public long Tamanho;
            public ArrayList Dependencias = new ArrayList();
        }
        public class ItemInstalado
        {
            public string Slug, Titulo, Tipo, Arquivo, VersaoId, NumeroVersao;
        }

        public static List<Resultado> Buscar(string texto, string tipo, string versaoMc, string loader)
        {
            return Buscar(texto, tipo, versaoMc, loader, null, "relevance");
        }
        public static List<Resultado> Buscar(string texto, string tipo, string versaoMc,
            string loader, string categoria, string ordem)
        {
            string carregador = loader == "fabric" || loader == "quilt" || loader == "forge" ||
                loader == "neoforge" ? loader : null;
            string facets = "[[\"project_type:" + tipo + "\"],[\"versions:" + versaoMc + "\"]" +
                (tipo == "mod" && carregador != null ? ",[\"categories:" + carregador + "\"]" : "") +
                (!string.IsNullOrEmpty(categoria) && categoria != carregador
                    ? ",[\"categories:" + categoria + "\"]" : "") + "]";
            if (ordem != "downloads" && ordem != "follows" && ordem != "newest" &&
                ordem != "updated") ordem = "relevance";
            string url = "https://api.modrinth.com/v2/search?limit=40&index=" + ordem +
                "&query=" + Uri.EscapeDataString(texto ?? "") +
                "&facets=" + Uri.EscapeDataString(facets);
            Dictionary<string, object> resp = J.Ler(Rede.BaixarTexto(url));
            List<Resultado> lista = new List<Resultado>();
            foreach (object item in J.Lista(J.Pegar(resp, "hits")))
            {
                Dictionary<string, object> h = J.Obj(item);
                Resultado r = new Resultado {
                    Slug = J.Txt(h, "slug") ?? J.Txt(h, "project_id"),
                    Titulo = J.Txt(h, "title") ?? "?",
                    Descricao = J.Txt(h, "description") ?? "",
                    Autor = J.Txt(h, "author") ?? "",
                    Tipo = tipo
                };
                long.TryParse((J.Pegar(h, "downloads") ?? "0").ToString(), out r.Downloads);
                long.TryParse((J.Pegar(h, "follows") ?? "0").ToString(), out r.Seguidores);
                List<string> cats = new List<string>();
                foreach (object c in J.Lista(J.Pegar(h, "categories")))
                    if (c != null && c.ToString() != carregador) cats.Add(TraduzirCategoria(c.ToString()));
                r.Categorias = string.Join(", ", cats.ToArray());
                lista.Add(r);
            }
            return lista;
        }

        public static string TraduzirCategoria(string c)
        {
            switch (c)
            {
                case "optimization": return "otimização/FPS";
                case "utility": return "utilidade";
                case "adventure": return "aventura";
                case "magic": return "magia";
                case "technology": return "tecnologia";
                case "food": return "comida";
                case "decoration": return "decoração";
                case "economy": return "economia";
                case "equipment": return "equipamento";
                case "game-mechanics": return "mecânicas";
                case "library": return "biblioteca";
                case "management": return "gerenciamento";
                case "minigame": return "minijogo";
                case "mobs": return "bichos";
                case "social": return "social";
                case "storage": return "armazenamento";
                case "transportation": return "transporte";
                case "worldgen": return "mundo novo";
                case "realistic": return "realista";
                case "cartoon": return "desenho";
                case "vanilla-like": return "estilo original";
                case "pbr": return "brilho realista";
                case "atmosphere": return "clima";
                default: return c;
            }
        }

        // Detalhes do projeto: foto (icone), descricao completa e numeros.
        // A foto so entra se for PNG/JPG (o Windows 7 nao abre WebP).
        public static Resultado Detalhes(string slug, string tipo)
        {
            string url = "https://api.modrinth.com/v2/project/" + Uri.EscapeDataString(slug);
            Dictionary<string, object> h = J.Ler(Rede.BaixarTexto(url));
            Resultado r = new Resultado {
                Slug = J.Txt(h, "slug") ?? slug,
                Titulo = J.Txt(h, "title") ?? slug,
                Descricao = J.Txt(h, "description") ?? "",
                Tipo = tipo,
                IconeUrl = J.Txt(h, "raw_icon_url") ?? J.Txt(h, "icon_url")
            };
            long.TryParse((J.Pegar(h, "downloads") ?? "0").ToString(), out r.Downloads);
            long.TryParse((J.Pegar(h, "followers") ?? "0").ToString(), out r.Seguidores);
            List<string> cats = new List<string>();
            foreach (object c in J.Lista(J.Pegar(h, "categories")))
                if (c != null) cats.Add(TraduzirCategoria(c.ToString()));
            r.Categorias = string.Join(", ", cats.ToArray());
            string corpo = J.Txt(h, "body") ?? "";
            // Limpa o markdown mais comum, sem tentar ser um navegador.
            corpo = corpo.Replace("#", "").Replace("*", "").Replace("`", "");
            if (corpo.Length > 2600) corpo = corpo.Substring(0, 2600) + "...";
            r.Corpo = corpo.Trim();
            if (r.IconeUrl != null &&
                !(r.IconeUrl.EndsWith(".png", StringComparison.OrdinalIgnoreCase) ||
                  r.IconeUrl.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase) ||
                  r.IconeUrl.EndsWith(".jpeg", StringComparison.OrdinalIgnoreCase)))
                r.IconeUrl = null;
            return r;
        }

        // A versao certa do projeto para esta versao do jogo e carregador.
        public static VersaoProjeto VersaoCerta(string slug, string tipo,
            string versaoMc, string loader)
        {
            string url = "https://api.modrinth.com/v2/project/" + Uri.EscapeDataString(slug) +
                "/version?game_versions=" + Uri.EscapeDataString("[\"" + versaoMc + "\"]") +
                (tipo == "mod" && loader != null && loader != "vanilla" && loader != "optifine"
                    ? "&loaders=" + Uri.EscapeDataString("[\"" + loader + "\"]") : "");
            ArrayList versoes = J.Lista(J.Ser.DeserializeObject(Rede.BaixarTexto(url)));
            if (versoes.Count == 0)
                throw new Exception("não achei " + slug + " para o Minecraft " + versaoMc +
                    (tipo == "mod" ? " com " + loader : "") + ".");
            Dictionary<string, object> escolhida = null;
            foreach (object item in versoes)
            {
                Dictionary<string, object> v = J.Obj(item);
                if (J.Txt(v, "version_type") == "release") { escolhida = v; break; }
                if (escolhida == null) escolhida = v;
            }
            VersaoProjeto vp = new VersaoProjeto {
                Id = J.Txt(escolhida, "id"),
                Numero = J.Txt(escolhida, "version_number") ?? "",
                Dependencias = J.Lista(J.Pegar(escolhida, "dependencies"))
            };
            foreach (object fObj in J.Lista(J.Pegar(escolhida, "files")))
            {
                Dictionary<string, object> f = J.Obj(fObj);
                object principal = J.Pegar(f, "primary");
                bool ePrincipal = principal != null &&
                    principal.ToString().ToLowerInvariant() == "true";
                if (vp.Arquivo == null || ePrincipal)
                {
                    vp.Arquivo = J.Txt(f, "filename");
                    vp.Url = J.Txt(f, "url");
                    long.TryParse((J.Pegar(f, "size") ?? "0").ToString(), out vp.Tamanho);
                    vp.Sha1 = J.Txt(J.Obj(J.Pegar(f, "hashes")), "sha1");
                    if (ePrincipal) break;
                }
            }
            if (vp.Arquivo == null)
                throw new Exception(slug + " não tem arquivo para baixar.");
            return vp;
        }

        // ---------- registro do que a loja instalou (para atualizar depois) ----------
        static string CaminhoRegistro(string pastaInstancia)
        {
            return Path.Combine(pastaInstancia, "zimplay-loja.json");
        }
        public static List<ItemInstalado> LerRegistro(string pastaInstancia)
        {
            List<ItemInstalado> itens = new List<ItemInstalado>();
            try
            {
                string caminho = CaminhoRegistro(pastaInstancia);
                if (!File.Exists(caminho)) return itens;
                foreach (object o in J.Lista(J.Ser.DeserializeObject(
                    File.ReadAllText(caminho, Encoding.UTF8))))
                {
                    Dictionary<string, object> d = J.Obj(o);
                    itens.Add(new ItemInstalado {
                        Slug = J.Txt(d, "slug"), Titulo = J.Txt(d, "titulo"),
                        Tipo = J.Txt(d, "tipo"), Arquivo = J.Txt(d, "arquivo"),
                        VersaoId = J.Txt(d, "versaoId"),
                        NumeroVersao = J.Txt(d, "numeroVersao")
                    });
                }
            }
            catch { }
            return itens;
        }
        static void GravarRegistro(string pastaInstancia, List<ItemInstalado> itens)
        {
            try
            {
                List<Dictionary<string, object>> dados = new List<Dictionary<string, object>>();
                foreach (ItemInstalado i in itens)
                {
                    Dictionary<string, object> d = new Dictionary<string, object>();
                    d["slug"] = i.Slug; d["titulo"] = i.Titulo; d["tipo"] = i.Tipo;
                    d["arquivo"] = i.Arquivo; d["versaoId"] = i.VersaoId;
                    d["numeroVersao"] = i.NumeroVersao;
                    dados.Add(d);
                }
                Directory.CreateDirectory(pastaInstancia);
                File.WriteAllText(CaminhoRegistro(pastaInstancia),
                    J.Ser.Serialize(dados), Encoding.UTF8);
            }
            catch { }
        }
        static void Registrar(string pastaDestino, ItemInstalado novo)
        {
            string pastaInstancia = Path.GetDirectoryName(pastaDestino);
            if (string.IsNullOrEmpty(pastaInstancia)) return;
            List<ItemInstalado> itens = LerRegistro(pastaInstancia);
            itens.RemoveAll(delegate(ItemInstalado i) {
                return string.Equals(i.Slug, novo.Slug, StringComparison.OrdinalIgnoreCase) &&
                       i.Tipo == novo.Tipo;
            });
            itens.Add(novo);
            GravarRegistro(pastaInstancia, itens);
        }
        public static void DefinirTitulo(string pastaInstancia, string slug, string titulo)
        {
            List<ItemInstalado> itens = LerRegistro(pastaInstancia);
            bool mudou = false;
            foreach (ItemInstalado i in itens)
                if (string.Equals(i.Slug, slug, StringComparison.OrdinalIgnoreCase))
                { i.Titulo = titulo; mudou = true; }
            if (mudou) GravarRegistro(pastaInstancia, itens);
        }
        public static ItemInstalado JaTem(string pastaInstancia, string slug)
        {
            foreach (ItemInstalado i in LerRegistro(pastaInstancia))
                if (string.Equals(i.Slug, slug, StringComparison.OrdinalIgnoreCase))
                    return i;
            return null;
        }
        public static string PastaDoTipo(string pastaInstancia, string tipo)
        {
            return Path.Combine(pastaInstancia,
                tipo == "mod" ? "mods" :
                tipo == "resourcepack" ? "resourcepacks" :
                tipo == "datapack" ? "datapacks" : "shaderpacks");
        }

        // Atualiza tudo que a loja instalou nesta instancia. Devolve um
        // resumo em portugues. Arquivo antigo sai, mundos nao sao tocados.
        public static string AtualizarInstalados(string pastaInstancia, string versaoMc,
            string loader, Action<string, int> avisar)
        {
            List<ItemInstalado> itens = LerRegistro(pastaInstancia);
            if (itens.Count == 0)
                return "Nada instalado pela loja ainda nesta instância. " +
                       "Instale um mod, textura ou shader e ele entra na lista para atualizar.";
            int atualizados = 0, emDia = 0;
            List<string> nomes = new List<string>();
            foreach (ItemInstalado item in itens)
            {
                string pasta = PastaDoTipo(pastaInstancia, item.Tipo);
                avisar("Conferindo " + (item.Titulo ?? item.Slug) + "...", 30);
                VersaoProjeto nova = VersaoCerta(item.Slug, item.Tipo, versaoMc, loader);
                string arquivoAtual = Path.Combine(pasta, item.Arquivo ?? "");
                if (nova.Id == item.VersaoId && File.Exists(arquivoAtual))
                {
                    emDia++;
                    continue;
                }
                string arquivoAntigo = item.Arquivo;
                Instalar(item.Slug, item.Tipo, versaoMc, pasta, avisar, loader);
                if (!string.IsNullOrEmpty(arquivoAntigo) &&
                    !string.Equals(arquivoAntigo, nova.Arquivo,
                        StringComparison.OrdinalIgnoreCase))
                {
                    try { File.Delete(Path.Combine(pasta, arquivoAntigo)); } catch { }
                }
                atualizados++;
                nomes.Add((item.Titulo ?? item.Slug) + " " + nova.Numero);
            }
            if (atualizados == 0)
                return "Tudo em dia! " + emDia + " item(ns) da loja já estão na versão mais nova " +
                       "para o Minecraft " + versaoMc + ".";
            return "Atualizei " + atualizados + " item(ns): " +
                   string.Join(", ", nomes.ToArray()) +
                   (emDia > 0 ? ". Outros " + emDia + " já estavam em dia." : ".");
        }

        // Instala a versao certa do projeto e as dependencias obrigatorias.
        // Devolve o nome do arquivo e o tamanho, para avisar o peso.
        public static string Instalar(string slug, string tipo, string versaoMc,
            string pastaDestino, Action<string, int> avisar)
        {
            return Instalar(slug, tipo, versaoMc, pastaDestino, avisar, "fabric");
        }
        public static string Instalar(string slug, string tipo, string versaoMc,
            string pastaDestino, Action<string, int> avisar, string loader)
        {
            HashSet<string> feitos = new HashSet<string>();
            return InstalarInterno(slug, tipo, versaoMc, pastaDestino, avisar, feitos, loader);
        }
        static string InstalarInterno(string slug, string tipo, string versaoMc,
            string pastaDestino, Action<string, int> avisar, HashSet<string> feitos, string loader)
        {
            if (!feitos.Add(slug)) return "";
            VersaoProjeto vp = VersaoCerta(slug, tipo, versaoMc, loader);
            // dependencias obrigatorias primeiro
            foreach (object depObj in vp.Dependencias)
            {
                Dictionary<string, object> dep = J.Obj(depObj);
                if (J.Txt(dep, "dependency_type") != "required") continue;
                string depId = J.Txt(dep, "project_id");
                if (depId != null)
                {
                    try { InstalarInterno(depId, tipo, versaoMc, pastaDestino, avisar, feitos, loader); }
                    catch { /* dependencia opcional na pratica: segue sem travar */ }
                }
            }
            Directory.CreateDirectory(pastaDestino);
            string destino = Path.Combine(pastaDestino, vp.Arquivo);
            avisar("Baixando " + vp.Arquivo + " (" + Arquivos.TamanhoBonito(vp.Tamanho) +
                ", " + Peso(vp.Tamanho) + ") do Modrinth...", 60);
            if (!File.Exists(destino) || (vp.Sha1 != null && Rede.Sha1(destino) != vp.Sha1))
            {
                string tmp = destino + ".baixando";
                Rede.BaixarArquivo(vp.Url, tmp);
                if (vp.Sha1 != null && Rede.Sha1(tmp) != vp.Sha1)
                {
                    File.Delete(tmp);
                    throw new Exception(vp.Arquivo + " veio quebrado no download. Tente de novo.");
                }
                if (File.Exists(destino)) File.Delete(destino);
                File.Move(tmp, destino);
            }
            Registrar(pastaDestino, new ItemInstalado {
                Slug = slug, Titulo = slug, Tipo = tipo, Arquivo = vp.Arquivo,
                VersaoId = vp.Id, NumeroVersao = vp.Numero
            });
            return vp.Arquivo + " (" + Arquivos.TamanhoBonito(vp.Tamanho) + ", " +
                   Peso(vp.Tamanho) + ")";
        }
        public static string Peso(long bytes)
        {
            if (bytes < 2 * 1024 * 1024) return "leve";
            if (bytes < 15 * 1024 * 1024) return "médio";
            return "pesado, pode cair o FPS";
        }
        public static string NumeroBonito(long n)
        {
            if (n >= 1000000) return (n / 1000000.0).ToString("0.0").Replace(".", ",") + " milhões";
            if (n >= 1000) return (n / 1000.0).ToString("0.0").Replace(".", ",") + " mil";
            return n.ToString();
        }
    }

    // ---------- atualizacao do proprio ZIM Play ----------
    // Detecta sozinho ao abrir, mas NUNCA baixa sozinho: a pessoa le o que
    // chegou e aperta Atualizar. Fonte unica: o GitHub oficial do projeto.
    class InfoAtualizacao
    {
        public string Versao;
        public string UrlArquivo;
        public string UrlB64;
        public string Sha256;
        public string Novidades;
    }

    static class Atualizador
    {
        const string UrlVersao = "https://raw.githubusercontent.com/joprozim/ZIM-Play/main/versao.json";
        const string UrlNovidades = "https://raw.githubusercontent.com/joprozim/ZIM-Play/main/NOVIDADES.md";

        // Compara 5.0.0 com 4.0.9 do jeito certo (numero por numero).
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
            info.UrlB64 = J.Txt(dados, "arquivo_b64_url");
            info.Sha256 = J.Txt(dados, "sha256");
            if (string.IsNullOrEmpty(info.Versao) || string.IsNullOrEmpty(info.UrlArquivo))
                throw new Exception("O registro de versão do GitHub veio incompleto.");
            if (CompararVersoes(info.Versao, Program.VersaoLauncher) <= 0)
                return null;
            ValidarUrlOficial(info.UrlArquivo);
            if (!string.IsNullOrEmpty(info.UrlB64)) ValidarUrlOficial(info.UrlB64);
            info.Novidades = LerNovidadesDaVersao(info.Versao);
            return info;
        }

        static void ValidarUrlOficial(string url)
        {
            Uri uri;
            bool ok = Uri.TryCreate(url, UriKind.Absolute, out uri) &&
                uri.Scheme == "https" &&
                (uri.AbsolutePath.EndsWith("/ZIMPlay.exe", StringComparison.OrdinalIgnoreCase) ||
                 uri.AbsolutePath.EndsWith("/ZIMPlay.exe.b64", StringComparison.OrdinalIgnoreCase)) &&
                ((string.Equals(uri.Host, "github.com", StringComparison.OrdinalIgnoreCase) &&
                  uri.AbsolutePath.StartsWith("/joprozim/ZIM-Play/releases/download/",
                      StringComparison.OrdinalIgnoreCase)) ||
                 (string.Equals(uri.Host, "raw.githubusercontent.com", StringComparison.OrdinalIgnoreCase) &&
                  uri.AbsolutePath.StartsWith("/joprozim/ZIM-Play/",
                      StringComparison.OrdinalIgnoreCase)));
            if (!ok)
                throw new Exception("O endereço da atualização não é o oficial do ZIM Play. Não baixei nada.");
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
            return "Está versão ainda não tem a explicação escrita no NOVIDADES.md.\n" +
                   "Por segurança, só atualize se você confia e quer mesmo.";
        }

        // Limpeza depois de atualizar: a versao nova, ao abrir, apaga a
        // antiga que ficou ao lado (ZIMPlay-antigo.exe) e temporarios de
        // download, deixando um ZIMPlay.exe so. Se a antiga ainda estiver
        // fechando (arquivo em uso), tenta de novo por ate ~1 minuto em
        // segundo plano; se mesmo assim nao der, a proxima abertura limpa.
        // Mundos, contas e ajustes ficam em ZIMPlay-dados e nao sao tocados.
        public static void LimparRestos()
        {
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    string atual = Application.ExecutablePath;
                    string pasta = Path.GetDirectoryName(atual);
                    for (int tentativa = 0; tentativa < 30; tentativa++)
                    {
                        bool sobrou = false;
                        foreach (string resto in Directory.GetFiles(pasta, "ZIMPlay-antigo*.exe"))
                        {
                            if (string.Equals(resto, atual, StringComparison.OrdinalIgnoreCase))
                                continue; // nunca apagar o programa que esta rodando
                            try { File.Delete(resto); }
                            catch { sobrou = true; } // ainda em uso: tenta de novo
                        }
                        string temporario = Path.Combine(pasta, "ZIMPlay-novo.exe.baixando");
                        if (File.Exists(temporario) &&
                            (DateTime.Now - File.GetLastWriteTime(temporario)).TotalMinutes > 2)
                        {
                            try { File.Delete(temporario); }
                            catch { sobrou = true; }
                        }
                        if (!sobrou) return;
                        Thread.Sleep(2000);
                    }
                }
                catch { }
            });
            th.IsBackground = true;
            th.Start();
        }

        // Baixa para arquivo temporario ao lado do programa, confere e troca.
        // Mundos, contas e configuracoes ficam na pasta ZIMPlay-dados e nao
        // sao tocados. Se algo falhar, a versao atual continua funcionando.
        public static void BaixarETrocar(InfoAtualizacao info, Action<string, int> avisar)
        {
            ValidarUrlOficial(info.UrlArquivo);
            if (!string.IsNullOrEmpty(info.UrlB64)) ValidarUrlOficial(info.UrlB64);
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
                        avisar("Baixando a atualização " + info.Versao + "... " +
                               e.ProgressPercentage + "%", e.ProgressPercentage);
                    };
                    if (!string.IsNullOrEmpty(info.UrlB64))
                    {
                        // Canal que funciona sem release: o programa novo fica
                        // publicado no repositorio em texto (base64), baixa,
                        // decodifica e confere igualzinho antes de trocar.
                        string texto = wc.DownloadString(info.UrlB64);
                        File.WriteAllBytes(temporario,
                            Convert.FromBase64String(texto.Trim()));
                    }
                    else
                    {
                        wc.DownloadFile(info.UrlArquivo, temporario);
                    }
                }
                avisar("Conferindo o arquivo baixado...", 95);
                ConferirArquivoNovo(temporario, info);

                // Troca segura: o Windows deixa renomear o programa aberto.
                // Se sobrou um antigo de outra atualizacao e ele estiver em
                // uso, nao trava: guarda com numero e a limpeza apaga depois.
                if (File.Exists(reserva))
                {
                    try { File.Delete(reserva); }
                    catch
                    {
                        reserva = Path.Combine(pasta,
                            "ZIMPlay-antigo-" + DateTime.Now.Ticks + ".exe");
                    }
                }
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
                avisar("Atualização pronta. Abrindo a versão " + info.Versao +
                       " e fechando esta antiga...", 100);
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
                throw new Exception("O arquivo baixado veio pequeno demais. Não troquei nada.");
            using (FileStream fs = File.OpenRead(caminho))
            {
                if (fs.ReadByte() != 'M' || fs.ReadByte() != 'Z')
                    throw new Exception("O arquivo baixado não é um programa do Windows. Não troquei nada.");
            }
            if (!string.IsNullOrEmpty(info.Sha256) &&
                !string.Equals(Rede.Sha256(caminho), info.Sha256.Trim(),
                    StringComparison.OrdinalIgnoreCase))
                throw new Exception("A conferência do arquivo não bateu. Não troquei nada.");
            string versaoArquivo = FileVersionInfo.GetVersionInfo(caminho).FileVersion;
            if (string.IsNullOrEmpty(versaoArquivo) ||
                CompararVersoes(versaoArquivo, info.Versao) != 0)
                throw new Exception("O programa baixado diz ser a versão " +
                    (versaoArquivo ?? "?") + ", não a " + info.Versao + ". Não troquei nada.");
        }
    }

    // ---------- pecas visuais do ZIM Play (desenhadas, sem imagens pesadas) ----------
    // A logozinha do ZIM Play: icone embutido no programa, o mesmo do
    // arquivo, da barra de tarefas, do atalho e da janela.
    static class IconeZim
    {
        static Icon guardado;
        public static Icon Obter()
        {
            if (guardado != null) return guardado;
            try
            {
                Stream fluxo = Assembly.GetExecutingAssembly()
                    .GetManifestResourceStream("zimplay.ico");
                if (fluxo != null) guardado = new Icon(fluxo);
            }
            catch { }
            return guardado;
        }
    }

    static class Tema
    {
        public static Color Verde = Color.FromArgb(46, 230, 168);
        public static Color VerdeEscuro = Color.FromArgb(16, 185, 129);
        public static Color Fundo = Color.FromArgb(8, 15, 28);
        public static Color Barra = Color.FromArgb(10, 20, 36);
        public static Color Cartao = Color.FromArgb(17, 30, 50);
        public static Color CartaoClaro = Color.FromArgb(23, 40, 66);
        public static Color Borda = Color.FromArgb(38, 64, 96);
        public static Color TextoFraco = Color.FromArgb(159, 179, 200);
        public static Color Campo = Color.FromArgb(11, 22, 40);
        public static Color Texto = Color.White;
        public static bool Claro = false;
        // Temas: escuro verde (padrao), escuro azul, escuro roxo e claro.
        // Vale ao abrir o ZIM Play; trocar pede para reabrir, sem quebrar nada.
        public static void Aplicar(string nome)
        {
            Claro = nome == "claro";
            if (nome == "escuro-azul")
            {
                Verde = Color.FromArgb(56, 189, 248); VerdeEscuro = Color.FromArgb(2, 132, 199);
                Fundo = Color.FromArgb(6, 14, 30); Barra = Color.FromArgb(8, 18, 38);
                Cartao = Color.FromArgb(14, 30, 56); CartaoClaro = Color.FromArgb(20, 42, 74);
                Borda = Color.FromArgb(34, 74, 120); Campo = Color.FromArgb(9, 22, 44);
                TextoFraco = Color.FromArgb(155, 190, 220); Texto = Color.White;
            }
            else if (nome == "escuro-roxo")
            {
                Verde = Color.FromArgb(192, 132, 252); VerdeEscuro = Color.FromArgb(147, 51, 234);
                Fundo = Color.FromArgb(18, 10, 32); Barra = Color.FromArgb(24, 14, 42);
                Cartao = Color.FromArgb(34, 22, 58); CartaoClaro = Color.FromArgb(46, 30, 78);
                Borda = Color.FromArgb(88, 58, 140); Campo = Color.FromArgb(26, 16, 46);
                TextoFraco = Color.FromArgb(200, 180, 230); Texto = Color.White;
            }
            else if (nome == "claro")
            {
                Verde = Color.FromArgb(5, 150, 105); VerdeEscuro = Color.FromArgb(4, 120, 87);
                Fundo = Color.FromArgb(238, 245, 240); Barra = Color.FromArgb(220, 236, 228);
                Cartao = Color.FromArgb(255, 255, 255); CartaoClaro = Color.FromArgb(240, 248, 243);
                Borda = Color.FromArgb(170, 200, 185); Campo = Color.FromArgb(248, 251, 249);
                TextoFraco = Color.FromArgb(80, 100, 92); Texto = Color.FromArgb(18, 34, 28);
            }
            else
            {
                Verde = Color.FromArgb(46, 230, 168); VerdeEscuro = Color.FromArgb(16, 185, 129);
                Fundo = Color.FromArgb(8, 15, 28); Barra = Color.FromArgb(10, 20, 36);
                Cartao = Color.FromArgb(17, 30, 50); CartaoClaro = Color.FromArgb(23, 40, 66);
                Borda = Color.FromArgb(38, 64, 96); Campo = Color.FromArgb(11, 22, 40);
                TextoFraco = Color.FromArgb(159, 179, 200); Texto = Color.White;
            }
        }
    }

    static class Desenho
    {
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

    // Fundo da tela inicial: ceu em degrade, estrelas, montanhas de blocos
    // e brilho verde. Se o usuario escolher papel de fundo, a foto entra
    // escurecida atras dos cartoes.
    class PainelFundo : Panel
    {
        public PainelFundo() { DoubleBuffered = true; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle r = ClientRectangle;
            if (BackgroundImage != null)
            {
                g.DrawImage(BackgroundImage, r);
                using (SolidBrush escuro = new SolidBrush(Color.FromArgb(185, 6, 12, 24)))
                    g.FillRectangle(escuro, r);
            }
            else
            {
                using (LinearGradientBrush ceu = new LinearGradientBrush(r,
                    Color.FromArgb(13, 34, 66), Color.FromArgb(5, 10, 22), 90f))
                    g.FillRectangle(ceu, r);
                // brilho de aurora verde-azulada no céu (arte nossa)
                using (SolidBrush aurora = new SolidBrush(Color.FromArgb(26, 46, 230, 168)))
                    g.FillEllipse(aurora, -140, -120, r.Width * 2 / 3, 300);
                using (SolidBrush aurora2 = new SolidBrush(Color.FromArgb(20, 56, 150, 255)))
                    g.FillEllipse(aurora2, r.Width / 3, -160, r.Width * 2 / 3, 320);
                // estrelas (posicoes fixas, sem custo)
                Random rnd = new Random(42);
                using (SolidBrush estrela = new SolidBrush(Color.FromArgb(140, 210, 240, 255)))
                    for (int i = 0; i < 90; i++)
                    {
                        int x = rnd.Next(Math.Max(1, r.Width));
                        int y = rnd.Next(Math.Max(1, r.Height * 2 / 3));
                        int t = rnd.Next(1, 3);
                        g.FillRectangle(estrela, x, y, t, t);
                    }
                // lua com halo
                using (SolidBrush halo = new SolidBrush(Color.FromArgb(34, 200, 230, 255)))
                    g.FillEllipse(halo, r.Width - 214, 22, 102, 102);
                using (SolidBrush lua = new SolidBrush(Color.FromArgb(220, 235, 245, 255)))
                    g.FillEllipse(lua, r.Width - 190, 46, 54, 54);
                using (SolidBrush sombraLua = new SolidBrush(Color.FromArgb(120, 16, 34, 62)))
                    g.FillEllipse(sombraLua, r.Width - 205, 38, 48, 48);
                // montanhas de blocos (clima de jogo de blocos, arte nossa)
                DesenharMontanha(g, r, r.Height - 150, Color.FromArgb(13, 42, 56), 26);
                DesenharMontanha(g, r, r.Height - 92, Color.FromArgb(9, 34, 40), 38);
                using (SolidBrush chao = new SolidBrush(Color.FromArgb(7, 24, 30)))
                    g.FillRectangle(chao, 0, r.Height - 46, r.Width, 46);
                using (SolidBrush grama = new SolidBrush(Color.FromArgb(70, 46, 230, 168)))
                    g.FillRectangle(grama, 0, r.Height - 46, r.Width, 3);
                // chão em blocos, clima de jogo de blocos
                using (Pen grade = new Pen(Color.FromArgb(26, 120, 200, 180), 1f))
                    for (int x = 0; x < r.Width; x += 46)
                        g.DrawLine(grade, x, r.Height - 46, x, r.Height);
            }
        }
        void DesenharMontanha(Graphics g, Rectangle r, int baseY, Color cor, int passo)
        {
            using (SolidBrush b = new SolidBrush(cor))
            {
                int[] alturas = new int[] { 0, 34, 62, 40, 86, 58, 110, 72, 44, 92, 64, 30, 78, 50, 96, 60, 36, 70, 46, 84, 54, 28, 66, 42, 0 };
                for (int i = 0; i < alturas.Length; i++)
                {
                    int x = i * passo * 2 - 20;
                    int h = alturas[i];
                    g.FillRectangle(b, x, baseY - h, passo * 2, h + 160);
                }
            }
        }
    }

    class TextoZim : Label
    {
        public TextoZim()
        {
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
            BackColor = Color.Transparent;
        }
    }

    class PainelCartao : Panel
    {
        public PainelCartao() { DoubleBuffered = true; BackColor = Tema.Cartao; }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle sombraR = new Rectangle(3, 6, Width - 3, Height - 6);
            using (GraphicsPath sombra = Desenho.Arredondado(sombraR, 16))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(80, 0, 0, 0)))
                g.FillPath(sb, sombra);
            Rectangle r = new Rectangle(1, 1, Width - 3, Height - 3);
            using (GraphicsPath caminho = Desenho.Arredondado(r, 16))
            {
                using (LinearGradientBrush fundoCartao = new LinearGradientBrush(r,
                    Color.FromArgb(28, 50, 82), Tema.Cartao, 90f))
                    g.FillPath(fundoCartao, caminho);
                using (Pen borda = new Pen(Color.FromArgb(52, 88, 128), 1f))
                    g.DrawPath(borda, caminho);
                // faixa de cor no topo do cartão
                using (LinearGradientBrush faixa = new LinearGradientBrush(
                    new Rectangle(18, 1, Math.Max(10, Width - 36), 3),
                    Tema.Verde, Color.FromArgb(56, 150, 255), 0f))
                    g.FillRectangle(faixa, 18, 1, Math.Max(10, Width - 36), 3);
            }
        }
    }

    // Botao desenhado: cantos arredondados, brilho no mouse, sombra suave.
    class BotaoZim : Button
    {
        public bool Principal;
        public bool Ativo;
        public string Simbolo = "";
        bool mouseEmCima;
        bool pressionado;
        public BotaoZim()
        {
            FlatStyle = FlatStyle.Flat;
            FlatAppearance.BorderSize = 0;
            BackColor = Color.Transparent;
            ForeColor = Color.White;
            Cursor = Cursors.Hand;
            Font = new Font("Segoe UI", 11F, FontStyle.Bold);
            SetStyle(ControlStyles.SupportsTransparentBackColor, true);
        }
        protected override void OnMouseEnter(EventArgs e) { mouseEmCima = true; Invalidate(); base.OnMouseEnter(e); }
        protected override void OnMouseLeave(EventArgs e) { mouseEmCima = false; pressionado = false; Invalidate(); base.OnMouseLeave(e); }
        protected override void OnMouseDown(MouseEventArgs e) { pressionado = true; Invalidate(); base.OnMouseDown(e); }
        protected override void OnMouseUp(MouseEventArgs e) { pressionado = false; Invalidate(); base.OnMouseUp(e); }
        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.TextRenderingHint = System.Drawing.Text.TextRenderingHint.ClearTypeGridFit;
            int desloca = pressionado ? 2 : 0;
            Rectangle r = new Rectangle(2, 2 + desloca, Width - 5, Height - 7);
            if (Principal)
            {
                // brilho verde em volta do botão principal (o JOGAR)
                using (GraphicsPath brilhoFora = Desenho.Arredondado(
                    new Rectangle(0, desloca, Width - 1, Height - 3), 15))
                using (SolidBrush bb2 = new SolidBrush(Color.FromArgb(
                    mouseEmCima ? 90 : 55, 46, 230, 168)))
                    g.FillPath(bb2, brilhoFora);
            }
            // sombra
            using (GraphicsPath sombra = Desenho.Arredondado(
                new Rectangle(r.X, r.Y + 4, r.Width, r.Height), 13))
            using (SolidBrush sb = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                g.FillPath(sb, sombra);
            using (GraphicsPath caminho = Desenho.Arredondado(r, 13))
            {
                Color topo, baixo;
                if (Principal)
                {
                    topo = mouseEmCima ? Color.FromArgb(94, 245, 196) : Tema.Verde;
                    baixo = mouseEmCima ? Color.FromArgb(24, 205, 150) : Tema.VerdeEscuro;
                }
                else if (Ativo)
                {
                    topo = Color.FromArgb(24, 84, 74);
                    baixo = Color.FromArgb(14, 58, 54);
                }
                else
                {
                    topo = mouseEmCima ? Color.FromArgb(38, 62, 96) : Color.FromArgb(27, 46, 74);
                    baixo = mouseEmCima ? Color.FromArgb(28, 48, 78) : Color.FromArgb(19, 34, 58);
                }
                using (LinearGradientBrush fundoBotao = new LinearGradientBrush(r, topo, baixo, 90f))
                    g.FillPath(fundoBotao, caminho);
                using (Pen borda = new Pen(Principal ? Color.FromArgb(140, 255, 225) :
                    (Ativo ? Tema.Verde : Tema.Borda), 1f))
                    g.DrawPath(borda, caminho);
                // brilho de cima
                Rectangle brilho = new Rectangle(r.X + 3, r.Y + 2, r.Width - 6, r.Height / 2);
                using (GraphicsPath caminhoBrilho = Desenho.Arredondado(brilho, 11))
                using (SolidBrush bb = new SolidBrush(Color.FromArgb(Principal ? 70 : 34, 255, 255, 255)))
                    g.FillPath(bb, caminhoBrilho);
            }
            Color corTexto = Principal ? Color.FromArgb(5, 38, 28) : Color.White;
            if (!string.IsNullOrEmpty(Simbolo))
            {
                int d = Math.Min(30, r.Height - 12);
                Rectangle circulo = new Rectangle(r.X + 12, r.Y + (r.Height - d) / 2, d, d);
                using (SolidBrush fundoSimbolo = new SolidBrush(
                    Ativo ? Tema.Verde : Color.FromArgb(70, 46, 230, 168)))
                    g.FillEllipse(fundoSimbolo, circulo);
                TextRenderer.DrawText(g, Simbolo,
                    new Font("Segoe UI", 12F, FontStyle.Bold), circulo,
                    Ativo ? Color.FromArgb(5, 38, 28) : Color.White,
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
                r = new Rectangle(r.X + d + 14, r.Y, r.Width - d - 14, r.Height);
            }
            TextRenderer.DrawText(g, Text, Font, r, corTexto,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter |
                TextFormatFlags.EndEllipsis);
        }
    }

    partial class Janela : Form
    {
        ComboBox comboConta, comboInstancia, comboVersao;
        TextBox nomeOffline, servidor;
        Button jogar;
        BotaoZim botaoLeve;
        bool ajustandoCaixas; // mexendo nas caixas por codigo, sem disparar troca
        ProgressBar barra;
        Label status, ram, tempoJogado;
        CheckBox fecharAoAbrir, snapshots;
        PictureBox fotoSkin;
        Label skinTexto;
        System.Collections.Generic.HashSet<string> skinsTentadas =
            new System.Collections.Generic.HashSet<string>();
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
            // Versao instalavel x portatil: se o instalador deixou a marca
            // "zimplay-instalado.txt", os dados (mundos, contas, ajustes)
            // ficam na pasta do usuario, separados do programa, e atualizar
            // ou desinstalar nao apaga nada. Na portatil (marca
            // "zimplay-portatil.txt" ou nenhuma marca), os dados ficam do
            // lado do programa: levou a pasta, levou tudo.
            bool instalado = File.Exists(
                Path.Combine(baseDir, "zimplay-instalado.txt"));
            try
            {
                if (instalado)
                {
                    // Instalavel: dados no lugar de sempre do Windows,
                    // %AppData%\ZIMPlay (mundos, contas e ajustes), igual
                    // aos outros programas. Portatil: do lado do programa.
                    string appData = Environment.GetFolderPath(
                        Environment.SpecialFolder.ApplicationData);
                    string dadosUsuario = Path.Combine(appData, "ZIMPlay");
                    if (!Directory.Exists(dadosUsuario))
                    {
                        // Migra sem apagar nada: primeiro da pasta antiga
                        // %AppData%\ZIMPlay-dados, senao da pasta do lado
                        // do programa. Copia, nao move: o antigo fica la.
                        string antigaAppData = Path.Combine(appData, "ZIMPlay-dados");
                        string origem = Directory.Exists(antigaAppData)
                            ? antigaAppData
                            : (Directory.Exists(raiz) ? raiz : null);
                        if (origem != null)
                        {
                            try { Arquivos.CopiarPasta(origem, dadosUsuario, null); }
                            catch { }
                        }
                    }
                    raiz = dadosUsuario;
                }
            }
            catch { }
            // Pasta de dados escolhida nas Configurações (vale ao reabrir)
            try
            {
                string ponteiro = Path.Combine(baseDir, "zimplay-pasta.txt");
                if (File.Exists(ponteiro))
                {
                    string escolhida = File.ReadAllText(ponteiro).Trim();
                    if (escolhida.Length > 0) raiz = escolhida;
                }
            }
            catch { }
            try { Directory.CreateDirectory(raiz); }
            catch
            {
                raiz = Path.Combine(Environment.GetFolderPath(
                    Environment.SpecialFolder.ApplicationData), "ZIMPlay");
                Directory.CreateDirectory(raiz);
            }
            caminhoConfig = Path.Combine(raiz, "zimplay.json");
            config = CarregarConfig();
            Tema.Aplicar(config.TemaNome);

            Text = "ZIM Play " + Program.VersaoLauncher;
            Icon iconeZim = IconeZim.Obter();
            if (iconeZim != null) Icon = iconeZim;
            ClientSize = new Size(1120, 720);
            StartPosition = FormStartPosition.CenterScreen;
            BackColor = Tema.Fundo;
            ForeColor = Color.White;
            Font = new Font("Segoe UI", 11F);
            MinimumSize = new Size(1000, 660);
            AutoScaleMode = AutoScaleMode.Font;

            // ---------- barra lateral (fixa, encostada na esquerda) ----------
            Panel barraLateral = new Panel {
                Dock = DockStyle.Left, Width = 212, BackColor = Tema.Barra
            };
            Controls.Add(barraLateral);
            barraLateral.Paint += delegate(object s, PaintEventArgs e)
            {
                Graphics g = e.Graphics;
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (LinearGradientBrush fundoBarra = new LinearGradientBrush(
                    barraLateral.ClientRectangle,
                    Color.FromArgb(14, 30, 54), Color.FromArgb(7, 14, 28), 90f))
                    g.FillRectangle(fundoBarra, barraLateral.ClientRectangle);
                using (SolidBrush brilhoBarra = new SolidBrush(Color.FromArgb(30, 46, 230, 168)))
                    g.FillEllipse(brilhoBarra, -70, -70, 200, 200);
                using (Pen linha = new Pen(Tema.Borda, 1f))
                    g.DrawLine(linha, barraLateral.Width - 1, 0,
                        barraLateral.Width - 1, barraLateral.Height);
                Rectangle selo = new Rectangle(22, 22, 50, 50);
                using (GraphicsPath caminho = Desenho.Arredondado(selo, 14))
                using (LinearGradientBrush verde = new LinearGradientBrush(selo,
                    Tema.Verde, Tema.VerdeEscuro, 90f))
                    g.FillPath(verde, caminho);
                TextRenderer.DrawText(g, "Z", new Font("Segoe UI", 28F, FontStyle.Bold),
                    selo, Color.FromArgb(5, 38, 28),
                    TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            };
            Rotulo(barraLateral, "ZIM Play", 84, 24, 19, true, Color.White);
            Rotulo(barraLateral, "leve e bonito", 86, 56, 10, false, Tema.TextoFraco);

            Nav(barraLateral, "Jogar", 104, true, delegate { }, "▶");
            Nav(barraLateral, "Carregadores", 160, false, delegate { Carregadores(); }, "▦");
            Nav(barraLateral, "Loja de mods", 216, false, delegate { LojaMods(); }, "★");
            Nav(barraLateral, "Mods e reparo", 272, false, delegate { ModsEReparo(); }, "✚");
            Nav(barraLateral, "Configurações", 328, false, delegate { Configuracoes(); }, "⚙");
            Nav(barraLateral, "Otimização", 384, false, delegate { Otimizacoes(); }, "⚡");
            Nav(barraLateral, "Mais coisas", 440, false, delegate { MaisCoisas(); }, "✦");

            Label feitoPara = Rotulo(barraLateral, "Feito para PC fraco", 22, 404, 10, true, Tema.Verde);
            Label semAnuncio = Rotulo(barraLateral,
                "Sem anúncio, sem rastreio.\nFecha quando o jogo abre\npara liberar memória.",
                22, 428, 10, false, Tema.TextoFraco);
            feitoPara.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            semAnuncio.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            feitoPara.Top = 720 - 190; semAnuncio.Top = 720 - 166;

            botaoAtualizar = Botao(barraLateral, "Conferir atualização", 22, 720 - 96, 168, 42,
                delegate { Atualizar(); });
            botaoAtualizar.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
            ram = Rotulo(barraLateral, "", 22, 720 - 44, 9, false, Tema.TextoFraco);
            ram.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;

            // ---------- conteúdo (preenche o resto, fundo desenhado uma vez) ----------
            fundo = new PainelFundo { Dock = DockStyle.Fill, BackColor = Tema.Fundo };
            Controls.Add(fundo);
            fundo.BringToFront();

            Panel barrinhaTitulo = new Panel {
                Left = 28, Top = 26, Width = 6, Height = 44, BackColor = Tema.Verde
            };
            fundo.Controls.Add(barrinhaTitulo);
            Rotulo(fundo, "Pronto pra jogar, amigo?", 46, 20, 26, true, Color.White);
            Rotulo(fundo, "Escolha a conta, a instância e a versão. O resto o ZIM Play arruma sozinho.",
                48, 64, 11.5f, false, Tema.TextoFraco);

            int larguraConteudo = 1120 - 212; // 908 no tamanho de desenho
            int margem = 28;
            int larguraPersonagem = 224;
            int xPersonagem = larguraConteudo - margem - larguraPersonagem;
            int larguraCartao = xPersonagem - margem - 18;

            // ---------- cartão do personagem ----------
            PainelCartao cartaoPersonagem = new PainelCartao {
                Left = xPersonagem, Top = 104, Width = larguraPersonagem, Height = 384,
                Anchor = AnchorStyles.Top | AnchorStyles.Right
            };
            fundo.Controls.Add(cartaoPersonagem);
            cartaoPersonagem.Paint += delegate(object s2, PaintEventArgs e2)
            {
                Graphics g2 = e2.Graphics;
                g2.SmoothingMode = SmoothingMode.AntiAlias;
                using (SolidBrush brilho = new SolidBrush(Color.FromArgb(46, 46, 230, 168)))
                    g2.FillEllipse(brilho, 22, 52, 180, 180);
                using (SolidBrush palco = new SolidBrush(Color.FromArgb(70, 0, 0, 0)))
                    g2.FillEllipse(palco, 42, 214, 140, 22);
            };
            Rotulo(cartaoPersonagem, "SEU PERSONAGEM", 20, 16, 10, true, Tema.Verde);
            fotoSkin = new PictureBox {
                Left = 37, Top = 46, Width = 150, Height = 190,
                SizeMode = PictureBoxSizeMode.Zoom, BackColor = Color.FromArgb(12, 26, 46)
            };
            fotoSkin.Paint += DesenharPersonagemPadrao;
            cartaoPersonagem.Controls.Add(fotoSkin);
            skinTexto = Rotulo(cartaoPersonagem,
                "Sua skin aparece aqui.", 20, 240, 10, false, Tema.TextoFraco);
            skinTexto.AutoSize = false;
            skinTexto.Width = 184;
            skinTexto.Height = 40;
            skinTexto.TextAlign = ContentAlignment.TopCenter;
            BotaoZim verSkin = Botao(cartaoPersonagem, "Ver skin pelo nome", 20, 282, 184, 40,
                delegate { MostrarSkin(true); });
            verSkin.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            verSkin.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            BotaoZim trocarSkin = Botao(cartaoPersonagem, "Trocar skin", 20, 328, 184, 40,
                delegate { TrocarSkin(); });
            trocarSkin.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            skinTexto.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;

            // ---------- cartão da conta ----------
            PainelCartao cartaoConta = Cartao(margem, 104, larguraCartao, 128);
            Rotulo(cartaoConta, "CONTA", 20, 14, 10, true, Tema.Verde);
            comboConta = Caixa(cartaoConta, 20, 42, 272);
            comboConta.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            comboConta.SelectedIndexChanged += delegate { TrocarConta(); };
            BotaoZim entrarMs = Botao(cartaoConta, "Entrar com Microsoft",
                larguraCartao - 272, 38, 176, 42, delegate { EntrarMicrosoft(); });
            entrarMs.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            entrarMs.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            BotaoZim contas = Botao(cartaoConta, "Contas",
                larguraCartao - 88, 38, 68, 42, delegate { GerenciarContas(); });
            contas.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
            contas.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            Rotulo(cartaoConta, "Nome no teste offline:", 20, 92, 10, false, Tema.TextoFraco);
            nomeOffline = Campo(cartaoConta, 186, 88, 210);
            nomeOffline.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            Label semConta = Rotulo(cartaoConta, "sem conta Microsoft",
                larguraCartao - 190, 92, 10, false, Tema.TextoFraco);
            semConta.Anchor = AnchorStyles.Right | AnchorStyles.Top;

            // ---------- cartão da instância ----------
            PainelCartao cartaoInstancia = Cartao(margem, 246, larguraCartao, 92);
            Rotulo(cartaoInstancia, "INSTÂNCIA — cada uma com seus mundos e mods",
                20, 14, 10, true, Tema.Verde);
            comboInstancia = Caixa(cartaoInstancia, 20, 42, 300);
            comboInstancia.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            comboInstancia.SelectedIndexChanged += delegate { TrocarInstancia(); };
            BotaoZim nova = Botao(cartaoInstancia, "Nova",
                larguraCartao - 276, 38, 72, 42, delegate { NovaInstancia(); });
            nova.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            BotaoZim importar = Botao(cartaoInstancia, "Importar",
                larguraCartao - 196, 38, 96, 42, delegate { Importar(); });
            importar.Anchor = AnchorStyles.Right | AnchorStyles.Top;
            BotaoZim backup = Botao(cartaoInstancia, "Backup",
                larguraCartao - 92, 38, 72, 42, delegate { BackupMundo(); });
            backup.Anchor = AnchorStyles.Right | AnchorStyles.Top;

            // ---------- cartão da versão ----------
            PainelCartao cartaoVersao = Cartao(margem, 352, larguraCartao, 96);
            Rotulo(cartaoVersao, "VERSÃO DO MINECRAFT — as leves primeiro, todas na lista",
                20, 14, 10, true, Tema.Verde);
            comboVersao = Caixa(cartaoVersao, 20, 42, 360);
            comboVersao.DropDownStyle = ComboBoxStyle.DropDown;
            comboVersao.AutoCompleteMode = AutoCompleteMode.SuggestAppend;
            comboVersao.AutoCompleteSource = AutoCompleteSource.ListItems;
            comboVersao.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
            comboVersao.Items.AddRange(new object[] {
                "1.16.5 — leve, ótima pro Windows 7",
                "1.12.2 — leve, clássica dos mods",
                "1.8.9 — a mais leve de todas"
            });
            comboVersao.SelectedIndexChanged += delegate { TrocarVersao(); };
            snapshots = new CheckBox {
                Text = "Versões de teste (snapshots)",
                Left = larguraCartao - 246, Top = 48, Width = 226, Height = 28,
                ForeColor = Color.White, BackColor = Color.Transparent,
                Checked = config.MostrarSnapshots, Font = new Font("Segoe UI", 10F),
                Anchor = AnchorStyles.Right | AnchorStyles.Top
            };
            snapshots.CheckedChanged += delegate {
                config.MostrarSnapshots = snapshots.Checked; SalvarConfig();
                CarregarVersoesDaMojang();
            };
            cartaoVersao.Controls.Add(snapshots);

            // ---------- servidor e tempo ----------
            Rotulo(fundo, "Servidor favorito (opcional):", margem, 462, 10, false, Tema.TextoFraco);
            servidor = Campo(fundo, margem, 486, 340);
            servidor.Anchor = AnchorStyles.Left | AnchorStyles.Top;
            servidor.TextChanged += delegate {
                InstanciaAtual().Servidor = servidor.Text.Trim(); SalvarConfig();
            };
            tempoJogado = Rotulo(fundo, "", margem + 360, 492, 10, false, Tema.TextoFraco);

            // ---------- faixa de atualização ----------
            faixaAtualizacao = new Panel {
                Left = margem, Top = 526, Width = larguraConteudo - margem * 2, Height = 48,
                BackColor = Color.FromArgb(8, 74, 54), Visible = false,
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom
            };
            textoAtualizacao = new Label {
                Left = 16, Top = 12, Width = 500, Height = 26, AutoSize = false,
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                ForeColor = Color.White, BackColor = Color.Transparent,
                Anchor = AnchorStyles.Left | AnchorStyles.Top
            };
            faixaAtualizacao.Controls.Add(textoAtualizacao);
            BotaoZim atualizarAgora = new BotaoZim {
                Text = "Atualizar", Left = faixaAtualizacao.Width - 304, Top = 5,
                Width = 150, Height = 38, Principal = true,
                Font = new Font("Segoe UI", 12F, FontStyle.Bold),
                Anchor = AnchorStyles.Right | AnchorStyles.Top
            };
            atualizarAgora.Click += delegate { MostrarExplicacaoAtualizacao(); };
            faixaAtualizacao.Controls.Add(atualizarAgora);
            BotaoZim deixarDepois = new BotaoZim {
                Text = "Depois", Left = faixaAtualizacao.Width - 142, Top = 5,
                Width = 126, Height = 38, Anchor = AnchorStyles.Right | AnchorStyles.Top
            };
            deixarDepois.Click += delegate {
                faixaAtualizacao.Visible = false;
                Avisar("Tudo bem. A atualização fica esperando no botão Conferir atualização.", -1);
            };
            faixaAtualizacao.Controls.Add(deixarDepois);
            fundo.Controls.Add(faixaAtualizacao);

            // ---------- jogar ----------
            botaoLeve = new BotaoZim {
                Text = "Deixar leve (FPS)", Left = margem, Top = 720 - 132,
                Width = 216, Height = 72,
                Font = new Font("Segoe UI", 14F, FontStyle.Bold),
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom
            };
            botaoLeve.Click += delegate { AlternarPacoteLeve(); };
            fundo.Controls.Add(botaoLeve);

            jogar = new BotaoZim {
                Text = "JOGAR", Left = margem + 232, Top = 720 - 132,
                Width = larguraConteudo - margem * 2 - 232, Height = 72,
                Principal = true, Font = new Font("Segoe UI", 30F, FontStyle.Bold),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom
            };
            jogar.Click += delegate { Comecar(false); };
            fundo.Controls.Add(jogar);

            fecharAoAbrir = new CheckBox {
                Text = "Fechar o ZIM Play quando o jogo abrir (libera memória)",
                Left = margem, Top = 720 - 50, Width = 440, Height = 26,
                Checked = config.FecharAoAbrir, ForeColor = Color.White,
                BackColor = Color.Transparent, Font = new Font("Segoe UI", 10F),
                Anchor = AnchorStyles.Left | AnchorStyles.Bottom
            };
            fecharAoAbrir.CheckedChanged += delegate {
                config.FecharAoAbrir = fecharAoAbrir.Checked; SalvarConfig();
            };
            fundo.Controls.Add(fecharAoAbrir);

            barra = new ProgressBar {
                Left = larguraConteudo - margem - 330, Top = 720 - 46,
                Width = 330, Height = 14, Minimum = 0, Maximum = 100,
                Style = ProgressBarStyle.Continuous,
                Anchor = AnchorStyles.Right | AnchorStyles.Bottom
            };
            fundo.Controls.Add(barra);
            status = Rotulo(fundo, "Pronto. Escolha a conta, a instância e aperte JOGAR.",
                margem, 720 - 26, 10, false, Tema.TextoFraco);
            status.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom;
            status.AutoSize = false;
            status.Width = larguraConteudo - margem * 2;
            status.Height = 20;

            RecarregarCombos();
            AplicarPapelDeFundo();
            AtualizarRam();
            System.Windows.Forms.Timer t = new System.Windows.Forms.Timer { Interval = 2000 };
            t.Tick += delegate { AtualizarRam(); };
            t.Start();
            CarregarVersoesDaMojang();
            if (config.ConferirAtualizacaoAoAbrir)
                Shown += delegate { ConferirAtualizacao(false); };
        }

        // Personagem padrao desenhado em blocos, enquanto nao ha skin da conta.
        void DesenharPersonagemPadrao(object s, PaintEventArgs e)
        {
            if (fotoSkin.Image != null) return;
            Graphics g = e.Graphics;
            int u = 15; // tamanho do bloco
            int ox = 45, oy = 18;
            Color pele = Color.FromArgb(232, 184, 138);
            Color cabelo = Color.FromArgb(74, 48, 28);
            Color roupa = Color.FromArgb(22, 163, 124);
            Color roupaEscura = Color.FromArgb(15, 110, 86);
            Color calca = Color.FromArgb(38, 58, 96);
            // sombra no chao
            using (SolidBrush sombra = new SolidBrush(Color.FromArgb(90, 0, 0, 0)))
                g.FillEllipse(sombra, ox - 8, oy + u * 11 + 4, u * 6, 14);
            Retangulo(g, cabelo, ox, oy, u * 4, u);                 // cabelo
            Retangulo(g, pele, ox, oy + u, u * 4, u * 3);           // rosto
            Retangulo(g, cabelo, ox, oy + u, u / 2, u * 2);
            Retangulo(g, cabelo, ox + u * 4 - u / 2, oy + u, u / 2, u * 2);
            Retangulo(g, Color.White, ox + u, oy + u * 2, u / 2, u / 2);   // olhos
            Retangulo(g, Color.White, ox + u * 3 - u / 2, oy + u * 2, u / 2, u / 2);
            Retangulo(g, Color.FromArgb(30, 40, 60), ox + u + 3, oy + u * 2, 4, u / 2);
            Retangulo(g, Color.FromArgb(30, 40, 60), ox + u * 3 - u / 2 + 3, oy + u * 2, 4, u / 2);
            Retangulo(g, Color.FromArgb(180, 110, 80), ox + u + u / 2, oy + u * 3 + 4, u, 5); // boca
            Retangulo(g, roupa, ox, oy + u * 4, u * 4, u * 3);      // tronco
            Retangulo(g, Tema.Verde, ox + u, oy + u * 5, u * 2, u / 2); // faixa ZIM
            Retangulo(g, roupaEscura, ox - u, oy + u * 4, u, u * 3); // bracos
            Retangulo(g, roupaEscura, ox + u * 4, oy + u * 4, u, u * 3);
            Retangulo(g, pele, ox - u, oy + u * 7, u, u / 2);
            Retangulo(g, pele, ox + u * 4, oy + u * 7, u, u / 2);
            Retangulo(g, calca, ox, oy + u * 7, u * 2 - 2, u * 4);  // pernas
            Retangulo(g, calca, ox + u * 2 + 2, oy + u * 7, u * 2 - 2, u * 4);
            Retangulo(g, Color.FromArgb(40, 40, 48), ox, oy + u * 11, u * 2 - 2, u / 2);
            Retangulo(g, Color.FromArgb(40, 40, 48), ox + u * 2 + 2, oy + u * 11, u * 2 - 2, u / 2);
        }
        void Retangulo(Graphics g, Color cor, int x, int y, int w, int h)
        {
            using (SolidBrush b = new SolidBrush(cor)) g.FillRectangle(b, x, y, w, h);
        }

        // ----- pecinhas da tela -----
        PainelCartao Cartao(int x, int y, int w, int h)
        {
            PainelCartao c = new PainelCartao {
                Left = x, Top = y, Width = w, Height = h,
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
            };
            fundo.Controls.Add(c);
            return c;
        }
        BotaoZim Nav(Control pai, string texto, int y, bool ativo, EventHandler clique,
            string simbolo = "")
        {
            BotaoZim b = new BotaoZim {
                Text = texto, Left = 18, Top = y, Width = 176, Height = 48,
                Ativo = ativo, Simbolo = simbolo,
                Font = new Font("Segoe UI", texto.Length > 14 ? 10.5F : 12F, FontStyle.Bold)
            };
            b.Click += clique;
            pai.Controls.Add(b);
            return b;
        }
        Label Rotulo(Control pai, string texto, int x, int y, float tam, bool negrito, Color cor)
        {
            Label l = new TextoZim {
                Text = texto, Left = x, Top = y, AutoSize = true,
                Font = new Font("Segoe UI", tam, negrito ? FontStyle.Bold : FontStyle.Regular),
                ForeColor = cor, BackColor = Color.Transparent
            };
            pai.Controls.Add(l);
            return l;
        }
        ComboBox Caixa(Control pai, int x, int y, int largura)
        {
            ComboBox c = new ComboBox {
                Left = x, Top = y, Width = largura, Height = 36,
                DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 12F),
                FlatStyle = FlatStyle.Flat, BackColor = Tema.Campo, ForeColor = Color.White
            };
            pai.Controls.Add(c);
            return c;
        }
        TextBox Campo(Control pai, int x, int y, int largura)
        {
            TextBox t = new TextBox {
                Left = x, Top = y, Width = largura, Height = 30,
                Font = new Font("Segoe UI", 12F), BackColor = Tema.Campo,
                ForeColor = Color.White, BorderStyle = BorderStyle.FixedSingle
            };
            pai.Controls.Add(t);
            return t;
        }
        BotaoZim Botao(Control pai, string texto, int x, int y, int largura, int altura, EventHandler clique)
        {
            BotaoZim b = new BotaoZim {
                Text = texto, Left = x, Top = y, Width = largura, Height = altura
            };
            b.Click += clique;
            pai.Controls.Add(b);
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
            MessageBox.Show(titulo + "\n\nMotivo: " + Rede.TraduzirGeral(ex) +
                "\n\nSeus mundos não foram apagados.",
                "ZIM Play", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
        // Erro com botão de tentar de novo, sem a pessoa ficar presa.
        void ErroComRetry(string titulo, Exception ex, Action tentarDeNovo)
        {
            DialogResult r = MessageBox.Show(titulo + "\n\nMotivo: " +
                Rede.TraduzirGeral(ex) +
                "\n\nSeus mundos não foram apagados." +
                "\n\nQuer tentar de novo agora?",
                "ZIM Play", MessageBoxButtons.YesNo, MessageBoxIcon.Warning);
            if (r == DialogResult.Yes && tentarDeNovo != null) tentarDeNovo();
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
            AtualizarBotaoLeve();
            MostrarSkin();
        }
        void SelecionarVersaoNaCaixa(string versao)
        {
            for (int i = 0; i < comboVersao.Items.Count; i++)
                if (comboVersao.Items[i].ToString().StartsWith(versao + " ") ||
                    comboVersao.Items[i].ToString().StartsWith(versao + " —") ||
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
            tempoJogado.Text = seg < 60 ? "Tempo jogado aqui: começando agora" :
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
            AtualizarBotaoLeve();
            SalvarConfig();
        }
        void TrocarVersao()
        {
            if (comboVersao.SelectedIndex < 0 || ajustandoCaixas) return;
            Instancia instancia = InstanciaAtual();
            string nova = VersaoDaCaixa();
            if (nova == instancia.Versao) return;
            // Pacote leve só existe na 1.16.5. Ao trocar de versão, ele
            // NÃO vai junto escondido: pergunta e desliga de verdade,
            // para a instância não ficar travada como "leve" numa
            // versão onde o pacote nem existe.
            if (PacoteLeveLigado(instancia) && nova != "1.16.5")
            {
                DialogResult r = MessageBox.Show(
                    "O pacote leve (FPS) só funciona na 1.16.5.\n\n" +
                    "Quer desligar o pacote leve e usar a " + nova +
                    " normal, sem mods?\n\n" +
                    "Seus mundos ficam guardados, e você pode ligar o pacote " +
                    "leve de novo quando voltar para a 1.16.5.",
                    "Trocar de versão", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (r != DialogResult.Yes)
                {
                    ajustandoCaixas = true;
                    SelecionarVersaoNaCaixa(instancia.Versao);
                    ajustandoCaixas = false;
                    return;
                }
                DesligarPacoteLeve(instancia, false);
            }
            else if ((instancia.Loader == "fabric" || instancia.Loader == "quilt") &&
                     !Motor.VersaoMaiorQue(nova, "1.13.2"))
            {
                DialogResult r = MessageBox.Show(
                    "O " + (instancia.Loader == "fabric" ? "Fabric" : "Quilt") +
                    " não existe na " + nova + " (começa na 1.14).\n\n" +
                    "Quer desligar o carregador e usar a " + nova + " normal?",
                    "Trocar de versão", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Information);
                if (r != DialogResult.Yes)
                {
                    ajustandoCaixas = true;
                    SelecionarVersaoNaCaixa(instancia.Versao);
                    ajustandoCaixas = false;
                    return;
                }
                instancia.Loader = "vanilla";
                instancia.LoaderVersao = "";
                instancia.PacoteLeve = false;
            }
            instancia.Versao = nova;
            SalvarConfig();
            RecarregarInstancias();
        }
        void RecarregarInstancias()
        {
            int atual = config.InstanciaAtual;
            comboInstancia.Items.Clear();
            foreach (Instancia i in config.Instancias) comboInstancia.Items.Add(i);
            comboInstancia.SelectedIndex = Math.Max(0, Math.Min(atual, config.Instancias.Count - 1));
            AtualizarBotaoLeve();
        }

        // ----- pacote leve liga/desliga -----
        static readonly string[] ModsDoPacoteLeve =
            new string[] { "fabric-api", "sodium", "lithium", "ferritecore", "ferrite-core" };
        bool PacoteLeveLigado(Instancia instancia)
        {
            if (instancia.PacoteLeve) return true;
            // Migração: quem ligou o pacote numa versão antiga do ZIM
            // Play não tem a marquinha nova. Se está Fabric na 1.16.5
            // com o Sodium na pasta, é o pacote leve ligado.
            if (instancia.Loader == "fabric" && instancia.Versao == "1.16.5")
            {
                try
                {
                    string mods = Path.Combine(PastaDaInstancia(instancia), "mods");
                    if (Directory.Exists(mods))
                        foreach (string jar in Directory.GetFiles(mods, "sodium*.jar"))
                        {
                            instancia.PacoteLeve = true;
                            return true;
                        }
                }
                catch { }
            }
            return false;
        }
        void AtualizarBotaoLeve()
        {
            if (botaoLeve == null || config == null || config.Instancias.Count == 0) return;
            bool ligado = PacoteLeveLigado(InstanciaAtual());
            botaoLeve.Text = ligado ? "Pacote leve: LIGADO\n(toque para desligar)"
                                    : "Deixar leve (FPS)";
            botaoLeve.Font = new Font("Segoe UI", ligado ? 12F : 14F, FontStyle.Bold);
            botaoLeve.Principal = ligado;
            botaoLeve.Invalidate();
        }
        void AlternarPacoteLeve()
        {
            SomClique();
            Instancia instancia = InstanciaAtual();
            if (PacoteLeveLigado(instancia))
            {
                DialogResult r = MessageBox.Show(
                    "Desligar o pacote leve desta instância?\n\n" +
                    "Ela volta a ser Minecraft normal, sem os mods de FPS. " +
                    "Os mods ficam guardados numa pasta separada, então ligar " +
                    "de novo depois é rapidinho. Seus mundos não são apagados.",
                    "Pacote leve", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (r != DialogResult.Yes) return;
                DesligarPacoteLeve(instancia, true);
            }
            else DeixarLeve();
        }
        void DesligarPacoteLeve(Instancia instancia, bool avisar)
        {
            string pasta = PastaDaInstancia(instancia);
            string mods = Path.Combine(pasta, "mods");
            string guardados = Path.Combine(pasta, "mods-desativados");
            try
            {
                if (Directory.Exists(mods))
                    foreach (string jar in Directory.GetFiles(mods, "*.jar"))
                    {
                        string nome = Path.GetFileName(jar).ToLowerInvariant();
                        foreach (string prefixo in ModsDoPacoteLeve)
                            if (nome.StartsWith(prefixo))
                            {
                                Directory.CreateDirectory(guardados);
                                string destino = Path.Combine(guardados, Path.GetFileName(jar));
                                if (File.Exists(destino)) File.Delete(destino);
                                File.Move(jar, destino);
                                break;
                            }
                    }
            }
            catch { }
            instancia.Loader = "vanilla";
            instancia.LoaderVersao = "";
            instancia.PacoteLeve = false;
            SalvarConfig();
            RecarregarInstancias();
            if (avisar)
                Avisar("Pacote leve DESLIGADO. Esta instância voltou ao Minecraft normal, sem mods.", -1);
        }
        // Ao religar, reaproveita os mods guardados ao desligar.
        void RestaurarModsGuardados(Instancia instancia)
        {
            string pasta = PastaDaInstancia(instancia);
            string guardados = Path.Combine(pasta, "mods-desativados");
            string mods = Path.Combine(pasta, "mods");
            try
            {
                if (!Directory.Exists(guardados)) return;
                Directory.CreateDirectory(mods);
                foreach (string jar in Directory.GetFiles(guardados, "*.jar"))
                {
                    string destino = Path.Combine(mods, Path.GetFileName(jar));
                    if (!File.Exists(destino)) File.Move(jar, destino);
                }
            }
            catch { }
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
                        string id = J.Txt(v, "id");
                        if (id == null) continue;
                        if (tipo == "release")
                            versoes.Add(id + " — lançamento");
                        else if (config.MostrarSnapshots && tipo == "snapshot")
                            versoes.Add(id + " — teste (snapshot)");
                        else if (config.MostrarSnapshots && (tipo == "old_beta" || tipo == "old_alpha"))
                            versoes.Add(id + " — antiga (" + (tipo == "old_beta" ? "beta" : "alfa") + ")");
                    }
                    BeginInvoke((MethodInvoker)delegate {
                        string escolhida = InstanciaAtual().Versao;
                        comboVersao.BeginUpdate();
                        comboVersao.Items.Clear();
                        comboVersao.Items.Add("1.16.5 — leve, ótima pro Windows 7");
                        comboVersao.Items.Add("1.12.2 — leve, clássica dos mods");
                        comboVersao.Items.Add("1.8.9 — a mais leve de todas");
                        foreach (string v in versoes)
                        {
                            string id = v.Split(' ')[0];
                            if (id != "1.16.5" && id != "1.12.2" && id != "1.8.9")
                                comboVersao.Items.Add(v);
                        }
                        comboVersao.EndUpdate();
                        SelecionarVersaoNaCaixa(escolhida);
                        Avisar("Lista completa carregada da Mojang: " + versoes.Count +
                            " versões. As leves ficam primeiro; digite pra procurar qualquer uma.", -1);
                    });
                }
                catch (Exception ex)
                {
                    Avisar("Não consegui buscar a lista de versões. " + Rede.TraduzirGeral(ex), -1);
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
                    "Para entrar com a conta Microsoft, o ZIM Play precisa de um aplicativo próprio " +
                    "registrado na Microsoft e aprovado pela Mojang. Isso e regra da Microsoft para " +
                    "todo launcher de terceiros, e a aprovação leva dias.\n\n" +
                    "Sua senha nunca passa pelo ZIM Play: o login acontece na página da Microsoft, " +
                    "com um código curto.\n\n" +
                    "Quer colar agora o ID do aplicativo (se já tiver um aprovado)?\n" +
                    "Sé não tiver, aperte Não e continue no teste offline por enquanto.",
                    "Conta Microsoft", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (r != DialogResult.Yes) return;
                string colado = PerguntarTexto("ID do aplicativo Microsoft",
                    "Cole aqui o ID público do aplicativo aprovado pela Mojang:");
                if (string.IsNullOrEmpty(colado)) return;
                config.ClientIdMicrosoft = colado.Trim();
                SalvarConfig();
                clientId = config.ClientIdMicrosoft;
            }
            string idFinal = clientId;
            Avisar("Pedindo um código curto para a Microsoft...", 5);
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    Conta conta = ContaMicrosoft.EntrarComCodigo(idFinal, delegate(string codigo, string endereco) {
                        BeginInvoke((MethodInvoker)delegate {
                            try { Clipboard.SetText(codigo); } catch { }
                            MessageBox.Show(
                                "Seu código curto e:\n\n        " + codigo + "\n\n" +
                                "Ele já foi copiado. Vou abrir a página da Microsoft: cole o código, " +
                                "entre com sua conta la (a senha fica só na Microsoft) e volte aqui.\n\n" +
                                "Pode fazer pelo celular também: " + endereco,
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
                        Avisar("Login não deu certo: " + ex.Message, -1);
                        Erro("Não consegui entrar com a conta Microsoft.", ex);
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
                    "Isso não apaga a conta na Microsoft nem os mundos.",
                    "Contas", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes) return;
                config.Contas.RemoveAt(config.ContaAtual);
                config.ContaAtual = 0;
            }
            SalvarConfig();
            RecarregarCombos();
        }

        void MostrarSkin()
        {
            MostrarSkin(false);
        }

        // Mostra o personagem inteiro, de frente, com a skin de verdade:
        // conta Microsoft usa a imagem oficial do login; no teste
        // offline, se o nome for de um jogador de verdade, busca a skin
        // pública dele nos endereços oficiais da Mojang. Nome inventado
        // não tem skin: aí fica o personagem nosso e a explicação.
        void MostrarSkin(bool forcado)
        {
            Conta conta = ContaAtual();
            string nome = conta.Tipo == "microsoft" ? conta.Nome :
                (nomeOffline != null && nomeOffline.Text.Trim().Length > 0
                    ? nomeOffline.Text.Trim() : conta.Nome);
            string urlMicrosoft = conta.Tipo == "microsoft" ? conta.SkinUrl : "";
            if (skinTexto != null)
                skinTexto.Text = conta.Tipo == "microsoft"
                    ? "Skin da sua conta Microsoft."
                    : "Digite um nome de jogador de\nverdade e toque em Ver skin.";
            if (!forcado && string.IsNullOrEmpty(urlMicrosoft) &&
                skinsTentadas.Contains(nome.ToLowerInvariant()))
                return;
            skinsTentadas.Add(nome.ToLowerInvariant());
            string pastaSkins = Path.Combine(raiz, "skins");
            string cache = Path.Combine(pastaSkins,
                Arquivos.LimparNome(nome.ToLowerInvariant()) + ".png");
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    byte[] dados = null;
                    if (!forcado && File.Exists(cache))
                    {
                        dados = File.ReadAllBytes(cache);
                    }
                    else
                    {
                        string url = urlMicrosoft;
                        if (string.IsNullOrEmpty(url) && Skin.NomeValido(nome))
                            url = Skin.UrlPeloNome(nome);
                        if (string.IsNullOrEmpty(url))
                        {
                            if (forcado)
                                BeginInvoke((MethodInvoker)delegate {
                                    fotoSkin.Image = null;
                                    fotoSkin.Invalidate();
                                    if (skinTexto != null)
                                        skinTexto.Text = "Não achei skin para \"" + nome +
                                            "\".\nNome inventado não tem skin.";
                                    Avisar("Não achei skin para \"" + nome + "\". " +
                                        "Se o nome for de um jogador de verdade, " +
                                        "confira a escrita e tente de novo.", -1);
                                });
                            return;
                        }
                        using (WebClient wc = Rede.Novo())
                            dados = wc.DownloadData(url);
                        try
                        {
                            Directory.CreateDirectory(pastaSkins);
                            File.WriteAllBytes(cache, dados);
                        }
                        catch { }
                    }
                    using (MemoryStream ms = new MemoryStream(dados))
                    using (Bitmap skin = new Bitmap(ms))
                    {
                        Bitmap personagem = Skin.MontarPersonagem(skin);
                        BeginInvoke((MethodInvoker)delegate {
                            Image antiga = fotoSkin.Image;
                            fotoSkin.Image = personagem;
                            if (antiga != null) antiga.Dispose();
                            if (skinTexto != null)
                                skinTexto.Text = conta.Tipo == "microsoft"
                                    ? "Skin da sua conta Microsoft."
                                    : "Skin de " + nome + ", da Mojang.";
                        });
                    }
                }
                catch
                {
                    if (forcado)
                        BeginInvoke((MethodInvoker)delegate {
                            Avisar("Não consegui buscar a skin agora. " +
                                "Confira a internet e tente de novo.", -1);
                        });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void TrocarSkin()
        {
            SomClique();
            if (ContaAtual().Tipo != "microsoft")
            {
                MessageBox.Show("A skin só existe na conta Microsoft de verdade.\n" +
                    "Entre com sua conta primeiro, ai da para trocar a roupa do personagem aqui, sem site em inglês.",
                    "Trocar skin", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            using (OpenFileDialog dlg = new OpenFileDialog {
                Title = "Escolha a imagem PNG da skin (64x64)",
                Filter = "Imagem PNG|*.png" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                bool fino = MessageBox.Show("O modelo do seu personagem é o fino (braços fininhos)?\n" +
                    "Sim = fino. Não = clássico.",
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
                        BeginInvoke((MethodInvoker)delegate { Erro("Não consegui trocar a skin.", ex); });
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
                    "Aperte \"Entrar com Microsoft\" para ver a explicação.");
            ContaMicrosoft.Renovar(clientId, conta);
            SalvarConfig();
        }

        // ----- instancias, importar, backup -----
        string PastaDaInstancia(Instancia instancia)
        {
            if (instancia.Nome == "Principal") return Path.Combine(raiz, "jogo");
            return Path.Combine(raiz, "instâncias", Arquivos.LimparNome(instancia.Nome));
        }

        void NovaInstancia()
        {
            SomClique();
            string nome = PerguntarTexto("Nova instância",
                "Nome da instância (ex.: Mods leves, Mundo do amigo):");
            if (string.IsNullOrEmpty(nome)) return;
            nome = nome.Trim();
            foreach (Instancia i in config.Instancias)
                if (string.Equals(i.Nome, nome, StringComparison.OrdinalIgnoreCase))
                {
                    MessageBox.Show("Já existe uma instância com esse nome.", "ZIM Play");
                    return;
                }
            Instancia nova = new Instancia { Nome = nome, Versao = VersaoDaCaixa() };
            config.Instancias.Add(nova);
            config.InstanciaAtual = config.Instancias.Count - 1;
            Directory.CreateDirectory(PastaDaInstancia(nova));
            SalvarConfig();
            RecarregarCombos();
            Avisar("Instância \"" + nome + "\" criada, separada das outras.", -1);
        }

        void Importar()
        {
            SomClique();
            List<string> opcoes = new List<string> {
                "Importar mundos e ajustes do Minecraft oficial ou do Prism",
                "Importar uma instância exportada do ZIM Play (.zip)",
                "Exportar esta instância (.zip) para guardar ou passar pra um amigo"
            };
            int escolha = EscolherDaLista("Importar e exportar", "O que você quer fazer?", opcoes);
            if (escolha == 0) ImportarDeOutroLauncher();
            else if (escolha == 1) ImportarZip();
            else if (escolha == 2) ExportarZip();
        }

        void ImportarDeOutroLauncher()
        {
            MessageBox.Show("Escolha a pasta do outro launcher:\n\n" +
                "- Oficial: a pasta .minecraft\n" +
                "- Prism: a pasta da instância (a que tem .minecraft dentro)\n\n" +
                "Vou copiar mundos, ajustes, texturas e mods para esta instância, sem apagar nada de la.",
                "Importar", MessageBoxButtons.OK, MessageBoxIcon.Information);
            using (FolderBrowserDialog dlg = new FolderBrowserDialog {
                Description = "Escolha a pasta .minecraft ou a pasta da instância do Prism" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string origem = dlg.SelectedPath;
                string dentro = Path.Combine(origem, ".minecraft");
                if (Directory.Exists(dentro)) origem = dentro;
                if (!Directory.Exists(Path.Combine(origem, "saves")) &&
                    !File.Exists(Path.Combine(origem, "options.txt")))
                {
                    MessageBox.Show("Nessa pasta não achei mundos nem ajustes do Minecraft.\n" +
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
                        Avisar("Importação pronta! Seus mundos já estão nesta instância.", 100);
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate { Erro("A importação não deu certo.", ex); });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
        }

        void ExportarZip()
        {
            using (SaveFileDialog dlg = new SaveFileDialog {
                Title = "Guardar a instância exportada",
                Filter = "Arquivo ZIP|*.zip",
                FileName = Arquivos.LimparNome(InstanciaAtual().Nome) + ".zip" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string destino = dlg.FileName;
                string origem = PastaDaInstancia(InstanciaAtual());
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        Avisar("Empacotando a instância...", 40);
                        if (File.Exists(destino)) File.Delete(destino);
                        ZipFile.CreateFromDirectory(origem, destino);
                        Avisar("Instância exportada: " + destino, 100);
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate { Erro("Não consegui exportar.", ex); });
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
        }

        void ImportarZip()
        {
            using (OpenFileDialog dlg = new OpenFileDialog {
                Title = "Escolha a instância exportada (.zip)",
                Filter = "Arquivo ZIP|*.zip" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string nome = PerguntarTexto("Importar instância", "Nome da nova instância:");
                if (string.IsNullOrEmpty(nome)) return;
                Instancia nova = new Instancia { Nome = nome.Trim(), Versao = VersaoDaCaixa() };
                string destino = PastaDaInstancia(nova);
                string zip = dlg.FileName;
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        Avisar("Desempacotando a instância...", 40);
                        Directory.CreateDirectory(destino);
                        ZipFile.ExtractToDirectory(zip, destino);
                        BeginInvoke((MethodInvoker)delegate {
                            config.Instancias.Add(nova);
                            config.InstanciaAtual = config.Instancias.Count - 1;
                            SalvarConfig();
                            RecarregarCombos();
                            Avisar("Instância importada: " + nova.Nome, 100);
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate { Erro("Não consegui importar esse zip.", ex); });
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
                MessageBox.Show("Ainda não tem mundo nesta instância.\n" +
                    "Jogue um pouquinho, crie um mundo, e volte aqui para fazer o backup.",
                    "Backup de mundo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            List<string> mundos = new List<string>();
            foreach (string pasta in Directory.GetDirectories(pastaSaves))
                mundos.Add(Path.GetFileName(pasta) + "  (" +
                    Arquivos.TamanhoBonito(Arquivos.TamanhoPasta(pasta)) + ")");
            int escolha = EscolherDaLista("Backup de mundo",
                "Escolha o mundo para copiar com segurança:", mundos);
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
                    BeginInvoke((MethodInvoker)delegate { Erro("O backup não deu certo.", ex); });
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
            // Carregador que não existe nesta versão: avisa ANTES de
            // baixar o jogo inteiro, e oferece desligar na hora.
            if ((instancia.Loader == "fabric" || instancia.Loader == "quilt") &&
                !Motor.VersaoMaiorQue(instancia.Versao, "1.13.2"))
            {
                DialogResult r = MessageBox.Show(
                    "Esta instância está com " +
                    (instancia.Loader == "fabric" ? "Fabric" : "Quilt") +
                    " ligado, mas ele não existe no Minecraft " + instancia.Versao +
                    " (começa na 1.14). É isso que fazia dar erro ao jogar.\n\n" +
                    "Quer desligar o carregador e jogar a " + instancia.Versao +
                    " normal, sem mods?",
                    "Carregador incompatível", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Warning);
                if (r != DialogResult.Yes) return;
                DesligarPacoteLeve(instancia, true);
            }
            if (Motor.VersaoMaiorQue(instancia.Versao, "1.16.5") &&
                Environment.OSVersion.Version.Major < 10)
            {
                DialogResult r = MessageBox.Show(
                    "No Windows 7, o Minecraft vai bem ate a 1.16.5. A versão " + instancia.Versao +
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
                                "Achei possível problema nos mods:\n\n- " +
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
                            Avisar("Jogo não aberto. Arrume os mods e tente de novo.", -1);
                            return;
                        }
                    }
                    if (config.BackupAutomatico && !reparo)
                        BackupAutomaticoAntesDeJogar(instancia);
                    Motor motor = new Motor(raiz, instancia, conta, Avisar);
                    motor.MemoriaMB = instancia.MemoriaMB > 0 ? instancia.MemoriaMB : config.MemoriaMB;
                    motor.JavaCaminho = !string.IsNullOrEmpty(instancia.JavaCaminho)
                        ? instancia.JavaCaminho : config.JavaCaminho;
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
                    DiscordPresenca.Mostrar(config, instancia);
                    jogo.WaitForExit();
                    DiscordPresenca.Limpar();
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
                        ErroComRetry("Não consegui abrir o jogo.", ex,
                            delegate { Comecar(reparo); });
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
                                ", mas esta instância e " + instancia.Versao + ".");
                    }
                }
                catch
                {
                    avisos.Add(Path.GetFileName(jar) + " parece quebrado (não consegui ler o arquivo).");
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
            // O pacote leve usa o perfil LEVE da Otimização (qualquer
            // versão), que guarda cópia para voltar atrás.
            Otimizacao.AplicarPerfil(PastaDaInstancia(InstanciaAtual()), "leve");
            InstanciaAtual().PerfilGrafico = "leve";
            config.PresetLeveAplicado = true;
            SalvarConfig();
        }

        void DeixarLeve()
        {
            Instancia instancia = InstanciaAtual();
            string versaoAntes = instancia.Versao;
            string loaderAntes = instancia.Loader;
            if (instancia.Versao != "1.16.5")
            {
                DialogResult r = MessageBox.Show(
                    "O pacote leve (Fabric + Sodium + Lithium + FerriteCore) funciona na 1.16.5, " +
                    "que é a melhor versão pro seu Windows 7.\n\n" +
                    "Na " + instancia.Versao + " o Fabric nem existe (começa na 1.14): " +
                    "lá o leve é Forge + OptiFine, na aba Carregadores.\n\n" +
                    "Quer trocar esta instância para 1.16.5 e ligar o pacote leve? " +
                    "Depois dá pra desligar no mesmo botão.",
                    "Deixar leve", MessageBoxButtons.YesNo, MessageBoxIcon.Information);
                if (r != DialogResult.Yes) return;
            }
            string pastaMods = Path.Combine(PastaDaInstancia(instancia), "mods");
            Avisar("Ligando o pacote leve: baixando os mods de FPS...", 20);
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    RestaurarModsGuardados(instancia);
                    AplicarPresetLeve();
                    string[] pacote = new string[] { "fabric-api", "sodium", "lithium", "ferrite-core" };
                    List<string> instalados = new List<string>();
                    foreach (string slug in pacote)
                    {
                        Avisar("Instalando " + slug + " (pacote leve)...", 40);
                        instalados.Add(Modrinth.Instalar(slug, "mod", "1.16.5", pastaMods, Avisar));
                    }
                    // Só agora, com tudo baixado, a instância vira leve.
                    // Antes era o contrário: marcava Fabric primeiro e, se
                    // a conexão falhasse, ela ficava travada como leve.
                    instancia.Versao = "1.16.5";
                    instancia.Loader = "fabric";
                    instancia.PacoteLeve = true;
                    BeginInvoke((MethodInvoker)delegate {
                        SalvarConfig();
                        ajustandoCaixas = true;
                        SelecionarVersaoNaCaixa("1.16.5");
                        ajustandoCaixas = false;
                        RecarregarInstancias();
                        Avisar("Pacote leve LIGADO! Aperte JOGAR e veja o FPS com F3.", 100);
                        MessageBox.Show("Pronto, pacote leve LIGADO!\n\nInstalado:\n- " +
                            string.Join("\n- ", instalados.ToArray()) +
                            "\n\nTambém ajustei os gráficos pro seu PC (ver 6 pedaços longe, gráfico rápido, sem nuvem)." +
                            "\n\nAperte JOGAR e, dentro do jogo, aperte F3 para ver o FPS." +
                            "\nPara desligar depois, toque no mesmo botão, que agora mostra LIGADO.",
                            "Deixar leve", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    });
                }
                catch (Exception ex)
                {
                    // Falhou: a instância volta a ser exatamente o que era.
                    instancia.Versao = versaoAntes;
                    instancia.Loader = loaderAntes;
                    instancia.PacoteLeve = false;
                    BeginInvoke((MethodInvoker)delegate {
                        SalvarConfig();
                        ajustandoCaixas = true;
                        SelecionarVersaoNaCaixa(versaoAntes);
                        ajustandoCaixas = false;
                        RecarregarInstancias();
                        Avisar("Pacote leve não ligou. A instância continua como estava.", -1);
                        ErroComRetry("Não consegui montar o pacote leve. " +
                            "A instância NÃO ficou travada: continua como estava antes.",
                            ex, delegate { DeixarLeve(); });
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        void LojaMods()
        {
            SomClique();
            Instancia instancia = InstanciaAtual();
            string pastaInstancia = PastaDaInstancia(instancia);
            using (Form f = JanelaAba("Loja de mods do ZIM Play", 1040, 700))
            {
                TituloAba(f, "Loja de mods, modpacks e mais",
                    "Para Minecraft " + instancia.Versao +
                    (instancia.Loader == "vanilla" || instancia.Loader == "optifine"
                        ? " (mod precisa de carregador: escolha na aba Carregadores)"
                        : " com " + NomeLoader(instancia.Loader)) +
                    ", instância " + instancia.Nome +
                    ". Só fonte oficial (Modrinth), com conferência de arquivo e dependências junto.");
                // filtros
                ComboBox tipo = CaixaLoja(f, 24, 104, 150,
                    new string[] { "Mods", "Texturas", "Shaders", "Modpacks", "Data packs" });
                ComboBox categoria = new ComboBox {
                    Left = 184, Top = 104, Width = 190, Height = 34,
                    DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11F),
                    BackColor = Tema.Campo, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
                f.Controls.Add(categoria);
                ComboBox ordem = CaixaLoja(f, 384, 104, 190,
                    new string[] { "Mais relevantes", "Mais baixados", "Mais seguidos",
                                   "Mais novos", "Atualizados há pouco" });
                TextBox busca = new TextBox {
                    Left = 584, Top = 104, Width = 280, Height = 34,
                    Font = new Font("Segoe UI", 12F),
                    BackColor = Tema.Campo, ForeColor = Color.White };
                f.Controls.Add(busca);
                BotaoZim procurar = BotaoAba(f, "Procurar", 874, 102, 142, 38, true, null);
                procurar.Anchor = AnchorStyles.Right | AnchorStyles.Top;

                // Lista com a fotinha de cada mod ao lado do nome e da
                // descricao, igual nas lojas grandes: e assim que a pessoa
                // sabe qual mod esta pegando.
                ListBox lista = ListaComFoto(f, 24, 154, 560, 400);

                // detalhes do escolhido
                PainelCartao detalhe = new PainelCartao {
                    Left = 600, Top = 154, Width = 416, Height = 400,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right |
                             AnchorStyles.Top | AnchorStyles.Bottom };
                f.Controls.Add(detalhe);
                PictureBox foto = new PictureBox {
                    Left = 18, Top = 16, Width = 84, Height = 84,
                    SizeMode = PictureBoxSizeMode.Zoom,
                    BackColor = Tema.Campo };
                detalhe.Controls.Add(foto);
                Label nomeDetalhe = new Label {
                    Text = "Escolha um da lista", Left = 114, Top = 16, Width = 284, Height = 56,
                    Font = new Font("Segoe UI", 15F, FontStyle.Bold), ForeColor = Color.White,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
                detalhe.Controls.Add(nomeDetalhe);
                Label numeros = new Label {
                    Text = "A foto, a descrição e os números aparecem aqui.",
                    Left = 114, Top = 72, Width = 284, Height = 44,
                    Font = new Font("Segoe UI", 10F), ForeColor = TextoFraco,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
                detalhe.Controls.Add(numeros);
                TextBox textoDetalhe = new TextBox {
                    Left = 18, Top = 112, Width = 380, Height = 210, Multiline = true,
                    ReadOnly = true, ScrollBars = ScrollBars.Vertical,
                    Font = new Font("Segoe UI", 10.5f),
                    BackColor = Tema.Campo, ForeColor = Color.White,
                    BorderStyle = BorderStyle.FixedSingle,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right |
                             AnchorStyles.Top | AnchorStyles.Bottom };
                detalhe.Controls.Add(textoDetalhe);
                BotaoZim instalar = BotaoAba(detalhe, "Instalar", 18, 334, 220, 44, true, null);
                instalar.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
                instalar.Enabled = false;
                BotaoZim verSite = BotaoAba(detalhe, "Ver no Modrinth", 248, 334, 150, 44, false, null);
                verSite.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
                verSite.Enabled = false;

                Label estado = new Label {
                    Text = "Carregando os mais baixados para a sua versão...",
                    Left = 24, Top = 566, Width = 700, Height = 52,
                    ForeColor = TextoFraco, Font = new Font("Segoe UI", 10.5f),
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
                f.Controls.Add(estado);
                BotaoZim atualizarInstalados = BotaoAba(f,
                    "Atualizar instalados", 600, 570, 230, 44, false, null);
                atualizarInstalados.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
                BotaoZim fechar = BotaoAba(f, "Fechar", 844, 570, 172, 44, false,
                    delegate { f.Close(); });
                fechar.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
                Label jaTem = new Label {
                    Left = 24, Top = 622, Width = 992, Height = 56,
                    ForeColor = Tema.Verde, Font = new Font("Segoe UI", 10F),
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom };
                f.Controls.Add(jaTem);

                List<Modrinth.Resultado> resultados = new List<Modrinth.Resultado>();
                string[][] categoriasPorTipo = new string[][] {
                    new string[] { "", "optimization", "utility", "adventure", "magic",
                        "technology", "food", "decoration", "equipment", "mobs",
                        "storage", "transportation", "worldgen", "social" },
                    new string[] { "", "realistic", "cartoon", "vanilla-like", "decoration",
                        "utility", "atmosphere" },
                    new string[] { "", "realistic", "cartoon", "vanilla-like", "atmosphere", "pbr" },
                    new string[] { "", "optimization", "adventure", "magic",
                        "technology", "utility", "multiplayer" },
                    new string[] { "", "utility", "adventure", "magic",
                        "technology", "worldgen", "decoration" }
                };
                Action encherCategorias = delegate {
                    categoria.Items.Clear();
                    categoria.Items.Add("Todas as categorias");
                    string[] cats = categoriasPorTipo[tipo.SelectedIndex];
                    for (int i = 1; i < cats.Length; i++)
                        categoria.Items.Add(Modrinth.TraduzirCategoria(cats[i]));
                    categoria.SelectedIndex = 0;
                };
                Action mostrarInstalados = delegate {
                    List<Modrinth.ItemInstalado> itens =
                        Modrinth.LerRegistro(pastaInstancia);
                    if (itens.Count == 0)
                    {
                        jaTem.Text = "Nesta instância, a loja ainda não instalou nada.";
                        return;
                    }
                    List<string> nomes = new List<string>();
                    foreach (Modrinth.ItemInstalado i in itens)
                        nomes.Add((i.Titulo ?? i.Slug) +
                            (string.IsNullOrEmpty(i.NumeroVersao) ? "" : " " + i.NumeroVersao));
                    jaTem.Text = "Já instalado pela loja nesta instância (" + itens.Count +
                        "): " + string.Join(", ", nomes.ToArray());
                };
                encherCategorias();
                mostrarInstalados();
                tipo.SelectedIndexChanged += delegate { encherCategorias(); };

                Func<string> tipoApi = delegate {
                    return tipo.SelectedIndex == 0 ? "mod" :
                        tipo.SelectedIndex == 1 ? "resourcepack" :
                        tipo.SelectedIndex == 2 ? "shader" :
                        tipo.SelectedIndex == 3 ? "modpack" : "datapack";
                };
                Action procurarAgora = null;
                procurarAgora = delegate {
                    string t = tipoApi();
                    string cat = categoria.SelectedIndex <= 0 ? null :
                        categoriasPorTipo[tipo.SelectedIndex][categoria.SelectedIndex];
                    string[] ordens = new string[] { "relevance", "downloads",
                        "follows", "newest", "updated" };
                    string ord = ordens[Math.Max(0, ordem.SelectedIndex)];
                    string textoBusca = busca.Text.Trim();
                    estado.Text = "Procurando no Modrinth só o que combina com Minecraft " +
                        instancia.Versao + "...";
                    procurar.Enabled = false;
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            List<Modrinth.Resultado> achados = Modrinth.Buscar(
                                textoBusca, t, instancia.Versao, instancia.Loader, cat, ord);
                            f.BeginInvoke((MethodInvoker)delegate {
                                resultados = achados;
                                EncherListaComFoto(lista, achados, pastaInstancia);
                                estado.Text = achados.Count == 0
                                    ? "Nada achado para esta versão e carregador. Tente outro nome ou categoria."
                                    : achados.Count + " achados que combinam com a sua versão. " +
                                      "Clique num deles para ver foto e descrição.";
                                if (achados.Count > 0) lista.SelectedIndex = 0;
                                procurar.Enabled = true;
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Deu ruim na busca: " + Rede.TraduzirGeral(ex);
                                procurar.Enabled = true;
                            });
                        }
                    });
                    th.IsBackground = true;
                    th.Start();
                };
                procurar.Click += delegate { procurarAgora(); };
                busca.KeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.KeyCode == Keys.Enter) { procurarAgora(); e.SuppressKeyPress = true; }
                };

                lista.SelectedIndexChanged += delegate {
                    if (lista.SelectedIndex < 0 || lista.SelectedIndex >= resultados.Count)
                        return;
                    Modrinth.Resultado r = resultados[lista.SelectedIndex];
                    Modrinth.ItemInstalado tem = Modrinth.JaTem(pastaInstancia, r.Slug);
                    nomeDetalhe.Text = r.Titulo;
                    numeros.Text =
                        (string.IsNullOrEmpty(r.Autor) ? "" : "por " + r.Autor + "  ·  ") +
                        Modrinth.NumeroBonito(r.Downloads) + " downloads\n" +
                        (string.IsNullOrEmpty(r.Categorias) ? "" : r.Categorias);
                    textoDetalhe.Text = r.Descricao +
                        (tem != null
                            ? "\r\n\r\n✔ Já está nesta instância (" + tem.Arquivo +
                              "). Instalar de novo atualiza para a versão mais nova."
                            : "") +
                        "\r\n\r\nCarregando a descrição completa...";
                    foto.Image = null;
                    instalar.Enabled = true;
                    instalar.Text = tem != null ? "Atualizar / reinstalar" : "Instalar";
                    verSite.Enabled = true;
                    string slug = r.Slug;
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            Modrinth.Resultado d = Modrinth.Detalhes(slug, r.Tipo);
                            Image img = null;
                            if (!string.IsNullOrEmpty(d.IconeUrl))
                            {
                                try
                                {
                                    using (WebClient wc = Rede.Novo())
                                    using (MemoryStream ms = new MemoryStream(
                                        wc.DownloadData(d.IconeUrl)))
                                        img = Image.FromStream(ms);
                                }
                                catch { }
                            }
                            f.BeginInvoke((MethodInvoker)delegate {
                                if (lista.SelectedIndex < 0 ||
                                    resultados[lista.SelectedIndex].Slug != slug) return;
                                if (img != null) foto.Image = img;
                                numeros.Text = Modrinth.NumeroBonito(d.Downloads) +
                                    " downloads  ·  " + Modrinth.NumeroBonito(d.Seguidores) +
                                    " seguidores" +
                                    (string.IsNullOrEmpty(d.Categorias)
                                        ? "" : "\n" + d.Categorias);
                                textoDetalhe.Text = d.Descricao +
                                    (string.IsNullOrEmpty(d.Corpo)
                                        ? "" : "\r\n\r\n" + d.Corpo.Replace("\n", "\r\n"));
                                textoDetalhe.SelectionStart = 0;
                            });
                        }
                        catch { /* detalhe e enfeite: a lista ja funciona sem ele */ }
                    });
                    th.IsBackground = true;
                    th.Start();
                };

                verSite.Click += delegate {
                    if (lista.SelectedIndex < 0 || lista.SelectedIndex >= resultados.Count)
                        return;
                    Modrinth.Resultado r = resultados[lista.SelectedIndex];
                    string caminho = r.Tipo;
                    try { Process.Start("https://modrinth.com/" + caminho + "/" + r.Slug); }
                    catch { }
                };

                instalar.Click += delegate {
                    if (lista.SelectedIndex < 0 || lista.SelectedIndex >= resultados.Count)
                        return;
                    Modrinth.Resultado escolhido = resultados[lista.SelectedIndex];
                    if (escolhido.Tipo == "modpack")
                    {
                        InstalarModpackDaLoja(f, escolhido, false);
                        return;
                    }
                    if (escolhido.Tipo == "datapack")
                    {
                        InstalarDatapack(f, escolhido, instancia, pastaInstancia, estado);
                        return;
                    }
                    if (escolhido.Tipo == "mod" &&
                        (instancia.Loader == "vanilla" || instancia.Loader == "optifine"))
                    {
                        if (!Motor.VersaoMaiorQue(instancia.Versao, "1.13.2"))
                        {
                            MessageBox.Show("Na " + instancia.Versao + " o Fabric não existe. " +
                                "Mod aqui é de Forge: instale o Forge na aba Carregadores primeiro.",
                                "Loja de mods", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (MessageBox.Show("Mod precisa de carregador. Quer ligar o Fabric nesta instância?",
                            "Loja de mods", MessageBoxButtons.YesNo, MessageBoxIcon.Question) != DialogResult.Yes)
                            return;
                        instancia.Loader = "fabric";
                        SalvarConfig();
                        RecarregarInstancias();
                    }
                    if (escolhido.Tipo == "shader")
                        MessageBox.Show("Shader é pesado e precisa do Iris ou OptiFine para funcionar.\n" +
                            "Em PC fraco pode cair muito o FPS. Vou baixar mesmo assim para a pasta shaderpacks.",
                            "Aviso de peso", MessageBoxButtons.OK, MessageBoxIcon.Warning);
                    estado.Text = "Instalando " + escolhido.Titulo +
                        " (com as dependências obrigatórias)...";
                    instalar.Enabled = false;
                    string destino = Modrinth.PastaDoTipo(pastaInstancia, escolhido.Tipo);
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            string feito = Modrinth.Instalar(escolhido.Slug, escolhido.Tipo,
                                instancia.Versao, destino, delegate(string t, int pct) {
                                    f.BeginInvoke((MethodInvoker)delegate { estado.Text = t; });
                                }, instancia.Loader);
                            Modrinth.DefinirTitulo(pastaInstancia,
                                escolhido.Slug, escolhido.Titulo);
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Instalado: " + feito +
                                    ". Aperte JOGAR para usar.";
                                instalar.Enabled = true;
                                mostrarInstalados();
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Não deu certo: " + Rede.TraduzirGeral(ex);
                                instalar.Enabled = true;
                            });
                        }
                    });
                    th.IsBackground = true;
                    th.Start();
                };

                atualizarInstalados.Click += delegate {
                    atualizarInstalados.Enabled = false;
                    estado.Text = "Conferindo atualização de tudo que a loja instalou...";
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            string resumo = Modrinth.AtualizarInstalados(
                                pastaInstancia, instancia.Versao, instancia.Loader,
                                delegate(string t, int pct) {
                                    f.BeginInvoke((MethodInvoker)delegate { estado.Text = t; });
                                });
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = resumo;
                                atualizarInstalados.Enabled = true;
                                mostrarInstalados();
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Não deu para atualizar: " +
                                    Rede.TraduzirGeral(ex);
                                atualizarInstalados.Enabled = true;
                            });
                        }
                    });
                    th.IsBackground = true;
                    th.Start();
                };

                f.AcceptButton = procurar;
                f.Shown += delegate { procurarAgora(); };
                f.ShowDialog(this);
            }
        }
        ComboBox CaixaLoja(Form f, int x, int y, int largura, string[] itens)
        {
            ComboBox c = new ComboBox {
                Left = x, Top = y, Width = largura, Height = 34,
                DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11F),
                BackColor = Tema.Campo, ForeColor = Color.White, FlatStyle = FlatStyle.Flat };
            c.Items.AddRange(itens);
            c.SelectedIndex = 0;
            f.Controls.Add(c);
            return c;
        }

        // ----- janela base bonita para as abas -----
        Form JanelaAba(string titulo, int largura, int altura)
        {
            Form f = new Form {
                Text = titulo, ClientSize = new Size(largura, altura),
                StartPosition = FormStartPosition.CenterParent,
                BackColor = FundoEscuro, ForeColor = Color.White,
                Font = new Font("Segoe UI", 11F),
                MinimumSize = new Size(640, 480)
            };
            return f;
        }
        Label TituloAba(Form f, string texto, string subtitulo)
        {
            Label t = new Label {
                Text = texto, Left = 24, Top = 18, AutoSize = true,
                Font = new Font("Segoe UI", 20F, FontStyle.Bold), ForeColor = Color.White
            };
            f.Controls.Add(t);
            Label st = new Label {
                Text = subtitulo, Left = 26, Top = 56, Width = f.ClientSize.Width - 52,
                Height = 40, ForeColor = TextoFraco, Font = new Font("Segoe UI", 11F),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
            };
            f.Controls.Add(st);
            return st;
        }
        BotaoZim BotaoAba(Control pai, string texto, int x, int y, int largura, int altura,
            bool principal, EventHandler clique)
        {
            BotaoZim b = new BotaoZim {
                Text = texto, Left = x, Top = y, Width = largura, Height = altura,
                Principal = principal, Font = new Font("Segoe UI", 11F, FontStyle.Bold)
            };
            b.Click += clique;
            pai.Controls.Add(b);
            return b;
        }

        // ----- aba Carregadores -----
        void Carregadores()
        {
            SomClique();
            Instancia instancia = InstanciaAtual();
            string versao = VersaoDaCaixa();
            using (Form f = JanelaAba("Carregadores do ZIM Play", 860, 640))
            {
                TituloAba(f, "Carregadores",
                    "Para o Minecraft " + versao + " (instância " + instancia.Nome + "). " +
                    "Escolha um: ele entra nesta instância ou numa nova, já pronta pra jogar.");
                string[,] itens = new string[,] {
                    { "vanilla", "Sem carregador (original)", "Leve",
                      "Minecraft do jeitinho da Mojang, sem mods. O mais leve de todos." },
                    { "fabric", "Fabric", "Leve",
                      "O leve dos mods de FPS (Sodium e companhia). Existe da 1.14 pra frente. " +
                      "Na 1.12.2 ele não existe — lá é Forge + OptiFine." },
                    { "quilt", "Quilt", "Leve",
                      "Parente do Fabric, também leve, aceita quase todo mod de Fabric. Da 1.14 pra frente." },
                    { "forge", "Forge", "Pesado",
                      "O clássico dos mods grandes, existe em quase toda versão (inclusive 1.12.2 e 1.8.9). " +
                      "Pede baixar o instalador na página oficial dele; o ZIM Play percebe e instala sozinho." },
                    { "neoforge", "NeoForge", "Pesado",
                      "O Forge novo, da 1.20.2 pra frente. Instala de um clique, direto da fonte oficial dele." },
                    { "optifine", "OptiFine", "Leve",
                      "FPS e shaders, com edição Light (a mais leve) em várias versões. " +
                      "Regra deles: baixar só na página oficial. O ZIM Play percebe o download sozinho e instala." }
                };
                int y = 108;
                for (int i = 0; i < itens.GetLength(0); i++)
                {
                    string loader = itens[i, 0];
                    PainelCartao cartao = new PainelCartao {
                        Left = 24, Top = y, Width = 812, Height = 72,
                        Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
                    };
                    f.Controls.Add(cartao);
                    Label nome = new Label {
                        Text = itens[i, 1] + (instancia.Loader == loader ? "   ● nesta instância" : ""),
                        Left = 18, Top = 10, AutoSize = true,
                        Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                        ForeColor = instancia.Loader == loader ? Verde : Color.White
                    };
                    cartao.Controls.Add(nome);
                    Label peso = new Label {
                        Text = "Peso: " + itens[i, 2], Left = 620, Top = 12, Width = 170,
                        ForeColor = TextoFraco, Font = new Font("Segoe UI", 10F),
                        Anchor = AnchorStyles.Right | AnchorStyles.Top, TextAlign = ContentAlignment.MiddleRight
                    };
                    cartao.Controls.Add(peso);
                    Label desc = new Label {
                        Text = itens[i, 3], Left = 18, Top = 36, Width = 560, Height = 32,
                        ForeColor = TextoFraco, Font = new Font("Segoe UI", 10F),
                        Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
                    };
                    cartao.Controls.Add(desc);
                    string loaderCopia = loader;
                    BotaoZim usar = BotaoAba(cartao, "Usar nesta", 596, 30, 96, 36, false,
                        delegate { UsarCarregador(f, loaderCopia, versao, false); });
                    usar.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                    usar.Font = new Font("Segoe UI", 10F, FontStyle.Bold);
                    BotaoZim nova = BotaoAba(cartao, "Nova instância", 700, 30, 96, 36, false,
                        delegate { UsarCarregador(f, loaderCopia, versao, true); });
                    nova.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                    nova.Font = new Font("Segoe UI", 9.5f, FontStyle.Bold);
                    y += 82;
                }
                Label rodape = new Label {
                    Text = "Forge e OptiFine pedem baixar pela página oficial deles (é assim que eles se sustentam). " +
                           "O ZIM Play abre a página certa, percebe o arquivo na sua pasta Downloads e instala sozinho — sem redistribuir nada.",
                    Left = 26, Top = y + 2, Width = 800, Height = 36, ForeColor = TextoFraco,
                    Font = new Font("Segoe UI", 10F),
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom
                };
                f.Controls.Add(rodape);
                f.ShowDialog(this);
            }
            RecarregarInstancias();
        }

        void UsarCarregador(Form dono, string loader, string versao, bool novaInstancia)
        {
            // Avisos de existência por versão, em português, antes de qualquer download
            if ((loader == "fabric" || loader == "quilt") && !Motor.VersaoMaiorQue(versao, "1.13.2"))
            {
                MessageBox.Show("O " + (loader == "fabric" ? "Fabric" : "Quilt") +
                    " não existe para o Minecraft " + versao + " (começa na 1.14).\n\n" +
                    "Para a " + versao + ", o caminho é Forge + OptiFine. " +
                    "Ou troque a versão para 1.16.5 e use o botão Deixar leve.",
                    "Carregadores", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            if (loader == "neoforge" && !Motor.VersaoMaiorQue(versao, "1.20.1"))
            {
                MessageBox.Show("O NeoForge não existe para o Minecraft " + versao +
                    " (começa na 1.20.2).\n\nPara a " + versao + ", use Forge ou Fabric.",
                    "Carregadores", MessageBoxButtons.OK, MessageBoxIcon.Information);
                return;
            }
            Instancia alvo = InstanciaAtual();
            if (novaInstancia)
            {
                string nomePadrao = "Minecraft " + versao + " + " + NomeLoader(loader);
                string nome = PerguntarTexto("Nova instância",
                    "Nome da nova instância (já vem com " + NomeLoader(loader) + "):");
                if (nome == null) return;
                nome = nome.Trim().Length == 0 ? nomePadrao : nome.Trim();
                foreach (Instancia i in config.Instancias)
                    if (string.Equals(i.Nome, nome, StringComparison.OrdinalIgnoreCase))
                    {
                        MessageBox.Show("Já existe uma instância com esse nome.", "Carregadores");
                        return;
                    }
                alvo = new Instancia { Nome = nome, Versao = versao, Loader = loader };
                config.Instancias.Add(alvo);
                config.InstanciaAtual = config.Instancias.Count - 1;
                Directory.CreateDirectory(PastaDaInstancia(alvo));
            }
            alvo.Versao = versao;
            alvo.Loader = loader;
            SalvarConfig();
            RecarregarCombos();

            if (loader == "vanilla" || loader == "fabric" || loader == "quilt")
            {
                Avisar(NomeLoader(loader) + " ligado na instância " + alvo.Nome +
                    ". Aperte JOGAR que ele baixa e monta sozinho.", -1);
                dono.Close();
                return;
            }
            if (loader == "neoforge")
            {
                Avisar("NeoForge ligado. Na primeira vez que apertar JOGAR, ele baixa o " +
                    "instalador oficial e instala sozinho nesta instância.", -1);
                dono.Close();
                return;
            }
            if (loader == "forge")
            {
                BaixarOficialDetectando(dono, alvo, "forge", versao,
                    "https://files.minecraftforge.net/net/minecraftforge/forge/index_" + versao + ".html",
                    "O Forge pede baixar o instalador na página oficial dele " +
                    "(é o anúncio de lá que sustenta o projeto). Por isso abre o site: " +
                    "não é o ZIM Play enrolando, é a regra deles.");
                return;
            }
            if (loader == "optifine")
            {
                BaixarOficialDetectando(dono, alvo, "optifine", versao,
                    "https://optifine.net/downloads",
                    "O OptiFine proíbe outros programas de baixar ou redistribuir ele: " +
                    "o download é só na página oficial dele, é assim que eles se sustentam. " +
                    "Por isso abre o site. Mas você não precisa caçar pasta nenhuma: " +
                    "baixe lá e o ZIM Play percebe o arquivo sozinho e instala." +
                    (Motor.VersaoMaiorQue(versao, "1.12.2")
                        ? " Nesta versão ele funciona junto do Forge: instale o Forge nesta instância também."
                        : " Na " + versao + " ele funciona sozinho, sem Forge."));
                return;
            }
        }

        // Fluxo oficial sem cacar pasta: abre a pagina oficial, fica de olho
        // na pasta Downloads (e Area de Trabalho) e, quando o arquivo certo
        // termina de baixar, instala sozinho. Nada e baixado por fora da
        // regra do OptiFine/Forge: quem baixa e a pessoa, no site oficial.
        void BaixarOficialDetectando(Form dono, Instancia alvo, string loader,
            string versao, string urlOficial, string explicacao)
        {
            string nome = loader == "optifine" ? "OptiFine" : "Forge";
            // Ja baixou antes? Usa direto, sem abrir site de novo.
            string jaTem = AcharBaixado(loader, versao, DateTime.MinValue);
            if (jaTem != null &&
                MessageBox.Show("Achei este arquivo já baixado:\n" + jaTem +
                    "\n\nQuer usar ele agora, sem baixar de novo?",
                    nome + " oficial", MessageBoxButtons.YesNo,
                    MessageBoxIcon.Question) == DialogResult.Yes)
            {
                InstalarArquivoOficial(dono, alvo, loader, jaTem);
                return;
            }
            DialogResult r = MessageBox.Show(explicacao + "\n\n" +
                "1. Aperte Sim: abro a página oficial" +
                (loader == "optifine"
                    ? " — baixe o OptiFine para Minecraft " + versao +
                      " (se tiver a edição Light, ela é a mais leve)"
                    : " — baixe o instalador (Installer) recomendado para o Minecraft " + versao) +
                "\n2. Não feche esta janelinha: eu fico de olho na sua pasta Downloads\n" +
                "3. Quando o download terminar, instalo sozinho e te aviso\n\n" +
                "Já baixou em outro lugar? Aperte Não e escolha o arquivo na mão.",
                nome + " oficial", MessageBoxButtons.YesNoCancel,
                MessageBoxIcon.Information);
            if (r == DialogResult.Cancel) return;
            if (r == DialogResult.No)
            {
                EscolherInstalador(dono, alvo, loader);
                return;
            }
            DateTime comeco = DateTime.Now.AddSeconds(-5);
            try { Process.Start(urlOficial); } catch { }
            using (Form espera = JanelaAba("Esperando o " + nome + "...", 620, 380))
            {
                TituloAba(espera, "Esperando o " + nome + " baixar",
                    "Baixe na página oficial que abriu. Estou de olho na sua pasta " +
                    "Downloads: quando o arquivo do Minecraft " + versao +
                    " terminar de baixar, instalo sozinho, sem você caçar pasta.");
                Label estado = new Label {
                    Text = "Procurando na pasta Downloads...",
                    Left = 28, Top = 150, Width = 560, Height = 60,
                    Font = new Font("Segoe UI", 12F), ForeColor = Tema.Verde };
                espera.Controls.Add(estado);
                BotaoZim manual = BotaoAba(espera,
                    "Baixei em outro lugar: escolher o arquivo", 28, 250, 360, 46, false,
                    delegate {
                        espera.DialogResult = DialogResult.No;
                        espera.Close();
                    });
                BotaoZim cancelar = BotaoAba(espera, "Cancelar", 408, 250, 160, 46, false,
                    delegate {
                        espera.DialogResult = DialogResult.Cancel;
                        espera.Close();
                    });
                string achado = null;
                long tamanhoVisto = -1;
                int voltas = 0;
                System.Windows.Forms.Timer relogio = new System.Windows.Forms.Timer();
                relogio.Interval = 2000;
                relogio.Tick += delegate {
                    voltas++;
                    string candidato = AcharBaixado(loader, versao, comeco);
                    if (candidato == null)
                    {
                        estado.Text = "Procurando na pasta Downloads... (" +
                            (voltas * 2) + "s)\nBaixe o " + nome + " para Minecraft " +
                            versao + " na página oficial.";
                        tamanhoVisto = -1;
                        return;
                    }
                    long tamanho = 0;
                    try { tamanho = new FileInfo(candidato).Length; } catch { }
                    if (tamanho <= 0 || tamanho != tamanhoVisto)
                    {
                        // Ainda baixando: espera o tamanho parar de crescer.
                        tamanhoVisto = tamanho;
                        estado.Text = "Achei " + Path.GetFileName(candidato) +
                            " baixando... esperando terminar.";
                        return;
                    }
                    achado = candidato;
                    relogio.Stop();
                    espera.DialogResult = DialogResult.OK;
                    espera.Close();
                };
                espera.FormClosed += delegate { relogio.Stop(); relogio.Dispose(); };
                relogio.Start();
                DialogResult resultado = espera.ShowDialog(dono);
                if (resultado == DialogResult.OK && achado != null)
                {
                    InstalarArquivoOficial(dono, alvo, loader, achado);
                    return;
                }
                if (resultado == DialogResult.No)
                    EscolherInstalador(dono, alvo, loader);
            }
        }

        // Procura o arquivo oficial baixado: Downloads e Area de Trabalho,
        // nome com a versao certa, modificado depois do comeco da espera.
        string AcharBaixado(string loader, string versao, DateTime desde)
        {
            List<string> pastas = new List<string>();
            try
            {
                string perfil = Environment.GetFolderPath(
                    Environment.SpecialFolder.UserProfile);
                pastas.Add(Path.Combine(perfil, "Downloads"));
                pastas.Add(Environment.GetFolderPath(
                    Environment.SpecialFolder.DesktopDirectory));
            }
            catch { }
            string melhor = null;
            DateTime melhorHora = DateTime.MinValue;
            foreach (string pasta in pastas)
            {
                if (string.IsNullOrEmpty(pasta) || !Directory.Exists(pasta)) continue;
                string[] arquivos;
                try { arquivos = Directory.GetFiles(pasta, "*.jar"); }
                catch { continue; }
                foreach (string arquivo in arquivos)
                {
                    string nomeArquivo = Path.GetFileName(arquivo);
                    string minusculo = nomeArquivo.ToLowerInvariant();
                    bool combina = loader == "optifine"
                        ? minusculo.Contains("optifine") && nomeArquivo.Contains(versao)
                        : minusculo.Contains("forge") && nomeArquivo.Contains(versao) &&
                          minusculo.Contains("installer");
                    if (!combina) continue;
                    DateTime hora;
                    try { hora = File.GetLastWriteTime(arquivo); }
                    catch { continue; }
                    if (hora < desde) continue;
                    if (hora > melhorHora) { melhorHora = hora; melhor = arquivo; }
                }
            }
            return melhor;
        }

        void InstalarArquivoOficial(Form dono, Instancia alvo, string loader, string arquivo)
        {
            if (loader == "optifine")
            {
                string pastaMods = Path.Combine(PastaDaInstancia(alvo), "mods");
                Directory.CreateDirectory(pastaMods);
                string destino = Path.Combine(pastaMods, Path.GetFileName(arquivo));
                File.Copy(arquivo, destino, true);
                string perfilForge = Motor.AcharJsonPerfil(
                    Path.Combine(raiz, "loaders", Arquivos.LimparNome(alvo.Nome)), alvo.Versao);
                if (perfilForge != null) alvo.Loader = "forge";
                SalvarConfig();
                RecarregarCombos();
                Avisar("OptiFine detectado e instalado sozinho na instância " +
                    alvo.Nome + ". Aperte JOGAR.", -1);
                MessageBox.Show("Pronto! Achei o OptiFine baixado e instalei sozinho.\n\n" +
                    "Instância: " + alvo.Nome + "\nMinecraft: " + alvo.Versao +
                    "\nArquivo: " + Path.GetFileName(arquivo) +
                    "\n\nAperte JOGAR.",
                    "OptiFine instalado", MessageBoxButtons.OK,
                    MessageBoxIcon.Information);
                dono.Close();
                return;
            }
            Avisar("Forge detectado. Instalando com o instalador oficial...", 20);
            dono.Close();
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    Motor motor = new Motor(raiz, alvo, ContaAtual(), Avisar);
                    motor.JavaCaminho = config.JavaCaminho;
                    string java = motor.GarantirJavaPublico(
                        Motor.JavaNecessario(alvo.Versao, null));
                    Motor.InstalarPerfil(raiz, alvo, arquivo, java, Avisar);
                    BeginInvoke((MethodInvoker)delegate {
                        RecarregarCombos();
                        Avisar("Forge instalado na instância " + alvo.Nome +
                            ". Aperte JOGAR.", 100);
                        MessageBox.Show("Forge instalado!\n\nInstância: " + alvo.Nome +
                            "\nMinecraft: " + alvo.Versao + "\n\nAperte JOGAR.",
                            "Carregadores", MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate {
                        Erro("Não consegui instalar o Forge.", ex);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }

        string NomeLoader(string loader)
        {
            if (loader == "fabric") return "Fabric";
            if (loader == "quilt") return "Quilt";
            if (loader == "forge") return "Forge";
            if (loader == "neoforge") return "NeoForge";
            if (loader == "optifine") return "OptiFine";
            if (loader == "legacyfabric") return "Legacy Fabric";
            if (loader == "liteloader") return "LiteLoader";
            return "Original";
        }

        void EscolherInstalador(Form dono, Instancia alvo, string loader)
        {
            using (OpenFileDialog dlg = new OpenFileDialog {
                Title = loader == "optifine"
                    ? "Escolha o OptiFine que você baixou do site oficial"
                    : "Escolha o instalador do Forge que você baixou do site oficial",
                Filter = "Arquivo do Minecraft|*.jar" })
            {
                if (dlg.ShowDialog(dono) != DialogResult.OK) return;
                InstalarArquivoOficial(dono, alvo, loader, dlg.FileName);
            }
        }

        // ----- aba Configurações -----
        // ----- aba Otimização: deixar leve ou bonito em QUALQUER versão -----
        void Otimizacoes()
        {
            SomClique();
            Instancia instancia = InstanciaAtual();
            string pasta = PastaDaInstancia(instancia);
            using (Form f = JanelaAba("Otimização do ZIM Play", 860, 680))
            {
                TituloAba(f, "Otimização do jogo",
                    "Para a instância \"" + instancia.Nome + "\" (Minecraft " +
                    instancia.Versao + "), em qualquer versão. Leve deixa o jogo " +
                    "mais feio, mas roda bem melhor em PC fraco. Nada aqui apaga mundos, " +
                    "e dá para voltar atrás.");
                Dictionary<string, string> atuais = Otimizacao.LerOpcoes(pasta);

                // --- perfis prontos ---
                string[] perfis = new string[] { "leve", "equilibrado", "bonito" };
                string[] titulosPerfil = new string[] {
                    "LEVE\nroda liso em PC fraco",
                    "EQUILIBRADO\nbonito sem pesar",
                    "BONITO\ncapricho, pede PC forte" };
                BotaoZim[] botoesPerfil = new BotaoZim[3];
                string perfilEscolhido = instancia.PerfilGrafico;
                Action pintarPerfis = delegate {
                    for (int i = 0; i < 3; i++)
                    {
                        botoesPerfil[i].Principal = perfis[i] == perfilEscolhido;
                        botoesPerfil[i].Ativo = perfis[i] == perfilEscolhido;
                        botoesPerfil[i].Invalidate();
                    }
                };

                // --- ajuste fino ---
                int y = 252;
                Func<string, string[], int, ComboBox> linhaOpcao =
                    delegate(string titulo, string[] opcoes, int escolhido)
                {
                    Label t = new Label {
                        Text = titulo, Left = 28, Top = y + 6, Width = 430, Height = 28,
                        Font = new Font("Segoe UI", 11F, FontStyle.Bold)
                    };
                    f.Controls.Add(t);
                    ComboBox caixa = new ComboBox {
                        Left = 480, Top = y, Width = 352, Height = 34,
                        DropDownStyle = ComboBoxStyle.DropDownList,
                        Font = new Font("Segoe UI", 11F), BackColor = Tema.Campo,
                        ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
                        Anchor = AnchorStyles.Right | AnchorStyles.Top
                    };
                    foreach (string o in opcoes) caixa.Items.Add(o);
                    caixa.SelectedIndex = Math.Max(0, Math.Min(escolhido, opcoes.Length - 1));
                    f.Controls.Add(caixa);
                    y += 46;
                    return caixa;
                };
                Func<string, int, int> numeroAtual = delegate(string chave, int padrao)
                {
                    string valor;
                    int n;
                    if (atuais.TryGetValue(chave, out valor) && int.TryParse(valor, out n))
                        return n;
                    return padrao;
                };
                Func<string, bool, bool> simAtual = delegate(string chave, bool padrao)
                {
                    string valor;
                    if (atuais.TryGetValue(chave, out valor))
                        return valor == "true" || valor == "1";
                    return padrao;
                };

                int[] distancias = new int[] { 2, 4, 6, 8, 10, 12, 16 };
                int distAtual = numeroAtual("renderDistance", 8);
                int distEscolhida = 3;
                for (int i = 0; i < distancias.Length; i++)
                    if (distancias[i] <= distAtual) distEscolhida = i;
                ComboBox caixaDistancia = linhaOpcao(
                    "Ver longe (distância de visão): menor = bem mais leve",
                    new string[] { "2 pedaços (mínimo)", "4 pedaços (leve)", "6 pedaços",
                        "8 pedaços (normal)", "10 pedaços", "12 pedaços (bonito)",
                        "16 pedaços (muito bonito e pesado)" }, distEscolhida);
                ComboBox caixaGraficos = linhaOpcao("Gráficos:",
                    new string[] { "Rápido (mais leve)", "Bonito", "Muito bonito (pesado)" },
                    numeroAtual("graphicsMode", simAtual("fancyGraphics", true) ? 1 : 0));
                ComboBox caixaParticulas = linhaOpcao("Partículas (fumaça, brilho, chuva):",
                    new string[] { "Todas", "Poucas", "Mínimas (mais leve)" },
                    numeroAtual("particles", 0));
                ComboBox caixaNuvens = linhaOpcao("Nuvens:",
                    new string[] { "Ligadas", "Desligadas (mais leve)" },
                    simAtual("clouds", true) ? 0 : 1);
                ComboBox caixaSombras = linhaOpcao("Sombras dos bichos e do personagem:",
                    new string[] { "Ligadas", "Desligadas (mais leve)" },
                    simAtual("entityShadows", true) ? 0 : 1);
                int[] fpsValores = new int[] { 30, 60, 120, 260 };
                int fpsAtual = numeroAtual("maxFps", 120);
                int fpsEscolhido = 2;
                for (int i = 0; i < fpsValores.Length; i++)
                    if (fpsValores[i] <= fpsAtual) fpsEscolhido = i;
                ComboBox caixaFps = linhaOpcao("FPS máximo:",
                    new string[] { "30 (economiza o PC)", "60 (leve e liso)",
                        "120", "Sem limite" }, fpsEscolhido);
                ComboBox caixaVsync = linhaOpcao("Sincronia vertical (tira o corte na tela):",
                    new string[] { "Desligada (mais FPS)", "Ligada (imagem firme)" },
                    simAtual("enableVsync", false) ? 1 : 0);
                int[] valoresMemoria = new int[] { 0, 1024, 1536, 2048, 3072, 4096 };
                ComboBox caixaMemoria = linhaOpcao("Memória do jogo (RAM):",
                    new string[] { "Automático (recomendado)", "1024 MB", "1536 MB",
                        "2048 MB", "3072 MB", "4096 MB" },
                    Math.Max(0, Array.IndexOf(valoresMemoria, config.MemoriaMB)));

                // Clicar num perfil já arruma o ajuste fino junto, para a
                // pessoa ver exatamente o que vai mudar antes de aplicar.
                bool ajustando = false;
                Action<string> mostrarPerfil = delegate(string perfil)
                {
                    ajustando = true;
                    Dictionary<string, string> v = Otimizacao.ValoresDoPerfil(perfil);
                    int dist = int.Parse(v["renderDistance"]);
                    for (int i = 0; i < distancias.Length; i++)
                        if (distancias[i] == dist) caixaDistancia.SelectedIndex = i;
                    caixaGraficos.SelectedIndex = int.Parse(v["graphicsMode"]);
                    caixaParticulas.SelectedIndex = int.Parse(v["particles"]);
                    caixaNuvens.SelectedIndex = v["clouds"] == "true" ? 0 : 1;
                    caixaSombras.SelectedIndex = v["entityShadows"] == "true" ? 0 : 1;
                    int fps = int.Parse(v["maxFps"]);
                    for (int i = 0; i < fpsValores.Length; i++)
                        if (fpsValores[i] == fps) caixaFps.SelectedIndex = i;
                    caixaVsync.SelectedIndex = v["enableVsync"] == "true" ? 1 : 0;
                    ajustando = false;
                };
                for (int i = 0; i < 3; i++)
                {
                    int indice = i;
                    botoesPerfil[i] = BotaoAba(f, titulosPerfil[i],
                        28 + i * 272, 112, 256, 66, false, delegate {
                            perfilEscolhido = perfis[indice];
                            pintarPerfis();
                            mostrarPerfil(perfilEscolhido);
                        });
                    botoesPerfil[i].Font = new Font("Segoe UI", 12F, FontStyle.Bold);
                }
                Label dicaPerfil = new Label {
                    Text = "Toque num perfil e veja o ajuste fino mudar junto. " +
                        "Depois aperte Aplicar. Vale para esta instância, em qualquer " +
                        "versão, e combina com o pacote leve e com OptiFine.",
                    Left = 28, Top = 188, Width = 804, Height = 44,
                    ForeColor = TextoFraco, Font = new Font("Segoe UI", 11F),
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top
                };
                f.Controls.Add(dicaPerfil);
                pintarPerfis();
                if (perfilEscolhido == "leve" || perfilEscolhido == "equilibrado" ||
                    perfilEscolhido == "bonito")
                    mostrarPerfil(perfilEscolhido);

                // Mexer no ajuste fino na mão vira "personalizado".
                EventHandler virouPersonalizado = delegate {
                    if (ajustando) return;
                    if (perfilEscolhido != "personalizado")
                    {
                        perfilEscolhido = "personalizado";
                        pintarPerfis();
                    }
                };
                caixaDistancia.SelectedIndexChanged += virouPersonalizado;
                caixaGraficos.SelectedIndexChanged += virouPersonalizado;
                caixaParticulas.SelectedIndexChanged += virouPersonalizado;
                caixaNuvens.SelectedIndexChanged += virouPersonalizado;
                caixaSombras.SelectedIndexChanged += virouPersonalizado;
                caixaFps.SelectedIndexChanged += virouPersonalizado;
                caixaVsync.SelectedIndexChanged += virouPersonalizado;

                BotaoZim aplicar = BotaoAba(f, "Aplicar nesta instância",
                    28, f.ClientSize.Height - 64, 300, 46, true, delegate {
                    try
                    {
                        Dictionary<string, string> valores =
                            (perfilEscolhido == "leve" || perfilEscolhido == "equilibrado" ||
                             perfilEscolhido == "bonito")
                                ? Otimizacao.ValoresDoPerfil(perfilEscolhido)
                                : new Dictionary<string, string>();
                        int dist = distancias[caixaDistancia.SelectedIndex];
                        valores["renderDistance"] = dist.ToString();
                        valores["simulationDistance"] =
                            Math.Max(4, dist - 2).ToString();
                        valores["graphicsMode"] = caixaGraficos.SelectedIndex.ToString();
                        valores["fancyGraphics"] =
                            caixaGraficos.SelectedIndex > 0 ? "true" : "false";
                        valores["particles"] = caixaParticulas.SelectedIndex.ToString();
                        valores["clouds"] = caixaNuvens.SelectedIndex == 0 ? "true" : "false";
                        valores["entityShadows"] =
                            caixaSombras.SelectedIndex == 0 ? "true" : "false";
                        valores["maxFps"] = fpsValores[caixaFps.SelectedIndex].ToString();
                        valores["enableVsync"] =
                            caixaVsync.SelectedIndex == 1 ? "true" : "false";
                        Otimizacao.AplicarValores(pasta, valores);
                        config.MemoriaMB = valoresMemoria[caixaMemoria.SelectedIndex];
                        instancia.PerfilGrafico =
                            string.IsNullOrEmpty(perfilEscolhido)
                                ? "personalizado" : perfilEscolhido;
                        SalvarConfig();
                        string nomePerfil =
                            instancia.PerfilGrafico == "leve" ? "LEVE" :
                            instancia.PerfilGrafico == "bonito" ? "BONITO" :
                            instancia.PerfilGrafico == "equilibrado" ? "EQUILIBRADO" :
                            "personalizado";
                        Avisar("Otimização " + nomePerfil + " aplicada na instância " +
                            instancia.Nome + ". Aperte JOGAR e sinta a diferença.", 100);
                        MessageBox.Show("Pronto! Otimização " + nomePerfil +
                            " aplicada na instância \"" + instancia.Nome +
                            "\" (Minecraft " + instancia.Versao + ").\n\n" +
                            "Vale na próxima vez que abrir o jogo. Seus mundos " +
                            "não foram tocados, e em Otimização dá para voltar " +
                            "atrás quando quiser.",
                            "Otimização", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        f.Close();
                    }
                    catch (Exception ex) { Erro("Não consegui aplicar a otimização.", ex); }
                });
                aplicar.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
                BotaoZim voltar = BotaoAba(f, "Voltar ao que estava",
                    344, f.ClientSize.Height - 64, 240, 46, false, delegate {
                    try
                    {
                        Otimizacao.VoltarAtras(pasta);
                        instancia.PerfilGrafico = "";
                        SalvarConfig();
                        Avisar("Opções do jogo voltaram ao que estavam antes.", -1);
                        MessageBox.Show("Pronto, as opções do jogo voltaram ao " +
                            "que estavam antes da primeira otimização.",
                            "Otimização", MessageBoxButtons.OK, MessageBoxIcon.Information);
                        f.Close();
                    }
                    catch (Exception ex) { Erro("Não consegui voltar atrás.", ex); }
                });
                voltar.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
                voltar.Enabled = Otimizacao.TemCopia(pasta);
                BotaoZim fechar = BotaoAba(f, "Fechar",
                    f.ClientSize.Width - 188, f.ClientSize.Height - 64, 160, 46, false,
                    delegate { f.Close(); });
                fechar.Anchor = AnchorStyles.Right | AnchorStyles.Bottom;
                f.ShowDialog(this);
            }
        }

        void Configuracoes()
        {
            SomClique();
            using (Form f = JanelaAba("Configurações do ZIM Play", 760, 660))
            {
                TituloAba(f, "Configurações",
                    "Tudo salvo na hora, em português. Mexa sem medo: nada aqui apaga mundos.");
                int y = 112;
                Func<string, string, int> linha = delegate(string titulo, string ajuda)
                {
                    Label t = new Label {
                        Text = titulo, Left = 28, Top = y, AutoSize = true,
                        Font = new Font("Segoe UI", 12F, FontStyle.Bold)
                    };
                    f.Controls.Add(t);
                    Label a = new Label {
                        Text = ajuda, Left = 28, Top = y + 24, Width = 430, Height = 30,
                        ForeColor = TextoFraco, Font = new Font("Segoe UI", 10F)
                    };
                    f.Controls.Add(a);
                    int topo = y;
                    y += 62;
                    return topo;
                };

                int topoMemoria = linha("Memória do jogo (RAM)",
                    "Automático escolhe pelo tamanho do seu PC. PC fraco: 1024 ou 1536 MB.");
                ComboBox memoria = new ComboBox {
                    Left = 480, Top = topoMemoria + 6, Width = 240, Height = 34,
                    DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11F),
                    BackColor = Tema.Campo, ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
                    Anchor = AnchorStyles.Right | AnchorStyles.Top
                };
                int[] valoresMemoria = new int[] { 0, 1024, 1536, 2048, 3072, 4096, 6144, 8192 };
                foreach (int v in valoresMemoria)
                    memoria.Items.Add(v == 0 ? "Automático (recomendado)" : v + " MB");
                memoria.SelectedIndex = Math.Max(0, Array.IndexOf(valoresMemoria, config.MemoriaMB));
                memoria.SelectedIndexChanged += delegate {
                    config.MemoriaMB = valoresMemoria[memoria.SelectedIndex]; SalvarConfig();
                };
                f.Controls.Add(memoria);

                int topoJava = linha("Java",
                    "Automático baixa o Java certo de cada versão. Só mexa se já tiver um Java seu.");
                TextBox java = new TextBox {
                    Left = 480, Top = topoJava + 4, Width = 170, Height = 30,
                    Text = config.JavaCaminho, Font = new Font("Segoe UI", 10F),
                    BackColor = Tema.Campo, ForeColor = Color.White,
                    Anchor = AnchorStyles.Right | AnchorStyles.Top
                };
                f.Controls.Add(java);
                BotaoZim procurarJava = BotaoAba(f, "Procurar", 656, topoJava + 2, 76, 34, false,
                    delegate {
                        using (OpenFileDialog dlg = new OpenFileDialog {
                            Title = "Escolha o javaw.exe do seu Java",
                            Filter = "Java|javaw.exe;java.exe" })
                        {
                            if (dlg.ShowDialog(f) == DialogResult.OK)
                            {
                                java.Text = dlg.FileName;
                                config.JavaCaminho = dlg.FileName;
                                SalvarConfig();
                            }
                        }
                    });
                procurarJava.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                java.TextChanged += delegate {
                    config.JavaCaminho = java.Text.Trim(); SalvarConfig();
                };

                bool ehInstalado = File.Exists(Path.Combine(
                    AppDomain.CurrentDomain.BaseDirectory, "zimplay-instalado.txt"));
                int topoPasta = linha("Pasta do jogo e dos dados",
                    (ehInstalado
                        ? "Versão instalável: fica no %AppData%\\ZIMPlay, o lugar de sempre. "
                        : "Versão portátil: fica do lado do programa, levou a pasta levou tudo. ") +
                    raiz);
                BotaoZim abrirPasta = BotaoAba(f, "Abrir pasta", 480, topoPasta + 4, 120, 36, false,
                    delegate { try { Process.Start(raiz); } catch { } });
                abrirPasta.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                BotaoZim trocarPasta = BotaoAba(f, "Trocar pasta", 608, topoPasta + 4, 124, 36, false,
                    delegate {
                        using (FolderBrowserDialog dlg = new FolderBrowserDialog {
                            Description = "Escolha a nova pasta de dados do ZIM Play (vale ao reabrir)" })
                        {
                            if (dlg.ShowDialog(f) != DialogResult.OK) return;
                            try
                            {
                                string nova = Path.Combine(dlg.SelectedPath, "ZIMPlay-dados");
                                Directory.CreateDirectory(nova);
                                string configNova = Path.Combine(nova, "zimplay.json");
                                if (!File.Exists(configNova) && File.Exists(caminhoConfig))
                                    File.Copy(caminhoConfig, configNova);
                                File.WriteAllText(Path.Combine(
                                    AppDomain.CurrentDomain.BaseDirectory, "zimplay-pasta.txt"), nova);
                                MessageBox.Show("Pasta trocada para:\n" + nova +
                                    "\n\nVale quando você fechar e abrir o ZIM Play de novo. " +
                                    "Seus mundos continuam na pasta antiga; copie a pasta " +
                                    "\"jogo\" e \"instancias\" se quiser levar tudo.",
                                    "Configurações", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            catch (Exception ex) { Erro("Não consegui trocar a pasta.", ex); }
                        }
                    });
                trocarPasta.Anchor = AnchorStyles.Right | AnchorStyles.Top;

                int topoVisual = linha("Papel de fundo e sons",
                    "Sua imagem atrás do launcher (encolhida sozinha) e clique com som leve.");
                BotaoZim papel = BotaoAba(f, "Trocar imagem", 480, topoVisual + 4, 124, 36, false,
                    delegate { TrocarPapelDeFundo(); });
                papel.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                BotaoZim tirarPapel = BotaoAba(f, "Tirar imagem", 612, topoVisual + 4, 120, 36, false,
                    delegate {
                        config.PapelDeFundo = ""; SalvarConfig(); AplicarPapelDeFundo();
                    });
                tirarPapel.Anchor = AnchorStyles.Right | AnchorStyles.Top;

                CheckBox sons = new CheckBox {
                    Text = "Sons leves ao clicar", Left = 28, Top = y, Width = 300, Height = 28,
                    Checked = config.Sons, ForeColor = Color.White, BackColor = Color.Transparent
                };
                sons.CheckedChanged += delegate { config.Sons = sons.Checked; SalvarConfig(); SomClique(); };
                f.Controls.Add(sons);
                CheckBox fechar = new CheckBox {
                    Text = "Fechar o ZIM Play quando o jogo abrir", Left = 340, Top = y,
                    Width = 380, Height = 28, Checked = config.FecharAoAbrir,
                    ForeColor = Color.White, BackColor = Color.Transparent
                };
                fechar.CheckedChanged += delegate {
                    config.FecharAoAbrir = fechar.Checked;
                    fecharAoAbrir.Checked = fechar.Checked;
                    SalvarConfig();
                };
                f.Controls.Add(fechar);
                y += 36;
                CheckBox conferir = new CheckBox {
                    Text = "Conferir atualização ao abrir (só avisa, nunca baixa sozinho)",
                    Left = 28, Top = y, Width = 520, Height = 28,
                    Checked = config.ConferirAtualizacaoAoAbrir,
                    ForeColor = Color.White, BackColor = Color.Transparent
                };
                conferir.CheckedChanged += delegate {
                    config.ConferirAtualizacaoAoAbrir = conferir.Checked; SalvarConfig();
                };
                f.Controls.Add(conferir);
                CheckBox avisos = new CheckBox {
                    Text = "Avisos na tela", Left = 560, Top = y, Width = 170, Height = 28,
                    Checked = config.Avisos, ForeColor = Color.White, BackColor = Color.Transparent
                };
                avisos.CheckedChanged += delegate { config.Avisos = avisos.Checked; SalvarConfig(); };
                f.Controls.Add(avisos);
                y += 44;

                int topoIdioma = linha("Idioma",
                    "Por enquanto só português, do jeitinho que você pediu. Outros idiomas depois.");
                ComboBox idioma = new ComboBox {
                    Left = 480, Top = topoIdioma + 6, Width = 252, Height = 34,
                    DropDownStyle = ComboBoxStyle.DropDownList, Font = new Font("Segoe UI", 11F),
                    BackColor = Tema.Campo, ForeColor = Color.White, FlatStyle = FlatStyle.Flat,
                    Anchor = AnchorStyles.Right | AnchorStyles.Top
                };
                idioma.Items.Add("Português (Brasil)");
                idioma.SelectedIndex = 0;
                idioma.SelectedIndexChanged += delegate {
                    config.Idioma = idioma.SelectedItem.ToString(); SalvarConfig();
                };
                f.Controls.Add(idioma);

                BotaoZim otimizar = BotaoAba(f, "Otimização do jogo",
                    28, f.ClientSize.Height - 64, 240, 44, false,
                    delegate { f.Close(); Otimizacoes(); });
                otimizar.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
                BotaoZim atualizar = BotaoAba(f, "Conferir atualização",
                    284, f.ClientSize.Height - 64, 240, 44, true,
                    delegate { f.Close(); Atualizar(); });
                atualizar.Anchor = AnchorStyles.Left | AnchorStyles.Bottom;
                Label versao = new Label {
                    Text = "ZIM Play " + Program.VersaoLauncher + " — feito com ajuda de IA, " +
                           "sem anúncio e sem rastreio.",
                    Left = 330, Top = f.ClientSize.Height - 52, Width = 400, Height = 28,
                    ForeColor = TextoFraco, Font = new Font("Segoe UI", 10F),
                    Anchor = AnchorStyles.Right | AnchorStyles.Bottom,
                    TextAlign = ContentAlignment.MiddleRight
                };
                f.Controls.Add(versao);
                f.ShowDialog(this);
            }
        }

        void TrocarPapelDeFundo()
        {
            using (OpenFileDialog dlg = new OpenFileDialog {
                Title = "Escolha uma imagem para o fundo",
                Filter = "Imagens|*.jpg;*.jpeg;*.png;*.bmp" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                try
                {
                    using (Bitmap original = new Bitmap(dlg.FileName))
                    {
                        int largura = Math.Min(1100, original.Width);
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
                    Avisar("Papel de fundo trocado, já encolhido para não pesar.", -1);
                }
                catch (Exception ex) { Erro("Não consegui usar essa imagem.", ex); }
            }
        }

        // ----- aba Mods e reparo (refeita, organizada) -----
        void ModsEReparo()
        {
            SomClique();
            Instancia instancia = InstanciaAtual();
            string pastaMods = Path.Combine(PastaDaInstancia(instancia), "mods");
            Directory.CreateDirectory(pastaMods);
            using (Form f = JanelaAba("Mods e reparo do ZIM Play", 820, 600))
            {
                TituloAba(f, "Mods e reparo",
                    "Instância " + instancia.Nome + " — Minecraft " + instancia.Versao +
                    " com " + NomeLoader(instancia.Loader) + ".");
                ListBox lista = new ListBox {
                    Left = 24, Top = 112, Width = 500, Height = 380,
                    Font = new Font("Segoe UI", 11F),
                    BackColor = Color.FromArgb(16, 28, 48), ForeColor = Color.White,
                    Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom
                };
                f.Controls.Add(lista);
                Action recarregar = delegate {
                    lista.Items.Clear();
                    string[] jars = Directory.GetFiles(pastaMods, "*.jar");
                    if (jars.Length == 0)
                        lista.Items.Add("(nenhum mod nesta instância ainda)");
                    foreach (string jar in jars)
                        lista.Items.Add(Path.GetFileName(jar) + "  (" +
                            Arquivos.TamanhoBonito(new FileInfo(jar).Length) + ")");
                    if (lista.Items.Count > 0) lista.SelectedIndex = 0;
                };
                recarregar();
                Label estado = new Label {
                    Text = "Mod tem que ser da mesma versão e do mesmo carregador do jogo.",
                    Left = 24, Top = 504, Width = 500, Height = 40, ForeColor = TextoFraco,
                    Font = new Font("Segoe UI", 10F),
                    Anchor = AnchorStyles.Left | AnchorStyles.Bottom
                };
                f.Controls.Add(estado);

                int bx = 548, bw = 248;
                BotaoZim reparo = BotaoAba(f, "Reparo (baixar o que quebrou)", bx, 112, bw, 46, true,
                    delegate { f.Close(); Reparar(); });
                reparo.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                reparo.Font = new Font("Segoe UI", 10.5f, FontStyle.Bold);
                BotaoZim conferir = BotaoAba(f, "Conferir mods instalados", bx, 168, bw, 46, false,
                    delegate {
                        List<string> avisosMods = ConferirMods(instancia);
                        MessageBox.Show(avisosMods.Count == 0
                            ? "Nenhum problema achado nos mods desta instância. Pode jogar tranquilo."
                            : "Achei isto:\n\n- " + string.Join("\n- ", avisosMods.ToArray()),
                            "Conferir mods", MessageBoxButtons.OK,
                            avisosMods.Count == 0 ? MessageBoxIcon.Information : MessageBoxIcon.Warning);
                    });
                conferir.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                BotaoZim loja = BotaoAba(f, "Loja de mods (Modrinth)", bx, 224, bw, 46, false,
                    delegate { f.Close(); LojaMods(); });
                loja.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                BotaoZim colocar = BotaoAba(f, "Colocar mod baixado (.jar)", bx, 280, bw, 46, false,
                    delegate {
                        using (OpenFileDialog dlg = new OpenFileDialog {
                            Title = "Escolha o arquivo .jar do mod",
                            Filter = "Mod do Minecraft|*.jar" })
                        {
                            if (dlg.ShowDialog(f) != DialogResult.OK) return;
                            File.Copy(dlg.FileName,
                                Path.Combine(pastaMods, Path.GetFileName(dlg.FileName)), true);
                            recarregar();
                            estado.Text = "Mod colocado: " + Path.GetFileName(dlg.FileName) +
                                ". Confira se ele é da versão " + instancia.Versao +
                                " e do " + NomeLoader(instancia.Loader) + ".";
                        }
                    });
                colocar.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                BotaoZim remover = BotaoAba(f, "Remover mod escolhido", bx, 336, bw, 46, false,
                    delegate {
                        if (lista.SelectedIndex < 0) return;
                        string[] jars = Directory.GetFiles(pastaMods, "*.jar");
                        if (lista.SelectedIndex >= jars.Length) return;
                        string nome = Path.GetFileName(jars[lista.SelectedIndex]);
                        if (MessageBox.Show("Remover o mod \"" + nome + "\" desta instância?",
                            "Mods e reparo", MessageBoxButtons.YesNo,
                            MessageBoxIcon.Question) != DialogResult.Yes) return;
                        File.Delete(jars[lista.SelectedIndex]);
                        recarregar();
                        estado.Text = "Mod removido: " + nome;
                    });
                remover.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                BotaoZim abrir = BotaoAba(f, "Abrir pasta de mods", bx, 392, bw, 46, false,
                    delegate { try { Process.Start(pastaMods); } catch { } });
                abrir.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                BotaoZim optifine = BotaoAba(f, "OptiFine (site oficial)", bx, 448, bw, 46, false,
                    delegate { f.Close(); Carregadores(); });
                optifine.Anchor = AnchorStyles.Right | AnchorStyles.Top;
                f.ShowDialog(this);
            }
        }

        void Reparar()
        {
            Instancia instancia = InstanciaAtual();
            jogar.Enabled = false;
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    GarantirLoginValido();
                    Motor motor = new Motor(raiz, instancia, ContaAtual(), Avisar);
                    motor.MemoriaMB = config.MemoriaMB;
                    motor.JavaCaminho = config.JavaCaminho;
                    motor.Reparar = true;
                    motor.SomenteConferir = true;
                    motor.PrepararEAbrir();
                    BeginInvoke((MethodInvoker)delegate {
                        jogar.Enabled = true;
                        MessageBox.Show("Reparo pronto: conferi tudo e baixei de novo só o que estava quebrado.\n" +
                            "Seus mundos continuam do mesmo jeito.",
                            "Reparo", MessageBoxButtons.OK, MessageBoxIcon.Information);
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate {
                        jogar.Enabled = true;
                        Erro("O reparo não deu certo.", ex);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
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
            if (manual) Avisar("Conferindo se tem atualização nova...", 10);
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
                                Avisar("Você já está na versão mais nova (" +
                                    Program.VersaoLauncher + ").", 100);
                                MessageBox.Show("Você já está na versão mais nova do ZIM Play: " +
                                    Program.VersaoLauncher + ".\nNada para atualizar.",
                                    "Atualizar", MessageBoxButtons.OK, MessageBoxIcon.Information);
                            }
                            return;
                        }
                        atualizacaoDisponivel = info;
                        textoAtualizacao.Text = "Tem atualização nova do ZIM Play: " + info.Versao +
                            "  (a sua e " + Program.VersaoLauncher + ")";
                        faixaAtualizacao.Visible = true;
                        faixaAtualizacao.BringToFront();
                        botaoAtualizar.Text = "Atualizar (nova!)";
                        botaoAtualizar.BackColor = Verde;
                        botaoAtualizar.ForeColor = Color.FromArgb(6, 32, 24);
                        Avisar("Tem atualização nova: " + info.Versao +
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
                            Avisar("Não consegui conferir a atualização.", -1);
                            Erro("Não consegui conferir se tem atualização. " +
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
                janela.Text = "Atualização do ZIM Play";
                janela.Width = 640; janela.Height = 520;
                janela.StartPosition = FormStartPosition.CenterParent;
                janela.BackColor = FundoEscuro;
                janela.ForeColor = Color.White;
                janela.Font = new Font("Segoe UI", 11F);
                janela.MinimizeBox = false; janela.MaximizeBox = false;

                Label titulo = new Label {
                    Text = "Tem atualização nova do ZIM Play!",
                    Left = 24, Top = 18, AutoSize = true,
                    Font = new Font("Segoe UI", 18F, FontStyle.Bold), ForeColor = Verde
                };
                janela.Controls.Add(titulo);
                Label versoes = new Label {
                    Text = "Versão nova: " + info.Versao + "     A sua: " + Program.VersaoLauncher,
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
                    Text = "Nada e baixado sozinho. Seus mundos, contas e ajustes não são apagados.",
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
                    Avisar("Tudo bem. A atualização fica esperando no botão Atualizar.", -1);
                    return;
                }
            }
            BaixarAtualizacao(info);
        }

        void BaixarAtualizacao(InfoAtualizacao info)
        {
            jogar.Enabled = false;
            botaoAtualizar.Enabled = false;
            Avisar("Baixando a atualização " + info.Versao + "...", 0);
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    Atualizador.BaixarETrocar(info, Avisar);
                    BeginInvoke((MethodInvoker)delegate {
                        // A versao nova ja abriu; esta antiga fecha de verdade
                        // (processo inteiro, nao so a janela), para nao ficar
                        // duas versoes abertas. A nova apaga o arquivo antigo
                        // ao abrir (LimparRestos), deixando um ZIMPlay.exe so.
                        Close();
                        Application.Exit();
                        Environment.Exit(0);
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate {
                        jogar.Enabled = true;
                        botaoAtualizar.Enabled = true;
                        Avisar("A atualização não deu certo. Você continua na versão " +
                            Program.VersaoLauncher + ".", -1);
                        Erro("Não consegui atualizar. A versão atual continua funcionando " +
                            "e seus mundos não foram apagados. Tente de novo depois.", ex);
                    });
                }
            });
            th.IsBackground = true;
            th.Start();
        }
    }
}
