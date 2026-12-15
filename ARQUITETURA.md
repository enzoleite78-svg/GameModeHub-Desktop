# GameModeHub — guia de arquitetura (para quem pegar o projeto)

Este arquivo explica **o que cada parte faz e como as partes se falam**. Cada arquivo de código também começa com um
bloco `ARQUIVO: …` que resume o que há nele. Comece por aqui, depois abra o arquivo que interessa.

> O projeto foi feito por e_Almeida25 com ajuda de IA (Claude Code). Linguagem dos textos e comentários: português do Brasil.

## 1. As partes

| Pasta no repositório | O que é | Tecnologia |
|---|---|---|
| `desktop/` | App do **PC** (Windows): modos de jogo, atalhos do controle, Modo TV, temas, addons, servidor para o celular | WPF, .NET 10 (`net10.0-windows10.0.19041.0`) |
| `mobile/` | App **Android**: controla o PC pela rede local (pareamento, Wake-on-LAN, mouse, teclado, jogos…) | .NET 10 Android |
| `tools/AssinarAddon` | Ferramenta de linha de comando para empacotar, assinar e calcular SHA-256 de addons | .NET |
| (repo à parte) `GameModeHub-Addons` | **Loja** pública de addons e temas (`catalogo.json`, `addons/*.gmhaddon`, `temas/*.gmhtema`) | arquivos + GitHub Actions |

Duas edições do desktop saem do **mesmo código**: **Padrão** e **Lite** (`dotnet publish … -p:Lite=true`, define a constante
`LITE`). A Lite não tem addons, loja de temas, HDR por jogo nem EmuSync. Regra: código que usa addons/temas precisa estar dentro de
`#if !LITE`, e **sempre se compila as duas edições**.

## 2. Mapa do desktop (`desktop/`)

```
App.xaml(.cs)            início do app: instância única, argumentos (--minimizado, --modo, --aplicar-atualizacao), bandeja
MainWindow.xaml(.cs)     janela principal: lateral (RadioButtons Nav*) + páginas (ScrollViewer Pg*)
MainWindow.Addons.cs     partial: créditos, tela de Addons, loja, abas dos addons
MainWindow.Programas.cs  partial: tela Programas
MainWindow.Lite.cs       partial SÓ da Lite
Theme.xaml               estilos (Card, Rotulo, Sub, BtnPrimario…) e pincéis dinâmicos
Core/                    Config (config.json), Paths (pastas de dados), Log, AppInfo (versão), Native (P/Invoke), ChaveOficial
Server/                  ControlServer (HTTP do celular), Beacon (UDP "estou aqui"), NetInfo (qual IP usar)
Services/                lógica, sem tela (ver tabela abaixo)
Views/                   telas e janelas montadas em código ou XAML
```

