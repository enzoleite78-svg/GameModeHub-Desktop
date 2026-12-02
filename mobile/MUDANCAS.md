# GameModeHub Mobile 5.1 — correções

- **O app fechava sozinho ao abrir.** Uma otimização do modo Release do .NET para Android ("marshal methods") perdia a ligação com o código e o Android derrubava o app logo na abertura (UnsatisfiedLinkError em App.onCreate). Ela foi desligada; o app abre normal.
- **"Tocando agora", ícone de mudo e notificação nunca atualizavam**: o app lia "True" (maiúsculo) e comparava com "true". Pelo mesmo motivo, ele mostrava "sucesso" quando o PC respondia que **não** tinha conseguido (ex.: saída de áudio não encontrada).
- **Depois que o PC desligava e ligava de novo, o app podia não reconectar** (reaproveitava conexões mortas: "unexpected end of stream"). Agora usa conexões que se renovam sozinhas, com tempo limite para conectar.
- **Proteção contra fechamento**: erros de tela são registrados em vez de fechar o app. Se ele chegar a fechar, na próxima abertura mostra o erro com um botão **Copiar**.
- Avisos que chegavam com a tela fechada (ex.: depois de esperar o "Ligar o PC") e atualizações vindas de outra thread não derrubam mais o app.
- Um erro ao atualizar a tela não para mais a verificação de conexão a cada 3 s.
# GameModeHub Mobile 5.0 — o que mudou

Remake completo, escrito do zero. O app antigo não conectava no desktop novo porque não mandava o token de pareamento: todo comando voltava "não autorizado".

## 🔧 Itens da sua lista: corrigidos/atualizados

| Item | Como ficou |
|---|---|
| Qualquer um na Wi-Fi controlava o PC | Pareamento por QR/código → token secreto enviado em toda chamada (`Authorization: Bearer`). O PC recusa quem não pareou |
| Ações perigosas por GET e sem confirmação | Desligar/Reiniciar/Suspender/Fechar programa usam **POST** (o PC recusa GET). No celular: **segurar 1 s** ou diálogo de confirmação |
| `usesCleartextTraffic` no app todo | Trocado por `network_security_config`. O Android não aceita faixa de IP ali, então o próprio app **recusa endereços que não sejam de rede local/VPN** (o token nunca sai para a internet) |
| Trackpad: uma requisição HTTP por movimento | **Conexão em tempo real (WebSocket)**: movimentos somados e enviados a ~60 Hz. Se ela cair, volta para HTTP limitado |
| Sensibilidade fixa 1.6 | Controle de **velocidade** + **aceleração** + velocidade/direção da rolagem |
| Texto "2 dedos = clique direito" errado | Agora é de verdade: toque com 2 dedos = clique direito |
| Status testado uma vez só | **Batimento a cada 3 s**: online / reconectando / offline / pareamento removido, com ponto colorido |
| `Bind` da porta 5051 fora do `try` | Dentro do `try`, com erro registrado |
| Sem `MulticastLock` | Adicionado (a descoberta funciona em mais celulares) |
| Descoberta não parava | Para no `OnPause`/`OnDestroy` |
| Wake-on-LAN fraco | Envia para o broadcast geral, o da sub-rede e o do PC, nas portas **7 e 9**, 3 vezes, e depois **confirma com /ping ("PC ligou ✅")** |
| Volume sempre começava em 50 | Sincroniza com o **volume real** do PC (e mudo, saída, modo, programa em foco) a cada 3 s |
| Toast "Comando executado!" | O botão pisca, vibra e mostra o **resultado real** que o PC respondeu |
| Aba inicial sem cor | Corrigido |
| Wallpaper em resolução cheia / salvo como .jpg | O wallpaper do app foi removido (veja abaixo). As capas dos jogos são carregadas reduzidas e em cache |
| Google Vision descontinuado / `StartActivityForResult` | **Leitor de QR do Google (Code Scanner)**, que não pede permissão de câmera, e `ActivityResultLauncher` |
| `MainActivity` com 1.700 linhas | Separado em arquivos: rede (`PcClient`), abas, serviços, interface |
| PT-PT misturado com PT-BR | Tudo em **pt-BR**. Nomes do sistema (bloco rápido, widget, canais) estão em `strings.xml` |
| Rotação perdia o estado | Girar a tela não recria a tela |
| `catch { }` engolindo erros | **Painel de diagnóstico** (Ajustes → Diagnóstico) com os últimos erros, "Testar conexão" e "Copiar" |

## ➕ Ideias da lista que entraram

