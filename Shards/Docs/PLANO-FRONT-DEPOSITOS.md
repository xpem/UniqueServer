# Ancestral Shards — Plano do front: depósitos (skill, oferta semanal e troca) e energia de exploração

Contrato para o front consumir os depósitos (minas finitas) do backend (ver `PLANO.md`, seções 16 e 20). **Este é o contrato final**: ele já inclui a revisão em que o depósito rende um **minério sorteado**, a **defesa depende da raridade do minério**, a **semana começa no sábado** e os depósitos são uma **skill** (`Deposits`) com **pré-requisitos de nível**.
Neste contrato o jogador **vê** as ofertas da semana e pode **trocá-las**. Atacar está em `PLANO-FRONT-ATAQUE.md` e extrair em `PLANO-FRONT-EXTRACAO.md`.

## 1. Convenções
As mesmas de `PLANO-FRONT-OFICINA.md` (rotas em `/Shards/...`, JSON camelCase, enums como nome, erros `{ code, message }`, rate limit de 30 req / 10 s).

## 2. Resumo do que existe

| Item | O que é |
|---|---|
| `GET /state` → `player` | 4 campos da **energia de exploração** (§3). |
| `GET /state` → `skills[]` | Skill nova **`Deposits`** (níveis 1 a 3) e o campo `nextRequirement` em toda skill (§4). |
| `GET /state` → `deposits` | Objeto com as ofertas da semana e as trocas (§5). **`null` até a skill `Deposits` ter ao menos nível 1.** |
| `POST /Shards/deposits/{id}/rotate` | Troca uma oferta intocada (§6). |
| Erros | `SkillLocked` (§4) e os de depósito (§7). |

## 3. `player` — energia de exploração (segunda barra)

```json
"player": {
  "energy": 100, "maxEnergy": 100, "secondsPerEnergy": 216, "nextEnergyAtUtc": null,
  "exploreEnergy": 72, "exploreMaxEnergy": 72, "exploreSecondsPerEnergy": 1200, "nextExploreEnergyAtUtc": null
}
```

- Mesma regra da energia normal: cada ponto leva `exploreSecondsPerEnergy` segundos (**1.200 s = 20 min**; **24 h para encher os 72 pontos**, um dia inteiro de regeneração: quem visita 1 vez por dia aproveita tudo). `nextExploreEnergyAtUtc` é `null` com a barra cheia.
- Só a **extração** e o **contra-ataque** do ataque gastam essa barra. A mineração ativa continua usando `energy`.
- Os valores (72 e 1.200 s) vêm da configuração: **não os coloque no código**.

## 4. A skill `Deposits` e os pré-requisitos de skill

`Deposits` é uma skill como as outras (`POST /Shards/skills/distribute` com `"skillType": "Deposits"`), **1 ponto por nível**, níveis de 1 a 3. **Cada nível libera os minérios de uma raridade a mais** nas ofertas semanais (nível 1: raridade 1; nível 2: até a raridade 2; nível 3: até a 3). Sem pontos na skill, `state.deposits` é `null`.

**Pré-requisitos (novos para algumas skills).** Cada item de `state.skills[]` ganhou `nextRequirement`:

```json
{ "type": "Deposits", "level": 0, "maxLevel": 3,
  "nextRequirement": { "minPlayerLevel": 14, "requiresSkill": "Workshop", "requiresSkillLevel": 1, "met": false } }
```

- `nextRequirement`: o que falta para **subir o próximo nível** (nível mínimo do jogador e, se houver, outra skill num nível). É `null` no nível máximo ou quando a skill não tem pré-requisito (MineSlots, CartCapacity e DoubleDrop não têm).
- `met`: o jogador **já atende**. Com `met: false` mostre a skill **bloqueada** (cadeado) e o motivo; com `met: true` o botão de gastar o ponto funciona (se houver ponto).
- Tentar subir uma skill bloqueada responde `400 SkillLocked` (a mensagem diz o nível e a skill que faltam) e **não gasta o ponto**.
- Valores iniciais (vêm da configuração, **não os coloque no código**): **Oficina** nível 1 exige jogador nível **10** e nível 2 exige **14**; **Depósitos** nível 1 exige jogador **14** e Oficina 1, nível 2 exige **17** e Oficina 1, nível 3 exige **20** e Oficina 2 (facetadas).
- O jogador só ganha pontos ao subir de nível (1 por nível), e as 8 skills somam 42 pontos.

