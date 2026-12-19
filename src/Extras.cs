// ZIM Play 6.0.0 — "tudo que dá pra fazer" da auditoria com os outros
// launchers, em telas novas sem mexer no atualizador que já funciona:
// modpacks .mrpack, data packs, fotinha de cada mod na loja e nos
// instalados, ligar/desligar mod, duplicar instância com foto e grupo,
// memória/Java por instância, log do jogo explicado, capturas, mundos,
// servidores com ping, temas, galeria de skins e capas, controles,
// carregadores antigos, importar de mais launchers, exportar .mrpack,
// backup automático e Discord (preparado, depende do ID do aplicativo).
using System;
using System.Collections;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.IO;
using System.IO.Compression;
using System.IO.Pipes;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Windows.Forms;

namespace ZimPlay
{
    // ---------- fotinha de cada mod (leve, com cache e reserva bonita) ----------
    // O Modrinth manda a foto em WebP na busca, que o Windows 7 não abre.
    // O endereço da foto original (PNG) vem nos detalhes do projeto.
    // Buscamos em segundo plano, guardamos em cache no disco e mostramos
    // uma reserva desenhada (letra do mod) enquanto não chega ou se não há.
    static class IconesMod
    {
        static readonly Dictionary<string, Image> Cache =
            new Dictionary<string, Image>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> Pedindo =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        static readonly HashSet<string> SemFoto =
            new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        public static string PastaCache = "";

