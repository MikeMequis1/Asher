# Investigação 015 — Preflight da validação runtime do ContentPatcher

Data: 2026-12-08. Fase exclusivamente de preparação. Nada executado, instalado ou alterado no jogo.
Vault não acessado. Sem commit.

## 1. Resumo executivo

- Repositório e artefato **correspondem à Fase 12**: DLL `7c0b0e75…00f8c`, 25.600 bytes, MVID
  `6332af6a…ff104`, net472/x86.
- A DLL **instalada** no jogo ainda é a da Fase 7 (`94578267…baa19`); a próxima fase precisa
  substituí-la e guardar backup.
- Manifesto (`content.json`) e PNG de teste estão intactos (`679eef86…c87e`, `5db30aac…66bdf`).
- Foram identificados **dois limites de observabilidade** que impedem comprovar R3/R4 apenas com os
  logs atuais: não há chamada natural de `Load` repetido sem `Unload` para `gfx/ui/main_menu`, e a
  deduplicação de logs é estática (não é limpa no `Unload`).
- Decisão: **GO WITH CONDITIONS** — a sessão pode validar R1/R2/R5 e a parte visual de R4; R3/P3 e a
  prova de reconstrução de R4/P5 exigem instrumentação temporária (nova autorização) ou serão
  INCONCLUSIVE.

## 2. Estado do repositório

- Branch: `content-patcher-electron`.
- Working tree: alterações não commitadas das Fases 10–12 (`PatchedContentManager`,
  `ReplacementCache/Ownership`, testes, csproj, docs) e relatórios de investigação não rastreados.
- Nenhum commit/branch/tag nesta fase.
- Jogo e gerenciador **não estão em execução**; Steam está aberto (processo `steam`), mas o login
  efetivo não é verificável estaticamente.

## 3. Identificação do artefato

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `7c0b0e75c3dc30bf905fedd193b38e03e70f4f519a45d12f3a1a1ac953b00f8c` — **confere com o aprovado** |
| Tamanho | 25.600 |
| MVID | `6332af6a-a263-44cc-a979-7fd0595ff104` |
| Target | `.NETFramework,Version=v4.7.2` |
| Arquitetura | PE32 x86, IL-only |
| Deps | `mscorlib`, `Asher.SDK` 1.0.0.0, `Microsoft.Xna.Framework`/`.Graphics`/`.Game` 4.0.0.0 (`842cf8be…`), `System.Core`, `System.Web.Extensions`, `0Harmony` 2.4.2 |

Evidência REA: `ev_b5bfb4c4961d23d47465ce2b86488d07d2028de825761f0474eab4a9f4b8117b`.
Testes da fase anterior: 94 aprovados; build 0 erros/12 avisos.

## 4. Manifesto e replacement

| Arquivo | SHA-256 | Estado |
|---|---|---|
| `Asher/patches/content.json` | `679eef8637284d22c9f143fbdb8fcf3c2365e29dd6d7e5b98521694c01f6c87e` | `Enabled: true`, `Target: gfx/ui/main_menu`, `FromFile: assets/gfx_ui_main_menu.png` |
| `Asher/patches/assets/gfx_ui_main_menu.png` | `5db30aacc94caf6ed3875d9b9e6e39796184eb040c3fc3913232ef4736e66bdf` | PNG 512×512, RGB opaco, xadrez + “ASHER TEST” |

Nada será alterado no manifesto: o asset, o tipo e o PNG continuam os da Investigação 007.

## 5. Instalação e restauração

### Instalação (na fase runtime, com autorização)

1. Fechar jogo e gerenciador; confirmar Steam autenticado.
2. Registrar hashes: `Asher/Mods/Asher.Patching.ContentPatcher.dll` atual =
   `94578267fcbf4a6d80fd852460869451a1a97f1763b3bd8760d749b96b9baa19` (Fase 7).
3. **Backup** desse DLL fora da instalação (ex.: `%TEMP%\asher-cp-dll-backup-94578267.dll`) e
   registrar o hash do backup.
4. Copiar **somente** o artefato aprovado para `Asher/Mods/Asher.Patching.ContentPatcher.dll`.
5. Conferir hash final `7c0b0e75…00f8c`; não copiar dependências (GAC/Asher SDK/Harmony já presentes).

### Restauração (sempre ao final)

1. Fechar o jogo.
2. Copiar o backup de volta sobre `Asher/Mods/Asher.Patching.ContentPatcher.dll`.
3. Conferir hash `94578267…baa19`.
4. Confirmar que `content.json`/PNG continuam com os hashes da seção 4.
5. Não remover logs; não alterar os 13 patches existentes.

## 6. Plano experimental

Pré-condições comuns: jogo fechado antes de cada sessão; Steam autenticado; iniciar pelo gerenciador
Asher; uma sessão por etapa; não alterar configuração durante a execução; capturar screenshot.

