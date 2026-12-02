# GameModeHub — app do PC

App WPF (.NET 10, Windows 10/11). Visão geral, download e atualização: veja o [README principal](../README.md).

- Notas de cada versão: `MUDANCAS-*.md` (a numeração antiga 4.N equivale a 3.4.N).
- Edição **Lite**: `dotnet publish GameModeHub.csproj -c Release -p:Lite=true` (gera `GameModeHub-Lite.exe`, sem addons, loja de temas, HDR por jogo e EmuSync).
- Modo portátil: com o arquivo `portable.flag` (ou uma pasta `data`) ao lado do `.exe`, tudo fica na pasta `data`; sem ele, usa `%APPDATA%\GameModeHub`.