## 5. `state.deposits` — ofertas da semana

`null` enquanto a skill `Deposits` estiver no nível 0 e o jogador não tiver depósito já atacado. Depois:

```json
"deposits": {
  "weekStart": "2026-10-03",
  "resetsAtUtc": "2026-10-10T03:00:00Z",
  "openCount": 0, "maxOpen": 3,
  "unlockedTier": 1, "maxTier": 3,
  "rerolls": { "used": 0, "freeLeft": 1, "nextCost": null, "canAfford": true },
  "items": [
    {
      "id": 41, "slot": 1, "oreType": "Ruby", "rarity": 1, "tier": "Light", "element": "Root",
      "defenseCurrent": 52, "defenseMax": 52,
      "stockRemaining": 693, "stockMax": 693,
      "status": "Sealed", "canRotate": true, "canAttack": true, "canMine": false,
      "counterRatio": 0.05, "expiresAtUtc": "2026-10-10T03:00:00Z",
      "unitsPerEnergy": 4, "xpPerEnergy": 1
    },
    { "id": 42, "slot": 2, "oreType": "Sapphire", "rarity": 1, "...": "..." },
    { "id": 43, "slot": 3, "oreType": "Ruby", "rarity": 1, "...": "..." }
  ]
}
```

**Bloco**
- `weekStart`: o **sábado** que abriu a semana do jogo. A semana vira **no sábado, 00:00 de Brasília** (`resetsAtUtc`, a mesma hora da virada das diárias). Use `resetsAtUtc` para a contagem regressiva.
- `unlockedTier`: a raridade mais alta liberada pela skill (0 a `maxTier`); `maxTier`: a raridade mais alta do jogo. Use-os para mostrar "faixas 2 e 3 bloqueadas" e o que falta.
- `openCount` / `maxOpen`: depósitos **já atacados** e ainda não esgotados / limite ao mesmo tempo (3). Atacar um depósito intocado com o limite cheio é recusado (`TooManyOpenDeposits`).
- `rerolls`: trocas da semana, somando os slots. `freeLeft` = trocas grátis que restam (1 por semana). `nextCost` = custo da próxima troca (`{ oreType, quantity }`), **`null` enquanto ainda há troca grátis**. `canAfford` = o inventário cobre a próxima. O custo cresce: 500, 1.000, 2.000... de quartzo (zera na semana nova).

**Item** (`items[]`: as ofertas da semana por `slot`, depois os já atacados de semanas anteriores, que continuam valendo)
- `id`: use nas rotas `rotate`, `attack` e `mine`.
- `slot`: posição na semana (1 a 3). **A dificuldade não vem do slot, vem do minério.**
- `oreType`: o minério que o depósito rende (`Ruby`, `Sapphire`, `Emerald`, `Amethyst`). É sorteado entre os minérios das raridades liberadas, com **peso pela raridade** (os mais raros aparecem menos). O quartzo nunca aparece.
- `rarity` / `tier`: raridade do minério (1 a 3) e o nome da faixa (`Light`, `Medium`, `Hard`). **A defesa depende da raridade** (maior raridade, mais defesa e mais contra-ataque).
- `element`: o elemento **do minério** (Rubi Raiz, Safira Visão, Esmeralda Coração, Ametista Coroa, Ouropigmento Sol, Jaspe Raiz, Aragonita Fluxo). Use `state.combat.effectiveness[]` para mostrar vantagem e desvantagem contra as gemas do jogador.
- `defenseCurrent` / `defenseMax`: pontos de defesa a derrubar. `stockRemaining` / `stockMax`: o que há para extrair, **em unidades do minério** (o estoque de minérios baratos é maior em unidades).
- `unitsPerEnergy`: unidades extraídas por **ponto** de energia de exploração (minério barato rende mais por ponto, o raro menos, para o prêmio por energia ser parecido). `xpPerEnergy`: XP por ponto gasto na extração.
- `status`: `Sealed` (intocado), `Open` (já atacado, persiste até esgotar), `Depleted`, `Expired`. Ofertas intocadas de semanas passadas **não são enviadas** (já contam como expiradas).
- `canRotate` (só `Sealed`), `canAttack`, `canMine` (ver os contratos de ataque e extração). `expiresAtUtc`: quando a oferta intocada expira (a virada da semana); `null` se já foi atacada.
- `counterRatio`: contra-ataque por ponto de dano (0,05 = 5%).