        public static Image Pegar(string slug, string titulo, Action avisarMudou)
        {
            if (string.IsNullOrEmpty(slug)) return Reserva(titulo);
            lock (Cache)
            {
                Image img;
                if (Cache.TryGetValue(slug, out img)) return img;
            }
            string arquivo = string.IsNullOrEmpty(PastaCache) ? null :
                Path.Combine(PastaCache, Arquivos.LimparNome(slug) + ".png");
            if (arquivo != null && File.Exists(arquivo))
            {
                try
                {
                    using (FileStream fs = File.OpenRead(arquivo))
                    using (Image original = Image.FromStream(fs))
                    {
                        Image copia = new Bitmap(original);
                        lock (Cache) Cache[slug] = copia;
                        return copia;
                    }
                }
                catch { try { File.Delete(arquivo); } catch { } }
            }
            bool pedir = false;
            lock (Pedindo)
            {
                if (!Pedindo.Contains(slug) && !SemFoto.Contains(slug))
                { Pedindo.Add(slug); pedir = true; }
            }
            if (pedir)
            {
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        Modrinth.Resultado d = Modrinth.Detalhes(slug, "mod");
                        if (string.IsNullOrEmpty(d.IconeUrl))
                        {
                            lock (Pedindo) { Pedindo.Remove(slug); SemFoto.Add(slug); }
                            return;
                        }
                        byte[] dados;
                        using (WebClient wc = Rede.Novo())
                            dados = wc.DownloadData(d.IconeUrl);
                        using (MemoryStream ms = new MemoryStream(dados))
                        using (Image original = Image.FromStream(ms))
                        {
                            Bitmap pequena = new Bitmap(48, 48);
                            using (Graphics g = Graphics.FromImage(pequena))
                            {
                                g.InterpolationMode =
                                    InterpolationMode.HighQualityBicubic;
                                g.DrawImage(original, 0, 0, 48, 48);
                            }
                            lock (Cache) Cache[slug] = pequena;
                            if (arquivo != null)
                            {
                                try
                                {
                                    Directory.CreateDirectory(PastaCache);
                                    pequena.Save(arquivo,
                                        System.Drawing.Imaging.ImageFormat.Png);
                                }
                                catch { }
                            }
                        }
                        lock (Pedindo) Pedindo.Remove(slug);
                        if (avisarMudou != null) avisarMudou();
                    }
                    catch
                    {
                        lock (Pedindo) { Pedindo.Remove(slug); SemFoto.Add(slug); }
                    }
                });
                th.IsBackground = true;
                th.Start();
            }
            return Reserva(titulo);
        }

        static readonly Dictionary<string, Image> Reservas =
            new Dictionary<string, Image>();
        public static Image Reserva(string titulo)
        {
            string letra = string.IsNullOrEmpty(titulo) ? "?" :
                titulo.Trim().Substring(0, 1).ToUpperInvariant();
            lock (Reservas)
            {
                Image img;
                if (Reservas.TryGetValue(letra, out img)) return img;
                Bitmap b = new Bitmap(48, 48);
                using (Graphics g = Graphics.FromImage(b))
                {
                    g.SmoothingMode = SmoothingMode.AntiAlias;
                    using (GraphicsPath caminho = Desenho.Arredondado(
                        new Rectangle(1, 1, 46, 46), 10))
                    using (LinearGradientBrush fundo = new LinearGradientBrush(
                        new Rectangle(0, 0, 48, 48), Tema.CartaoClaro, Tema.Cartao, 90f))
                        g.FillPath(fundo, caminho);
                    using (Pen borda = new Pen(Tema.Borda))
                    using (GraphicsPath caminho = Desenho.Arredondado(
                        new Rectangle(1, 1, 46, 46), 10))
                        g.DrawPath(borda, caminho);
                    TextRenderer.DrawText(g, letra,
                        new Font("Segoe UI", 20F, FontStyle.Bold),
                        new Rectangle(0, 0, 48, 48), Tema.Verde,
                        TextFormatFlags.HorizontalCenter |
                        TextFormatFlags.VerticalCenter);
                }
                Reservas[letra] = b;
                return b;
            }
        }
    }

    // ---------- log do jogo, guardado e explicado em português ----------
    static class LogJogo
    {
        static readonly object Trava = new object();
        public static string UltimoArquivo = "";

        public static void Comecar(Process jogo, string pastaJogo)
        {
            try
            {
                string pastaLogs = Path.Combine(pastaJogo, "logs");
                Directory.CreateDirectory(pastaLogs);
                string arquivo = Path.Combine(pastaLogs, "zimplay-ultimo.log");
                UltimoArquivo = arquivo;
                lock (Trava)
                    File.WriteAllText(arquivo,
                        "Log do jogo guardado pelo ZIM Play " +
                        Program.VersaoLauncher + " em " +
                        DateTime.Now.ToString("dd/MM/yyyy HH:mm:ss") + "\r\n",
                        Encoding.UTF8);
                jogo.OutputDataReceived += delegate(object s, DataReceivedEventArgs e) {
                    if (e.Data != null) Acrescentar(arquivo, e.Data);
                };
                jogo.ErrorDataReceived += delegate(object s, DataReceivedEventArgs e) {
                    if (e.Data != null) Acrescentar(arquivo, e.Data);
                };
                jogo.BeginOutputReadLine();
                jogo.BeginErrorReadLine();
            }
            catch { /* log é ajuda, nunca pode impedir o jogo de abrir */ }
        }
        static void Acrescentar(string arquivo, string linha)
        {
            try
            {
                lock (Trava) File.AppendAllText(arquivo, linha + "\r\n", Encoding.UTF8);
            }
            catch { }
        }

        // Traduz os erros mais comuns do log para português simples.
        public static string Explicar(string textoLog)
        {
            string t = (textoLog ?? "").ToLowerInvariant();
            List<string> achados = new List<string>();
            if (t.Contains("outofmemoryerror") || t.Contains("java heap space"))
                achados.Add("Faltou memória para o jogo. Aumente a memória desta " +
                    "instância (Mais coisas → Memória e Java) ou tire mods pesados.");
            if (t.Contains("unsupportedclassversionerror") ||
                t.Contains("class file version"))
                achados.Add("Um mod pede Java mais novo do que o desta versão. " +
                    "Confira se o mod combina com a versão do Minecraft da instância.");
            if (t.Contains("mod resolution") || t.Contains("requires") &&
                t.Contains("fabric"))
                achados.Add("Falta uma dependência de mod (geralmente a Fabric API). " +
                    "Instale pela Loja, que traz as dependências junto.");
            if (t.Contains("duplicate") && t.Contains("mod"))
                achados.Add("Tem mod duplicado na pasta mods. Deixe só um de cada " +
                    "em Mods e reparo.");
            if (t.Contains("failed to create window") || t.Contains("opengl") ||
                t.Contains("pixel format not accelerated"))
                achados.Add("A placa de vídeo não deu conta ou o driver é muito " +
                    "antigo. Use uma versão mais antiga (1.16.5 ou 1.12.2) e o " +
                    "perfil LEVE da Otimização.");
            if (t.Contains("mixin") && (t.Contains("error") || t.Contains("failed")))
                achados.Add("Um mod brigou com outro ou com a versão do jogo " +
                    "(erro de mixin). Desligue os mods um por um em Mods e reparo " +
                    "para achar o culpado, sem apagar nenhum.");
            if (t.Contains("could not find") && t.Contains("main class") ||
                t.Contains("classnotfoundexception"))
                achados.Add("Faltou uma peça do jogo ou do carregador. Use o " +
                    "botão Reparar em Mods e reparo, que baixa de novo só o que quebrou.");
            if (achados.Count == 0)
                return "Não achei um erro conhecido neste log. Se o jogo fechou " +
                    "sozinho, tente o Reparar, desligar mods recentes e conferir " +
                    "se a versão combina com os mods. O log inteiro está embaixo.";
            return string.Join("\r\n\r\n", achados.ToArray());
        }
    }

    // ---------- Discord: mostrar que está jogando ----------
    // Preparado de verdade (fala com o Discord pelo cano local dele), mas
    // só funciona com o ID do aplicativo "ZIM Play" registrado no portal
    // de desenvolvedores do Discord. Sem ID, fica quieto e não inventa.
    static class DiscordPresenca
    {
        static NamedPipeClientStream cano;
        static readonly object Trava = new object();

        public static void Mostrar(Config config, Instancia instancia)
        {
            if (config == null || !config.DiscordMostrar) return;
            if (string.IsNullOrEmpty(config.DiscordClientId)) return;
            string clientId = config.DiscordClientId.Trim();
            string detalhes = "Minecraft " + instancia.Versao +
                (instancia.Loader == "vanilla" ? "" : " com " + instancia.Loader);
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    lock (Trava)
                    {
                        LimparInterno();
                        for (int i = 0; i < 10 && cano == null; i++)
                        {
                            try
                            {
                                NamedPipeClientStream c = new NamedPipeClientStream(
                                    ".", "discord-ipc-" + i, PipeDirection.InOut);
                                c.Connect(300);
                                cano = c;
                            }
                            catch { }
                        }
                        if (cano == null) return;
                        Enviar(0, "{\"v\":1,\"client_id\":\"" + clientId + "\"}");
                        LerResposta();
                        long inicio = (long)(DateTime.UtcNow -
                            new DateTime(1970, 1, 1)).TotalSeconds;
                        string atividade =
                            "{\"cmd\":\"SET_ACTIVITY\",\"nonce\":\"" +
                            Guid.NewGuid().ToString("N") + "\",\"args\":{\"pid\":" +
                            Process.GetCurrentProcess().Id +
                            ",\"activity\":{\"details\":\"Jogando pelo ZIM Play\"," +
                            "\"state\":\"" + detalhes + "\"," +
                            "\"timestamps\":{\"start\":" + inicio + "}," +
                            "\"assets\":{\"large_text\":\"ZIM Play\"}}}}";
                        Enviar(1, atividade);
                        LerResposta();
                    }
                }
                catch { Limpar(); }
            });
            th.IsBackground = true;
            th.Start();
        }
        static void Enviar(int op, string json)
        {
            byte[] dados = Encoding.UTF8.GetBytes(json);
            byte[] cabecalho = new byte[8];
            BitConverter.GetBytes(op).CopyTo(cabecalho, 0);
            BitConverter.GetBytes(dados.Length).CopyTo(cabecalho, 4);
            cano.Write(cabecalho, 0, 8);
            cano.Write(dados, 0, dados.Length);
            cano.Flush();
        }
        static void LerResposta()
        {
            try
            {
                byte[] cabecalho = new byte[8];
                int lidos = 0;
                while (lidos < 8)
                {
                    int n = cano.Read(cabecalho, lidos, 8 - lidos);
                    if (n <= 0) return;
                    lidos += n;
                }
                int tamanho = BitConverter.ToInt32(cabecalho, 4);
                if (tamanho < 0 || tamanho > 1024 * 1024) return;
                byte[] dados = new byte[tamanho];
                lidos = 0;
                while (lidos < tamanho)
                {
                    int n = cano.Read(dados, lidos, tamanho - lidos);
                    if (n <= 0) return;
                    lidos += n;
                }
            }
            catch { }
        }
        public static void Limpar()
        {
            lock (Trava) LimparInterno();
        }
        static void LimparInterno()
        {
            try
            {
                if (cano != null)
                {
                    try
                    {
                        Enviar(1, "{\"cmd\":\"SET_ACTIVITY\",\"nonce\":\"" +
                            Guid.NewGuid().ToString("N") + "\",\"args\":{\"pid\":" +
                            Process.GetCurrentProcess().Id + "}}");
                    }
                    catch { }
                    cano.Dispose();
                }
            }
            catch { }
            cano = null;
        }
    }

    // ---------- modpacks .mrpack, importar/exportar, servidores ----------
    static class Pacotes
    {
        public class InfoMrpack
        {
            public string Nome, VersaoMinecraft, Loader, LoaderVersao, Numero;
            public int Arquivos;
        }

        static bool CaminhoSeguro(string caminho)
        {
            if (string.IsNullOrEmpty(caminho)) return false;
            string c = caminho.Replace('\\', '/');
            return !c.StartsWith("/") && !c.Contains("../") &&
                   !c.EndsWith("/..") && c.IndexOf(':') < 0;
        }
        static string DestinoSeguro(string pasta, string caminhoRelativo)
        {
            string destino = Path.GetFullPath(Path.Combine(pasta,
                caminhoRelativo.Replace('/', Path.DirectorySeparatorChar)));
            string raiz = Path.GetFullPath(pasta);
            if (!destino.StartsWith(raiz, StringComparison.OrdinalIgnoreCase))
                throw new Exception("o pacote tentou gravar fora da instância: " +
                    caminhoRelativo);
            return destino;
        }

        public static InfoMrpack LerMrpack(string arquivoMrpack)
        {
            using (ZipArchive zip = ZipFile.OpenRead(arquivoMrpack))
            {
                ZipArchiveEntry entrada = zip.GetEntry("modrinth.index.json");
                if (entrada == null)
                    throw new Exception("esse arquivo não é um modpack do Modrinth " +
                        "(.mrpack): falta o modrinth.index.json dentro dele.");
                string texto;
                using (StreamReader sr = new StreamReader(entrada.Open(), Encoding.UTF8))
                    texto = sr.ReadToEnd();
                Dictionary<string, object> indice = J.Ler(texto);
                Dictionary<string, object> deps =
                    J.Obj(J.Pegar(indice, "dependencies"));
                InfoMrpack info = new InfoMrpack {
                    Nome = J.Txt(indice, "name") ?? "Modpack",
                    Numero = J.Txt(indice, "versionId") ?? "",
                    VersaoMinecraft = J.Txt(deps, "minecraft") ?? "",
                    Arquivos = J.Lista(J.Pegar(indice, "files")).Count
                };
                if (J.Txt(deps, "fabric-loader") != null)
                { info.Loader = "fabric"; info.LoaderVersao = J.Txt(deps, "fabric-loader"); }
                else if (J.Txt(deps, "quilt-loader") != null)
                { info.Loader = "quilt"; info.LoaderVersao = J.Txt(deps, "quilt-loader"); }
                else if (J.Txt(deps, "neoforge") != null)
                { info.Loader = "neoforge"; info.LoaderVersao = J.Txt(deps, "neoforge"); }
                else if (J.Txt(deps, "forge") != null)
                { info.Loader = "forge"; info.LoaderVersao = J.Txt(deps, "forge"); }
                else info.Loader = "vanilla";
                return info;
            }
        }

        // Instala o .mrpack numa pasta de instância: baixa cada arquivo do
        // endereço que o próprio pacote manda (só Modrinth/GitHub/GitLab,
        // regra do formato), confere o SHA-1 e copia os overrides.
        public static void InstalarMrpack(string arquivoMrpack, string pastaInstancia,
            Action<string, int> avisar)
        {
            Directory.CreateDirectory(pastaInstancia);
            using (ZipArchive zip = ZipFile.OpenRead(arquivoMrpack))
            {
                ZipArchiveEntry entrada = zip.GetEntry("modrinth.index.json");
                if (entrada == null)
                    throw new Exception("modpack sem modrinth.index.json.");
                string texto;
                using (StreamReader sr = new StreamReader(entrada.Open(), Encoding.UTF8))
                    texto = sr.ReadToEnd();
                Dictionary<string, object> indice = J.Ler(texto);
                ArrayList arquivos = J.Lista(J.Pegar(indice, "files"));
                int feitos = 0;
                foreach (object item in arquivos)
                {
                    Dictionary<string, object> f = J.Obj(item);
                    string caminho = J.Txt(f, "path");
                    Dictionary<string, object> env = J.Obj(J.Pegar(f, "env"));
                    string cliente = J.Txt(env, "client");
                    feitos++;
                    if (cliente == "unsupported") continue;
                    if (!CaminhoSeguro(caminho)) continue;
                    string destino = DestinoSeguro(pastaInstancia, caminho);
                    string sha1 = J.Txt(J.Obj(J.Pegar(f, "hashes")), "sha1");
                    int pct = 10 + (int)(75.0 * feitos / Math.Max(1, arquivos.Count));
                    if (File.Exists(destino) && sha1 != null &&
                        Rede.Sha1(destino) == sha1) continue;
                    string url = null;
                    foreach (object u in J.Lista(J.Pegar(f, "downloads")))
                    {
                        string candidata = u == null ? "" : u.ToString();
                        string host = "";
                        try { host = new Uri(candidata).Host.ToLowerInvariant(); }
                        catch { }
                        if (host.EndsWith("modrinth.com") || host == "github.com" ||
                            host.EndsWith("githubusercontent.com") ||
                            host == "gitlab.com" ||
                            host.EndsWith("forgecdn.net"))
                        { url = candidata; break; }
                    }
                    if (url == null)
                        throw new Exception("o arquivo " + caminho + " do modpack " +
                            "não tem endereço permitido (só Modrinth, GitHub, GitLab ou CurseForge CDN).");
                    avisar("Baixando do modpack: " + Path.GetFileName(caminho) +
                        " (" + feitos + "/" + arquivos.Count + ")...", pct);
                    Directory.CreateDirectory(Path.GetDirectoryName(destino));
                    string tmp = destino + ".baixando";
                    Rede.BaixarArquivo(url, tmp);
                    if (sha1 != null && Rede.Sha1(tmp) != sha1)
                    {
                        File.Delete(tmp);
                        throw new Exception(Path.GetFileName(caminho) +
                            " veio quebrado no download. Tente de novo.");
                    }
                    if (File.Exists(destino)) File.Delete(destino);
                    File.Move(tmp, destino);
                }
                // overrides e client-overrides: arquivos que vêm dentro do pacote
                foreach (ZipArchiveEntry e in zip.Entries)
                {
                    string nome = e.FullName.Replace('\\', '/');
                    string resto = null;
                    if (nome.StartsWith("overrides/")) resto = nome.Substring(10);
                    else if (nome.StartsWith("client-overrides/"))
                        resto = nome.Substring(17);
                    if (string.IsNullOrEmpty(resto) || resto.EndsWith("/")) continue;
                    if (!CaminhoSeguro(resto)) continue;
                    string destino = DestinoSeguro(pastaInstancia, resto);
                    Directory.CreateDirectory(Path.GetDirectoryName(destino));
                    e.ExtractToFile(destino, true);
                }
            }
            avisar("Modpack instalado nesta instância.", 100);
        }

        // Exporta a instância como .mrpack de verdade: mods/texturas/shaders
        // que a loja instalou viram lista de download com hash, o resto
        // (config, options) vai em overrides. Mundos não vão no pacote.
        public static void ExportarMrpack(Instancia instancia, string pastaInstancia,
            string destinoMrpack, Action<string, int> avisar)
        {
            avisar("Montando o .mrpack da instância " + instancia.Nome + "...", 30);
            List<Dictionary<string, object>> arquivos =
                new List<Dictionary<string, object>>();
            HashSet<string> jaListados = new HashSet<string>(
                StringComparer.OrdinalIgnoreCase);
            foreach (Modrinth.ItemInstalado item in
                Modrinth.LerRegistro(pastaInstancia))
            {
                try
                {
                    Modrinth.VersaoProjeto vp = Modrinth.VersaoCerta(
                        item.Slug, item.Tipo, instancia.Versao, instancia.Loader);
                    string pastaTipo = item.Tipo == "mod" ? "mods" :
                        item.Tipo == "resourcepack" ? "resourcepacks" : "shaderpacks";
                    Dictionary<string, object> f = new Dictionary<string, object>();
                    f["path"] = pastaTipo + "/" + vp.Arquivo;
                    Dictionary<string, object> hashes =
                        new Dictionary<string, object>();
                    if (vp.Sha1 != null) hashes["sha1"] = vp.Sha1;
                    f["hashes"] = hashes;
                    Dictionary<string, object> env = new Dictionary<string, object>();
                    env["client"] = "required"; env["server"] = "optional";
                    f["env"] = env;
                    f["downloads"] = new string[] { vp.Url };
                    f["fileSize"] = vp.Tamanho;
                    arquivos.Add(f);
                    jaListados.Add(pastaTipo + "/" + vp.Arquivo);
                }
                catch { /* item que sumiu da loja vai em overrides abaixo */ }
            }
            Dictionary<string, object> deps = new Dictionary<string, object>();
            deps["minecraft"] = instancia.Versao;
            if (instancia.Loader == "fabric")
                deps["fabric-loader"] = string.IsNullOrEmpty(instancia.LoaderVersao)
                    ? "0.16.0" : instancia.LoaderVersao;
            else if (instancia.Loader == "quilt")
                deps["quilt-loader"] = string.IsNullOrEmpty(instancia.LoaderVersao)
                    ? "0.26.0" : instancia.LoaderVersao;
            else if (instancia.Loader == "forge")
                deps["forge"] = instancia.LoaderVersao ?? "";
            else if (instancia.Loader == "neoforge")
                deps["neoforge"] = instancia.LoaderVersao ?? "";
            Dictionary<string, object> indice = new Dictionary<string, object>();
            indice["formatVersion"] = 1;
            indice["game"] = "minecraft";
            indice["versionId"] = "1.0.0";
            indice["name"] = instancia.Nome;
            indice["summary"] = "Exportado pelo ZIM Play";
            indice["files"] = arquivos;
            indice["dependencies"] = deps;

            if (File.Exists(destinoMrpack)) File.Delete(destinoMrpack);
            using (ZipArchive zip = ZipFile.Open(destinoMrpack, ZipArchiveMode.Create))
            {
                ZipArchiveEntry entrada = zip.CreateEntry("modrinth.index.json");
                using (StreamWriter sw = new StreamWriter(entrada.Open(), Encoding.UTF8))
                    sw.Write(J.Ser.Serialize(indice));
                // overrides: config, options e arquivos não listados
                foreach (string parte in new string[] {
                    "config", "mods", "resourcepacks", "shaderpacks", "datapacks" })
                {
                    string pasta = Path.Combine(pastaInstancia, parte);
                    if (!Directory.Exists(pasta)) continue;
                    foreach (string arquivo in Directory.GetFiles(
                        pasta, "*", SearchOption.AllDirectories))
                    {
                        string rel = parte + "/" + arquivo.Substring(pasta.Length + 1)
                            .Replace('\\', '/');
                        if (jaListados.Contains(rel)) continue;
                        if (rel.EndsWith(".disabled")) continue;
                        zip.CreateEntryFromFile(arquivo, "overrides/" + rel);
                    }
                }
                string opcoes = Path.Combine(pastaInstancia, "options.txt");
                if (File.Exists(opcoes))
                    zip.CreateEntryFromFile(opcoes, "overrides/options.txt");
            }
            avisar("Modpack exportado: " + destinoMrpack, 100);
        }

        // Ping de servidor Minecraft (protocolo de status, sem entrar).
        public static string PingServidor(string endereco, out int jogadores,
            out int maximo, out string versaoServidor)
        {
            jogadores = -1; maximo = -1; versaoServidor = "";
            string host = endereco.Trim();
            int porta = 25565;
            int doisPontos = host.LastIndexOf(':');
            if (doisPontos > 0)
            {
                int p;
                if (int.TryParse(host.Substring(doisPontos + 1), out p))
                { porta = p; host = host.Substring(0, doisPontos); }
            }
            DateTime comeco = DateTime.Now;
            using (TcpClient cliente = new TcpClient())
            {
                IAsyncResult ar = cliente.BeginConnect(host, porta, null, null);
                if (!ar.AsyncWaitHandle.WaitOne(4000))
                    throw new Exception("não respondeu em 4 segundos");
                cliente.EndConnect(ar);
                using (NetworkStream fluxo = cliente.GetStream())
                {
                    fluxo.ReadTimeout = 4000;
                    fluxo.WriteTimeout = 4000;
                    // handshake + pedido de status (protocolo 1.7+)
                    MemoryStream pacote = new MemoryStream();
                    EscreverVarInt(pacote, 0); // id handshake
                    EscreverVarInt(pacote, 47); // protocolo (1.8, aceito no ping)
                    byte[] hostBytes = Encoding.UTF8.GetBytes(host);
                    EscreverVarInt(pacote, hostBytes.Length);
                    pacote.Write(hostBytes, 0, hostBytes.Length);
                    pacote.WriteByte((byte)(porta >> 8));
                    pacote.WriteByte((byte)porta);
                    EscreverVarInt(pacote, 1); // próximo estado: status
                    EnviarPacote(fluxo, pacote.ToArray());
                    EnviarPacote(fluxo, new byte[] { 0 }); // pedido de status
                    int tamanho = LerVarInt(fluxo);
                    if (tamanho <= 0 || tamanho > 1024 * 1024)
                        throw new Exception("resposta estranha do servidor");
                    byte[] dados = new byte[tamanho];
                    int lidos = 0;
                    while (lidos < tamanho)
                    {
                        int n = fluxo.Read(dados, lidos, tamanho - lidos);
                        if (n <= 0) throw new Exception("servidor fechou a conexão");
                        lidos += n;
                    }
                    MemoryStream ms = new MemoryStream(dados);
                    LerVarInt(ms); // id da resposta
                    int tamanhoJson = LerVarInt(ms);
                    byte[] jsonBytes = new byte[tamanhoJson];
                    ms.Read(jsonBytes, 0, tamanhoJson);
                    Dictionary<string, object> resp =
                        J.Ler(Encoding.UTF8.GetString(jsonBytes));
                    Dictionary<string, object> players =
                        J.Obj(J.Pegar(resp, "players"));
                    int.TryParse((J.Pegar(players, "online") ?? "-1").ToString(),
                        out jogadores);
                    int.TryParse((J.Pegar(players, "max") ?? "-1").ToString(),
                        out maximo);
                    versaoServidor = J.Txt(J.Obj(J.Pegar(resp, "version")), "name") ?? "";
                    string descricao = "";
                    object desc = J.Pegar(resp, "description");
                    if (desc is string) descricao = (string)desc;
                    else descricao = J.Txt(J.Obj(desc), "text") ?? "";
                    descricao = System.Text.RegularExpressions.Regex.Replace(
                        descricao, "§.", "").Trim();
                    int msPing = (int)(DateTime.Now - comeco).TotalMilliseconds;
                    return "online · ping " + msPing + " ms" +
                        (jogadores >= 0 ? " · " + jogadores + "/" + maximo + " jogadores" : "") +
                        (versaoServidor.Length > 0 ? " · " + versaoServidor : "") +
                        (descricao.Length > 0 ? "\n" + descricao : "");
                }
            }
        }
        static void EscreverVarInt(Stream s, int valor)
        {
            uint v = (uint)valor;
            do
            {
                byte b = (byte)(v & 0x7F);
                v >>= 7;
                if (v != 0) b |= 0x80;
                s.WriteByte(b);
            } while (v != 0);
        }
        static void EnviarPacote(Stream fluxo, byte[] dados)
        {
            MemoryStream cab = new MemoryStream();
            EscreverVarInt(cab, dados.Length);
            byte[] c = cab.ToArray();
            fluxo.Write(c, 0, c.Length);
            fluxo.Write(dados, 0, dados.Length);
            fluxo.Flush();
        }
        static int LerVarInt(Stream s)
        {
            int resultado = 0, desloca = 0;
            while (true)
            {
                int b = s.ReadByte();
                if (b < 0) throw new Exception("servidor fechou a conexão");
                resultado |= (b & 0x7F) << desloca;
                if ((b & 0x80) == 0) return resultado;
                desloca += 7;
                if (desloca > 35) throw new Exception("resposta estranha do servidor");
            }
        }
    }
}

