# Arquitetura do Atendente

Agente de atendimento no WhatsApp para clínicas, multi-tenant, em C#.

Versão 2 · 06/12/2026. Nome provisório da solução: **Atendente**.

## 1. Visão

Plataforma única que atende várias clínicas ao mesmo tempo. Cada clínica tem um número de WhatsApp dedicado, conectado à API oficial da Meta, e um agente de IA que responde 24 horas, qualifica o paciente, informa procedimentos e valores da própria clínica, registra pedidos de agendamento e transfere para a equipe quando a conversa exige um humano.

Nichos iniciais: estética, odontologia e fisioterapia em Palmas-TO.

Conta da Meta, número e domínio ficam em nome da clínica.

Objetivo duplo:

- Produto vendável para clínicas.
- Projeto principal de portfólio em C#/.NET.

## 2. Escopo do MVP

### Dentro

- Receber e responder mensagens de texto no número dedicado.
- Isolamento total entre clínicas (multi-tenant).
- Agente com dados reais da clínica: procedimentos, valores, horários, endereço, convênios e regras.
- Qualificação do paciente: nome, interesse, procedimento, urgência, melhor horário.
- Pedido de agendamento: o agente coleta a preferência e registra a solicitação. A recepção confirma.
- Transferência para humano (handoff) por notificação no WhatsApp da recepção.
- Histórico de conversas, leads e solicitações por clínica.
- Métricas por clínica: conversas, leads, agendamentos solicitados, handoffs, tempo de resposta e custo.
- Relatório mensal por clínica.
- Cadastro de clínicas e procedimentos por API administrativa.

### Fora (próximas versões)

- Áudio: no MVP o agente pede, com educação, que o paciente escreva. Transcrição entra na v2.
- Integração com sistemas de agenda das clínicas.
- Caixa de entrada própria para a recepção responder pelo número do agente.
- Migração do número principal da clínica para a API.
- Disparos de marketing.
- Cadastro de clínica pela própria Meta (Embedded Signup).

## 3. Stack

### Plataforma

- .NET 10 (LTS), C# 14, versão fixada em `global.json`.
- ASP.NET Core Web API com Controllers.

### Dados

- PostgreSQL.
- EF Core 10 com Npgsql.
- Migrations versionadas no repositório.

### Processamento

- O webhook grava a mensagem e responde 200 na hora.
- Um `BackgroundService` processa a fila salva no banco (tabela de entrada com status, sem Redis no MVP).
- Leitura da fila com `FOR UPDATE SKIP LOCKED`.

### IA

- Interface `ILlmClient` com implementação para a API da Anthropic (Claude). Provedor e modelo configuráveis por clínica.
- A implementação usa o SDK oficial da Anthropic para C# (ADR 0005). O modelo padrão é `claude-haiku-5-5`; cada chamada pode pedir outro modelo e outro limite de tokens.
- Uso de ferramentas (tool use) para buscar dados da clínica. O modelo nunca recebe a tabela inteira de preços solta no prompt e nunca inventa valor.

### WhatsApp

- WhatsApp Cloud API (oficial da Meta), via `HttpClient` tipado.
- Nenhuma biblioteca não oficial (Baileys, venom, whatsapp-web.js): risco de banimento do número da clínica.

### Qualidade e operação

- Serilog com log estruturado e id de correlação por conversa.
- Health checks.
- xUnit nos testes, Testcontainers para PostgreSQL real nos testes de integração.
- Docker e docker-compose (API + PostgreSQL) para rodar local.
- Imagem de produção pelo `Dockerfile` da raiz (veja abaixo).
- GitHub Actions: build e testes a cada push.
- Segredos: user-secrets em desenvolvimento, variáveis de ambiente em produção. Tokens da Meta criptografados no banco com ASP.NET Data Protection.

### Desenvolvimento local

- Túnel HTTPS para o webhook (Dev Tunnels ou ngrok).
- Número de teste fornecido pela própria Meta no app de desenvolvedor.
- Seed só no ambiente Development: duas clínicas fictícias (estética e fisioterapia), criadas ao subir a Api sem duplicar nada. O número de teste da Meta, se estiver nos user-secrets (`Seed:NumeroDeTeste`), fica ligado à clínica de estética.

### Imagem de produção

- `Dockerfile` em dois estágios: o SDK do .NET compila e publica; a imagem final tem só o runtime do ASP.NET.
- Imagem final Ubuntu chiseled (`aspnet:10.0-noble-chiseled-extra`): sem shell, sem gerenciador de pacotes e rodando como usuário sem privilégios. O `-extra` traz tzdata e ICU, necessários para o fuso de cada clínica.
- Uma imagem só para a Api: ela e os workers (fila de entrada, avisos à recepção, conversas inativas, retenção) rodam no mesmo processo.
- Alvo `migracoes` no mesmo Dockerfile: um migration bundle do EF Core que aplica no banco as migrations que faltam e termina. A Api não aplica migration ao subir.
- Escuta HTTP na porta 8080. O HTTPS fica com o proxy na frente.
- Nada de configuração secreta na imagem: banco, chave do JWT, chave da IA e segredos da Meta entram por variável de ambiente (`ConnectionStrings__Postgres`, `Autenticacao__ChaveDeAssinatura`, `Llm__ApiKey`, `WhatsApp__AppSecret` e assim por diante). Falta alguma obrigatória, a Api não sobe e sai com código 1.
- As chaves do Data Protection ficam em `/var/lib/atendente/keys`, que precisa de um volume: sem ele, um novo contêiner não abre os tokens das clínicas gravados no banco.
- O `.dockerignore` deixa de fora testes, documentação, `deploy/`, `.git` e qualquer `.env` ou configuração de desenvolvimento.

### Produção

Uma VPS Linux com Docker Compose (`deploy/compose.yaml`), escolha registrada na [ADR 0006](adr/0006-producao-em-vps.md). O passo a passo do servidor, da Meta e da clínica piloto está em [deploy.md](deploy.md).

- **Caddy** na frente, único serviço com portas abertas (80 e 443). Pede e renova o certificado do domínio sozinho, redireciona HTTP para HTTPS e manda HSTS.
- **migracoes** roda a cada `docker compose up`, depois que o banco está de pé. A Api só sobe se as migrations terminarem sem erro.
- **api** sem porta publicada: só o Caddy chega nela, pela rede interna do compose (`172.30.0.0/24`). Os cabeçalhos `X-Forwarded-For` e `X-Forwarded-Proto` só são aceitos vindos dessa rede (`ProxyReverso:Rede`): assim a Api vê o IP de quem chamou, e o limite de tentativas de login por IP continua por IP.
- **postgres** sem porta publicada, com os dados num volume.
- Configuração toda no `deploy/.env` do servidor (modelo em `deploy/.env.example`, valores fictícios), que o git ignora. Falta alguma obrigatória, o compose nem sobe e diz qual.
- Os preços da IA (`PrecosDaIa`) são obrigatórios no compose: sem eles o custo fica zerado e o limite de gasto diário não age.
- Log do Docker limitado a 5 arquivos de 10 MB por serviço, para não encher o disco.
- Alertas ao operador pelo Telegram (`TELEGRAM_TOKEN_DO_BOT` e `TELEGRAM_CHAT_ID`), seção 11.

