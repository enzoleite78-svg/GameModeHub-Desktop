# GameModeHub 4.5 — Temas+ (loja de temas) e Termo

## Novo: addon Temas+ 💠 (dentro da tela Aparência)

- Ao instalar o addon **Temas+** (tela 🛒 Addons), o GameModeHub mostra um aviso ("Addon direcionado para Aparência") e leva você para a tela **🎨 Aparência**. Ele **não ganha aba na barra lateral**: fica no fim da Aparência.
- Lá tem o botão **🛍 Loja de temas**: temas completos (cores + estilo + papel de parede) feitos por e_Almeida25 (selo ✔ Oficial) e pela comunidade. Cada arquivo é conferido pelo **SHA-256** antes de instalar.
- Os temas baixados aparecem numa lista com **✔ Usar**, **✖ Desativar** e **🗑 Remover**.
  - **Desativar** devolve tudo como estava antes: tema, cor de destaque, papel de parede, desfoque e escurecer.
  - Os temas baixados também aparecem na linha de temas da Aparência (junto com Escuro, OLED etc.).
  - O tema em uso continua ao fechar e abrir o app.

### Os dois primeiros temas (loja)

- **💧 Liquid Glass** — vidro translúcido inspirado no visual da Apple: cartões e barra lateral transparentes, bordas com brilho, cantos bem arredondados e um fundo de aurora colorida.
- **🌃 Cyberpunk** — amarelo elétrico, ciano e magenta sobre roxo escuro, cantos retos e uma cidade neon na chuva. As imagens foram **desenhadas do zero** (a arte oficial do jogo é da CD Projekt e não pode ser usada).

### Formato de um tema (`.gmhtema` = .zip)

`tema.json` + (opcional) `wallpaper.jpg/png/webp` na raiz. Só cores, estilo e imagem — **sem código**. Campos de cor aceitam `#RRGGBB` ou `#AARRGGBB` (com transparência); `cartaoFim`/`lateralFim`/`linhaFim` fazem degradê (efeito de vidro); `estilo.raioCartao` muda o arredondamento (8–32). Veja o README da loja.

## Novo: addon Termo 🔤
O jogo de adivinhar a palavra do dia (https://term.ooo, criado por Fernando Serboncini) numa aba, com crédito ao criador. Precisa de internet.

## Por dentro
- `destino: "aparencia"` no manifesto de um addon coloca a página dele dentro da tela Aparência (novo item de página `temasPacotes`).
- Novos arquivos: `Services/TemaPacoteService.cs`, `Views/TemasPainel.cs` (painel + janela da loja), `AddonsOficiais/temas.json`, `AddonsOficiais/termo.json`.
- Loja de temas no repositório da loja: `temas/catalogo.json`, `temas/*.gmhtema`, `temas/previews/*.jpg`.
- Teste: `GMH_LOJA_TEMAS_LOCAL=<pasta>` usa uma cópia local da loja.

## Corrigido
- O botão do topo do app original mostra "Site ↗" (em vez de "GitHub ↗") quando o link não é do GitHub.

---

# 4.5.1 — Criar tema e postar na loja

- **Nome da versão**: a lateral agora mostra **v4.5.1 · Temas** (antes ficava "Remaster").
- **✏ Criar tema** (Aparência → Temas+, e também dentro da Loja de temas): janela com **prévia ao vivo** (a mesma lógica do app, então o que você vê é o que fica).
  - Nome, autor, ícone e descrição.
  - Estilo **Vidro** (translúcido, bordas com brilho) ou **Sólido**.
  - Cores de fundo, texto, destaque e cartões; opacidade e arredondamento dos cartões.
  - Imagem de fundo (reduzida para no máx. 1920 px e salva como JPEG, para o tema ficar leve), com desfoque e escurecer.
  - **💾 Salvar e usar**: o tema vai para a lista (selo "✏ Meu tema") e já é ativado. Dá para **editar** depois (botão ✏).
  - **📤 Postar na loja de temas**: gera `autor.nome.gmhtema` (com prévia) em `Documentos\GameModeHub-Temas` e abre a página de envio da loja no GitHub. Nada é enviado sozinho: a pessoa usa a própria conta, e **o dono da loja aprova**.
- **Automação no GitHub** (repositório da loja): confere cada tema enviado (só `tema.json` + imagens, tamanhos, cores, id) e avisa se o pedido mexe em arquivos protegidos; quando o tema é aprovado, o catálogo (`temas/catalogo.json`, com SHA-256) é atualizado sozinho. O selo ✔ Oficial só vale para os ids de `temas/oficiais.txt`.
- Selos "Oficial"/"Meu tema" ficam legíveis também sobre vidro.
