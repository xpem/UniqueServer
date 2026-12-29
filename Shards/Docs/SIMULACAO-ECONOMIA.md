# Ancestral Shards — Simulação da economia

Simulação com **valores esperados** (sem sorteio), em passos de 1 hora, sobre o balanceamento **real** do jogo (`Shards:Balance` do `appsettings.json`).
Serve para dimensionar as **minas finitas** (defesa por raridade, estoque, energia de exploração) e o desbloqueio por nível. Ferramenta: `Shards/tools/simulate_economy.py`.

```bash
python Shards/tools/simulate_economy.py --days 90 --markdown     # regenera as tabelas desta página
python Shards/tools/simulate_economy.py --raw-gem-value 2.5 --explore-minutes-per-point 20   # o teto da barra de exploração vem da configuração
```

> **Como ler:** é um jogador "otimizador" que compra tudo assim que pode (minas, produção em gema, vagonete) e lapida só com o que **sobra**. Não é a média dos jogadores:
> serve para achar **gargalos e ordens de grandeza**. Refazer a simulação a cada mudança de balanceamento.
>
> **Perfis de visita:** a maioria dos jogadores visita **1 vez por dia** ou **a cada 2 dias**; só alguns visitam várias vezes por dia. Em cada visita o jogador gasta toda a energia (normal e de exploração) e as barras só acumulam até o teto. Por isso os perfis **assíduo (4x por dia), diário (1x) e a cada 2 dias** aparecem lado a lado (seções 2b e 3.6). **O diário é a referência de calibração.**

## Conclusões

1. **Depois de ~25 dias, o quartzo não tem mais onde ser gasto.** Quem joga só com quartzo compra tudo (5 minas, vagonetes no nível 5) em ~23 dias (4 visitas por dia) ou ~28 dias (2 visitas) e acumula ~3.000 quartzos por dia sem destino (159 mil no dia 90). O quartzo **inflaciona**. As minas finitas (munição em quartzo) e o mercado são justamente os ralos que faltam.
2. **Converter minas em gema hoje é prejuízo.** Uma mina em gema dá só 10% de quartzo; o jogador que converte todas as minas (2 a 5) cai de ~3.060 para ~730 quartzos por dia (−76%), leva ~83 dias para completar os vagonetes e, com a política "compras estruturais primeiro" do simulador, nunca chega a lapidar. As gemas só se pagam por missões; **o retorno vai ter que vir dos depósitos e do mercado**.
3. **As gemas brutas sobram (~95%).** Uma mina em gema rende ~427 gemas por dia; uma facetada gasta só 15 brutas. O que limita o ataque é o **quartzo** da lapidação (700 por facetada), não as gemas. Sem mercado, a gema bruta vale ~0.
4. **A estratégia mista é a mais forte.** Gemas só em 2 minas, com a mineração ativa e as outras minas em quartzo: ~2.200 quartzos e ~850 gemas por dia, o que sustenta **~100 pontos de ataque por dia** (≈ 3 facetadas de Rubi, de 32 pontos cada), contra ~33 de quem converte tudo. O jogo premia **equilibrar** quartzo e gema, o que é bom.
5. **O vagonete é a progressão de quem visita pouco; só o nível 5 sobra.** Para o assíduo o nível 1 já basta; para o **diário** o nível 4 é o último que rende (+130 minérios por dia por mina, retorno em ~38 dias) e o nível 5 rende só +25 por dia (~240 dias de retorno com o custo atual de 6.000), porque o vagonete já passa de um dia de produção (475); para quem visita **a cada 2 dias** todos os níveis rendem (o nível 5 dá +75 por dia, ~80 dias com o custo atual). O nível 5 só serve a quem passa mais de 1 dia fora (tabela 3.6).
6. **Quem visita pouco produz bem menos, e o gargalo muda.** O jogador "misto" faz ~101 pontos de ataque por dia visitando 4x por dia, **~75 visitando 1x** e **~23 visitando a cada 2 dias** (tabela 2b). Para o diário, a mineração ativa são ~100 minérios por dia (a energia normal só acumula 100), contra ~475 do vagonete de UMA mina: o vagonete pesa muito mais que a energia normal. Na energia de exploração, o teto de **72** (um dia cheio de regeneração, valor atual) deixa o diário aproveitar tudo o que acumula (72 por dia) e o casual 36 por dia; com o teto antigo de 30, o diário extrairia só 30 por dia (tabela 3.6).
7. **Os pontos de habilidade agora duram até o dia ~97 (diário).** As 8 skills somam **42 pontos** (1 por nível do jogador): o assíduo chega ao nível 42 no dia ~34, o **diário no dia ~97** e quem visita a cada 2 dias depois do dia 180 (rodar com `--days 180`). O total já foi 19 (dia ~29 no diário) e 31 (dia ~75).
8. **O início do jogo agora é protegido.** A oficina exige o nível 10 do jogador e a skill de depósitos o nível 14 (e a oficina); o diário libera a oficina no dia ~9 e os depósitos no dia ~16, com a renda de quartzo já montada. O primeiro depósito (faixa mais fácil) custa ~2 facetadas (1.400 quartzos e 30 gemas brutas), cerca de **3 dias de renda do diário** (1 dia do assíduo, 5 do casual): cabe sem travar minas e vagonetes (tabela 3.7).
9. **Vagonete níveis 6 e 7 (800 por 9.000 e 950 por 13.000) só servem a quem passa mais de 1 dia fora:** +100 e +75 minérios por dia por mina no casual, zero no diário e no assíduo. São também um ralo de quartzo (110 mil nas 5 minas). O simulador compra tudo o que é estrutural antes de lapidar, então a primeira polida do perfil misto aparece bem mais tarde nas tabelas (ou some): é efeito dessa política, não uma trava do jogo. O front mostra em quantas horas cada nível enche.
10. **`GemAttack` (+2% de dano por nível, até +20%) torna os depósitos mais lucrativos:** no máximo, o prêmio/custo vai de 1,27x a 1,56x sem vantagem e até **2,40x** com vantagem (tabela 3.5; antes o teto era 1,81x). Se ficar generoso demais, baixe `GemAttack.BonusPerLevel` ou `Deposits.PrizePerDefense`.
11. **`MaxEnergy` (100 a 150) e `MaxExploreEnergy` (72 a 108) só aumentam o teto, não o ritmo.** No diário a energia normal rende até +50 minerações por dia, com +3% a +5% de quartzo e até +50% do XP da mineração (por isso exige o nível 10); o assíduo não ganha nada. A exploração só ajuda quem passa mais de 1 dia fora (36 para 54 pontos por dia no casual). O teto de 108 fica abaixo dos 120 que o contra-ataque da faixa difícil custa sem defesa: acima disso as gemas de defesa perderiam o papel.

## Depósitos por raridade do minério (revisão da Evolução 13)

Os depósitos passaram a render **qualquer minério de depósito** (Rubi, Safira, Esmeralda ou Ametista), sorteado por peso entre os que a skill de depósitos já libera. **A raridade do minério define a defesa**:

| Raridade (faixa) | Minérios | Defesa | Contra-ataque | Estoque (unid.) | Unid. por energia | Dias de energia p/ esgotar (diário, 72/dia) |
|---|---|---|---|---|---|---|
| 1 Light | Safira, Rubi | 50 | 5% | 1.000 / 667 | 6 / 4 | 2,3 |
| 2 Medium | Esmeralda | 100 | 10% | 667 | 2 | 4,6 |
| 3 Hard | Ametista | 200 | 20% | 667 | 1 | 9,3 |

- **Estoque em unidades = defesa x `Deposits.PrizePerDefense` (40) / valor do minério**, então o prêmio em quartzo-equivalente é o mesmo por ponto de defesa (~40) em qualquer minério. **Cada ponto de energia de exploração rende as unidades por energia do minério** (valor x unidades = ~12 q-eq. por ponto), senão um depósito de minério barato nunca valeria a energia.
- **Prêmio/custo (tabela 3.5):** de **1,21x a 1,36x** sem vantagem elemental e até **1,81x** com vantagem, calculado com o jogador escolhendo a opção mais barata contra o contra-ataque (defender com ametista facetada ou tomar o dano na energia). Com `PrizePerDefense` 30 o prêmio empatava ou perdia sem vantagem (0,91x a 1,02x), por isso subiu para 40.
- **Defesas ~4x menores que antes** (200/400/800 viraram 50/100/200), por pedido do dono do projeto ("fortes e difíceis demais"). Contra o que o jogador produz (~75 pontos de ataque por dia no diário): a faixa 1 cai em ~0,7 dia de produção, a 2 em ~1,3 e a 3 em ~2,7.
- **Contra-ataque (tabela 3.4):** a faixa 1 custa só ~0,1 barra de exploração sem defesa (nem vale defender: tomar o dano é mais barato que 1 facetada); a faixa 2 custa ~0,4 barra; a faixa 3 custa ~1,7 barras (defender com ametista compensa).
- **Ciclo semanal começando no sábado** (00:00 de Brasília); o depósito atacado persiste até se esgotar.