**A oferta nasce sozinha:** a primeira leitura do state em cada semana cria as 3 ofertas (e as de uma skill recém-subida só aparecem na semana seguinte). Não há rota para "pedir" ofertas, e leituras repetidas devolvem as mesmas. **Quem já tem depósito atacado vê o bloco mesmo sem a skill.**

## 6. `POST /Shards/deposits/{id}/rotate` — trocar uma oferta

Sem corpo. Troca uma oferta **intocada da semana** por outra **no mesmo slot**: o **minério sempre muda** (e com ele o elemento), e a defesa e o estoque são sorteados de novo. O `id` da oferta é o mesmo, e o minério novo respeita a raridade liberada pela skill.

- A **primeira troca da semana é grátis** (vale para qualquer slot); as seguintes custam quartzo (500, 1.000, 2.000...).
- Recusa se a oferta já foi atacada, expirou, não é do jogador ou não existe.

Resposta `200`:

```json
{
  "deposit":  { "id": 41, "slot": 1, "oreType": "Sapphire", "...": "..." },
  "spent":    { "oreType": "Quartz", "quantity": 500 },
  "inventory": [ { "oreType": "Quartz", "quantity": 1100 } ],
  "deposits": { "weekStart": "...", "rerolls": { "used": 2, "freeLeft": 0, "nextCost": { "oreType": "Quartz", "quantity": 1000 }, "canAfford": true }, "items": [ ... ] }
}
```

- `deposit`: a oferta nova. `spent`: o que custou (`null` se foi a grátis). `inventory`: o minério bruto atualizado. `deposits`: o bloco inteiro, atualizado: **basta substituí-lo no estado do cliente**.
- Sem o quartzo da próxima troca, `400 NotEnoughResources` e nada muda. Desabilite o botão com `rerolls.canAfford`.

## 7. Erros (`400`, corpo `{ code, message }`)

| `code` | Quando |
|---|---|
| `SkillLocked` | Tentar subir uma skill cujo pré-requisito (nível do jogador ou outra skill) não está atendido. |
| `DepositNotFound` | O `id` não existe ou não é do jogador. |
| `DepositNotRotatable` | O depósito já foi atacado (ou esgotado): só intocado pode ser trocado. |
| `DepositExpired` | A oferta intocada é de uma semana que já virou. |
| `NotEnoughResources` | Falta quartzo para a troca. |

`409 ConcurrencyConflict` vale como nas outras rotas (repita a chamada).

## 8. Sugestões de tela (livres)
- Cartões lado a lado com o ícone do **minério**, o elemento, a barra de defesa, o estoque, quanto rende por energia e a contagem regressiva até `resetsAtUtc`; botão "Trocar" com o custo de `rerolls.nextCost` (ou "Grátis").
- Mostrar a raridade como a dificuldade ("Light", "Medium", "Hard") e, para as faixas ainda não liberadas, um aviso com o próximo nível da skill (`unlockedTier` e `skills[].nextRequirement`).
- Na tela de habilidades, mostrar `nextRequirement` de cada skill (cadeado e motivo) e esconder a seção de depósitos enquanto `deposits` for `null`.
