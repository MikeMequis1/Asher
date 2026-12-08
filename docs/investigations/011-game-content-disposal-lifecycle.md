# Investigação 011 — Ciclo de descarte do `Game.Content`

Data: 2026-12-08. Investigação **exclusivamente estática**. Nada executado, instalado ou alterado.
Vault não acessado. Sem commit.

## 1. Método e evidências

- Assembly do jogo: `DustAET.real.exe`, SHA-256 `2a06ecbc…7e23`, MVID `1349f755…`. Call edges e
  métodos via REA (`Dust.Game1`, `Dust.Program`); decompilação ILSpy do assembly completo.
- XNA usado pelo jogo: `Microsoft.Xna.Framework.Game.dll`, SHA-256
  `b5dffdd8125abef2a4507ba4e1d2f11062143f0a63d48fe4f298b95ad746a1f0`, versão 4.0.30901.0
  (decompilado).
- Código da Fase 10 no worktree (`PatchedContentManager`, `ContentPatcherPatch`).

## 2. Referências a `Game.Content` no Dust

`Dust.Game1` chama `Microsoft.Xna.Framework.Game::get_Content` em **19 pontos** (REA, evidência
`ev_9f6155bd…`) — (CONFIRMED):

| Método (token) | Sites | IL offsets |
|---|---|---|
| `Dust.Game1..ctor` (`0x060001ba`) | 1 | 75 (`Content.RootDirectory = "Content"`) |
| `Dust.Game1.LoadContent` (`0x060001c3`) | 2 | 23, 44 |
| `Dust.Game1.LoadInitContent` (`0x060001c4`) | 16 | 1, 22, 87, 110, 131, 152, 188, 224, 533, 564, 621, 669, 690, 711, 732, 933 |

Não existe `Game1.Content`, `base.Content` nem atribuição a `Content` em outro tipo do assembly.
(CONFIRMED)

O resultado do getter também é passado como argumento em 4 pontos (CONFIRMED por decompilação):

- `new Text(Content, …)` três vezes (`Game1.cs:985–987`);
- `navManager.LoadContent(Content)` (`Game1.cs:1034`).

`Dust.Text` recebe `ContentManager content` e **não o armazena** (o parâmetro não é usado no corpo);
`NavManager.LoadContent` usa imediatamente para `Load<Texture2D>` e não guarda. Portanto nenhum objeto
externo mantém o wrapper de `Game.Content` vivo além do próprio `Game.content`. (CONFIRMED)

`LoadContent` é o callback do XNA; ele enfileira `LoadInitContent` em `loadingThread`
(`Game1.cs:969`). Isso confirma que cargas via `Content` também ocorrem em thread de loading — a
evidência de runtime da 007 (`Requested` na Thread 6) é coerente. (CONFIRMED)

## 3. Chamadas de `Unload()` / `Dispose()` sobre conteúdo

Busca no decompilado (CONFIRMED):

- **46** chamadas `.Unload()`, **todas** em `Game1.Get*Content()` (os 13 managers de campo).
  Exemplos: `Menu.UnloadMenuTextures`, `Map`, `HUD`, `Cutscene`, `WorldMap`.
- **Zero** ocorrências de `Content.Unload()`, `Content.Dispose()` ou `ContentManager.Dispose()` no
  assembly Dust.
- `Dust.Game1` **não declara** `Dispose`, `Dispose(bool)` nem finalizador (nenhuma ocorrência de
  `Dispose` no tipo; métodos do REA também não listam).
- Outros `Dispose` do assembly: `AlternateKeyboardLayouts.Dispose`, `Store.DisposeContainer` — não
  tocam em ContentManager.

## 4. Cadeia de encerramento

`Dust.Program.Main` (`0x06000bb0`):

```csharp
using (Game1 game = new Game1())
{
    game.Run();
}
```

O `using` emite chamada a `System.IDisposable.Dispose` no IL 105 (REA call edge), que resolve para
`Microsoft.Xna.Framework.Game.Dispose()` (a classe `Game` implementa `IDisposable`; `Game1` não
sobrescreve). (CONFIRMED)

Corpo de `Game.Dispose()` / `Dispose(bool)` no XNA 4.0 (decompilado, `xna-game.cs`):

- `Dispose()` → `Dispose(true)` + `GC.SuppressFinalize(this)`.
- `Dispose(bool)`:
  - percorre `gameComponents` e descarta cada `IDisposable`;
  - descarta `graphicsDeviceManager`;
  - `UnhookDeviceEvents()`;
  - dispara `Disposed`.

**Não há `Content.Dispose()` nem `Content.Unload()`** nesse caminho. (CONFIRMED)

O XNA `ContentManager` também não tem finalizador (decompilado): se não for descartado, apenas o
objeto e suas listas ficam para o GC; assets com `IDisposable` seguem seu próprio finalizador
(`GraphicsResource`), com timing indeterminado.

## 5. O wrapper atual (Fase 10)

- `ContentPatcherPatch.CtorPostfix` faz `game.Content = patched` uma única vez; o wrapper fica em
  `Game.content` por toda a sessão.
- `PatchedContentManager.Unload()` descarta replacements rastreados e chama `base.Unload()`.
- `PatchedContentManager.Dispose()` não é sobrescrito; se fosse chamado, o `Dispose(bool)` herdado
  chamaria `Unload()` virtual (o override rodaria).