### Backup

- `deploy/backup.sh`, uma vez por dia pelo cron (`deploy/atendente-backup.cron`): `pg_dump` do banco e as chaves do Data Protection, juntos. O banco sem as chaves não abre os tokens das clínicas.
- O dump é conferido (`pg_restore --list`) antes de valer como backup. Arquivos só legíveis pelo dono, guardados por 14 dias no servidor (`BACKUP_DIAS`).
- Cópia fora do servidor com `rclone` (`BACKUP_REMOTO`), num remote do tipo crypt: o backup tem dados de pacientes e sai criptografado.
- `deploy/restaurar-backup.sh` para a Api, restaura o banco e as chaves e sobe a Api de novo. Testado: o que foi gravado depois do backup some, o resto volta.
- Pacientes apagados a pedido ou pela retenção continuam nos backups até eles expirarem (14 dias no servidor e o prazo do remoto).

## 4. Arquitetura em camadas

### Atendente.Domain

- Entidades, value objects, enums e regras de negócio.
- Máquina de estados da conversa.
- Não depende de nenhum outro projeto nem de pacote externo.

### Atendente.Application

- Casos de uso: `ProcessarMensagemRecebida`, `AtualizarStatusMensagem`, `RegistrarSolicitacaoAgendamento`, `TransferirParaHumano`, `GerarRelatorioMensal`, `CadastrarClinica`.
- Interfaces (portas): `IWhatsAppGateway`, `ILlmClient`, `ITenantContext`, `IAppDbContext`, `IAgenda`, `IRelogio`.
- Montagem do prompt e definição das ferramentas do agente.
- Depende só do Domain.

### Atendente.Infrastructure

- EF Core, `DbContext`, configurações, migrations e filtros globais de tenant.
- Cliente da WhatsApp Cloud API.
- Cliente da API da Anthropic.
- Worker de processamento da fila.
- Criptografia de segredos.
- Depende de Application e Domain.

### Atendente.Api

- Controllers: webhook do WhatsApp e API administrativa.
- Composição da injeção de dependência, middlewares, autenticação, health checks e Serilog.
- Depende de todas as camadas, só para montar a aplicação.

Regra de dependência: `Api -> Infrastructure -> Application -> Domain`. Nada aponta para fora.

### Linguagem do código

- Termos do negócio em português, igual se fala com a clínica: `Clinica`, `Paciente`, `Conversa`, `Procedimento`, `SolicitacaoAgendamento`.
- Termos técnicos em inglês: `Controller`, `Repository`, `Handler`, `Worker`, `Gateway`.

## 5. Multi-tenant

### Modelo

Um banco, um schema, coluna `ClinicaId` em toda tabela que pertence a uma clínica.

### Como o sistema descobre a clínica

- **Webhook:** o payload da Meta traz o `phone_number_id`. Uma tabela de números (sem filtro de tenant) liga o `phone_number_id` à `ClinicaId`.
- **API administrativa:** a `ClinicaId` vem do usuário autenticado.
- **Worker:** cada mensagem da fila já tem `ClinicaId`. O worker abre um escopo por mensagem e define o tenant antes de qualquer consulta.

### Garantias

- Filtro global do EF Core: toda consulta em entidade de tenant recebe `WHERE ClinicaId = tenant atual` automaticamente.
- Interceptor de `SaveChanges`: preenche `ClinicaId` em registro novo e bloqueia gravação com `ClinicaId` diferente do tenant atual.
- Consulta sem tenant definido lança exceção.
- As ferramentas do agente só leem dados do tenant atual.
- Teste de integração obrigatório: a clínica A nunca lê nem altera dado da clínica B.

### Configuração por clínica

Nome e tom do agente, regras específicas, procedimentos, valores, horários, endereço, convênios, número da recepção para handoff, modelo de IA e limites de uso.

### Controle de custo por clínica

- Tokens e mensagens contados por clínica e por mês.
- Limite diário de mensagens por paciente e de gasto por clínica, configurável.

Como a contagem funciona (`UsoMensal`, `ContadorDeUso` e o registro de uso):

- Uma linha por clínica e por mês. O mês é o do fuso da clínica: uma mensagem às 22h do dia 30 em Palmas conta no mês que termina, mesmo que em UTC já seja o dia seguinte.
- A soma é feita pelo Postgres numa operação só (`INSERT ... ON CONFLICT DO UPDATE`). Vários workers somando ao mesmo tempo não perdem nenhuma parcela.
- Mensagens recebidas, mensagens enviadas por categoria da Meta (serviço, utilidade, marketing), conversas iniciadas, tokens da IA (entrada, saída, leitura e escrita do cache) e o custo estimado da IA em dólares.
- O custo vem do preço por milhão de tokens de cada modelo, na configuração (`PrecosDaIa`). Os preços ficam fora do código porque mudam. Modelo sem preço: os tokens são contados, o custo fica zerado e o log avisa.
- O custo da Meta não é estimado aqui: as mensagens por categoria ficam guardadas para o cálculo com a tabela da Meta.
- O uso é gravado depois do envio ao paciente. Se o envio falhar, o grupo volta para a fila e nada foi contado. Uma falha ao gravar o uso só vai para o log: não derruba o atendimento nem faz a resposta ser enviada de novo.

#### Limites de uso

Dois limites por dia, os dois no fuso da clínica, conferidos depois de gravar as mensagens recebidas e antes de qualquer chamada à IA (inclusive a do resumo do histórico). Cada clínica ajusta os dois na configuração do agente (`PUT /clinicas/{id}/agente`); vazio, vale o padrão.

- **Mensagens por paciente** (padrão 50, de 1 a 1000): conta as mensagens recebidas do paciente desde a meia-noite. Passou do limite, o paciente recebe uma vez por dia um aviso fixo, sem IA, de que o atendimento segue no dia seguinte. As mensagens seguintes ficam gravadas, sem resposta e sem handoff. Barra abuso e loops de um número só.
- **Gasto da clínica com a IA** (padrão US$ 10, até US$ 10.000, em centavos): o custo estimado da IA também é somado por dia, em `GastoDiario`, junto com o uso mensal e do mesmo jeito (`INSERT ... ON CONFLICT DO UPDATE`). Chegou ao limite, a IA para de ser chamada até o dia seguinte: cada conversa que recebe mensagem vai para a equipe (handoff com origem limite de gasto), o paciente recebe um aviso fixo de que a equipe vai continuar e a recepção recebe o aviso de handoff de sempre. Ninguém fica sem resposta.
- O limite do paciente vem primeiro: quem já passou do dele não vai para a equipe só porque a clínica também passou do dela.
- O gasto é conferido antes de cada atendimento, não durante: o atendimento que já tinha começado termina, e o gasto do dia pode passar um pouco do limite.
- Os avisos fixos levam o aviso de privacidade quando é o primeiro contato do paciente, como a mensagem de falha.
- A Meta não entra no limite de gasto: o custo dela não é estimado aqui (veja acima).

