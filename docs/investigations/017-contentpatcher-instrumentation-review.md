# Investigação 017 — Revisão da instrumentação do ContentPatcher

Data: 2026-12-08. Revisão estática da Fase 14. Nenhum código alterado nesta fase; jogo não
executado; nada instalado; sem commit.

## 1. Resumo executivo

A instrumentação atende ao objetivo: torna observáveis `Unload`, ciclos de vida, cache hit,
reconstrução e identidade diagnóstica, com o probe exercitando a **mesma** `ReplacementSession`
usada pelo manager. Não foram encontrados defeitos Critical/High. Há condições: a instrumentação é
temporária e deve ser removida/condicionada após a validação; o probe não substitui XNA; e o volume
de logs de `Unload` deve ser observado.

Decisão: **GO WITH CONDITIONS** para a futura fase de runtime.

## 2. Escopo da revisão

Revisão do diff das Fases 14 (não há commit da Fase 12 para diff exato; comparação feita pelo código
atual e relatórios 012–016), com foco em cache, concorrência, probe, instrumentação e regressões.

## 3. Arquivos examinados

- `Patches/.../ReplacementSession.cs` (novo)
- `Patches/.../PatchedContentManager.cs`
- `Patches/.../ReplacementCache.cs`
- `Patches/.../ReplacementOwnership.cs`
- `Asher.Services.Tests/ReplacementSessionTests.cs`
- `Asher.Services.Tests/ReplacementCacheTests.cs`
- `Asher.Services.Tests/ReplacementOwnershipTests.cs`
- relatórios 012, 013, 014, 015, 016

## 4. Achados por severidade

| ID | Achado | Classificação | Severidade |
|---|---|---|---|
| R1 | Instrumentação está embutida no código de produção; precisa ser removida/condicionada após o runtime | Limitação/condição | Medium |
| R2 | Probe exercita `ReplacementSession`, não o `ContentManager` XNA | Limitação conhecida | Medium (de validação, não de código) |
| R3 | Mensagem `Unload ownership disposed` aparece mesmo se algum `Dispose` individual falhar (a falha é logada separadamente) | Diagnóstico ambíguo | Low |
| R4 | Exceção do callback `error` dentro do `catch` de `Clear`/`DisposeAll` pode substituir a exceção original | Robustez de logging | Low |
| R5 | `ref=0x…` é hash de diagnóstico, sujeito a colisão; não é identidade semântica | Limitação documentada | Informational |
| R6 | Sem teste para falha de `Clear()` e falha de `base.Unload()` (exigiriam injeção/XNA) | Lacuna de teste | Low |
| R7 | Volume de logs de `Unload`: ~4 linhas por manager por descarga (46 chamadas no Dust) | Operacional | Low |
| R8 | `Game.Content` continua sem `Unload`/`Dispose` no XNA | Limitação herdada (011) | Medium (escopo conhecido) |

Nenhum achado Critical ou High.

## 5. Problemas funcionais e de concorrência

- Cache por instância: **CONFIRMED** — `ReplacementSession` é campo de instância do manager, com
  `ReplacementCache` interno; 13 managers + `Game.Content` têm sessões independentes.
- `OrdinalIgnoreCase` e chave sem tipo: **CONFIRMED**.
- Inserção só após construção/validação: **CONFIRMED** (`TryServe` faz `Track`/`Set` apenas em
  `replacement is T`).
- Cache hit devolve a referência armazenada: **CONFIRMED**, e o probe usa `Assert.Same`.
- `Unload` limpa cache/ownership e mantém `base.Unload()` em `finally`: **CONFIRMED**; a estrutura
  `try/finally` aninhada tenta todas as etapas.
- Dedupe/lifecycle: conjuntos por sessão, limpos no `Unload`; `lifecycle` incrementa ao final; logs
  usam contexto; sem dicionários estáticos globais. **CONFIRMED**.
- Manager A/B não compartilham cache/logs: **CONFIRMED** por campos de instância e teste.
- Concorrência: `TryServe` e `Unload` no mesmo lock; teste concorrente sob lock externo equivalente;
  não há lock ordering reverso (sessão não chama manager). **CONFIRMED** dentro do modelo.
