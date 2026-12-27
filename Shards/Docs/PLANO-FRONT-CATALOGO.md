# Ancestral Shards — Plano do front: catálogo de minérios, ametista e regras de combate

Contrato para o front consumir as Evoluções 8 e 9 do backend (ver `PLANO.md`, seções 14 e 15). É a base das minas finitas com defesa (`PLANO-MINAS-FINITAS.md`): por enquanto, só **dados**.
**Nenhum comportamento do jogo mudou.** Só há campos novos no `GET /state` e um valor novo no enum de minérios. Os depósitos, o ataque, o contra-ataque e a energia de exploração vêm nas próximas fatias.

## 1. Convenções
As mesmas de `PLANO-FRONT-OFICINA.md` (rotas em `/Shards/...`, JSON camelCase, enums como nome, erros `{ code, message }`, rate limit de 30 req / 10 s).

## 2. O que mudou e o que NÃO mudou

| Item | Situação |
|---|---|
| `OreType` | Ganhou **`Amethyst`**: `Quartz \| Ruby \| Sapphire \| Emerald \| Amethyst`. A ametista **ainda não pode ser obtida** (só sairá dos depósitos): nunca aparece no inventário nem nas respostas de ação por enquanto. |
| `GET /state` | Dois campos **novos**: `ores[]` (catálogo de minérios, com ataque e defesa) e `combat` (matriz de efetividade entre elementos). |
| Enums novos | `OreKind` = `Currency \| Gem \| Exclusive`; `Element` = `Neutral \| Root \| Flow \| Sun \| Heart \| Voice \| Vision \| Crown` (**só o quartzo é `Neutral`**). |
| `state.workshop[].gems` | **Inalterado**: continua só com Ruby, Sapphire e Emerald. A ametista não é lapidável ainda (`craftable: false`). |
| `state.inventory`, `GET /inventory`, `productions`, missões, diárias | **Inalterados**. |
| `POST /workshop/craft` com `"gem": "Amethyst"` | `400 InvalidGem`, como Quartz. |
| Erros | Nenhum novo. |

> **Atenção para quem renderiza por tipo de minério:** o valor `Amethyst` aparece em `state.ores[]`. Qualquer `switch`/mapa de ícone por `OreType` precisa ter um caso padrão (ou o novo caso), para não quebrar.
>
> **Atenção para quem já leu `state.combat` numa versão anterior:** o formato mudou. `elementCycle`, `advantage` e `disadvantage` **foram removidos** e `effectiveness[]` entrou no lugar (ver §4).

## 3. `state.ores[]` — catálogo de minérios
Uma entrada por minério, na ordem da configuração (Quartz, Ruby, Sapphire, Emerald, Amethyst). Vem da configuração do servidor: **não coloque esses valores no código**.

```json
"ores": [
  { "oreType": "Quartz",   "kind": "Currency",  "element": "Neutral", "craftable": false, "attack": [], "defense": [] },
  { "oreType": "Ruby",     "kind": "Gem",       "element": "Root",    "craftable": true,
    "attack":  [ { "stage": "Polished", "attack": 4 },  { "stage": "Faceted", "attack": 32 } ],
    "defense": [ { "stage": "Polished", "defense": 2 }, { "stage": "Faceted", "defense": 16 } ] },
  { "oreType": "Sapphire", "kind": "Gem",       "element": "Vision",  "craftable": true,  "attack": [ ... ], "defense": [ ... ] },
  { "oreType": "Emerald",  "kind": "Gem",       "element": "Heart",   "craftable": true,  "attack": [ ... ], "defense": [ ... ] },
  { "oreType": "Amethyst", "kind": "Exclusive", "element": "Crown",   "craftable": false,
    "attack":  [ { "stage": "Polished", "attack": 1 },  { "stage": "Faceted", "attack": 8 } ],
    "defense": [ { "stage": "Polished", "defense": 5 }, { "stage": "Faceted", "defense": 40 } ] }
]
```