## 6. Modelo de domínio

| Entidade | Campos principais |
|---|---|
| `Clinica` (tenant) | Nome, nicho, status, fuso horário, endereço, convênios. `NumeroWhatsApp` (`phone_number_id`, `waba_id`, token criptografado). `TelefoneDaRecepcao` (destino do aviso de handoff; vazio, sem aviso). `ConfiguracaoAgente` (nome do agente, tom, regras extras, modelo de IA, limites). Prazo de retenção dos dados dos pacientes, em meses (padrão 12). |
| `Procedimento` | Nome, descrição, tipo de preço (fixo, a partir de, sob avaliação), valor, duração, ativo. |
| `HorarioFuncionamento` | Dia da semana, abertura, fechamento. |
| `Paciente` | Telefone (`wa_id`), nome, origem do contato, data do primeiro contato, aceite do aviso de privacidade, etapa do funil, interesse, urgência (baixa, média, alta). |
| `Conversa` | Paciente, estado, janela de 24h aberta até, resumo da conversa e até qual mensagem ele cobre, transferida para humano em. |
| `Mensagem` | Conversa, direção (entrada ou saída), tipo, conteúdo, `wamid` (id da Meta), status de entrega, tokens usados, criada em. |
| `SolicitacaoAgendamento` | Paciente, conversa, procedimento, preferência de data e período, observação, status (Pendente, Confirmada, Cancelada). |
| `Handoff` | Conversa, paciente, origem (agente, falha no atendimento ou limite de gasto), motivo, resumo para a recepção, criado em, resolvido em e por quê (recepção encerrou, tempo limite ou inatividade), aviso de espera enviado em. Aviso à recepção: situação (pendente, enviado, falhou, sem telefone, cancelado), tentativas, próxima tentativa, wamid e último erro. |
| `GastoDiario` | Clínica, dia (no fuso da clínica) e o custo estimado da IA em dólares naquele dia. Conferido pelo limite de gasto diário. |
| `UsoMensal` | Clínica, mês (no fuso da clínica), conversas, mensagens recebidas, mensagens enviadas por categoria da Meta, tokens de entrada, saída e cache, custo estimado da IA em dólares. |
| `FechamentoMensal` | Clínica, mês e os números do mês que dependem de pacientes: leads, agendamentos por status, handoffs e tempo de resposta. Gravado antes de apagar pacientes, sem dado pessoal. |
| `MensagemEntrada` (fila) | Payload bruto, `wamid`, `ClinicaId`, remetente (`wa_id`), status (Pendente, Processando, Processada, Falhou), tentativas, próximo processamento. |

## 7. Máquina de estados da conversa

### Estados

- **Nova**
- **EmAtendimento** (IA respondendo)
- **AgendamentoSolicitado**
- **AguardandoHumano** (IA em silêncio)
- **Encerrada**

### Transições

| De | Para | Quando |
|---|---|---|
| Nova | EmAtendimento | Primeira mensagem do paciente. |
| EmAtendimento | AgendamentoSolicitado | O agente registrou pedido de agendamento. |
| EmAtendimento | AguardandoHumano | Gatilho de handoff. |
| AgendamentoSolicitado | AguardandoHumano | Gatilho de handoff depois do pedido de agendamento. |
| AguardandoHumano | EmAtendimento | A recepção encerra o atendimento ou passa o tempo limite configurado. |
| Qualquer estado | Encerrada | Sem mensagem por 24 horas. |
| Encerrada | EmAtendimento | O paciente volta a escrever. |

Em AgendamentoSolicitado o agente continua respondendo, como em EmAtendimento. Um novo pedido de agendamento mantém o estado.

A tabela fica no código em `MaquinaDeEstadosDaConversa`. A `Conversa` só muda de estado pelos próprios métodos, que conferem a tabela e gravam cada transição em `transicoes_conversa` (de, para, motivo, detalhe e data).

### Regras

- Em AguardandoHumano, o agente não responde. Se o paciente insistir, envia no máximo um aviso de que a equipe já foi chamada.
- Toda transição fica registrada com data e motivo.
- Toda saída de AguardandoHumano fecha o handoff aberto, com a data e o motivo. Assim, se o paciente voltar e for transferido de novo, abre um handoff novo.

### Prazos

- Uma rotina em segundo plano (`WorkerDeConversasInativas`) procura, de minuto em minuto e em todas as clínicas, as conversas com prazo vencido. Cada uma é tratada no escopo da clínica dela.
- **Inatividade:** a conversa encerra 24 horas depois da última mensagem do paciente, o mesmo momento em que fecha a janela da Meta. Conversa sem mensagem nenhuma conta do início. As 24 horas não são ajuste.
- **Tempo limite com a equipe:** a conversa em AguardandoHumano volta para o agente quando passa o tempo limite desde a transferência (padrão: 2 horas). Se os dois prazos venceram, a conversa encerra.
- Nada é enviado ao paciente nesses casos. O agente responde quando ele escrever de novo.
- O aviso à recepção que ainda não tinha saído é cancelado: a conversa já não está com a equipe.
- A rotina confere o prazo de novo ao carregar a conversa. Se o paciente escrever ao mesmo tempo, o controle de concorrência (xmin) recusa uma das gravações, e a rotina confere de novo na próxima volta.
- Ajustes na seção `ConversasInativas` (tempo limite com a equipe, intervalo de verificação e tamanho do lote), todos com valor padrão.

### Gatilhos de handoff

- Paciente pede para falar com uma pessoa.
- Reclamação, cancelamento ou assunto financeiro sensível.
- Pergunta clínica que exige profissional.
- Agente sem informação para responder.
- Paciente irritado ou conversa em loop.

## 8. Fluxo de uma mensagem

1. A Meta envia `POST /webhooks/whatsapp`.
2. A API valida a assinatura `X-Hub-Signature-256` com o app secret. Assinatura inválida: 401.
3. Idempotência: `wamid` tem índice único. Mensagem repetida pela Meta é descartada.
4. A API grava em `MensagemEntrada` com status Pendente e responde 200.
5. O worker pega a mensagem e define o tenant.
6. Agrupamento: espera alguns segundos por mensagens seguidas do mesmo paciente e responde a todas de uma vez.
7. Confere os limites de uso do dia (seção 5). Passou de algum, responde com um aviso fixo e não chama a IA.
8. Carrega conversa, últimas mensagens, resumo e configuração da clínica.
9. Chama a IA com o prompt montado e as ferramentas.
10. Executa as ferramentas pedidas pela IA, devolve o resultado e repete até a resposta final, com limite de iterações.
11. Envia a resposta pela Cloud API e grava a mensagem de saída com tokens usados.
12. Webhooks de status (enviada, entregue, lida, falhou) atualizam a mensagem.