## Contra-ataque: defender com gemas ou tomar o dano na energia?

Regra: o contra-ataque que as gemas de defesa **não absorvem** tira **energia de exploração** (3 pontos por ponto, `Combat.EnergyPerCounterPoint`); o ataque é recusado se faltar energia (com prévia). As gemas de defesa só são gastas na medida do que absorvem. Pela tabela 3.3, cada ponto de defesa custa de 18 a 56 quartzos-equivalentes e um ponto de energia vale ~12: com 3 de energia por ponto, defender com Safira e Ametista compensa nas faixas altas, com Esmeralda fica no limite e com Rubi não compensa, o que **preserva os papéis das gemas**. A razão de contra-ataque por faixa (5% / 10% / 20%) fica em `Deposits.Tiers[].CounterRatio`.

## Recomendações

1. **Revisar com jogadores reais** o ritmo de desbloqueio (níveis 10, 14, 17 e 20), o prêmio dos depósitos (`PrizePerDefense`) e as defesas das faixas: tudo é configuração e a simulação roda de novo em segundos.
2. **Decidir se a gema bruta deve importar.** A lapidação é pesada em quartzo (100 por polida, 400 por facetada) e leve em gemas (5 e 3); com os depósitos rendendo gemas de graça, a gema bruta passa a ter fonte extra. O **mercado** (`PLANO-MERCADO.md`) é o lugar de dar valor a ela.
3. **Nível 5 do vagonete:** custo de 6.000 (só serve a quem passa mais de 1 dia fora). Nível 4 bom para o diário.
4. **Manter a simulação** como parte do fluxo: toda mudança de balanceamento (mercado, minérios novos, depósitos) deve rodar de novo antes de ir para a configuração.

## O que NÃO está modelado
Recompensas de missões e diárias (estimativa: cerca de 3.600 quartzos em missões únicas e algumas centenas por dia nas diárias), o mercado (não existe), os depósitos (só a análise paramétrica da seção 3), o tempo que o jogador demora para decidir, a variância (tudo é valor esperado) e jogadores que não seguem a estratégia otimizadora.

---


## 1. Renda por mina e por dia (valores esperados)

| visitas/dia | nível do vagonete | capacidade | entre visitas | minérios por coleta | minérios por dia (1 mina) |
|---|---|---|---|---|---|
| 2 | 0 | 100 | 12 h | 100 | 200 |
| 2 | 7 | 950 | 12 h | 238 | 475 |
| 4 | 0 | 100 | 6 h | 100 | 400 |
| 4 | 1 | 150 | 6 h | 119 | 475 |
| 4 | 2 | 220 | 6 h | 119 | 475 |
| 4 | 3 | 320 | 6 h | 119 | 475 |
| 4 | 4 | 450 | 6 h | 119 | 475 |
| 4 | 5 | 600 | 6 h | 119 | 475 |
| 4 | 6 | 800 | 6 h | 119 | 475 |
| 4 | 7 | 950 | 6 h | 119 | 475 |
| 6 | 0 | 100 | 4 h | 79 | 475 |
| 6 | 7 | 950 | 4 h | 79 | 475 |
| 1 | 0 | 100 | 24 h | 100 | 100 |
| 1 | 1 | 150 | 24 h | 150 | 150 |
| 1 | 2 | 220 | 24 h | 220 | 220 |
| 1 | 3 | 320 | 24 h | 320 | 320 |
| 1 | 4 | 450 | 24 h | 450 | 450 |
| 1 | 5 | 600 | 24 h | 475 | 475 |
| 1 | 6 | 800 | 24 h | 475 | 475 |
| 1 | 7 | 950 | 24 h | 475 | 475 |
| 0.5 | 0 | 100 | 48 h | 100 | 50 |
| 0.5 | 1 | 150 | 48 h | 150 | 75 |
| 0.5 | 2 | 220 | 48 h | 220 | 110 |
| 0.5 | 3 | 320 | 48 h | 320 | 160 |
| 0.5 | 4 | 450 | 48 h | 450 | 225 |
| 0.5 | 5 | 600 | 48 h | 600 | 300 |
| 0.5 | 6 | 800 | 48 h | 800 | 400 |
| 0.5 | 7 | 950 | 48 h | 950 | 475 |

Observação: com poucas visitas, o vagonete (não a energia) limita a renda; ampliar o vagonete só rende para quem visita pouco.

Mina em gema: por minério, 90% de gema e 10% de quartzo (a mina de quartzo dá 100% de quartzo). Ao trocar uma mina para gema, a renda de quartzo dela cai 90%.
Energia: 100 pontos, 16.67 por hora = 400 minerações ativas por dia (se todas forem gastas).

## 2. Linha do tempo de um jogador (90 dias)


### só quartzo, 4 visitas/dia

| dia | nível | minas | vagonetes | produção | quartzo guardado | quartzo/dia (média 7d) | gemas brutas/dia | gemas bruta/polida/facetada |
|---|---|---|---|---|---|---|---|---|
| 1 | 6 | 3 | 100 | QQQ | 239 | 1.039 | 0 | 0/0/0 |
| 3 | 12 | 4 | 2221 | QQQQ | 407 | 1.736 | 0 | 0/0/0 |
| 7 | 18 | 5 | 33322 | QQQQQ | 1.680 | 2.269 | 0 | 0/0/0 |
| 14 | 26 | 5 | 44433 | QQQQQ | 3.920 | 3.034 | 0 | 0/0/0 |
| 30 | 39 | 5 | 65555 | QQQQQ | 3.880 | 3.060 | 0 | 0/0/0 |
| 60 | 56 | 5 | 77776 | QQQQQ | 7.680 | 3.060 | 0 | 0/0/0 |
| 90 | 68 | 5 | 77777 | QQQQQ | 86.480 | 3.060 | 0 | 0/0/0 |

Marcos (dia em que acontece): mina 2: dia 1; mina 3: dia 1; vagonete nível 1: dia 1; mina 4: dia 2; vagonete nível 2: dia 3; mina 5: dia 4; vagonete nível 3: dia 5; vagonete nível 4: dia 10; vagonete nível 5: dia 18; vagonete nível 6: dia 29; vagonete nível 7: dia 45

### só quartzo, 2 visitas/dia

| dia | nível | minas | vagonetes | produção | quartzo guardado | quartzo/dia (média 7d) | gemas brutas/dia | gemas bruta/polida/facetada |
|---|---|---|---|---|---|---|---|---|
| 1 | 4 | 3 | 000 | QQQ | 0 | 500 | 0 | 0/0/0 |
| 3 | 8 | 4 | 1111 | QQQQ | 50 | 817 | 0 | 0/0/0 |
| 7 | 13 | 5 | 22222 | QQQQQ | 1.460 | 1.380 | 0 | 0/0/0 |
| 14 | 20 | 5 | 44333 | QQQQQ | 43 | 2.655 | 0 | 0/0/0 |
| 30 | 32 | 5 | 55555 | QQQQQ | 1.340 | 2.895 | 0 | 0/0/0 |
| 60 | 47 | 5 | 77766 | QQQQQ | 4.190 | 2.895 | 0 | 0/0/0 |
| 90 | 58 | 5 | 77777 | QQQQQ | 65.040 | 2.895 | 0 | 0/0/0 |

Marcos (dia em que acontece): mina 2: dia 1; mina 3: dia 1; vagonete nível 1: dia 2; mina 4: dia 3; vagonete nível 2: dia 4; mina 5: dia 6; vagonete nível 3: dia 8; vagonete nível 4: dia 13; vagonete nível 5: dia 22; vagonete nível 6: dia 33; vagonete nível 7: dia 50

### gemas em todas as minas 2+ (ativa na gema), lapida, 4 visitas/dia

| dia | nível | minas | vagonetes | produção | quartzo guardado | quartzo/dia (média 7d) | gemas brutas/dia | gemas bruta/polida/facetada |
|---|---|---|---|---|---|---|---|---|
| 1 | 6 | 3 | 100 | QSQ | 89 | 1.039 | 0 | 0/0/0 |
| 3 | 18 | 3 | 111 | QSR | 561 | 837 | 684 | 2.052/0/0 |
| 7 | 30 | 4 | 2211 | QSRE | 153 | 815 | 1.258 | 8.803/0/0 |
| 14 | 44 | 5 | 22222 | QSREE | 582 | 804 | 1.950 | 22.452/0/0 |
| 30 | 65 | 5 | 33333 | QSREE | 2.274 | 731 | 2.329 | 59.720/0/0 |
| 60 | 93 | 5 | 44443 | QSREE | 4.199 | 731 | 2.329 | 129.595/0/0 |
| 90 | 115 | 5 | 55544 | QSREE | 3.123 | 731 | 2.329 | 199.471/0/0 |

