# Investigação 021 — Auditoria final estática do ContentPatcher v1

Data: 2026-12-08. Auditoria estática, testes e build. Jogo não executado, nenhuma DLL instalada,
Vault não acessado, sem commit.

## 1. Resumo executivo

- Implementação final coerente com as Investigações 009–020; instrumentação temporária removida.
- Suíte: **101 aprovados, 0 falhas**. Build net472/x86: **0 erros, 16 avisos CS8632**.
- Artefato reproduzido deterministicamente: SHA-256 `f2ac3aa4…de33`, 27.136 bytes, MVID
  `8ba70898…a48` — **idêntico ao da Fase 18**.
- Dependências esperadas, sem novidades; 13 wrappers, `Game.Content`, cache, ownership e `Unload`
  preservados.
- Nenhuma instrumentação residual de manager/lifecycle/ref.
- A Fase 16 validou o binário **instrumentado**, não este. Recomendo um smoke runtime curto da DLL
  final antes de declarar o v1 validado em runtime.

Decisão: **GO WITH CONDITIONS** (condição: smoke da DLL final, se o usuário quiser fechar o v1 como
runtime-validado).

## 2. Estado Git

Inicial/final: branch `content-patcher-electron`, HEAD `d5b77d7`; working tree com as alterações não
commitadas das Fases 10–18 e relatórios não rastreados; nenhum commit/branch/tag/push nesta fase.

## 3. Documentos e arquivos examinados

Relatórios 001, 009–014, 015, 016, 017, 018, 019, 020 e adendo da 011. Código:
`IAsherPatchModule`, `PatchModuleLoader`, `HarmonyTargetResolver`, `ContentPatcherPatch`,
`PatchedContentManager`, `ReplacementSession`, `ReplacementCache`, `ReplacementOwnership`,
`ContentPatchRegistry`, `ContentAssetLoader`, testes de cache/ownership/sessão.

## 4. Revisão dos componentes

| # | Verificação | Resultado | Evidência |
|---|---|---|---|
| 1 | Módulo carregado/aplicado no fluxo | **OK** | `PatchModuleLoader` localiza `IAsherPatchModule` e chama `Apply`; PreInit habilita |
| 2 | Hooks nos alvos corretos | **OK** | só `Dust.Game1..ctor` postfix; nenhum `Game.get_Content` |
| 3 | 13 wrappers | **OK** | `GetFields` + filtro por `ContentManager`; `WrapContentManagers` |
| 4 | `Game.Content` separado | **OK** | `WrapGameContent`: nulo/idempotente/root vazio → skip; `game.Content = patched` |
| 5 | `GraphicsDevice` | **OK** | `IGraphicsDeviceService` via `ServiceProvider` público; validações |
| 6 | Cache por instância/`OrdinalIgnoreCase` | **OK** | sessão por manager; `Dictionary` com comparer; `TryGet<T>` |
| 7 | Inserção após sucesso | **OK** | `Track`/`Set` só após `replacement is T` |
| 8 | Ownership único por referência | **OK** | `HashSet` + `ReferenceEquals`/`RuntimeHelpers.GetHashCode` |
| 9 | Ordem de `Unload` | **OK** | cache → ownership → dedupe; `base.Unload` no manager |
| 10 | `base.Unload()` em `finally` | **OK** | `try/finally` aninhados |
| 11 | Falhas individuais de descarte | **OK** | `DisposeAll` continua e chama callback |
| 12 | Exceções de infraestrutura | **OK** | clear/dispose/base logam e re-lançam |
| 13 | Instrumentação residual | **OK** | busca sem `manager=#`, `lifecycle=#`, `ref=0x`, `ManagerId`, `LifecycleId`, `Context`; único `HashCode` é o comparador legítimo |

Observações: nenhuma divergência material entre código e relatórios 019/020; o adendo da 011 está
presente.

## 5. Testes

`dotnet test Asher.Services.Tests\Asher.Services.Tests.csproj -c Debug` → **101 aprovados,
0 falhas, 0 ignorados**. Cobre cache hit/identidade, case-insensitivity, Unload, reconstrução,
ownership, conflito de tipo, isolamento, falha de descarte e concorrência sob lock.

