# Ancestral Shards — Plano do front: extrair do depósito, esgotamento, missões e ametista lapidável

Contrato para o front consumir a Evolução 12 do backend (ver `PLANO.md`, seção 18): a **fatia 4, a última das minas finitas** (`PLANO-MINAS-FINITAS.md`).
Depois de derrubar a defesa (`PLANO-FRONT-ATAQUE.md`), o jogador **extrai ametista** do depósito gastando **energia de exploração**, até o estoque acabar.
Pré-requisitos: `PLANO-FRONT-DEPOSITOS.md` e `PLANO-FRONT-ATAQUE.md`.

## 1. Convenções
As mesmas de `PLANO-FRONT-OFICINA.md` (rotas em `/Shards/...`, JSON camelCase, enums como nome, erros `{ code, message }`, rate limit de 30 req / 10 s).

## 2. O que mudou e o que NÃO mudou

| Item | Situação |
|---|---|
| `POST /Shards/deposits/{id}/mine` | **Rota nova** (§3). |
| `state.deposits.items[]` | Campo **novo** `canMine`; o `status` agora também pode ser **`Depleted`** (§4). |
| `state.deposits.items[]` | `unitsPerEnergy` e `xpPerEnergy` por depósito (a extração rende o minério do depósito). |
| `POST .../attack` | A resposta ganhou `missions[]` (missões que mudaram). |
| Missões | **6 novas** e a cadeia **reordenada** (§5). |
| Ametista | **Lapidável**: aparece em `state.workshop[].gems` e `POST /workshop/craft` aceita `"gem": "Amethyst"` (§6). |
| Erros | 1 novo: `DepositDefenseActive`. |
| Todo o resto | **Inalterado**. |

> **Atenção:** `OreType.Amethyst` agora aparece no inventário bruto (`state.inventory`, `GET /inventory`) e nas respostas de ação. Qualquer mapa de ícone por minério precisa tratá-lo. `state.workshop[].gems` passa de 3 para **4** entradas.

## 3. `POST /Shards/deposits/{id}/mine`

Corpo opcional, o mesmo da mineração ativa: `{ "times": 10 }` (sem corpo, 1). **`times` são pontos de energia de exploração** (1 a 100, `InvalidTimes` fora disso).

- Só funciona com a **defesa em zero** (depósito `Open` com `canMine: true`). A defesa derrubada **regenera**: em `items[]`, `nextDefenseRegenAtUtc` diz quando vem o próximo passo e `nextDefenseRegen` quantos pontos voltam (`null` e 0 quando não regenera). Passado esse instante, refaça o `GET /state`: `canMine` vira `false` e `canAttack` vira `true`, até um novo ataque zerar a defesa.
- Cada **ponto de energia** rende `unitsPerEnergy` unidades do **minério do depósito** (`items[].oreType`; ex.: Rubi 4 por ponto, Ametista 1) e `xpPerEnergy` de XP. O minério vem direto do depósito (sem sorteio).
- Se os pontos pedidos passam do **estoque restante**, o servidor extrai **só o que resta** e cobra só os pontos necessários (`units` e `energyCost` na resposta dizem quanto foi).
- Se a energia de exploração não cobre os pontos, responde `NotEnoughExploreEnergy` e **nada muda**. Desabilite o botão com `player.exploreEnergy`.
- A habilidade `DoubleDrop` **não** vale aqui.
- Ao zerar o estoque o depósito passa a **`Depleted`** e **libera uma vaga** do limite de abertos (`maxOpen`).

Resposta `200`:

```json
{
  "units": 12,
  "drops": [ { "oreType": "Ruby", "quantity": 12 } ],
  "xpGained": 3, "levelUp": false,
  "energyCost": 3, "depleted": false,
  "deposit":   { "id": 41, "oreType": "Ruby", "status": "Open", "stockRemaining": 655, "canMine": true, "...": "..." },
  "inventory": [ { "oreType": "Ruby", "quantity": 12 } ],
  "player":    { "exploreEnergy": 69, "level": 1, "skillPoints": 1, "...": "..." },
  "deposits":  { "openCount": 1, "unlockedTier": 1, "items": [ ... ] },
  "missions":  [ { "type": "Extractor", "progress": 12, "goal": 100, "...": "..." } ]
}
```

- `drops[]`: o que rendeu (um minério, mas trate como lista). `energyCost`: pontos de energia gastos.
- `inventory`: minério **bruto** do jogador (mesmo formato de `state.inventory`); os estágios lapidados saem em `GET /inventory`.
- `deposit`, `player`, `deposits` e `missions` já vêm **atualizados**: substitua no estado do cliente. `levelUp` indica que subiu de nível (e ganhou ponto de habilidade).

## 4. Campos novos no state

```json
"deposits": { "unlockedTier": 1, "items": [ { "id": 41, "oreType": "Ruby", "status": "Open", "defenseCurrent": 0, "stockRemaining": 655, "unitsPerEnergy": 4, "canMine": true, "canAttack": false } ] }
```