- `kind`: `Currency` é o quartzo (moeda: sem elemento, ataque nem defesa); `Gem` são as gemas de mina comum; `Exclusive` são os que não saem das minas: uns dos depósitos (ametista, ouropigmento, jaspe, aragonita), outros só das incursões (turquesa, ágata, citrino).
- `element`: elemento do minério. **Todo minério tem elemento, menos o quartzo.** O elemento é um **chacra**: `Root` (Raiz, rubi), `Heart` (Coração, esmeralda), `Vision` (Visão, safira) e `Crown` (Coroa, ametista), mais `Flow` (Fluxo, aragonita) `Sun` (Sol, ouropigmento) e `Voice` (Voz, turquesa). Jaspe e ágata também são `Root`; o citrino também é `Flow`. Os exemplos abaixo e acima são parciais: a lista completa vem do servidor.
- `craftable`: a oficina aceita lapidar este minério.
- `attack` e `defense`: pontos por **estágio lapidado**. A mesma gema serve para atacar ou para defender (no futuro, o jogador divide o que leva entre as duas coisas). Gema **bruta não ataca nem defende** (não há entrada `Raw`).
- **Perfis atuais (polida; a facetada multiplica por 8):** Rubi ataca (4 de ataque e 2 de defesa), Safira defende (2 e 4), Esmeralda é equilibrada (3 e 3), Ametista é defensiva (1 e 5). Valores **iniciais**, sujeitos a ajuste.

## 4. `state.combat` — matriz de efetividade

```json
"combat": {
  "effectiveness": [
    { "attacker": "Root", "defender": "Heart", "multiplier": 1.5 },
    { "attacker": "Heart", "defender": "Vision", "multiplier": 1.5 },
    { "attacker": "Heart", "defender": "Crown", "multiplier": 1.5 },
    { "attacker": "Vision", "defender": "Crown", "multiplier": 1.5 },
    { "attacker": "Vision", "defender": "Root", "multiplier": 1.5 },
    { "attacker": "Crown", "defender": "Root", "multiplier": 1.5 },
    { "attacker": "Heart", "defender": "Root", "multiplier": 0.75 },
    { "attacker": "Vision", "defender": "Heart", "multiplier": 0.75 },
    { "attacker": "Crown", "defender": "Heart", "multiplier": 0.75 },
    { "attacker": "Crown", "defender": "Vision", "multiplier": 0.75 },
    { "attacker": "Root", "defender": "Vision", "multiplier": 0.75 },
    { "attacker": "Root", "defender": "Crown", "multiplier": 0.75 }
  ]
}
```

Cada par diz o **multiplicador do ataque** do elemento `attacker` contra a defesa do elemento `defender`: `1.5` é vantagem, `0.75` é desvantagem, `0` seria imune. **Par que não aparece vale 1** (inclusive elementos iguais). A regra está em `PLANO.md`, seção 28, e os pares de hoje nas seções 29 e 35. A matriz cresce por configuração quando entrarem elementos novos, então **não presuma quantos elementos existem nem um ciclo fechado**: leia o que vier.

```ts
function elementMultiplier(c: Combat, attacker: Element, defender: Element): number {
  return c.effectiveness.find(e => e.attacker === attacker && e.defender === defender)?.multiplier ?? 1;
}
```

Use para tooltips e para desenhar a roda de vantagens (a partir dos pares com `multiplier > 1`). O servidor é quem calcula o dano de verdade (nas próximas fatias); a função do front é **só informativa**.

## 5. Interfaces TypeScript

```ts
export type OreType = 'Quartz' | 'Ruby' | 'Sapphire' | 'Emerald' | 'Amethyst' | 'Orpiment' | 'Jasper' | 'Aragonite' | 'Turquoise' | 'Agate' | 'Citrine';
export type OreKind = 'Currency' | 'Gem' | 'Exclusive';
export type Element = 'Neutral' | 'Root' | 'Flow' | 'Sun' | 'Heart' | 'Voice' | 'Vision' | 'Crown';

export interface OreAttack  { stage: ItemStage; attack: number; }
export interface OreDefense { stage: ItemStage; defense: number; }
export interface OreInfo {
  oreType: OreType; kind: OreKind; element: Element; craftable: boolean;
  attack: OreAttack[]; defense: OreDefense[];
}

export interface Effectiveness { attacker: Element; defender: Element; multiplier: number; }
export interface Combat { effectiveness: Effectiveness[]; }

// ShardsState ganha:
//   ores: OreInfo[];
//   combat: Combat;
```

## 6. O que o front pode fazer agora (opcional, sem depender de nada novo)
- Mostrar elemento, ataque e defesa nas gemas polidas e facetadas do inventário/oficina (ícone do elemento; ataque e defesa no tooltip).
- Uma tela de "guia de chacras" com a roda de vantagens, lendo `state.combat.effectiveness`.
- Preparar o tratamento do novo `OreType` (`Amethyst`).

## 7. O que vem depois (não implementar ainda)
Depósitos semanais com defesa, ataque e contra-ataque com gemas, energia de exploração e extração de ametista (`PLANO-MINAS-FINITAS.md`). Cada fatia vira um contrato próprio.
