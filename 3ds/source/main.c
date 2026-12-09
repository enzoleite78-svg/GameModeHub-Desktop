// GameModeHub 3DS - leva os backups do Checkpoint para o PC (GameModeHub) e traz de volta, pela rede local.
// Nao mexe no save do jogo: so le/escreve nas pastas de backup do Checkpoint (sdmc:/3ds/Checkpoint/saves).
#define _GNU_SOURCE
#include <strings.h>
#include <3ds.h>
#include <arpa/inet.h>
#include <dirent.h>
#include <errno.h>
#include <fcntl.h>
#include <malloc.h>
#include <netinet/in.h>
#include <poll.h>
#include <ctype.h>
#include <stdarg.h>
#include <stdio.h>
#include <stdlib.h>
#include <string.h>
#include <sys/socket.h>
#include <sys/stat.h>
#include <unistd.h>

#define VERSAO "0.6"
#define DIR_APP "sdmc:/3ds/GameModeHub3DS"
#define ARQ_CFG DIR_APP "/config.txt"
#define DIR_CHECKPOINT "sdmc:/3ds/Checkpoint/saves"
#define MAX_ITENS 256
#define MAX_NOME 96
#define MAX_ARQ (16 * 1024 * 1024)
#define MAX_ARQS 128      // arquivos por save (inclui subpastas)
#define MAX_REL 160       // caminho relativo dentro do save, ex.: "sub/arq.bin"

// Toda a interface fica na tela de BAIXO (a de cima mostrou o texto torto no aparelho de teste); a de cima fica preta.
static PrintConsole base;
static void pinta_topo_preto(void) {
    for (int i = 0; i < 2; i++) {
        u16 w, h;
        u8 *fb = gfxGetFramebuffer(GFX_TOP, GFX_LEFT, &w, &h);
        if (fb) memset(fb, 0, (size_t)w * h * 3);
        gfxFlushBuffers(); gfxSwapBuffers(); gspWaitForVBlank();
    }
}
static char g_ip[32] = "", g_porta[8] = "", g_token[128] = "";

// ---------- nomes para mostrar ----------
// Nomes de pastas do Checkpoint vem com acentos, simbolos (TM, R), japones etc. (UTF-8). A fonte do 3DS nao tem isso e
// o texto sai embaralhado. Aqui o nome vira ASCII simples SO PARA MOSTRAR (o caminho real continua o original).
static void so_ascii(const char *nome, char *out, size_t tam, int tira_codigo) {
    static const char *latin = "AAAAAAACEEEEIIIIDNOOOOOxOUUUUYTsaaaaaaaceeeeiiiidnooooo/ouuuuyty";   // U+00C0..U+00FF
    const unsigned char *p = (const unsigned char *)nome;
    if (tira_codigo && p[0] == '0' && (p[1] == 'x' || p[1] == 'X')) {   // "0x00335 Nome" -> "Nome"
        p += 2;
        while (isxdigit(*p)) p++;
        while (*p == ' ') p++;
    }
    size_t i = 0;
    while (*p && i + 1 < tam) {
        unsigned cp; int extra;
        if (*p < 0x80) { cp = *p; extra = 0; }
        else if ((*p & 0xE0) == 0xC0) { cp = *p & 0x1F; extra = 1; }
        else if ((*p & 0xF0) == 0xE0) { cp = *p & 0x0F; extra = 2; }
        else if ((*p & 0xF8) == 0xF0) { cp = *p & 0x07; extra = 3; }
        else { p++; continue; }                                       // byte solto: ignora
        p++;
        for (int k = 0; k < extra; k++) { if ((*p & 0xC0) != 0x80) break; cp = (cp << 6) | (*p & 0x3F); p++; }
        if (cp >= 0x20 && cp < 0x7F) out[i++] = (char)cp;
        else if (cp >= 0xC0 && cp <= 0xFF) out[i++] = latin[cp - 0xC0];
        else if (cp == '\t') out[i++] = ' ';
        // qualquer outra coisa (controle, simbolos, japones...) e descartada
    }
    out[i] = 0;
    if (i == 0) snprintf(out, tam, "(sem nome)");
}

