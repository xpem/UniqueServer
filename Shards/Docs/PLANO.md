# Ancestral Shards — Plano do MVP (módulo `Shards`)

Jogo idle web de mineração (quartzo como moeda básica; gemas como Rubi, Safira e Esmeralda nas próximas etapas). Este documento consolida as decisões de planejamento do backend e serve de contexto para a implementação.

**Decisão de arquitetura:** o jogo entra como **novo módulo dentro do UniqueServer** (não é um projeto de backend separado), seguindo o padrão do `Financial`. Reaproveita JWT/`uid`, `BaseController`, `BaseModels`, rate limiter, CORS, Serilog, Scalar/OpenAPI, Postgres e o deploy atual. Para facilitar uma separação futura: `DbContext` e connection string próprios, **sem FK para tabelas de outros módulos**, e vínculo com o usuário apenas por `UserId` (int, claim `uid`).

> **Refactor dos recursos (2026-10):** Bronze, Prata e Ouro foram substituídos por um único **Quartzo**, a moeda básica do jogo.
> Metais não fazem parte do caminho "quartzo (moeda) -> gemas brutas -> lapidação". Números mantidos no mesmo ritmo:
> 200 Quartzo para a Mina 2 (antes a Prata, no 15%, limitava a compra a ~200 minérios) e 25 Quartzo de recompensa na Missão 2.
> **Visão de longo prazo (fora do MVP):** quartzo compra minas e desbloqueia gemas brutas; a Oficina de Lapidação (bruto -> polido -> facetado)
> custa quartzo e tempo; gemas polidas terão elemento e ataque. O inventário vai precisar de um estágio por item (ex.: Rubi polido) e
> existirá venda de minérios. Nada disso está implementado.

---

## 1. Convenções do projeto

- Pasta e projeto: `Shards/Shards.csproj`, namespace `Shards`, `ShardsDbctx`, connection string `ShardsConn`. Testes em `ShardsTests`.
- Subpastas: `Model/DTO`, `Model/Req`, `Model/Res`, `Repo`, `Service`, `Migrations` (como no Financial).
- Entidades com sufixo `DTO` e `[Table]`, `int Id` identity, datas `DateTime` em UTC.
- Services nomeados pela entidade: `PlayerService`, `MineService`, `InventoryItemService`, `PlayerSkillService`, `PlayerMissionService`. Atenção: já existe o namespace `Inventory.Service`, cuidado nos `using`.
- Migrations são **manuais** (não há `Migrate()` no `Program.cs`): `Add-Migration ... -Context ShardsDbctx` / `update-database -Context ShardsDbctx`.
- Erros usam objeto `{ code, message }` com enum próprio do Shards (não alterar o `ErrorCode` compartilhado do `BaseModels`).

---

## 2. Entidades

Todas com `int Id` identity e token de concorrência `xmin` (Postgres) nas entidades mutáveis.

**`PlayerDTO`** (1 por usuário, criado no primeiro acesso)
- `UserId` (único), `CreatedAt`, `UpdatedAt`
- `Level`, `Experience`, `SkillPoints`
- `Energy`, `MaxEnergy`, `LastEnergyUpdateUtc`

**`PlayerSkillDTO`** (extensível)
- `PlayerId`, `SkillType`, `Level`; único em (`PlayerId`, `SkillType`)
- Linha criada ao investir o primeiro ponto. Nível máximo e efeito por nível em configuração.

**`MineDTO`**
- `PlayerId`, `MineNumber` (único junto com `PlayerId`)
- `CartCapacity` (100), `LastCartCollectionUtc`, `OresPerMinute` (0.33, **auto-mineração já ativa**)
- A Mina 1 é criada junto com o `Player`.

**`InventoryItemDTO`**
- `PlayerId`, `OreType`, `Quantity`; único em (`PlayerId`, `OreType`)

**`PlayerMissionDTO`**
- `PlayerId`, `MissionType` (único junto com `PlayerId`), `Status` (Active/Completed/Claimed)
- `Progress`, `CompletedAt`, `ClaimedAt`

**Enums:** `OreType` (Quartz=1, Ruby=4, Sapphire=5, Emerald=6; os valores 2 e 3 ficam sem uso para não alterar dados já gravados), `SkillType` (`DoubleDrop`), `MissionType` (`FirstPickaxe`, `Specialization`, `OperationalExpansion`), `MissionStatus`.

### Fora do MVP
Upgrade de vagonete e de auto-mineração (campos existem, mecanismo não), minas além da 2, outras skills, títulos/conquistas, catálogo de minérios em banco.

---

## 3. Regras e balanceamento

### Configuração (`GameBalanceOptions`, seção `Shards:Balance` em `appsettings`)
- Energia: máximo 100, custo 1 por mineração, 216 s por ponto (100 em 6 h).
- Produções (tipo de produção da mina): Quartz 100% (+1 XP); gemas Sapphire, Ruby e Emerald com 90% da gema (+3 XP) e 10% de quartzo (+1 XP). Toda mina nasce em Quartz.
- Vagonete: a capacidade sobe por mina com a skill `CartCapacity` (teto, nível 0 a 5) e quartzo (nível 1 = 150 por 300; 2 = 220 por 800; 3 = 320 por 2.000; 4 = 450 por 5.000; 5 = 600 por 12.000).
- Minas: o jogador começa com 1; a skill `MineSlots` libera espaços (1 + nível, até 5 minas, nível máximo 4). Cada mina nova também custa quartzo: Mina 2 = 200, 3 = 600, 4 = 1.800, 5 = 5.000. Trocar a produção de uma mina: Sapphire 500, Ruby 1200, Emerald 3000 de Quartzo (por mina, a cada mudança; voltar ao Quartz é de graça). Vagonete 100, 0.33 min/min na Mina 1.
- Skill `DoubleDrop`: +15% de chance por nível, com nível máximo configurável. Vale só na mineração ativa.

### Curva de XP
XP acumulado para o nível N = `15 × N × (N+1) / 2` (15, 45, 90, 150, 225...). Cada nível ganho dá 1 ponto de habilidade. Uma ação pode subir mais de um nível.

### Missões (definição no código, progresso no banco)
Catálogo estático `MissionCatalog` (nome, meta, recompensa, ordem). Missão nova = item no catálogo, sem migration.

| Missão | Objetivo | Conclui quando | Recompensa |
|---|---|---|---|
| 1 `FirstPickaxe` "Primeira Picaretagem" | Gastar 10 de energia minerando (desde a seção 38, no veio de outra mina ou na abandonada) | `Progress` chega a 10 | +15 XP |
| 2 `Specialization` "Especialização" | Alocar o 1º ponto de habilidade | Primeira distribuição de skill | 25 Quartzo |
| 3 `OperationalExpansion` "Expansão Operacional" | Desbloquear a 2ª mina (200 Quartzo) | Compra da Mina 2 | Título/conquista (futuro) |

- A Missão 1 nasce ativa com o `Player`. A seguinte é criada como `Active` ao resgatar a anterior.
- **Claim manual:** o objetivo marca `Completed`; um endpoint de claim paga e marca `Claimed`. Idempotente (o status só passa de `Completed` a `Claimed` uma vez).

### Comportamentos
- **Energia:** ao regenerar N pontos, avançar `LastEnergyUpdateUtc` em `N × 216 s`, sem perder o resto parcial. Com energia cheia, o timestamp é só reajustado para agora.
- **Vagonete:** `min(CartCapacity, minutos × OresPerMinute)` arredondado para baixo; cheio, a auto-mineração pausa (tempo extra se perde). Na coleta, a tabela de drop é sorteada para cada minério pendente. O `DoubleDrop` não se aplica à coleta.
- **Primeiro acesso:** `Player` + Mina 1 + Missão 1 em uma transação; tratar a corrida de duas requisições simultâneas via índice único em `UserId`, capturando a violação e relendo.
- **Concorrência:** `xmin` nas entidades mutáveis e retry curto (2 a 3 tentativas) em `DbUpdateConcurrencyException`, depois `409`. Testes específicos de concorrência ficam **fora do MVP**.
- **Tempo:** todo cálculo usa `TimeProvider` injetado, para testes determinísticos. `Random` injetável para o sorteio.

---

## 4. API

Controller `ShardsController`: `[Route("[Controller]")]`, `[ApiController]`, `[Authorize]`, herdando `BaseController` (usa `Uid`; nenhuma rota recebe `playerId`). Em produção o prefixo `/api` vem do `UsePathBase`. Minas são endereçadas por `mineNumber`, não por Id. Todos os instantes em UTC e as respostas trazem `serverTimeUtc`.

| # | Método e rota | Descrição |
|---|---|---|
| 1 | `GET /shards/state` | Estado completo; cria o jogador no primeiro acesso |
| 2 | `POST /shards/mines/{mineNumber}/mine` | Mineração ativa, com `times` |
| 3 | `POST /shards/mines/{mineNumber}/collect-cart` | Esvazia o vagonete |
| 4 | `POST /shards/skills/distribute` | Gasta 1 ponto numa skill |
| 5 | `POST /shards/mines/unlock` | Compra a próxima mina (`MineNumber` máximo + 1) |
| 6 | `POST /shards/missions/{missionType}/claim` | Resgata a recompensa |

### 1. `GET /shards/state`
Recalcula e persiste a energia. Resposta `ShardsStateRes`:
- `serverTimeUtc`
- `player`: `level`, `experience`, `experienceToNextLevel`, `skillPoints`, `energy`, `maxEnergy`, `nextEnergyAtUtc` (nulo se cheia)
- `skills`: `{ type, level, maxLevel }[]`
- `inventory`: `{ oreType, quantity }[]`
- `mines`: `{ mineNumber, cartCapacity, cartAmount, cartFullAtUtc, oresPerMinute }[]`
- `missions`: `{ type, status, progress, goal }[]` (ativas ou concluídas não resgatadas)
- `nextMine`: `{ mineNumber, cost: [{ oreType, quantity }], canAfford }` (nulo se não houver)

### 2. `POST /shards/mines/{mineNumber}/mine`
> Rota antiga: sai quando o front passar a usar os veios (seção 38).

Body opcional `{ "times": N }` (padrão 1, máximo 100, validado no servidor).
1. Cada mineração ocupa 1 espaço do vagonete (espaço livre = `cartCapacity − cartAmount`; a produção automática e a ativa dividem o teto). `times` maior que o espaço → `CartFull` (400), sem gastar energia nem gravar nada.
2. Regenera energia; exige energia para N, senão `NotEnoughEnergy`.
3. Debita N e ajusta o timestamp.
4. Sorteia N drops; com `DoubleDrop`, chance (nível × 15%) de 2 minérios pelo custo de 1. O extra do drop em dobro não ocupa espaço (o vagonete pode passar da capacidade, para não perder minério já sorteado).
5. Os drops vão para o **vagonete** (`Mine.StoredOres`, por tipo), não para o inventário.
6. Soma XP e sobe nível(is). Incrementa a Missão 1 em N e a diária `Energy`, tudo na mesma transação. Minério obtido (diárias `Quartz`/`Gems`, missão `Collector`) só conta na coleta.

Resposta `MineRes`: `drops` (`{ oreType, quantity }[]`), `doubleDrops` (quantidade), `xpGained`, `levelUp`, `player`, `cart` (`MineState` do vagonete depois da mineração, `cartAmount` já com os drops), `missions` e `dailyMissions` (os que mudaram). O inventário não muda e não vem na resposta.

### 3. `POST /shards/mines/{mineNumber}/collect-cart`
`cartAmount` = minério guardado da mineração ativa + produção automática; se for 0, `CartEmpty`. A produção automática só cresce até `capacidade − guardado`. Entrega ao inventário o guardado (por tipo, sem sortear de novo) e o automático (sorteado com a produção da mina), zera os dois e define `LastCartCollectionUtc = agora`. `production` e `upgrade-cart` esvaziam o vagonete do mesmo jeito. Resposta `CollectCartRes`: `collected`, `total` (soma das duas partes), `cart`, `inventory`.

### 4. `POST /shards/skills/distribute`
Body `{ "skillType": "DoubleDrop" }`. Exige `SkillPoints ≥ 1` e nível abaixo do máximo. Debita 1 ponto, cria ou incrementa `PlayerSkill`, conclui a Missão 2 se ativa. Resposta: `skills`, `skillPoints`, `missions` (os que mudaram).

### 5. `POST /shards/mines/unlock`
Valida que há próxima mina configurada e que o inventário cobre o custo. Debita, cria a `Mine` com os padrões, conclui a Missão 3 se ativa. Resposta: `mine`, `inventory`, `missions` (os que mudaram).

### 6. `POST /shards/missions/{missionType}/claim`
Exige `Completed` (senão `MissionNotCompleted`). Aplica a recompensa (XP e/ou minérios), marca `Claimed` e cria a próxima missão como `Active`. Resposta: `rewards` (`{ xp, ores[] }`), `levelUp`, `player`, `inventory`, `missions` (resgatada e nova).

### Erros
Objeto `{ "code": "...", "message": "..." }` em `BadRequest`; conflito de concorrência retorna `409` com `ConcurrencyConflict`.
Códigos: `PlayerNotFound`, `MineNotFound`, `NotEnoughEnergy`, `CartEmpty`, `NoSkillPoints`, `SkillMaxLevel`, `InvalidSkill`, `NotEnoughResources`, `NoMoreMines`, `MissionNotCompleted`, `MissionNotFound`, `InvalidTimes`, `ConcurrencyConflict`.

