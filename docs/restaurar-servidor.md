# Restaurar o servidor do zero

Roteiro para remontar o servidor numa máquina nova, a partir dos backups do Google Drive. O que cada backup guarda está em [backup.md](backup.md).

> **Ainda não testado.** Foi escrito a partir dos scripts de backup e dos workflows, sem acesso ao servidor. Os pontos marcados com **[confirmar]** dependem de como ele está montado. Faça o [ensaio](#ensaio-em-máquina-virtual) e corrija o que divergir.

Guarde uma cópia deste arquivo no Drive: o Gitea cai junto com o servidor.

**Fora deste roteiro:** o XpemMercurio, publicado por SSH em um servidor definido nos secrets do GitHub. A restauração do banco dele está em [backup.md](backup.md#banco-mysql-do-xpemmercurio).

## O que você precisa ter fora do servidor

- [ ] `BACKUP_PASSPHRASE`. Sem ela, não há como abrir o backup da configuração nem o do MySQL.
- [ ] Acesso à conta do Google do Drive, incluindo o segundo fator.
- [ ] Acesso ao roteador, ao DNS dos domínios e, se usado, ao Cloudflare.
- [ ] Keystore do Android do XpemFinancial e a senha dela.
- [ ] Clones dos repositórios no computador. São o plano B se o Gitea não voltar.

## Ordem

Cada etapa depende das anteriores: sistema → arquivos do backup → programas → Postgres → fotos e configuração → Gitea → runner → sites → proxy.

Os comandos são para Debian ou Ubuntu, como `root` (`sudo -i`).

## 1. Sistema

1. Instale a mesma distribuição e versão do servidor antigo. Se não souber qual era, faça a etapa 2 em outro computador e veja `inventario/sistema.txt`.
2. Use o mesmo IP, `192.168.100.106`: os endereços dos repositórios e talvez outras configurações apontam para ele. Desligue antes a máquina antiga, se ela ainda ligar.
3. Crie o usuário dos sites e instale o básico:

```bash
adduser --disabled-password --gecos "" xpemdev
apt update
apt install -y gnupg curl wget git rclone
```

## 2. Abrir os backups

Pelo navegador, baixe do Drive o arquivo mais recente de cada pasta e copie para `/root/restauracao`:

- `Backups/servidor/servidor_<data>.tar.gz.gpg`
- `Backups/postgres/all_databases_<data>.sql.gz`

```bash
chmod 700 /root/restauracao
cd /root/restauracao
mkdir -p servidor
gpg --output servidor.tar.gz --decrypt servidor_*.tar.gz.gpg
tar -xzf servidor.tar.gz -C servidor
ls servidor servidor/inventario
```

O `gpg` pede a `BACKUP_PASSPHRASE`. **Não extraia nada direto em `/`**: rede e `fstab` são da máquina antiga.

O inventário orienta as próximas etapas:

| Arquivo | Para quê |
|---|---|
| `sistema.txt` | Distribuição e versão |
| `pacotes.txt` | Pacotes instalados à mão |
| `servicos.txt` | Serviços que iniciavam com o sistema |
| `dotnet.txt`, `node.txt` | Versões do .NET e do Node |
| `containers.txt` | Contêineres, se havia. **Os volumes não estão no backup** |
| `firewall.txt`, `crontab.txt` | Regras de firewall e tarefas agendadas |

## 3. Programas

Use `pacotes.txt` como lista de conferência, sem instalar tudo de uma vez. O necessário para estes repositórios:

| Programa | Usado por |
|---|---|
| PostgreSQL, na mesma versão principal ou mais nova | Bancos do UniqueServer |
| SDK do .NET 10 | Deploy do UniqueServer (compila no próprio servidor) |
| Node | Actions e, conforme `servicos.txt`, sites em Node |
| Google Chrome | Testes no deploy do AncestralShards |
| Proxy (nginx, Apache, Caddy ou cloudflared) | Acesso externo **[confirmar]** |
| `default-mysql-client` | Backup do MySQL |
| Workload `maui-android` do .NET | Deploy do XpemFinancial |

A versão do Postgres antigo está no começo do dump:

```bash
zcat /root/restauracao/all_databases_*.sql.gz | grep -m1 'Dumped from database version'
```

Os repositórios de pacotes extras estão em `servidor/etc/apt/sources.list.d`. As chaves deles não estão no backup: siga a instalação oficial de cada programa.

## 4. Postgres

O dump traz todos os bancos, os usuários e as senhas deles. Restaure em um Postgres **recém-instalado e vazio**:

```bash
cd /root/restauracao
zcat all_databases_*.sql.gz | sudo -u postgres psql -d postgres > postgres.log 2> postgres-erros.log
grep ERROR postgres-erros.log
sudo -u postgres psql -l
```

- O erro `role "postgres" already exists` é esperado. Qualquer outro precisa ser entendido antes de seguir.
- Confira se os bancos aparecem na lista e se as tabelas principais têm registros.
- Compare `servidor/etc/postgresql` com a configuração nova (`pg_hba.conf`, `postgresql.conf`) e leve só o que foi alterado à mão.

## 5. Fotos e configuração dos sites

Recupere primeiro o acesso do `rclone` ao Drive e baixe as fotos:

```bash
cd /root/restauracao
mkdir -p /root/.config
cp -a servidor/root/.config/rclone /root/.config/
rclone lsd gdrive:Backups

rclone copy gdrive:Backups/arquivos/itens /var/www/xpemuniqueserver/StaticFiles/ItemsImages --progress
```

Se o `rclone` recusar o acesso, rode `rclone config reconnect gdrive:`.

Se existir `Backups/arquivos/identificacoes` no Drive:

```bash
rclone copy gdrive:Backups/arquivos/identificacoes /var/www/xpemuniqueserver-data/identificacoes --progress
chown -R xpemdev:xpemdev /var/www/xpemuniqueserver-data
```

As miniaturas não estão no backup; o app gera de novo.

Depois, a configuração de produção dos sites (`.env`, `appsettings*.json`) e as chaves do ASP.NET:

```bash
cd /root/restauracao/servidor
[ -d var/www ] && cp -a var/www/. /var/www/
[ -d root/.aspnet ] && cp -a root/.aspnet /root/
chown -R xpemdev:xpemdev /var/www/xpemuniqueserver
ls -d home/*/.aspnet 2>/dev/null
```

Se o último comando listar algo, copie para a mesma pasta em `/home`, com o dono certo.

Units do systemd: copie só as que são suas, uma a uma. O `xpemuniqueserver.service` é obrigatório.

```bash
ls etc/systemd/system/*.service
cp etc/systemd/system/xpemuniqueserver.service /etc/systemd/system/
grep -hE '^(User|ExecStart|EnvironmentFile|WorkingDirectory)=' etc/systemd/system/*.service
```

O `grep` mostra os usuários, programas e arquivos de ambiente que cada unit espera. Crie os usuários que faltarem e copie os arquivos de `EnvironmentFile` para o mesmo caminho. Então:

```bash
systemctl daemon-reload
```

Ainda não inicie os serviços: os programas só chegam na etapa 8.

## 6. Gitea

**[confirmar]** O backup só cobre o Gitea instalado em `/etc/gitea` e `/var/lib/gitea`. Se `servidor/var/lib/gitea` não existir, vá para o [plano B](#plano-b-sem-o-gitea).

1. Veja o usuário e o caminho do programa em `servidor/etc/systemd/system/gitea.service`. Em geral, são `git` e `/usr/local/bin/gitea`.
2. Crie o usuário e instale o binário pela [documentação oficial](https://docs.gitea.com/installation/install-from-binary). Use a mesma versão do antigo ou uma mais nova, nunca uma anterior.
3. Copie os dados:

```bash
cd /root/restauracao/servidor
cp -a etc/gitea /etc/
cp -a var/lib/gitea /var/lib/
cp etc/systemd/system/gitea.service /etc/systemd/system/
chown -R git:git /var/lib/gitea
chown -R root:git /etc/gitea
systemctl daemon-reload
systemctl enable --now gitea
systemctl status gitea --no-pager
```

O `/etc/gitea/app.ini` tem que ser o antigo: a `SECRET_KEY` dele abre os secrets das actions.

Abra `http://192.168.100.106:3000`, entre e confira os repositórios. O backup é semanal, então **commits posteriores ao último domingo podem faltar**. Envie de novo a partir dos clones do computador:

```bash
git push origin --all
git push origin --tags
```

Se o Gitea usar SQLite, a cópia foi feita com ele ligado e pode vir com defeito. Com o Gitea parado, confira (exige o pacote `sqlite3`; o caminho está em `PATH`, na seção `[database]` do `app.ini`):

```bash
sqlite3 /var/lib/gitea/data/gitea.db "PRAGMA integrity_check;"
```

Se não responder `ok`, repita com o backup da semana anterior.

### Plano B: sem o Gitea

Instale um Gitea novo, crie os repositórios vazios com os mesmos nomes e envie os clones do computador. Será preciso recriar os secrets e as variáveis:

| Repositório | Secrets e variáveis |
|---|---|
| UniqueServer | `BACKUP_PASSPHRASE`, `DB_USER`, `DB_PASS`, `MERCURIO_DB_HOST`, `MERCURIO_DB_USER`, `MERCURIO_DB_PASS` |
| XPEMInventory | variáveis `DEPLOY_DIR` e `SERVICE_NAME` |
| XpemFinancial | `API_ADDRESS`, `KEY32`, `IV16`, `ANDROID_KEYSTORE_BASE64`, `ANDROID_KEY_ALIAS`, `ANDROID_KEY_PASSWORD`, `GOOGLE_PLAY_SERVICE_ACCOUNT_JSON` |
| AncestralShards | nenhum |

## 7. Runner das actions

A configuração do runner não está no backup, mas basta registrar de novo.

1. Baixe o runner pela [documentação oficial](https://docs.gitea.com/usage/actions/act-runner).
2. No Gitea, em *Administração do site → Actions → Runners*, remova o antigo e gere um token.
3. Registre na pasta em que ele vai rodar:

```bash
act_runner register --no-interactive \
  --instance http://192.168.100.106:3000 \
  --token <token> \
  --name homelab \
  --labels ubuntu-latest:host
```

O `:host` faz os jobs rodarem direto na máquina, como os deploys exigem: eles gravam em `/var/www` e reiniciam serviços, então o runner precisa rodar como `root`.

4. Se a unit do runner estiver em `servidor/etc/systemd/system`, copie e ative. Senão, crie uma que rode `act_runner daemon` nessa pasta.

## 8. Publicar os sites

Os deploys só disparam no merge de um PR. Para publicar sem PR, abra a aba *Actions* de cada repositório no Gitea, entre na última execução de deploy e use **Executar novamente**. Comece pelo UniqueServer.

Se a execução antiga não estiver lá, publique à mão. UniqueServer:

```bash
git clone http://192.168.100.106:3000/Emanuel/UniqueServer.git /root/restauracao/UniqueServer
cd /root/restauracao/UniqueServer
dotnet publish UniqueServer/UniqueServer.csproj -c Release -o publish_output
cp -r publish_output/* /var/www/xpemuniqueserver/
chown -R xpemdev:xpemdev /var/www/xpemuniqueserver
systemctl enable --now xpemuniqueserver.service
systemctl status xpemuniqueserver.service --no-pager
```

AncestralShards:

```bash
git clone http://192.168.100.106:3000/Emanuel/AncestralShards.git /root/restauracao/AncestralShards
cd /root/restauracao/AncestralShards
npm ci
npm run build -- --configuration production
mkdir -p /var/www/ancestralshards
cp -r dist/ancestral-shards/browser/* /var/www/ancestralshards/
chown -R xpemdev:xpemdev /var/www/ancestralshards
```

XPEMInventory: mesmos passos, com origem em `dist/XPEMInventory`, destino em `DEPLOY_DIR` e reinício de `SERVICE_NAME` (variáveis do repositório no Gitea).

Ative também os outros serviços listados em `inventario/servicos.txt` que forem seus.

## 9. Proxy, certificados e rede

1. Copie de `servidor/etc` a pasta do proxy usado (`nginx`, `apache2`, `caddy` ou `cloudflared`) e a `letsencrypt`, sempre com `cp -a`, que preserva os links.
2. Teste a configuração antes de reiniciar. No nginx: `nginx -t && systemctl reload nginx`.
3. Refaça o firewall a partir de `inventario/firewall.txt`. Libere o SSH antes de ativar.
4. Refaça as tarefas de `inventario/crontab.txt` e de `servidor/etc/cron.d`.
5. No roteador, confira o redirecionamento de portas. Se o IP público mudou, atualize o DNS.

## 10. Conferir

- [ ] `systemctl --failed` não lista nada seu.
- [ ] Login funciona em cada app, de dentro e de fora da rede.
- [ ] Os dados e as fotos aparecem no inventário.
- [ ] O jogo carrega o estado de uma conta existente.
- [ ] Os certificados são válidos.
- [ ] Um PR mergeado publica sozinho.
- [ ] Os três backups voltam a rodar: `git push origin main:run-backup`. Confira os arquivos novos no Drive.

Por fim, apague os arquivos temporários, que contêm senhas e chaves:

```bash
rm -rf /root/restauracao
```

## Ensaio em máquina virtual

Siga as etapas 1 a 8 numa VM. A cópia carrega as credenciais reais, então **ela pode mexer na produção** se você não tomar estes cuidados:

- **IP diferente** do servidor. Nos comandos, troque `192.168.100.106` pelo IP da VM.
- Antes de iniciar qualquer serviço, procure conexões que apontem para o servidor real e troque por `127.0.0.1`:

```bash
grep -rnE '192\.168\.100\.106|Host=|Server=' /var/www --include='appsettings*.json' --include='.env*'
grep -rn '192.168.100.106' /etc/gitea /etc/systemd/system
```

- **Não inicie o `cloudflared`**: a VM passaria a receber acessos reais.
- **Não registre o runner no Gitea real**, só no da VM. E não rode os workflows de backup nela: gravariam no mesmo Drive.
- Depois de instalar os programas e baixar os arquivos, prefira deixar a VM sem acesso à rede de casa.

Anote o que faltou, corrija este roteiro, tire o aviso do topo e apague a VM. Repita uma vez por ano ou depois de uma mudança grande no servidor.
