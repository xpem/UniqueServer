# LGPD: exclusão e privacidade dos dados

**Status:** anotado, nada a implementar agora. Escrito em 19/12/2026.

Vale para todos os sistemas atendidos por este servidor. É um levantamento técnico, feito a partir do código; não substitui orientação jurídica.

## Situação dos sistemas

Uma única conta (email e senha, ou Google) dá acesso a todos.

| Sistema | Fase | Exclusão dos dados hoje |
|---|---|---|
| Bookshelf | Beta | Sim, pela página de exclusão |
| XpemFinancial | Testes internos | Não |
| Inventário | Testes internos | Só as identificações por foto |
| Shards | Testes internos | Não |

## Direção pensada

Excluir tudo de uma vez não parece bom, porque a conta é compartilhada: quem quer sair de um sistema perderia os outros. A ideia é **uma página com opções separadas por sistema**:

- [ ] Excluir dados do Bookshelf
- [ ] Excluir dados do XpemFinancial
- [ ] Excluir dados do Inventário

Cada opção apaga só aquele sistema e mantém a conta.

## Como está em produção

Página pública `User/UserDataExclusion`, no ar desde dezembro de 2024. Pede email e senha e tem duas opções:

1. **Dados do Bookshelf, mantendo a conta.** Já segue a direção acima.
2. **Dados do Bookshelf e a conta.** Apaga o login usado por todos os sistemas. Financeiro, Inventário e Shards ficam no banco sem dono.

Problemas conhecidos:

- A exclusão é imediata: sem confirmação por email, sem prazo para desistir e sem registro de quem excluiu. Quem descobrir a senha de alguém apaga os dados na hora.
- O formulário envia para `/User/...`, sem o `/api` usado em produção. Pode não funcionar; não foi testado.
- Conta criada só com Google pode não ter senha e, nesse caso, não consegue usar a página.
- Depois da exclusão, o token de acesso vale por até 15 dias. Um app ainda logado pode recriar dados.

## O que já está pronto, sem publicar

Branch local `exclusao-de-dados-financeiros` deste repositório (commit `062e5b4`, sem push). Ela apaga tudo de uma vez junto com a conta, então **não publicar como está**.

Dá para aproveitar as partes, que já são separadas por sistema e testadas:

- Financeiro: `FinancialDataRepo`, que também apaga o histórico de alterações.
- Inventário: `InventoryDataRemover`, que também apaga as fotos e as miniaturas.
- Shards: `ShardsDataRepo`.

## Outros pontos a tratar

- **Backups:** o servidor guarda os 30 últimos, mas a rotina não apaga as cópias do banco e das fotos no Google Drive. Um dado excluído continua lá. Há também cópias do banco no computador, na pasta `docs/bkp banco de dados`, que fica ao lado deste repositório, fora do Git.
- **Logs:** o login por senha grava o email do usuário nos logs enviados ao Grafana.
- **Terceiros:** a identificação por foto do Inventário envia a imagem para a API do Claude. A política de privacidade precisa dizer isso.
- **Política de privacidade:** só fala do Bookshelf e é de 24/12/2024. Não cita os dados financeiros, as fotos nem o histórico de alterações.
- **Acesso aos dados:** a política promete ao usuário uma cópia dos dados. Hoje isso só é possível à mão.

## Quando retomar

- **Bookshelf, antes de sair do beta:** é o único com gente de fora. Conferir se a página funciona em produção e decidir o que fazer com a opção 2.
- **Cada um dos outros, antes de abrir para o público:** ter a exclusão própria e a política de privacidade atualizada. Conferir também as regras da Google Play sobre exclusão de conta, que costumam pedir um link para isso.

## Decisões em aberto

- [ ] O Shards entra como uma quarta opção?
- [ ] Continua existindo a opção de excluir a conta inteira? Se sim, o que acontece com os dados dos outros sistemas?
- [ ] A exclusão terá confirmação por email e prazo para cancelar? De quantos dias?
- [ ] Como quem entra só com Google confirma o pedido?
- [ ] Por quanto tempo guardar backups e logs?