// ---------- tela ----------
static void msg(const char *fmt, ...) {
    consoleSelect(&base);
    va_list a; va_start(a, fmt); vprintf(fmt, a); va_end(a);
    printf("\n");
    gfxFlushBuffers(); gfxSwapBuffers();
}
static void limpa_base(void) { consoleSelect(&base); consoleClear(); }
static void espera_tecla(u32 tecla) {
    while (aptMainLoop()) {
        hidScanInput();
        if (hidKeysDown() & tecla) return;
        gfxFlushBuffers(); gfxSwapBuffers(); gspWaitForVBlank();
    }
}

// ---------- configuracao ----------
static void salva_cfg(void) {
    mkdir("sdmc:/3ds", 0777); mkdir(DIR_APP, 0777);
    FILE *f = fopen(ARQ_CFG, "w");
    if (!f) return;
    fprintf(f, "%s\n%s\n%s\n", g_ip, g_porta, g_token);
    fclose(f);
}
static void tira_nl(char *s) { size_t n = strlen(s); while (n && (s[n - 1] == '\n' || s[n - 1] == '\r')) s[--n] = 0; }
static void le_cfg(void) {
    FILE *f = fopen(ARQ_CFG, "r");
    if (!f) return;
    if (fgets(g_ip, sizeof g_ip, f)) tira_nl(g_ip);
    if (fgets(g_porta, sizeof g_porta, f)) tira_nl(g_porta);
    if (fgets(g_token, sizeof g_token, f)) tira_nl(g_token);
    fclose(f);
}

// ---------- teclado numerico ----------
// O teclado do sistema (swkbd) deixa a tela de cima com o formato errado (texto "torto"). Recriar as telas depois dele resolve.
static void reinicia_telas(void) {
    gfxExit();
    gfxInitDefault();
    pinta_topo_preto();
    consoleInit(GFX_BOTTOM, &base);
}

static int pergunta_num_raw(const char *dica, char *buf, size_t tam, int com_ponto);
static int pergunta_num(const char *dica, char *buf, size_t tam, int com_ponto) {
    int r = pergunta_num_raw(dica, buf, tam, com_ponto);
    reinicia_telas();
    return r;
}

static int pergunta_num_raw(const char *dica, char *buf, size_t tam, int com_ponto) {
    SwkbdState kb;
    swkbdInit(&kb, SWKBD_TYPE_NUMPAD, 2, (int)tam - 1);
    swkbdSetHintText(&kb, dica);
    if (com_ponto) swkbdSetNumpadKeys(&kb, '.', 0);
    swkbdSetInitialText(&kb, buf);
    swkbdSetFeatures(&kb, SWKBD_FIXED_WIDTH);
    char tmp[64] = "";
    SwkbdButton b = swkbdInputText(&kb, tmp, sizeof tmp);
    if (b != SWKBD_BUTTON_CONFIRM || !tmp[0]) return 0;
    strncpy(buf, tmp, tam - 1); buf[tam - 1] = 0;
    return 1;
}

// ---------- HTTP simples ----------
static int espera_fd(int fd, short ev, int ms) {
    struct pollfd p = { fd, ev, 0 };
    int r = poll(&p, 1, ms);
    return r > 0 && (p.revents & ev);
}

static int envia_tudo(int fd, const void *d, size_t n) {
    const char *p = d;
    while (n) {
        if (!espera_fd(fd, POLLOUT, 10000)) return 0;
        ssize_t w = send(fd, p, n, 0);
        if (w <= 0) return 0;
        p += w; n -= (size_t)w;
    }
    return 1;
}

