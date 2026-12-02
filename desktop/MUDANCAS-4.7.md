# GameModeHub 4.7.0 · edição "Modo Jogo"

## Novo: atalho "Voltar ao Modo Jogo"
Na tela **Início**, botão **🎮 Atalho: Voltar ao Modo Jogo**. Ele cria na área de trabalho um ícone
(controle de videogame num círculo azul, com uma seta de "voltar"). Dois cliques nele:

1. fecham os programas em segundo plano marcados na aba **Apps** do seu perfil;
2. limpam a RAM (esvaziam a memória dos programas abertos);
3. abrem o **Steam Big Picture** (modo tela cheia da Steam).

Por baixo, o botão cria (uma vez) um modo chamado **Modo Jogo** no seu perfil. Você pode editá-lo
como qualquer outro modo (telas, áudio, energia, HDR…). Se já existir, ele é mantido como você deixou.
Usa o mesmo sistema dos outros atalhos: se o GameModeHub já estiver aberto, o comando é repassado a ele.
O ícone é arte própria do GameModeHub (não usa arte da Valve).

Arquivos: `Services/IconeService.cs` (desenha o .ico), `ModeService.GarantirModoJogo`,
`MainWindow.xaml.cs` (`BtnAtalhoModoJogo_Click`), `SystemService.CriarAtalhoAreaDeTrabalho` (novo parâmetro `icone`).
