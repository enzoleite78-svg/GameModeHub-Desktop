# GameModeHub 4.4 — Apps completos dentro do GameModeHub

## Novo: EmuSync dentro do GameModeHub ☁

Addon oficial **EmuSync** (sincroniza os saves dos jogos na nuvem: Google Drive, Dropbox ou OneDrive).
O EmuSync inteiro roda **dentro** do GameModeHub — dá para desinstalar o EmuSync do PC e ficar só com o GameModeHub.

- Na aba **☁ EmuSync** → **Baixar e ativar** (~47 MB, do GitHub, com SHA-256 conferido).
- O motor do EmuSync liga **escondido** (sem janela), junto com o GameModeHub, e fecha junto — mesmo se o GameModeHub travar.
- A interface do EmuSync aparece na aba. Escolher pasta e abrir o login (Google/Dropbox/OneDrive) funcionam pela "ponte".
- Se o EmuSync original ainda estiver instalado (porta 5353 em uso), o GameModeHub usa o que já está rodando e mostra o passo a passo para desinstalar o original:
  1. **💾 Cópia de segurança dos dados** (copia `C:\ProgramData\.emusync-data` para Documentos — contém seus logins, guarde com cuidado);
  2. **🔓 Liberar a pasta de dados** (o Windows pede permissão; só essa pasta é liberada para o seu usuário — o motor do EmuSync rodava como serviço do sistema e criou arquivos que o seu usuário não consegue alterar);
  3. Desinstalar o EmuSync em Configurações do Windows → Aplicativos e reabrir a aba.
- O GameModeHub fica na bandeja ao fechar a janela, então a sincronização em segundo plano continua.

## Como funciona por dentro ("componente integrado")

- Novo campo `componente` no manifesto do addon (veja o README da loja). **Só addons com selo ✔ Oficial** podem usar; importar um `.gmhaddon` de terceiros com `componente` é recusado.
- Só aceita pacote `.zip` de `https://github.com/…` com SHA-256 fixo no manifesto; extração protegida contra caminhos perigosos.
- Novos arquivos: `Services/ComponenteService.cs`, `Views/ComponentePageView.cs`, `AddonsOficiais/emusync.json`.
- Ao remover o addon, o componente baixado também é apagado (os dados do EmuSync em `C:\ProgramData\.emusync-data` ficam).

## Licença / créditos

EmuSync é de **emu-sync** (https://github.com/emu-sync/EmuSync). Motor: GPLv3; interface: MIT. O pacote traz os arquivos oficiais da v1.0.10 sem alteração, o texto da GPLv3 e o link do código-fonte.

## Para testes

- Variável `GMH_INSTANCIA_TESTE` (sufixo): permite abrir uma 2ª cópia (modo portátil) ao lado da principal.
- Variável `GMH_COMPONENTE_TESTE=<zip>`: usa um zip local no lugar do download (o hash continua sendo conferido).

## Pendente

- Publicar o pacote `EmuSync-1.0.10-GameModeHub.zip` em **GitHub Releases** do repositório `GameModeHub-Addons` (tag `emusync-1.0.10`) — sem isso o botão "Baixar e ativar" mostra "ainda não foi publicado".
- Testar o motor **próprio** do EmuSync de verdade (só foi testado com um motor de mentira, porque o EmuSync original ocupava a porta 5353).
