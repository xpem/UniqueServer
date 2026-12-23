# Ancestral Shards — Nota de passagem para a próxima sessão

Leia primeiro, nesta ordem: este arquivo, `Shards/PLANO-MINAS-FINITAS.md` (o que vem a seguir), `Shards/SIMULACAO-ECONOMIA.md` (números) e as seções 14 e 15 de `Shards/PLANO.md`.

## Onde estamos
- **Backend do jogo pronto e testado:** 539 testes passando (`dotnet test ShardsTests/ShardsTests.csproj`). Tem minas, vagonete (com armazenamento), produção em gema, oficina de lapidação, missões, diárias, catálogo de minérios, matriz de efetividade e as **minas finitas (depósitos)** completas: oferta semanal, troca, ataque com contra-ataque, extração, energia de exploração.
- **Mais recente (21 no plano, "Evolução 14"):** vagonete níveis 6 e 7 e a skill `GemAttack` (+2% de dano por nível, 10 níveis). Depois vieram `MaxEnergy` e `MaxExploreEnergy`, que aumentam o teto das barras; 42 pontos de habilidade no total.
- **Missões das funcionalidades novas (25 no plano):** 6 missões na cadeia, que agora termina em `CartLevel6`, e a diária `Explore`.
- **Evolução anterior (20 no plano, "Evolução 13"):** revisão das minas finitas e do início do jogo. Semana começando no **sábado**; depósito com **minério sorteado por raridade** (a raridade define a defesa 50/100/200); estoque em unidades por valor do minério e rendimento por ponto de energia; **skill `Deposits`** (níveis 1 a 3 liberam raridades); **pré-requisitos de nível** (oficina 10 e 14, depósitos 14, 17 e 20) com `SkillLocked` e `nextRequirement`; cadeia de missões reordenada (renda primeiro) com 3 missões novas. Contrato final do front em `PLANO-FRONT-DEPOSITOS.md`, `-ATAQUE.md` e `-EXTRACAO.md`; prompt para a sessão do front em `PROMPT-FRONT.md`.
- **Antes:** evoluções 10 a 12 (depósitos, ataque e extração) e a revisão por perfil de visita (teto da exploração 72, vagonete nível 5 a 6.000, `PLANO.md` seção 19).
- **Próximo:** integração do front; depois revisar com jogadores reais o ritmo de desbloqueio, o prêmio e as defesas (tudo configuração); depois o **mercado** (`PLANO-MERCADO.md`, adiado de propósito) e as ideias do item 5 de `PLANO-MINAS-FINITAS.md`.

## Pendências abertas
1. **Migration a aplicar no banco (pelo dono):** `AddDepositOre` (coluna `Ore` em `Deposit`, default Amethyst nas linhas antigas). Antes dela, confirmar que `RaiseExploreMaxEnergy` e `AddMineStoredOres` também estão aplicadas.
2. **Divergência na `AddMineStoredOres`:** a migration cria `StoredOres` nullable, mas o modelo o tem como não nulo (o snapshot já mostra `.IsRequired()`); o `has-pending-model-changes` não acusa porque o snapshot acompanha o modelo. Não afeta o funcionamento, mas vale alinhar a migration ao modelo numa próxima.
3. **Sem commit:** a Evolução 13 está só no working tree (código, testes, migration, contratos do front, simulação e planos). Os `.csproj` modificados são atualizações de pacote do dono do projeto.
4. **Front:** repassar os contratos na ordem `PLANO-FRONT-CATALOGO.md`, `-DEPOSITOS.md`, `-ATAQUE.md`, `-EXTRACAO.md` usando o prompt de `PROMPT-FRONT.md`. Pontos que quebram quem já lia o formato antigo: `state.combat` (`effectiveness[]`), `state.skills[]` ganhou a skill `Deposits` e `nextRequirement`, `state.deposits` (agora com `oreType`, `rarity`, `unitsPerEnergy`, sem `drops`), `times` da rota `mine` em pontos de energia, e a cadeia de missões reordenada.
5. **Balanceamento a revisar com jogadores reais:** níveis de desbloqueio (10, 14, 17, 20), `PrizePerDefense` (40), defesas das faixas (50/100/200), razões de contra-ataque (5/10/20%), `Weight` e `Value` dos minérios, XP da extração (1 por ponto). A gema bruta ainda vale ~0 sem mercado.
6. Pequenas: o `dotnet-ef` global é a 10.0.11 e o runtime é 10.0.14 (só aviso); o `ShardsTests` avisa de conflito de versão do `EntityFrameworkCore.Relational` (10.0.4 x 10.0.14), vindo das atualizações de pacote.
7. **Concorrência real:** os testes usam EF InMemory; a criação simultânea da mesma oferta (índice único) e dois ataques ou extrações ao mesmo depósito (tokens `xmin` + `ConcurrencyRetry`) só se confirmam no Postgres.