// Devolve o codigo HTTP (>0) ou 0 se falhou. *saida e malloc (o chamador libera).
static int http(const char *metodo, const char *caminho, const void *corpo, size_t ncorpo, unsigned char **saida, size_t *nsaida) {
    if (saida) *saida = NULL;
    if (nsaida) *nsaida = 0;
    int fd = socket(AF_INET, SOCK_STREAM, 0);
    if (fd < 0) return 0;
    struct sockaddr_in a; memset(&a, 0, sizeof a);
    a.sin_family = AF_INET; a.sin_port = htons((u16)atoi(g_porta));
    if (inet_pton(AF_INET, g_ip, &a.sin_addr) != 1) { close(fd); return 0; }
    fcntl(fd, F_SETFL, fcntl(fd, F_GETFL, 0) | O_NONBLOCK);
    int rc = connect(fd, (struct sockaddr *)&a, sizeof a);
    if (rc < 0 && errno != EINPROGRESS) { close(fd); return 0; }
    if (rc < 0 && !espera_fd(fd, POLLOUT, 6000)) { close(fd); return 0; }

    char cab[512];
    int n = snprintf(cab, sizeof cab, "%s %s HTTP/1.1\r\nHost: %s:%s\r\nX-GMH-Token: %s\r\nContent-Type: application/octet-stream\r\nContent-Length: %u\r\nConnection: close\r\n\r\n",
                     metodo, caminho, g_ip, g_porta, g_token, (unsigned)ncorpo);
    if (!envia_tudo(fd, cab, (size_t)n) || (ncorpo && !envia_tudo(fd, corpo, ncorpo))) { close(fd); return 0; }

    size_t cap = 8192, len = 0;
    unsigned char *buf = malloc(cap + 1);
    if (!buf) { close(fd); return 0; }
    long fim_cab = -1, tam_corpo = -1; int status = 0;
    for (;;) {
        if (fim_cab >= 0 && tam_corpo >= 0 && len >= (size_t)(fim_cab + tam_corpo)) break;
        if (!espera_fd(fd, POLLIN, 10000)) break;
        if (len == cap) {
            if (cap >= (size_t)MAX_ARQ + 8192) break;
            cap *= 2; unsigned char *nb = realloc(buf, cap + 1);
            if (!nb) { free(buf); close(fd); return 0; }
            buf = nb;
        }
        ssize_t r = recv(fd, buf + len, cap - len, 0);
        if (r <= 0) break;
        len += (size_t)r; buf[len] = 0;
        if (fim_cab < 0) {
            char *e = strstr((char *)buf, "\r\n\r\n");
            if (e) {
                fim_cab = (long)(e - (char *)buf) + 4;
                sscanf((char *)buf, "HTTP/1.%*d %d", &status);
                char *cl = strcasestr((char *)buf, "Content-Length:");
                tam_corpo = (cl && cl < e) ? atol(cl + 15) : 0;
            }
        }
    }
    close(fd);
    if (fim_cab < 0 || status == 0) { free(buf); return 0; }
    size_t nb = len - (size_t)fim_cab;
    if (saida) { memmove(buf, buf + fim_cab, nb); buf[nb] = 0; *saida = buf; if (nsaida) *nsaida = nb; }
    else free(buf);
    return status;
}

// pega "campo":"valor" de um JSON simples
static int json_str(const char *j, const char *campo, char *out, size_t tam) {
    char chave[64]; snprintf(chave, sizeof chave, "\"%s\":\"", campo);
    const char *p = strstr(j, chave);
    if (!p) return 0;
    p += strlen(chave);
    size_t i = 0;
    while (*p && *p != '"' && i + 1 < tam) { if (*p == '\\' && p[1]) p++; out[i++] = *p++; }
    out[i] = 0;
    return 1;
}

static void codifica(const char *s, char *out, size_t tam) {
    static const char *hex = "0123456789ABCDEF";
    size_t i = 0;
    for (; *s && i + 4 < tam; s++) {
        unsigned char c = (unsigned char)*s;
        if ((c >= '0' && c <= '9') || (c >= 'A' && c <= 'Z') || (c >= 'a' && c <= 'z') || c == '.' || c == '-' || c == '_') out[i++] = (char)c;
        else { out[i++] = '%'; out[i++] = hex[c >> 4]; out[i++] = hex[c & 15]; }
    }
    out[i] = 0;
}