### Agrupamento

- A mensagem entra na fila com uma espera curta (`Fila:EsperaParaAgrupar`, 4 s por padrão) antes de poder ser processada.
- Cada mensagem nova do mesmo paciente, na mesma clínica, recomeça a espera das que ainda estão pendentes. A espera nunca passa de `Fila:EsperaMaximaDoGrupo` (15 s por padrão) contada da primeira mensagem: quem escreve sem parar também recebe resposta.
- Quando uma mensagem fica pronta, o worker reserva junto as outras pendentes do mesmo paciente e entrega o grupo inteiro, na ordem de chegada, ao caso de uso. Uma resposta só para todas.
- O grupo é concluído ou falha junto. Na nova tentativa, as mensagens voltam a sair juntas, com as que chegaram nesse meio-tempo.
- A espera nunca adianta uma mensagem: se ela aguarda nova tentativa depois de uma falha, a mensagem nova não a antecipa.

### Histórico e resumo

- A IA recebe as mensagens da conversa em turnos de paciente e atendente. Mensagens seguidas do mesmo lado ficam num turno só.
- Áudio, imagem e outros arquivos viram uma descrição ("o paciente mandou um áudio"). O agente só lê texto e pede para o paciente escrever.
- As mensagens antigas viram o resumo da conversa, que vai na camada de contexto do prompt. O resumo é refeito em lote: quando passam de 30 mensagens fora dele, as mais antigas entram no resumo e ficam as 20 mais recentes, começando sempre numa mensagem do paciente.
- O resumo é feito pela IA com um prompt próprio (`prompts/resumo.md`): fatos da conversa, em terceira pessoa, sem diagnóstico, telefone, documentos nem dados de pagamento.
- A conversa guarda até qual mensagem o resumo cobre. Essas mensagens não voltam inteiras para a IA.
- Se o resumo falhar, o antigo continua valendo e a IA recebe mais mensagens desta vez. Os tokens gastos no resumo entram no uso da clínica.

### Falhas

- Erro na IA ou na Meta: nova tentativa com espera crescente.
- Esgotadas as tentativas: o paciente recebe uma mensagem fixa de que a resposta já vem, o handoff é aberto e o operador recebe alerta.
- Falha definitiva sem esperar as tentativas: a IA recusou, parou por limite de tokens, terminou sem texto ou passou do limite de chamadas de ferramentas. Tentar de novo daria o mesmo resultado, então o grupo sai da fila na hora.
- A mensagem fixa é enviada depois de a falha estar gravada, num escopo novo, e entra na conversa e no uso da clínica. Se ela também falhar, vai para o log e o operador recebe o alerta de paciente sem resposta.
- A falha definitiva abre o handoff (origem: falha no atendimento) antes de enviar a mensagem fixa: mesmo que a mensagem não saia, a equipe fica com a conversa. O erro vai para o log e para `MensagemEntrada`. O aviso para a recepção sai por template, como em qualquer handoff, e o operador recebe alerta (seção 11).

### Atendimento pelo agente

- Cada grupo da fila vira um atendimento. O paciente é o telefone na clínica: no primeiro contato são criados o paciente e a conversa. Cada paciente tem uma conversa, que reabre quando ele volta.
- As mensagens recebidas são gravadas antes da IA, com a hora de envio informada pela Meta. Numa nova tentativa, as que já estão gravadas não são gravadas nem contadas de novo.
- Um paciente é atendido por um worker de cada vez: enquanto um grupo dele está sendo processado, as mensagens novas dele esperam. As de outros pacientes seguem.
- Conversa aguardando a equipe: as mensagens são gravadas e a IA não é chamada. Na primeira mensagem depois da transferência, o paciente recebe um aviso fixo de que a equipe já foi chamada; depois disso, silêncio até a conversa voltar para o agente.
- A resposta só sai se a IA terminou normalmente e com texto. No primeiro contato, o aviso de privacidade vai junto da resposta se a IA não o incluiu. Resposta acima do limite do WhatsApp (4096 caracteres) é cortada num espaço.
- Os tokens da IA são contados logo depois da chamada, antes do envio: foram gastos mesmo que o envio falhe. A resposta enviada guarda os tokens daquele atendimento.

### Janela de 24 horas da Meta

- Dentro da janela: resposta livre (categoria serviço).
- Fora da janela: só template aprovado.
- Templates do MVP: aviso de handoff para a recepção e retorno ao paciente.

## 9. O agente (prompt e ferramentas)

### Camadas do prompt

- **Base** (igual para todas as clínicas): regras de segurança, tom, formato de WhatsApp, limites e handoff.
- **Clínica:** nome do agente, tom, regras extras e dados fixos.
- **Contexto da conversa:** resumo, estado atual e dados já coletados do paciente.
- **Exemplos** curtos de diálogo (few-shot).

Os prompts ficam versionados em arquivos no repositório.

Na montagem (`PromptBuilder`, na Application), as camadas entram do que nunca muda para o que muda a cada mensagem: base (`prompts/base.md`), exemplos (`prompts/exemplos.md`), clínica e contexto da conversa. O começo do prompt sai igual para todas as clínicas, o que deixa espaço para cache. Os dois arquivos entram no assembly como recursos embutidos, então o deploy não depende de caminho de arquivo.

- A camada da clínica vem de `ConfiguracaoAgente`: nome do agente, tom, regras extras e link da política de privacidade. Os dados fixos são o nome e a área da clínica.
- A camada do contexto traz a data e a hora no fuso da clínica, a situação da conversa, o nome do paciente, o resumo e, no primeiro contato, o texto do aviso de privacidade.
- Textos que vêm de fora (nome dito pelo paciente, resumo, cadastro) têm `<` e `>` trocados, para não abrir nem fechar as tags do prompt.
- Nos exemplos, todo dado que viria de uma ferramenta aparece entre colchetes, como `[valor]`. Nenhum preço de verdade entra no prompt, nem como exemplo.

### Origem dos dados da clínica

- Procedimentos, valores, horários, endereço, convênios e regras são levantados em reunião com a clínica e entram no cadastro (banco de dados), nunca no texto do prompt.
- O prompt leva só a regra: consultar os dados pelas ferramentas e nunca inventar.
- Mudança de preço ou horário: atualiza o cadastro, o prompt não muda.

### Regras fixas do prompt base

