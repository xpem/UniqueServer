# Prompt para a sessão do front (Ancestral Shards)

Copie o bloco abaixo e cole na sessão do front. Reflete o contrato **final** (revisão da Evolução 13).

```text
Estou continuando o front do jogo Ancestral Shards (repositório do front). O backend (módulo Shards do UniqueServer, .NET) ganhou o sistema de "minas finitas" (depósitos), uma skill nova com pré-requisitos e uma cadeia de missões reordenada, e agora você precisa integrar tudo ao front. Você NÃO deve alterar o backend: se achar que o contrato tem erro, falha ou falta algo, me avise com a evidência e eu levo para a sessão do backend.

## Onde está a documentação
Os contratos estão no repositório do backend, na pasta D:\Emanuel\Projetos\UniqueServer\UniqueServer\Shards. Leia, nesta ordem (cada um depende do anterior):

1. PLANO-FRONT-OFICINA.md (convenções gerais: rotas em /Shards/..., JSON camelCase, enums como nome, erros { code, message }, rate limit de 30 req / 10 s)
2. PLANO-FRONT-CATALOGO.md (catálogo de minérios e matriz de efetividade; o formato de state.combat mudou)
3. PLANO-FRONT-DEPOSITOS.md (skill Deposits, pré-requisitos de skill, oferta semanal, troca e energia de exploração)
4. PLANO-FRONT-ATAQUE.md (atacar um depósito, contra-ataque, prévia)
5. PLANO-FRONT-EXTRACAO.md (extrair minério, esgotamento, missões novas e reordenadas, ametista lapidável)

Para contexto de design (opcional): HANDOFF.md e PLANO-MINAS-FINITAS.md na mesma pasta.

## Resumo do que mudou no backend
- GET /state ganhou: ores[] (catálogo, com ataque e defesa por estágio), combat (matriz effectiveness[] e energyPerCounterPoint), deposits (objeto ou null), 4 campos novos em player (exploreEnergy, exploreMaxEnergy, exploreSecondsPerEnergy, nextExploreEnergyAtUtc) e, em cada item de skills[], o campo nextRequirement.
- Rotas novas: POST /Shards/deposits/{id}/rotate, POST /Shards/deposits/{id}/attack (com "preview": true para simular sem gravar) e POST /Shards/deposits/{id}/mine (times = pontos de energia de exploração).
- Segunda barra de energia (exploração), separada da energia normal. Só a extração e o contra-ataque a gastam.
- Depósitos: 3 ofertas por semana, que **renovam no sábado** (00:00 de Brasília). Cada oferta é de um **minério sorteado** (Ruby, Sapphire, Emerald ou Amethyst); a **raridade do minério define a defesa**, o elemento é o do minério, e cada ponto de energia rende unitsPerEnergy unidades.
- **Depósitos são uma skill (`Deposits`, níveis 1 a 3)**: cada nível libera uma raridade. state.deposits é null até a skill ter nível 1 (quem já tem depósito atacado continua vendo o bloco).
- **Pré-requisitos de skill**: a oficina e os depósitos exigem nível mínimo do jogador (e os depósitos exigem a oficina). Tentar subir uma skill bloqueada responde 400 SkillLocked e não gasta o ponto. Cada item de skills[] traz nextRequirement { minPlayerLevel, requiresSkill, requiresSkillLevel, met } (null no nível máximo ou sem pré-requisito).
- A ametista (OreType.Amethyst) é lapidável: aparece no inventário, em state.workshop[].gems (agora 4 gemas) e em respostas de ação.
- A cadeia de missões foi reordenada (renda primeiro, oficina e depósitos depois) e ganhou 6 missões novas: DoubleDropTraining, CartLevel3, OpenDeposits, FirstAttack, VaultOpened, Extractor.
- Erros novos: SkillLocked, DepositNotFound, DepositNotRotatable, DepositExpired, DepositDefenseBroken, DepositDepleted, TooManyOpenDeposits, NotEnoughExploreEnergy, InvalidAttack, DepositDefenseActive.

## Cuidados importantes
1. state.combat MUDOU de formato: elementCycle, advantage e disadvantage foram removidos; entrou effectiveness[]. Se o front lê o formato antigo, vai quebrar.
2. Qualquer switch ou mapa de ícone por OreType precisa de um caso padrão ou do caso Amethyst.
3. Não coloque no código valores que vêm do servidor: teto e ritmo da energia de exploração (hoje 72 e 1 ponto a cada 1.200 s), custos de troca (500, 1.000, 2.000...), razões de contra-ataque, ataque e defesa das gemas, multiplicadores elementais, energyPerCounterPoint, unitsPerEnergy, os pré-requisitos de nível das skills. Tudo vem do state.
4. A prévia do ataque (preview: true) é a fonte da verdade para dano, gemas gastas, contra-ataque e energia. Não recalcule no cliente; use a prévia (com debounce) e mostre canConfirm/blocker.
5. As respostas de ataque, troca e extração já trazem deposit, deposits, inventory e player atualizados: substitua no estado do cliente em vez de refazer o GET /state.
6. state.deposits é null enquanto a skill Deposits for 0: esconda a seção inteira; mostre as faixas ainda bloqueadas pelo unlockedTier e pelo nextRequirement da skill.
7. A dificuldade do depósito vem do minério (rarity/tier), não do slot. Ofertas intocadas de semanas passadas não vêm; depósitos Open persistem entre semanas.
8. Na tela de habilidades, use nextRequirement para mostrar cadeado e motivo (nível do jogador ou outra skill) em vez de deixar o jogador tentar e tomar SkillLocked.

## O que preciso de você
1. Ler os 5 contratos e me dizer o que entendeu, apontando dúvidas, ambiguidades ou contradições ANTES de implementar.
2. Me mostrar um plano de implementação para aprovação (telas, componentes, tipos, estado, tratamento de erros) e só então implementar. Telas esperadas: seção de depósitos (cartões com o minério, elemento, defesa, estoque, quanto rende por energia, contagem regressiva até resetsAtUtc e botão de trocar com o custo), tela de ataque (seletor de gemas atacantes e defensoras, prévia ao vivo, vantagem elemental), extração (pontos de energia, estoque, barra de exploração), barra de energia de exploração, a skill Deposits com cadeado e pré-requisitos, as missões novas e a ametista na oficina.
3. Tipar tudo a partir dos contratos (inclusive os códigos de erro) e traduzir as mensagens de erro para o jogador.
4. Não fazer commit; eu comito.

Pré-condição de ambiente: o backend ainda depende de eu aplicar migrations no banco (AddDepositOre, e conferir RaiseExploreMaxEnergy e AddMineStoredOres). Se algo retornar erro 500 em /state, me avise antes de investigar o front.
```
