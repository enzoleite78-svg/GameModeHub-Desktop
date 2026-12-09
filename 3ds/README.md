# GameModeHub 3DS (experimental)

Programa para o Nintendo 3DS (homebrew, precisa de CFW + [Checkpoint](https://github.com/FlagBrew/Checkpoint)) que leva os
**backups do Checkpoint** para o PC e traz de volta, pela rede local, usando o GameModeHub 3.4.21 ou mais novo.

- O PC grava no save do **Azahar** (ou Lime3DS / Citra) e guarda o save antigo em backup antes de trocar.
- No 3DS ele só lê/escreve nas pastas de backup do Checkpoint (`sdmc:/3ds/Checkpoint/saves`); quem restaura é o Checkpoint.
- Só arquivos simples (sem subpastas). Feche o emulador antes de receber um save no PC.

## Como usar
1. Copie `GameModeHub-3DS.3dsx` para a pasta `3ds` do cartão SD e abra pelo Homebrew Launcher.
2. Na 1ª vez ele pede o endereço do PC, a porta e o código de 6 dígitos (GameModeHub → Celular).
3. Escolha o jogo: **A** abre, depois **A** envia um backup ao PC ou **Y** recebe o save do PC (cria a pasta `GMH-PC` no Checkpoint).

## Compilar
Precisa do [devkitPro](https://devkitpro.org) com o pacote `3ds-dev`. Dentro desta pasta: `make`.