## Decisões de projeto que valem lembrar
- Idioma: português em textos, respostas e documentação. Enums e rotas em inglês.
- Nenhum balanceamento fica no código: tudo vem do `appsettings.json` (`Shards:Balance`), e o validador (`GameBalanceOptionsValidator`) derruba a subida com mensagem clara se estiver errado.
- Um minério novo é uma linha no catálogo (`Ores`) mais o valor no enum `OreType`. Um elemento novo entra junto do minério que o introduz.
- Sem processo em segundo plano: tudo é calculado na leitura (como energia, vagonete e diárias). Ofertas semanais nascem na primeira leitura da semana e a expiração é calculada na leitura (`GameRules.EffectiveStatus`). A barra de exploração também sai regenerada na leitura (`ShardsMapper.ToPlayerRes`).
- As duas barras de energia compartilham `GameRules.RegenerateEnergy(energia, máximo, último, segundosPorPonto)`.
- Sempre rodar a simulação de novo ao mudar balanceamento: `python Shards/tools/simulate_economy.py --markdown`.

## Dicas de ferramenta (aprendidas na prática)
- **Build bloqueado pelo IIS Express:** se o Visual Studio estiver rodando a API, as DLLs de `UniqueServer/bin` ficam travadas. Compilar o host para uma pasta temporária: `dotnet build UniqueServer/UniqueServer.csproj -o <pasta temporária>`. Não encerrar o processo do usuário.
- **`dotnet ef migrations` com o IIS travando:** definir as variáveis de ambiente `OutputPath=<pasta>/` e `OutDir=<pasta>/net10.0/` ao rodar o comando (e `ASPNETCORE_ENVIRONMENT=Development`), com `--project Shards --startup-project UniqueServer --context ShardsDbctx`. O EF gera `defaultValue: 0` para colunas novas e `-infinity` para datas: ajustar à mão na migration quando o default tem que ser outro (foi o caso de `ExploreEnergy`). Conferir o SQL com `dotnet ef migrations script <anterior>` e `has-pending-model-changes`. **Cuidado com migrations vazias:** o EF cria uma migration vazia se carregar uma DLL antiga.
- **Scripts Python no shell:** heredocs de Python com muitas aspas e barras invertidas falham no shell do Windows. Gravar o script com a ferramenta de escrita e executar com `python <arquivo>`.
- **Verificação por HTTP sem tocar no banco remoto:** montar um host isolado (projeto web que compila `ShardsController.cs`, `BaseController.cs` e `ShardsRateLimit.cs`, referencia `Shards` e `BaseModels`, usa EF InMemory e uma autenticação de teste por cabeçalho `X-Uid`) na pasta temporária da sessão. Alinhar as versões dos pacotes EF com as do `Shards.csproj` (hoje 10.0.14).
- **Testes de serviço:** usam EF InMemory (sem índices únicos nem `xmin`); a concorrência real só se confirma no Postgres.