namespace ZimPlay
{
    // ---------- carregadores antigos no motor ----------
    partial class Motor
    {
        // Legacy Fabric: mesmo formato do Fabric, servidor oficial deles
        // (meta.legacyfabric.net), para versões antes da 1.14.
        string PrepararLegacyFabric(string versao, List<string> classpath)
        {
            if (VersaoMaiorQue(versao, "1.13.2"))
                throw new Exception("o Legacy Fabric é para versões antes da 1.14. " +
                    "Na " + versao + " use o Fabric normal, na aba Carregadores.");
            avisar("Preparando o Legacy Fabric para a " + versao + "...", 52);
            string api = "https://meta.legacyfabric.net/v2/versions/loader/" + versao;
            ArrayList loaders;
            try { loaders = J.Lista(J.Ser.DeserializeObject(Rede.BaixarTexto(api))); }
            catch (Exception)
            {
                throw new Exception("o Legacy Fabric não existe para o Minecraft " +
                    versao + ". Ele cobre versões antigas como 1.8.9 e 1.12.2.");
            }
            Dictionary<string, object> escolhido = null;
            foreach (object item in loaders)
            {
                Dictionary<string, object> loader =
                    J.Obj(J.Pegar(J.Obj(item), "loader"));
                object estavel = J.Pegar(loader, "stable");
                if (estavel != null && estavel.ToString().ToLowerInvariant() == "true")
                { escolhido = J.Obj(item); break; }
                if (escolhido == null) escolhido = J.Obj(item);
            }
            if (escolhido == null)
                throw new Exception("Legacy Fabric sem versão para a " + versao + ".");
            Dictionary<string, object> loaderObj =
                J.Obj(J.Pegar(escolhido, "loader"));
            Dictionary<string, object> inter =
                J.Obj(J.Pegar(escolhido, "intermediary"));
            Dictionary<string, object> meta =
                J.Obj(J.Pegar(escolhido, "launcherMeta"));
            List<Dictionary<string, object>> libs =
                new List<Dictionary<string, object>>();
            Dictionary<string, object> libsObj = J.Obj(J.Pegar(meta, "libraries"));
            foreach (string grupo in new string[] { "common", "client" })
                foreach (object l in J.Lista(J.Pegar(libsObj, grupo)))
                    libs.Add(J.Obj(l));
            // o próprio loader e o intermediary
            libs.Add(new Dictionary<string, object> {
                { "name", J.Txt(loaderObj, "maven") },
                { "url", "https://maven.fabricmc.net/" } });
            if (J.Txt(inter, "maven") != null)
                libs.Add(new Dictionary<string, object> {
                    { "name", J.Txt(inter, "maven") },
                    { "url", "https://maven.legacyfabric.net/" } });
            foreach (Dictionary<string, object> lib in libs)
            {
                string nomeLib = J.Txt(lib, "name");
                if (string.IsNullOrEmpty(nomeLib)) continue;
                string baseUrl = J.Txt(lib, "url") ?? "https://maven.legacyfabric.net/";
                if (!baseUrl.EndsWith("/")) baseUrl += "/";
                string caminho = CaminhoMaven(nomeLib);
                string destino = Path.Combine(raiz, "libraries",
                    caminho.Replace('/', Path.DirectorySeparatorChar));
                if (!File.Exists(destino))
                {
                    // tenta o endereço do perfil; se falhar, os espelhos oficiais
                    string[] bases = new string[] { baseUrl,
                        "https://maven.legacyfabric.net/",
                        "https://maven.fabricmc.net/",
                        "https://libraries.minecraft.net/" };
                    Exception ultimo = null;
                    foreach (string b in bases)
                    {
                        try { BaixarConferindo(b + caminho, destino, null,
                            "Baixando o Legacy Fabric...", 53); ultimo = null; break; }
                        catch (Exception ex) { ultimo = ex; }
                    }
                    if (ultimo != null) throw ultimo;
                }
                classpath.Add(destino);
            }
            object mainClass = J.Pegar(meta, "mainClass");
            string classe = J.Txt(J.Obj(mainClass), "client");
            if (string.IsNullOrEmpty(classe))
                classe = "net.fabricmc.loader.impl.launch.knot.KnotClient";
            return classe;
        }

        // LiteLoader (1.5.2 até 1.12.2): o arquivo oficial que a pessoa
        // baixou fica guardado na instância; aqui ele entra como tweak.
        string PrepararLiteLoader(string versao, List<string> classpath)
        {
            if (VersaoMaiorQue(versao, "1.12.2"))
                throw new Exception("o LiteLoader só existe até o Minecraft 1.12.2. " +
                    "Na " + versao + " use Fabric ou Forge, na aba Carregadores.");
            string pasta = Path.Combine(PastaJogo, "liteloader");
            string jar = null;
            if (Directory.Exists(pasta))
                foreach (string f in Directory.GetFiles(pasta, "*.jar"))
                    jar = f;
            if (jar == null)
                throw new Exception("falta o arquivo do LiteLoader nesta instância. " +
                    "Baixe o instalador oficial em liteloader.com/download e " +
                    "escolha o arquivo em Mais coisas → Carregadores antigos.");
            classpath.Add(jar);
            argumentosJvmExtra.Add("-Djava.system.class.loader=" +
                "com.mumfrey.liteloader.launch.LiteLoaderTweaker");
            modeloArgumentos = null;
            return "net.minecraft.launchwrapper.Launch";
        }
    }

    partial class Janela
    {
        // ---------- menu "Mais coisas" ----------
        void MaisCoisas()
        {
            SomClique();
            IconesMod.PastaCache = Path.Combine(raiz, "icones-cache");
            using (Form f = JanelaAba("Mais coisas do ZIM Play", 860, 680))
            {
                TituloAba(f, "Mais coisas",
                    "Tudo que os outros launchers têm e agora o ZIM Play também. " +
                    "Instância atual: " + InstanciaAtual().Nome + " (" +
                    InstanciaAtual().Versao + ").");
                string[][] itens = new string[][] {
                    new string[] { "Modpacks prontos (.mrpack)",
                        "Instalar, atualizar e criar instância pronta do Modrinth", "modpacks" },
                    new string[] { "Mods instalados: ligar e desligar",
                        "Com fotinha de cada mod, sem apagar nada", "mods" },
                    new string[] { "Mundos e capturas de tela",
                        "Copiar, renomear, apagar mundo e ver suas fotos do jogo", "mundos" },
                    new string[] { "Servidores com ping",
                        "Lista de servidores, ver quem está online e entrar direto", "servidores" },
                    new string[] { "Instância: duplicar, foto, grupo, memória e Java",
                        "Ajustes só desta instância", "instancia" },
                    new string[] { "Skins salvas, capas e editor de skin",
                        "Sua coleção de skins, sem sair do launcher", "skins" },
                    new string[] { "Controles do jogo",
                        "Trocar as teclas sem abrir o Minecraft", "controles" },
                    new string[] { "Log do jogo explicado",
                        "O que o jogo falou, traduzido em português", "log" },
                    new string[] { "Carregadores antigos",
                        "Legacy Fabric e LiteLoader para versões velhas", "antigos" },
                    new string[] { "Importar de outros launchers / exportar .mrpack",
                        "CurseForge, Modrinth, MultiMC, SK, TLauncher e mais", "importar" },
                    new string[] { "Temas, idioma, Discord e backup automático",
                        "Claro, escuro e cores; mostrar no Discord; backup antes de jogar", "temas" },
                };
                int y = 108;
                foreach (string[] item in itens)
                {
                    string acao = item[2];
                    BotaoZim b = BotaoAba(f, item[0] + "\n" + item[1], 24, y, 812, 44,
                        false, delegate {
                            f.Close();
                            AbrirMaisCoisas(acao);
                        });
                    b.Font = new Font("Segoe UI", 11F, FontStyle.Bold);
                    b.Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top;
                    y += 50;
                }
                f.ShowDialog(this);
            }
        }
        void AbrirMaisCoisas(string acao)
        {
            if (acao == "modpacks") Modpacks();
            else if (acao == "mods") ModsInstaladosLigaDesliga();
            else if (acao == "mundos") MundosECapturas();
            else if (acao == "servidores") Servidores();
            else if (acao == "instancia") InstanciaExtra();
            else if (acao == "skins") SkinsSalvas();
            else if (acao == "controles") Controles();
            else if (acao == "log") LogDoJogo();
            else if (acao == "antigos") CarregadoresAntigos();
            else if (acao == "importar") ImportarMais();
            else if (acao == "temas") TemasEExtras();
        }