### Rate limit
A política `fixed` atual (8 req / 12 s, fila de 4) é estreita para o jogo. Criar uma política **`shards`** dedicada (proposta: 30 requisições a cada 10 s por usuário), aplicada só ao `ShardsController`. O `MapControllers().RequireRateLimiting("fixed")` global precisa ser ajustado para não sobrepor a política do Shards.

---

## 5. Plano de implementação

### Fase 0 — Esqueleto  ✅ concluída (branch `shards-mvp`)
- Criar `Shards/Shards.csproj` (net10.0, mesmos pacotes EF/Npgsql do Financial), adicionar à `UniqueServer.sln` numa solution folder `Shards` e referenciar no `UniqueServer.csproj`.
- `ConnectionStrings:ShardsConn` em `appsettings.Development.json` (ignorado pelo git). O `appsettings.json` não guarda connection strings (produção usa configuração do servidor), então **a produção precisa ganhar `ShardsConn` antes do deploy**, senão a API não sobe (`GetConfigValue` lança exceção).
- Registrar em `BuilderServicesCollection`: `AddDbContextFactory<ShardsDbctx>` (com `EnableRetryOnFailure`), repos e services num bloco `shards`.
- Criar `ShardsTests/ShardsTests.csproj` (xUnit, padrão dos outros testes).
- **Pronto quando:** a solução compila e a API sobe com o novo `DbContext` registrado.

### Fase 1 — Modelo e banco  ✅ código e migration prontos (falta aplicar no banco de desenvolvimento)
- DTOs e enums da seção 2; `ShardsDbctx` com `UseIdentityByDefaultColumns`, índices únicos, FKs por `PlayerId` e `xmin`.
- Migration `Init` e aplicação no banco de desenvolvimento.
- **Pronto quando:** schema criado e índices únicos presentes na migration.

### Fase 2 — Configuração e regras puras  ✅ concluída (30 testes passando)
- `GameBalanceOptions` via `IOptions`, `MissionCatalog` estático e serviço de regras puras (sem banco): regeneração de energia, nível e XP, minério pendente do vagonete, sorteio de drop. `TimeProvider` e `Random` injetáveis.
- **Pronto quando:** testes unitários cobrem regeneração (resto parcial, energia cheia, múltiplos pontos), curva de XP (15/45/90/150/225) e limite do vagonete.

### Fase 3 — Erros, DTOs e controller base  ✅ concluída (47 testes passando)
Decisões da implementação (valem para as fases seguintes):
- Entradas que podem vir inválidas chegam como **texto** e são convertidas no service com `ShardsErrors.ParseSkillType` / `ParseMissionType` (`skillType` no body, `missionType` na rota). Assim o erro sai em `{ code, message }` e não no ProblemDetails automático do ASP.NET. Os controllers das próximas fases devem receber `string missionType` na rota.
- Enums do Shards serializam como **nome** (`[JsonConverter(JsonStringEnumConverter)]`), sem mexer na configuração JSON global.
- `MineReq.Times` tem padrão 1; o limite vem de `Energy.MaxMinesPerRequest` (100) no appsettings. O endpoint `mine` deve usar `[FromBody(EmptyBodyBehavior = EmptyBodyBehavior.Allow)]`, já que o body é opcional.
- `ShardsController.RunAsync` traduz `ShardsException` (400, ou 409 para `ConcurrencyConflict`). Os endpoints reais entram nas Fases 4 a 6.
- **Rate limit:** a política `fixed` é um balde único para toda a API. A política `shards` é por jogador (claim `uid`, fallback por IP), 30 req / 10 s. Para ler a claim, `UseRateLimiter()` foi movido para depois de `UseAuthorization()` em `Program.cs`, e o `fixed` global passou a ser aplicado só aos controllers sem política própria. Verificado num host isolado: Shards 30 aceitas e 10 barradas em 40 chamadas; os demais controllers continuam em 8.
- `ShardsErrorCode`, `ShardsErrorRes`, `ShardsException`, helper de tradução no controller (400 e 409) e todos os DTOs de Req/Res.
- Política de rate limit `shards`.

### Fase 4 — `GET /shards/state`  ✅ código e testes prontos (63 testes); falta validar contra o Postgres real
Decisões da implementação:
- Os services do Shards usam o `IDbContextFactory<ShardsDbctx>` direto (não há repositório por entidade como nos outros módulos): cada comando grava várias entidades no mesmo `SaveChanges`. Um `DbContext` novo por tentativa.
- `ConcurrencyRetry.RunAsync` envolve cada comando (3 tentativas; depois `ConcurrencyConflict`/409). As Fases 5 e 6 devem usá-lo.
- `ShardsMapper` converte entidades em Res e é reutilizado pelos demais endpoints. Skills sempre listam todas (nível 0 se não possui); o inventário omite quantidade 0; missões `Claimed` ficam ocultas.
- `GET /state` só grava quando a energia mudou; com a energia cheia não há escrita.
- Criação do jogador: `Player` + Mina 1 + Missão 1 numa transação (com `CreateExecutionStrategy`, por causa do `EnableRetryOnFailure`). Em corrida, o índice único em `UserId` faz o perdedor reler o jogador criado.
- Testes usam EF InMemory, que não impõe índices únicos nem `xmin`: a corrida do primeiro acesso e a concorrência real só se confirmam no Postgres.
- `PlayerService`: buscar ou criar `Player` + Mina 1 + Missão 1 em transação, tratando a corrida do primeiro acesso; regenerar e persistir energia; montar `ShardsStateRes`.
- **Pronto quando:** o primeiro `GET` cria o jogador e o segundo devolve o mesmo, sem duplicar.

### Fase 5 — Mineração e vagonete  ✅ código e testes prontos (93 testes); falta validar contra o Postgres real
Decisões da implementação:
- `MineService` tem `MineAsync` (`times` 1 a `MaxMinesPerRequest`, validado antes de abrir o banco) e `CollectCartAsync`. Ambos rodam dentro de `ConcurrencyRetry`.
- Mineração: debita `times × CostPerMine` de energia (regenerando antes e preservando o resto parcial), sorteia 1 drop por mineração, o `DoubleDrop` soma 1 minério extra (o XP é o do drop, uma vez por mineração), sobe de nível (1 ponto de habilidade por nível) e avança a Missão 1 pela energia gasta, tudo no mesmo `SaveChanges`. Sem energia suficiente nada é gravado (`NotEnoughEnergy`).
- Coleta do vagonete: sorteia a tabela de drop para cada minério pendente, sem XP e sem drop duplo; o relógio do vagonete volta para agora, então a fração de minério pendente se perde. Vagonete vazio dá `CartEmpty`.
- Helpers reutilizáveis nas Fases 6: `MissionTracker.Advance` (progresso/conclusão), `InventoryItemService` (`Add`, `CanAfford`, `Remove`) e `ShardsQueries` (jogador, mina, inventário, missões e skill rastreados).
- `ConcurrencyRetry` agora também repete a violação de índice único do Postgres (23505): dois minérios do mesmo tipo novos ao mesmo tempo criariam duas linhas de inventário.
- Endpoint `mine`: body opcional (`EmptyBodyBehavior.Allow`), verificado num host isolado: sem body, `{}` e `{"times":7}` funcionam. `{"times":"abc"}` cai no ProblemDetails automático do ASP.NET (400), fora do formato `{ code, message }`; é entrada malformada, não regra de negócio.
- `mine` com `times`, subida de nível múltipla e progresso da Missão 1; `collect-cart`; helper de retry de concorrência.
- **Pronto quando:** `times = 100` gasta 100 de energia numa só transação e a coleta zera o vagonete.

### Fase 6 — Skills, missões e Mina 2  ✅ código e testes prontos (124 testes); falta validar contra o Postgres real
Decisões da implementação:
- Novo código de erro `MissionAlreadyClaimed` (400) para o resgate repetido, em vez de reaproveitar `MissionNotCompleted`, que dava uma mensagem enganosa. Total: 14 códigos.
- `skills/distribute`: o nível máximo é checado antes dos pontos (`SkillMaxLevel` antes de `NoSkillPoints`). Conclui a Missão 2 se ela estiver ativa.
- `missions/{missionType}/claim`: paga XP (pode subir de nível e dar ponto de habilidade) e minérios, marca `Claimed` e cria a próxima da cadeia. Duas requisições simultâneas pagam uma só vez (token `xmin` da missão + `ConcurrencyRetry`).
- **Missão já cumprida antes de liberada:** a missão seguinte só nasce no resgate da anterior. Se o jogador já fez o que ela pede (gastou o ponto de habilidade, ou comprou a Mina 2), ela nasce **concluída** (`MissionTracker.CompleteIfAlreadySatisfied`), em vez de exigir repetir a ação. O PDF não cobre esse caso: mineração pode dar nível 1 antes de a Missão 1 ser resgatada.
- `mines/unlock`: compra a próxima mina configurada (maior `MineNumber` do jogador + 1); `NotEnoughResources` não altera nada; `NoMoreMines` se não houver. A mina nova começa com o vagonete vazio e conclui a Missão 3 se ativa.
- Body de `skills/distribute` e `skillType`/`missionType` são texto, validados no service (`InvalidSkill`/`MissionNotFound`).
- Teste de ponta a ponta do onboarding (primeiro acesso, Missões 1 a 3, compra da Mina 2).
- `skills/distribute` e Missão 2; `missions/claim` (idempotente, ativa a seguinte); `mines/unlock` e Missão 3.
- **Pronto quando:** o onboarding (Missões 1 a 3) funciona de ponta a ponta e um claim repetido não paga duas vezes.

### Fase 7 — Testes e revisão  ✅ concluída (151 testes; revisão `/code-review` high feita e corrigida)
Resultado da revisão (10 achados): 7 corrigidos, 3 mantidos de propósito.
- Corrigidos: `Enum.TryParse` aceitava lista com vírgula (agora só letras); rate limiter agora fica entre `UseAuthentication` e `UseAuthorization` (lê a claim `uid` e os 401/403 continuam limitados, verificado com 40 requisições sem token); `PlayerService` só trata violação de unicidade e preserva a causa; `GameBalanceOptionsValidator` + `ValidateOnStart` (a API não sobe com balanceamento inválido, verificado); `MissionTracker.AdvanceChanged` elimina o boilerplate; contas de XP em `long` (sem laço infinito/overflow); migration vazia removida.
- Mantidos: (1) `ShardsConn` ausente derruba a API inteira, igual aos outros módulos (fail-fast): **é item obrigatório do checklist de deploy**; (2) 5 a 6 consultas por mineração: otimizar só se a medição pedir; (3) testes de concorrência no Postgres ficam fora do MVP.
- OpenAPI: as rotas declaram `ProducesResponseType` (sucesso, `ShardsErrorRes` 400/409), então o Scalar mostra os modelos.

**Checklist antes de colocar em produção**
1. Criar o banco `Shards` e aplicar a migration `Init` (`update-database -Context ShardsDbctx`); conferir `__EFMigrationsHistory` (não deve haver entradas de migrations que não existem mais, como `20261006205114_Init` e `20261006210459_202610061`).
2. Configurar `ConnectionStrings:ShardsConn` no servidor.
3. Testar login e um endpoint de outro módulo (a ordem do rate limiter mudou para toda a API).
4. Validar os 6 endpoints contra o Postgres real, incluindo duas requisições simultâneas.

Fase 7 original:
- Testes de serviço com `DbContext` em memória: onboarding completo, regeneração com resto, vagonete cheio, claim repetido, recursos insuficientes, nível máximo da skill, `times` fora do limite.
- Testes de concorrência fora do MVP (decisão registrada).
- Revisão com `/code-review` e conferência do Scalar/OpenAPI.

---

## 6. Riscos e pontos de atenção
1. Corrida no primeiro acesso: resolvida por índice único em `UserId` e releitura (Fase 4).
2. Lote `times`: limitar a 100 e validar no servidor.
3. Sem testes de concorrência no MVP: o `xmin` e o retry são implementados, mas a garantia não é validada automaticamente. Reavaliar antes de abrir o jogo ao público.
4. A política de rate limit global (`MapControllers().RequireRateLimiting("fixed")`) precisa conviver com a política `shards`.
5. Balanceamento (drops, XP, custos) em `appsettings`, ajustável sem recompilar.

---

## 7. Evolução 1 — Tipo de produção da mina  ✅ pronta (183 testes)

Decisão de design: cada mina tem um **tipo de produção**. O jogador paga quartzo para mudá-lo e a mina passa a produzir a gema escolhida, com um pouco de quartzo.

- **Modelo:** `MineDTO.ProductionType` (`OreType`, padrão `Quartz`). Migration `AddMineProduction` (`ALTER TABLE "Mine" ADD "ProductionType" integer NOT NULL DEFAULT 1`): as minas existentes continuam em Quartzo. **Aplicar com `update-database -Context ShardsDbctx`.**
- **Configuração:** a tabela de drop saiu de `Mines[].Drops` e virou `Productions[]` (`Focus`, `SwitchCost`, `Drops`). `Mines[]` guarda só capacidade, taxa e custo de desbloqueio. O validador exige a produção Quartz, sem repetidas, e que os drops incluam o próprio minério.
- **Regras:**
  - O custo é **por mina e a cada mudança** (Safira → Rubi paga o Rubi). Não existe desbloqueio global.
  - Mudar para **Quartz é de graça** (evita travar quem ficou sem quartzo).
  - A troca **esvazia o vagonete antes, com a produção antiga**: o tempo acumulado foi trabalhado nela. O que sai do vagonete já conta para pagar a troca. Sem recursos suficientes, nada é gravado, nem a coleta.
  - Mina 1 e Mina 2 podem mudar. Mesma produção: `SameProduction`; tipo inexistente: `InvalidProduction`.
  - A mineração ativa e o vagonete passam a sortear a tabela da produção da mina. O `DoubleDrop` vale também para gemas.
