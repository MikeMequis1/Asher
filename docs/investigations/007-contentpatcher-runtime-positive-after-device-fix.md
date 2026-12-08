# Investigação 007 — Runtime positivo após correção do GraphicsDevice

Data: 2026-12-08. Execução autorizada. Nada de código alterado. Vault não acessado. Sem commit.

## 1. DLL antiga e nova

| Momento | SHA-256 | Tamanho |
|---|---|---|
| Antes (005) | `7251972e8cdc47d01cf26fb0f0d30a9e394c5bd81247f2d6dda2505e2af44a2e` | 21.504 |
| Nova (006) | `94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19` | 23.040 |

## 2. Confirmação da instalação

- Substituído **somente** `Asher\Mods\Asher.Patching.ContentPatcher.dll`.
- Após a cópia: hash `94578267…baa19`, 23.040 bytes, mtime `2026-12-08 10:49:13`.
- `content.json` inalterado: `679eef8637284d22c9f143fbdb8fcf3c2365e29dd6d7e5b98521694c01f6c87e`
  (`Format 1.0.0`, `Target gfx/ui/main_menu`, `FromFile assets/gfx_ui_main_menu.png`, `Enabled true`).
- PNG inalterado: `5db30aacc94caf6ed3875d9b9e6e39796184eb040c3fc3913232ef4736e66bdf`
  (512×512, `Format24bppRgb`, opaco).
- Nenhuma dependência copiada; nenhum outro mod ou arquivo tocado.

## 3. Steam e inicialização

Steam estava aberto e autenticado. Houve duas inicializações do launcher no mesmo minuto:

- `runtime_20261208_110302.log` — encerrou em `Starting game`, sem processo de jogo. Nenhum erro
  registrado; a causa não foi determinada (provável clique/launch duplicado). **Não** foi uma sessão
  de jogo válida.
- `runtime_20261208_110306.log` — sessão válida, processo `DustAET` PID **24176**, janela
  `Dust - An Elysian Tail (Asher)`.

O jogo foi fechado pelo menu após a captura; nenhum crash ou exceção.

## 4. Sequência relevante do log válido

```
8    [AssemblyLoader] ✓ Assembly carregado: Asher.Patching.ContentPatcher.dll (Version=1.0.0.0)
36   [ContentPatcher] Content Patcher será habilitado
85   [PatchModuleLoader] Aplicando módulo: Content Patcher
86   [ContentPatcher] Apply started (Enabled=True)
87   [ContentPatcher] Loaded 1 replacement(s) from '...\Asher\patches'
88   [ContentPatcher] Hook installed: Dust.Game1..ctor (token 0x060001BA)
89   [ContentPatcher] Hook installed: Microsoft.Xna.Framework.Game.get_Content
90   [ContentPatcher] Hooks installed for 1 replacement(s)
110  Starting game
111  [ContentPatcher] Ctor postfix executed: Dust.Game1.ctor
112  [ContentPatcher] Game1 content managers: found=13 wrapped=13 already=0 failed=0
123  [ContentPatcher] Requested 'gfx/ui/main_menu|Microsoft.Xna.Framework.Graphics.Texture2D'
     -> '...\Asher\patches\assets\gfx_ui_main_menu.png'
124  [ContentPatcher] GraphicsDevice resolved via IGraphicsDeviceService:
     'Microsoft.Xna.Framework.Graphics.GraphicsDevice'
125  [ContentPatcher] Served 'gfx/ui/main_menu|Microsoft.Xna.Framework.Graphics.Texture2D'
     from '...\Asher\patches\assets\gfx_ui_main_menu.png'
```

Contagens: `Requested` = 1, `Served` = 1, `Replacement not usable` = 0,
`GraphicsDevice unavailable` = 0.

## 5. Critérios C1–C10

| # | Critério | Resultado |
|---|---|---|
| C1 | DLL correta carregada | **PASS** (linha 8; hash 9457… na instalação) |
| C2 | Habilitado no PreInit | **PASS** (36 antes de 85) |
| C3 | Apply executado | **PASS** (86) |
| C4 | Hooks instalados | **PASS** (88–90) |
| C5 | Postfix executado | **PASS** (111) |
| C6 | 13/13 ContentManagers | **PASS** (`found=13 wrapped=13 already=0 failed=0`) |
| C7 | Asset solicitado | **PASS** (123) |
| C8 | GraphicsDevice via IGraphicsDeviceService | **PASS** (124) |
| C9 | Replacement servido, sem fallback | **PASS** (125; zero `not usable`) |
| C10 | Padrão ASHER TEST visível | **PASS** (captura abaixo) |

## 6. Captura do menu principal

Captura via `PrintWindow` da janela do jogo (PID 24176): o fundo do menu exibe o **xadrez
magenta/preto** no lugar da arte original; o texto “ASHER TEST” aparece parcialmente visível
(“AS” na região capturada), porque a textura de teste é menor que a original e parte fica coberta
pelo painel do menu. O padrão é inequívoco e não existe na arte original.

Nenhum log ou aviso do ContentPatcher além das linhas esperadas. O único warning da execução é do
módulo GraphicsDeprofiler (`Podem ocorrer problemas gráficos`), pré-existente.

## 7. Veredito

**PASS** — todos os critérios C1–C10 satisfeitos: módulo carregado, habilitado no PreInit, hooks
instalados, postfix executado, 13/13 managers envolvidos, dispositivo resolvido via
`IGraphicsDeviceService`, replacement construído e servido, e textura visível no menu.

## 8. Riscos remanescentes

1. **`Game.get_Content`** continua criando um wrapper por chamada (cache descartado, managers não
   descartados). Não foi exercitado por este asset (a carga veio de `TitleContent`) e segue não medido.
2. **Textura 512×512** é esticada/recortada em relação à original; é característica do teste, não
   falha do patch.
3. **Duas inicializações** do launcher no mesmo minuto (uma sem sessão). Causa não determinada;
   nenhum erro registrado.
4. Validação cobre apenas `Texture2D` (`gfx/ui/main_menu`). Outros tipos/assets continuam caindo no
   original por projeto.
5. Desempenho/memória não medidos; nenhum sinal anormal observado nesta sessão.

## 9. Estado final

- Jogo fechado.
- DLL, `content.json`, PNG e logs preservados.
- Nenhuma segunda sessão de jogo, nenhum controle negativo, nenhuma alteração de código, nenhum
  commit.

Aguardando revisão da Lyra antes do controle negativo.