## 6. Build

`dotnet build ... -c Debug -p:Platform=x86 -t:Rebuild` → **0 erros, 16 avisos** `CS8632`
(mesma categoria e quantidade da Fase 18).

## 7. Identidade do artefato

| Item | Valor |
|---|---|
| Caminho | `Patches\Asher.Patching.ContentPatcher\bin\x86\Debug\Asher.Patching.ContentPatcher.dll` |
| SHA-256 | `f2ac3aa46e4416efc8fc97fa133597a6e59bc9c09a70d7287c4adc4b9e78de33` |
| Tamanho | 27.136 |
| MVID | `8ba70898-145d-4b4f-b012-418758449a48` |
| Target | `.NETFramework,Version=v4.7.2` |
| Arquitetura | PE32 x86, IL-only |

O rebuild reproduziu exatamente o hash/MVID da Fase 18, confirmando correspondência código↔artefato.
Evidência REA: `ev_dc00fe885518cad73e4c7399570a98a6b8dd2f8e740f95a7bb7b962c58488679`.

## 8. Dependências

`mscorlib`, `Asher.SDK` 1.0.0.0, `Microsoft.Xna.Framework`/`.Graphics`/`.Game` 4.0.0.0
(`842cf8be1de50553`), `System.Core`, `System.Web.Extensions`, `0Harmony` 2.4.2. Nenhuma dependência
nova; nenhuma API .NET moderna introduzida; net472/x86 confirmados.

## 9. Instrumentação residual

Busca estática no mod: **nenhuma** ocorrência de `manager=#`, `lifecycle=#`, `ref=0x`, `ManagerId`,
`LifecycleId`, `Context`. `RuntimeHelpers.GetHashCode` permanece apenas em
`ReplacementOwnership.ReferenceComparer` (semântica de identidade), como esperado.

## 10. Limitações conhecidas (permanecem)

1. Cache hit **natural** não observado em runtime; só prova automatizada.
2. Replacement via `Game.Content` não exercitado.
3. `Game.Content` recebe `Unload` no shutdown via `DeviceDisposing`, mas sem replacements na sessão
   (não comprova descarte por esse caminho).
4. Sem medição formal de memória/timing.
5. Testes net8 não substituem XNA.

Nenhuma dessas limitações é falha funcional comprovada; são lacunas de evidência.

## 11. Avaliação do smoke test final

- **Já provado**: hook, 13/13, `Game.Content`, device, `Served`, visual, `Unload` com cache/ownership,
  reconstrução, shutdown — na DLL **instrumentada**.
- **Pode regredir com a remoção?** A mudança removeu apenas logs/IDs; a lógica funcional foi coberta
  pelos 101 testes. Risco baixo, mas o binário final não foi executado.
- **Benefício do smoke**: confirmar que a DLL final carrega, instala o hook, serve a textura e
  encerra; prova material de que a remoção não afetou a integração XNA.
- **Mínimo recomendado** (P1/P2 + transição + saída): abrir menu (log de load/hook/13/13/`Served` +
  screenshot), iniciar New Game (Unload), Quit ao título (nova carga/visual), sair; restaurar a DLL
  `94578267…` ao final.
- **Segurança**: backup + hashes + Steam autenticado + fechar jogo antes; não alterar manifesto/PNG;
  sem controle negativo.
- **Não executar agora**: a autorização da Fase 16 não se estende à 19. Aguardar autorização
  explícita.

## 12. Critérios de fechamento do v1

- Estáticos: implementação coerente, testes/build aprovados, dependências corretas, instrumentação
  removida, limitações documentadas — **atendidos**.
- Runtime: smoke da **DLL final** — **pendente de autorização**.
- FNA/Core-Adapter: fora do v1.

## 13. Decisão

**GO WITH CONDITIONS**:

1. Código v1 aprovado estaticamente.
2. Para declarar “v1 validado em runtime”, executar o smoke mínimo da DLL `f2ac3aa4…` com backup e
   restauração, em fase autorizada.
3. Sem esse smoke, o v1 pode ser considerado estático/pronto, mas **não** runtime-validado no binário
   final.

Nenhuma execução, instalação ou commit foi feita nesta fase.