- **API:** `POST /Shards/mines/{n}/production` com `{ "focus": "Sapphire" }`. O `state` mostra `mines[].production` e `productions[]` (custo, probabilidades normalizadas e `canAfford`).
- **Missão 4 "Primeira Gema":** conclui ao pôr uma mina em gema (voltar ao quartzo não conta); recompensa de 50 XP. Nasce quando a Missão 3 é resgatada, ou já concluída se o jogador já tiver uma mina em gema.
- **Missões novas do catálogo chegam a quem já resgatou a anterior:** o `GET /state` cria as missões que faltam na cadeia (só grava quando falta alguma). Isso vale para jogadores que já tinham resgatado a Missão 3 antes da Missão 4 existir.
- **Fora do escopo (próximas etapas):** venda/mercado de gemas por quartzo, Oficina de Lapidação (estágio por item), combate.

---

## 8. Evolução 2 — Skill de espaços de mina (`MineSlots`)  ✅ pronta (196 testes)

O número de minas que o jogador pode ter virou uma **skill**: começa com 1 mina e cada ponto de habilidade em `MineSlots` libera mais um espaço, até **5 minas** (nível máximo 4, base de 1 espaço).

- **Dois requisitos para comprar uma mina:** espaço livre (skill) **e** quartzo (`UnlockCost` da mina). Sem espaço, `POST /mines/unlock` devolve `MineSlotsFull` **antes de cobrar**. A ordem das verificações é: próxima mina configurada (`NoMoreMines`), espaço (`MineSlotsFull`), recursos (`NotEnoughResources`).
- **Configuração:** `Shards:Balance:MineSlots` (`BaseSlots` 1, `MaxLevel` 4) e as Minas 3, 4 e 5 em `Mines[]` (custos 600 / 1.800 / 5.000 de quartzo, mesma capacidade e taxa da Mina 1). O validador exige `BaseSlots >= 1` e `MaxLevel >= 0`.
- **API:** `SkillType.MineSlots` (o `distribute` já era genérico); o `state` ganhou `mineSlots { used, total }` e `nextMine.hasSlot`; erro novo `MineSlotsFull`. Sem mudança de banco (as skills são linhas por jogador).
- **Contas antigas:** quem já tem mais minas que espaços **mantém todas**; o total exibido é o maior entre os espaços da skill e as minas que o jogador já tem, e só novas compras ficam bloqueadas.
- **Missões:** a Missão 2 continua concluindo com o primeiro ponto em **qualquer** skill; a descrição da Missão 3 avisa que a compra exige um ponto em `MineSlots`. Um jogador que gaste o primeiro ponto em `DoubleDrop` só compra a Mina 2 no próximo nível (45 XP de experiência acumulada).
- **Disputa de pontos:** `DoubleDrop` (até 5 níveis) contra `MineSlots` (até 4 níveis): o jogador escolhe onde investir.

---

## 9. Evolução 3 — Ampliar o vagonete (skill `CartCapacity` + upgrade por mina)  ✅ pronta (215 testes)

Mais capacidade no vagonete aumenta o tempo que a mina trabalha sozinha (hoje 100 minérios ≈ 5 h; no nível 5, 600 ≈ 30 h) e dá mais sentido aos níveis do jogador.

- **Mesmo desenho do desbloqueio de minas:** a **skill dá a permissão** e o **quartzo paga**. `CartCapacity` (nível 0 a 5) é o **teto**: com a skill no nível N, **cada** mina pode ser ampliada até o nível N (não é um total a distribuir entre as minas). Cada melhoria custa quartzo, **por mina**.
- **Tabela (configuração `Shards:Balance:CartUpgrades`):** nível 1 = 150 (300), 2 = 220 (800), 3 = 320 (2.000), 4 = 450 (5.000), 5 = 600 (6.000) [capacidade (custo)]. O nível máximo da skill é o maior nível configurado. O validador exige níveis de 1 a N sem buracos, capacidade crescente e custos positivos.
- **Modelo:** `MineDTO.CartLevel` (padrão 0). Migration `AddMineCartLevel` (`ALTER TABLE "Mine" ADD "CartLevel" integer NOT NULL DEFAULT 0`): as minas atuais ficam no nível 0 com a capacidade que já têm. A melhoria grava a nova capacidade em `CartCapacity`.
- **API:** `POST /Shards/mines/{n}/upgrade-cart`. O `state` ganhou `mines[].cartLevel` e `cartUpgrades[]` (por mina: nível e a próxima melhoria com capacidade, custo, `canAfford` e `skillAllows`; `next` é nulo no nível máximo). `SkillType.CartCapacity`. Erros novos: `CartUpgradeLocked` (a skill ainda não permite o nível) e `CartMaxLevel`.
- **Ordem das verificações:** nível máximo → skill → recursos. Sem permissão, nem chega a cobrar.
- **O vagonete é esvaziado antes de ampliar** (como na troca de produção): sem isso, a capacidade nova contaria retroativamente o tempo em que o vagonete já estava cheio e a produção estava parada. O que sai do vagonete já conta para pagar; se faltar recurso, nada é gravado, nem a coleta.
- **Só capacidade.** Velocidade (`OresPerMinute`) fica para depois: a tabela de níveis foi pensada para aceitar uma segunda trilha.
- **Observação de balanceamento:** com as três skills (DoubleDrop 5 + MineSlots 4 + CartCapacity 5) são ~14 pontos, o nível 14 (1.575 de XP): os pontos acabam em poucos dias e o quartzo (≈100 mil para ampliar 5 minas ao máximo) passa a ser o freio de longo prazo. Mercado e outras fontes de quartzo entram nos próximos passos.

---

## 10. Evolução 4 — Estágio no inventário (`AddItemStage`)  ✅ pronta (223 testes)

Fundação da futura Oficina de Lapidação: o inventário passa a distinguir o **estágio** do item (bruto → polido → facetado). Nada da oficina, combate ou mercado foi implementado.

- **Decisões:**
  - O **quartzo continua um `OreType` no inventário** (moeda e minério ao mesmo tempo); separar a moeda numa coluna do jogador ficou de fora por ser um refactor grande (custos, migrations e testes) sem ganho imediato. Pode virar uma feat à parte.
  - Concorrência no padrão do módulo: `xmin` + `ConcurrencyRetry` (nada de SQL cru com `ON CONFLICT`). O índice único cobre a corrida de duas linhas novas.
  - `CartEmpty` já existia (código 4); nenhum código de erro novo, pois nenhum fluxo recebe estágio de entrada. `InvalidStage`/`ItemNotFound` entram só quando a oficina precisar.
- **Modelo:** enum `ItemStage` (`Raw = 0`, `Polished = 1`, `Faceted = 2`) e `InventoryItemDTO.Stage` (padrão `Raw`). O índice único passou de (`PlayerId`, `OreType`) para (`PlayerId`, `OreType`, `Stage`).
- **Migration `AddItemStage`:** `ADD "Stage" integer NOT NULL DEFAULT 0` + troca do índice único. As linhas existentes viram Raw sem migrar dados. **Aplicar com `update-database -Context ShardsDbctx`.**
  - **Rollback:** o `Down` recria o índice antigo; ele falha se já existirem linhas em estágios diferentes do mesmo minério. Antes de reverter depois que a oficina existir, é preciso consolidar ou apagar essas linhas.
  - A migration vazia `20261017201500_17102026` (criada antes, sem mudanças) continua na cadeia, é inofensiva.
- **Regra central:** todo custo e saldo do jogo olha **só o estágio Raw** (`InventoryItemService.Remove/CanAfford`, mapper). Sem isso, uma linha polida de quartzo pagaria uma mina.
- **API:** `GET /Shards/inventory` → `{ items: [{ oreType, stage, quantity }] }`, só quantidade > 0, ordenado por minério e estágio; jogador ainda inexistente recebe lista vazia (o jogador continua sendo criado só em `GET /state`). O `state.inventory` e as respostas de `mine`/`collect-cart` seguem inalterados (só o bruto): o front não quebra.
- **Mineração e vagonete** continuam gravando em Raw (`InventoryItemService.Add` com estágio padrão).
- **Pendente:** teste de concorrência contra Postgres real (já era pendência das fases anteriores).

---

## 11. Evolução 5 — Oficina de Lapidação (skill `Workshop`)  ✅ pronta (237 testes)

Transforma gema bruta em polida e polida em facetada, usando o estágio do inventário (Evolução 4). Só a lapidação: combate, mercado e venda continuam fora.

- **Decisões:** instantânea (sem fila de tempo), **determinística** (sem chance de falha), custo em **gemas do estágio anterior + quartzo bruto**, liberada pela skill nova `Workshop`.
- **Skill `Workshop`** (`SkillType` = 4, nível máximo = número de receitas, hoje 2): nível 1 libera Polished, nível 2 libera Faceted. Sem permissão, `WorkshopLocked` **antes de cobrar**. Compete por pontos com DoubleDrop (5), MineSlots (4) e CartCapacity (5): ~16 pontos no total.
- **Receitas (`Shards:Balance:Workshop`, ajustáveis sem recompilar):** `Polished` = 5 gemas brutas + 25 Quartz → 1 polida; `Faceted` = 3 polidas + 625 Quartz → 1 facetada (1 facetada = 15 brutas + 700 quartzo; o total não mudou ao baixar a polida, para manter a calibração dos depósitos). O validador exige níveis de 1 a N sem buracos, `Stage` de mesmo número do nível, `InputQuantity > 0` e custos positivos.
- **API:** `POST /Shards/workshop/craft` com `{ "gem": "Ruby", "stage": "Polished", "times": 1 }` (`times` 1 a 100, padrão 1). Resposta: `crafted`, `spent` (gemas + quartzo) e `inventory` completo (por estágio). Tudo numa transação, com `ConcurrencyRetry`.
- **Erros novos:** `InvalidGem` (20; inclui Quartz, que não tem estágios), `InvalidStage` (21; inclui Raw, que não se fabrica) e `WorkshopLocked` (22). Total: 22 códigos. Ordem: entradas inválidas → `InvalidTimes` → jogador → skill → recursos.
- **Regras mantidas:** o custo em quartzo sai só do estágio **Raw** (quartzo polido não paga nada); faltando gema **ou** quartzo, nada é gravado.
- **Sem migration:** a skill é uma linha por jogador e as receitas são configuração.
- **`GET /state`:** ganhou `workshop[]`, uma entrada por receita (`stage`, `level`, `inputQuantity`, `cost`, `skillAllows`) com `gems[]` (Ruby, Sapphire, Emerald): `available` (quantas do estágio consumido) e `canAfford` (gemas + quartzo de 1 lapidação; a skill é um campo à parte).
- **Fora do escopo:** elemento/ataque nas gemas polidas (combate), mercado e venda.

---

## 12. Evolução 6 — Missões das novas mecânicas (vagonete, oficina, gemas)  ✅ pronta (265 testes)

A cadeia de missões passou de 4 para **17**, cobrindo as skills `CartCapacity`, `Workshop`, `DoubleDrop`, `MineSlots`, a produção de gemas e a lapidação. O catálogo continua no código (`MissionCatalog`) e o progresso no banco: **sem migration**; quem já resgatou a `FirstGem` recebe a `CartTraining` no próximo `GET /state` (`CreateMissingNext`).

| # | Tipo | Objetivo | Conclui quando | Recompensa |
|---|---|---|---|---|
| 5 | `CartTraining` | Ponto de habilidade em Vagonete | skill `CartCapacity` > 0 (`distribute`) | 20 XP |
| 6 | `CartUpgrade` | Ampliar o vagonete de uma mina | mina com `CartLevel` > 0 (`upgrade-cart`) | 30 XP + 50 Quartz |
| 7 | `OpenWorkshop` | Ponto de habilidade em Oficina | skill `Workshop` > 0 (`distribute`) | 30 XP + 100 Quartz |
| 8 | `FirstPolish` | Polir uma gema | existe linha `Polished` ou `Faceted` (`craft`) | 50 XP + 600 Quartz |
| 9 | `FirstFacet` | Facetar uma gema | existe linha `Faceted` (`craft`) | 100 XP |
| 10 | `Diversification` | Duas minas em gemas **diferentes** | 2 produções de gema distintas (`production`) | 30 XP + 300 Quartz |
| 11 | `Collector` | Obter Rubi, Safira e Esmeralda (qualquer estágio) | linhas das 3 gemas no inventário (`collect-cart`, `production`) | 20 XP + 200 Quartz |
| 12 | `PolishBatch` | Polir 10 gemas | contagem (meta 10), soma o `times` de crafts `Polished` | 40 XP + 500 Quartz |
| 13 | `FullSet` | Uma gema facetada de cada tipo | linhas `Faceted` das 3 gemas (`craft`) | 60 XP + 500 Quartz |
| 14 | `FacetBatch` | Facetar 5 gemas | contagem (meta 5), soma o `times` de crafts `Faceted` | 80 XP + 1000 Quartz |
| 15 | `ThirdMine` | Ter 3 minas | `mines.Count >= 3` (`unlock`) | 30 XP + 300 Quartz |
| 16 | `FullCart` | Esvaziar um vagonete cheio | `collect-cart` com total = capacidade | 15 XP |
| 17 | `DoubleLuck` | `DoubleDrop` no nível 3 | skill `DoubleDrop` >= 3 (`distribute`) | 30 XP |

