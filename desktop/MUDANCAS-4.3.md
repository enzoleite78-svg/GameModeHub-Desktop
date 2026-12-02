# GameModeHub 4.3 — Addons

## Novo: Addons 🧩

Addons trazem outros apps e recursos para dentro do GameModeHub. Cada addon com página ganha **sua própria aba** na barra lateral (em "Meus addons").

- Nova tela **🛒 Addons** na barra lateral:
  - **Loja de addons**: lista os addons da loja online (repositório `GameModeHub-Addons` no GitHub) e os oficiais que já vêm dentro do app (funcionam sem internet). Os oficiais têm o selo **✔ Oficial**.
  - **Instalar**, **Atualizar** (quando a loja tem versão nova) e **Remover**.
  - **📂 Importar arquivo de addon**: instala um arquivo `.gmhaddon` baixado. Antes mostra nome, autor e o que ele traz, e avisa que não veio da loja oficial.
  - **Abrir pasta dos addons**.
  - Cartão do **GameModeHub Studio** (programa à parte para criar e publicar addons): *em breve*.
- **Créditos nas abas dos addons**: no rodapé, "GameModeHub por e_Almeida25 · Addon por (autor)".
- **App de outra pessoa**: quando o addon traz o app de outro criador, o topo da aba mostra **"App original: nome · criado por autor"** e um botão **GitHub ↗**.
- Addons podem ter: **página web** (site ou página que vem dentro do addon), **botões**, **textos**, **links** e **pacotes de temas**.

### Addons oficiais (já vêm no app)

- **🎨 Customização**: 8 temas prontos (Neon Roxo, Sakura, Floresta, Pôr do sol, Oceano, Vermelho Gamer, Café, Menta clara) e um **editor para montar o seu tema** com 4 cores (fundo, cartões, texto, destaque). Os temas também aparecem em Aparência → Tema.
- **🚀 Atalhos de jogo**: abre Steam, Steam Big Picture, Epic, Discord e Spotify; controla música e volume; abre a Xbox Game Bar; restaura o desktop.
- **⌨ Monkeytype**: exemplo de app portado — o teste de digitação Monkeytype numa aba, com o crédito ao criador original e o link do GitHub.

### Segurança dos addons

- Addons **não rodam programas escondidos**: só mostram páginas, botões e temas.
- Quando um botão quer **abrir um programa ou link do PC** (ex.: `steam://`), o GameModeHub **pergunta antes** ("Sim" lembra para aquele addon).
- Bloqueado: abrir programas que vieram dentro do addon, scripts e instaladores (.bat, .ps1, .msi…), links `file:`/`javascript:` etc.
- Botões que conversam com outros programas só podem falar com o **próprio PC** (localhost).
- Páginas web dos addons: sem câmera, microfone ou localização; links que abririam outra janela vão para o navegador; cada addon guarda seus dados separado.
- Da loja: o arquivo baixado é conferido pelo **SHA-256** do catálogo antes de instalar. Arquivos com caminho perigoso dentro do .zip são recusados.
- Remover um addon apaga também as permissões dadas a ele. Se o tema em uso era dele, volta para o Escuro.

## Novo: créditos e segredo

- **Geral → Créditos** (no fim da tela): "GameModeHub foi criado por **e_Almeida25**".
- 🤫 Clique 10 vezes no nome… (uma cobrinha aparece. Setas/WASD ou o controle; Espaço/A pausa; o recorde fica salvo.)

## Outras mudanças

- A barra lateral rola quando há muitas abas (telas menores).
- Temas: o app agora decide sozinho se o tema é claro ou escuro (barra de título e textos acompanham), o que permite temas de addons e personalizados.

## Técnico

- Novo pacote: `Microsoft.Web.WebView2` (páginas web dos addons; usa o Edge WebView2, que já vem no Windows 11 — no Windows 10 o app oferece o link para baixar).
- Formato `.gmhaddon`: um `.zip` com `manifest.json` na raiz. Veja o `README.md` do repositório `GameModeHub-Addons`.
