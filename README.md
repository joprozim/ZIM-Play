<p align="center"><img src="assets/logo.svg" width="520" alt="ZIM Play"></p>

# ZIM Play

**Um launcher de Minecraft Java leve de verdade, feito para computador fraco rodar liso.**

Feito em português simples, sem anúncio, sem rastreio e sem navegador embutido pesando na memória.

> ⚠️ **Em desenvolvimento.** A versão 6.0.0 traz modpacks prontos do Modrinth (.mrpack) instalando e atualizando como instância pronta, fotinha de cada mod ao lado do nome na loja e nos instalados, data packs, ligar/desligar mod sem apagar, duplicar instância com foto e grupos, memória e Java por instância, log do jogo explicado em português, mundos e capturas, servidores com ping, skins salvas com editor, controles no launcher, carregadores antigos (Legacy Fabric e LiteLoader), importar de mais launchers, exportar .mrpack, temas claro/escuro e backup automático opcional — tudo no botão **Mais coisas**. A 5.4.0 trouxe otimização em qualquer versão (perfis Leve, Equilibrado e Bonito, com ajuste fino e voltar atrás), sua skin de verdade no cartão do personagem (conta Microsoft ou pelo nome de um jogador de verdade, só nos endereços oficiais da Mojang) e visual ainda mais bonito. A 5.3.0 trouxe loja de mods/texturas/shaders completa (categorias, foto e descrição, atualizar instalados), OptiFine e Forge detectados sozinhos na pasta Downloads depois do download oficial, e dados da versão instalável no `%AppData%\ZIMPlay`. A 5.2.0 trouxe a logozinha própria (o Z verde no arquivo, na barra de tarefas, no atalho e na janela) e duas versões para baixar: portátil e instalável. A 5.1.1 arrumou a limpeza depois de atualizar e o erro 404 das versões antigas. A 5.1.0 trouxe aba de Configurações, todas as versões do Minecraft na lista e aba de Carregadores (Fabric, Quilt, Forge, NeoForge e OptiFine).
> O login oficial com conta Microsoft está pronto no código, mas aguarda a aprovação da Mojang para o aplicativo do ZIM Play — sua senha nunca passa pelo launcher.

## Por que ele existe

Os launchers famosos pesam: navegador embutido, anúncio, um monte de coisa aberta junto.
Num PC com 4 GB de RAM, cada mega conta. O ZIM Play é o contrário:

- 🎯 **Meta: menos de 50 MB de RAM** com o launcher aberto (ele mostra o uso na tela)
- 🚪 **Fecha quando o jogo abre** — some da memória e deixa tudo pro Minecraft
- 🪟 **Windows 7, 8, 10 e 11** — programa nativo leve (C# WinForms), nada de Electron
- ☕ **Java automático** — baixa o Java certo pra cada versão, você não instala nada na mão
- 🕹️ **Todas as versões** — as leves (1.16.5, 1.12.2 e 1.8.9) na frente, e a lista completa da Mojang logo depois, com snapshots opcionais
- 🧩 **Carregadores** — Fabric, Quilt, NeoForge e Legacy Fabric de um clique; LiteLoader pelo arquivo oficial; Forge e OptiFine pela página oficial deles (regra deles), com o ZIM Play percebendo o arquivo na pasta Downloads e instalando sozinho, sem redistribuir
- 🛍️ **Loja completa** — mods, texturas, shaders, modpacks e data packs do Modrinth, com a **fotinha de cada mod ao lado do nome** e a descrição embaixo, categoria, dependências, aviso de peso e botão de atualizar tudo que já instalou
- 📦 **Modpacks .mrpack** — instalar, atualizar sem apagar mundos e exportar sua instância para passar para um amigo
- ✨ **Mais coisas** — ligar/desligar mod, duplicar instância com foto e grupos, log do jogo explicado em português, mundos e capturas, servidores com ping, skins salvas e editor, controles, temas e importar de outros launchers
- ⚙️ **Configurações de verdade** — memória, Java, pasta do jogo, papel de fundo, sons e atualização
- 🔒 **Download só da fonte oficial** — jogo direto da Mojang, com conferência de arquivo (SHA-1)
- 🇧🇷 **Tudo em português simples**, com botão **JOGAR** gigante

## Windows 7: até onde vai?

No Windows 7 o jogo vai até a **1.16.5** (Java 8), que é leve e roda bem em PC fraco.
Versões mais novas pedem Java e Windows mais novos — o launcher avisa em vez de travar.

## Baixar: portátil ou instalável?

Tem duas versões, escolha a sua. As duas são o mesmo ZIM Play, com a
logozinha do Z verde, e as duas atualizam sozinhas pela faixa verde,
sem apagar mundos, contas nem ajustes.

### 🎒 Portátil — sem instalar

1. Baixe o **`ZIMPlay-Portatil.zip`** na [release mais nova](https://github.com/joprozim/ZIM-Play/releases/latest)
   (ou no artefato `zim-play-windows`, na aba **Actions**)
2. Descompacte onde quiser: no PC, num pendrive, onde for
3. Abra o `ZIMPlay.exe`, escolha a versão e aperte **JOGAR**

Os arquivos do jogo ficam na pasta `ZIMPlay-dados`, do lado do programa.
Levou a pasta, levou tudo.

### 💾 Instalável — com atalhos e desinstalador

1. Baixe o **`ZIMPlay-Instalador.exe`** na [release mais nova](https://github.com/joprozim/ZIM-Play/releases/latest)
   (ou no artefato `zim-play-windows`, na aba **Actions**)
2. Abra o instalador (bonito e em português, sem pedir administrador),
   escolha a pasta e os atalhos, e aperte **INSTALAR**
3. Ele cria atalho na área de trabalho e no menu Iniciar, e deixa o
   **Desinstalar ZIM Play** pronto na pasta e no Painel de Controle

Na versão instalável, mundos, contas e ajustes ficam guardados no
`%AppData%\ZIMPlay`, o lugar de sempre dos programas no Windows,
separados do programa: atualizar ou desinstalar não apaga nada, a não
ser que você marque a opção de apagar tudo. Na portátil, os dados
ficam do lado do programa.

## Etapas

| Etapa | O que entra | Estado |
|---|---|---|
| 1 | Coração leve: abrir o jogo, Java automático, versões leves, JOGAR gigante | ✅ feita |
| 2 | Login Microsoft oficial, várias contas, instâncias separadas, backup de mundo | ⏳ próxima |
| 3 | Botão "deixar leve" (Fabric + Sodium), loja de mods, preset pro seu PC | ✅ feita |
| 4 | Visual completo com a cara do ZIM OS, atualizador, extras | ✅ feita |
| 4.1.0 | Detecta atualizacao nova sozinho, explica o que chegou e atualiza com um clique | ✅ feita |
| 5.0.0 | Visual novo: barra lateral, personagem em destaque, cartoes e fundo desenhado | ✅ feita |
| 5.0.1 | Publicacao da versao nova automatica de verdade: atualizador baixa e troca sozinho | ✅ feita |
| 5.2.0 | Logozinha propria e duas versoes para baixar: portatil e instalavel | ✅ feita |

## Transparência

Este projeto foi **criado com ajuda de inteligência artificial**, junto com o dono do projeto.
Ele não é afiliado à Mojang nem à Microsoft. Minecraft é marca da Mojang/Microsoft.
Você precisa de uma conta com o jogo comprado para jogar online — o ZIM Play não pula login de ninguém.

## Como funciona a atualizacao

Ao abrir, o ZIM Play confere o arquivo `versao.json` deste repositorio e compara
com a versao dele. Se tiver versao nova, aparece uma faixa verde na tela com
**Atualizar** e **Depois**. Antes de baixar, ele mostra a secao da versao nova
do `NOVIDADES.md` explicando o que chegou. So depois do seu sim ele baixa o
`ZIMPlay.exe` da release oficial, confere o arquivo e troca o programa,
sem apagar mundos, contas nem ajustes. Nada e baixado sozinho.

### Publicando uma versao nova (para quem mantem o projeto)

1. Suba o numero em `Program.VersaoLauncher`, nos atributos de versao do
   `src/Program.cs` e no `versao.json` (os tres iguais).
2. Escreva a secao `## Versao X.Y.Z — ...` no topo do `NOVIDADES.md`,
   explicando muito bem o que chegou, as melhorias e os bugs arrumados.
3. Compile o `ZIMPlay.exe`, gere o `ZIMPlay.exe.b64` dele e o `sha256` no
   `versao.json` (com `arquivo_b64_url` apontando para o arquivo no
   repositorio). E esse canal que o atualizador baixa e confere, sem
   depender de release nem de passo manual de ninguem.
4. Envie para o GitHub. Quem ja tem o ZIM Play ve o aviso na proxima vez
   que abrir, le as novidades e atualiza com um clique.
5. A compilacao automatica tambem tenta publicar a release `vX.Y.Z`; hoje o
   GitHub barra isso (403) porque a permissao da compilacao esta so de
   leitura. Se um dia ela for liberada para leitura e escrita nas
   configuracoes do repositorio, a release passa a sair sozinha tambem.