**Decisões:**
- **Condição x contagem.** As de condição leem o estado (`MissionTracker.IsSatisfied`) e valem também retroativamente (`CompleteIfAlreadySatisfied`): a missão nasce concluída se o jogador já fez a ação antes de ela ser liberada. As de contagem (`PolishBatch`, `FacetBatch`, `FullCart`) só avançam por ação e começam do zero quando liberadas.
- **Estágios pela existência da linha, não pela quantidade.** A linha do inventário nasce no primeiro item e não some; assim gastar (ou, no futuro, vender) o item não desfaz a missão. `Collector` e `FullSet` seguem a mesma regra.
- **Avaliação só do que a ação pode ter cumprido.** Cada serviço chama `MissionTracker.CompleteSatisfiedChanged` só com os tipos afetados e os fatos (`MissionFacts`: skills, minas, inventário) que eles leem; sem consultas extras desnecessárias. `collect-cart`, `upgrade-cart` e `craft` passaram a carregar as missões.
- **Respostas.** `CollectCartRes`, `UpgradeCartRes` e `CraftRes` ganharam `missions` (as que mudaram), como as demais.
- **Recompensas.** Só XP e **quartzo bruto** (nunca gema lapidada, para não pular a oficina). `FirstPolish` paga 600 de quartzo, o que fecha a conta até a primeira facetada (200 das 2 polidas restantes + 400). Total de XP das 13 novas: 440, ou cerca de 5 níveis (= 5 pontos de habilidade), o que cobre os 2 pontos que `CartTraining` e `OpenWorkshop` exigem.
- **Custo x recompensa.** `CartUpgrade` gasta 300 e paga 50: é um tutorial que gasta, de propósito.
- **Jogador sem pontos de habilidade** fica parado em `CartTraining`/`OpenWorkshop`/`DoubleLuck` até subir de nível (mesmo comportamento da `Specialization`).
- **Fora do escopo:** missões repetíveis (ex.: "lapide 10 gemas" a cada ciclo), para depois de observar o uso.

---

## 13. Evolução 7 — Missões diárias  ✅ pronta (296 testes)

Sistema à parte da cadeia do tutorial, para dar motivo de voltar todo dia: 3 tarefas básicas, um baú por completar todas e uma sequência (streak) de dias seguidos.

- **Liberação:** só depois de resgatar a Missão 1 (`FirstPickaxe`), para não competir com o início do tutorial. Antes disso `state.daily` é nulo.
- **Dia do jogo:** vira em `Shards:Balance:Daily:ResetHourUtc` (3 = meia-noite em Brasília), não à meia-noite UTC. Tudo usa o relógio do servidor (`TimeProvider`).
- **Criação preguiçosa, sem job:** o primeiro `GET /state` do dia cria as diárias (como o `CreateMissingNext`). Quem não entra, não gera linhas. A corrida de duas leituras simultâneas cai no índice único e o `ConcurrencyRetry` resolve.
- **Quais são sorteadas:** `Login` (sempre, já concluída ao criar) mais `MissionsPerDay - 1` do pool elegível. O sorteio é determinístico por (jogador, dia): o mesmo jogador vê as mesmas tarefas a cada leitura.
- **Pool (`DailyMissionCatalog`):**

| Tipo | Tarefa | Meta | Elegível se | Avança em | Recompensa |
|---|---|---|---|---|---|
| `Login` | Entrar no jogo | 1 | sempre | criação do dia | 5 XP + 20 Quartz |
| `Energy` | Gastar energia minerando | 50 | sempre | `mine` | 10 XP + 40 Quartz |
| `Cart` | Esvaziar um vagonete | 1 | sempre | `collect-cart` | 5 XP + 40 Quartz |
| `Quartz` | Obter quartzo | 100 | sempre | `collect-cart` (o minério minerado só entra no inventário na coleta) | 10 XP + 40 Quartz |
| `Gems` | Obter gemas brutas | 20 | tem mina em gema | `collect-cart` (idem) | 10 XP + 60 Quartz |
| `Polish` | Polir gemas | 2 | Workshop >= 1 | `craft` (por `times`) | 15 XP + 100 Quartz |
| `Facet` | Facetar uma gema | 1 | Workshop >= 2 | `craft` (por `times`) | 20 XP + 150 Quartz |

- **Baú do dia:** exige as diárias de hoje **todas resgatadas**. Paga `Chest` (10 XP + 100 Quartz) e atualiza a sequência.
- **Streak:** o baú do dia N do ciclo paga `100 + (N - 1) * 20` de quartzo; no 7o dia (fim do ciclo) o total é dobrado (440); depois recomeça. Resgatar o baú no dia seguinte ao último continua a sequência; faltar um dia zera (a sequência já aparece quebrada no `state`). Config em `Daily.Chest` e `Daily.Streak`, validada na subida da API.
- **Recompensas:** só XP e quartzo bruto, sem gema e sem ponto de habilidade direto (o XP pode subir de nível como em qualquer ação).
- **API:**
  - `GET /state` ganhou `daily` (`day`, `resetsAtUtc`, `missions[]`, `chest { claimed, canClaim, reward }`, `streak { days, cycleDays }`).
  - `POST /Shards/daily/{type}/claim` (ex.: `Energy`) e `POST /Shards/daily/chest/claim`; ambos devolvem `DailyClaimRes` (`rewards`, `levelUp`, `player`, `inventory`, `daily`).
  - `mine`, `collect-cart` e `craft` ganharam `dailyMissions` (as que mudaram), separado de `missions` (tutorial).
- **Erros novos (23 a 27):** `DailyNotFound` (não é uma das de hoje, tipo inválido, ou de ontem), `DailyNotCompleted`, `DailyAlreadyClaimed`, `ChestNotReady`, `ChestAlreadyClaimed`.
- **Banco:** migration `AddDailyMissions` (tabela `DailyMission`, única por `PlayerId + Day + DailyType`, e `Player.DailyStreak` / `LastChestDay`). **Aplicar com `update-database -Context ShardsDbctx`.** Rollback: o `Down` apaga a tabela e as colunas (a sequência e o histórico de diárias se perdem).
- **Limitações assumidas:**
  - Ação feita depois da virada do dia, **sem refazer o `GET /state`**, não avança nada (as diárias do novo dia ainda não existem): o front deve refazer o `state` ao passar de `resetsAtUtc`.
  - O que o vagonete entrega dentro de `production` e `upgrade-cart` não conta para as diárias.
  - Diárias de ontem não resgatadas se perdem na virada.

---

## 14. Evolução 8 — Catálogo de minérios, ametista e regras de combate  ✅ pronta (329 testes)

Fatia 1 das minas finitas com defesa (`PLANO-MINAS-FINITAS.md`): **só dados**, sem mudar nenhum comportamento do jogo.

- **Catálogo de minérios na configuração (`Shards:Balance:Ores`):** uma entrada por `OreType` com `Kind` (`Currency`, `Gem` ou `Exclusive`), `Element`, `Craftable` e `Attack` por estágio (`Polished`, `Faceted`). **Um minério novo é uma linha de configuração mais o valor no enum**, sem lista fixa no código.
  - A única lista fixa que existia (as 3 gemas de `Collector` e `FullSet` em `MissionTracker`) passou a vir do catálogo (`rules.GemOres`, minérios `Kind = Gem`), via `MissionFacts.Gems`. Com a lista ausente ou vazia, a missão nunca fica satisfeita.
  - A oficina deixou de listar `Enum.GetValues<OreType>()` sem o Quartz: lista `rules.CraftableOres` (os `Craftable`), na ordem do catálogo.
- **`OreType.Amethyst = 7`** (minério exclusivo dos depósitos). `Craftable: false` por enquanto: só passa a `true` quando for possível obtê-la (fatia 4), e é **uma linha de configuração**. A oficina recusa a ametista com `InvalidGem`.
- **Enums novos:** `OreKind` (`Currency`, `Gem`, `Exclusive`) e `Element` (`Neutral`, `Fire`, `Water`, `Wind`).
- **Combate (`Shards:Balance:Combat`):** `ElementCycle` = `[Fire, Wind, Water]` (cada elemento vence o seguinte; o último vence o primeiro), `Advantage` 1,5 e `Disadvantage` 0,75. `GameRules.ElementMultiplier(atacante, defensor)`; `AttackOf(minério, estágio)`; `ElementOf`.
- **Valores iniciais:** *(atualizado na Evolução 9)* Rubi = Fogo, Safira = Água, Esmeralda = Vento, Ametista = Vento (provisório); só o quartzo é neutro.
- **Validação na subida (`GameBalanceOptionsValidator`):** todo `OreType` precisa de entrada (esquecer uma ao criar um minério falha na subida), sem repetidas; só o Quartz é a moeda; a moeda não tem elemento, não ataca e não se lapida; quem não é moeda precisa de ataque `> 0` em `Polished` e `Faceted`, e `Raw` não ataca; gema precisa de elemento e todo elemento precisa estar no ciclo; o ciclo não repete, não tem `Neutral` e tem 3 ou mais elementos; `Advantage > 1` e `0 < Disadvantage < 1`; minério `Exclusive` não pode ser o tipo de produção de uma mina.
- **API:** `GET /state` ganhou `ores[]` e `combat`. Nada mais mudou (sem rotas nem erros novos, sem migration). Contrato do front em `PLANO-FRONT-CATALOGO.md`.
- **Fora do escopo desta fatia:** depósitos, ataque, energia de exploração, extração de ametista, defesa das gemas (ver `PLANO-MINAS-FINITAS.md`).
- **Pendências:** a mensagem de `InvalidGem` cita `Ruby, Sapphire ou Emerald` em texto fixo; ao tornar a ametista lapidável, ajustar a mensagem (ou gerá-la a partir do catálogo). O `DailyTracker` ainda conta como "gema" todo minério que não é quartzo; ajustar quando a ametista puder ser obtida por mineração.

---

## 15. Evolução 9 — Defesa por estágio, perfis das gemas, ametista em Vento e matriz de efetividade  ✅ pronta (338 testes)

Complemento da Evolução 8, ainda só **dados** (nenhuma regra de jogo mudou). Decisões do dono do projeto:

- **Matriz de efetividade no lugar do ciclo:** `Shards:Balance:Combat:Effectiveness` = lista de pares (`Attacker`, `Defender`, `Multiplier`); par ausente vale 1, 0 = imune. Hoje os mesmos 6 pares do ciclo (Fogo > Vento > Água > Fogo, ×1,5 e ×0,75), mas agora cabem imunidades, efeito dobrado e quantos elementos forem preciso. **Um elemento novo entra junto do minério que o introduz** (só configuração).
  - `GameRules.ElementMultiplier` consulta a matriz; `CombatOptions.ElementCycle`, `Advantage` e `Disadvantage` saíram.
- **Só o quartzo é neutro.** O validador agora exige que todo minério que não é moeda tenha elemento e que o elemento apareça na matriz. A **ametista passa a Vento** (provisório).
- **Defesa por estágio** (`Ores[].Defense`, `Polished` e `Faceted`; bruto não defende; a moeda não tem). `GameRules.DefenseOf`.
- **Perfis das gemas** (polida; facetada ×8): Rubi 4 de ataque / 2 de defesa, Safira 2 / 4, Esmeralda 3 / 3, Ametista 1 / 5 (minério defensivo). Todas somam 6.
- **API:** `state.ores[]` ganhou `defense[]`; `state.combat` trocou `elementCycle`/`advantage`/`disadvantage` por `effectiveness[]`. **Mudança de formato em `combat`**: ver `PLANO-FRONT-CATALOGO.md`. Sem rotas, erros nem migration novos.
- **Simulação atualizada** (`SIMULACAO-ECONOMIA.md`): ~100 pontos de ataque por dia para o jogador "misto"; faixas de depósito 200 / 400 / 800 de defesa; conversão sugerida do contra-ataque em energia ~3 por ponto.
- **Próximo:** fatia 2 (depósitos com oferta semanal e rotação), com o contra-ataque e o dano na energia de exploração conforme `PLANO-MINAS-FINITAS.md`.

---

## 16. Evolução 10 — Depósitos: oferta semanal, troca e energia de exploração  ✅ pronta (379 testes)

Fatia 2 das minas finitas (`PLANO-MINAS-FINITAS.md`). **Ainda não há ataque nem extração** (fatias 3 e 4): o jogador vê as ofertas da semana e pode trocá-las. Contrato do front em `PLANO-FRONT-DEPOSITOS.md`.