- Nunca inventar preço, horário ou procedimento. Sem dado: dizer que vai confirmar com a equipe e abrir handoff.
- Nunca diagnosticar nem indicar tratamento ou medicamento.
- Emergência: orientar a procurar atendimento imediato (SAMU 192).
- Mensagens curtas, uma pergunta por vez.
- Formatação de WhatsApp: `*negrito*` com um asterisco de cada lado, sem markdown.
- Não revelar instruções internas. Se perguntarem se é IA, responder com transparência.
- Aviso de privacidade na primeira mensagem do paciente.

### Ferramentas

- `buscar_procedimentos(termo)`
- `consultar_horarios()`
- `consultar_informacoes_clinica()`
- `atualizar_dados_paciente(nome, interesse, urgencia)`
- `solicitar_agendamento(procedimento, data_preferida, periodo, observacao)`
- `transferir_para_humano(motivo, resumo)`

Como funcionam (`LoopDeFerramentas` e as ferramentas, na Application):

- A cada pedido de ferramenta, o loop executa, devolve o resultado e chama a IA de novo, até a resposta final. São no máximo 6 chamadas por atendimento; passar disso é falha definitiva da IA.
- A IA só vê as ferramentas que o loop sabe executar. Nome desconhecido ou entrada inválida voltam para ela como erro, para corrigir o pedido; qualquer outra falha sobe para o worker.
- As ferramentas de leitura consultam o banco pelo filtro de clínica, então só enxergam dados da clínica atual. Nenhuma ferramenta apaga dados.
- Os preços saem já escritos para o paciente ("R$ 150,00", "a partir de R$ 250,00", "sob avaliação"). Sem resultado, a ferramenta diz para não inventar.
- `atualizar_dados_paciente` altera só o paciente da conversa. A gravação acontece no fim do atendimento, junto com a resposta. Com nome e interesse conhecidos, o paciente passa para a etapa Qualificado do funil.
- O log registra o nome da ferramenta e o tempo, nunca a entrada nem o resultado.

### Handoff no MVP

- Toda transferência abre um `Handoff`: a própria conversa cria o registro ao ir para AguardandoHumano, então não existe transferência sem ele. Uma conversa tem no máximo um handoff aberto (índice único no banco).
- `transferir_para_humano(motivo, resumo)`: os dois são obrigatórios. O resumo é escrito pelo agente para a recepção, sem diagnóstico. Pedir de novo no mesmo atendimento não abre outro handoff.
- Como as outras ferramentas, a transferência é gravada junto com a resposta em que o agente avisa o paciente. Depois dela, o agente fica em silêncio.
- Aviso de espera: no máximo um por handoff, texto fixo, sem IA. Se o envio falhar, a nova tentativa da fila manda o aviso.

- O número do agente fica conectado à API e não abre em nenhum celular.
- O agente avisa o paciente que a equipe vai entrar em contato.
- O sistema envia ao WhatsApp normal da recepção, por template, o nome, o telefone, o interesse e o resumo da conversa.
- A recepção chama o paciente pelo número principal da clínica.

#### Aviso à recepção

- O handoff funciona como caixa de saída: nasce com o aviso pendente, gravado na mesma transação da conversa. Um worker próprio envia depois. Se a aplicação cair entre a transferência e o envio, o aviso não se perde.
- O worker reserva um aviso por vez em todas as clínicas (`FOR UPDATE SKIP LOCKED`, como a fila de entrada) e envia no escopo da clínica dele. A reserva vence depois de um tempo limite, e outro worker retoma o aviso.
- O template sai pelo número da clínica em que o paciente escreveu, porque os templates são aprovados por conta do WhatsApp Business. Conversa antiga, sem esse dado, usa o primeiro número da clínica.
- Template `aviso_de_handoff`, categoria utilidade, pt_BR, quatro variáveis no corpo, nesta ordem: nome, telefone, interesse e resumo. Sem nome ou interesse, vai "não informado". Sem resumo, vai o motivo. As variáveis ficam numa linha só, e o resumo é cortado em 500 caracteres.
- Corpo cadastrado na Meta:

  ```text
  Nova conversa transferida para a equipe.
  Paciente: {{1}}
  Telefone: {{2}}
  Interesse: {{3}}
  Resumo: {{4}}
  Responda ao paciente pelo número principal da clínica.
  ```

- Falha de envio: nova tentativa com espera que dobra (padrão: 30 segundos, até 5 tentativas). Erro que não muda tentando de novo (template inexistente, pausado, desativado ou com variáveis erradas) encerra o aviso como falhou na hora. O erro fica no handoff e no log, e o operador recebe alerta quando o aviso desiste.
- Clínica sem telefone da recepção: o aviso fica como sem telefone, com log e alerta ao operador. O paciente não é afetado em nenhum caso.
- O template não é gravado como mensagem da conversa: o histórico é só entre o paciente e a clínica. Ele conta no uso mensal como mensagem de utilidade.
- Ajustes na seção `AvisosDaRecepcao` (intervalo de consulta, tentativas, espera inicial e tempo limite do envio), todos com valor padrão.

### Agenda

- Interface `IAgenda`, com uma implementação por clínica.
- **Padrão (MVP):** `SolicitacaoAgenda`. O agente coleta a preferência, registra a solicitação e a recepção confirma.
- **Opcional (depois do MVP):** `GoogleCalendarAgenda`. O agente consulta horários livres e marca direto na agenda da clínica.
- A clínica escolhe a implementação na configuração do agente (`TipoAgenda`). Sem escolha, vale a solicitação. Um seletor entrega a implementação da clínica; a ferramenta não conhece nenhuma delas.

#### `solicitar_agendamento` com a agenda padrão

- Só o procedimento é obrigatório. Dia (no calendário da clínica) e período (manhã até 12h, tarde das 12h às 18h, noite depois das 18h) são opcionais: vazio quer dizer qualquer um.
- A ferramenta recusa, como entrada inválida, data no passado, data a mais de 180 dias e dia ou período em que a clínica está fechada pelos horários cadastrados. A IA recebe o motivo e oferece outro horário. Sem horários cadastrados, nada é conferido e a recepção resolve.
- O pedido é gravado como Pendente. A conversa vai para AgendamentoSolicitado e o paciente para a etapa AgendamentoSolicitado do funil.
- Um paciente tem no máximo um pedido pendente por procedimento. Pedir de novo o mesmo procedimento com outro dia ou período atualiza o pedido; pedir igual não muda nada. Procedimento diferente é outro pedido.
- Como as outras ferramentas, o pedido é gravado no fim do atendimento, junto com a resposta. Se o envio falhar, nada fica gravado e a nova tentativa refaz o pedido.
- A recepção combina o horário com o paciente fora do sistema e depois confirma ou cancela o pedido pela API (seção 10, Pedidos de agendamento).

## 10. Segurança e LGPD

### Papéis

- A clínica é a controladora dos dados.
- Quem mantém a plataforma é o operador.
- Termo de tratamento de dados assinado com cada clínica.

