# GameModeHub

Controle de **modos de jogo para o PC Windows**: com um clique (ou pelo celular, ou pelo controle do Xbox) ele acende só a tela que você quer, troca o áudio, fecha os programas que atrapalham, limpa a RAM, liga o HDR do jogo e abre o Steam Big Picture. Ao restaurar, tudo volta como estava.

Pensado para quem joga no PC pela TV: sem mouse e sem teclado, tudo pelo celular (trackpad, teclado virtual, volume, mídia) ou pelo controle.

> 🤖 **Feito com ajuda de IA.** Este projeto foi criado por **e_Almeida25** com ajuda de inteligência artificial: começou com o Google Gemini e hoje é desenvolvido com o **Claude Code** (Anthropic). A direção, os testes e as decisões são do criador; boa parte do código foi escrito pela IA. Leia o código e use por sua conta e risco.

## Baixar

Vá em **[Releases](../../releases/latest)** e baixe:

| Arquivo | O que é |
|---|---|
| `GameModeHub-Setup.exe` | **Instalador** da edição Padrão (recomendado): instala só para o seu usuário, cria atalho no Menu Iniciar e permite atualizar pelo próprio app |
| `GameModeOn-Setup.exe` | **Instalador** do **GameModeOn** |
| `GameModeHub.exe` | Edição **Padrão** portátil (tudo: addons, loja de temas, HDR por jogo, EmuSync, limpeza) |
| `GameModeOn.exe` | **GameModeOn** portátil, bem pequeno (~1,4 MB): só o de videogame (modos, programas, celular, controle e atalhos, HDR nos jogos), sem nuvem nem addons. **Precisa do [.NET 10 Desktop Runtime](https://dotnet.microsoft.com/download/dotnet/10.0)** |
| `GameModeHub-Lite.exe`, `GameModeHub-Lite-Setup.exe` | Os mesmos arquivos do GameModeOn com o nome antigo (para as versões já instaladas acharem a atualização) |
| `GameModeHub.apk` | App do **celular** (Android) |
| `SHA256SUMS.txt` | Códigos para conferir se o arquivo baixado está íntegro |

Os `.exe` portáteis não precisam de instalação: dois cliques e pronto. A Padrão já leva o .NET dentro; a Lite usa o .NET 10 Desktop instalado no Windows (o instalador dela avisa se faltar). O instalador não pede administrador. Ao desinstalar, ele pergunta se você quer apagar também seus modos e configurações (o padrão é **não** apagar). O Windows pode mostrar o aviso do *SmartScreen*, porque o programa ainda não é assinado digitalmente.

As duas edições usam os mesmos modos e configurações, mas **não abrem ao mesmo tempo**.

## Atualizar

Em **Geral → Atualizações → Verificar agora**. Se houver versão nova, o botão **Baixar e instalar agora** baixa o arquivo da sua edição, confere o SHA-256, guarda uma cópia da versão atual na pasta `backup-atualizacao` (ao lado do programa), troca e abre de novo.

Versões antigas (4.x) só abrem a página da release para você baixar à mão.

### Como as versões são numeradas
1.0 foi em `.bat`, 2.0 em Python e este app é a série **3.x** (a atual: 3.4.N). A *tag* da release é `v4.N.0` (ex.: 3.4.14 → `v4.14.0`) de propósito, para que as versões que ainda usavam a numeração 4.x consigam enxergar a atualização.

## O que tem

- **Modos**: telas, áudio, energia, HDR, programas a fechar/abrir, launcher (Steam Big Picture, Playnite tela cheia, Xbox, Epic, GOG, EA, Ubisoft, Battle.net, Big Box, ES-DE, RetroArch, Heroic, Moonlight, Kodi ou qualquer programa), atalho de teclado, atalho na área de trabalho.
- **Controle do Xbox**: modo mouse fora dos jogos, teclado na tela (Select + X) e atalhos totalmente configuráveis.
- **Otimizador** por modo: Silencioso / Desempenho / Turbo.
- **Programas**: varredura que só oferece o que é seguro fechar (sem Windows, drivers, antivírus e anti-cheat).
- **HDR nos jogos** (Padrão): liga o HDR quando um jogo abre e desliga quando fecha.
- **Celular**: controle remoto completo pela rede local, com pareamento por QR code.
- **Addons** (Padrão): loja de addons e de temas, Limpeza (BleachBit), temas e outros dentro do app. Os addons **não vêm no programa**: são baixados do GitHub e conferidos por hash e **assinatura digital** do criador.
- **Temas**: Escuro, OLED, Azul, Claro e pacotes de vidro transparente.
- **Segunda Tela** (Padrão): jogos de **Wii U** (Cemu) e **3DS** (Azahar) com duas telas: uma na TV e a outra no Switch, pelo Moonlight, ou em outro monitor. Quando um jogo abre, o app pausa, pergunta como você quer jogar e arruma controle e telas sozinho.
- **Bateria e botões extras** (Padrão): o menu HOME da Segunda Tela mostra a bateria do controle e programa os botões de trás e os dois pequenos de cima do **GameSir G7 Pro 8K** e do **8BitDo Ultimate 2**. Vale só enquanto um emulador está aberto (em todos, ou só naquele jogo); ao fechar, o controle volta ao que estava no programa do fabricante.
- **Opções de instalação** (Padrão): em Geral, ligue só o que usa (Sincronizações, Segunda Tela) e libere espaço.
- **Sincronizar na nuvem** (Padrão): uma tela só, com abas, para os saves: a lista de jogos do EmuSync no visual do app (estado de cada jogo, sincronizar agora, automático), Emuladores, Saúde dos saves, Saves do Switch, Saves do 3DS, **Saves do R4** (o microSD do cartão R4 no leitor do PC: copia os saves de DS e GBA, avisa os em branco, devolve ao cartão e liga cada save ao do PC (Pokémon Fulldex, melonDS ou RetroArch): o que você jogou no PC volta ao cartão por um botão) e **RetroArch** (o RetroArch do Switch desbloqueado, do Steam Deck ou de outro PC guarda os saves no seu PC pela rede de casa, com a Sincronização na nuvem que já vem nele; dá para ligar às pastas do RetroArch do PC, e aí o save do Switch vai junto para os outros aparelhos pelo EmuSync).
- **Emuladores** (Padrão): acha as pastas de save de uns 20 emuladores (RetroArch, Dolphin, PCSX2, PPSSPP, Azahar, Cemu, RPCS3, Ryujinx…), com tutorial para cada um, e liga cada pasta ao EmuSync com um clique (confere o conteúdo e faz cópia de segurança antes). Dá para acrescentar outros emuladores num arquivo de texto, sem programar.
- **Saves do Nintendo 3DS** (experimental): o programa `3ds/` leva os backups do Checkpoint para o PC (Azahar/Lime3DS/Citra) e traz de volta pela rede local.
- **Saves do Nintendo Switch** (Padrão, experimental): o programa `switch/`, para Switch desbloqueado, manda os saves dos jogos para o PC pela rede de casa. O PC guarda as 10 últimas cópias de cada jogo e, se houver o emulador Eden, coloca o save nele (com cópia do anterior). Também traz de volta, como backup do JKSV. O save do jogo é aberto só para leitura.

## Pastas

- `desktop/` — app do PC (WPF, .NET 10). Notas de cada versão em `desktop/MUDANCAS-*.md`.
- `mobile/` — app do celular (Android, .NET 10).
- `3ds/` — programa homebrew do Nintendo 3DS (C, devkitPro). A release traz o `GameModeHub-3DS.3dsx`.
- `switch/` — programa homebrew do Nintendo Switch (C, libnx). A release traz o `GameModeHub-Switch.nro`.
- `installer/` — script do instalador (Inno Setup 6).
- `ARQUITETURA.md` — **guia para quem for mexer no código**: o que cada parte faz, como se falam, como compilar e publicar.
- `tools/AssinarAddon/` — ferramenta do criador para empacotar e **assinar** addons oficiais (a chave privada nunca vai para o GitHub).
- Loja de addons e temas: repositório [GameModeHub-Addons](https://github.com/enzoleite78-svg/GameModeHub-Addons).

## Compilar

```powershell
# PC (Padrão)
dotnet publish desktop/GameModeHub.csproj -c Release -o publish
# PC (Lite)
dotnet publish desktop/GameModeHub.csproj -c Release -p:Lite=true -o publish-lite
```

O app do celular é assinado com uma chave privada que **não** está neste repositório. Para compilar o seu: crie o seu `gmh.keystore`, aponte `GMH_KEYSTORE_PASS` com a senha e rode `dotnet build mobile/GameModeHubMobile.csproj -c Release`. (Se a chave for outra, o seu APK não instala por cima do oficial.)

## Segurança

- O servidor do celular só aceita aparelhos pareados (token) e só na rede local (ou VPN, se você ligar).
- Addons são declarativos (sem código executável); programas integrados só vêm de addons com selo **Oficial**, com SHA-256 fixo.
- Atualizações e downloads sempre conferem SHA-256.
- Achou um problema de segurança? Abra uma *issue* sem detalhes sensíveis ou fale com o criador.

## Créditos

- **e_Almeida25** — criador e direção do projeto.
- Desenvolvido com o **Claude Code** (Anthropic) e, no começo, com o Google Gemini.
- Integrações de terceiros (cada uma com a licença do seu autor): [EmuSync](https://github.com/emu-sync/EmuSync), [BleachBit](https://github.com/bleachbit/bleachbit) (GPL-3.0), [term.ooo](https://term.ooo).
- Comunicação com o 8BitDo Ultimate 2: baseada na documentação de [MiguelSanzBr/8bitdo-ultimate2-linux](https://github.com/MiguelSanzBr/8bitdo-ultimate2-linux) (licença MIT). GameSir e 8BitDo são marcas dos seus donos; este projeto não tem ligação com elas.

## Licença

Ainda não definida pelo criador. Enquanto isso, valem os direitos autorais padrão (código visível, mas sem permissão de redistribuição).