Marcos (dia em que acontece): mina 2: dia 1; mina 3: dia 1; mina 2 em Sapphire: dia 1; vagonete nível 1: dia 1; mina 3 em Ruby: dia 2; mina 4: dia 4; mina 4 em Emerald: dia 5; vagonete nível 2: dia 6; mina 5: dia 12; mina 5 em Emerald: dia 14; vagonete nível 3: dia 16; vagonete nível 4: dia 34; vagonete nível 5: dia 70

### mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 4 visitas/dia

| dia | nível | minas | vagonetes | produção | quartzo guardado | quartzo/dia (média 7d) | gemas brutas/dia | gemas bruta/polida/facetada |
|---|---|---|---|---|---|---|---|---|
| 1 | 6 | 3 | 100 | QSQ | 89 | 1.039 | 0 | 0/0/0 |
| 3 | 12 | 4 | 1111 | QSRQ | 199 | 1.050 | 499 | 1.496/0/0 |
| 7 | 18 | 5 | 22222 | QSRQQ | 489 | 1.320 | 699 | 4.894/0/0 |
| 14 | 26 | 5 | 43333 | QSRQQ | 422 | 2.133 | 850 | 10.841/0/0 |
| 30 | 39 | 5 | 55444 | QSRQQ | 3.788 | 2.210 | 850 | 24.435/0/0 |
| 60 | 56 | 5 | 66666 | QSRQQ | 7.100 | 2.210 | 850 | 49.923/0/0 |
| 90 | 68 | 5 | 77777 | QSRQQ | 1.512 | 2.210 | 850 | 74.031/276/0 |

Marcos (dia em que acontece): mina 2: dia 1; mina 3: dia 1; mina 2 em Sapphire: dia 1; vagonete nível 1: dia 1; mina 3 em Ruby: dia 2; mina 4: dia 3; vagonete nível 2: dia 4; mina 5: dia 7; vagonete nível 3: dia 8; vagonete nível 4: dia 14; vagonete nível 5: dia 26; vagonete nível 6: dia 41; vagonete nível 7: dia 63; primeira polida: dia 87

### mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 2 visitas/dia

| dia | nível | minas | vagonetes | produção | quartzo guardado | quartzo/dia (média 7d) | gemas brutas/dia | gemas bruta/polida/facetada |
|---|---|---|---|---|---|---|---|---|
| 1 | 4 | 3 | 000 | QQQ | 0 | 500 | 0 | 0/0/0 |
| 3 | 8 | 3 | 110 | QSR | 50 | 567 | 150 | 450/0/0 |
| 7 | 13 | 4 | 2211 | QSRQ | 5 | 651 | 366 | 2.565/0/0 |
| 14 | 20 | 5 | 33222 | QSRQQ | 1.772 | 1.424 | 776 | 7.998/0/0 |
| 30 | 32 | 5 | 44444 | QSRQQ | 3.010 | 2.042 | 853 | 21.634/0/0 |
| 60 | 47 | 5 | 66655 | QSRQQ | 7.264 | 2.042 | 853 | 47.230/0/0 |
| 90 | 58 | 5 | 77766 | QSRQQ | 11.518 | 2.042 | 853 | 72.826/0/0 |

Marcos (dia em que acontece): mina 2: dia 1; mina 3: dia 1; mina 2 em Sapphire: dia 2; mina 3 em Ruby: dia 2; vagonete nível 1: dia 3; mina 4: dia 5; vagonete nível 2: dia 7; mina 5: dia 10; vagonete nível 3: dia 12; vagonete nível 4: dia 19; vagonete nível 5: dia 32; vagonete nível 6: dia 48; vagonete nível 7: dia 72

### só quartzo, 1 visita/dia

| dia | nível | minas | vagonetes | produção | quartzo guardado | quartzo/dia (média 7d) | gemas brutas/dia | gemas bruta/polida/facetada |
|---|---|---|---|---|---|---|---|---|
| 1 | 3 | 2 | 00 | QQ | 0 | 200 | 0 | 0/0/0 |
| 3 | 5 | 3 | 100 | QQQ | 100 | 300 | 0 | 0/0/0 |
| 7 | 9 | 4 | 1111 | QQQQ | 750 | 450 | 0 | 0/0/0 |
| 14 | 13 | 5 | 22222 | QQQQQ | 1.460 | 930 | 0 | 0/0/0 |
| 30 | 21 | 5 | 44433 | QQQQQ | 4.802 | 2.065 | 0 | 0/0/0 |
| 60 | 32 | 5 | 66665 | QQQQQ | 6.158 | 2.638 | 0 | 0/0/0 |
| 90 | 40 | 5 | 77777 | QQQQQ | 11.282 | 2.638 | 0 | 0/0/0 |

Marcos (dia em que acontece): mina 2: dia 1; mina 3: dia 2; vagonete nível 1: dia 3; mina 4: dia 5; vagonete nível 2: dia 8; mina 5: dia 11; vagonete nível 3: dia 15; vagonete nível 4: dia 23; vagonete nível 5: dia 35; vagonete nível 6: dia 48; vagonete nível 7: dia 67

### só quartzo, 1 visita a cada 2 dias

| dia | nível | minas | vagonetes | produção | quartzo guardado | quartzo/dia (média 7d) | gemas brutas/dia | gemas bruta/polida/facetada |
|---|---|---|---|---|---|---|---|---|
| 1 | 3 | 2 | 00 | QQ | 0 | 200 | 0 | 0/0/0 |
| 3 | 4 | 3 | 000 | QQQ | 0 | 167 | 0 | 0/0/0 |
| 7 | 6 | 3 | 110 | QQQ | 250 | 193 | 0 | 0/0/0 |
| 14 | 9 | 4 | 1111 | QQQQ | 750 | 257 | 0 | 0/0/0 |
| 30 | 13 | 5 | 32222 | QQQQQ | 680 | 500 | 0 | 0/0/0 |
| 60 | 21 | 5 | 44433 | QQQQQ | 4.802 | 940 | 0 | 0/0/0 |
| 90 | 27 | 5 | 55555 | QQQQQ | 6.020 | 1.355 | 0 | 0/0/0 |

Marcos (dia em que acontece): mina 2: dia 1; mina 3: dia 3; vagonete nível 1: dia 5; mina 4: dia 9; vagonete nível 2: dia 15; mina 5: dia 21; vagonete nível 3: dia 29; vagonete nível 4: dia 45; vagonete nível 5: dia 69

### mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 1 visita/dia

| dia | nível | minas | vagonetes | produção | quartzo guardado | quartzo/dia (média 7d) | gemas brutas/dia | gemas bruta/polida/facetada |
|---|---|---|---|---|---|---|---|---|
| 1 | 3 | 2 | 00 | QQ | 0 | 200 | 0 | 0/0/0 |
| 3 | 5 | 3 | 000 | QSQ | 250 | 300 | 0 | 0/0/0 |
| 7 | 9 | 3 | 111 | QSR | 25 | 282 | 96 | 675/0/0 |
| 14 | 13 | 4 | 2211 | QSRQ | 5 | 369 | 270 | 2.565/0/0 |
| 30 | 21 | 5 | 33332 | QSRQQ | 160 | 966 | 473 | 9.315/0/0 |
| 60 | 32 | 5 | 55544 | QSRQQ | 171 | 1.729 | 820 | 30.992/0/0 |
| 90 | 40 | 5 | 66665 | QSRQQ | 5.371 | 1.782 | 855 | 56.642/0/0 |

Marcos (dia em que acontece): mina 2: dia 1; mina 3: dia 2; mina 2 em Sapphire: dia 3; mina 3 em Ruby: dia 4; vagonete nível 1: dia 5; mina 4: dia 10; vagonete nível 2: dia 13; mina 5: dia 20; vagonete nível 3: dia 24; vagonete nível 4: dia 36; vagonete nível 5: dia 53; vagonete nível 6: dia 72

### mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 1 visita a cada 2 dias