### Services (lógica)
| Arquivo | Faz |
|---|---|
| `ModeService` | **Modos**: `Ativar(id)` aplica (energia, RAM, fechar programas, tela, áudio, launcher, otimizador) e guarda o estado; `Restaurar()` desfaz |
| `ProcessService` | listar/fechar/abrir programas; o que é *seguro* oferecer para fechar |
| `OtimizadorService` | prioridade de CPU para jogos enquanto um modo está ativo |
| `LauncherService` | Steam Big Picture, Playnite etc. |
| `GamepadService` / `AtalhosControle` / `ModoMouseService` | controle (XInput), atalhos configuráveis, controle como mouse |
| `InputService` / `HotkeyService` / `TecladoVirtual` | simular teclado/mouse, atalhos globais, teclado na tela |
| `AudioService` / `DisplayService` / `PowerService` / `ScreenService` / `StatsService` / `MediaService` | áudio, telas e HDR, energia, captura de tela, CPU/RAM, mídia |
| `HdrJogosService` / `GameLibraryService` | HDR automático por jogo; jogos Steam/Epic/GOG |
| `SystemService` | iniciar com o Windows, firewall, Wake-on-LAN, atalhos `.lnk` |
| `ThemeService` / `TemaPacoteService` | aplicar temas; pacotes `.gmhtema`; vidro (acrílico/mica) |
| `AddonService` / `LimpezaService` | **addons** (formato, loja, assinatura, ações); addon Limpeza (BleachBit) |
| `UpdateService` | botão Atualizar: consulta a release, baixa, confere SHA-256, troca o `.exe` |
| `SegundaTelaService` + `SegundaTelaCemu` / `SegundaTelaAzahar` + `Views/SegundaTela*` | **Segunda Tela** (3.4.34; era o addon GamePad do Cemu): quando um jogo abre no Cemu (Wii U) ou no Azahar (3DS), pausa e pergunta uma ou duas telas; arruma controle, configuração e monitor, reabre o emulador se preciso e desfaz tudo ao fechar (`gamepad-cemu\\estado.json`). Durante a escolha só o emulador fica mudo (`SilencioService`, 3.4.35). Visual próprio em `Views/EstiloNintendo.xaml`; cor, fundo e música por console em `TemaTela` (3.4.36); `SegurarNaFrente` mantém o jogo na frente de lançadores depois de reabrir e `HomeControle` + `MenuHome` fazem o menu HOME pelo controle (3.4.37). Emulador novo = classe que herda de `EmuDuasTelas` |
| `HomeControle` | **Menu HOME**: um toque no HOME/Guia do controle, ou segurar o − (para quando o HOME não chega ao PC, como no Switch). Se o jogo foi aberto pela estante Boxshelf, que tem um menu próprio no mesmo botão, o app reabre o jogo para o menu dele não competir (3.4.39). |
| `ControlesExtras` + `ControleHid` + `ControleG7Pro` / `ControleUltimate2` + `Views/SegundaTelaWindow.Extras` | **Bateria e botões extras** (3.4.38), no menu HOME da Segunda Tela: porcentagem da bateria e programação dos botões de trás e dos dois pequenos de cima. A função é gravada dentro do controle pelo canal HID do fabricante, sempre com cópia antes e leitura depois. Desde a 3.4.40 só vale com um emulador aberto (lista em `Programas`), para todos ou só um jogo; ao fechar, `Sincronizar` devolve o que estava no controle. Controle novo = classe que herda de `ControleExtra`. Protocolo do GameSir explicado no topo do arquivo; o do 8BitDo vem do projeto MIT [8bitdo-ultimate2-linux](https://github.com/MiguelSanzBr/8bitdo-ultimate2-linux). |
| `RecursosService` + `Views/OpcoesInstalacaoView` | Geral → **Opções de instalação**: liga/desliga a Segunda Tela e avisa que os saves agora ficam no app GameModeSync (3.4.45: na primeira abertura tira o EmuSync baixado; nunca apaga saves) |
| `TimerService`, `IconeService` | temporizador de energia; ícone do atalho "Voltar ao Modo Jogo" |

### Como acrescentar…
* **Uma tela nova na lateral:** em `MainWindow.xaml` crie um `RadioButton Nav…` (com `Tag="nome"`) e um `ScrollViewer Pg…` com um
  `ContentControl Conteudo…`; em `MainWindow.xaml.cs` trate `nome` em `MostrarPagina` (visibilidade + `case`), em `IrPara` e na lista
  que desmarca os `Nav*` ao abrir o editor de modo. Exemplo completo: **HDR nos jogos** (`Views/HdrJogosView.cs`).
* **Uma rota para o celular:** `Server/ControlServer.cs`, `switch` de rotas. Toda rota exige token; rota que muda algo chama `Marcar(...)`.
* **Uma opção salva:** propriedade com valor padrão em `AppConfig` (`Core/Config.cs`) e `ConfigService.Salvar(true)`.
* **Texto que cita botões do controle:** use `AtalhosControle.Rotular("{A} confirmar")` (muda conforme Xbox/PlayStation/Nintendo).

## 3. Dados do usuário
`%APPDATA%\GameModeHub` (ou a pasta `data` ao lado do `.exe` = modo portátil): `config.json`, `layouts.json`, `gamemodehub.log`,
`addons\`, `temas\`, `web\` (dados dos addons), `componentes\` (programas baixados por addons, como o BleachBit), `wallpaper\`,
`backups-emuladores\` (cópias feitas antes de ligar uma pasta), `emuladores-extra.json` e `emuladores-pastas.json` (aba Emuladores).

## 4. Addons e temas (loja)
* **Addon** = `.gmhaddon` (zip) com `manifest.json` (declarativo: páginas, botões, links, temas; sem código do PC). Formato completo e
  exemplo: comentário no início de `Services/AddonService.cs`. Ações sempre pedem confirmação do usuário.
* **Selo ✔ Oficial** = assinatura digital ECDSA P-256 (chave pública em `Core/ChaveOficial.cs`; a **privada nunca** vai ao GitHub).
  Só oficiais podem ter `componente` (programa externo) e o item `limpeza`. `appMinimo` no catálogo = versão mínima do app. Se a chave privada se perder, é preciso lançar app novo.
* **Publicar um addon:** editar `fontes/<id>/manifest.json` → subir `versao` → `AssinarAddon empacotar` → `assinar` o `.gmhaddon` →
  `sha256` → atualizar `catalogo.json` (UTF-8 sem BOM, LF) → **assinar o `catalogo.json` de novo** → commit.
* **Temas em pacote** (`.gmhtema`: `tema.json` + imagem): `TemaPacoteService`; loja em `temas/` do repo da loja, com automação
  (`.github/workflows`) que valida pull requests e regenera `catalogo.json`.

## 5. Saves e nuvem
Desde a 3.4.45 o GameModeHub **não sincroniza saves**. Isso (EmuSync, 3DS, Switch, RetroArch, cartão R4) passou para o app separado
[GameModeSync](https://github.com/enzoleite78-svg/GameModeSync), que tem o próprio servidor na rede de casa (porta 5060).
O código antigo está no histórico deste repositório (até a v4.44.0).

## 6. Compilar, testar e publicar
```
# Desktop (Padrão e Lite) — usar caminho curto, sem bin/obj
dotnet publish GameModeHub.csproj -c Release -o <saida>
dotnet publish GameModeHub.csproj -c Release -p:Lite=true -o <saida-lite>
# Celular
dotnet build GameModeHubMobile.csproj -c Release      (senha do keystore na variável GMH_KEYSTORE_PASS; nunca no repositório)
# Switch (devkitPro, pacote switch-dev)
sh compilar.sh
# 3DS (devkitPro, pacote 3ds-dev)
export DEVKITPRO=/opt/devkitpro DEVKITARM=/opt/devkitpro/devkitARM; make
```
**Cuidado em testes do desktop:** uma cópia portátil (pasta `data` ao lado) importa o `config.json` do usuário; se ele tem
`IniciarComWindows=true` a cópia de teste reescreve a chave `Run` do Windows. Sempre crie `data\config.json` com
`{"Porta":50xx,"IniciarComWindows":false}` antes de abrir e confira a chave depois. Variáveis de teste: `GMH_INSTANCIA_TESTE`,
`GMH_VERSAO_TESTE`, `GMH_LIMPEZA_TESTE`, `GMH_CEMU_TESTE`, `GMH_AZAHAR_TESTE`, `GMH_LOJA_TEMAS_LOCAL`.

**Versões:** app WPF = `3.4.N` (`Core/AppInfo.cs` + `<Version>` do `.csproj`). A tag da release é `v4.N.0` (de propósito: versões antigas
comparam a tag). Assets da release com nomes exatos: `GameModeHub.exe`, `GameModeHub-Lite.exe`, `GameModeHub-Setup.exe`,
`GameModeHub-Lite-Setup.exe`, `GameModeHub.apk`, `SHA256SUMS.txt` (o atualizador exige o hash).

## 7. Regras de segurança do projeto
* Nunca fechar/trocar o app do usuário sem ele pedir; não mexer em configurações de sistema fora de botões (UAC).
* Nada de segredos no repositório (keystore, `.pfx`, chave privada de assinatura, e-mail pessoal, caminhos de usuário).
* O app não tem assinatura digital do Windows: o Smart App Control pode bloquear o `.exe` na primeira vez; **nunca** contornar.
* Servidor só aceita rede local (e VPN se `PermitirVpn`), sempre com token.
