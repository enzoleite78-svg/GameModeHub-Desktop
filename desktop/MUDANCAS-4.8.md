# GameModeHub 4.8.0 · edição "Modo Jogo"

## 1. Escolher o modo do atalho
Início → **🎮 Atalho: Voltar ao Modo Jogo** agora abre um menu com os modos do perfil.
O atalho da área de trabalho é recriado apontando para o modo escolhido.

## 2. Addon 🧹 Limpeza (BleachBit)
Em **🛒 Addons**, instale "Limpeza". Na 1ª vez, clique em **Baixar e usar** (BleachBit 6.0.6 portátil oficial,
~20 MB, SHA-256 conferido). **Analisar** não apaga nada; **Limpar selecionados** pede confirmação.
Só há opções escolhidas pelo GameModeHub: nada de senhas, apagar espaço livre ou limpar miniaturas (que reinicia o Explorer).
Lixeira, histórico e cookies vêm desligados.

## 3. Tela Programas
Procura sozinha ao abrir. Mostra ícone, nome e memória; marque vários e escolha **Fechar no modo**,
**Manter aberto** ou **Ignorar**. Não aparecem: Windows, Microsoft (menos Edge, Teams, OneDrive e VS Code),
drivers (inclusive de mouse/teclado: Logitech, Razer, Corsair…), antivírus, anti-cheat e Steam.

## 4. ✨ HDR nos jogos
Nova tela. Acha jogos da Steam (todos os discos), Epic e GOG; dá para adicionar pastas.
Com a chave principal ligada, o HDR liga quando um jogo marcado abre e desliga ~10 s depois que fecha
(só nas telas em que o próprio GameModeHub ligou). Precisa do GameModeHub aberto ou na bandeja.

## Arquivos
`Services/HdrJogosService.cs`, `Views/HdrJogosView.cs`, `Services/LimpezaService.cs`, `Views/LimpezaPainel.cs`,
`AddonsOficiais/limpeza.json`, `MainWindow.Programas.cs`, `ProcessService.PodeOferecerParaFechar`.