| dia | nível | minas | vagonetes | produção | quartzo guardado | quartzo/dia (média 7d) | gemas brutas/dia | gemas bruta/polida/facetada |
|---|---|---|---|---|---|---|---|---|
| 1 | 3 | 2 | 00 | QQ | 0 | 200 | 0 | 0/0/0 |
| 3 | 4 | 3 | 000 | QQQ | 0 | 167 | 0 | 0/0/0 |
| 7 | 6 | 3 | 000 | QSR | 160 | 173 | 13 | 90/0/0 |
| 14 | 9 | 3 | 111 | QSR | 25 | 109 | 84 | 675/0/0 |
| 30 | 13 | 4 | 2211 | QSRQ | 512 | 205 | 125 | 2.898/0/0 |
| 60 | 21 | 5 | 33332 | QSRQQ | 160 | 432 | 234 | 9.315/0/0 |
| 90 | 27 | 5 | 44433 | QSRQQ | 3.361 | 616 | 330 | 18.774/0/0 |

Marcos (dia em que acontece): mina 2: dia 1; mina 3: dia 3; mina 2 em Sapphire: dia 5; mina 3 em Ruby: dia 7; vagonete nível 1: dia 9; mina 4: dia 19; vagonete nível 2: dia 25; mina 5: dia 39; vagonete nível 3: dia 47; vagonete nível 4: dia 71

## 2b. Quanto de ataque o jogador consegue produzir por dia (regime estável)

1 facetada = 15 gemas brutas + 700 quartzos = 32 pontos de ataque (0.47 brutas e 21.9 quartzos por ponto, com Rubi, o atacante). Usa a renda média dos últimos 7 dias, depois de todas as compras estruturais.
| estratégia | quartzo/dia | gemas brutas/dia | pontos de ataque/dia | limitado por | dias p/ defesa 200 (neutro) | defesa 400 | defesa 800 |
|---|---|---|---|---|---|---|---|
| só quartzo, 4 visitas/dia | 3.060 | 0 | 0 | gemas brutas | - | - | - |
| só quartzo, 2 visitas/dia | 2.895 | 0 | 0 | gemas brutas | - | - | - |
| gemas em todas as minas 2+ (ativa na gema), lapida, 4 visitas/dia | 731 | 2.329 | 33 | quartzo | 6.0 | 12.0 | 23.9 |
| mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 4 visitas/dia | 2.210 | 850 | 101 | quartzo | 2.0 | 4.0 | 7.9 |
| mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 2 visitas/dia | 2.042 | 853 | 93 | quartzo | 2.1 | 4.3 | 8.6 |
| só quartzo, 1 visita/dia | 2.638 | 0 | 0 | gemas brutas | - | - | - |
| só quartzo, 1 visita a cada 2 dias | 1.355 | 0 | 0 | gemas brutas | - | - | - |
| mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 1 visita/dia | 1.782 | 855 | 81 | quartzo | 2.5 | 4.9 | 9.8 |
| mista: gemas só nas minas 2 e 3 (ativa no quartzo), lapida, 1 visita a cada 2 dias | 616 | 330 | 28 | quartzo | 7.1 | 14.2 | 28.4 |

Leitura: o que limita o ataque é o quartzo da lapidação (700 por facetada), não as gemas brutas, que sobram. Por isso o jogador que converte todas as minas em gema fica pobre em quartzo; a estratégia mista rende mais ataque.

## 3. Depósitos (análise paramétrica sobre o balanceamento real)

Valor de referência de 1 gema bruta: 2.5 quartzos (hipótese; o mercado não existe). Munição de ataque: Rubi (polida 4, facetada 32); vantagem x1.5, desvantagem x0.75 (da matriz de efetividade).

### 3.1 Custo para quebrar a defesa (quartzo-equivalente), com facetadas

| defesa (pontos) | com vantagem x1,5 | neutro x1 | com desvantagem x0,75 |
|---|---|---|---|
| 100 | 3 fac. = 2.100 q + 45 brutas (2.212 eq.) | 4 fac. = 2.800 q + 60 brutas (2.950 eq.) | 5 fac. = 3.500 q + 75 brutas (3.688 eq.) |
| 200 | 5 fac. = 3.500 q + 75 brutas (3.688 eq.) | 7 fac. = 4.900 q + 105 brutas (5.162 eq.) | 9 fac. = 6.300 q + 135 brutas (6.638 eq.) |
| 400 | 9 fac. = 6.300 q + 135 brutas (6.638 eq.) | 13 fac. = 9.100 q + 195 brutas (9.588 eq.) | 17 fac. = 11.900 q + 255 brutas (12.538 eq.) |
| 800 | 17 fac. = 11.900 q + 255 brutas (12.538 eq.) | 25 fac. = 17.500 q + 375 brutas (18.438 eq.) | 34 fac. = 23.800 q + 510 brutas (25.075 eq.) |
| 1600 | 34 fac. = 23.800 q + 510 brutas (25.075 eq.) | 50 fac. = 35.000 q + 750 brutas (36.875 eq.) | 67 fac. = 46.900 q + 1.005 brutas (49.412 eq.) |

### 3.2 Estoque e energia de exploração

Energia de exploração: máximo 72, 1 ponto a cada 20 min = 72 pontos por dia (enche em 24 h). Supondo 1 ametista por ponto.
| estoque | valor mínimo da ametista (quartzo-eq. por unidade) para defesa 200 | defesa 400 | defesa 800 |
|---|---|---|---|
| 2 dias de energia = 144 ametistas | 25.6 | 46.1 | 87.1 |
| 4 dias de energia = 288 ametistas | 12.8 | 23.0 | 43.5 |
| 8 dias de energia = 576 ametistas | 6.4 | 11.5 | 21.8 |
| 16 dias de energia = 1.152 ametistas | 3.2 | 5.8 | 10.9 |

Leitura: o "valor mínimo" é quanto cada ametista precisa valer para o depósito empatar com o custo da munição (com vantagem elemental). Se a ametista valer menos que isso, ninguém compensa abrir o depósito.

### 3.3 Contra-ataque: defender com gemas ou tomar o dano na energia?

Custo de 1 gema lapidada (quartzo-equivalente, bruta a 2.5): polida 38, facetada 738. Um ponto de energia de exploração vale ~12 (1 ametista de extração perdida; hipótese).
| gema | estágio | defesa | custo da gema | custo por ponto de defesa | energia por ponto de contra-ataque para empatar |
|---|---|---|---|---|---|
| Sapphire | polida | 4 | 38 | 9.4 | 0.8 |
| Sapphire | facetada | 32 | 738 | 23.0 | 1.9 |
| Emerald | polida | 3 | 38 | 12.5 | 1.0 |
| Emerald | facetada | 24 | 738 | 30.7 | 2.6 |
| Ruby | polida | 2 | 38 | 18.8 | 1.6 |
| Ruby | facetada | 16 | 738 | 46.1 | 3.8 |
| Amethyst | polida | 5 | 38 | 7.5 | 0.6 |
| Amethyst | facetada | 40 | 738 | 18.4 | 1.5 |

Leitura: se cada ponto de contra-ataque não absorvido custar menos energia que a coluna da direita, é mais barato tomar o dano que se defender (ninguém usa defesa). Com defesa ~0.6 a 3.8 de energia por ponto, uma conversão de ~2 por ponto deixa as duas opções equivalentes na média.

### 3.4 Contra-ataque por raridade: quebrar a defesa inteira de uma vez

O depósito contra-ataca com (dano efetivo x razão da faixa) pontos; o que as gemas defensoras não absorvem tira 3 de energia de exploração por ponto (barra de 72). A gema defensora absorve defesa / multiplicador (aqui, elemento neutro, x1). Um ponto de energia vale ~12 quartzos-equivalentes (hipótese).
| faixa | defesa | razão | contra-ataque total | energia se ninguém defender | defesa necessária | custo da defesa (q-eq.) | a energia equivale a (q-eq.) | custo da defesa / custo de atacar |
|---|---|---|---|---|---|---|---|---|
| 1 Light | 50 | 5% | 2.5 | 8 (0.11 barras) | Sapphire facetada x1 | 738 | 96 | 50% |
| 1 Light | 50 | 5% | 2.5 | 8 (0.11 barras) | Amethyst facetada x1 | 738 | 96 | 50% |
| 2 Medium | 100 | 10% | 10.0 | 30 (0.42 barras) | Sapphire facetada x1 | 738 | 360 | 25% |
| 2 Medium | 100 | 10% | 10.0 | 30 (0.42 barras) | Amethyst facetada x1 | 738 | 360 | 25% |
| 3 Hard | 200 | 20% | 40.0 | 120 (1.67 barras) | Sapphire facetada x2 | 1.475 | 1.440 | 29% |
| 3 Hard | 200 | 20% | 40.0 | 120 (1.67 barras) | Amethyst facetada x1 | 738 | 1.440 | 14% |

Leitura: a faixa mais fácil cabe na barra de exploração (nem precisa de defesa); as mais raras custam mais energia do que a barra comporta, então o jogador defende com gemas ou divide o ataque em vários dias.