// ---------- pareamento ----------
static int parear(void) {
    limpa_base();
    msg("Pareamento com o PC");
    msg("No PC: GameModeHub > Celular.");
    msg("Veja o endereco, a porta e o codigo.\n");
    if (!pergunta_num("Endereco do PC (ex: 192.168.0.10)", g_ip, sizeof g_ip, 1)) return 0;
    if (!pergunta_num("Porta (veja no GameModeHub)", g_porta, sizeof g_porta, 0)) return 0;
    char codigo[16] = "";
    if (!pergunta_num("Codigo de 6 digitos", codigo, sizeof codigo, 0)) return 0;
    char corpo[128]; snprintf(corpo, sizeof corpo, "code=%s&nome=Nintendo%%203DS", codigo);
    g_token[0] = 0;
    unsigned char *r; size_t nr;
    int st = http("POST", "/pair", corpo, strlen(corpo), &r, &nr);
    if (st == 200 && r && json_str((char *)r, "token", g_token, sizeof g_token)) {
        free(r); salva_cfg(); msg("Pareado com sucesso!"); return 1;
    }
    if (st == 401) msg("Codigo incorreto ou vencido.");
    else if (st == 429) msg("Muitas tentativas. Espere 1 minuto.");
    else if (st == 0) msg("Nao consegui falar com o PC.\nConfira o Wi-Fi, o endereco e a porta.");
    else msg("O PC respondeu erro %d.", st);
    free(r);
    return 0;
}

// ---------- listas ----------
static char itens[MAX_ITENS][MAX_NOME];
static int lista_dir(const char *dir, int so_pastas) {
    int n = 0;
    DIR *d = opendir(dir);
    if (!d) return 0;
    struct dirent *e;
    while ((e = readdir(d)) && n < MAX_ITENS) {
        if (e->d_name[0] == '.') continue;
        if (so_pastas && e->d_type != DT_DIR) continue;
        strncpy(itens[n], e->d_name, MAX_NOME - 1); itens[n][MAX_NOME - 1] = 0; n++;
    }
    closedir(d);
    for (int i = 1; i < n; i++) {   // ordem alfabetica simples
        char t[MAX_NOME]; strcpy(t, itens[i]); int j = i - 1;
        while (j >= 0 && strcasecmp(itens[j], t) > 0) { strcpy(itens[j + 1], itens[j]); j--; }
        strcpy(itens[j + 1], t);
    }
    return n;
}

// devolve indice, -1 = voltar (B), -2 = reparear (SELECT), -3 = sair (START)
static int escolhe(const char *titulo, const char *dica, int n) {
    int sel = 0, topo_i = 0;
    const int linhas = 24;
    int desenhar = 1;
    for (;;) {
        // So redesenha quando algo muda: apagar e escrever a tela 60 vezes por segundo (sem buffer duplo) aparecia "rasgada" na foto.
        if (desenhar) {
            consoleSelect(&base); consoleClear();
            printf("\x1b[1;1H\x1b[32m%.39s\x1b[0m\n%s\n\n", titulo, dica);
            if (n == 0) printf("  (nada aqui)\n");
            if (sel < topo_i) topo_i = sel;
            if (sel >= topo_i + linhas) topo_i = sel - linhas + 1;
            for (int i = topo_i; i < n && i < topo_i + linhas; i++) {
                char bonito[MAX_NOME]; so_ascii(itens[i], bonito, sizeof bonito, 1);
                printf("%s %.36s\n", i == sel ? ">" : " ", bonito);
            }
            desenhar = 0;
        }
        gfxFlushBuffers(); gfxSwapBuffers(); gspWaitForVBlank();
        hidScanInput();
        u32 k = hidKeysDown();
        if (!aptMainLoop()) return -1;
        int antes = sel;
        if (k & KEY_DOWN && sel + 1 < n) sel++;
        if (k & KEY_UP && sel > 0) sel--;
        if (k & KEY_RIGHT) sel = (sel + 10 < n) ? sel + 10 : n - 1;
        if (k & KEY_LEFT) sel = (sel > 10) ? sel - 10 : 0;
        if (sel != antes) desenhar = 1;
        if (k & KEY_A && n > 0) return sel;
        if (k & KEY_B) return -1;
        if (k & KEY_SELECT) return -2;
        if (k & KEY_START) return -3;
    }
}