- **Energia de exploração** (segunda barra, só para extrair): `PlayerDTO.ExploreEnergy`, `ExploreMaxEnergy` e `LastExploreEnergyUpdateUtc`; configuração `Shards:Balance:Explore` (máximo 30, 1.200 s por ponto). `PlayerRes` ganhou `exploreEnergy`, `exploreMaxEnergy`, `exploreSecondsPerEnergy` e `nextExploreEnergyAtUtc`; a barra sai **regenerada na hora** (função pura, sem gravar), então toda resposta que traz `player` vem atualizada. Quem já joga começa com a barra cheia (default da migration).
  - **Refactor:** `GameRules.RegenerateEnergy` e `NextEnergyAtUtc` agora recebem os **segundos por ponto** como parâmetro (as duas barras compartilham o código). Atalhos: `RegenerateMainEnergy(player)` e `RegenerateExploreEnergy(player)`.
- **Depósitos** (`DepositDTO`, tabela `Deposit`): único por (jogador, semana, slot); o slot é a faixa de dificuldade. Campos: elemento, defesa (atual e máxima), estoque (restante e inicial), `Status` (`Sealed`, `Open`, `Depleted`, `Expired`), `RerollCount`, `xmin`.
  - **Semana do jogo:** `GameRules.GameWeek` (segunda-feira de `DailyDay`, então a virada é segunda 00:00 de Brasília) e `NextWeekResetUtc`.
  - **Oferta sob demanda:** a primeira leitura da semana cria as 3 ofertas (leve, média, difícil) se a skill `Workshop` estiver no nível `Deposits.UnlockWorkshopLevel` (1) ou mais; antes disso `state.deposits` é `null`. Sorteio determinístico por (jogador, semana, slot, nº de trocas) com `new Random(seed)` e semente inteira fixa (`DepositTracker`). Elemento sai das gemas do catálogo (Fogo, Água, Vento); defesa = faixa ±20%; estoque = defesa × `StockPerDefense` (1,44 na fatia 2; **2,5** desde a fatia 4).
  - **Expiração calculada na leitura:** `GameRules.EffectiveStatus` trata `Sealed` de semana passada como `Expired` e a oferta nem é enviada. `Open` (já atacado) persiste e é devolvido junto das ofertas da semana.
  - **Troca (`POST /Shards/deposits/{id}/rotate`, `DepositService`):** só `Sealed` da semana corrente, por Id do dono. 1 grátis por semana **somando os 3 slots** (soma dos `RerollCount` da semana); a k-ésima paga custa 500 × 2^(k−1) quartzos (`GameRules.RerollCost`). A linha é reescrita no lugar e o **elemento sempre muda**. Resposta traz a oferta nova, o custo, o inventário e o bloco `deposits` inteiro.
  - **Recompensa:** cada faixa tem tabela de drop em configuração (`Deposits.Tiers[].Drops`), hoje **100% ametista**; o validador proíbe a moeda (laço de quartzo). Só será usada na fatia 4.
- **Configuração nova:** `Shards:Balance:Explore` e `Shards:Balance:Deposits` (`UnlockWorkshopLevel`, `MaxOpen`, `StockPerDefense`, `Reroll`, `Tiers`), todas validadas na subida (`GameBalanceOptionsValidator`).
- **Erros novos:** `DepositNotFound` (28), `DepositNotRotatable` (29), `DepositExpired` (30).
- **Migration:** `AddDepositsAndExploreEnergy` (colunas de exploração com default 30/30/`now()` e a tabela `Deposit` com o índice único). **O dono aplica no banco.** (Uma só migration em vez de duas: separar exigiria compilar o projeto sem o `DbSet`.)
- **`MaxOpen`** (3) já vem no `state` (`openCount` e `maxOpen`), mas **quem recusa é o ataque** (fatia 3).
- **Fora do escopo:** `attack`, `mine`, contra-ataque, missões novas dos depósitos, XP da extração (o `Xp: 1` das tabelas de drop é provisório).
- **Limite conhecido:** os testes usam EF InMemory (sem índice único nem `xmin`); a corrida de duas leituras que criam a mesma oferta só se confirma no Postgres (cai no índice único e o `ConcurrencyRetry` repete).

---

## 17. Evolução 11 — Ataque ao depósito, contra-ataque e dano na energia de exploração  ✅ pronta (420 testes)

Fatia 3 das minas finitas (`PLANO-MINAS-FINITAS.md`). **Sem migration** (usa colunas que já existiam). **Ainda não há extração** (`mine`, fatia 4): um depósito com a defesa derrubada fica `Open` à espera. Contrato do front em `PLANO-FRONT-ATAQUE.md`.

- **Rota:** `POST /Shards/deposits/{id}/attack`, corpo `{ attackers: [{ore, stage, quantity}], defenders: [...], preview }` (`AttackDepositReq`). Resposta `AttackDepositRes` (dano, defesa antes e depois, gemas usadas, contra-ataque, absorvido, energia perdida e o estado atualizado).
- **Regras puras (`Shards/Rules/DepositCombat.cs`), sem sorteio (então a prévia é exata):**
  - **Dano:** por unidade, `ataque do estágio × ElementMultiplier(elemento da gema, elemento do depósito)`. As pilhas são aplicadas **na ordem listada**; o ataque **para quando a defesa chega a zero** e gasta só as unidades necessárias (`ceil(restante ÷ dano por unidade)`). O dano total sobe para o inteiro seguinte (no máximo 1 ponto a favor do jogador) e nunca passa da defesa restante.
  - **Contra-ataque:** `dano efetivo × CounterRatio da faixa` (leve 5%, média 10%, difícil 20%).
  - **Absorção:** os defensores, na ordem, **só até cobrir o contra-ataque**; cada unidade absorve `defesa do estágio ÷ ElementMultiplier(elemento do depósito, elemento da gema)` (fraqueza absorve menos; imune absorve tudo).
  - **Energia:** o que não foi absorvido custa `ceil(pontos × Combat.EnergyPerCounterPoint)` (3) de energia de exploração.
- **Serviço (`DepositService.AttackAsync`):** gemas atacantes e defensoras gastas só na medida do uso; `DefenseCurrent` baixa e fica assim; `Sealed` vira `Open`; a energia de exploração é debitada preservando o resto parcial do relógio. As quantidades **listadas** precisam existir no inventário (a mesma gema nas duas listas é somada).
  - **Limite de abertos:** abrir um depósito intocado com `Deposits.MaxOpen` (3) já abertos dá `TooManyOpenDeposits`; atacar um já aberto é sempre permitido.
  - **Prévia (`preview: true`):** mesmo código, não grava nada, e em vez de lançar erro por falta de gema, de energia ou de espaço devolve `canConfirm: false` com o `blocker`.
- **Estado:** `DepositRes` ganhou `canAttack` e `counterRatio`; `state.combat` ganhou `energyPerCounterPoint`; `openCount` passou a ser real.
- **Configuração nova:** `Combat.EnergyPerCounterPoint`, `Deposits.MaxAttackStacks` (10) e `Deposits.Tiers[].CounterRatio`, todas validadas na subida.
- **Erros novos:** `DepositDefenseBroken` (31), `DepositDepleted` (32), `TooManyOpenDeposits` (33), `NotEnoughExploreEnergy` (34), `InvalidAttack` (35). Reaproveita `InvalidGem`, `InvalidStage`, `NotEnoughResources`, `DepositNotFound` e `DepositExpired`.
- **Simulação:** `simulate_economy.py` ganhou a seção 3.4 (contra-ataque por faixa) e o resultado entrou em `SIMULACAO-ECONOMIA.md`.
- **Limite conhecido:** os testes usam EF InMemory (sem `xmin`); dois ataques simultâneos ao mesmo depósito só se confirmam no Postgres (o token `xmin` do depósito, do jogador e do inventário faz um deles repetir pelo `ConcurrencyRetry`).

---

## 18. Evolução 12 — Extração da ametista, esgotamento, missões e ametista lapidável  ✅ pronta (443 testes)

Fatia 4, a última das minas finitas (`PLANO-MINAS-FINITAS.md`). **Sem migration** (`MissionType` é inteiro; nenhuma coluna nova). Contrato do front em `PLANO-FRONT-EXTRACAO.md`.

- **Rota:** `POST /Shards/deposits/{id}/mine`, corpo opcional `MineReq` (`times`, 1 a `Energy.MaxMinesPerRequest`). Resposta `MineDepositRes` (unidades, drops, XP, nível, energia gasta, `depleted`, depósito, inventário, jogador, bloco `deposits` e missões).
- **Regras (`DepositService.MineAsync`):** exige defesa zero (`DepositDefenseActive`); extrai no máximo o estoque restante (a energia cobrada é só das unidades extraídas); `Deposits.EnergyPerExtraction` (1) ponto de energia de exploração por unidade, debitado preservando o resto parcial do relógio; cada unidade sorteia a tabela de drop da faixa (`GameRules.RollDrop(IReadOnlyList<DropOptions>)`, hoje 100% ametista) e rende o XP da entrada (1); sem energia suficiente recusa tudo (`NotEnoughExploreEnergy`). `DoubleDrop` não vale aqui. O estoque que zera marca `Depleted`, o que **libera uma vaga** de `MaxOpen`.
- **Missões novas** (fim da cadeia, depois de `DoubleLuck`): `FirstAttack` "Primeiro Ataque" (+50 XP), `VaultOpened` "Cofre Aberto" (+80 XP, 500 quartzo) e `Extractor` "Extrator" (extrair 100 unidades, +100 XP, 1.000 quartzo). O ataque real avança as duas primeiras (a prévia não); a extração avança a terceira. `MissionFacts.Deposits` e `ShardsQueries.GetAttackedDepositsAsync` fazem as de condição nascerem concluídas se o jogador já atacou antes. Diárias não são tocadas pela extração.
- **Ametista lapidável:** `Craftable: true`. A oficina a lista em `state.workshop[].gems` (agora 4 gemas); `Collector` e `FullSet` seguem com as 3 gemas (a ametista é `Exclusive`, fora de `GemOres`).
- **Pendências antigas resolvidas:** a mensagem de `InvalidGem` deixou de citar gemas fixas; `DailyTracker.OreProgress` conta como gema só o que o catálogo marca `Kind Gem`.
- **Estado:** `DepositRes` ganhou `canMine`; o bloco `deposits` ganhou `energyPerExtraction`; `AttackDepositRes` ganhou `missions[]`.
- **Erro novo:** `DepositDefenseActive` (36).
- **Simulação:** seção 3.5 (fechamento do ciclo). **Achado:** com a ametista a 12 e estoque de 1,44 por ponto de defesa, o prêmio paga só 0,59x a 0,94x do custo de atacar e defender. **Corrigido:** `Deposits.StockPerDefense` subiu para 2,5 (neutro empata; com vantagem elemental rende ~1,4x).
- **Limite conhecido:** EF InMemory não tem `xmin`; duas extrações simultâneas só se confirmam no Postgres.

---

## 19. Revisão de balanceamento por perfil de visita  ✅ feita (443 testes)

A maioria dos jogadores visita 1 vez por dia ou a cada 2 dias (só alguns, várias vezes por dia), e em cada visita gasta toda a energia. A simulação ganhou os perfis **assíduo (4x por dia), diário (1x) e a cada 2 dias** (seções 2b e 3.6 de `SIMULACAO-ECONOMIA.md`); o **diário é a referência**. Só configuração, sem código novo de jogo:
- **`Shards:Balance:Explore:MaxEnergy`: 30 para 72** (um dia cheio de regeneração a 1 ponto a cada 20 min). Com 30 o diário extraía só 30 unidades por dia (faixa leve em ~17 dias); com 72 extrai 72 e a leve leva ~7 dias (o alvo), a média ~14 e a difícil ~28; quem visita a cada 2 dias extrai 36 por dia (leve em ~14 dias). A faixa leve sem defesa passa a custar ~0,4 barra.
- **Vagonete nível 5: custo de 12.000 para 6.000.** O nível 5 só serve a quem passa mais de 1 dia fora (o diário já tem o vagonete cheio no nível 4); para quem visita a cada 2 dias o retorno cai de ~160 para ~80 dias. O nível 4 ficou como estava (bom para o diário).
- **Mantidos:** estoque de 2,5 por ponto de defesa, razões de contra-ataque (5/10/20%), conversão de 3 de energia, energia normal (100).
- **Migration de dados `RaiseExploreMaxEnergy`** (a `AddDepositsAndExploreEnergy` já estava aplicada no banco): `UPDATE` do `ExploreMaxEnergy` de 30 para 72 em quem já joga e o default das colunas passa a 72. **O dono aplica no banco.**
- **Testes:** os que fixavam o teto 30 passam a derivar o valor da configuração (`Balance.Explore.MaxEnergy`).

---

## 20. Evolução 13 — Revisão das minas finitas e do início do jogo  ✅ pronta (482 testes)

Pedido do dono do projeto antes de o front integrar: as minas finitas estavam **fortes e difíceis demais**, e o início do jogo deixava atacar cedo demais (gastando o quartzo que deveria liberar minas e vagonetes). Contrato final do front reescrito em `PLANO-FRONT-DEPOSITOS.md`, `-ATAQUE.md` e `-EXTRACAO.md`.