### 3.5 Fechamento do ciclo por minério: o prêmio da extração paga a munição?

A defesa vem da raridade do minério; o estoque (em unidades) = defesa x 40 / valor do minério, então o prêmio em quartzo-equivalente é o mesmo por ponto de defesa. Cada ponto de energia de exploração rende as unidades por energia do minério (o prêmio por energia fica parecido). Custo = atacar com facetadas de Rubi (elemento neutro, x1; com vantagem x1.5) mais o contra-ataque (o mais barato entre defender com ametista facetada e tomar o dano na energia, a ~12 q-eq. por ponto). Dias = pontos de energia / (72 por dia, se usar tudo).
| minério | faixa | defesa | estoque (unid.) | unid. por energia | pontos de energia p/ esgotar | dias (72/dia) | prêmio (q-eq.) | prêmio / custo (neutro) | prêmio / custo (vantagem) | neutro, GemAttack máx. | vantagem, GemAttack máx. | q-eq. por ponto de energia |
|---|---|---|---|---|---|---|---|---|---|---|---|---|
| Ruby | Light | 50 | 667 | 4 | 167 | 2.3 | 2.001 | 1.27x | 1.27x | 1.27x | 2.40x | 12 |
| Sapphire | Light | 50 | 1.000 | 6 | 167 | 2.3 | 2.000 | 1.27x | 1.27x | 1.27x | 2.40x | 12 |
| Emerald | Medium | 100 | 667 | 2 | 334 | 4.6 | 4.002 | 1.21x | 1.56x | 1.56x | 2.18x | 12 |
| Amethyst | Hard | 200 | 667 | 1 | 667 | 9.3 | 8.004 | 1.36x | 1.81x | 1.55x | 2.17x | 12 |

Leitura: o prêmio paga o custo em todas as combinações (de 1.21x a 2.40x). O ajuste é só configuração (`Deposits.PrizePerDefense`, defesas das faixas, `Value` e `UnitsPerEnergy` dos minérios).

### 3.6 Perfis de visita: vagonete, energia normal e energia de exploração

O jogador gasta **toda** a energia (normal e de exploração) em cada visita. O assíduo visita a cada 6 h; o diário, a cada 24 h; o casual, a cada 48 h. A barra enche até o teto e o que passa dele se perde.

**Retorno de cada upgrade do vagonete, por perfil** (mina de quartzo; ganho marginal em minérios por dia sobre o nível anterior; retorno = custo ÷ ganho, em dias):

| nível | capacidade | custo (quartzo) | assíduo (4x por dia) | diário (1x por dia) | a cada 2 dias |
|---|---|---|---|---|---|
| 1 | 150 | 300 | +75/dia (4 d) | +50/dia (6 d) | +25/dia (12 d) |
| 2 | 220 | 800 | +0/dia (nenhum) | +70/dia (11 d) | +35/dia (23 d) |
| 3 | 320 | 2.000 | +0/dia (nenhum) | +100/dia (20 d) | +50/dia (40 d) |
| 4 | 450 | 5.000 | +0/dia (nenhum) | +130/dia (38 d) | +65/dia (77 d) |
| 5 | 600 | 6.000 | +0/dia (nenhum) | +25/dia (238 d) | +75/dia (80 d) |
| 6 | 800 | 9.000 | +0/dia (nenhum) | +0/dia (nenhum) | +100/dia (90 d) |
| 7 | 950 | 13.000 | +0/dia (nenhum) | +0/dia (nenhum) | +75/dia (173 d) |

Leitura: para o diário o nível 4 é o último que rende (o vagonete já enche em ~24 h); os níveis 5 a 7 só ajudam quem passa mais de 1 dia fora (o casual). Para o casual todos os níveis rendem, mas o retorno é lento.

**Energia normal (mineração ativa) por perfil** (teto e ritmo da configuração, sem a skill MaxEnergy):

| perfil | minerações ativas por visita | por dia |
|---|---|---|
| assíduo (4x por dia) | 100 | 400 |
| diário (1x por dia) | 100 | 100 |
| a cada 2 dias | 100 | 50 |

Leitura: a mineração ativa rende 1 minério por ponto. Para o diário são ~100 por dia, contra ~475 do vagonete de UMA mina: o vagonete pesa muito mais que a energia normal para quem visita pouco.

**Energia de exploração: dias para esgotar um depósito inteiro, por minério** (pontos de energia = estoque / unidades por ponto; 1 ponto a cada 20 min):

| teto da barra | perfil | pontos por visita | por dia | dias p/ Ruby (faixa 1) | dias p/ Sapphire (faixa 1) | dias p/ Emerald (faixa 2) | dias p/ Amethyst (faixa 3) |
|---|---|---|---|---|---|---|---|
| 30 | assíduo (4x por dia) | 18 | 72 | 2.3 | 2.3 | 4.6 | 9.3 |
| 30 | diário (1x por dia) | 30 | 30 | 5.6 | 5.6 | 11.1 | 22.2 |
| 30 | a cada 2 dias | 30 | 15 | 11.1 | 11.1 | 22.3 | 44.5 |
| 72 | assíduo (4x por dia) | 18 | 72 | 2.3 | 2.3 | 4.6 | 9.3 |
| 72 | diário (1x por dia) | 72 | 72 | 2.3 | 2.3 | 4.6 | 9.3 |
| 72 | a cada 2 dias | 72 | 36 | 4.6 | 4.6 | 9.3 | 18.5 |
| 108 | assíduo (4x por dia) | 18 | 72 | 2.3 | 2.3 | 4.6 | 9.3 |
| 108 | diário (1x por dia) | 72 | 72 | 2.3 | 2.3 | 4.6 | 9.3 |
| 108 | a cada 2 dias | 108 | 54 | 3.1 | 3.1 | 6.2 | 12.4 |
| 144 | assíduo (4x por dia) | 18 | 72 | 2.3 | 2.3 | 4.6 | 9.3 |
| 144 | diário (1x por dia) | 72 | 72 | 2.3 | 2.3 | 4.6 | 9.3 |
| 144 | a cada 2 dias | 144 | 72 | 2.3 | 2.3 | 4.6 | 9.3 |

**Contra-ataque sem defesa, em barras de exploração** (quebrar a defesa inteira de uma vez, sem gemas defensoras):

| faixa | energia perdida | barras com teto 30 | barras com teto 72 | barras com teto 108 | barras com teto 144 |
|---|---|---|---|---|---|
| 1 Light | 8 | 0.27 | 0.11 | 0.07 | 0.06 |
| 2 Medium | 30 | 1.00 | 0.42 | 0.28 | 0.21 |
| 3 Hard | 120 | 4.00 | 1.67 | 1.11 | 0.83 |

Leitura: o teto da barra decide quanto o jogador extrai por visita. Com 30, o diário extrai 30 por dia; com 72 (um dia cheio de regeneração) aproveita tudo o que acumulou. O contra-ataque da faixa leve passa a caber folgado na barra maior.

### 3.7 Desbloqueio por nível e o primeiro depósito (início do jogo)

A oficina e a skill de depósitos exigem um nível mínimo do jogador (`SkillRequirements`), para o jogador montar a renda de quartzo antes de gastar em munição. Perfil "misto" (gemas só nas minas 2 e 3), o que mais se parece com um jogador que lapida.
| skill e nível | nível do jogador | assíduo (4x por dia) | diário (1x por dia) | a cada 2 dias |
|---|---|---|---|---|
| Workshop nível 1 | 4 | dia 1 | dia 2 | dia 3 |
| Workshop nível 2 | 7 | dia 2 | dia 5 | dia 9 |
| MaxEnergy nível 1 | 10 | dia 3 | dia 9 | dia 17 |
| Deposits nível 1 (exige Workshop 1) | 14 | dia 4 | dia 16 | dia 31 |
| GemAttack nível 1 (exige Deposits 1) | 14 | dia 4 | dia 16 | dia 31 |
| MaxExploreEnergy nível 1 (exige Deposits 1) | 14 | dia 4 | dia 16 | dia 31 |
| Deposits nível 2 (exige Workshop 1) | 17 | dia 6 | dia 22 | dia 43 |
| Deposits nível 3 (exige Workshop 2) | 20 | dia 8 | dia 28 | dia 55 |

**Pontos de habilidade:** as 8 skills somam 42 pontos (1 por nível do jogador).

| skill e nível | nível do jogador | assíduo (4x por dia) | diário (1x por dia) | a cada 2 dias |
|---|---|---|---|---|
| todos os pontos (42) | 42 | dia 34 | depois do dia 90 | depois do dia 90 |

