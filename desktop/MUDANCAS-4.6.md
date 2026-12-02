# GameModeHub 4.6 — Liquid Glass (vidro transparente de verdade)

A lateral agora mostra **v4.6.0 · Liquid Glass**.

## Novo: dois temas de vidro transparente na Loja de temas

- **🌙 Liquid Glass Escuro** e **🌞 Liquid Glass Claro**: a janela do GameModeHub fica **transparente de verdade** — o Windows desfoca o que está atrás do app (o seu papel de parede) e os cartões, a lateral e as bordas ficam de vidro por cima.
- Baixe em **Aparência → Temas+ → 🛍 Loja de temas**. Funcionam também ao lado do **💧 Liquid Glass** (o de aurora colorida, que traz a própria imagem de fundo).
- **Precisa do Windows 11 22H2 ou mais novo.** Em outros sistemas o tema continua funcionando, só que com a cor de fundo normal (sem ver através da janela).
- **Desativar** devolve a janela ao normal e o tema/papel de parede de antes.
- Quando usa um tema de vidro transparente, o app tira a imagem de fundo dele (para o papel de parede do PC aparecer); ao desativar, a imagem volta.

## Para quem cria temas

- Novo campo `estilo.fundo` no `tema.json`: `"acrilico"` (vidro desfocado, o mais transparente) ou `"mica"` (tinge com o papel de parede). Vazio = janela normal.
- Novo campo `cores.janela`: tinta (com transparência) por cima do vidro. Para vidro **claro** use um branco translúcido (ex.: `#B8F2F5FB`) — o acrílico do Windows segue o tema do Windows, não o do app, então a tinta é o que clareia. O app também pinta a barra de título dessa cor.
- No **✏ Criar tema** há a opção **Janela transparente (Windows 11)**: com fundo claro o app já coloca a tinta clara sozinho.

## Corrigido
- Atualizar pela loja um tema que **está em uso** dava erro ("thread diferente"); agora reaplica certinho.

## Por dentro
- `ThemeService`: `AplicarVidroReal` (DWM `DWMWA_SYSTEMBACKDROP_TYPE`, `DwmExtendFrameIntoClientArea`, fundo da composição transparente), `JanelaBrush` (fundo da janela principal; transparente nos temas de vidro). `Native.cs`: novas chamadas do DWM.
- Loja: `temas/gmh.vidro-escuro.gmhtema` e `temas/gmh.vidro-claro.gmhtema`; o catálogo e as prévias foram geradas pela automação do GitHub.

---

# 4.6.1 — Ajustar a transparência do vidro (botão ⚙)

- Nos temas **Liquid Glass Escuro** e **Claro** (e em qualquer tema de vidro transparente, inclusive os que você criar com "Janela transparente"), a lista do Temas+ ganhou o botão **⚙**.
- Ele abre uma janelinha no canto do app, **sem travar nada**, com dois controles que mudam o app **ao vivo**:
  - **Cartões e lateral** (20 % a 200 %): mais transparentes ↔ mais opacos.
  - **Fundo da janela** (0 % a 100 %): 0 % = você vê tudo por trás (o papel de parede desfocado); 100 % = janela sólida. No vidro **claro** o mínimo é 40 %, para o texto escuro continuar legível.
- **↺ Restaurar padrão** volta ao que o tema traz. Os ajustes ficam guardados por tema (mesmo se você trocar de tema e voltar).
- O vidro não pisca mais ao mexer nos controles (o Windows só é "religado" quando o tipo de vidro muda).
- Por dentro: `AppConfig.AjustesVidro`, `TemaPacoteService.Ajustado/DefinirAjuste`, `Views/AjustarVidroWindow.cs`.
