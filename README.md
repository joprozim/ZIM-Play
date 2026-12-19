<p align="center"><img src="assets/logo.svg" width="520" alt="ZIM Play"></p>

# ZIM Play

**Um launcher de Minecraft Java leve de verdade, feito para computador fraco rodar liso.**

Feito em português simples, sem anúncio, sem rastreio e sem navegador embutido pesando na memória.

> ⚠️ **Em desenvolvimento.** A versão 5.1.1 arruma a limpeza depois de atualizar (um arquivo só, versão antiga fecha e é apagada) e o erro 404 das versões antigas. A 5.1.0 trouxe aba de Configurações, todas as versões do Minecraft na lista e aba de Carregadores (Fabric, Quilt, Forge, NeoForge e OptiFine), além do visual refeito pra caber em qualquer tela e erros traduzidos em português.
> O login oficial com conta Microsoft está pronto no código, mas aguarda a aprovação da Mojang para o aplicativo do ZIM Play — sua senha nunca passa pelo launcher.

## Por que ele existe

Os launchers famosos pesam: navegador embutido, anúncio, um monte de coisa aberta junto.
Num PC com 4 GB de RAM, cada mega conta. O ZIM Play é o contrário:

- 🎯 **Meta: menos de 50 MB de RAM** com o launcher aberto (ele mostra o uso na tela)
- 🚪 **Fecha quando o jogo abre** — some da memória e deixa tudo pro Minecraft
- 🪟 **Windows 7, 8, 10 e 11** — programa nativo leve (C# WinForms), nada de Electron
- ☕ **Java automático** — baixa o Java certo pra cada versão, você não instala nada na mão
- 🕹️ **Todas as versões** — as leves (1.16.5, 1.12.2 e 1.8.9) na frente, e a lista completa da Mojang logo depois, com snapshots opcionais
- 🧩 **Carregadores** — Fabric, Quilt e NeoForge de um clique; Forge e OptiFine pela página oficial deles, instalados aqui sem redistribuir
- ⚙️ **Configurações de verdade** — memória, Java, pasta do jogo, papel de fundo, sons e atualização
- 🔒 **Download só da fonte oficial** — jogo direto da Mojang, com conferência de arquivo (SHA-1)
- 🇧🇷 **Tudo em português simples**, com botão **JOGAR** gigante

## Windows 7: até onde vai?

No Windows 7 o jogo vai até a **1.16.5** (Java 8), que é leve e roda bem em PC fraco.
Versões mais novas pedem Java e Windows mais novos — o launcher avisa em vez de travar.

## Como testar (etapa 1)

1. Baixe o `ZIMPlay.exe` na aba **Actions** (artefato `zim-play-windows`)
2. Coloque numa pasta sua e abra — não precisa instalar
3. Escolha a versão, aperte **JOGAR** e espere baixar (só na primeira vez)

Os arquivos do jogo ficam na pasta `ZIMPlay-dados`, do lado do programa. Apagou a pasta, apagou tudo. Simples assim.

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
