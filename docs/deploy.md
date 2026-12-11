# Deploy em produção

Passo a passo para subir o Atendente numa VPS Linux com Docker Compose, do servidor vazio até a primeira clínica atendendo. Os arquivos citados estão em `deploy/`; a visão geral fica na [arquitetura](arquitetura.md), seções 3 (Produção e Backup) e 11 (Alertas ao operador). A escolha da VPS está na [ADR 0006](adr/0006-producao-em-vps.md).

Todos os valores de exemplo são fictícios. Segredo nenhum entra no repositório: eles ficam só no `deploy/.env` do servidor.

## 1. O que é preciso antes

- Uma VPS com Ubuntu 24.04 LTS (ou outra versão LTS suportada pelo Docker), 2 vCPUs, 4 GB de memória e 40 GB de disco, de preferência em São Paulo, perto dos pacientes e da Meta na região.
- Um domínio ou subdomínio para a Api, como `atendente.example.com`.
- Uma chave da API da Anthropic.
- Um app na Meta com o produto WhatsApp e acesso ao portfólio empresarial da clínica (seção 8).
- Um bot do Telegram para os alertas (seção 6).
- Um destino para a cópia dos backups fora do servidor que o rclone aceite (seção 7).

## 2. DNS e servidor

1. No DNS do domínio, crie um registro `A` (e `AAAA`, se a VPS tiver IPv6) apontando o subdomínio para o IP da VPS. O Caddy só consegue o certificado depois que o nome resolve para o servidor.
2. Entre como root, crie um usuário para administrar o servidor e dê `sudo` a ele:

   ```bash
   adduser operador
   usermod -aG sudo operador
   ```

3. Copie a sua chave SSH pública para esse usuário (`ssh-copy-id operador@IP_DA_VPS`, do seu computador) e confira que o login por chave funciona antes de seguir.
4. Desligue o login por senha e o login direto do root em `/etc/ssh/sshd_config` (`PasswordAuthentication no` e `PermitRootLogin no`) e reinicie o SSH com `sudo systemctl restart ssh`. Mantenha a sessão atual aberta até testar o login numa nova.
5. Deixe o relógio do servidor em UTC, que é o que o cron do backup espera: `timedatectl` mostra o fuso; `sudo timedatectl set-timezone UTC` acerta. O fuso de cada clínica é tratado pela aplicação, não pelo servidor.

### Firewall

```bash
sudo ufw allow OpenSSH
sudo ufw allow 80/tcp
sudo ufw allow 443/tcp
sudo ufw allow 443/udp
sudo ufw enable
```

Cuidado: as portas que um contêiner publica passam por fora do ufw, porque o Docker roteia esse tráfego antes das regras dele. Por isso o `compose.yaml` só publica as portas do Caddy (80 e 443). O banco e a Api não têm porta publicada e não devem ganhar uma: não há regra de firewall que os proteja.

## 3. Docker