// "0x33500 Nome do jogo" -> 0x33500
static int token_da_pasta(const char *nome, char *tok, size_t tam) {
    const char *p = nome;
    if (p[0] == '0' && (p[1] == 'x' || p[1] == 'X')) p += 2;
    size_t i = 0;
    while (((*p >= '0' && *p <= '9') || (*p >= 'A' && *p <= 'F') || (*p >= 'a' && *p <= 'f')) && i + 1 < tam) tok[i++] = *p++;
    tok[i] = 0;
    return i > 0;
}

// ---------- enviar um backup ao PC ----------
static int le_arquivo(const char *caminho, unsigned char **d, size_t *n) {
    FILE *f = fopen(caminho, "rb");
    if (!f) return 0;
    fseek(f, 0, SEEK_END); long tam = ftell(f); fseek(f, 0, SEEK_SET);
    if (tam < 0 || tam > MAX_ARQ) { fclose(f); return 0; }
    *d = malloc((size_t)tam + 1);
    if (!*d) { fclose(f); return 0; }
    *n = fread(*d, 1, (size_t)tam, f);
    fclose(f);
    return *n == (size_t)tam;
}

// Junta os arquivos de uma pasta, inclusive subpastas (ate 4 niveis), como caminhos relativos "sub/arq.bin".
static char nomes[MAX_ARQS][MAX_REL];
static int g_nn, g_estourou;
static void junta(const char *base, const char *rel, int nivel) {
    char dir[640];
    if (rel[0]) snprintf(dir, sizeof dir, "%s/%s", base, rel); else snprintf(dir, sizeof dir, "%s", base);
    DIR *d = opendir(dir);
    if (!d) return;
    struct dirent *e;
    while ((e = readdir(d))) {
        if (e->d_name[0] == '.') continue;
        char r[MAX_REL];
        int n = rel[0] ? snprintf(r, sizeof r, "%s/%s", rel, e->d_name) : snprintf(r, sizeof r, "%s", e->d_name);
        if (n < 0 || n >= (int)sizeof r) { g_estourou = 1; continue; }
        if (e->d_type == DT_DIR) { if (nivel < 3) junta(base, r, nivel + 1); else g_estourou = 1; continue; }
        if (g_nn >= MAX_ARQS) { g_estourou = 1; break; }
        strcpy(nomes[g_nn++], r);
    }
    closedir(d);
}

static void envia_backup(const char *pasta_jogo, const char *backup, const char *tok) {
    char dir[512]; snprintf(dir, sizeof dir, "%s/%s/%s", DIR_CHECKPOINT, pasta_jogo, backup);
    g_nn = 0; g_estourou = 0;
    junta(dir, "", 0);
    int nn = g_nn;
    if (nn == 0) { msg("Backup vazio."); return; }
    if (g_estourou) { msg("Este backup tem arquivos demais ou\ncaminhos longos demais para enviar."); return; }

    limpa_base();
    char bonito[MAX_NOME]; so_ascii(backup, bonito, sizeof bonito, 0);
    msg("Enviar \"%.30s\" ao PC?", bonito);
    msg("O save do PC sera trocado.\nO atual vai para uma pasta de backup.\n\nA = enviar    B = cancelar");
    for (;;) {
        hidScanInput(); u32 k = hidKeysDown();
        if (k & KEY_B || !aptMainLoop()) return;
        if (k & KEY_A) break;
        gfxFlushBuffers(); gfxSwapBuffers(); gspWaitForVBlank();
    }
    limpa_base();
    for (int i = 0; i < nn; i++) {
        char arq[800]; snprintf(arq, sizeof arq, "%s/%s", dir, nomes[i]);
        unsigned char *dados; size_t nd;
        if (!le_arquivo(arq, &dados, &nd)) { msg("Nao li %s", nomes[i]); return; }
        char enc[512], cam[1024], nome_jogo[MAX_NOME], enc_jogo[256];
        codifica(nomes[i], enc, sizeof enc);
        so_ascii(pasta_jogo, nome_jogo, sizeof nome_jogo, 1);   // o PC mostra este nome na tela "Saves do 3DS"
        codifica(nome_jogo, enc_jogo, sizeof enc_jogo);
        snprintf(cam, sizeof cam, "/3ds/enviar?id=%s&nome=%s&jogo=%s%s", tok, enc, enc_jogo, i == 0 ? "&limpar=1" : "");
        unsigned char *r; size_t nr;
        int st = http("POST", cam, dados, nd, &r, &nr);
        free(dados);
        if (st != 200) {
            char erro[160] = "";
            if (r) json_str((char *)r, "erro", erro, sizeof erro);
            msg("Falhou em %s (%d)\n%s", nomes[i], st, erro); free(r); return;
        }
        free(r);
        msg("Enviado: %s (%u bytes)", nomes[i], (unsigned)nd);
    }
    snprintf(dir, sizeof dir, "/3ds/confirmar?id=%s", tok);
    unsigned char *r; size_t nr;
    int st = http("POST", dir, "", 0, &r, &nr);
    char txt[200] = "";
    if (r) { if (!json_str((char *)r, "resumo", txt, sizeof txt)) json_str((char *)r, "erro", txt, sizeof txt); }
    if (st == 200) msg("\nPronto! %s", txt); else msg("\nO PC nao aceitou (%d):\n%s", st, txt);
    free(r);
}