- Uso do asset após retorno × `Unload` concorrente continua contrato XNA; não resolvido (nem devia).
- Riscos de deadlock: nenhum caminho detectado; logging ocorre sob o lock (pode atrasar, não travar).

## 6. Validade do probe

O teste `Probe_FirstServeThenCacheHitThenUnloadThenRebuild`:

- usa `ReplacementSession`, a mesma classe chamada por `PatchedContentManager.Load/Unload`;
- verifica `ReferenceEquals` na primeira e segunda carga (hit sem `Unload`);
- confirma que a factory não é chamada no hit;
- executa `Unload`, verifica cache/ownership zerados e descarte único;
- reconstrói após `Unload` e verifica `NotSame` com a referência anterior;
- verifica ownership da nova referência e descarte no segundo `Unload`.

Limite honesto: não exercita `PatchedContentManager` (XNA), `Texture2D.FromStream` nem
`base.Unload()`. O relatório 016 declara isso. Portanto, “cache hit comprovado por teste” vale para a
lógica de sessão; a integração XNA continua pendente de runtime.

## 7. Riscos de impacto no runtime

- **Logs**: 4 linhas por `Unload` × até 46 chamadas = ~184 linhas extras por sessão; aceitável, mas
  deve ser observado. `Load` loga por asset/ciclo, não por frame.
- **Timing**: logging ocorre dentro do lock; `AsherLog` faz IO no runtime. Pode adicionar latência
  pequena em `Load`/`Unload`; não medido.
- **Exceções**: instrumentação não adiciona catches genéricos; callbacks de log podem lançar (R4).
- **Vazamento**: conjuntos por sessão são limitados por assets do ciclo e limpos no `Unload`;
  `Game.Content` nunca descarrega, mas tem ~18 assets.
- **Remoção**: os logs são chamadas normais; podem ser removidos sem alterar cache/ownership.

## 8. Regressões

- Testes: 101 aprovados (94 anteriores + 7), 0 falhas.
- Build net472/x86: 0 erros, 14 avisos `CS8632`.
- 13 wrappers e `Game.Content` intactos; `ContentPatcherPatch` não alterado nesta fase.
- Manifesto e PNG não alterados (hashes conferidos).
- Nenhuma dependência nova.

## 9. Correções obrigatórias

Nenhuma correção de código é obrigatória antes do runtime. Condições para a Fase 16:

1. Autorizar a instrumentação como **temporária** e remover/condicionar após a validação (R1).
2. Aceitar que o probe comprova a sessão, não o XNA; validação real continua necessária (R2).
3. Ao final do runtime, restaurar a DLL anterior (`94578267…baa19`) e registrar hashes.
4. Observar F8 (conflito de tipo) e volume de logs; não provocar conflito deliberadamente.
5. Registrar R3/R4 como limitações conhecidas de diagnóstico (não bloqueiam).

## 10. Limitações conhecidas

- XNA/`Texture2D`/`base.Unload` não exercitados.
- `Game.Content` sem descarte determinístico no XNA.
- Hash de referência não é identidade global.
- Sem teste de falha de `Clear`/`base.Unload`.
- Revisão feita pelo mesmo agente que implementou; recomenda-se revisão humana/Lyra antes do runtime.

## 11. Decisão final

**GO WITH CONDITIONS** — instrumentação e probe aprovados para preparar o runtime, com as condições
da seção 9. Nenhum defeito bloqueante.

## 12. Condições para autorizar a Fase 16

- Autorização explícita do usuário para instalar `6bb860b1…f505` com backup da DLL atual.
- Steam autenticado, jogo/gerenciador fechados.
- Executar o protocolo P1–P6 do relatório 015, com captura de logs e screenshot.
- Restaurar a DLL antiga ao final e verificar hashes.
- Remover/gate da instrumentação após a validação, em fase própria.

Nenhuma atividade de runtime foi iniciada nesta revisão.