**Custo do primeiro depósito** (faixa Light, defesa 50, só facetadas de Rubi, elemento neutro): 2 facetadas = 1.400 quartzos + 30 gemas brutas.

| perfil | libera os depósitos (nível 14) no | renda de quartzo/dia (média 7d) | dias de renda para o 1º depósito |
|---|---|---|---|
| assíduo (4x por dia) | dia 4 | 1.147 | 1.2 |
| diário (1x por dia) | dia 16 | 433 | 3.2 |
| a cada 2 dias | dia 31 | 278 | 5.0 |

Leitura: o custo do primeiro depósito deve caber em poucos dias da renda do perfil quando ele libera os depósitos, sem competir com minas e vagonetes (que já estão de pé pelo nível exigido).

## Poções de energia (24/12/2026)

Efeito das poções em 90 dias, com um uso por barra ao dia. Reproduzir com `python Shards/tools/simulate_economy.py --markdown`.

### Tabela 4. Poções: com e sem, por perfil

| perfil | ativa em | poção | nível d14 | d30 | d60 | d90 | XP total | quartzo/dia | dif. | poções usadas | gemas brutas no fim |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 4x por dia | quartzo | - | 26 | 39 | 56 | 68 | +0% | 1.786 | +0% | 0 | 111.625 |
| 4x por dia | quartzo | Mining | 28 | 41 | 59 | 72 | +12% | 1.873 | +5% | 88 | 101.596 |
| 4x por dia | quartzo | Ancestral | 28 | 42 | 60 | 74 | +17% | 1.917 | +7% | 83 | 99.175 |
| 4x por dia | gema | - | 44 | 65 | 93 | 115 | +0% | 1.156 | +0% | 0 | 166.868 |
| 4x por dia | gema | Mining | 46 | 69 | 99 | 121 | +12% | 1.164 | +1% | 89 | 163.116 |
| 4x por dia | gema | Ancestral | 47 | 71 | 101 | 125 | +18% | 1.169 | +1% | 86 | 164.036 |
| diário | quartzo | - | 13 | 21 | 32 | 40 | +0% | 1.338 | +0% | 0 | 74.938 |
| diário | quartzo | Mining | 14 | 24 | 37 | 46 | +33% | 1.439 | +8% | 81 | 68.656 |
| diário | quartzo | Ancestral | 13 | 21 | 36 | 47 | +36% | 1.479 | +11% | 62 | 66.930 |
| diário | gema | - | 22 | 37 | 55 | 68 | +0% | 1.020 | +0% | 0 | 82.575 |
| diário | gema | Mining | 26 | 43 | 63 | 79 | +33% | 1.073 | +5% | 85 | 81.668 |
| diário | gema | Ancestral | 22 | 41 | 65 | 82 | +42% | 1.046 | +3% | 73 | 81.243 |
| a cada 2 dias | quartzo | - | 9 | 13 | 21 | 27 | +0% | 485 | +0% | 0 | 22.500 |
| a cada 2 dias | quartzo | Mining | 9 | 15 | 24 | 31 | +33% | 580 | +20% | 36 | 19.413 |
| a cada 2 dias | quartzo | Ancestral | 9 | 13 | 21 | 29 | +20% | 567 | +17% | 17 | 20.130 |
| a cada 2 dias | gema | - | 13 | 23 | 37 | 47 | +0% | 303 | +0% | 0 | 26.791 |
| a cada 2 dias | gema | Mining | 14 | 27 | 43 | 54 | +34% | 326 | +7% | 40 | 25.890 |
| a cada 2 dias | gema | Ancestral | 13 | 23 | 41 | 54 | +34% | 318 | +5% | 28 | 25.948 |

Minas 2, 3 e 4 em Safira, Rubi e Esmeralda. O Elixir supõe ametista sempre disponível: é o teto, não o esperado.

- **O ritmo não dispara:** com a Poção de Mineração, o XP total sobe 12% para quem entra 4x por dia e cerca de 33% para quem entra 1x por dia ou menos. O quartzo sobe de 1% a 8% nesses dois perfis e até 20% para quem entra a cada 2 dias.
- **Quem entra pouco ganha mais, em proporção,** porque a poção vale meia barra e ele só tem uma barra por visita.
- **A receita cabe na sobra de gemas:** o estoque final cai no máximo cerca de 14%.
- **Fora da simulação:** a energia de exploração recuperada (depósitos por semana) e a oferta real de ametista. Os números do Elixir são o teto.
- **Se for preciso conter o XP,** reduza a energia recuperada antes de encarecer a receita.

Com a skill `Alchemy`, as 9 skills somam 45 pontos.

## Coleção de minérios (25/12/2026)

Efeito das recompensas da coleção em 90 dias, para um jogador que persegue as cartas (abre a oficina assim que pode e lapida o que falta sem guardar reserva). Reproduzir com `python Shards/tools/simulate_economy.py --markdown`.

### Tabela 5. Coleção: com e sem as recompensas, por perfil

| perfil | recompensas | nível d7 | d14 | d30 | d60 | d90 | XP total | quartzo total | cartas (de 9) | 1ª facetada (dia) | 9 cartas (dia) | vagonete 3 (dia) | quartzo/dia no fim |
|---|---|---|---|---|---|---|---|---|---|---|---|---|---|
| 4x por dia | não | 18 | 26 | 39 | 56 | 68 | +0% | +0.0% | 9 | 4 | 11 | 14 | 1.786 |
| 4x por dia | sim | 19 | 27 | 39 | 56 | 69 | +1% | +1.1% | 9 | 4 | 12 | 15 | 1.786 |
| diário | não | 9 | 13 | 21 | 32 | 40 | +0% | +0.0% | 9 | 14 | 21 | 33 | 1.332 |
| diário | sim | 9 | 13 | 22 | 32 | 40 | +2% | +3.3% | 9 | 13 | 20 | 32 | 1.336 |
| a cada 2 dias | não | 6 | 9 | 13 | 21 | 27 | +0% | +0.0% | 9 | 27 | 41 | 65 | 469 |
| a cada 2 dias | sim | 7 | 9 | 14 | 22 | 27 | +5% | +8.4% | 9 | 25 | 39 | 63 | 477 |

Minas 2, 3 e 4 em Safira, Rubi e Esmeralda, com a mineração ativa no quartzo. As 9 cartas das minas pagam 1.350 quartzos e 240 XP; com a ametista, 1.800 quartzos e 320 XP, uma vez só.

- **O ritmo não muda:** no máximo 1 nível a mais nos pontos medidos. O quartzo total sobe de 1% a 3% para quem entra todo dia e 8% para quem entra a cada 2 dias.
- **Não acelera compras:** o vagonete nível 3 chega no máximo 2 dias antes.
- **Fora da simulação:** a carta da ametista, que depende dos depósitos (raridade 3, nível 20) e paga 450 quartzos e 80 XP.
- **Jogadores antigos** podem resgatar tudo o que já obtiveram de uma vez: no máximo 1.800 quartzos.
- **Minério novo no catálogo** soma até 450 quartzos e 80 XP por carta. Com ouropigmento, jaspe e aragonita, o total possível passa a 3.150 quartzos e 560 XP.

## Vagonetes antes das gemas (25/12/2026)

Compara a ordem antiga das missões com a nova (`PLANO.md`, seção 30) para um jogador que segue as missões: troca uma mina para gema só quando a missão pede e gasta a energia na mina de quartzo. Inclui as recompensas da cadeia; **não** inclui diárias, lapidação nem poções. Feita com um roteiro avulso sobre o `simulate_economy.py`, que não modela missões.

| perfil | ordem | vagonete 3 (dia) | 2ª mina de gema (dia) | quartzo/dia no dia 10 | no dia 14 | produzido até o dia 14 | até o dia 30 |
|---|---|---|---|---|---|---|---|
| 4x por dia | antiga | 7 | 1 | 1.832 | 1.786 | 23.262 | 51.832 |
| 4x por dia | nova | 5 | 5 | 1.790 | 1.786 | 25.747 | 54.317 |
| diário | antiga | 18 | 5 | 482 | 568 | 6.509 | 20.608 |
| diário | nova | 14 | 14 | 673 | 895 | 8.902 | 24.308 |
| a cada 2 dias | antiga | 36 | 10 | 220 | 244 | 2.755 | 7.131 |
| a cada 2 dias | nova | 28 | 28 | 254 | 341 | 3.280 | 9.942 |

Quartzo por dia é a média dos 4 dias anteriores; o produzido não inclui as recompensas.

- **O ganho vem da ordem, não das recompensas:** com a ordem nova e as recompensas antigas, o diário produz 8.895 até o dia 14, quase o mesmo.
- **O nível não muda** nos dias 14 e 30, com no máximo 1 nível de diferença.
- **Preço:** a segunda gema demora mais, de 5 para 14 dias no diário.