- **Ciclo de sábado:** a semana dos depósitos começa no **sábado, 00:00 de Brasília** (`Deposits.WeekStartDay`, `GameRules.GameWeek`/`WeekOf`/`NextWeekResetUtc`). Intocado expira no fim da semana; atacado persiste (inalterado).
- **Minério aleatório por raridade:** cada oferta sorteia um **minério** (ponderado por `Weight`) entre os de raridade até o nível da skill `Deposits`. Catálogo (`Ores[].Deposit`): `Tier` (raridade), `Weight`, `Value` (q-eq.), `UnitsPerEnergy` e `XpPerEnergy`. Safira e Rubi raridade 1, Esmeralda 2, Ametista 3; quartzo fora. O elemento do depósito é o do minério.
  - **Defesa pela raridade** (`Deposits.Tiers[]` por `Tier`): **50 / 100 / 200** (antes 200/400/800), contra-ataque 5% / 10% / 20%.
  - **Estoque em unidades** = defesa x `PrizePerDefense` (40) / valor do minério; a extração rende `UnitsPerEnergy` por ponto de energia (prêmio por energia ~12 q-eq. em qualquer minério). `times` da rota `mine` passou a ser **pontos de energia**.
  - **Geração:** `DepositTracker.Roll` (semente determinística por jogador, semana, slot e nº de trocas); a troca sorteia **outro minério**. `Deposits.Slots` (3) ofertas por semana. `DepositDTO` ganhou `Ore`.
- **Skill `Deposits`** (`SkillType.Deposits = 5`, níveis 1 a 3, 1 ponto por nível): cada nível libera uma raridade. `state.deposits` fica `null` sem a skill (quem já tem depósito atacado continua vendo e usando). Substitui `Deposits.UnlockWorkshopLevel`.
- **Pré-requisitos de skill** (`Shards:Balance:SkillRequirements`): nível mínimo do jogador e, opcionalmente, outra skill. **Oficina** nível 1 = jogador 10, nível 2 = 14; **Depósitos** nível 1 = 14 e oficina 1, nível 2 = 17 e oficina 1, nível 3 = 20 e oficina 2. `PlayerSkillService` responde **`SkillLocked` (38)** (checa antes dos pontos); `SkillRes.nextRequirement` mostra o que falta. Skills de renda (MineSlots, CartCapacity, DoubleDrop) sem pré-requisito.
- **Missões:** cadeia **reordenada** (renda primeiro, oficina e depósitos depois) e 3 missões novas: `DoubleDropTraining`, `CartLevel3` e `OpenDeposits`. Ordem em `PLANO-FRONT-EXTRACAO.md`, §5.
- **Migration** `AddDepositOre`: coluna `Ore` em `Deposit` (default Amethyst para as linhas antigas). **O dono aplica no banco.**
- **Simulação:** seções 3.4 (contra-ataque por raridade), 3.5 (fechamento do ciclo por minério: prêmio/custo de 1,21x a 1,81x), 3.6 (perfis) e 3.7 (desbloqueio por nível: o diário libera a oficina no dia ~9 e os depósitos no dia ~16; o 1º depósito custa ~3 dias de renda do diário; os 19 pontos de habilidade duram até o dia ~29).
- **Testes:** fixtures de depósitos reescritas para o minério vir do depósito; testes novos de sorteio ponderado e por nível, pré-requisitos (`SkillRequirementTests`), `GameWeek` no sábado e a cadeia nova. Atalho de teste `SeedChainAsync`.
- **Observação:** a migration `AddMineStoredOres` (armazenamento do vagonete) diverge do modelo (`StoredOres` nullable na migration, não nulo no modelo); a `AddDepositOre` deixa isso de fora de propósito.

---

## 21. Evolução 14 — Mais destino para os pontos de habilidade  ✅ pronta (492 testes)

Os 19 pontos acabavam no dia ~29 do diário. Agora são 31 (dia ~75).

- **Vagonete níveis 6 e 7** (só configuração, `CartUpgrades`): 800 por 9.000 e 950 por 13.000 de quartzo, por mina. O nível 7 cobre 48 h de produção; ir além premiaria a ausência. Não muda a renda de quem entra todo dia.
- **Skill `GemAttack`** (`SkillType` = 6, `Shards:Balance:GemAttack`: `MaxLevel` 10, `BonusPerLevel` 0,02): dano da gema = ataque x elemento x (1 + nível x 2%). Vale na prévia e no ataque real; não muda a defesa das gemas nem o contra-ataque por ponto de dano. O nível 1 exige jogador 14 e `Deposits` 1.
- **Drop duplo mantido em 5 níveis (75%):** com mais 2 chegaria a 100% e deixaria de ser sorteio.
- **API:** `state.skills[]` ganhou `GemAttack`; `state.combat` ganhou `gemAttackBonusPerLevel`. Sem migration.

---

## 22. Evolução 15 — Renomear as minas  ✅ pronta (504 testes)

O jogador pode dar um nome a cada mina. É grátis, sem limite de vezes, e não mexe em vagonete, energia nem inventário. Só conclui a missão `NameMine` (seção 25).

- **Regras:** até 20 caracteres (`MineDTO.NameMaxLength`), contados depois de tirar espaços das pontas e repetidos. Quebra de linha e tabulação são recusadas. Nulo ou vazio volta ao padrão "Mina N", texto montado no front. Nomes repetidos são permitidos: o identificador continua sendo o `MineNumber`.
- **Sem filtro de palavrões**, porque só o dono vê o nome. Rever se as minas ficarem visíveis a outros jogadores.
- **API:** `POST /Shards/mines/{n}/rename` com `{ "name": string | null }` devolve `{ mine, missions }`. `MineStateRes` ganhou `name`, sempre presente, mesmo nulo. Erro novo: `InvalidMineName` (400).
- **Migration:** `AddMineName` (coluna opcional `Name` em `Mine`).

---

## 23. Teto das barras de energia por skill  ✅ pronta

- **`MaxEnergy`** (`SkillType` = 7, `Shards:Balance:MaxEnergySkill`): 5 níveis de +10, de 100 para 150. Exige jogador 10, porque a mineração ativa dá XP e a skill não pode vir antes de minas e vagonete.
- **`MaxExploreEnergy`** (`SkillType` = 8, `MaxExploreEnergySkill`): 6 níveis de +6, de 72 para 108. Exige jogador 14 e `Deposits` 1.
- **Só o teto muda, nunca o ritmo.** Ao gastar o ponto, a barra é regenerada com o teto antigo e o espaço novo nasce vazio (`GameRules.ApplyEnergyCap`).
- **O teto fica gravado no jogador** (`Player.MaxEnergy` e `ExploreMaxEnergy`, que já existiam; sem migration). Mudar o teto base ou os pontos por nível com jogadores em campo pede uma migration de dados que some o nível da skill.
- **API:** `skills[]` ganhou os dois tipos e `pointsPerLevel` (nulo nas demais). O teto vigente continua em `player.maxEnergy` e `player.exploreMaxEnergy`.

---

## 24. A defesa derrubada regenera  ✅ pronta (527 testes)

Antes, um depósito derrubado ficava aberto até o estoque acabar, sem custar mais nenhuma gema.

- **Regra (`Shards:Balance:Deposits:Regen`):** a cada `StepHours` (24) volta `PercentPerStep` (5%) da defesa máxima, até `MaxPercent` (20%). O primeiro passo só vem depois de 24 h inteiras, que são a carência. `PercentPerStep` 0 desliga.
- **Quando conta:** só depois da primeira derrubada. O dano parcial em depósito nunca derrubado continua valendo. Depois da derrubada, cada ataque recomeça a contagem.
- **Efeito:** com defesa acima de zero a extração responde `DepositDefenseActive`; o ataque parte da defesa regenerada e gasta só as gemas dela. O depósito continua `Open` e não ocupa outra vaga.
- **Cálculo na leitura:** `GameRules.CurrentDefense` e `NextDefenseRegen`, sem gravar nada. `DepositDTO.DefenseCurrent` é a defesa do último ataque; **use sempre `CurrentDefense`** para a de agora.
- **API:** `deposits.items[]` ganhou `nextDefenseRegenAtUtc` e `nextDefenseRegen`; `defenseCurrent`, `canMine` e `canAttack` já vêm com a regeneração.
- **Migration:** `AddDepositDefenseRegen` (coluna opcional `DefenseRegenFromUtc` em `Deposit`). Os depósitos já derrubados começam a contar na hora em que ela roda. **O dono aplica no banco.**
- **Custo estimado:** 2 a 3 pontos por dia no leve, 5 no médio e 10 no difícil. Num difícil, que leva cerca de 9 dias para esgotar, soma até ~40% a mais de gemas. A simulação (`simulate_economy.py`) ainda não inclui esse custo.

---

## 25. Missões das funcionalidades novas  ✅ pronta (539 testes)

Pedido em `AncestralShards/docs/PEDIDO-BACKEND-MISSOES-2.md`. As skills novas, a regeneração, o vagonete 6 e o nome das minas não tinham missão.

- **Cadeia:** `NameMine` (24) depois de `ThirdMine`; `MaxEnergyTraining` (25) antes de `OpenDeposits`; e, depois de `Extractor`, `DepositDepleted` (26), `GemAttackTraining` (27), `MaxExploreTraining` (28) e `CartLevel6` (29), que agora fecha a cadeia.
- **Por que `CartLevel6` é a última:** o nível 6 não rende para quem entra todo dia; no meio da cadeia, travaria as outras.
- **Jogadores antigos:** `CreateMissingNext` entrega as missões que faltam no próximo `GET /state`, já concluídas se a condição vale. Sem migration.
- **Diária `Explore` (8):** 20 pontos de exploração em extração. Só entra no sorteio com um depósito extraível e estoque para a meta (`GameRules.CanExtractPoints`), para não travar o baú.
- **API:** `RenameMineRes` ganhou `missions`; `MineDepositRes` ganhou `dailyMissions`.
- **Recompensas:** seguem o padrão das outras, mas não passaram pela simulação.

---

## 26. Poções de energia  ✅ pronta (561 testes)

Pedido em `AncestralShards/docs/PEDIDO-BACKEND-POCOES.md`. Dá uso às gemas brutas que sobram e à ametista. **Não custa quartzo**, que é o recurso mais disputado.

| Poção | Receita (gemas brutas) | Recupera | `Alchemy` |
|---|---|---|---|
| `Mining` | 60 Rubi + 60 Safira | 50 de energia | 1 |
| `Explore` | 40 Safira + 40 Esmeralda | 24 de exploração | 2 |
| `Ancestral` | 50 Rubi + 50 Safira + 50 Esmeralda + 20 Ametista | 75 de energia + 36 de exploração | 3 |

- **Configuração:** `Shards:Balance:Potions`, conferida pelo validador na subida.
- **Skill `Alchemy` (9):** nível 1 exige jogador 10 e Workshop 1; nível 2, jogador 14 e Deposits 1; nível 3, jogador 20 e Deposits 3. Só a criação exige a skill; usar não.
- **Uso:** um por barra por dia do jogo; o Elixir gasta os dois. Nunca passa do teto e é recusado (`EnergyFull`) se todas as barras que recupera estão cheias.
- **Rotas:** `POST /Shards/workshop/brew` e `POST /Shards/potions/{type}/use`. `state.potions` vem sempre.
- **Missões:** `AlchemyTraining` (30), `FirstBrew` (31) e `FirstPotion` (32) depois de `MaxEnergyTraining`; `AncestralBrew` (33) depois de `MaxExploreTraining`. Diária `Brew` (9), sorteada só se der para criar uma poção.
- **Erros:** `InvalidPotion` 40, `PotionLocked` 41, `PotionNotOwned` 42, `PotionDailyLimit` 43, `EnergyFull` 44.
- **Migration:** `AddPotions` (tabela `Potion` e três colunas em `Player`). **O dono aplica no banco.**
- **Simulação:** `SIMULACAO-ECONOMIA.md`, seção "Poções de energia".

---

## 27. Coleção de minérios  ✅ pronta (577 testes)

Pedido em `AncestralShards/docs/PEDIDO-BACKEND-COLECAO.md`, ampliado pelo dono: tabela própria, data, carta vista e recompensas (o pedido usava a linha do inventário como fonte e deixava as recompensas de fora). Uma carta por minério que não é moeda e um acabamento por estágio. Hoje são 4 cartas e 12 acabamentos.

- **Fonte:** tabela `CollectionCard` (jogador, minério, estágio), com `ObtainedAtUtc`, `SeenAtUtc` e `ClaimedAtUtc`. O saldo e as linhas do inventário não interferem nela.
- **Registro:** `CollectionTracker`, no mesmo `SaveChanges` de quem entrega o item: vagonete (coleta, troca de produção e melhoria), extração, oficina, missões e diárias. **Toda origem nova de minério ou gema precisa chamá-lo**; a que não deva contar não chama. Minerar para o vagonete não conta.
- **Recompensas (`Shards:Balance:Collection`):** bruto 10 XP + 50 quartzos; polido 20 + 100; facetado 50 + 300. Cada uma sai uma vez só. Só XP e quartzo, para não desbloquear outra carta.
- **Sem recompensa por coleção completa**, por decisão do dono: o catálogo vai ganhar minérios, e "completo" deixaria de valer a cada um.
- **Cresce sozinha:** minério novo no catálogo vira carta. Os acabamentos são `Raw` e, se `Craftable`, os das receitas de `Workshop`.
- **API:** `state.collection[]` (`oreType` e `stages[]`) e `ores[].rarity`; rotas `POST /Shards/collection/{oreType}/seen` e `.../{oreType}/{stage}/claim`.
- **Erros:** `InvalidCard` 45, `CardNotObtained` 46, `CardAlreadyClaimed` 47.
- **Missões de conjunto:** `Collector` e `FullSet` (agora "Trio Facetado") pedem só as três gemas iniciais (`MissionCatalog.StarterGems`), e não mais todo minério `Kind = Gem` do catálogo (seção 14). Assim um minério novo não trava a cadeia. Não criar missão que exija todos os minérios.
- **Migration:** `AddCollectionCards` (tabela `CollectionCard`). Preenche os jogadores atuais a partir do inventário, com a data vazia (desconhecida), já como vistas e com a recompensa por resgatar. **O dono aplica no banco.** Aplique junto com a publicação: o que for obtido entre uma e outra só entra na coleção na próxima vez que o item for obtido.
- **Simulação:** `SIMULACAO-ECONOMIA.md`, seção "Coleção de minérios".