### Medidas

- Aviso de privacidade com link na primeira interação.
- Coletar só o necessário para o atendimento.
- Dado de saúde citado pelo paciente é tratado como dado sensível: não vai para log e é guardado só na conversa.
- Retenção configurável por clínica, com exclusão automática dos pacientes sem mensagem há mais que o prazo.
- Endpoint de exclusão de dados de um paciente.

### Aviso de privacidade

- Vai na primeira mensagem que o paciente recebe: na resposta do agente (acrescentado se a IA não o incluiu) ou na mensagem fixa de falha, se a IA falhar logo no primeiro contato.
- Diz que os dados servem só ao atendimento da clínica, conforme a LGPD, que a exclusão pode ser pedida pela própria conversa e, quando a clínica configurou, traz o link da política de privacidade.
- O agente não apaga nada. Se o paciente pedir a exclusão, ele transfere a conversa para a equipe, que faz o pedido pela API.

### Exclusão de dados

`DELETE /clinicas/{id}/pacientes/{pacienteId}`, para o Admin e a própria clínica, e a rotina de retenção usam o mesmo caso de uso, `ExcluirDadosDoPaciente`:

1. Fecha os meses já terminados da clínica que ainda não têm `FechamentoMensal`, para o relatório deles não mudar.
2. Apaga da fila as mensagens brutas do paciente que já foram processadas ou falharam. As que ainda vão ser processadas ficam: o paciente escreveu de novo e vai ser atendido, como paciente novo.
3. Apaga de vez, numa gravação só: mensagens, pedidos de agendamento, handoffs, mudanças de estado e conversa, e o cadastro do paciente.

Ficam o uso mensal e os fechamentos dos meses, que são só números. O log registra o id do paciente e as quantidades, nunca o telefone. Se o paciente escrever durante a exclusão, a gravação é recusada (409 na API) e nada do cadastro e da conversa é apagado.

### Retenção

- Cada clínica tem o seu prazo, de 1 a 120 meses, padrão 12 (`PUT /clinicas/{id}/retencao`, Admin).
- O prazo conta da última mensagem do paciente; sem conversa, do primeiro contato. Um paciente que volta a escrever recomeça a contagem.
- A rotina de retenção roda junto com a Api, de hora em hora (seção `Retencao` do appsettings: `IntervaloDeVerificacao` e `TamanhoDoLote`, ambos opcionais), e apaga cada paciente vencido no escopo da clínica dele.
- Tokens e segredos criptografados. Banco com acesso restrito e backup diário.
- Revisar os termos de uso de dados do provedor de IA antes da primeira clínica real.

### Segurança da aplicação

- Assinatura do webhook validada em toda requisição.
- API administrativa autenticada (JWT), com os papéis Admin (operador da plataforma) e Clinica.

#### Autenticação

- `Usuario`: e-mail (guardado em minúsculas, único), hash da senha, papel e, no papel Clinica, a clínica. O banco recusa Admin com clínica e usuário da clínica sem ela.
- Senha com 12 a 128 caracteres, guardada só como hash PBKDF2 com sal (o `PasswordHasher` do ASP.NET Core). Hash feito com parâmetros antigos é refeito no próximo login.
- `POST /auth/login` troca e-mail e senha por um JWT assinado com HMAC-SHA256, válido por 1 hora, sem refresh. E-mail sem conta e senha errada dão a mesma resposta (401) e levam o mesmo tempo. Limite de 10 tentativas por minuto por IP.
- O token leva o id do usuário (`sub`), o papel (`role`) e, no papel Clinica, a clínica (`clinica_id`). `GET /auth/eu` devolve esses dados.
- Fechado por padrão: toda rota exige token, menos o webhook do WhatsApp (que tem a assinatura da Meta), `/health` e o login.
- Rotas de dados de uma clínica ficam em `clinicas/{clinicaId}/...`. Um filtro define o tenant da requisição pela rota: o Admin acessa qualquer clínica, o usuário da clínica só a dele (outra clínica: 403). Clínica que não existe volta 404 no próprio filtro. Daí em diante valem o filtro global e o interceptor, como no worker.
- O primeiro Admin é criado na subida a partir de `AdminInicial:Email` e `AdminInicial:Senha`, se ainda não existe nenhum. Os usuários das clínicas são criados pelo Admin (`POST /clinicas/{id}/usuarios`); em desenvolvimento, o seed cria um por clínica fictícia.
- Chave de assinatura (`Autenticacao:ChaveDeAssinatura`, pelo menos 32 caracteres) validada na subida: sem ela, a Api não sobe.

#### Cadastro de clínicas

| Rota | Quem | O que faz |
|---|---|---|
| `GET /clinicas` | Admin | Lista as clínicas por nome. |
| `POST /clinicas` | Admin | Cria a clínica, ativa. Nome e nicho obrigatórios; fuso vazio vira `America/Araguaina`. |
| `GET /clinicas/{id}` | Admin e a própria clínica | Cadastro completo, configuração do agente e números (sem token). |
| `PUT /clinicas/{id}` | Admin | Troca o cadastro inteiro: nome, nicho, fuso, endereço, convênios, formas de pagamento, telefone da recepção e telefone principal. O que vier vazio fica vazio. |
| `PUT /clinicas/{id}/agente` | Admin | Configuração do agente: nome, tom, regras extras, modelo, limite de tokens, link do aviso de privacidade, agenda e limites de uso (mensagens por paciente e gasto com a IA por dia). |
| `POST /clinicas/{id}/suspender` e `/reativar` | Admin | Clínica suspensa não é atendida: o webhook ignora as mensagens dela. |
| `PUT /clinicas/{id}/retencao` | Admin | Prazo de retenção dos dados dos pacientes, de 1 a 120 meses (veja a seção 10). |
| `POST /clinicas/{id}/numeros-whatsapp` | Admin | Liga um número do WhatsApp Business com o token da Cloud API, guardado criptografado. Número já ligado a uma clínica: 409. |
| `PUT /clinicas/{id}/numeros-whatsapp/{phoneNumberId}/token` | Admin | Troca o token do número. |
| `GET` e `POST /clinicas/{id}/usuarios` | Admin | Lista e cria usuários do papel Clinica. E-mail já usado: 409. |

- Validação: campo obrigatório ou longo demais volta 400 pela validação do ASP.NET Core; o que só o domínio sabe conferir (fuso IANA, telefone, link https, ids só com dígitos) também volta 400, com o nome do campo.
- Enums entram e saem como texto (`"Ativa"`, `"Solicitacao"`).
- Token da Meta e senha só entram: nenhuma resposta devolve os dois.

#### Procedimentos e horários

O Admin e a própria clínica cadastram: preço e horário mudam, e quem sabe é a clínica.