// ---------- receber do PC ----------
// acha no JSON da lista o jogo cujo "id" ou "curto" vale v e copia os nomes dos arquivos
static int acha_jogo(const char *json, unsigned long v, char nomes_out[][MAX_REL], int max) {
    const char *p = json;
    while ((p = strstr(p, "{\"id\":\"")) != NULL) {
        const char *prox = strstr(p + 5, "{\"id\":\"");
        char id[16] = "", curto[16] = "";
        json_str(p, "id", id, sizeof id); json_str(p, "curto", curto, sizeof curto);
        if (strtoul(id, NULL, 16) == v || strtoul(curto, NULL, 16) == v) {
            const char *a = strstr(p, "\"arquivos\":[");
            if (!a || (prox && a > prox)) return 0;
            const char *fim = strchr(a, ']');
            int n = 0; const char *q = a;
            while ((q = strstr(q, "\"nome\":\"")) != NULL && q < fim && n < max) {
                q += 8; size_t i = 0;
                while (*q && *q != '"' && i + 1 < MAX_REL) { if (*q == '\\' && q[1]) q++; nomes_out[n][i++] = *q++; }
                nomes_out[n][i] = 0; n++;
            }
            return n;
        }
        p = p + 5;
    }
    return 0;
}

static void recebe_do_pc(const char *pasta_jogo, const char *tok) {
    limpa_base();
    unsigned char *lista; size_t nl;
    int st = http("GET", "/3ds/jogos", NULL, 0, &lista, &nl);
    if (st != 200 || !lista) { msg(st == 401 ? "Pareamento invalido. Aperte SELECT\nna lista de jogos para parear de novo." : "Nao consegui falar com o PC (%d).", st); free(lista); return; }
    int nn = acha_jogo((char *)lista, strtoul(tok, NULL, 16), nomes, MAX_ARQS);
    free(lista);
    if (nn == 0) { msg("O PC nao tem save desse jogo\n(ou o emulador ainda nao o criou).\nAbra o jogo uma vez no Azahar."); return; }

    // pasta nova dentro do jogo: GMH-PC, GMH-PC-2, ...
    char dest[512]; int k = 1;
    do { snprintf(dest, sizeof dest, k == 1 ? "%s/%s/GMH-PC" : "%s/%s/GMH-PC-%d", DIR_CHECKPOINT, pasta_jogo, k); k++; } while (access(dest, F_OK) == 0 && k < 100);
    mkdir(dest, 0777);
    for (int i = 0; i < nn; i++) {
        char enc[512], cam[768]; codifica(nomes[i], enc, sizeof enc);
        snprintf(cam, sizeof cam, "/3ds/baixar?id=%s&nome=%s", tok, enc);
        unsigned char *d; size_t nd;
        st = http("GET", cam, NULL, 0, &d, &nd);
        if (st != 200 || !d) { msg("Falhou em %s (%d)", nomes[i], st); free(d); return; }
        char arq[800]; snprintf(arq, sizeof arq, "%s/%s", dest, nomes[i]);
        for (char *s = strchr(arq + strlen(dest) + 1, '/'); s; s = strchr(s + 1, '/')) { *s = 0; mkdir(arq, 0777); *s = '/'; }   // cria as subpastas
        FILE *f = fopen(arq, "wb");
        if (!f || fwrite(d, 1, nd, f) != nd) { msg("Nao consegui gravar %s", nomes[i]); if (f) fclose(f); free(d); return; }
        fclose(f); free(d);
        msg("Recebido: %s (%u bytes)", nomes[i], (unsigned)nd);
    }
    msg("\nPronto! Abra o Checkpoint, escolha\neste jogo e restaure o backup\n\"%s\".", strrchr(dest, '/') + 1);
}