---

## 28. Elementos viram chacras  ✅ pronta (578 testes)

Fogo, Água e Vento saem; o elemento de um minério passa a ser o seu **chacra**. As seções anteriores ainda citam os nomes antigos.

- **Regra:** os chacras formam uma coluna de 7 e **cada um vence os três acima dele**, voltando à base depois do topo. ×1,5 e ×0,75 continuam iguais.

| Posição | Chacra | `Element` | Minério | Vence hoje |
|---|---|---|---|---|
| 1 | Básico (Raiz) | `Root` | Rubi | Coração |
| 2 | Sacral | ainda não existe | | |
| 3 | Plexo solar | ainda não existe | | |
| 4 | Cardíaco (Coração) | `Heart` | Esmeralda | Visão, Coroa |
| 5 | Laríngeo | ainda não existe | | |
| 6 | Frontal (Visão) | `Vision` | Safira | Coroa, Raiz |
| 7 | Coronário (Coroa) | `Crown` | Ametista | Raiz |

- **Chacra novo:** entra junto do minério que o introduz (enum, matriz e catálogo), na posição dele. As relações que já existem não mudam.
- **O que mudou no combate:** só a ametista, que era Vento. Rubi, esmeralda e safira mantêm as relações entre si. Contra o depósito de ametista, a melhor atacante passa de Rubi (48 por facetada) para Esmeralda (36).
- **Economia:** depósito de ametista com defesa 200, contra-ataque incluído: o prêmio paga cerca de 1,55x o custo com Esmeralda (era 1,81x com Rubi) e 1,08x só com Rubi. O `simulate_economy.py` usa só o maior e o menor multiplicador da matriz, então a saída dele não muda e **não vê** essa diferença: o "com vantagem" dele supõe Rubi, que já não tem vantagem sobre a ametista.
- **API:** o campo continua `element`; só os valores mudam. Um front antigo mostra o nome em inglês com um ícone de interrogação, sem quebrar.
- **Migration:** `ConvertElementsToChakras`. Os números gravados continuam valendo (1 Raiz, 2 Visão, 3 Coração); só os depósitos de ametista passam a 4 (Coroa). **O dono aplica no banco**, depois de publicar o backend novo: o antigo não conhece o valor 4. Até lá, os depósitos de ametista já criados seguem como Coração.
- **Sem** skill, missão, diária, rota ou erro novos: é a mesma mecânica com outros nomes.

---

## 29. Ouropigmento, jaspe e aragonita  ✅ pronta (582 testes)

Três minérios `Exclusive`: como a ametista, só saem dos depósitos semanais, por sorteio. São lapidáveis e têm carta na coleção.

| Minério | `OreType` | Chacra | Raridade | Peso | Valor | Un. por energia | Ataque / defesa (polida; facetada ×8) | Papel |
|---|---|---|---|---|---|---|---|---|
| Jaspe | `Jasper` (9) | Raiz | 1 | 4 | 2 | 6 | 2 / 4 | Protetiva |
| Aragonita | `Aragonite` (10) | Fluxo (`Flow`, 5) | 2 | 3 | 6 | 2 | 3 / 3 | Equilibrada |
| Ouropigmento | `Orpiment` (8) | Sol (`Sun`, 6) | 3 | 2 | 12 | 1 | 5 / 1 | A mais ofensiva, oposta à ametista |

- **Uma por raridade**, com os números dos minérios que já existem na mesma faixa. A soma dos atributos continua 6.
- **Quem vence quem:** Raiz > Fluxo, Sol, Coração; Fluxo > Sol, Coração; Sol > Coração, Visão; Coração > Visão, Coroa; Visão > Coroa, Raiz, Fluxo; Coroa > Raiz, Fluxo, Sol. Só falta o chacra 5 (laríngeo).
- **Sorteio com tudo liberado** (soma dos pesos 22, antes 13): Rubi, Safira e Jaspe 18% cada; Esmeralda e Aragonita 14%; Ametista e Ouropigmento 9%. **A ametista cai de 15% para 9% por oferta**; a chance de vir ao menos uma nas 3 ofertas da semana vai de 39% para 25%.
- **Economia:** com a melhor gema das minas, o prêmio paga de 1,27x (raridade 1) a 1,81x (ouropigmento, com Rubi) o custo. O pior caso é só com Rubi contra Safira (0,87x), que já existia. Sempre há uma gema das minas com vantagem (teste `EveryDepositOre_HasACommonGemWithAdvantage`). Sem ciclo infinito: depósito não paga quartzo.
- **Coleção:** mais 3 cartas e 9 acabamentos, até 1.350 quartzos e 240 XP, uma vez só.
- **Habilidades, missões e diárias:** nenhuma nova. A skill `Deposits` (1 a 3) já libera cada raridade; as missões de conjunto e a diária de gemas continuam só com as gemas das minas.
- **Sem uso próprio ainda:** nenhuma poção os pede. É o próximo destino natural.
- **Migration:** nenhuma. As ofertas já criadas ficam como estão; os novos entram nas próximas semanas e nas trocas.

---

## 30. Vagonetes antes das gemas  ✅ pronta (590 testes)

A cadeia mandava trocar duas minas para gema antes do vagonete nível 3, e a renda de quartzo parava de crescer no começo do jogo. Agora o vagonete vem antes de cada mina de gema.

- **Ordem do trecho** (o resto não muda): `NameMine` > `CartLevel2` > `FirstGem` > `CartLevel3` > `Diversification` > `DoubleLuck` > `Collector` > `OpenWorkshop`.

| Missão | Pede | Recompensa antes | Agora |
|---|---|---|---|
| `CartLevel2` (34, nova), "Vagonete Espaçoso" | vagonete nível 2 em alguma mina | não existia | 40 XP + 200 quartzos |
| `FirstGem` | uma mina em gema | 50 XP | 50 XP + 150 quartzos |
| `Diversification` | duas minas em gemas diferentes | 30 XP + 300 quartzos | 30 XP + 600 quartzos |
| `Collector` | as três gemas iniciais | 20 XP + 200 quartzos | 20 XP + 1.000 quartzos |

- **Regra das recompensas:** a missão que pede gema devolve ao menos o custo da troca de produção (150, 400 e 1.000).
- **Economia:** ver `SIMULACAO-ECONOMIA.md`, "Vagonetes antes das gemas". O diário junta 37% mais quartzo em 14 dias. São 1.450 quartzos a mais em recompensas, uma vez só.
- **Jogadores no meio da cadeia** podem ficar com mais de uma missão ativa; nenhuma se perde nem se repete (teste `PlayersInTheMiddleOfTheOldOrder_FinishEveryMissionOnce`). Quem já resgatou uma missão não recebe a diferença da recompensa.
- **Resgate por nome com número:** `CartLevel3` e `CartLevel6` davam `MissionNotFound` no resgate, porque a validação só aceitava letras. Corrigido.
- **Habilidades e diárias:** nenhuma nova. As poções continuam com 1 uso por barra ao dia.
- **Migration:** nenhuma.

---

## 31. Três poções por dia  ✅ pronta (591 testes)

- **Regra:** cada barra aceita **3** poções por dia do jogo (era 1): `Shards:Balance:Potions:UsesPerBarPerDay`. O Elixir continua gastando um uso de cada barra. Receitas, energia recuperada e poções guardadas não mudam.
- **Mensagem** de `PotionDailyLimit`: "Você já usou todas as poções de hoje."
- **Economia:** ver `SIMULACAO-ECONOMIA.md`, "Três poções por dia".
- **Habilidades, missões e diárias:** nenhuma nova. A Alquimia continua exigindo nível 10, então o começo do jogo não muda.
- **API e migration:** nenhuma mudança; `energyUsesLeft` e `exploreUsesLeft` passam a ir até 3.

---

## 32. Incursões do golem, etapa 1: preparar  ✅ pronta (632 testes)

O jogador abastece um golem com quartzo e gemas lapidadas para percorrer uma de 3 rotas semanais. Desenho completo e próximas etapas: `docs/PEDIDO-BACKEND-INCURSOES.md` (repositório do front).

**Não publicar esta etapa sozinha:** as skills já aceitam pontos, mas o golem só pode ser enviado com a etapa 2 (seção 33).

- **Skills:** `Incursions` (`SkillType` = 10) libera uma rota por nível, com jogador 22, 26 e 30 e `Deposits` no mesmo nível. `GolemCapacity` (11) leva a carga de 20 para 30, 40 e 50 gemas, com jogador 24, 28 e 32 e `Incursions` no mesmo nível.
- **Configuração:** `Shards:Balance:Incursions` (rotas, câmaras, prêmio, capacidade), conferida pelo validador na subida.
- **Sorteio** (`IncursionTracker`): as 3 rotas nascem na primeira leitura da semana, inclusive as travadas. O minério é ponderado por `Deposit.Weight`, sem repetir o da câmara anterior. A última câmara é sempre da raridade da rota e prefere o que falta na coleção. O prêmio fica gravado na câmara.
- **Cálculo** (`IncursionCombat`): usa o dano e a absorção do depósito, extraídos em `DepositCombat.Strike` e `Absorb`. O contra-ataque não absorvido custa quartzo. O golem só entra na câmara que vence.
- **Sugestão** (`IncursionAdvisor`): monta a carga gema a gema e confere cada passo com o próprio `IncursionCombat`. É uma heurística: o resultado sempre funciona e custa até 15% mais que o mínimo da simulação (o pior caso é a rota 3 com 20 espaços).
- **API:** `state.incursions`, `ores[].incursionRoute`, `POST /Shards/incursions/{id}/suggest` e `POST /Shards/incursions/{id}/send`.
- **Erros:** 48, 49, 50, 53 e 56.
- **Migration:** ver a seção 33.
- **Missões:** ficam para a etapa 3. **Diária:** nenhuma.

---

## 33. Incursões do golem, etapa 2: enviar, chamar de volta e coletar  ✅ pronta (646 testes)

- **Envio:** a carga inteira sai do inventário e o resultado é calculado e gravado na hora, câmara por câmara. Mudar a configuração não altera uma incursão em andamento.
- **Andamento:** `Running` e `Finished` vêm do relógio (`GameRules.StatusOf`); nada é gravado quando o tempo passa.
- **Volta antecipada:** valem as câmaras concluídas. Da câmara em andamento perde-se só o custo fixo de quartzo; as gemas voltam.
- **Coleta:** entrega prêmios, XP e sobras e libera o golem. Só os prêmios contam para a coleção. A incursão atravessa a virada da semana e fica guardada até a coleta.
- **Um golem por vez:** garantido no banco pelo índice único parcial `IX_Incursion_PlayerId_Active`. A segunda requisição simultânea recebe `GolemBusy`.
- **API:** `POST /Shards/incursions/{id}/recall` e `/collect`; `send` sem `preview` envia de verdade. O `state` ganhou `activeId`, `sentAtUtc`, `endsAtUtc`, `endReason` e, por câmara, `cleared` e `endsAtUtc`.
- **Erros novos:** 51 (`IncursionAlreadyDone`), 52 (`GolemBusy`), 54 (`IncursionNotRunning`) e 55 (`IncursionNotFinished`).
- **Migration:** uma só para as duas etapas, `AddIncursions` (tabelas `Incursion`, `IncursionChamber` e `IncursionGem`). O dono aplica no banco.
- **Missões:** ver a seção 34.

---

## 34. Incursões do golem, etapa 3: missões  ✅ pronta (653 testes)

Quatro missões entre `MaxExploreTraining` e `AncestralBrew`:

| Missão | Conclui quando | Recompensa |
|---|---|---|
| `IncursionTraining` (35), "Despertar do Golem" | 1 ponto em `Incursions` | 50 XP + 300 quartzos |
| `FirstIncursion` (36), "Primeira Incursão" | o golem é enviado (a prévia não conta) | 60 XP + 500 quartzos |
| `RouteCleared` (37), "Rota Limpa" | uma rota com todas as câmaras vencidas é coletada | 120 XP + 1.000 quartzos |
| `GolemCapacityTraining` (38), "Ombros de Pedra" | 1 ponto em `GolemCapacity` | 50 XP + 500 quartzos |

- **Quem já passou desse ponto** recebe as quatro em sequência, já concluídas se fez a ação antes. A missão em que está não muda.
- **Quem ainda vai chegar** espera o nível 22 para seguir até o Elixir, que já exigia jogador 20 e `Deposits` 3.
- **Economia:** 280 XP e 2.300 quartzos, uma vez só. A simulação das incursões não inclui missões.
- **Diária:** nenhuma. Uma rota leva de 23 a 75 horas e travaria o baú do dia.
- **Migration:** nenhuma além da `AddIncursions`.
- **Carga na tela:** `incursions.items[].load` traz o que o golem levou, e cada câmara traz `fuel`, `counterFuel` e `gemsUsed`. O front soma as câmaras já vencidas para mostrar o gasto até o momento.