| Etapa | Ação | Evidência esperada | PASS |
|---|---|---|---|
| **P1** Inicialização | Abrir o jogo pelo gerenciador | Log novo `runtime_*.log`: `AssemblyLoader … ContentPatcher.dll`, `Content Patcher será habilitado`, `Apply started (Enabled=True)`, `Hook installed: Dust.Game1..ctor`, `Hooks installed for 1 replacement(s)`, `Ctor postfix executed`, `found=13 wrapped=13`, `Game.Content wrapped (root='Content')` | todos presentes, sem `ERROR` do ContentPatcher |
| **P2** Carga do asset | Abrir/aguardar o menu principal | `Requested 'gfx/ui/main_menu|…Texture2D'`, `Served …`, captura com xadrez/ASHER TEST | `Served` + visual |
| **P3** Cache hit | Sem caminho natural: `LoadMenuTextures` é chamado uma vez no startup (`Game1.cs:1036`) e, depois, só em `QuitGame` (`Menu.cs:5089`), sempre precedido por `UnloadMenuTextures` em `NewGame`/`LoadFile` (`Menu.cs:5054/5062`). Um segundo `Load` sem `Unload` **não existe** no fluxo normal do Dust. | `Served ... (cached)` só apareceria com carga repetida no mesmo manager. Sem instrumentação, **não é observável** com este manifesto. | INCONCLUSIVE (documentado) |
| **P4** Unload | Menu principal → iniciar jogo (New Game/Load) | `Menu.UnloadMenuTextures` chama `GetTitleContent().Unload()` e `GetLargeContent().Unload()` (`Menu.cs:316–317`). O wrapper executa `Unload()` (cache+ownership+base), mas **não há log** dessa operação. | código estático CONFIRMED; log **INCONCLUSIVE** |
| **P5** Recarga | No jogo, pausar → Quit (voltar ao título) | `QuitGame` chama `LoadMenuTextures` (`Menu.cs:5089`); após P4 o cache está vazio, então deve reconstruir. Como `Requested`/`Served` são deduplicados estaticamente e não são limpos no `Unload`, **nenhuma nova linha aparece**. A textura pode reaparecer (visual). | visual PASS; “nova referência” **INCONCLUSIVE** |
| **P6** Encerramento | Sair do jogo pelo menu | Processo encerra sem exceção do ContentPatcher; log sem `ERRO FATAL` atribuível ao mod | PASS |

Observação: `LoggedRequests`, `LoggedServes` e `LoggedCacheHits` são `ConcurrentDictionary`
estáticos em `PatchedContentManager` e não são limpos em `Unload()`; por isso P3/P5 não podem ser
comprovados por log no processo atual. `Unload()` também não emite log algum.

### Oportunidades reais de `Unload()` (evidência estática)

- `TitleContent` e `LargeContent`: `Menu.UnloadMenuTextures` (`Menu.cs:314–317`), chamado por
  `NewGame` (`5054`) e `LoadFile` (`5062`); recarga em `QuitGame` (`5089`).
- `InventoryContent`, `MapContent0..3`, `MapBackdropContent`, `DestructionContent`: `Map`/`HUD`
  chamam `Unload()` em transições de mapa/menu (46 chamadas no total).
- `Game.Content`: **nenhum** `Unload`/`Dispose` no Dust/XNA (Investigação 011); não será testado como
  positivo de descarte.

## 7. Evidências esperadas (resumo)

- Log novo por sessão em `<game>/Asher/AsherLogs/runtime_YYYYMMDD_HHMMSS.log`.
- Sequência P1 acima + `Requested`/`Served` de `main_menu`.
- Screenshot do menu com o xadrez.
- Ausência de `Replacement not usable`, `GraphicsDevice unavailable`, `ContentLoadException` e
  `ERRO FATAL` atribuível ao ContentPatcher.
- Para P4/P5, sem instrumentação: apenas evidência visual/indireta; logs não bastam.

## 8. Riscos e recuperação

| Risco | Procedimento |
|---|---|
| DLL nova falhar ao carregar | restaurar backup `94578267` e repetir P1; preservar log |
| `ContentLoadException` (F8) por conflito de tipo | registrar stack/log, encerrar sessão, não tentar contornar; restaurar backup |
| Crash de áudio (`Cue.SetVariable`) | registrar e tratar como separado (Investigação 008); não atribuir ao ContentPatcher |
| Menu sem textura | verificar `Served`, caminho do PNG e hash; não alterar manifesto durante a sessão |
| Jogo não iniciar (Steam deslogado) | log termina em `Starting game`; fazer login e repetir a sessão |
| Falha na restauração | interromper e reportar hash divergente; não iniciar nova sessão |

## 9. Critérios PASS/FAIL/INCONCLUSIVE

- **PASS** exige a evidência da tabela da seção 6 para a etapa.
- **FAIL** quando a evidência esperada está ausente **e** há sinal positivo de defeito (exceção,
  fallback, textura original, hook ausente).
- **INCONCLUSIVE** quando a etapa não é observável com o build/manifesto atuais — caso previsto para
  P3, P4 (log) e parte de P5.

Resultado global:
- Se P1, P2, P6 e o visual de P4/P5 passarem → **GO for current functionality**, com R3/R4 registrados
  como não comprovados.
- Qualquer falha de P1/P2 ou exceção do mod → **NO-GO** para novas fases até correção.

## 10. Gate de autorização runtime

**GO WITH CONDITIONS.** A preparação está completa, mas a autorização de runtime deve declarar uma
das opções:

1. **Aceitar a limitação de observabilidade** e validar apenas P1/P2/P6 + visual de P4/P5; P3 e a
   prova de reconstrução ficam INCONCLUSIVE por design.
2. **Autorizar uma instrumentação temporária antes do runtime** (fase curta, não incluída aqui):
   - log em `Unload()` com contagem de replacements/cache;
   - limpar (ou versionar) `LoggedRequests`/`LoggedServes`/`LoggedCacheHits` no `Unload`;
   - log de identidade (`RuntimeHelpers.GetHashCode`) no `Served` para provar nova referência.
   Sem essa instrumentação, P3/P5 não têm evidência de log.

Nenhum jogo foi executado nesta fase. A próxima ação exige autorização explícita.