## Três poções por dia (26/12/2026)

Substitui os números da seção "Poções de energia": o limite passou de 1 para 3 usos por barra ao dia, com as mesmas receitas. O simulador agora bebe todas as poções permitidas na visita, esvaziando a barra entre uma e outra.

| perfil | ativa em | poção | nível d14 | d30 | d60 | d90 | XP total | quartzo/dia | dif. | poções usadas | gemas brutas no fim |
|---|---|---|---|---|---|---|---|---|---|---|---|
| 4x por dia | quartzo | - | 26 | 39 | 56 | 68 | +0% | 1.786 | +0% | 0 | 111.625 |
| 4x por dia | quartzo | Mining | 30 | 45 | 65 | 80 | +37% | 2.048 | +15% | 264 | 79.627 |
| 4x por dia | quartzo | Ancestral | 30 | 47 | 68 | 84 | +52% | 2.179 | +22% | 249 | 74.015 |
| 4x por dia | gema | - | 44 | 65 | 93 | 115 | +0% | 1.156 | +0% | 0 | 166.868 |
| 4x por dia | gema | Mining | 51 | 76 | 109 | 134 | +37% | 1.182 | +2% | 265 | 154.993 |
| 4x por dia | gema | Ancestral | 52 | 80 | 115 | 142 | +54% | 1.195 | +3% | 258 | 158.543 |
| diário | quartzo | - | 13 | 21 | 32 | 40 | +0% | 1.338 | +0% | 0 | 74.938 |
| diário | quartzo | Mining | 16 | 29 | 45 | 57 | +99% | 1.618 | +21% | 243 | 53.856 |
| diário | quartzo | Ancestral | 13 | 22 | 44 | 58 | +110% | 1.749 | +31% | 186 | 50.846 |
| diário | gema | - | 22 | 37 | 55 | 68 | +0% | 1.020 | +0% | 0 | 82.575 |
| diário | gema | Mining | 29 | 50 | 76 | 95 | +94% | 1.102 | +8% | 240 | 76.129 |
| diário | gema | Ancestral | 22 | 48 | 80 | 103 | +126% | 1.104 | +8% | 216 | 77.828 |
| a cada 2 dias | quartzo | - | 9 | 13 | 21 | 27 | +0% | 485 | +0% | 0 | 22.500 |
| a cada 2 dias | quartzo | Mining | 9 | 17 | 29 | 38 | +98% | 704 | +45% | 108 | 13.518 |
| a cada 2 dias | quartzo | Ancestral | 9 | 13 | 22 | 34 | +64% | 743 | +53% | 51 | 15.507 |
| a cada 2 dias | gema | - | 13 | 23 | 37 | 47 | +0% | 303 | +0% | 0 | 26.791 |
| a cada 2 dias | gema | Mining | 15 | 31 | 50 | 64 | +88% | 336 | +11% | 105 | 23.578 |
| a cada 2 dias | gema | Ancestral | 13 | 23 | 48 | 66 | +99% | 339 | +12% | 81 | 24.564 |

- **XP:** com a Poção de Mineração, quem entra 1x por dia chega a cerca do dobro do XP de quem não usa (era +33%); quem entra 4x por dia, a +37% (era +12%). Aceito de propósito: não há PvP, e o efeito é chegar antes ao fim do conteúdo.
- **Quartzo:** de +8% para +21% no diário que minera quartzo.
- **As gemas continuam sobrando:** o limite diário ainda é o freio, não a receita.
- **Fora da simulação:** a exploração. Três poções dão 72 pontos por dia, o mesmo que a barra regenera em 24 h; os depósitos da semana podem acabar antes.
- **Se for preciso conter,** baixe `Potions.UsesPerBarPerDay`: é só configuração.

## Incursões do golem (27/12/2026)

Dimensiona a mecânica pedida em `docs/PEDIDO-BACKEND-INCURSOES.md` (repositório do front), feita antes de implementar. Ferramenta: `Shards/Tools/simulate_incursions.py`, que usa o mesmo jogador do `simulate_economy.py` e acrescenta depósitos e incursões com sorteio. Os números vêm de `Shards:Balance:Incursions`; a configuração da etapa 1 é a simulada aqui.

```bash
python Shards/Tools/simulate_incursions.py --runs 300                 # tabelas abaixo
python Shards/Tools/simulate_incursions.py --runs 100 --capacity 10,5 # compara outra capacidade
```

### Custo de limpar cada rota, por capacidade

Quartzo mínimo com gemas das minas (lapidação, contra-ataque e custo fixo). Média dos sorteios; entre parênteses, sorteios em que a rota cabe.

| rota | gemas | 20 espaços | 30 espaços | 40 espaços | 50 espaços |
|---|---|---|---|---|---|
| 1 | só polidas | 661 (100%) | 661 (100%) | 661 (100%) | 661 (100%) |
| 1 | misturando | 661 (100%) | 661 (100%) | 661 (100%) | 661 (100%) |
| 1 | só facetadas no ataque | 2.370 (100%) | 2.370 (100%) | 2.370 (100%) | 2.370 (100%) |
| 2 | só polidas | não cabe | 1.557 (100%) | 1.550 (100%) | 1.550 (100%) |
| 2 | misturando | 2.168 (100%) | 1.557 (100%) | 1.550 (100%) | 1.550 (100%) |
| 2 | só facetadas no ataque | 4.024 (100%) | 4.024 (100%) | 4.024 (100%) | 4.024 (100%) |
| 3 | só polidas | não cabe | não cabe | 3.223 (13%) | 3.030 (100%) |
| 3 | misturando | 5.153 (100%) | 4.370 (100%) | 3.656 (100%) | 3.030 (100%) |
| 3 | só facetadas no ataque | 7.120 (100%) | 7.120 (100%) | 7.120 (100%) | 7.120 (100%) |

### Jogador ao longo de 180 dias (300 sorteios por linha; dias em mediana)

| perfil | incursões | nível d30 | d60 | d90 | d180 | 1ª rota 1 (dia) | 1ª rota 2 | 1ª rota 3 | 7 minérios facetados (dia) | 90% dos jogadores até o dia |
|---|---|---|---|---|---|---|---|---|---|---|
| 4x por dia | não | 42 | 60 | 74 | 105 | - | - | - | 38 | 64 |
| 4x por dia | sim | 42 | 61 | 75 | 107 | 10 | 14 | 21 | 25 | 29 |
| diário | não | 21 | 35 | 46 | 69 | - | - | - | 58 | 93 |
| diário | sim | 21 | 35 | 46 | 70 | 34 | 52 | 90 | 65 | 85 |
| a cada 2 dias | não | 13 | 22 | 29 | 46 | - | - | - | 109 | 137 |
| a cada 2 dias | sim | 13 | 22 | 28 | 46 | 59 | 109 | - | 115 | 139 |

**Por semana, nos últimos 28 dias:**

| perfil | incursões | renda de quartzo | gasto em incursões | gasto em depósitos | rota 1 | rota 2 | rota 3 | depósitos abertos | Elixires possíveis com a ametista das rotas |
|---|---|---|---|---|---|---|---|---|---|
| 4x por dia | não | 12.499 | 0 | 937 | 0.00 | 0.00 | 0.00 | 1.4 | 0.0 |
| 4x por dia | sim | 12.499 | 5.231 | 904 | 1.00 | 1.00 | 1.00 | 1.4 | 6.2 |
| diário | não | 9.479 | 0 | 930 | 0.00 | 0.00 | 0.00 | 1.4 | 0.0 |
| diário | sim | 9.472 | 3.864 | 909 | 1.00 | 1.00 | 0.55 | 1.4 | 1.7 |
| a cada 2 dias | não | 3.978 | 0 | 444 | 0.00 | 0.00 | 0.00 | 0.5 | 0.0 |
| a cada 2 dias | sim | 3.974 | 1.547 | 429 | 1.00 | 0.57 | 0.00 | 0.7 | 0.0 |