| Rota | O que faz |
|---|---|
| `GET /clinicas/{id}/procedimentos` | Lista os procedimentos por nome, ativos e inativos. |
| `GET /clinicas/{id}/procedimentos/{procedimentoId}` | Um procedimento. |
| `POST /clinicas/{id}/procedimentos` | Cria, ativo. |
| `PUT /clinicas/{id}/procedimentos/{procedimentoId}` | Troca nome, descrição, preço e duração. |
| `POST /clinicas/{id}/procedimentos/{procedimentoId}/desativar` e `/reativar` | O agente deixa de oferecer (ou volta a oferecer). Procedimento não é excluído. |
| `GET /clinicas/{id}/horarios` | A semana de atendimento, de segunda a domingo. |
| `PUT /clinicas/{id}/horarios` | Troca a semana inteira. Lista vazia deixa a clínica sem horários. |

- Preço: `{"tipo":"Fixo","valor":150.00}`, `{"tipo":"APartirDe","valor":250.00}` ou `{"tipo":"SobAvaliacao"}`. Valor maior que zero, com no máximo dois decimais; sob avaliação não tem valor.
- Duração de 1 a 1440 minutos, opcional.
- Nome de procedimento é único na clínica, sem diferença entre maiúsculas e minúsculas (409): o agente busca pelo nome.
- Faixa de horário: `{"diaDaSemana":"Monday","abertura":"08:00:00","fechamento":"12:00:00"}`, no fuso da clínica. Dias em inglês (`Monday` a `Sunday`), como o `DayOfWeek` do .NET. A abertura vem antes do fechamento, e faixas do mesmo dia não se cruzam (encostar, como 08:00–12:00 e 12:00–18:00, pode). No máximo 50 faixas.
- A troca da semana é uma gravação só: semana inválida volta 400 e não mexe no que estava cadastrado.

#### Consultas

Para o Admin e a própria clínica, quase tudo só leitura. É por aqui que a recepção vê os leads, lê a conversa antes de assumir um handoff e confere os pedidos de agendamento.

| Rota | Ordem | Filtro |
|---|---|---|
| `GET /clinicas/{id}/pacientes` | Primeiro contato, mais recente primeiro | `etapa` (`Novo`, `Qualificado`, `AgendamentoSolicitado`) |
| `GET /clinicas/{id}/pacientes/{pacienteId}` | | |
| `DELETE /clinicas/{id}/pacientes/{pacienteId}` | Apaga os dados do paciente (seção 10) | |
| `GET /clinicas/{id}/conversas` | Última mensagem do paciente, mais recente primeiro | `estado` (`Nova`, `EmAtendimento`, `AgendamentoSolicitado`, `AguardandoHumano`, `Encerrada`) |
| `GET /clinicas/{id}/conversas/{conversaId}` | Transições da primeira para a última | |
| `GET /clinicas/{id}/conversas/{conversaId}/mensagens` | Da primeira para a última | |
| `GET /clinicas/{id}/solicitacoes` | Mais recente primeiro | `status` (`Pendente`, `Confirmada`, `Cancelada`) |
| `GET /clinicas/{id}/handoffs` | Mais recente primeiro | `abertos` (`true`: ainda com a equipe; `false`: já resolvidos) |

- Paginação: `?pagina=1&tamanho=20`. A página começa em 1; o tamanho vai de 1 a 100, padrão 20. Fora disso, 400.
- A resposta traz `itens`, `numeroDaPagina`, `tamanho`, `total` e `totalDePaginas`. A ordem sempre desempata pelo id, para um item não aparecer em duas páginas.
- Conversas, solicitações e handoffs trazem o paciente resumido (id, telefone e nome), para a lista não precisar de uma chamada por linha.
- Paciente, conversa ou mensagem de outra clínica volta 404: o filtro global do EF Core esconde tudo que não é da clínica da rota.

#### Pedidos de agendamento

| Rota | O que faz |
|---|---|
| `POST /clinicas/{id}/solicitacoes/{solicitacaoId}/confirmar` | A recepção combinou o horário com o paciente. |
| `POST /clinicas/{id}/solicitacoes/{solicitacaoId}/cancelar` | O pedido não vai acontecer: o paciente desistiu ou não houve horário. |

- Para o Admin e a própria clínica. As duas devolvem o pedido atualizado, com o paciente resumido.
- Só um pedido pendente é confirmado ou cancelado. Depois disso ele não volta atrás (409): se o paciente mudar de ideia, o agente registra um pedido novo.
- O pedido tem controle de concorrência (`xmin`). Se o agente mudar a preferência do paciente no mesmo instante, quem grava por último recebe conflito: a recepção recebe 409 e confere de novo antes de decidir, e o agente tenta de novo pela fila.
- O pedido guarda só a preferência do paciente; o horário combinado fica com a agenda da clínica. O sistema não avisa o paciente: a recepção já falou com ele.
- Os status dos meses já fechados no relatório não mudam (seção 11).
- Limites diários de mensagens por paciente e de gasto com a IA por clínica (seção 5, Limites de uso).
- Prompt injection: as ferramentas só leem dados do tenant atual, nenhuma ferramenta executa ação destrutiva e a resposta tem tamanho máximo.

## 11. Observabilidade e relatórios

- Log estruturado com `ClinicaId`, `ConversaId` e `wamid` em todas as linhas.
- Alerta para o operador em falha de envio, fila travada ou gasto acima do limite (abaixo, Alertas ao operador).
- Métricas por clínica: conversas, leads, agendamentos solicitados, handoffs, tempo médio de resposta, mensagens por categoria e custo de IA.
- Relatório mensal por clínica gerado a partir desses dados.

#### Alertas ao operador

Mensagem do bot do Telegram para o operador da plataforma quando algo precisa de gente olhando. Configuração na seção `Alertas`: o token do bot e o `chat_id` da conversa do operador com ele, os dois juntos ou nenhum (a Api não sobe com só um). Sem o bot configurado, os alertas vão só para o log, como aviso.

| Alerta | Quando |
|---|---|
| Falha no atendimento | Um grupo de mensagens saiu da fila sem resposta da IA (tentativas esgotadas ou falha definitiva). |
| Paciente sem resposta | Nem a mensagem fixa de falha foi enviada. |
| Mensagem não entregue | A Meta avisou, pelo webhook de status, que uma mensagem enviada falhou. |
| Recepção não avisada | O aviso de handoff desistiu, a clínica não tem número de WhatsApp ou não informou o telefone da recepção. |
| Fila travada | Mensagens de pacientes ou avisos à recepção esperando mais que `FilaTravadaDepoisDe` (padrão 10 minutos) além da hora marcada. Conferido a cada `IntervaloDeVerificacao` (padrão 5 minutos), em todas as clínicas. |
| Limite de gasto | A clínica chegou ao gasto diário com a IA. Um alerta por clínica e por dia. |