        // ---------- modpacks ----------
        void Modpacks()
        {
            Instancia atual = InstanciaAtual();
            using (Form f = JanelaAba("Modpacks do ZIM Play", 900, 660))
            {
                TituloAba(f, "Modpacks prontos",
                    "Pacotes do Modrinth (.mrpack) viram uma instância pronta, " +
                    "com versão e carregador certos. Atualizar não apaga seus mundos.");
                TextBox busca = new TextBox {
                    Left = 24, Top = 104, Width = 560, Height = 34,
                    Font = new Font("Segoe UI", 12F), BackColor = Tema.Campo,
                    ForeColor = Tema.Texto };
                f.Controls.Add(busca);
                BotaoZim procurar = BotaoAba(f, "Procurar modpacks", 596, 102, 200, 38,
                    true, null);
                ListBox lista = ListaComFoto(f, 24, 154, 560, 380);
                Label estado = RotuloAba(f,
                    atual.ModpackSlug != null && atual.ModpackSlug.Length > 0
                        ? "Esta instância é o modpack " + atual.ModpackTitulo +
                          " (" + atual.ModpackNumero + ")."
                        : "Procurando os modpacks mais baixados...",
                    24, 548, 852);
                List<Modrinth.Resultado> resultados = new List<Modrinth.Resultado>();
                Action procurarAgora = delegate {
                    string texto = busca.Text.Trim();
                    estado.Text = "Procurando modpacks no Modrinth...";
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            // modpack não filtra pela versão da instância:
                            // ele traz a versão dele, por isso busca geral
                            List<Modrinth.Resultado> achados =
                                BuscarModrinthGeral(texto, "modpack");
                            f.BeginInvoke((MethodInvoker)delegate {
                                resultados = achados;
                                EncherListaComFoto(lista, achados, null);
                                estado.Text = achados.Count +
                                    " modpacks achados. Clique num deles e instale: " +
                                    "crio uma instância nova já pronta.";
                                if (achados.Count > 0) lista.SelectedIndex = 0;
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Deu ruim na busca: " +
                                    Rede.TraduzirGeral(ex);
                            });
                        }
                    });
                    th.IsBackground = true; th.Start();
                };
                procurar.Click += delegate { procurarAgora(); };
                busca.KeyDown += delegate(object s, KeyEventArgs e) {
                    if (e.KeyCode == Keys.Enter) { procurarAgora(); e.SuppressKeyPress = true; }
                };
                BotaoAba(f, "Instalar como nova instância", 596, 154, 280, 48, true,
                    delegate {
                        if (lista.SelectedIndex < 0 ||
                            lista.SelectedIndex >= resultados.Count) return;
                        InstalarModpackDaLoja(f, resultados[lista.SelectedIndex], false);
                    });
                BotaoAba(f, "Atualizar o modpack desta instância", 596, 212, 280, 48, false,
                    delegate {
                        if (string.IsNullOrEmpty(atual.ModpackSlug))
                        {
                            MessageBox.Show("Esta instância não veio de um modpack " +
                                "da loja. Instale um como nova instância primeiro.",
                                "Modpacks", MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                            return;
                        }
                        Modrinth.Resultado r = new Modrinth.Resultado {
                            Slug = atual.ModpackSlug, Titulo = atual.ModpackTitulo,
                            Tipo = "modpack" };
                        InstalarModpackDaLoja(f, r, true);
                    });
                BotaoAba(f, "Instalar um .mrpack baixado", 596, 270, 280, 48, false,
                    delegate { InstalarMrpackArquivo(f); });
                BotaoAba(f, "Exportar esta instância (.mrpack)", 596, 328, 280, 48, false,
                    delegate { ExportarMrpackArquivo(); });
                BotaoAba(f, "Fechar", 596, 548, 280, 44, false,
                    delegate { f.Close(); });
                procurarAgora();
                f.ShowDialog(this);
            }
            RecarregarCombos();
        }

        List<Modrinth.Resultado> BuscarModrinthGeral(string texto, string tipo)
        {
            string facets = "[[\"project_type:" + tipo + "\"]]";
            string url = "https://api.modrinth.com/v2/search?limit=40&index=downloads" +
                "&query=" + Uri.EscapeDataString(texto ?? "") +
                "&facets=" + Uri.EscapeDataString(facets);
            Dictionary<string, object> resp = J.Ler(Rede.BaixarTexto(url));
            List<Modrinth.Resultado> lista = new List<Modrinth.Resultado>();
            foreach (object item in J.Lista(J.Pegar(resp, "hits")))
            {
                Dictionary<string, object> h = J.Obj(item);
                Modrinth.Resultado r = new Modrinth.Resultado {
                    Slug = J.Txt(h, "slug") ?? J.Txt(h, "project_id"),
                    Titulo = J.Txt(h, "title") ?? "?",
                    Descricao = J.Txt(h, "description") ?? "",
                    Autor = J.Txt(h, "author") ?? "",
                    Tipo = tipo,
                    IconeUrl = J.Txt(h, "icon_url")
                };
                long.TryParse((J.Pegar(h, "downloads") ?? "0").ToString(),
                    out r.Downloads);
                long.TryParse((J.Pegar(h, "follows") ?? "0").ToString(),
                    out r.Seguidores);
                lista.Add(r);
            }
            return lista;
        }

        void InstalarModpackDaLoja(Form dono, Modrinth.Resultado escolhido,
            bool atualizarAtual)
        {
            Instancia atual = InstanciaAtual();
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    Avisar("Baixando o modpack " + escolhido.Titulo + "...", 20);
                    // versão mais nova do modpack (sem filtrar pela instância)
                    string url = "https://api.modrinth.com/v2/project/" +
                        Uri.EscapeDataString(escolhido.Slug) + "/version";
                    ArrayList versoes = J.Lista(
                        J.Ser.DeserializeObject(Rede.BaixarTexto(url)));
                    Dictionary<string, object> versaoEscolhida = null;
                    foreach (object item in versoes)
                    {
                        Dictionary<string, object> v = J.Obj(item);
                        if (J.Txt(v, "version_type") == "release")
                        { versaoEscolhida = v; break; }
                        if (versaoEscolhida == null) versaoEscolhida = v;
                    }
                    if (versaoEscolhida == null)
                        throw new Exception("esse modpack não tem versão para baixar.");
                    string arquivoUrl = null, arquivoNome = null, sha1 = null;
                    foreach (object fObj in J.Lista(J.Pegar(versaoEscolhida, "files")))
                    {
                        Dictionary<string, object> arq = J.Obj(fObj);
                        string nome = J.Txt(arq, "filename") ?? "";
                        if (nome.EndsWith(".mrpack", StringComparison.OrdinalIgnoreCase))
                        {
                            arquivoUrl = J.Txt(arq, "url");
                            arquivoNome = nome;
                            sha1 = J.Txt(J.Obj(J.Pegar(arq, "hashes")), "sha1");
                            break;
                        }
                    }
                    if (arquivoUrl == null)
                        throw new Exception("esse modpack não tem arquivo .mrpack.");
                    string tmp = Path.Combine(raiz, "modpack-baixando.mrpack");
                    Rede.BaixarArquivo(arquivoUrl, tmp);
                    if (sha1 != null && Rede.Sha1(tmp) != sha1)
                    {
                        File.Delete(tmp);
                        throw new Exception("o modpack veio quebrado no download.");
                    }
                    Pacotes.InfoMrpack info = Pacotes.LerMrpack(tmp);
                    Instancia alvo = atual;
                    if (!atualizarAtual)
                    {
                        alvo = new Instancia {
                            Nome = NomeUnicoInstancia(info.Nome),
                            Versao = info.VersaoMinecraft,
                            Loader = info.Loader,
                            LoaderVersao = info.LoaderVersao ?? "",
                            Grupo = "Modpacks"
                        };
                    }
                    alvo.Versao = info.VersaoMinecraft;
                    alvo.Loader = info.Loader;
                    alvo.LoaderVersao = info.LoaderVersao ?? "";
                    alvo.ModpackSlug = escolhido.Slug;
                    alvo.ModpackTitulo = escolhido.Titulo;
                    alvo.ModpackVersaoId = J.Txt(versaoEscolhida, "id") ?? "";
                    alvo.ModpackNumero = J.Txt(versaoEscolhida, "version_number") ?? "";
                    string pasta = PastaDaInstancia(alvo);
                    Directory.CreateDirectory(pasta);
                    Pacotes.InstalarMrpack(tmp, pasta, Avisar);
                    try { File.Delete(tmp); } catch { }
                    BeginInvoke((MethodInvoker)delegate {
                        if (!atualizarAtual)
                        {
                            config.Instancias.Add(alvo);
                            config.InstanciaAtual = config.Instancias.Count - 1;
                        }
                        SalvarConfig();
                        RecarregarCombos();
                        Avisar("Modpack pronto: " + alvo.Nome + " (Minecraft " +
                            alvo.Versao + "). Aperte JOGAR.", 100);
                        MessageBox.Show("Modpack " + escolhido.Titulo + " instalado!\n\n" +
                            "Instância: " + alvo.Nome + "\nMinecraft " + alvo.Versao +
                            " com " + NomeLoader(alvo.Loader) + ".\n\n" +
                            (alvo.Loader == "forge"
                                ? "Este pacote usa Forge: se o jogo pedir, instale o " +
                                  "Forge na aba Carregadores (download oficial detectado).\n\n"
                                : "") +
                            "Aperte JOGAR. Seus mundos não foram apagados.",
                            "Modpacks", MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                        dono.Close();
                    });
                }
                catch (Exception ex)
                {
                    BeginInvoke((MethodInvoker)delegate {
                        Erro("Não consegui instalar o modpack.", ex);
                    });
                }
            });
            th.IsBackground = true; th.Start();
        }

        string NomeUnicoInstancia(string nome)
        {
            string baseNome = string.IsNullOrEmpty(nome) ? "Modpack" : nome.Trim();
            string candidato = baseNome;
            int n = 2;
            while (true)
            {
                bool existe = false;
                foreach (Instancia i in config.Instancias)
                    if (string.Equals(i.Nome, candidato,
                        StringComparison.OrdinalIgnoreCase)) existe = true;
                if (!existe) return candidato;
                candidato = baseNome + " " + n++;
            }
        }

        void InstalarMrpackArquivo(Form dono)
        {
            using (OpenFileDialog dlg = new OpenFileDialog {
                Title = "Escolha o modpack (.mrpack)",
                Filter = "Modpack do Modrinth|*.mrpack" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string arquivo = dlg.FileName;
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        Pacotes.InfoMrpack info = Pacotes.LerMrpack(arquivo);
                        Instancia nova = new Instancia {
                            Nome = NomeUnicoInstancia(info.Nome),
                            Versao = info.VersaoMinecraft,
                            Loader = info.Loader,
                            LoaderVersao = info.LoaderVersao ?? "",
                            Grupo = "Modpacks",
                            ModpackTitulo = info.Nome,
                            ModpackNumero = info.Numero
                        };
                        string pasta = PastaDaInstancia(nova);
                        Directory.CreateDirectory(pasta);
                        Pacotes.InstalarMrpack(arquivo, pasta, Avisar);
                        BeginInvoke((MethodInvoker)delegate {
                            config.Instancias.Add(nova);
                            config.InstanciaAtual = config.Instancias.Count - 1;
                            SalvarConfig();
                            RecarregarCombos();
                            Avisar("Modpack instalado: " + nova.Nome, 100);
                            dono.Close();
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate {
                            Erro("Não consegui instalar esse .mrpack.", ex);
                        });
                    }
                });
                th.IsBackground = true; th.Start();
            }
        }

        void ExportarMrpackArquivo()
        {
            Instancia instancia = InstanciaAtual();
            using (SaveFileDialog dlg = new SaveFileDialog {
                Title = "Guardar o modpack exportado",
                Filter = "Modpack do Modrinth|*.mrpack",
                FileName = Arquivos.LimparNome(instancia.Nome) + ".mrpack" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string destino = dlg.FileName;
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        Pacotes.ExportarMrpack(instancia,
                            PastaDaInstancia(instancia), destino, Avisar);
                        BeginInvoke((MethodInvoker)delegate {
                            MessageBox.Show("Modpack exportado!\n\n" + destino +
                                "\n\nQuem tiver o ZIM Play (ou Prism/Modrinth) " +
                                "instala ele como instância pronta. Mundos não vão " +
                                "no pacote, só mods e ajustes.",
                                "Exportar .mrpack", MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate {
                            Erro("Não consegui exportar o .mrpack.", ex);
                        });
                    }
                });
                th.IsBackground = true; th.Start();
            }
        }

        // ---------- lista com fotinha (loja, modpacks, instalados) ----------
        class ItemComFoto
        {
            public string Slug, Titulo, Descricao, Extra;
            public bool Marcado;
            public override string ToString() { return Titulo; }
        }
        ListBox ListaComFoto(Form f, int x, int y, int largura, int altura)
        {
            IconesMod.PastaCache = Path.Combine(raiz, "icones-cache");
            ListBox lista = new ListBox {
                Left = x, Top = y, Width = largura, Height = altura,
                Font = new Font("Segoe UI", 11F),
                BackColor = Tema.Campo, ForeColor = Tema.Texto,
                BorderStyle = BorderStyle.FixedSingle,
                DrawMode = DrawMode.OwnerDrawFixed, ItemHeight = 56,
                Anchor = AnchorStyles.Left | AnchorStyles.Top | AnchorStyles.Bottom
            };
            lista.DrawItem += delegate(object s, DrawItemEventArgs e) {
                DesenharItemComFoto(lista, e);
            };
            f.Controls.Add(lista);
            return lista;
        }
        void DesenharItemComFoto(ListBox lista, DrawItemEventArgs e)
        {
            if (e.Index < 0 || e.Index >= lista.Items.Count) return;
            ItemComFoto item = lista.Items[e.Index] as ItemComFoto;
            Graphics g = e.Graphics;
            bool escolhido = (e.State & DrawItemState.Selected) != 0;
            using (SolidBrush fundo = new SolidBrush(
                escolhido ? Tema.CartaoClaro : Tema.Campo))
                g.FillRectangle(fundo, e.Bounds);
            if (escolhido)
                using (Pen borda = new Pen(Tema.Verde))
                    g.DrawRectangle(borda, e.Bounds.X, e.Bounds.Y,
                        e.Bounds.Width - 1, e.Bounds.Height - 1);
            if (item == null)
            {
                TextRenderer.DrawText(g, lista.Items[e.Index].ToString(),
                    lista.Font, e.Bounds, Tema.Texto,
                    TextFormatFlags.Left | TextFormatFlags.VerticalCenter);
                return;
            }
            Image foto = IconesMod.Pegar(item.Slug, item.Titulo, delegate {
                try
                {
                    if (!lista.IsDisposed)
                        lista.BeginInvoke((MethodInvoker)delegate {
                            if (!lista.IsDisposed) lista.Invalidate();
                        });
                }
                catch { }
            });
            g.SmoothingMode = SmoothingMode.AntiAlias;
            Rectangle caixaFoto = new Rectangle(
                e.Bounds.X + 6, e.Bounds.Y + 4, 48, 48);
            using (GraphicsPath caminho = Desenho.Arredondado(caixaFoto, 9))
            {
                Region antes = g.Clip;
                g.SetClip(caminho);
                g.DrawImage(foto, caixaFoto);
                g.Clip = antes;
                using (Pen borda = new Pen(Tema.Borda))
                    g.DrawPath(borda, caminho);
            }
            int textoX = e.Bounds.X + 64;
            int textoLargura = e.Bounds.Width - 72;
            TextRenderer.DrawText(g,
                (item.Marcado ? "✔ " : "") + item.Titulo,
                new Font("Segoe UI", 11.5f, FontStyle.Bold),
                new Rectangle(textoX, e.Bounds.Y + 5, textoLargura, 24),
                Tema.Texto, TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
            string segunda = item.Descricao ?? "";
            if (!string.IsNullOrEmpty(item.Extra))
                segunda = segunda.Length > 0 ? segunda + "  ·  " + item.Extra
                    : item.Extra;
            TextRenderer.DrawText(g, segunda,
                new Font("Segoe UI", 9.5f),
                new Rectangle(textoX, e.Bounds.Y + 30, textoLargura, 22),
                Tema.TextoFraco,
                TextFormatFlags.Left | TextFormatFlags.EndEllipsis);
        }
        void EncherListaComFoto(ListBox lista, List<Modrinth.Resultado> achados,
            string pastaInstancia)
        {
            lista.Items.Clear();
            foreach (Modrinth.Resultado r in achados)
            {
                bool tem = pastaInstancia != null &&
                    Modrinth.JaTem(pastaInstancia, r.Slug) != null;
                lista.Items.Add(new ItemComFoto {
                    Slug = r.Slug, Titulo = r.Titulo, Descricao = r.Descricao,
                    Extra = Modrinth.NumeroBonito(r.Downloads) + " downloads" +
                        (string.IsNullOrEmpty(r.Autor) ? "" : " · por " + r.Autor),
                    Marcado = tem
                });
            }
        }
        Label RotuloAba(Form f, string texto, int x, int y, int largura)
        {
            Label l = new Label {
                Text = texto, Left = x, Top = y, Width = largura, Height = 44,
                ForeColor = Tema.TextoFraco, Font = new Font("Segoe UI", 10.5f),
                Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Bottom
            };
            f.Controls.Add(l);
            return l;
        }
    }
}