- **Mudanças em relação ao pedido original:** capacidade de 10 + 5 por nível para **20 + 10**; rota 3 de 250 para **200 de defesa** e de 480 para **300 quartzos por câmara**. Com os números antigos, a rota 3 custava de 6.800 a 8.500 quartzos, e o diário só a fazia pela primeira vez no dia 126.
- **A capacidade é o que define o preço.** Um ponto de ataque com Rubi polido custa 6 quartzos; com facetado, 22. Mais espaço permite trocar facetadas por polidas, e cada nível da skill barateia alguma rota.
- **Coleção:** o assíduo completa os 7 minérios facetados no dia 25 em vez do 38. Para o diário **a mediana não melhora** (65 contra 58), porque ele divide o quartzo entre rotas e cartas; só o azarado ganha (90% até o dia 85, contra 93).
- **XP:** no máximo 2 níveis a mais em 180 dias.
- **Elixires:** até 6 por semana com a ametista das rotas, abaixo do limite de uso. O efeito no XP cabe no teto já medido em "Três poções por dia".
- **A cada 2 dias:** a rota 3 não é alcançada em 180 dias na mediana, como já ocorre com o fim das outras mecânicas.
- **Limites do modelo:** sem missões, diárias, poções e `GemAttack`, então a renda real é maior. Metade do quartzo vai para munição enquanto há vagonete a comprar; essa hipótese pesa nas datas do diário. A rota é creditada no envio, e gemas brutas das minas nunca faltam.

## Exclusivos das incursões (27/12/2026)

Turquesa, ágata e citrino (`PLANO.md`, seção 35). Mesma ferramenta e mesmos perfis da seção anterior, com 300 sorteios. Sem incursões, os exclusivos não entram na conta de "todos os minérios".

| perfil | todos facetados, antes (7 minérios) | agora (10 minérios) | 90% até o dia, antes | agora | Elixires por semana com a ametista das rotas, antes | agora |
|---|---|---|---|---|---|---|
| 4x por dia | 25 | 33 | 29 | 35 | 6,2 | 4,2 |
| diário | 65 | 91 | 85 | 99 | 1,7 | 1,0 |
| a cada 2 dias | 115 | não completa em 180 dias | 139 | não completa | 0 | 0 |

- **Custo das rotas:** quase igual com a capacidade usual. O maior aumento é na rota 2 com 20 espaços: de 2.168 para 2.274 quartzos (+5%). A rota 3 fica até 1% mais barata.
- **Nível e renda:** sem mudança.
- **A coleção fica mais longa**, como esperado. Quem entra a cada 2 dias não chega à rota 3 em 180 dias e fica sem o citrino.
- **Menos ametista nas rotas**, porque o citrino divide a última câmara da rota 3 com ela e com o ouropigmento.
- **Coleção:** o total possível passa a 4.500 quartzos e 800 XP.

## Incursões mais longas (27/12/2026)

Rotas de 23, 47 e 75 horas no lugar de 4, 8 e 16 (`PLANO.md`, seção 36). Mesma ferramenta, 100 sorteios por linha e 180 dias, com o perfil de 2 visitas por dia no lugar do de 4. Vezes por semana em que cada rota é feita, nos últimos 28 dias:

| perfil | rota 1, antes → agora | rota 2 | rota 3 |
|---|---|---|---|
| 2x por dia | 1,00 → 1,00 | 1,00 → 1,00 | 0,81 → 0,82 |
| diário | 1,00 → 1,00 | 1,00 → 1,00 | 0,54 → 0,54 |
| a cada 2 dias | 0,99 → 0,99 | 0,56 → 0,56 | 0,00 → 0,00 |

- **O quartzo limita a rota 3, não o tempo.** Nível, renda e data da coleção completa ficam praticamente iguais.
- **Limite do modelo:** as visitas têm horário fixo e não falham. Quem perde um dia pode atrasar a semana seguinte.

## Veios (29/12/2026)

A energia passa a ser gasta no veio da mina de outro jogador (`PLANO.md`, seção 38). Seção 6 da ferramenta (`--only-veins` roda só ela): 60 dias, vários jogadores ao mesmo tempo, 20% com 4 visitas por dia, 50% com 1 e 30% a cada 2 dias, dois terços preferindo gema, todos começando juntos. Média de 5 sorteios de horário.

| jogadores | energia na mina abandonada, 1ª semana | depois | minas prontas no servidor, por jogador |
|---|---|---|---|
| 1 | 100% | 100% | 4.7 |
| 2 | 0% | 0% | 3.0 |
| 3 | 3% | 1% | 2.0 |
| 5 | 0% | 0% | 2.7 |
| 10 | 0% | 0% | 2.5 |
| 30 | 0% | 0% | 2.4 |

Nível com 30 jogadores (antes → com veios) e trocas de mina por semana:

| visitas/dia | prefere | dia 3 | dia 7 | dia 14 | dia 30 | dia 60 | trocas por semana |
|---|---|---|---|---|---|---|---|
| 4 | quartzo | 12 → 12 | 18 → 18 | 26 → 26 | 39 → 39 | 56 → 56 | 9.3 |
| 4 | gema | 19 → 16 | 31 → 28 | 44 → 42 | 66 → 64 | 93 → 92 | 12.1 |
| 1 | quartzo | 5 → 5 | 9 → 9 | 13 → 13 | 21 → 21 | 32 → 32 | 3.3 |
| 1 | gema | 5 → 7 | 13 → 13 | 23 → 22 | 37 → 37 | 55 → 55 | 4.3 |
| 0.5 | quartzo | 4 → 4 | 6 → 6 | 9 → 9 | 13 → 13 | 21 → 21 | 1.5 |
| 0.5 | gema | 4 → 5 | 8 → 9 | 13 → 14 | 24 → 24 | 37 → 38 | 2.1 |

- **Bate com a simulação do pedido** (feita na sessão do front): no dia 30, com 30 jogadores, a maior diferença entre as duas é de 2 níveis. Os valores ficam como estão.
- **Quem perde é o assíduo que prefere gema**, e só no começo (dia 3: 19 → 16; no pedido, 18 → 14), porque há poucas minas de gema abertas. No dia 60 a diferença some.
- **Mina abandonada:** só importa para quem está sozinho no servidor. No pedido, com 2 jogadores ela ainda recebia 10% da energia na 1ª semana; aqui, 0%, porque com tão poucos jogadores o resultado depende de quem são eles.
- **Trocas de mina:** 9 a 12 por semana para quem entra 4 vezes ao dia (o pedido estimava cerca de 14), 3 a 4 para o diário e cerca de 2 para quem entra a cada 2 dias.
- **Limites do modelo:** sem missões, diárias, depósitos nem taxa de exploração (a taxa está na próxima seção). A preferência por gema é uma suposição, e o jogador troca de mina assim que surge uma do tipo que prefere. As "minas prontas" contam as do próprio jogador.
- **As seções 1 a 5 não mudam:** simulam um jogador só, com a energia gasta na própria mina. Pela tabela acima, o nível fica quase igual.

## Taxa e Veio Profundo (29/12/2026)

A taxa de exploração e a ampliação do veio (`PLANO.md`, seção 39). Seção 7 da ferramenta: os mesmos 30 jogadores da seção anterior, 60 dias, medidos do dia 21 em diante. Média de 6 sorteios de horário.

Todos cobrando 10%, em minérios por jogador e por dia:

| visitas/dia | recebe | paga | saldo | saldo no pedido | nível no dia 60 (sem taxa → com taxa) |
|---|---|---|---|---|---|
| 4 | 23 | 40 | −17 | −22 | 80 → 80 |
| 1 | 18 | 15 | +3 | +3 | 47 → 47 |
| 0,5 | 14 | 7 | +6 | +9 | 32 → 32 |

Minerado por dia nas minas de cada dono (todas juntas), sem taxa. Entre parênteses, o valor do pedido:

| jogadores que ampliam | tamanho | nas de quem ampliou | nas dos outros | trocas por semana, por jogador |
|---|---|---|---|---|
| 0% | 300 | - | 177 (176) | 4,3 (5,3) |
| 30% | 400 | 357 (340) | 99 (113) | 3,9 |
| 30% | 500 | 380 (358) | 90 (106) | 3,6 |
| 30% | 600 | 409 (384) | 77 (96) | 3,4 |
| 100% | 600 | 177 (176) | - | 2,1 (2,1) |

- **Confirma o pedido:** a taxa passa um pouco de minério do assíduo para o casual, o nível 1 concentra quase todo o ganho da ampliação, e, se todos ampliam, só as trocas de mina caem. Os valores ficam como estão.
- **A maior diferença** é no que se minera nas minas de quem não ampliou: aqui a ampliação concentra um pouco mais (77 contra 96 com 600).
- **Taxa padrão de 5%:** toda mina nasce com ela (`Veins.DefaultFeePercent`). A tabela acima mede o teto de 10%; como a cobrança é proporcional, com todos em 5% o esperado é cerca de metade desses valores. Esse caso não foi simulado.
- **A taxa não muda o ritmo:** o XP conta tudo o que foi minerado, e o nível no dia 60 é o mesmo.
- **Limites do modelo:** quem amplia começa com o veio maior e sem pagar por ele, e o dono recebe a taxa na hora, não na coleta. Não simula taxas diferentes entre as minas nem jogadores que fogem das mais caras.