- Nenhum chamador de `Unload`/`Dispose` atingirá esse wrapper: o Dust só chama `Unload()` nos campos
  estáticos, e o `Game.Dispose` do XNA não toca em `Content`.

## 6. Respostas

| # | Pergunta | Resposta | Classificação |
|---|---|---|---|
| 1 | O Dust chama `Unload()` em `Game.Content`? | **Não.** 46 `Unload()` são todos em `Get*Content()`; zero em `Content`. | CONFIRMED |
| 2 | O encerramento normal descarta o wrapper no XNA? | **Não.** `using` → `Game.Dispose` → componentes + `GraphicsDeviceManager`; `Content` não é descartado. | CONFIRMED |
| 3 | Os replacements criados pelo wrapper são descartados? | **Não no `Game.Content`**: sem `Unload`/`Dispose`, o `DisposeAll` nunca roda. Nos 13 campos, sim, quando o jogo chama `Unload()`. | CONFIRMED |
| 4 | Existe lacuna de ownership exigindo alteração na Fase 10? | **Sim, para completude.** O wrapper de `Game.Content` possui os replacements, mas nunca recebe o evento de descarte no XNA. O impacto prático é limitado às cargas de startup (18 `Load`s em `LoadContent`/`LoadInitContent`, uma vez por `Game`); não é um vazamento por frame. Se o mesmo asset for recarregado via `Game.Content`, cada `Load` cria outro objeto rastreado sem descarte até o fim do processo. | CONFIRMED (fato) / PARTIAL (impacto quantitativo em sessões repetidas) |
| 5 | Menor correção segura? | **Cache de replacements por wrapper** (`assetName|Type` → objeto), limpo no `Unload()`. Isso espelha a semântica de cache do XNA, impede duplicação em recargas e limita o ownership mesmo sem `Unload`. Descarte no encerramento continua sendo reclaim do SO; se for exigido descarte determinístico, adicionar depois um hook controlado em `Game.Dispose(bool)`/`Game.Dispose()` para `Unload()` **antes** do descarte do dispositivo — maior risco e fora desta fase. | Proposta |

## 7. Risco residual

- **Sessão normal**: os replacements de `Game.Content` permanecem alocados até o fim do processo;
  isso é equivalente ao comportamento de assets não descartados pelo jogo e não cresce por frame.
- **Recargas**: `Load<T>` de replacement **não usa o cache do `ContentManager`** (o objeto é criado
  por `FromStream` e devolvido sem entrar em `loadedAssets[assetName]`). Repetir a carga do mesmo
  asset via `Game.Content` cria outro objeto e outro registro. Quantas vezes `LoadContent` roda por
  sessão não foi provado (UNKNOWN); logs da 008 mostram dois eventos “LoadContent concluído”, o que
  merece verificação em runtime.
- **FNA/Linux**: `Game.Dispose()` do FNA descarta `Content` (CONFIRMED no código público), então o
  comportamento futuro difere do XNA — o wrapper seria descartado no encerramento, mas isso não foi
  testado.
- **Não há descarte duplo** no estado atual: ninguém descarta o wrapper.

## 8. Parecer

**NO-GO para declarar o ciclo de descarte do `Game.Content` completo no XNA.** O wrapper nunca recebe
`Unload()`/`Dispose()` e os replacements ficam até o encerramento do processo (sem descarte
gerenciado). A lacuna é conhecida, limitada e não invalida o funcionamento comprovado na 007, mas
precisa ser fechada antes de afirmar ownership completo.

**Menor correção recomendada:** cache de replacements por wrapper, limpo no `Unload()`, mantendo o
descarte por identidade já implementado. Descarte no shutdown só se houver requisito explícito; nesse
caso, avaliar um hook em `Game.Dispose` com ordem segura em relação ao `GraphicsDevice`.

Nenhuma correção foi implementada nesta investigação.

## Adendo — evidência posterior (Investigação 018, 2026-12-08)

Este adendo preserva o histórico acima e corrige a parte do parecer que a execução real superou.

1. `Game.Dispose()` do XNA **continua não chamando `Content.Dispose()`**.
2. O XNA registra `DeviceDisposing`: quando o `GraphicsDevice` é descartado, o handler chama
   `content.Unload()` e em seguida `UnloadContent()` (decompilação de
   `Microsoft.Xna.Framework.Game.dll`, `xna-game.cs:753–754`).
3. Na sessão runtime da Investigação 018, o wrapper de `Game.Content` (`manager=#14`) recebeu
   `Unload()` no encerramento normal:
   `runtime_20261208_145418.log`, linhas 188–191, `cache=0 owned=0`.
4. Nenhum replacement do manifesto foi carregado por esse manager naquela sessão; portanto, **não**
   se comprova o descarte de replacements via `Game.Content`, apenas que o manager foi descarregado.
5. `Unload()` **não** é `Dispose()`: limpa cache/descarrega assets, mas o objeto `ContentManager`
   não é descartado e o `Content` original continua sem `Dispose` explícito.

Conclusão revisada: a frase “o wrapper nunca recebe `Unload()`/`Dispose()`” está superada — ele
recebe `Unload()` no shutdown via `DeviceDisposing`, mas não `Dispose()`. O descarte determinístico de
replacements via `Game.Content` permanece não comprovado em runtime. Evidência e contexto completos:
`docs/investigations/018-contentpatcher-runtime-validation.md`.