namespace ZimPlay
{
    partial class Janela
    {
        // ---------- mods instalados: fotinha + ligar/desligar ----------
        void ModsInstaladosLigaDesliga()
        {
            Instancia instancia = InstanciaAtual();
            string pastaInstancia = PastaDaInstancia(instancia);
            using (Form f = JanelaAba("Mods instalados do ZIM Play", 920, 660))
            {
                TituloAba(f, "Mods instalados",
                    "Fotinha e descrição de cada mod, igual nas lojas grandes. " +
                    "Desligar não apaga: o arquivo ganha .disabled e o jogo ignora. " +
                    "Dá para selecionar vários com Ctrl ou Shift.");
                ListBox lista = ListaComFoto(f, 24, 104, 600, 440);
                lista.SelectionMode = SelectionMode.MultiExtended;
                Label estado = RotuloAba(f, "", 24, 560, 600);
                List<string> arquivos = new List<string>();
                Action recarregar = null;
                recarregar = delegate {
                    lista.Items.Clear();
                    arquivos.Clear();
                    Dictionary<string, Modrinth.ItemInstalado> porArquivo =
                        new Dictionary<string, Modrinth.ItemInstalado>(
                            StringComparer.OrdinalIgnoreCase);
                    foreach (Modrinth.ItemInstalado i in
                        Modrinth.LerRegistro(pastaInstancia))
                        if (!string.IsNullOrEmpty(i.Arquivo))
                            porArquivo[i.Arquivo] = i;
                    foreach (string sub in new string[] {
                        "mods", "resourcepacks", "shaderpacks", "datapacks" })
                    {
                        string pasta = Path.Combine(pastaInstancia, sub);
                        if (!Directory.Exists(pasta)) continue;
                        string[] encontrados = Directory.GetFiles(pasta);
                        Array.Sort(encontrados);
                        foreach (string arquivo in encontrados)
                        {
                            string nome = Path.GetFileName(arquivo);
                            if (nome.EndsWith(".baixando")) continue;
                            bool desligado = nome.EndsWith(".disabled",
                                StringComparison.OrdinalIgnoreCase);
                            string nomeLimpo = desligado
                                ? nome.Substring(0, nome.Length - 9) : nome;
                            Modrinth.ItemInstalado item;
                            porArquivo.TryGetValue(nomeLimpo, out item);
                            arquivos.Add(arquivo);
                            lista.Items.Add(new ItemComFoto {
                                Slug = item != null ? item.Slug : "",
                                Titulo = (item != null && item.Titulo != null
                                    ? item.Titulo : nomeLimpo) +
                                    (desligado ? "  (DESLIGADO)" : ""),
                                Descricao = sub + " · " + nomeLimpo,
                                Extra = Arquivos.TamanhoBonito(
                                    new FileInfo(arquivo).Length),
                                Marcado = !desligado
                            });
                        }
                    }
                    estado.Text = arquivos.Count == 0
                        ? "Nada instalado nesta instância ainda. Passe na Loja de mods."
                        : arquivos.Count + " arquivo(s). Selecione e ligue/desligue " +
                          "sem apagar nada.";
                };
                recarregar();
                Action alternar = delegate {
                    int mudados = 0;
                    foreach (int idx in lista.SelectedIndices)
                    {
                        if (idx < 0 || idx >= arquivos.Count) continue;
                        string arquivo = arquivos[idx];
                        try
                        {
                            if (arquivo.EndsWith(".disabled",
                                StringComparison.OrdinalIgnoreCase))
                            {
                                string destino = arquivo.Substring(
                                    0, arquivo.Length - 9);
                                if (!File.Exists(destino))
                                { File.Move(arquivo, destino); mudados++; }
                            }
                            else
                            {
                                string destino = arquivo + ".disabled";
                                if (!File.Exists(destino))
                                { File.Move(arquivo, destino); mudados++; }
                            }
                        }
                        catch (Exception ex)
                        {
                            MessageBox.Show("Não consegui mexer em " +
                                Path.GetFileName(arquivo) + ": " + ex.Message,
                                "Mods instalados", MessageBoxButtons.OK,
                                MessageBoxIcon.Warning);
                        }
                    }
                    if (mudados == 0)
                        MessageBox.Show("Selecione pelo menos um mod na lista " +
                            "(Ctrl ou Shift seleciona vários).", "Mods instalados",
                            MessageBoxButtons.OK, MessageBoxIcon.Information);
                    recarregar();
                };
                BotaoAba(f, "Ligar / desligar selecionados", 640, 104, 256, 52, true,
                    delegate { alternar(); });
                BotaoAba(f, "Abrir pasta mods", 640, 166, 256, 44, false, delegate {
                    string pasta = Path.Combine(pastaInstancia, "mods");
                    Directory.CreateDirectory(pasta);
                    try { Process.Start(pasta); } catch { }
                });
                BotaoAba(f, "Loja de mods", 640, 220, 256, 44, false, delegate {
                    f.Close(); LojaMods();
                });
                BotaoAba(f, "Fechar", 640, 560, 256, 44, false,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
        }

        // ---------- mundos e capturas ----------
        void MundosECapturas()
        {
            Instancia instancia = InstanciaAtual();
            string pastaInstancia = PastaDaInstancia(instancia);
            using (Form f = JanelaAba("Mundos e capturas do ZIM Play", 920, 660))
            {
                TituloAba(f, "Mundos e capturas de tela",
                    "Mundos da instância " + instancia.Nome + ": copiar, renomear " +
                    "e apagar (com confirmação). Embaixo, suas fotos do jogo (F2).");
                ListBox lista = new ListBox {
                    Left = 24, Top = 104, Width = 560, Height = 250,
                    Font = new Font("Segoe UI", 11F), BackColor = Tema.Campo,
                    ForeColor = Tema.Texto, BorderStyle = BorderStyle.FixedSingle };
                f.Controls.Add(lista);
                List<string> mundos = new List<string>();
                Action recarregar = delegate {
                    lista.Items.Clear(); mundos.Clear();
                    string saves = Path.Combine(pastaInstancia, "saves");
                    if (Directory.Exists(saves))
                        foreach (string pasta in Directory.GetDirectories(saves))
                        {
                            mundos.Add(pasta);
                            lista.Items.Add(Path.GetFileName(pasta) + "  (" +
                                Arquivos.TamanhoBonito(Arquivos.TamanhoPasta(pasta)) +
                                ", mexido em " + Directory.GetLastWriteTime(pasta)
                                    .ToString("dd/MM/yyyy HH:mm") + ")");
                        }
                    if (mundos.Count == 0)
                        lista.Items.Add("Ainda não tem mundo nesta instância.");
                };
                recarregar();
                Func<string> mundoEscolhido = delegate {
                    return lista.SelectedIndex >= 0 &&
                        lista.SelectedIndex < mundos.Count
                        ? mundos[lista.SelectedIndex] : null;
                };
                BotaoAba(f, "Copiar mundo", 600, 104, 296, 44, false, delegate {
                    string mundo = mundoEscolhido(); if (mundo == null) return;
                    string nome = NomeUnicoPasta(Path.GetDirectoryName(mundo),
                        Path.GetFileName(mundo) + " (cópia)");
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            Arquivos.CopiarPasta(mundo,
                                Path.Combine(Path.GetDirectoryName(mundo), nome),
                                delegate(string t) { Avisar(t, 50); });
                            f.BeginInvoke((MethodInvoker)delegate {
                                recarregar();
                                Avisar("Mundo copiado: " + nome, 100);
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                Erro("Não consegui copiar o mundo.", ex);
                            });
                        }
                    });
                    th.IsBackground = true; th.Start();
                });
                BotaoAba(f, "Renomear mundo", 600, 158, 296, 44, false, delegate {
                    string mundo = mundoEscolhido(); if (mundo == null) return;
                    string novo = PerguntarTexto("Renomear mundo",
                        "Novo nome da pasta do mundo:");
                    if (string.IsNullOrEmpty(novo)) return;
                    novo = Arquivos.LimparNome(novo.Trim());
                    string destino = Path.Combine(Path.GetDirectoryName(mundo), novo);
                    if (Directory.Exists(destino))
                    {
                        MessageBox.Show("Já existe um mundo com esse nome.",
                            "Mundos", MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                        return;
                    }
                    try { Directory.Move(mundo, destino); recarregar(); }
                    catch (Exception ex) { Erro("Não consegui renomear.", ex); }
                });
                BotaoAba(f, "Apagar mundo...", 600, 212, 296, 44, false, delegate {
                    string mundo = mundoEscolhido(); if (mundo == null) return;
                    if (MessageBox.Show("Apagar o mundo \"" +
                            Path.GetFileName(mundo) + "\" para sempre?\n\n" +
                            "Isso não tem volta. Se quiser guardar, faça um " +
                            "backup antes (botão Backup na tela inicial).",
                            "Apagar mundo", MessageBoxButtons.YesNo,
                            MessageBoxIcon.Warning) != DialogResult.Yes) return;
                    try { Directory.Delete(mundo, true); recarregar(); }
                    catch (Exception ex) { Erro("Não consegui apagar.", ex); }
                });
                BotaoAba(f, "Backup deste mundo", 600, 266, 296, 44, true, delegate {
                    string mundo = mundoEscolhido(); if (mundo == null) return;
                    string pastaBackup = Path.Combine(raiz, "backups");
                    Directory.CreateDirectory(pastaBackup);
                    string destino = Path.Combine(pastaBackup,
                        Arquivos.LimparNome(Path.GetFileName(mundo)) + "-" +
                        DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".zip");
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            ZipFile.CreateFromDirectory(mundo, destino);
                            f.BeginInvoke((MethodInvoker)delegate {
                                MessageBox.Show("Backup pronto!\n\n" + destino,
                                    "Mundos", MessageBoxButtons.OK,
                                    MessageBoxIcon.Information);
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                Erro("O backup não deu certo.", ex);
                            });
                        }
                    });
                    th.IsBackground = true; th.Start();
                });
                // capturas
                Label tituloFotos = new Label {
                    Text = "Capturas de tela (tecla F2 dentro do jogo)",
                    Left = 24, Top = 370, AutoSize = true,
                    Font = new Font("Segoe UI", 13F, FontStyle.Bold),
                    ForeColor = Tema.Texto };
                f.Controls.Add(tituloFotos);
                Panel galeria = new Panel {
                    Left = 24, Top = 404, Width = 872, Height = 170,
                    AutoScroll = true, BackColor = Tema.Campo,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right |
                             AnchorStyles.Top | AnchorStyles.Bottom };
                f.Controls.Add(galeria);
                string pastaFotos = Path.Combine(pastaInstancia, "screenshots");
                int x = 8;
                if (Directory.Exists(pastaFotos))
                {
                    string[] fotos = Directory.GetFiles(pastaFotos, "*.png");
                    Array.Sort(fotos);
                    Array.Reverse(fotos);
                    foreach (string foto in fotos)
                    {
                        if (x > 4000) break;
                        string caminhoFoto = foto;
                        PictureBox pb = new PictureBox {
                            Left = x, Top = 8, Width = 220, Height = 132,
                            SizeMode = PictureBoxSizeMode.Zoom,
                            BackColor = Tema.Cartao, Cursor = Cursors.Hand };
                        try
                        {
                            using (FileStream fs = File.OpenRead(foto))
                            using (Image img = Image.FromStream(fs))
                                pb.Image = new Bitmap(img, 220,
                                    Math.Max(1, 220 * img.Height / Math.Max(1, img.Width)));
                        }
                        catch { continue; }
                        pb.Click += delegate {
                            try { Process.Start(caminhoFoto); } catch { }
                        };
                        galeria.Controls.Add(pb);
                        Label nomeFoto = new Label {
                            Text = Path.GetFileName(foto), Left = x, Top = 144,
                            Width = 220, Height = 18, ForeColor = Tema.TextoFraco,
                            Font = new Font("Segoe UI", 8.5f) };
                        galeria.Controls.Add(nomeFoto);
                        x += 232;
                    }
                    if (fotos.Length == 0)
                        galeria.Controls.Add(new Label {
                            Text = "Nenhuma captura ainda. Dentro do jogo, aperte F2.",
                            Left = 12, Top = 12, AutoSize = true,
                            ForeColor = Tema.TextoFraco });
                }
                BotaoAba(f, "Abrir pasta das capturas", 24, 586, 280, 40, false,
                    delegate {
                        Directory.CreateDirectory(pastaFotos);
                        try { Process.Start(pastaFotos); } catch { }
                    });
                BotaoAba(f, "Fechar", 716, 586, 180, 40, false,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
        }
        string NomeUnicoPasta(string pastaPai, string nome)
        {
            string candidato = nome;
            int n = 2;
            while (Directory.Exists(Path.Combine(pastaPai, candidato)))
                candidato = nome + " " + n++;
            return candidato;
        }