1. **Teclas especiais**: Esc, Tab, Enter, ⌫, Del, setas, Home/End, PgUp/PgDn, Win, PrtSc, **F1–F12**, **Ctrl/Alt/Shift/Win pegajosos** e atalhos prontos (Copiar, Colar, Recortar, Desfazer, Selecionar tudo, Win+D, Visão de tarefas, Alt+Tab, Explorador, Game Bar, Gerenciador, Alt+F4 com confirmação).
2. **Mídia**: tocar/pausar, próxima, anterior, com **"Tocando agora"**: capa, título, artista e app (pelo controle de mídia do Windows).
3. **Gestos**: 3 dedos ▲ visão de tarefas, ▼ área de trabalho, ◀ ▶ trocar janela, toque com 3 = botão do meio; **segurar e arrastar**; **rolagem horizontal**; pinça = zoom.
4. **Botões de volume do celular** controlam o volume do PC (opção em Ajustes).
5. **Escolher a saída de áudio numa lista** + **mixer por programa** (Spotify, Discord, jogo…).
6. **Teclado completo**: Enter de verdade, modo "ao vivo", **histórico** de textos e **ditado por voz**.
8. **Biblioteca de jogos** da Steam, Epic e GOG, com capa (Steam), busca, abre com um toque.
9. **Desempenho**: CPU, GPU e RAM em tempo real.
10. **Cenas/macros** com editor: modo, volume, mudo, mídia, abrir programa, abrir jogo, tecla, texto, timer, Modo TV, esperar. Já vem com "Filme" e "Dormir".
11. **Timer**: desligar/suspender/reiniciar em 15 min a 3 h (roda no PC, funciona com o celular desligado) e cancelar.
12. **Prévia da tela do PC**: toque na imagem = clique naquele ponto, segurar = clique direito.
13. **Vários PCs**: perfis salvos, trocar tocando no nome do PC no topo.
14. **Atalhos fora do app**: 2 **blocos rápidos** (Ligar PC, Modo favorito), **widget** (ligar, modo, volume, tocar/pausar, restaurar), **atalhos ao segurar o ícone** e **notificação fixa** com volume e mídia.
15. **NFC**: links `gamemodehub://…`. Grave numa tag com qualquer app de NFC.
16. **Chegar em casa**: o mesmo link numa rotina do celular (Rotinas/Tasker).
17. **Área de transferência e arquivos**: mandar o que copiou para o PC, trazer o que copiou no PC, abrir link no PC, e **"Compartilhar → Enviar para o PC"** em qualquer app (fotos/arquivos vão para `Downloads\GameModeHub` no PC).
18. **Avisos do PC no celular**: troca de modo e timer (em tempo real, enquanto o app está aberto ou em segundo plano).
19. **Fora de casa via Tailscale/ZeroTier**: campo "IP da VPN" no PC salvo, e opção no desktop para permitir.
20. **Comando de voz** (microfone no topo): "volume 20", "abrir Discord", "modo TV", "pausar", "próxima", "mudo", "digitar …", "desligar em 30 minutos" (desligar sempre confirma), nomes de cenas e jogos.
21. **Mouse no ar** pelo giroscópio.

## ✨ Ideias minhas

- **Modos dinâmicos**: os botões de modo vêm do PC (cor, ativo). Acabou o botão fixo "Modo TV".
- **Descoberta automática** na tela de pareamento e em segundo plano: se o roteador trocar o IP do PC, o app atualiza sozinho.
- **Apps rápidos abrem o programa se estiver fechado** (antes só focavam).
- **Botões físicos de mouse** (esquerdo/meio/direito) com segurar = arrastar.
- **"Modo TV no PC"** e **"Restaurar desktop"** na tela inicial.
- **Ícone adaptativo** (inclusive ícone temático do Android 13).

## ❌ Não entrou (e por quê)

- **7. Gamepad virtual**: precisa do driver ViGEm no PC, que foi descontinuado pelo autor. Fica para quando houver uma alternativa estável.
- **9. Temperatura e FPS**: o Windows só entrega isso com driver/administrador (ou ferramentas como PresentMon). CPU, GPU e RAM entraram.
- **11. "Desligar ao fim do download"**: não dá para saber de forma confiável quando um download termina em qualquer programa.
- **16. Geofence automático dentro do app**: exigiria localização em segundo plano o tempo todo. A alternativa pelos links (Rotinas/Tasker) faz o mesmo sem o app vigiar sua localização.

## 🗑️ Removido / reorganizado (como pedido)

- Botão "🗑️ Remover" dos apps: segurar o atalho remove.
- Botão "🛑 Kill" ao lado do "Novo": foi para **Início → Energia → Avançado**, com confirmação.
- 8 temas fixos: trocados por **Automático/Claro/Escuro + cor de destaque**, com **Material You** (cores do papel de parede do celular).
- Abas com botões e emoji: **barra de navegação Material** com ícones.
- Wallpaper do app com slider "nitidez": removido (com o tema dinâmico ele perdeu o sentido).
- Botão grande de Alt+Tab: virou gesto de 3 dedos (e continua em Teclado → Atalhos e em Avançado).