Instalação pelo repositório oficial do Docker, como na documentação dele ([Install Docker Engine on Ubuntu](https://docs.docker.com/engine/install/ubuntu/)). O pacote `docker.io` do Ubuntu não serve: ele não traz o plugin do Compose na versão usada aqui.

```bash
sudo apt update
sudo apt install ca-certificates curl
sudo install -m 0755 -d /etc/apt/keyrings
sudo curl -fsSL https://download.docker.com/linux/ubuntu/gpg -o /etc/apt/keyrings/docker.asc
sudo chmod a+r /etc/apt/keyrings/docker.asc

sudo tee /etc/apt/sources.list.d/docker.sources <<EOF
Types: deb
URIs: https://download.docker.com/linux/ubuntu
Suites: $(. /etc/os-release && echo "${UBUNTU_CODENAME:-$VERSION_CODENAME}")
Components: stable
Architectures: $(dpkg --print-architecture)
Signed-By: /etc/apt/keyrings/docker.asc
EOF

sudo apt update
sudo apt install docker-ce docker-ce-cli containerd.io docker-buildx-plugin docker-compose-plugin
sudo docker run hello-world
```

No Ubuntu, o Docker já sobe sozinho quando o servidor reinicia, e os serviços do compose voltam junto (`restart: unless-stopped`).

Para usar o `docker` sem `sudo`, ponha o seu usuário no grupo `docker` (`sudo usermod -aG docker $USER`) e entre de novo. Esse grupo equivale a root no servidor: só o usuário que administra a plataforma deve estar nele.

## 4. Código e configuração

```bash
sudo mkdir -p /srv/atendente
sudo chown $USER: /srv/atendente
git clone https://github.com/Vicentolah17/atendente.git /srv/atendente
cd /srv/atendente/deploy
cp .env.example .env
chmod 600 .env
nano .env
```

O `.env` tem o domínio, a senha do banco, a chave do JWT, a chave da IA, os segredos da Meta, o primeiro Admin, o Telegram, os preços da IA e o backup. Cada variável está explicada no próprio `.env.example`. Algumas dicas:

- Senha do banco e chave do JWT: gere com `openssl rand -base64 32`. Não use aspas no `.env`.
- `WHATSAPP_VERIFY_TOKEN`: um texto aleatório que você inventa e repete no painel da Meta (seção 8).
- `WHATSAPP_APP_SECRET`: a chave secreta do app, no painel do app na Meta. Com ela a Api confere a assinatura de cada chamada do webhook.
- Preços da IA: os valores em dólares por milhão de tokens da tabela atual do provedor, para o modelo padrão. Sem eles o compose não sobe: o custo ficaria zerado e o limite de gasto diário não agiria.

Falta alguma variável obrigatória, o `docker compose` não sobe e diz qual.

## 5. Primeira subida

```bash
cd /srv/atendente/deploy
VERSAO=$(git rev-parse --short HEAD) docker compose up -d --build
docker compose ps
docker compose logs -f api
```

A ordem é automática: o Postgres fica saudável, o serviço `migracoes` aplica as migrations e termina, a Api sobe e o Caddy pede o certificado. Confira:

```bash
curl https://atendente.example.com/health
```

Depois, entre com o Admin inicial (`POST /auth/login`, exemplo no README). Funcionou, esvazie `ADMIN_INICIAL_SENHA` no `.env` e rode `docker compose up -d` para recriar a Api sem ela. O Admin já existe no banco e não é criado de novo.

## 6. Alertas no Telegram

1. No Telegram, converse com o `@BotFather`, mande `/newbot` e siga as perguntas. No fim ele dá o token do bot, no formato `123456789:AA...`. Ele é segredo: quem tiver o token manda mensagens como o bot.
2. Abra a conversa com o seu bot e mande qualquer mensagem (por exemplo, `/start`). Bot não pode escrever para quem nunca falou com ele.
3. No servidor, descubra o id da conversa. O espaço no começo da linha evita que o token vá para o histórico do shell:

   ```bash
    curl "https://api.telegram.org/botSEU_TOKEN/getUpdates"
   ```

   O número em `"chat":{"id":...}` é o `TELEGRAM_CHAT_ID`.
4. Ponha `TELEGRAM_TOKEN_DO_BOT` e `TELEGRAM_CHAT_ID` no `.env` e rode `docker compose up -d`. Os dois vão juntos: com só um, a Api não sobe.

O que gera alerta está na arquitetura, seção 11. Sem o bot configurado, os alertas só aparecem no log da Api.

### Monitor externo

Os alertas saem de dentro da Api: com ela fora do ar, ninguém avisa. Cadastre `https://atendente.example.com/health` num serviço de monitoramento externo (há opções gratuitas), com verificação a cada poucos minutos e aviso por e-mail ou pelo Telegram. O `/health` responde 200 com a Api de pé e o banco alcançável.

## 7. Backup

O `deploy/backup.sh` faz o dump do banco e copia as chaves do Data Protection, que abrem os tokens das clínicas gravados no banco. Um sem o outro não serve.

### Agendar

```bash
sudo cp /srv/atendente/deploy/atendente-backup.cron /etc/cron.d/atendente-backup
sudo chmod 644 /etc/cron.d/atendente-backup
sudo bash /srv/atendente/deploy/backup.sh
sudo ls -l /var/backups/atendente
```

Roda todo dia às 03:30 UTC (00:30 em Palmas), como root, com log em `/var/log/atendente-backup.log`. Os arquivos ficam só legíveis pelo root e são apagados depois de `BACKUP_DIAS` dias.

### Cópia fora do servidor

Backup que só existe no servidor some junto com ele. O script envia cada backup para o remote do `BACKUP_REMOTO`, que deve ser do tipo crypt do rclone: os arquivos têm dados de pacientes e saem do servidor já criptografados.

1. Instale o rclone pelo script oficial ([rclone.org/install](https://rclone.org/install/)); os pacotes das distribuições costumam estar desatualizados:

   ```bash
   sudo -v ; curl https://rclone.org/install.sh | sudo bash
   ```

2. Como root, que é quem roda o cron, crie dois remotes com `sudo rclone config`:
   - o do armazenamento escolhido (por exemplo `nuvem`), seguindo a página dele na documentação do rclone;
   - um do tipo `crypt` (por exemplo `backup-cripto`) apontando para uma pasta só dele nesse armazenamento (`nuvem:atendente-backups`), com criptografia de nomes `standard`, uma senha e um salt (`password2`) diferentes. Deixe o rclone gerar os dois.
3. Guarde a senha e o salt do crypt fora do servidor, num gerenciador de senhas. Sem eles, os backups remotos não abrem. No `rclone.conf` eles ficam só ofuscados, não criptografados: o arquivo é do root e não deve sair do servidor.
4. Ponha `BACKUP_REMOTO=backup-cripto:` no `.env`, rode o backup à mão uma vez e confira com `sudo rclone ls backup-cripto:`.

O rclone também consegue criptografar o próprio `rclone.conf` com senha, mas aí o cron precisaria dessa senha para rodar sem ninguém. Aqui o arquivo fica protegido pelas permissões do root.

### Testar a restauração

Backup que nunca foi restaurado não é backup. Faça o teste ao subir e depois de tempos em tempos, **num computador de teste, não no servidor de produção**: o `restaurar-backup.sh` apaga o banco atual.

1. No computador de teste, com Docker: clone o repositório, crie um `deploy/.env` com valores de teste e `DOMINIO=localhost`, e suba com `docker compose up -d --build`.
2. Traga o backup mais recente: `rclone copy backup-cripto: ./backups` (com a mesma configuração do crypt) ou por `scp` do servidor.
3. Restaure:

   ```bash
   bash deploy/restaurar-backup.sh backups/banco-AAAAMMDDTHHMMSSZ.dump backups/chaves-AAAAMMDDTHHMMSSZ.tar.gz
   ```

4. Confira pela API (`https://localhost`; no `curl`, `-k` aceita o certificado local do Caddy) que as clínicas e os pacientes estão lá. Em seguida apague tudo com `docker compose down -v`: o computador de teste ficou com dados reais de pacientes.

### Sobre as chaves

As chaves do Data Protection ficam sem criptografia no volume `atendente_chaves`, protegidas pelas permissões do Docker no servidor (só o root lê). Quem tiver root no servidor consegue abrir os tokens das clínicas. Por isso o acesso ao servidor é só por chave SSH, o grupo `docker` tem só o administrador e a cópia remota vai criptografada. Se o servidor for comprometido, troque os tokens de todas as clínicas na Meta e na API (`PUT /clinicas/{id}/numeros-whatsapp/{phoneNumberId}/token`).

## 8. Meta (WhatsApp Cloud API)

Os nomes dos menus mudam com frequência no painel da Meta. Em caso de dúvida, vale a documentação da Cloud API.

1. **Webhook do app.** No painel do app, em WhatsApp > Configuração, informe:
   - URL de callback: `https://atendente.example.com/webhooks/whatsapp`;
   - token de verificação: o mesmo `WHATSAPP_VERIFY_TOKEN` do `.env`.

   A Meta chama a URL na hora para conferir o token; com a Api de pé, a verificação passa. Depois assine o campo `messages`, que traz as mensagens dos pacientes e os status das mensagens enviadas.
2. **Modo do app.** Deixe o app no modo ativo (Live): em modo de desenvolvimento, parte dos webhooks não é enviada.
3. **Token permanente.** O token temporário do painel expira em horas. Nas configurações do portfólio empresarial, em Usuários do sistema, crie um usuário do sistema, atribua a ele o app (controle total) e a conta do WhatsApp Business (controle total) e gere um token com as permissões `business_management`, `whatsapp_business_messaging` e `whatsapp_business_management`. É esse token que vai para a API do Atendente.
4. **Assinatura da conta.** Cada conta do WhatsApp Business precisa ser inscrita no app para mandar webhooks para ele:

   ```bash
   curl -X POST "https://graph.facebook.com/v26.0/WABA_ID/subscribed_apps" -H "Authorization: Bearer TOKEN_DO_USUARIO_DO_SISTEMA"
   ```

   A resposta é `{"success": true}`.
5. **Template.** Crie e envie para aprovação, na conta do WhatsApp Business da clínica, o template `aviso_de_handoff` descrito na arquitetura (seção 9, Aviso à recepção): categoria utilidade, idioma pt_BR, quatro variáveis no corpo. Sem ele aprovado, a recepção não é avisada dos handoffs, e o operador recebe alerta.

## 9. Clínica piloto

Com o token do Admin (`POST /auth/login`), na ordem abaixo. Os exemplos de `curl` estão no README e as rotas e regras na arquitetura, seção 10.

1. `POST /clinicas`: nome, nicho e fuso (vazio vira `America/Araguaina`).
2. `PUT /clinicas/{id}`: endereço, convênios e o **telefone da recepção**, que recebe os avisos de handoff.
3. `PUT /clinicas/{id}/agente`: nome do agente, tom e o **link do aviso de privacidade** da clínica. Ajuste os limites de uso se o padrão (50 mensagens por paciente e US$ 10 de IA por dia) não servir.
4. `POST /clinicas/{id}/procedimentos` para cada procedimento, com preço, e `PUT /clinicas/{id}/horarios` com a semana de atendimento. O agente só informa o que está cadastrado.
5. `PUT /clinicas/{id}/retencao`, se o prazo combinado com a clínica não for o padrão de 12 meses.
6. `POST /clinicas/{id}/numeros-whatsapp`: `phoneNumberId`, `wabaId` e o token permanente. O token é guardado criptografado.
7. `POST /clinicas/{id}/usuarios`: o acesso da recepção, para ver leads, conversas, handoffs e confirmar pedidos de agendamento.

Antes de divulgar o número:

- Mande mensagens de um celular seu: pergunte preço, peça um horário e peça para falar com alguém. Confira a resposta, o aviso de privacidade no primeiro contato, o pedido em `GET /clinicas/{id}/solicitacoes` e o aviso de handoff chegando no WhatsApp da recepção.
- Apague os dados desse teste com `DELETE /clinicas/{id}/pacientes/{pacienteId}`.
- Combine com a recepção como ela confirma ou cancela os pedidos e o que faz quando recebe um handoff.
- Acompanhe os primeiros dias pelo log (`docker compose logs -f api`), pelos alertas e pelo relatório do mês (`GET /clinicas/{id}/relatorios-mensais/{ano}/{mes}`).

## 10. Atualizar e operar

Nova versão:

```bash
cd /srv/atendente
git pull
cd deploy
VERSAO=$(git rev-parse --short HEAD) docker compose up -d --build
docker image prune -f
```

As migrations novas rodam antes de a Api nova subir. Se alguma falhar, a Api nova não sobe e o erro fica em `docker compose logs migracoes`. Para voltar, faça `git checkout` do commit anterior e suba de novo. Migration que já rodou não é desfeita sozinha: se ela mudou dados, restaure o backup.

Comandos do dia a dia:

| Para | Comando |
|---|---|
| Ver os serviços | `docker compose ps` |
| Acompanhar o log da Api | `docker compose logs -f --since 1h api` |
| Reiniciar a Api | `docker compose restart api` |
| Ver o último backup | `sudo tail -n 20 /var/log/atendente-backup.log` |
| Espaço em disco | `df -h` e `docker system df` |
| Abrir o banco | `docker compose exec postgres psql -U atendente -d atendente` (usuário e banco do `.env`) |

O log do Docker já é limitado a 5 arquivos de 10 MB por serviço. Imagens antigas acumulam a cada atualização: o `docker image prune -f` acima apaga as que ficaram sem uso.