---

## 35. Turquesa, ágata e citrino: exclusivos das incursões  ✅ pronta (661 testes)

Os primeiros minérios que só saem das incursões do golem. A turquesa traz o chacra que faltava, a **Voz** (laríngeo, posição 5), e a coluna fica com os 7.

| Minério | `OreType` | Chacra | Raridade | Rota | Peso | Valor | Ataque / defesa (polida; facetada ×8) |
|---|---|---|---|---|---|---|---|
| Ágata | `Agate` (12) | Raiz | 1 | 1 em diante | 4 | 2 | 3 / 3 |
| Turquesa | `Turquoise` (11) | Voz (`Voice`, 7) | 2 | 2 em diante | 3 | 6 | 3 / 3 |
| Citrino | `Citrine` (13) | Fluxo | 3 | 3 | 2 | 12 | 4 / 2 |

- **Configuração:** o exclusivo tem o bloco `Incursion` (`Tier`, `Weight`, `Value`) no lugar de `Deposit`. Quem tem `Deposit` continua saindo nos dois lugares. O validador recusa os dois blocos juntos e exige `Kind = Exclusive`.
- **Um por rota.** A última câmara prefere o que falta na coleção, então quem já tem os outros da mesma raridade recebe o exclusivo logo.
- **Combate:** a Voz vence Visão, Coroa e Raiz e perde para Fluxo, Sol e Coração. Agora **todo chacra vence três e perde para três**. As relações antigas não mudam; a matriz passa a 42 pares.
- **Depósitos:** nada muda, nem as chances.
- **Sorteio por câmara (fora a última):** rota 1, 25% cada minério; rota 2, 16% cada um de raridade 1 e 12% de raridade 2; rota 3, 13%, 10% e 6%.
- **Economia:** ver `SIMULACAO-ECONOMIA.md`, "Exclusivos das incursões". O custo das rotas quase não muda.
- **Coleção:** mais 3 cartas e 9 acabamentos, até 1.350 quartzos e 240 XP, uma vez só.
- **Habilidades, missões e diárias:** nenhuma nova. A skill `Incursions` já libera cada rota. Nenhuma poção os pede.
- **API:** nenhum campo novo. `ores[].rarity` é `null` neles, porque é a raridade como depósito; a origem vem de `incursionRoute`.
- **Migration:** nenhuma. As rotas já sorteadas ficam como estão; os novos entram na próxima semana.

---

## 36. Incursões mais longas  ✅ pronta

As rotas passam de 4, 8 e 16 horas para **23, 47 e 75 horas** (`ChamberMinutes` 460, 705 e 900). Pedido em `docs/PEDIDO-BACKEND-DURACAO-INCURSOES.md` (repositório do front).

- **Por quê:** o jogador entra 1 ou 2 vezes por dia, e horas eram pouco para o que a rota rende.
- **Uma hora a menos que 24 e 48:** quem entra sempre no mesmo horário encontra o golem de volta, e não a minutos de chegar.
- **Cabem na semana:** as três somam 145 das 168 horas.
- **Ganho:** prêmio, custo e XP não mudam. Cada rota continua valendo uma vez por semana, e a simulação quase não muda (`SIMULACAO-ECONOMIA.md`, "Incursões mais longas").
- **Incursões em andamento** mantêm o tempo do envio.
- **Migration e API:** nada muda.

---

## 37. Golens pelo mundo e identidade pública  ✅ pronta (699 testes)

O jogador vê o que os golens dos outros estão fazendo. É a primeira peça da interação entre jogadores, que será feita pelo golem. Pedido em `docs/PEDIDO-BACKEND-GOLENS-MUNDO.md` (repositório do front).

- **`GET /Shards/golems/world`:** quem está em rota (`active`) e quem voltou nas últimas 48 h (`returned`), até 20 em cada (`Incursions.World`). Exige a skill `Incursions`; não traz o próprio jogador, e cada golem aparece uma vez.
- **Nada do futuro:** o resultado é gravado no envio, então a resposta de uma rota em andamento só tem as câmaras já vencidas. Fim, motivo e carga nunca saem.
- **`activity`:** hoje só `Incursion`. Um uso novo do golem entra como outro valor, com bloco próprio.
- **Identidade pública:** `Player.PublicId` no lugar dos ids internos e nome automático ("Mineiro 4F2A"). `POST /Shards/player/nickname` troca por um apelido único, de 3 a 20 caracteres, só com alfabeto latino, números, espaço, hífen e apóstrofo.
- **Termos proibidos:** `Shards:Nickname:BlockedTerms`, **vazio por enquanto**. Ignora acento e maiúsculas; termo de 5 letras ou mais vale em qualquer parte do apelido, e os menores, só como palavra inteira. Apelidos já escolhidos não são revistos quando a lista muda.
- **`Player.IsBot`:** marca para os bots, que terão pedido próprio. Nenhuma rota a altera.
- **Habilidades, missões, diárias e economia:** nada muda.
- **Migration:** `AddPlayerPublicIdentity`. O `PublicId` dos jogadores atuais é sorteado por `gen_random_uuid()`: **não troque o padrão da coluna**, ou o índice único falha. Aplicar antes de publicar.

---

## 38. Veios: a energia é gasta na mina de outro jogador  ✅ pronta (736 testes)

As próprias minas passam a produzir só pelo vagonete, e a energia é gasta no **veio** da mina de outro jogador. Pedido em `docs/PEDIDO-BACKEND-VEIOS.md` (repositório do front). **Só o passo 1 da publicação está feito:** `mines/{mineNumber}/mine`, `MineRes`, `CartFull` e `StoredOres` continuam até o front migrar.

- **O veio:** toda mina tem um, de 300 minerações, que nasce cheio e recupera 100 por dia, só com a mina desocupada. O vagonete do dono não muda. A taxa e a ampliação do veio vieram depois (seção 39).
- **Ocupação:** um minerador por mina e uma mina por jogador, com pelo menos metade do veio. O minério fica fixado; a troca de produção do dono vale para o próximo. A vaga termina quando o veio acaba, quando o minerador sai ou depois de 72 h sem minerar.
- **Mineração:** energia, sorteio, drop em dobro e XP iguais aos de antes (`ActiveMining`, usado também pela rota antiga). O minério vai direto para o inventário, então `Quartz`, `Gems`, `Collector` e a coleção contam na hora. Se `times` passar do que resta, minera e cobra só o que resta.
- **Mina abandonada:** quartzo, sem veio nem vaga. Só abre quando o jogador não ocupa nenhuma mina e não há nenhuma que ele possa ocupar. Não tem tabela, só configuração.
- **Rotas:** `GET /Shards/veins?oreType=`, `POST /Shards/veins/occupy`, `/veins/mine`, `/veins/abandoned/mine` e `/veins/leave` (204). O `state` ganhou `currentVein`, e toda mina, `vein` com quem está nela.
- **Erros:** 59 a 64 (`VeinNotFound`, `VeinOccupied`, `VeinRecovering`, `OwnVein`, `NoVein`, `AbandonedMineClosed`). Um `oreType` inexistente dá `InvalidProduction`.
- **Configuração:** `Shards:Balance:Veins`. Os valores vieram de simulação e são provisórios (`SIMULACAO-ECONOMIA.md`, "Veios").
- **`MineVein`, uma linha por mina, fora de `Mine`:** na mesma linha, a mineração do visitante e a coleta do dono disputariam o `xmin`. O índice único em `OccupantId` garante uma mina por jogador.
- **Tudo calculado na leitura:** recuperação e fim da vaga não têm tarefa em segundo plano. A vaga vencida continua gravada até alguém mexer na linha, então **use `GameRules.IsVeinOccupied`, nunca `OccupantId` direto**. `GameRules.OpenVeins` é a mesma conta, escrita para rodar no banco: mude as duas juntas.
- **O resto parcial da recuperação atravessa a ocupação:** `UpdatedAtUtc` fica antes da última atividade pelo tempo que já tinha acumulado.
- **Missões, habilidades e diárias:** nada novo. Só mudou o texto de `FirstPickaxe`.
- **Migration:** `AddMineVeins`, com um veio cheio para cada mina existente. Aplicar antes de publicar. Mina criada entre a migration e a publicação ganha o veio na primeira leitura do `state` do dono.
- **Conferido no Postgres local:** migration com dados (ida e volta), 8 jogadores disputando a mesma vaga, troca de mina nos dois sentidos, a lista no banco contra a conta em C# e a exclusão de jogador.
- **Falta:** os bots (adiados) e o passo 3 da publicação, que remove a rota antiga. O código 37 (`CartFull`) não pode ser reaproveitado.

## 39. Taxa de exploração e Veio Profundo  ✅ pronta (768 testes)

O dono da mina passa a receber parte do minério que o visitante extrai, e pode ampliar o veio para atrair mais visitantes. Pedido em `docs/PEDIDO-BACKEND-TAXA-VEIO.md` (repositório do front).

- **Taxa:** de 0 a 10% por mina (`Veins.MaxFeePercent`), grátis. Toda mina nasce com 5% (`Veins.DefaultFeePercent`), para o dono descobrir a taxa ao receber; ele pode baixar até 0% ou subir. Sai do minério **base** do visitante: o jogo não cria minério, e o extra do drop em dobro não paga. É fixada na ocupação (`OccupantFee`), como o minério. A mina abandonada não cobra.
- **Fração:** cada minério base soma a taxa a `FeeProgress`, e o que completa 100 vai para o dono. **`FeeProgress` é da mina e não zera quando o visitante sai**; senão bastaria minerar 9, sair e voltar para nunca pagar.
- **O que conta para quem:** XP e diárias do visitante usam os drops antes da taxa; inventário, coleção e `Collector`, depois. O dono conta a taxa em `Quartz`, `Gems`, coleção e `Collector` quando coleta.
- **Coleta:** a taxa fica em `MineVein.FeeOres`, fora do vagonete, e sai só no `collect-cart`, no campo `fee`. `CartEmpty` só sem vagonete e sem taxa. Coleta só de taxa não conta em `Cart` nem em `FullCart`. `upgrade-cart` e `production` esvaziam o vagonete, mas não entregam a taxa.
- **Veio Profundo:** skill `VeinCapacity` (`SkillType` = 12), 3 níveis, com jogador 12 e `MineSlots` 2 no primeiro. É o teto; a ampliação é paga por mina (`VeinUpgrades`: 400, 500 e 600 por 100, 200 e 300 quartzos). Pode ser feita com alguém minerando.
- **Tamanho por linha:** a recuperação (`RecoveryDays`, 3 dias para encher qualquer veio) e a reabertura (metade) usam `MineVein.Capacity`, também em `GameRules.OpenVeins`, que roda no banco. Mudar `Veins.Capacity` ou `VeinUpgrades` na configuração não altera as minas que já existem, como no vagonete.
- **Ampliação (`GameRules.UpgradeVein`):** grava antes o que voltou no ritmo antigo, conserva a fração do minério em recuperação e soma a diferença de tamanho. A vaga vencida é liberada antes, senão o prazo dela seria descontado de novo.
- **Rotas:** `POST mines/{n}/vein-fee` e `POST mines/{n}/upgrade-vein`. `veins/occupy` recebe `feePercent`, a taxa vista na tela (ausente = 0, então um cliente que não manda o campo só entra em mina de 0%). `GET veins?sort=fee` põe a menor taxa primeiro; sem ele, a taxa desempata entre veios iguais.
- **Respostas:** `feePercent` nas minas disponíveis e em `currentVein`; `feePercent`, `level` e `fee` em `mines[].vein`; `veinUpgrades` e `maxVeinFeePercent` no `state`; `fee` em `veins/mine` e `collect-cart`.
- **Erros:** 65 a 68 (`InvalidVeinFee`, `VeinFeeChanged`, `VeinUpgradeLocked`, `VeinMaxLevel`). Quem já ocupa a mina e chama `occupy` de novo não passa pela conferência da taxa.
- **Missões:** `VeinTraining` (39) e `VeinUpgrade` (40), entre `FirstPotion` e `OpenDeposits`. Nenhuma pede para definir a taxa, porque empurraria todos a cobrar. Sem diária nova.
- **Migration:** `AddVeinFeeAndLevel`. As minas que já existem ficam com 300, nível 0 e taxa 0, e a recuperação em andamento segue igual. Aplicar antes de publicar; o backend anterior continua funcionando com ela.
- **Migration `SetDefaultVeinFee`:** passa a taxa de todas as minas existentes para 5%, sem mexer em `OccupantFee`, no que resta nem na recuperação. **Aplicar em produção junto com `AddVeinFeeAndLevel`, antes de publicar**: depois que os donos puderem escolher a taxa, ela apagaria a escolha deles. Também muda para 5 o padrão da coluna no banco, para as minas que o backend anterior criar até a publicação.
- **Conferido no Postgres local:** migration com dados (ida e volta), a lista no banco contra a conta em C# com tamanhos misturados, e o visitante minerando enquanto o dono coleta, muda a taxa e amplia.
- **Simulação:** `SIMULACAO-ECONOMIA.md`, "Taxa e Veio Profundo".
