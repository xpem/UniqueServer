# UniqueServer

## Nomes de projetos

- Módulos não levam o sufixo `Service`: `Shards`, `Financial`, `Inventory`, `Bookshelf`, `UserManagement`.
- Pasta, `.csproj` e namespace raiz têm o mesmo nome.
- Testes: `<Módulo>Tests`, como `ShardsTests`.
- `ClaudeService` é uma integração, não um módulo, e mantém o nome.

Use o padrão em projetos novos. Os antigos (`FinancialService`, `InventoryService`, `BookshelfService`, `UserService`) ainda não o seguem: só renomeie quando o usuário pedir, um módulo por PR.

## Banco de desenvolvimento local

Há um **Postgres 17 local** (`localhost:5432`, usuário `shards_dev`) com os bancos `Shards`, `User_Management`, `Financial`, `Inventory` e `Bookshelf`. Vale para todos os módulos.

**O `appsettings.Development.json` aponta para o servidor, que é produção.** O banco local só é usado por causa dos *user secrets* do projeto `UniqueServer` (as cinco `ConnectionStrings`), lidos apenas com `ASPNETCORE_ENVIRONMENT=Development`.

Antes de rodar o backend ou um comando de banco, confira que as cinco conexões apontam para `localhost`:

```powershell
dotnet user-secrets list --project UniqueServer
```

Se não apontarem, não altere dados e avise o usuário. A senha do banco local está nesses secrets. Para voltar ao servidor: `dotnet user-secrets clear --project UniqueServer`.

### Tabelas

| Banco | Como foi criado | Para atualizar depois de mudar o modelo |
|---|---|---|
| `Shards`, `Financial` | migrations | `dotnet ef database update --context <ShardsDbctx ou FinancialDbctx> --project <Shards ou FinancialService> --startup-project UniqueServer` |
| `Inventory` | `EnsureCreated` na subida do backend | apagar o banco local e subir o backend de novo |
| `User_Management`, `Bookshelf` | `dotnet ef dbcontext script` + `psql` | apagar e recriar o banco local com o script |

Os dados locais são descartáveis. Fora `Inventory`, que recebe valores iniciais na subida, os bancos começam vazios.

### Conta de teste

Use esta conta no banco local e **não crie outros usuários**. Nunca a use nem crie usuários contra o servidor.

- E-mail: `testuser@example.com`
- Senha: `123456`