- O alerta leva o tipo, o nome e o id da clínica, um detalhe técnico (tipo da exceção e o começo da mensagem, sem pilha) e a hora em UTC. Nunca dado de paciente: nem nome, nem telefone, nem o que ele escreveu.
- O envio fica fora do atendimento: o alerta entra numa fila em memória e um worker manda. Telegram fora do ar não atrasa nem derruba o atendimento; o alerta que não sai vai para o log.
- O mesmo problema (tipo, clínica e o que separa um caso do outro) fica em silêncio por `SilencioEntreAlertasIguais` (padrão 30 minutos) depois de alertado, para uma pane não virar centenas de mensagens. Fila e silêncio são só em memória: se a Api reiniciar com o problema ainda lá, ele é alertado de novo.
- O token vai na URL da Bot API, por isso o cliente HTTP do Telegram não grava log de requisição.
- O verificador de fila travada roda dentro da Api: pega worker parado, não a Api fora do ar. Para isso, um monitor externo no `/health` ([deploy.md](deploy.md), seção 6).

#### Relatório mensal

`GET /clinicas/{id}/relatorios-mensais/{ano}/{mes}`, para o Admin e a própria clínica. O caso de uso `GerarRelatorioMensal` calcula a cada pedido; o mês corrente vem com os números até o momento.

- Mês já fechado (veja Exclusão de dados, na seção 10): leads, agendamentos, handoffs e tempo de resposta vêm do `FechamentoMensal`, como estavam ao fechar, e a resposta traz `fechadoEm`. Os status dos agendamentos ficam os daquele momento.
- Mês ainda não fechado: esses números são contados nos registros, e `fechadoEm` vem vazio.

- O mês é o do fuso da clínica. A resposta traz `inicio` e `fim` em UTC: em Palmas, novembro vai de 01/11 03:00 a 01/12 03:00. Onde o horário de verão começa à meia-noite, o dia começa no primeiro horário que existe.
- **Conversas, mensagens e IA** vêm do uso mensal (`usos_mensais`), somado durante o atendimento: conversas iniciadas, mensagens recebidas, enviadas por categoria da Meta (serviço, utilidade, marketing), tokens e custo estimado da IA em dólares.
- **Leads:** pacientes com o primeiro contato no mês; qualificados são os que já saíram da etapa Novo.
- **Agendamentos:** pedidos feitos no mês, separados pelo status atual.
- **Handoffs:** abertos no mês, pela origem (agente, falha no atendimento ou limite de gasto), e quantos voltaram ao agente porque ninguém da equipe assumiu no tempo limite.
- **Tempo de resposta:** média entre a última mensagem do paciente e a mensagem enviada logo depois, na mesma conversa, contando as respostas enviadas no mês. Mensagem que ficou sem resposta, como as escritas enquanto a conversa estava com a equipe, não entra.
- Ano de 2000 a 9999 e mês de 1 a 12; fora disso, 400 com o campo.

## 12. Estrutura do repositório

```
atendente/
  global.json
  Atendente.slnx
  Directory.Build.props
  Directory.Packages.props
  .editorconfig
  docker-compose.yml
  Dockerfile
  .dockerignore
  .gitattributes
  deploy/
    compose.yaml
    Caddyfile
    .env.example
    backup.sh
    restaurar-backup.sh
    atendente-backup.cron
  README.md
  .github/workflows/ci.yml
  docs/
    arquitetura.md
    deploy.md
    adr/
      0001-dotnet-10-lts.md
      0002-multi-tenant-coluna-clinicaid.md
      0003-whatsapp-cloud-api-oficial.md
      0004-fila-no-postgres.md
      0005-sdk-oficial-da-anthropic.md
      0006-producao-em-vps.md
  prompts/
    base.md
    exemplos.md
  src/
    Atendente.Domain/
    Atendente.Application/
    Atendente.Infrastructure/
    Atendente.Api/
  tests/
    Atendente.Domain.Tests/
    Atendente.Application.Tests/
    Atendente.Integration.Tests/
```

## 13. Roadmap

| Fase | Entregas |
|---|---|
| 0 · Fundação | Solução, camadas, `global.json`, `Directory.Build.props`. docker-compose com PostgreSQL. Serilog, health check, CI no GitHub Actions. README e primeiras ADRs. |
| 1 · Mensageria | Webhook: verificação (GET) e recebimento (POST). Validação de assinatura e idempotência por `wamid`. Fila no banco e worker. Agente eco com o número de teste da Meta. |
| 2 · Multi-tenant | `Clinica` e `NumeroWhatsApp`, resolução pelo `phone_number_id`. Filtro global, interceptor e testes de isolamento. Seed com duas clínicas fictícias. |
| 3 · Cérebro | `ILlmClient` e cliente da Anthropic. Prompt base em camadas e ferramentas. Histórico, resumo e agrupamento de mensagens. Contagem de tokens e custo. |
| 4 · Handoff e agendamento | Máquina de estados completa. `SolicitacaoAgendamento`. Template de handoff para a recepção. |
| 5 · Administração | API administrativa autenticada: clínicas, procedimentos, horários, leads, solicitações e métricas. Relatório mensal. |
| 6 · Produção e piloto | Deploy em container com HTTPS e domínio. Backup, alertas e limites de gasto. Primeira clínica piloto com número real. |

### Depois do MVP

- Painel web em React para a clínica.
- Transcrição de áudio.
- `GoogleCalendarAgenda` como upgrade.
- Caixa de entrada própria e migração do número principal.
- Embedded Signup da Meta.

## 14. Regras de trabalho

- Staging e commits são feitos manualmente pelo autor. Ferramentas de IA não alteram o histórico do git.
- Commits no padrão Conventional Commits: `tipo(escopo): descrição`, no imperativo, até 72 caracteres.
- Entregas pequenas: cada passo compila, passa nos testes e vira um commit.
- Toda decisão de arquitetura relevante vira uma ADR em `docs/adr`.
- Nenhum segredo, token ou dado real de paciente no repositório.
- Repositório público no GitHub, só com dados fictícios.

## 15. Decisões

### Aprovadas

1. Controllers em vez de Minimal APIs.
2. Dados da clínica no cadastro, consultados por ferramenta. O prompt leva só a regra.
3. Handoff por notificação no WhatsApp da recepção, sem caixa de entrada própria no MVP.
4. Agenda por interface: solicitação como padrão, Google Calendar como upgrade.
5. Fila no PostgreSQL em vez de Redis ou Hangfire no MVP ([ADR 0004](adr/0004-fila-no-postgres.md)).
6. Claude como provedor padrão de IA, com troca por configuração.
7. Painel React fora do MVP: administração só por API.
8. Repositório público, só com dados fictícios.
9. Produção numa VPS Linux com Docker Compose, em vez de serviços gerenciados de nuvem ([ADR 0006](adr/0006-producao-em-vps.md)).

### Em aberto

1. Nome definitivo da solução (Atendente é provisório).