        // ---------- servidores com ping ----------
        void Servidores()
        {
            using (Form f = JanelaAba("Servidores do ZIM Play", 900, 640))
            {
                TituloAba(f, "Servidores",
                    "Guarde os servidores dos amigos, veja o ping e quem está " +
                    "online, e entre direto ao apertar JOGAR.");
                ListBox lista = new ListBox {
                    Left = 24, Top = 104, Width = 560, Height = 400,
                    Font = new Font("Segoe UI", 11F), BackColor = Tema.Campo,
                    ForeColor = Tema.Texto, BorderStyle = BorderStyle.FixedSingle };
                f.Controls.Add(lista);
                Label estado = RotuloAba(f, "", 24, 520, 852);
                Action recarregar = delegate {
                    lista.Items.Clear();
                    if (config.Servidores == null)
                        config.Servidores = new List<string>();
                    foreach (string s in config.Servidores)
                    {
                        string[] partes = s.Split('|');
                        lista.Items.Add(partes.Length > 1
                            ? partes[0] + "  —  " + partes[1] : s);
                    }
                    if (lista.Items.Count == 0)
                        lista.Items.Add("Nenhum servidor guardado ainda.");
                };
                recarregar();
                Func<string[]> escolhido = delegate {
                    if (lista.SelectedIndex < 0 ||
                        lista.SelectedIndex >= config.Servidores.Count) return null;
                    return config.Servidores[lista.SelectedIndex].Split('|');
                };
                BotaoAba(f, "Adicionar servidor", 600, 104, 276, 44, true, delegate {
                    string nome = PerguntarTexto("Adicionar servidor",
                        "Nome do servidor (ex.: Servidor do amigo):");
                    if (string.IsNullOrEmpty(nome)) return;
                    string endereco = PerguntarTexto("Adicionar servidor",
                        "Endereço (ex.: jogar.exemplo.com ou 123.45.67.89:25565):");
                    if (string.IsNullOrEmpty(endereco)) return;
                    config.Servidores.Add(nome.Trim().Replace("|", " ") + "|" +
                        endereco.Trim());
                    SalvarConfig(); recarregar();
                });
                BotaoAba(f, "Ver ping e jogadores", 600, 158, 276, 44, false, delegate {
                    string[] s = escolhido(); if (s == null) return;
                    string endereco = s.Length > 1 ? s[1] : s[0];
                    estado.Text = "Perguntando para " + endereco + "...";
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            int jogadores, maximo; string versao;
                            string resultado = Pacotes.PingServidor(endereco,
                                out jogadores, out maximo, out versao);
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = s[0] + " (" + endereco + "): " + resultado;
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = s[0] + " (" + endereco +
                                    "): não respondeu — pode estar desligado ou " +
                                    "o endereço está errado. (" + ex.Message + ")";
                            });
                        }
                    });
                    th.IsBackground = true; th.Start();
                });
                BotaoAba(f, "Usar no próximo JOGAR", 600, 212, 276, 44, false, delegate {
                    string[] s = escolhido(); if (s == null) return;
                    string endereco = s.Length > 1 ? s[1] : s[0];
                    InstanciaAtual().Servidor = endereco;
                    servidor.Text = endereco;
                    SalvarConfig();
                    estado.Text = "Pronto: ao apertar JOGAR, entra direto em " +
                        endereco + ". Para jogar sozinho, apague o campo " +
                        "\"Servidor favorito\" na tela inicial.";
                });
                BotaoAba(f, "Apagar servidor", 600, 266, 276, 44, false, delegate {
                    if (lista.SelectedIndex < 0 ||
                        lista.SelectedIndex >= config.Servidores.Count) return;
                    config.Servidores.RemoveAt(lista.SelectedIndex);
                    SalvarConfig(); recarregar();
                });
                BotaoAba(f, "Fechar", 600, 520, 276, 44, false,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
        }

        // ---------- instância: duplicar, foto, grupo, memória, Java ----------
        void InstanciaExtra()
        {
            Instancia instancia = InstanciaAtual();
            using (Form f = JanelaAba("Instância do ZIM Play", 820, 640))
            {
                TituloAba(f, "Instância: " + instancia.Nome,
                    "Minecraft " + instancia.Versao + " com " +
                    NomeLoader(instancia.Loader) +
                    (string.IsNullOrEmpty(instancia.Grupo)
                        ? "" : " · grupo " + instancia.Grupo) +
                    ". Memória e Java daqui valem só para esta instância.");
                PictureBox foto = new PictureBox {
                    Left = 24, Top = 104, Width = 96, Height = 96,
                    SizeMode = PictureBoxSizeMode.Zoom, BackColor = Tema.Campo };
                if (!string.IsNullOrEmpty(instancia.Icone) &&
                    File.Exists(instancia.Icone))
                {
                    try
                    {
                        using (FileStream fs = File.OpenRead(instancia.Icone))
                        using (Image img = Image.FromStream(fs))
                            foto.Image = new Bitmap(img);
                    }
                    catch { }
                }
                else foto.Image = IconesMod.Reserva(instancia.Nome);
                f.Controls.Add(foto);
                BotaoAba(f, "Escolher foto da instância", 136, 104, 300, 44, false,
                    delegate {
                        using (OpenFileDialog dlg = new OpenFileDialog {
                            Title = "Foto da instância",
                            Filter = "Imagens|*.png;*.jpg;*.jpeg;*.bmp" })
                        {
                            if (dlg.ShowDialog() != DialogResult.OK) return;
                            try
                            {
                                string pastaIcones = Path.Combine(raiz, "icones-instancias");
                                Directory.CreateDirectory(pastaIcones);
                                string destino = Path.Combine(pastaIcones,
                                    Arquivos.LimparNome(instancia.Nome) + ".png");
                                using (Image img = Image.FromFile(dlg.FileName))
                                using (Bitmap pequena = new Bitmap(96, 96))
                                {
                                    using (Graphics g = Graphics.FromImage(pequena))
                                        g.DrawImage(img, 0, 0, 96, 96);
                                    pequena.Save(destino,
                                        System.Drawing.Imaging.ImageFormat.Png);
                                }
                                instancia.Icone = destino;
                                SalvarConfig();
                                foto.Image = new Bitmap(destino);
                            }
                            catch (Exception ex)
                            { Erro("Não consegui usar essa foto.", ex); }
                        }
                    });
                BotaoAba(f, "Duplicar esta instância", 136, 158, 300, 44, true, delegate {
                    string nome = NomeUnicoInstancia(instancia.Nome + " (cópia)");
                    Instancia copia = new Instancia {
                        Nome = nome, Versao = instancia.Versao,
                        Loader = instancia.Loader,
                        LoaderVersao = instancia.LoaderVersao,
                        PacoteLeve = instancia.PacoteLeve,
                        PerfilGrafico = instancia.PerfilGrafico,
                        Grupo = instancia.Grupo, Icone = instancia.Icone,
                        MemoriaMB = instancia.MemoriaMB,
                        JavaCaminho = instancia.JavaCaminho,
                        ModpackSlug = instancia.ModpackSlug,
                        ModpackTitulo = instancia.ModpackTitulo,
                        ModpackVersaoId = instancia.ModpackVersaoId,
                        ModpackNumero = instancia.ModpackNumero
                    };
                    string origem = PastaDaInstancia(instancia);
                    string destino = PastaDaInstancia(copia);
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            Arquivos.CopiarPasta(origem, destino,
                                delegate(string t) { Avisar(t, 50); });
                            BeginInvoke((MethodInvoker)delegate {
                                config.Instancias.Add(copia);
                                SalvarConfig(); RecarregarCombos();
                                Avisar("Instância duplicada: " + nome, 100);
                                f.Close();
                            });
                        }
                        catch (Exception ex)
                        {
                            BeginInvoke((MethodInvoker)delegate {
                                Erro("Não consegui duplicar.", ex);
                            });
                        }
                    });
                    th.IsBackground = true; th.Start();
                });
                Label rotGrupo = new Label {
                    Text = "Grupo (ex.: Leves, Modpacks, Amigos):",
                    Left = 24, Top = 226, AutoSize = true, ForeColor = Tema.Texto };
                f.Controls.Add(rotGrupo);
                TextBox grupo = new TextBox {
                    Left = 24, Top = 254, Width = 412, Height = 32,
                    Text = instancia.Grupo ?? "", Font = new Font("Segoe UI", 12F),
                    BackColor = Tema.Campo, ForeColor = Tema.Texto };
                f.Controls.Add(grupo);
                Label rotMemoria = new Label {
                    Text = "Memória do jogo nesta instância (MB, 0 = automático):",
                    Left = 24, Top = 302, AutoSize = true, ForeColor = Tema.Texto };
                f.Controls.Add(rotMemoria);
                NumericUpDown memoria = new NumericUpDown {
                    Left = 24, Top = 330, Width = 180, Height = 32,
                    Minimum = 0, Maximum = 16384, Increment = 256,
                    Value = Math.Min(16384, instancia.MemoriaMB),
                    Font = new Font("Segoe UI", 12F),
                    BackColor = Tema.Campo, ForeColor = Tema.Texto };
                f.Controls.Add(memoria);
                Label rotJava = new Label {
                    Text = "Java desta instância (vazio = automático):",
                    Left = 24, Top = 378, AutoSize = true, ForeColor = Tema.Texto };
                f.Controls.Add(rotJava);
                TextBox java = new TextBox {
                    Left = 24, Top = 406, Width = 412, Height = 32,
                    Text = instancia.JavaCaminho ?? "",
                    Font = new Font("Segoe UI", 11F),
                    BackColor = Tema.Campo, ForeColor = Tema.Texto };
                f.Controls.Add(java);
                BotaoAba(f, "Procurar javaw.exe", 452, 404, 220, 40, false, delegate {
                    using (OpenFileDialog dlg = new OpenFileDialog {
                        Title = "Escolha o javaw.exe",
                        Filter = "Java|javaw.exe;java.exe" })
                        if (dlg.ShowDialog() == DialogResult.OK)
                            java.Text = dlg.FileName;
                });
                Label gruposExistentes = new Label {
                    Left = 452, Top = 226, Width = 344, Height = 120,
                    ForeColor = Tema.TextoFraco, Font = new Font("Segoe UI", 10.5f) };
                HashSet<string> grupos = new HashSet<string>();
                foreach (Instancia i in config.Instancias)
                    if (!string.IsNullOrEmpty(i.Grupo)) grupos.Add(i.Grupo);
                gruposExistentes.Text = grupos.Count == 0
                    ? "Grupos servem para organizar: escreva um nome e as " +
                      "instâncias do mesmo grupo ficam juntinhas na lista."
                    : "Grupos que já existem:\n" +
                      string.Join("\n", new List<string>(grupos).ToArray());
                f.Controls.Add(gruposExistentes);
                BotaoAba(f, "Salvar", 24, 470, 220, 48, true, delegate {
                    instancia.Grupo = grupo.Text.Trim();
                    instancia.MemoriaMB = (int)memoria.Value;
                    instancia.JavaCaminho = java.Text.Trim();
                    SalvarConfig();
                    RecarregarCombos();
                    Avisar("Ajustes da instância salvos.", -1);
                    f.Close();
                });
                BotaoAba(f, "Fechar", 260, 470, 180, 48, false,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
        }

        // ---------- skins salvas, capas e editor simples ----------
        void SkinsSalvas()
        {
            Conta conta = ContaAtual();
            string pastaSkins = Path.Combine(raiz, "skins-salvas");
            Directory.CreateDirectory(pastaSkins);
            using (Form f = JanelaAba("Skins do ZIM Play", 920, 660))
            {
                TituloAba(f, "Skins salvas e capas",
                    "Guarde suas skins aqui, veja o personagem e troque com um " +
                    "clique (conta Microsoft). Editor simples: pintar pixel a pixel.");
                Panel galeria = new Panel {
                    Left = 24, Top = 104, Width = 560, Height = 420,
                    AutoScroll = true, BackColor = Tema.Campo };
                f.Controls.Add(galeria);
                Label estado = RotuloAba(f, "", 24, 540, 852);
                string skinEscolhida = null;
                Action recarregar = null;
                recarregar = delegate {
                    galeria.Controls.Clear();
                    int x = 10, y = 10;
                    string[] arquivos = Directory.GetFiles(pastaSkins, "*.png");
                    Array.Sort(arquivos);
                    foreach (string arquivo in arquivos)
                    {
                        string caminho = arquivo;
                        Panel cartao = new Panel {
                            Left = x, Top = y, Width = 128, Height = 168,
                            BackColor = Tema.Cartao, Cursor = Cursors.Hand };
                        PictureBox pb = new PictureBox {
                            Left = 24, Top = 6, Width = 80, Height = 104,
                            SizeMode = PictureBoxSizeMode.Zoom };
                        try
                        {
                            using (FileStream fs = File.OpenRead(arquivo))
                            using (Bitmap skinBmp = new Bitmap(fs))
                                pb.Image = Skin.MontarPersonagem(skinBmp);
                        }
                        catch { pb.Image = IconesMod.Reserva(
                            Path.GetFileNameWithoutExtension(arquivo)); }
                        cartao.Controls.Add(pb);
                        Label nome = new Label {
                            Text = Path.GetFileNameWithoutExtension(arquivo),
                            Left = 4, Top = 116, Width = 120, Height = 36,
                            ForeColor = Tema.Texto, Font = new Font("Segoe UI", 9F),
                            TextAlign = ContentAlignment.TopCenter };
                        cartao.Controls.Add(nome);
                        EventHandler escolher = delegate {
                            skinEscolhida = caminho;
                            estado.Text = "Skin escolhida: " +
                                Path.GetFileName(caminho) +
                                ". Aperte \"Usar esta skin\".";
                        };
                        cartao.Click += escolher;
                        pb.Click += escolher;
                        nome.Click += escolher;
                        galeria.Controls.Add(cartao);
                        x += 140;
                        if (x > 430) { x = 10; y += 180; }
                    }
                    if (arquivos.Length == 0)
                        galeria.Controls.Add(new Label {
                            Text = "Nenhuma skin salva ainda.\nAdicione uma imagem " +
                                   "de skin (64x64) no botão ao lado.",
                            Left = 14, Top = 14, Width = 500, Height = 60,
                            ForeColor = Tema.TextoFraco });
                };
                recarregar();
                BotaoAba(f, "Adicionar skin (.png)", 600, 104, 296, 44, false, delegate {
                    using (OpenFileDialog dlg = new OpenFileDialog {
                        Title = "Escolha a skin (PNG 64x64 ou 64x32)",
                        Filter = "Skin PNG|*.png" })
                    {
                        if (dlg.ShowDialog() != DialogResult.OK) return;
                        try
                        {
                            using (Image img = Image.FromFile(dlg.FileName))
                                if (img.Width != 64 ||
                                    (img.Height != 64 && img.Height != 32))
                                {
                                    MessageBox.Show("Essa imagem não é uma skin " +
                                        "de Minecraft (tem que ser 64x64 ou 64x32).",
                                        "Skins", MessageBoxButtons.OK,
                                        MessageBoxIcon.Information);
                                    return;
                                }
                            string destino = Path.Combine(pastaSkins,
                                Arquivos.LimparNome(Path.GetFileNameWithoutExtension(
                                    dlg.FileName)) + ".png");
                            File.Copy(dlg.FileName, destino, true);
                            if (config.SkinsSalvas == null)
                                config.SkinsSalvas = new List<string>();
                            if (!config.SkinsSalvas.Contains(destino))
                                config.SkinsSalvas.Add(destino);
                            SalvarConfig();
                            recarregar();
                        }
                        catch (Exception ex) { Erro("Não consegui guardar a skin.", ex); }
                    }
                });
                BotaoAba(f, "Baixar skin pelo nome", 600, 158, 296, 44, false, delegate {
                    string nome = PerguntarTexto("Baixar skin pelo nome",
                        "Nome do jogador de verdade:");
                    if (string.IsNullOrEmpty(nome)) return;
                    nome = nome.Trim();
                    estado.Text = "Procurando a skin de " + nome + "...";
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            string url = Skin.UrlPeloNome(nome);
                            if (string.IsNullOrEmpty(url))
                                throw new Exception("não achei jogador com esse nome.");
                            string destino = Path.Combine(pastaSkins,
                                Arquivos.LimparNome(nome) + ".png");
                            Rede.BaixarArquivo(url, destino);
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Skin de " + nome + " guardada!";
                                recarregar();
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Não deu: " + Rede.TraduzirGeral(ex);
                            });
                        }
                    });
                    th.IsBackground = true; th.Start();
                });
                BotaoAba(f, "Usar esta skin", 600, 212, 296, 44, true, delegate {
                    if (skinEscolhida == null)
                    {
                        MessageBox.Show("Clique numa skin da galeria primeiro.",
                            "Skins", MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                        return;
                    }
                    if (conta.Tipo != "microsoft" ||
                        string.IsNullOrEmpty(conta.AccessToken))
                    {
                        MessageBox.Show("Para trocar a skin de verdade precisa " +
                            "entrar com a conta Microsoft (botão na tela inicial). " +
                            "O login depende da Mojang aprovar o aplicativo do " +
                            "ZIM Play; enquanto isso a skin fica guardada aqui.",
                            "Skins", MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                        return;
                    }
                    string caminho = skinEscolhida;
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            ContaMicrosoft.TrocarSkin(conta, caminho, false);
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Skin trocada na sua conta!";
                                MostrarSkin(true);
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                Erro("Não consegui trocar a skin.", ex);
                            });
                        }
                    });
                    th.IsBackground = true; th.Start();
                });
                BotaoAba(f, "Editor de skin simples", 600, 266, 296, 44, false, delegate {
                    EditorSkin(skinEscolhida, pastaSkins);
                    recarregar();
                });
                BotaoAba(f, "Capas da conta Microsoft", 600, 320, 296, 44, false, delegate {
                    if (conta.Tipo != "microsoft" ||
                        string.IsNullOrEmpty(conta.AccessToken))
                    {
                        MessageBox.Show("As capas aparecem aqui quando você entrar " +
                            "com a conta Microsoft. O login depende da Mojang " +
                            "aprovar o aplicativo do ZIM Play; capa oficial de " +
                            "evento não dá para pegar de graça por fora.",
                            "Capas", MessageBoxButtons.OK,
                            MessageBoxIcon.Information);
                        return;
                    }
                    estado.Text = "Procurando suas capas...";
                    Thread th = new Thread((ThreadStart)delegate {
                        try
                        {
                            Dictionary<string, object> perfil = Rede.GetJson(
                                "https://api.minecraftservices.com/minecraft/profile",
                                conta.AccessToken);
                            List<string> capas = new List<string>();
                            foreach (object c in J.Lista(J.Pegar(perfil, "capes")))
                            {
                                Dictionary<string, object> capa = J.Obj(c);
                                capas.Add((J.Txt(capa, "alias") ?? "capa") +
                                    (J.Txt(capa, "state") == "ACTIVE"
                                        ? " (em uso)" : ""));
                            }
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = capas.Count == 0
                                    ? "Sua conta não tem capas."
                                    : "Suas capas: " +
                                      string.Join(", ", capas.ToArray()) +
                                      ". Trocar capa é no site oficial do Minecraft.";
                            });
                        }
                        catch (Exception ex)
                        {
                            f.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = "Não deu: " + Rede.TraduzirGeral(ex);
                            });
                        }
                    });
                    th.IsBackground = true; th.Start();
                });
                BotaoAba(f, "Fechar", 600, 540, 296, 44, false,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
        }

        void EditorSkin(string caminhoInicial, string pastaSkins)
        {
            Bitmap skin;
            if (!string.IsNullOrEmpty(caminhoInicial) && File.Exists(caminhoInicial))
            {
                using (FileStream fs = File.OpenRead(caminhoInicial))
                    skin = new Bitmap(fs);
                if (skin.Width != 64 || skin.Height != 64)
                {
                    Bitmap nova = new Bitmap(64, 64);
                    using (Graphics g = Graphics.FromImage(nova))
                        g.DrawImage(skin, 0, 0);
                    skin.Dispose(); skin = nova;
                }
            }
            else
            {
                skin = new Bitmap(64, 64);
                using (Graphics g = Graphics.FromImage(skin))
                    g.Clear(Color.FromArgb(22, 163, 124));
            }
            using (Form f = JanelaAba("Editor de skin do ZIM Play", 760, 620))
            {
                TituloAba(f, "Editor de skin simples",
                    "Clique nos quadradinhos para pintar. A prévia do personagem " +
                    "atualiza junto. Salvar guarda na galeria.");
                Color corAtual = Color.FromArgb(46, 230, 168);
                PictureBox tela = new PictureBox {
                    Left = 24, Top = 104, Width = 384, Height = 384,
                    SizeMode = PictureBoxSizeMode.StretchImage,
                    BackColor = Tema.Campo, Cursor = Cursors.Cross };
                tela.Image = new Bitmap(skin, 384, 384);
                f.Controls.Add(tela);
                PictureBox previa = new PictureBox {
                    Left = 440, Top = 104, Width = 180, Height = 228,
                    SizeMode = PictureBoxSizeMode.Zoom, BackColor = Tema.Campo };
                previa.Image = Skin.MontarPersonagem(skin);
                f.Controls.Add(previa);
                Action atualizar = delegate {
                    Image antiga = tela.Image;
                    tela.Image = new Bitmap(skin, 384, 384);
                    if (antiga != null) antiga.Dispose();
                    Image antigaPrevia = previa.Image;
                    previa.Image = Skin.MontarPersonagem(skin);
                    if (antigaPrevia != null) antigaPrevia.Dispose();
                };
                tela.MouseDown += delegate(object s, MouseEventArgs e) {
                    int px = Math.Max(0, Math.Min(63, e.X * 64 / 384));
                    int py = Math.Max(0, Math.Min(63, e.Y * 64 / 384));
                    if (e.Button == MouseButtons.Right)
                        skin.SetPixel(px, py, Color.Transparent);
                    else
                        skin.SetPixel(px, py, corAtual);
                    atualizar();
                };
                tela.MouseMove += delegate(object s, MouseEventArgs e) {
                    if (e.Button == MouseButtons.None) return;
                    int px = Math.Max(0, Math.Min(63, e.X * 64 / 384));
                    int py = Math.Max(0, Math.Min(63, e.Y * 64 / 384));
                    skin.SetPixel(px, py,
                        e.Button == MouseButtons.Right
                            ? Color.Transparent : corAtual);
                    atualizar();
                };
                BotaoAba(f, "Escolher cor", 440, 352, 220, 44, false, delegate {
                    using (ColorDialog dlg = new ColorDialog { Color = corAtual })
                        if (dlg.ShowDialog() == DialogResult.OK)
                            corAtual = dlg.Color;
                });
                Label dica = new Label {
                    Text = "Botão direito apaga (transparente).\n" +
                           "A grade é a skin aberta: rosto em cima à esquerda.",
                    Left = 440, Top = 410, Width = 296, Height = 60,
                    ForeColor = Tema.TextoFraco, Font = new Font("Segoe UI", 10F) };
                f.Controls.Add(dica);
                BotaoAba(f, "Salvar na galeria", 24, 510, 240, 48, true, delegate {
                    string nome = PerguntarTexto("Salvar skin", "Nome da skin:");
                    if (string.IsNullOrEmpty(nome)) return;
                    string destino = Path.Combine(pastaSkins,
                        Arquivos.LimparNome(nome.Trim()) + ".png");
                    skin.Save(destino, System.Drawing.Imaging.ImageFormat.Png);
                    MessageBox.Show("Skin guardada na galeria: " + destino,
                        "Editor de skin", MessageBoxButtons.OK,
                        MessageBoxIcon.Information);
                    f.Close();
                });
                BotaoAba(f, "Fechar sem salvar", 280, 510, 220, 48, false,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
            skin.Dispose();
        }

        // ---------- controles ----------
        void Controles()
        {
            Instancia instancia = InstanciaAtual();
            string pasta = PastaDaInstancia(instancia);
            Dictionary<string, string> opcoes = Otimizacao.LerOpcoes(pasta);
            string[][] teclas = new string[][] {
                new string[] { "key_key.forward", "Andar para frente" },
                new string[] { "key_key.back", "Andar para trás" },
                new string[] { "key_key.left", "Andar para esquerda" },
                new string[] { "key_key.right", "Andar para direita" },
                new string[] { "key_key.jump", "Pular" },
                new string[] { "key_key.sneak", "Agachar" },
                new string[] { "key_key.sprint", "Correr" },
                new string[] { "key_key.inventory", "Inventário" },
                new string[] { "key_key.drop", "Jogar item fora" },
                new string[] { "key_key.chat", "Chat" },
                new string[] { "key_key.playerlist", "Lista de jogadores" },
                new string[] { "key_key.pickItem", "Pegar bloco (criativo)" },
                new string[] { "key_key.screenshot", "Captura de tela" },
                new string[] { "key_key.togglePerspective", "Trocar câmera" },
                new string[] { "key_key.fullscreen", "Tela cheia" },
                new string[] { "key_key.attack", "Atacar / quebrar" },
                new string[] { "key_key.use", "Usar / colocar bloco" },
            };
            using (Form f = JanelaAba("Controles do ZIM Play", 820, 660))
            {
                TituloAba(f, "Controles do jogo",
                    "Instância " + instancia.Nome + ". Clique numa linha e aperte " +
                    "a tecla nova. Vale na próxima vez que abrir o jogo.");
                ListBox lista = new ListBox {
                    Left = 24, Top = 104, Width = 560, Height = 440,
                    Font = new Font("Segoe UI", 11.5f), BackColor = Tema.Campo,
                    ForeColor = Tema.Texto, BorderStyle = BorderStyle.FixedSingle };
                f.Controls.Add(lista);
                Action recarregar = delegate {
                    lista.Items.Clear();
                    foreach (string[] t in teclas)
                    {
                        string valor;
                        opcoes.TryGetValue(t[0], out valor);
                        lista.Items.Add(t[1] + "  —  " +
                            NomeTecla(valor));
                    }
                };
                recarregar();
                Label estado = RotuloAba(f,
                    "Clique numa linha e aperte a tecla nova no teclado.",
                    24, 560, 772);
                lista.KeyDown += delegate(object s, KeyEventArgs e) {
                    int idx = lista.SelectedIndex;
                    if (idx < 0 || idx >= teclas.Length) return;
                    e.SuppressKeyPress = true;
                    string codigo = CodigoTeclaMinecraft(e.KeyCode);
                    if (codigo == null)
                    {
                        estado.Text = "Essa tecla o Minecraft não aceita aqui. " +
                            "Tente uma letra, número ou F1-F12.";
                        return;
                    }
                    opcoes[teclas[idx][0]] = codigo;
                    recarregar();
                    lista.SelectedIndex = idx;
                    estado.Text = teclas[idx][1] + " agora é " +
                        NomeTecla(codigo) + ". Aperte Salvar.";
                };
                BotaoAba(f, "Salvar controles", 600, 104, 196, 48, true, delegate {
                    Directory.CreateDirectory(pasta);
                    Dictionary<string, string> atuais = Otimizacao.LerOpcoes(pasta);
                    foreach (string[] t in teclas)
                    {
                        string valor;
                        if (opcoes.TryGetValue(t[0], out valor))
                            atuais[t[0]] = valor;
                    }
                    GravarOpcoesPublico(pasta, atuais);
                    estado.Text = "Controles salvos! Vale ao abrir o jogo.";
                });
                BotaoAba(f, "Voltar ao padrão", 600, 162, 196, 44, false, delegate {
                    foreach (string[] t in teclas) opcoes.Remove(t[0]);
                    recarregar();
                    estado.Text = "Padrão de volta na lista. Aperte Salvar para valer.";
                });
                BotaoAba(f, "Fechar", 600, 560, 196, 44, false,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
        }
        static string NomeTecla(string codigo)
        {
            if (string.IsNullOrEmpty(codigo)) return "(padrão do jogo)";
            string c = codigo.Replace("key.keyboard.", "")
                .Replace("key.mouse.", "mouse ");
            if (c.Length == 1) return c.ToUpperInvariant();
            return c;
        }
        static string CodigoTeclaMinecraft(Keys tecla)
        {
            if (tecla >= Keys.A && tecla <= Keys.Z)
                return "key.keyboard." + tecla.ToString().ToLowerInvariant();
            if (tecla >= Keys.D0 && tecla <= Keys.D9)
                return "key.keyboard." + (tecla - Keys.D0);
            if (tecla >= Keys.F1 && tecla <= Keys.F12)
                return "key.keyboard.f" + (tecla - Keys.F1 + 1);
            switch (tecla)
            {
                case Keys.Space: return "key.keyboard.space";
                case Keys.ShiftKey: case Keys.LShiftKey:
                    return "key.keyboard.left.shift";
                case Keys.ControlKey: case Keys.LControlKey:
                    return "key.keyboard.left.control";
                case Keys.Tab: return "key.keyboard.tab";
                case Keys.Escape: return "key.keyboard.escape";
                case Keys.Enter: return "key.keyboard.enter";
                case Keys.Up: return "key.keyboard.up";
                case Keys.Down: return "key.keyboard.down";
                case Keys.Left: return "key.keyboard.left";
                case Keys.Right: return "key.keyboard.right";
                case Keys.E: return "key.keyboard.e";
                default: return null;
            }
        }
        void GravarOpcoesPublico(string pasta, Dictionary<string, string> opcoes)
        {
            // mesmo formato do options.txt, preservando o resto
            string caminho = Path.Combine(pasta, "options.txt");
            List<string> linhas = new List<string>();
            foreach (KeyValuePair<string, string> par in opcoes)
                linhas.Add(par.Key + ":" + par.Value);
            File.WriteAllLines(caminho, linhas.ToArray(), Encoding.UTF8);
        }

        // ---------- log do jogo ----------
        void LogDoJogo()
        {
            Instancia instancia = InstanciaAtual();
            string pasta = PastaDaInstancia(instancia);
            string arquivo = Path.Combine(pasta, "logs", "zimplay-ultimo.log");
            if (!File.Exists(arquivo))
                arquivo = Path.Combine(pasta, "logs", "latest.log");
            using (Form f = JanelaAba("Log do jogo do ZIM Play", 920, 660))
            {
                TituloAba(f, "Log do jogo explicado",
                    "O que o Minecraft falou da última vez, com a explicação " +
                    "em português quando dá para reconhecer o erro.");
                TextBox explicacao = new TextBox {
                    Left = 24, Top = 104, Width = 872, Height = 110,
                    Multiline = true, ReadOnly = true,
                    ScrollBars = ScrollBars.Vertical,
                    Font = new Font("Segoe UI", 11.5f),
                    BackColor = Tema.Cartao, ForeColor = Tema.Texto,
                    BorderStyle = BorderStyle.FixedSingle,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right | AnchorStyles.Top };
                f.Controls.Add(explicacao);
                TextBox log = new TextBox {
                    Left = 24, Top = 228, Width = 872, Height = 330,
                    Multiline = true, ReadOnly = true,
                    ScrollBars = ScrollBars.Both, WordWrap = false,
                    Font = new Font("Consolas", 9.5f),
                    BackColor = Tema.Campo, ForeColor = Tema.Texto,
                    BorderStyle = BorderStyle.FixedSingle,
                    Anchor = AnchorStyles.Left | AnchorStyles.Right |
                             AnchorStyles.Top | AnchorStyles.Bottom };
                f.Controls.Add(log);
                if (File.Exists(arquivo))
                {
                    string texto = "";
                    try
                    {
                        using (FileStream fs = new FileStream(arquivo,
                            FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                        using (StreamReader sr = new StreamReader(fs, Encoding.UTF8))
                            texto = sr.ReadToEnd();
                    }
                    catch (Exception ex) { texto = "Não consegui ler o log: " + ex.Message; }
                    explicacao.Text = LogJogo.Explicar(texto).Replace("\n", "\r\n");
                    if (texto.Length > 120000)
                        texto = "...(começo cortado)...\r\n" +
                            texto.Substring(texto.Length - 120000);
                    log.Text = texto.Replace("\n", "\r\n");
                    log.SelectionStart = log.Text.Length;
                    log.ScrollToCaret();
                }
                else
                {
                    explicacao.Text = "Ainda não tem log nesta instância. " +
                        "Jogue uma vez e volte aqui: se der erro, eu explico.";
                }
                BotaoAba(f, "Copiar log", 24, 574, 200, 44, false, delegate {
                    try { Clipboard.SetText(log.Text); } catch { }
                });
                BotaoAba(f, "Abrir pasta logs", 236, 574, 220, 44, false, delegate {
                    string pastaLogs = Path.Combine(pasta, "logs");
                    Directory.CreateDirectory(pastaLogs);
                    try { Process.Start(pastaLogs); } catch { }
                });
                BotaoAba(f, "Fechar", 716, 574, 180, 44, true,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
        }

        // ---------- carregadores antigos ----------
        void CarregadoresAntigos()
        {
            Instancia instancia = InstanciaAtual();
            string versao = VersaoDaCaixa();
            using (Form f = JanelaAba("Carregadores antigos do ZIM Play", 860, 560))
            {
                TituloAba(f, "Carregadores antigos",
                    "Para Minecraft " + versao + " (instância " + instancia.Nome +
                    "). Legacy Fabric e LiteLoader, dos tempos antigos.");
                BotaoAba(f, "Usar Legacy Fabric nesta instância", 24, 120, 812, 52,
                    true, delegate {
                        if (Motor.VersaoMaiorQue(versao, "1.13.2"))
                        {
                            MessageBox.Show("O Legacy Fabric é para versões antes " +
                                "da 1.14. Na " + versao + " use o Fabric normal.",
                                "Carregadores antigos", MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                            return;
                        }
                        instancia.Versao = versao;
                        instancia.Loader = "legacyfabric";
                        instancia.PacoteLeve = false;
                        SalvarConfig(); RecarregarCombos();
                        Avisar("Legacy Fabric ligado. Aperte JOGAR que ele baixa " +
                            "do servidor oficial deles.", -1);
                        f.Close();
                    });
                Label textoLegacy = new Label {
                    Text = "Legacy Fabric: Fabric para versões antigas (1.8.9, " +
                           "1.12.2...), baixa sozinho do meta.legacyfabric.net.",
                    Left = 24, Top = 182, Width = 812, Height = 40,
                    ForeColor = Tema.TextoFraco, Font = new Font("Segoe UI", 10.5f) };
                f.Controls.Add(textoLegacy);
                BotaoAba(f, "Usar LiteLoader (escolher arquivo oficial)", 24, 240,
                    812, 52, false, delegate {
                        if (Motor.VersaoMaiorQue(versao, "1.12.2"))
                        {
                            MessageBox.Show("O LiteLoader só existe até o " +
                                "Minecraft 1.12.2.", "Carregadores antigos",
                                MessageBoxButtons.OK, MessageBoxIcon.Information);
                            return;
                        }
                        if (MessageBox.Show("O LiteLoader é baixado na página " +
                                "oficial deles (liteloader.com/download), igual " +
                                "ao OptiFine. Baixe o instalador/universal da " +
                                versao + " e escolha o arquivo aqui.\n\n" +
                                "Abrir a página oficial agora?",
                                "LiteLoader", MessageBoxButtons.YesNo,
                                MessageBoxIcon.Information) == DialogResult.Yes)
                        {
                            try { Process.Start("https://www.liteloader.com/download"); }
                            catch { }
                        }
                        using (OpenFileDialog dlg = new OpenFileDialog {
                            Title = "Escolha o arquivo do LiteLoader",
                            Filter = "LiteLoader|*.jar" })
                        {
                            if (dlg.ShowDialog() != DialogResult.OK) return;
                            try
                            {
                                string pastaLite = Path.Combine(
                                    PastaDaInstancia(instancia), "liteloader");
                                Directory.CreateDirectory(pastaLite);
                                File.Copy(dlg.FileName, Path.Combine(pastaLite,
                                    Path.GetFileName(dlg.FileName)), true);
                                instancia.Versao = versao;
                                instancia.Loader = "liteloader";
                                instancia.PacoteLeve = false;
                                SalvarConfig(); RecarregarCombos();
                                Avisar("LiteLoader ligado nesta instância.", -1);
                                f.Close();
                            }
                            catch (Exception ex)
                            { Erro("Não consegui guardar o LiteLoader.", ex); }
                        }
                    });
                Label textoLite = new Label {
                    Text = "LiteLoader: carregador leve antigo (até 1.12.2), mods " +
                           ".litemod. Arquivo só da página oficial deles.",
                    Left = 24, Top = 302, Width = 812, Height = 40,
                    ForeColor = Tema.TextoFraco, Font = new Font("Segoe UI", 10.5f) };
                f.Controls.Add(textoLite);
                BotaoAba(f, "Fechar", 656, 470, 180, 44, false,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
        }

        // ---------- importar de mais launchers / exportar ----------
        void ImportarMais()
        {
            List<string> opcoes = new List<string> {
                "Importar pasta de outro launcher (CurseForge, Modrinth, MultiMC, SK, TLauncher, Prism, oficial)",
                "Importar modpack .mrpack baixado",
                "Exportar esta instância como .mrpack",
                "Exportar esta instância como .zip (com mundos)"
            };
            int escolha = EscolherDaLista("Importar e exportar",
                "Só arquivos locais seus, sem contornar conta de ninguém:", opcoes);
            if (escolha == 0) ImportarPastaQualquer();
            else if (escolha == 1) InstalarMrpackArquivo(this);
            else if (escolha == 2) ExportarMrpackArquivo();
            else if (escolha == 3) ExportarZip();
        }
        void ImportarPastaQualquer()
        {
            MessageBox.Show("Escolha a pasta da instância do outro launcher:\n\n" +
                "- CurseForge: a pasta do perfil (tem mods dentro)\n" +
                "- Modrinth App: a pasta do perfil\n" +
                "- MultiMC/Prism: a pasta da instância (tem .minecraft dentro)\n" +
                "- SKLauncher/TLauncher: a pasta .minecraft deles\n" +
                "- Oficial: a pasta .minecraft\n\n" +
                "Copio mundos, mods, texturas, shaders, data packs, config e " +
                "ajustes para uma instância nova, sem apagar nada de lá.",
                "Importar", MessageBoxButtons.OK, MessageBoxIcon.Information);
            using (FolderBrowserDialog dlg = new FolderBrowserDialog {
                Description = "Escolha a pasta da instância do outro launcher" })
            {
                if (dlg.ShowDialog() != DialogResult.OK) return;
                string origem = dlg.SelectedPath;
                // acha a pasta do jogo dentro das estruturas conhecidas
                string[] candidatos = new string[] {
                    origem,
                    Path.Combine(origem, ".minecraft"),
                    Path.Combine(origem, "minecraft")
                };
                string achada = null;
                foreach (string c in candidatos)
                    if (Directory.Exists(Path.Combine(c, "saves")) ||
                        Directory.Exists(Path.Combine(c, "mods")) ||
                        File.Exists(Path.Combine(c, "options.txt")))
                    { achada = c; break; }
                if (achada == null)
                {
                    MessageBox.Show("Nessa pasta não achei mundos, mods nem " +
                        "ajustes do Minecraft. Confira se escolheu a pasta certa.",
                        "Importar", MessageBoxButtons.OK,
                        MessageBoxIcon.Warning);
                    return;
                }
                string nome = PerguntarTexto("Importar",
                    "Nome da nova instância importada:");
                if (string.IsNullOrEmpty(nome)) return;
                Instancia nova = new Instancia {
                    Nome = NomeUnicoInstancia(nome.Trim()),
                    Versao = VersaoDaCaixa(), Grupo = "Importadas" };
                string destino = PastaDaInstancia(nova);
                string origemFinal = achada;
                Thread th = new Thread((ThreadStart)delegate {
                    try
                    {
                        foreach (string parte in new string[] {
                            "saves", "mods", "resourcepacks", "shaderpacks",
                            "datapacks", "config", "screenshots" })
                        {
                            string de = Path.Combine(origemFinal, parte);
                            if (Directory.Exists(de))
                                Arquivos.CopiarPasta(de,
                                    Path.Combine(destino, parte),
                                    delegate(string t) { Avisar(t, 50); });
                        }
                        foreach (string arquivo in new string[] {
                            "options.txt", "servers.dat" })
                        {
                            string de = Path.Combine(origemFinal, arquivo);
                            if (File.Exists(de))
                            {
                                Directory.CreateDirectory(destino);
                                File.Copy(de, Path.Combine(destino, arquivo), true);
                            }
                        }
                        BeginInvoke((MethodInvoker)delegate {
                            config.Instancias.Add(nova);
                            config.InstanciaAtual = config.Instancias.Count - 1;
                            SalvarConfig(); RecarregarCombos();
                            Avisar("Importação pronta: " + nova.Nome, 100);
                            MessageBox.Show("Importado para a instância \"" +
                                nova.Nome + "\".\n\nConfira a versão do Minecraft " +
                                "e o carregador dela na tela inicial e na aba " +
                                "Carregadores, para combinar com os mods importados.",
                                "Importar", MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                        });
                    }
                    catch (Exception ex)
                    {
                        BeginInvoke((MethodInvoker)delegate {
                            Erro("A importação não deu certo.", ex);
                        });
                    }
                });
                th.IsBackground = true; th.Start();
            }
        }

        // ---------- temas, idioma, Discord, backup automático ----------
        void TemasEExtras()
        {
            using (Form f = JanelaAba("Temas e extras do ZIM Play", 820, 660))
            {
                TituloAba(f, "Temas, idioma e extras",
                    "Tema claro, escuro e cores. O tema vale ao reabrir o ZIM Play.");
                string[][] temas = new string[][] {
                    new string[] { "escuro-verde", "Escuro verde (padrão ZIM)" },
                    new string[] { "escuro-azul", "Escuro azul" },
                    new string[] { "escuro-roxo", "Escuro roxo" },
                    new string[] { "claro", "Claro" },
                };
                int y = 112;
                foreach (string[] tema in temas)
                {
                    string nomeTema = tema[0];
                    BotaoZim b = BotaoAba(f,
                        (config.TemaNome == nomeTema ? "● " : "") + tema[1],
                        24, y, 420, 44, config.TemaNome == nomeTema, delegate {
                            config.TemaNome = nomeTema;
                            SalvarConfig();
                            MessageBox.Show("Tema guardado! Feche e abra o ZIM " +
                                "Play para ele aparecer inteiro.",
                                "Temas", MessageBoxButtons.OK,
                                MessageBoxIcon.Information);
                            f.Close();
                        });
                    y += 54;
                }
                Label rotIdioma = new Label {
                    Text = "Idioma do launcher:", Left = 480, Top = 112,
                    AutoSize = true, ForeColor = Tema.Texto,
                    Font = new Font("Segoe UI", 11F, FontStyle.Bold) };
                f.Controls.Add(rotIdioma);
                ComboBox idioma = new ComboBox {
                    Left = 480, Top = 142, Width = 316, Height = 34,
                    DropDownStyle = ComboBoxStyle.DropDownList,
                    Font = new Font("Segoe UI", 11F),
                    BackColor = Tema.Campo, ForeColor = Tema.Texto,
                    FlatStyle = FlatStyle.Flat };
                idioma.Items.AddRange(new object[] {
                    "Português (Brasil)", "English", "Español" });
                idioma.SelectedItem = config.Idioma;
                if (idioma.SelectedIndex < 0) idioma.SelectedIndex = 0;
                f.Controls.Add(idioma);
                Label notaIdioma = new Label {
                    Text = "O ZIM Play nasceu em português simples. English e " +
                           "Español estão preparados e entram aos poucos, " +
                           "tela por tela, sem quebrar nada.",
                    Left = 480, Top = 186, Width = 316, Height = 70,
                    ForeColor = Tema.TextoFraco, Font = new Font("Segoe UI", 10F) };
                f.Controls.Add(notaIdioma);
                CheckBox backupAuto = new CheckBox {
                    Text = "Backup automático dos mundos antes de jogar",
                    Left = 24, Top = 350, Width = 560, Height = 30,
                    Checked = config.BackupAutomatico, ForeColor = Tema.Texto,
                    Font = new Font("Segoe UI", 11.5f) };
                f.Controls.Add(backupAuto);
                Label notaBackup = new Label {
                    Text = "Guarda uma cópia zipada de cada mundo antes de abrir " +
                           "o jogo (só quando o mundo mudou). Fica na pasta backups.",
                    Left = 24, Top = 384, Width = 560, Height = 44,
                    ForeColor = Tema.TextoFraco, Font = new Font("Segoe UI", 10F) };
                f.Controls.Add(notaBackup);
                CheckBox discord = new CheckBox {
                    Text = "Mostrar no Discord que estou jogando",
                    Left = 24, Top = 440, Width = 560, Height = 30,
                    Checked = config.DiscordMostrar, ForeColor = Tema.Texto,
                    Font = new Font("Segoe UI", 11.5f) };
                f.Controls.Add(discord);
                Label notaDiscord = new Label {
                    Text = string.IsNullOrEmpty(config.DiscordClientId)
                        ? "Preparado, mas falta registrar o aplicativo \"ZIM Play\" " +
                          "no portal de desenvolvedores do Discord (uma vez só) " +
                          "para pegar o ID. Sem isso, o Discord não aceita mostrar."
                        : "Ligado: seus amigos veem \"Jogando pelo ZIM Play\" " +
                          "enquanto o jogo estiver aberto (Discord no PC).",
                    Left = 24, Top = 474, Width = 772, Height = 60,
                    ForeColor = Tema.TextoFraco, Font = new Font("Segoe UI", 10F) };
                f.Controls.Add(notaDiscord);
                BotaoAba(f, "Salvar", 24, 560, 220, 48, true, delegate {
                    config.Idioma = idioma.SelectedItem.ToString();
                    config.BackupAutomatico = backupAuto.Checked;
                    config.DiscordMostrar = discord.Checked;
                    SalvarConfig();
                    Avisar("Extras salvos.", -1);
                    f.Close();
                });
                BotaoAba(f, "Fechar", 260, 560, 180, 48, false,
                    delegate { f.Close(); });
                f.ShowDialog(this);
            }
        }

        void BackupAutomaticoAntesDeJogar(Instancia instancia)
        {
            try
            {
                string saves = Path.Combine(PastaDaInstancia(instancia), "saves");
                if (!Directory.Exists(saves)) return;
                string pastaBackup = Path.Combine(raiz, "backups", "automaticos");
                Directory.CreateDirectory(pastaBackup);
                foreach (string mundo in Directory.GetDirectories(saves))
                {
                    string nome = Arquivos.LimparNome(Path.GetFileName(mundo));
                    string marca = Path.Combine(pastaBackup, nome + ".marca");
                    long mexido = Directory.GetLastWriteTime(mundo).Ticks;
                    long guardado = 0;
                    if (File.Exists(marca))
                        long.TryParse(File.ReadAllText(marca).Trim(), out guardado);
                    if (mexido <= guardado) continue;
                    Avisar("Backup automático do mundo " +
                        Path.GetFileName(mundo) + "...", 5);
                    string destino = Path.Combine(pastaBackup, nome + "-" +
                        DateTime.Now.ToString("yyyy-MM-dd-HHmm") + ".zip");
                    ZipFile.CreateFromDirectory(mundo, destino);
                    File.WriteAllText(marca, mexido.ToString());
                    // guarda só os 5 backups automáticos mais novos de cada mundo
                    string[] antigos = Directory.GetFiles(pastaBackup, nome + "-*.zip");
                    Array.Sort(antigos);
                    for (int i = 0; i < antigos.Length - 5; i++)
                        try { File.Delete(antigos[i]); } catch { }
                }
            }
            catch { /* backup nunca pode impedir de jogar */ }
        }
    }
}

namespace ZimPlay
{
    partial class Janela
    {
        // Data pack vai para dentro de um mundo (saves/<mundo>/datapacks).
        // Sem mundo ainda, fica guardado na instância com explicação.
        void InstalarDatapack(Form dono, Modrinth.Resultado escolhido,
            Instancia instancia, string pastaInstancia, Label estado)
        {
            string saves = Path.Combine(pastaInstancia, "saves");
            List<string> mundos = new List<string>();
            if (Directory.Exists(saves))
                foreach (string pasta in Directory.GetDirectories(saves))
                    mundos.Add(Path.GetFileName(pasta));
            string destino;
            string avisoFinal;
            if (mundos.Count == 0)
            {
                destino = Path.Combine(pastaInstancia, "datapacks");
                avisoFinal = "Guardado na pasta datapacks da instância. " +
                    "Data pack funciona dentro de um mundo: crie um mundo, " +
                    "depois copie o arquivo para saves/<seu mundo>/datapacks.";
            }
            else
            {
                int escolha = EscolherDaLista("Data pack",
                    "Em qual mundo este data pack vai entrar?", mundos);
                if (escolha < 0) return;
                destino = Path.Combine(saves, mundos[escolha], "datapacks");
                avisoFinal = "Data pack instalado no mundo " + mundos[escolha] +
                    ". Dentro do jogo, ele aparece em /datapack list.";
            }
            estado.Text = "Instalando data pack " + escolhido.Titulo + "...";
            Thread th = new Thread((ThreadStart)delegate {
                try
                {
                    string feito = Modrinth.Instalar(escolhido.Slug, "datapack",
                        instancia.Versao, destino, delegate(string t, int pct) {
                            dono.BeginInvoke((MethodInvoker)delegate {
                                estado.Text = t;
                            });
                        }, instancia.Loader);
                    Modrinth.DefinirTitulo(pastaInstancia,
                        escolhido.Slug, escolhido.Titulo);
                    dono.BeginInvoke((MethodInvoker)delegate {
                        estado.Text = "Instalado: " + feito + ". " + avisoFinal;
                    });
                }
                catch (Exception ex)
                {
                    dono.BeginInvoke((MethodInvoker)delegate {
                        estado.Text = "Não deu certo: " + Rede.TraduzirGeral(ex);
                    });
                }
            });
            th.IsBackground = true; th.Start();
        }
    }
}