- `items[].canMine`: dá para extrair agora (defesa zero, `Open` e estoque > 0). Falso para `Sealed`, defesa parcial, `Depleted` ou expirado.
- `unitsPerEnergy`: unidades por ponto de energia; para mostrar "quantos pontos até esgotar" use `ceil(stockRemaining / unitsPerEnergy)`.
- `status: "Depleted"`: esgotado. Pode continuar aparecendo no bloco até virar a semana; mostre como "esgotado" (sem ações).
- Um depósito `Open` com `defenseCurrent: 0` e `stockRemaining > 0` é o "pronto para extração" que a fatia anterior sinalizava (`broken: true` no ataque).

## 5. Missões (cadeia reordenada e 6 novas)

> **Atualização:** o trecho das gemas mudou de ordem e ganhou `CartLevel2`. Vale a seção 30 do `PLANO.md`.

A cadeia de missões foi **reordenada** para o começo do jogo incentivar a renda (minas, vagonete, drop duplo e gema) antes da oficina e dos depósitos. Ordem atual (cada uma só ativa depois de resgatar a anterior):

`FirstPickaxe` > `Specialization` > `OperationalExpansion` (mina 2) > `CartTraining` > `CartUpgrade` > **`DoubleDropTraining`** > `FullCart` > `ThirdMine` > `FirstGem` > `Diversification` > **`CartLevel3`** > `DoubleLuck` > `Collector` > `OpenWorkshop` > `FirstPolish` > `PolishBatch` > `FirstFacet` > `FullSet` > `FacetBatch` > **`OpenDeposits`** > **`FirstAttack`** > **`VaultOpened`** > **`Extractor`**

| `type` | Nome | Meta | Recompensa |
|---|---|---|---|
| `DoubleDropTraining` (nova) | Primeira Sorte | 1 ponto em Drop Duplo | 30 XP + 100 quartzo |
| `CartLevel3` (nova) | Vagonete Reforçado | vagonete nível 3 em alguma mina | 60 XP + 400 quartzo |
| `OpenDeposits` (nova) | Abrir os Depósitos | 1 ponto na skill Depósitos | 40 XP + 200 quartzo |
| `FirstAttack` | Primeiro Ataque | atacar um depósito | 50 XP |
| `VaultOpened` | Cofre Aberto | derrubar a defesa de um depósito | 80 XP + 500 quartzo |
| `Extractor` | Extrator | extrair 100 unidades | 100 XP + 1.000 quartzo |

- Seguem as regras das outras missões; as de condição **já nascem concluídas** se o jogador já fez a ação. `FullCart` e `ThirdMine` mudaram de posição (vieram para o começo); as recompensas de `FullCart` ganharam 100 quartzo.
- `OpenWorkshop` e `OpenDeposits` exigem um **nível mínimo do jogador** (ver `PLANO-FRONT-DEPOSITOS.md`, §4): mostre a missão com o requisito (a descrição já avisa).
- A resposta do **ataque real** (não a prévia) e a da **extração** trazem `missions[]` com as que mudaram. O resgate é o `POST /missions/{type}/claim` de sempre.
- A extração **não** avança as missões diárias.

## 6. Ametista lapidável

- `state.ores[]`: `Amethyst` agora tem `craftable: true`.
- `state.workshop[].gems` passa a listar `Amethyst` (4 gemas). `POST /workshop/craft` aceita `"gem": "Amethyst"` (polida: 5 brutas + quartzo; facetada: 3 polidas + quartzo, como as outras).
- A ametista lapidada (perfil de defesa 5 polida / 40 facetada, ataque fraco) é a **melhor gema defensora** para o contra-ataque dos depósitos seguintes (`PLANO-FRONT-ATAQUE.md`).
- `Collector` e `FullSet` (missões de coleção) continuam pedindo só Rubi, Safira e Esmeralda.

## 7. Erros (`400`, corpo `{ code, message }`)

| `code` | Quando |
|---|---|
| `DepositDefenseActive` | **Novo.** A defesa do depósito ainda não é zero. Ataque primeiro. |
| `NotEnoughExploreEnergy` | A energia de exploração não cobre os pontos pedidos. Nada é gasto. |
| `InvalidTimes` | `times` (pontos de energia) fora de 1 a 100. |
| `DepositDepleted` | O depósito já se esgotou. |
| `DepositExpired` / `DepositNotFound` | Oferta intocada de semana passada / id inexistente ou de outro jogador. |

`409 ConcurrencyConflict` vale como nas outras rotas (repita a chamada).

## 8. Sugestões de tela (livres)
- No cartão do depósito `Open` com `canMine`: seletor de pontos de energia (1 até `min(ceil(estoque / unitsPerEnergy), exploreEnergy, 100)`), mostrando quantas unidades isso rende, e botão "Extrair".
- Após esgotar, mostrar o cartão como concluído (sem botões) e o saldo de ametista; sugerir levá-la à oficina para lapidar como defesa.
- Destacar a missão `Extractor` com a barra de progresso (`progress` / `goal`).
