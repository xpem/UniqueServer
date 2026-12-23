# Backups do servidor

| Workflow | Quando | O que guarda | Destino no Drive |
|---|---|---|---|
| `backup-postgres.yml` | Todo dia, 02:00 UTC | Bancos Postgres e fotos | `Backups/postgres` e `Backups/arquivos` |
| `backup-mysql.yml` | Todo dia, 02:30 UTC | Banco MySQL do XpemMercurio, criptografado | `Backups/mysql` |
| `backup-servidor.yml` | Domingo, 03:00 UTC | Configuração do servidor, criptografada | `Backups/servidor` |

Para remontar o servidor inteiro numa máquina nova, siga [restaurar-servidor.md](restaurar-servidor.md).

## O que entra no backup da configuração

- Units do systemd, proxy, certificados, crontab, rede e firewall.
- `appsettings*.json`, `.env` e `ecosystem.config.*` em `/var/www`, mais os arquivos apontados por `EnvironmentFile=`.
- Configuração e dados do Gitea, se instalado em `/etc/gitea` e `/var/lib/gitea`.
- Configuração do `rclone`, lista do PM2 e chaves do ASP.NET.
- Um inventário de pacotes, serviços e runtimes (pasta `inventario`).

A lista de caminhos fica em `scripts/backup-servidor.sh`.

**Não entra:** bancos MySQL (têm o workflow próprio, abaixo), volumes do Docker, o que estiver em outro servidor e o que o deploy gera a partir do Git.

## Ativar

1. Crie uma senha longa no seu gerenciador de senhas. **Sem ela o backup não pode ser aberto**, e ela não pode ficar só no servidor.
2. No Gitea, em *Settings → Actions → Secrets* do repositório, crie `BACKUP_PASSPHRASE` com essa senha.
3. Envie a branch que tem o workflow para `run-backup`, para disparar a primeira execução:

```powershell
git push origin main:run-backup
```

4. No log da execução, confira as linhas `não existe:`. Se algo que o servidor usa aparecer ali (ou estiver em outro caminho), ajuste a lista no script.

## Restaurar

Baixe o arquivo `servidor_<data>.tar.gz.gpg` do Drive. No Git Bash (o `gpg` vem com o Git), em uma pasta vazia:

```bash
gpg --output servidor.tar.gz --decrypt servidor_<data>.tar.gz.gpg
tar -xzf servidor.tar.gz
```

O `gpg` pede a senha. Os arquivos extraídos contêm senhas e chaves: apague a pasta depois de usar.

No servidor novo, copie os arquivos um a um para os mesmos caminhos, em vez de extrair tudo sobre `/`. O `etc/fstab` e a configuração de rede são específicos da máquina antiga.

## Banco MySQL do XpemMercurio

### Ativar

1. No servidor que roda as actions, instale o cliente: `apt install default-mysql-client`.
2. Nos secrets do repositório no Gitea, crie `MERCURIO_DB_HOST`, `MERCURIO_DB_USER` e `MERCURIO_DB_PASS`, com os dados da connection string `LogisticsConn` de produção. `BACKUP_PASSPHRASE` é a mesma do backup da configuração.
3. Se o MySQL estiver em outro servidor, ele precisa aceitar a conexão desse usuário a partir do IP do servidor das actions, com TLS.

A porta (3306) e o nome do banco (`XpemMercurio`) são os padrões de `scripts/backup-mysql.sh`.

### Restaurar

O arquivo contém o `CREATE DATABASE`: restaurar **substitui as tabelas** do banco `XpemMercurio` no servidor de destino. Confira o destino antes.

```bash
gpg --output mercurio.sql.gz --decrypt XpemMercurio_<data>.sql.gz.gpg
gunzip mercurio.sql.gz
mysql -h <servidor> -u <usuario> -p < mercurio.sql
```
