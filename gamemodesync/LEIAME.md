# GameModeSync (beta)

Sincronização própria de saves do GameModeHub: guarda os saves dos seus jogos e emuladores na **sua conta do Google Drive** (ou numa pasta, como um pendrive ou pasta do Syncthing) e mantém tudo igual entre os aparelhos.

- Guarda as **10 últimas versões** de cada jogo na nuvem e faz **cópia de segurança** antes de trocar qualquer save neste aparelho.
- Quando o save mudou nos dois lados, **pergunta** o que fazer (nunca escolhe sozinho).
- Nunca envia pasta vazia nem save "em branco" por cima de um save com conteúdo.
- Não troca o save com o emulador aberto.
- Pede ao Google só a permissão `drive.file`: o programa enxerga **apenas** a pasta que ele mesmo cria no seu Drive. Política de privacidade: [PRIVACIDADE.md](../PRIVACIDADE.md).

**Beta:** por enquanto só Windows (portátil, não precisa instalar). Os outros aparelhos e a integração com o GameModeHub vêm depois.

## Pastas
| Pasta | O que é |
|---|---|
| `Core/` | O motor (net10.0, sem tela): pastas, hashes, nuvem, decisões |
| `Ui/` | A tela em WPF (`PainelSync`), feita para também entrar dentro do GameModeHub |
| `App/` | O programa `GameModeSync.exe` |
| `Testes/` | Testes automáticos (`dotnet run -c Release`) |

Para compilar com login do Google é preciso um cliente OAuth "App para computador" do Google Cloud em `%LOCALAPPDATA%\gmhb\google-oauth.json` (ou na variável `GMS_GOOGLE_CHAVE`); ele nunca vai para o repositório.

Código escrito do zero para o GameModeHub.