// ---------- menu de um jogo ----------
static void menu_jogo(const char *pasta_jogo) {
    char tok[32];
    if (!token_da_pasta(pasta_jogo, tok, sizeof tok)) { limpa_base(); msg("Nao entendi o codigo desta pasta:\n%s", pasta_jogo); espera_tecla(KEY_A | KEY_B); return; }
    int desenhar = 1;
    for (;;) {
        if (desenhar) {   // desenha uma vez (e de novo depois de cada acao), nao a cada quadro
            consoleSelect(&base); consoleClear();
            char bonito[MAX_NOME]; so_ascii(pasta_jogo, bonito, sizeof bonito, 1);
            printf("\x1b[1;1H\x1b[32m%.39s\x1b[0m\n\n", bonito);
            printf("  A  Enviar um backup ao PC\n");
            printf("  Y  Receber o save do PC\n");
            printf("  B  Voltar\n");
            desenhar = 0;
        }
        gfxFlushBuffers(); gfxSwapBuffers(); gspWaitForVBlank();
        hidScanInput(); u32 k = hidKeysDown();
        if (!aptMainLoop() || (k & KEY_B)) return;
        if (k & KEY_A) {
            char dir[512]; snprintf(dir, sizeof dir, "%s/%s", DIR_CHECKPOINT, pasta_jogo);
            int n = lista_dir(dir, 1);
            int s = escolhe("Escolha o backup", "A = enviar   B = voltar", n);
            if (s >= 0) { char b[MAX_NOME]; strcpy(b, itens[s]); envia_backup(pasta_jogo, b, tok); espera_tecla(KEY_A | KEY_B); }
            desenhar = 1;
        }
        if (k & KEY_Y) { recebe_do_pc(pasta_jogo, tok); espera_tecla(KEY_A | KEY_B); desenhar = 1; }
    }
}

int main(void) {
    gfxInitDefault();
    pinta_topo_preto();
    consoleInit(GFX_BOTTOM, &base);
    u32 *buf_soc = memalign(0x1000, 0x100000);
    if (!buf_soc || socInit(buf_soc, 0x100000) != 0) {
        consoleSelect(&base); printf("Nao consegui iniciar a rede.\nAperte START.");
        while (aptMainLoop()) { hidScanInput(); if (hidKeysDown() & KEY_START) break; gfxFlushBuffers(); gfxSwapBuffers(); gspWaitForVBlank(); }
        gfxExit(); return 0;
    }
    consoleSelect(&base);
    printf("GameModeHub 3DS %s\n\nSTART = sair\nSELECT = parear de novo\n\n", VERSAO);
    le_cfg();
    if (!g_token[0]) { if (!parear()) { msg("\nSem pareamento nao da para usar.\nAperte START e tente de novo."); espera_tecla(KEY_START); goto fim; } }

    for (;;) {
        int n = lista_dir(DIR_CHECKPOINT, 1);
        int s = escolhe("GameModeHub 3DS - escolha o jogo", n ? "A abrir  SELECT parear  START sair" : "Nenhuma pasta em 3ds/Checkpoint/saves.\nFaca um backup no Checkpoint primeiro.", n);
        hidScanInput();
        if (!aptMainLoop()) break;
        if (s == -2) { parear(); espera_tecla(KEY_A | KEY_B); continue; }
        if (s == -1 || s == -3) break;
        char pasta[MAX_NOME]; strcpy(pasta, itens[s]);
        menu_jogo(pasta);
    }
fim:
    socExit(); free(buf_soc);
    gfxExit();
    return 0;
}
