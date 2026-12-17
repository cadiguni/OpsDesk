# Roadmap — OpsDesk

O que entrou em cada versão, as decisões tomadas no caminho e o que continua em aberto. As regras de negócio citadas como "seção N" estão na [especificação funcional](especificacao.md). A partir da 2.1.0, as mudanças de cada release estão também no [CHANGELOG](../CHANGELOG.md).

Cada item traz o que é, por que está na lista, e o que ainda precisa ser decidido antes de escrever código. Item sem decisão pendente é item que pode começar amanhã.

## Entregue na versão 1.0

* login, cadastro e perfis;
* abertura, listagem e detalhe de chamado;
* comentários públicos e internos, com "enviar e fechar";
* máquina de estados e histórico automático;
* atribuição, inclusive encaminhamento entre técnicos;
* abertura em nome de outro usuário, pela equipe;
* reclassificação de prioridade e categoria, com recálculo de SLA;
* SLA em horas úteis, com pausa e retomada;
* categorias, prioridades e dashboard;
* **anexos** em chamados e comentários, antecipados da 1.1;
* **instalação em branco**: comandos de migration, seed e bootstrap do primeiro administrador, com troca de senha obrigatória no primeiro acesso;
* **diagnóstico de instalação**: `/ready` separado do `/health`, e validação de configuração na subida.

## Primeira execução: instalar em branco

Até a 1.0 o projeto subia pronto para uso **em desenvolvimento**, e apenas nele. A API aplicava migration e seed na subida só quando o ambiente era `Development`; em qualquer outro, `ApplyDatabaseStartupTasksAsync` retornava cedo e nada acontecia. Quem clonasse e subisse em produção encontrava banco sem schema, zero categorias e políticas de SLA — abrir chamado respondia **500** —, zero feriados e zero usuários, sem caminho pela interface para o primeiro administrador existir. O ambiente de desenvolvimento escondia tudo isso, o que é justamente o que tornava o problema traiçoeiro: funcionava na máquina de quem escreveu.

**Entregue: instalação como etapa explícita de deploy.** O executável da API aceita `--migrate`, `--seed`, `--bootstrap-admin` e `--setup`, faz a tarefa e termina, sem abrir porta. Os comandos e o exemplo de uso estão no [README](../README.md), em "Como executar". A decisão entre comando explícito e execução automática na subida ficou com o comando, pelo mesmo argumento que já valia para a migration: ninguém deve descobrir alteração de banco pelo log de inicialização. O preço é conhecido e aceito — quem esquecer de rodar sobe um sistema que parece saudável e recusa o primeiro chamado, e é o que o item de readiness abaixo passa a acusar.

**Entregue: o primeiro administrador, por variável de ambiente.** `OpsDesk__Bootstrap__Email` e `OpsDesk__Bootstrap__Password`, aplicadas uma única vez quando não existir nenhum administrador, com **troca de senha obrigatória no primeiro acesso** (`User.MustChangePassword`). As outras duas opções foram descartadas: o comando de linha dedicado exigiria um passo manual e acesso ao contêiner sem ganho real de segurança sobre isto, e "o primeiro usuário cadastrado vira administrador" é cómodo e perigoso — numa instância exposta antes de ser configurada, quem chegasse primeiro viraria administrador do sistema.

O custo do caminho escolhido é a senha existir em configuração, que é lugar que vaza: log de deploy, `docker inspect`, histórico do shell. A troca obrigatória é o que paga esse custo, e por isso ela não é cosmética — enquanto a marca estiver de pé, a API recusa com 403 tudo fora de `/api/auth`, por middleware e não por atributo de rota, para que endpoint novo nasça coberto.

**Entregue: promover os demais.** O bootstrap resolve o primeiro administrador; os seguintes, e os técnicos, saem da tela de administração de usuários (seção 13.9), antecipada da 1.1.

**Entregue: feriados que se renovam, e tela para administrá-los.** O seed cobria o ano corrente e os dois seguintes, e essa janela só "andava" porque rodava a cada subida em desenvolvimento. Em produção, em algum ano o cálculo de horas úteis passaria a contar feriado como expediente — em silêncio. Decidido: as duas coisas. Uma tarefa diária mantém a janela, e a tela da seção 13.11 resolve o que nenhuma tabela nacional tem, o feriado municipal e o recesso.

**Entregue: validação de configuração na subida.** `Jwt:SigningKey`, connection string e `AttachmentStorage` já falhavam cedo. Entraram os casos que subiam calados: raiz de anexos sem permissão de escrita (um arquivo de sonda na subida, em vez do `Permission denied` no primeiro upload) e fuso de expediente inválido — `BusinessHoursOptions` declarava `ValidateOnStart` sem validador registrado, ou seja, não validava nada; agora fuso inexistente, expediente invertido e lista de dias úteis vazia derrubam a subida com mensagem.

`Cors:AllowedOrigins` vazio ficou como **aviso**, e não como erro, contra o que este roadmap previa. O motivo apareceu ao implementar: no perfil `web` o nginx põe SPA e API na mesma origem, e nessa topologia a lista vazia é a configuração correta — derrubar a subida quebraria justamente o desenho mais próximo de produção. O que virou erro foi origem malformada: o middleware compara origem como texto, então `http://localhost:3000/` com barra no fim nunca casa, e o navegador reporta só um bloqueio genérico enquanto o log da API não registra nada.

**Entregue: readiness separado de liveness.** O `/health` responde se o processo está vivo e o banco alcançável, e é o que decide reiniciar o contêiner. O `/ready` acrescenta schema na versão da aplicação e dados de referência presentes, e é o que decide mandar tráfego; o corpo da resposta traz o comando que falta. Os testes de readiness ficam **fora** do `/health` de propósito: reiniciar o contêiner não aplica migration nem roda seed, e incluí-los daria um laço de reinício sem diagnóstico.

**Entregue: compose de produção.** Pasta `deploy/`, com Caddy na borda (HTTPS por CA interna ou Let's Encrypt, HSTS e CSP), banco e API sem porta publicada, segredos num `.env` fora do repositório gerado com valores aleatórios por `new-env.sh`, volumes nomeados e um `.env.example` comentado. Guia em [docs/instalacao.md](instalacao.md). O `docker secret` ficou de fora: no compose sem Swarm ele é um arquivo montado, sem ganho real sobre o `.env` com permissão restrita, e o cofre de verdade é assunto do orquestrador de quem for hospedar.

**Imagem do frontend com endereço de API definido no build.** `VITE_API_URL` é embutido em tempo de compilação, então a mesma imagem não serve a dois domínios. Hoje isso não incomoda porque o nginx do perfil `web` põe SPA e API na mesma origem; incomodaria numa topologia com domínios separados.

*A decidir, só quando essa topologia existir:* gerar a configuração em tempo de execução (um `config.js` escrito pelo entrypoint do contêiner) ou manter a regra de mesma origem.

**Entregue: dados de demonstração.** Comando próprio, `--seed-demo`, separado do seed de referência: cinco pessoas e oito chamados em todos os status, com conversa, nota interna, anexo, um vencido e um aguardando o solicitante. Recusa rodar em banco que já tem chamado, o que o impede de escapar para uma instalação em uso.

**Entregue: backup e restauração juntos.** `deploy/backup.sh` grava banco, anexos e chaves do Data Protection numa pasta só — as chaves entraram porque, sem elas, o secret do e-mail guardado no banco não se lê mais. `deploy/restore.sh` confere tudo antes de apagar qualquer coisa, para a API e restaura na ordem. O procedimento foi testado de ponta a ponta: backup, alteração, restauração e conferência de chamados, anexo e secret.

## Versão 1.1 — Melhorias operacionais

**Entregue antes do prazo: tela de administração de usuários.** Seção 13.9. As três decisões que estavam pendentes ficaram assim: só administrador administra; desativar ou rebaixar quem tem chamado em aberto exige reatribuir antes; e o administrador não mexe na própria conta.

**Entregue: trilha de auditoria de usuário.** Decidido pela tabela própria, `UserAuditEntry`, preenchida por interceptor no molde do `TicketHistory` (seção 13.9). Junto vieram cadastro pelo administrador, convite por e-mail, "esqueci minha senha" e as configurações gerais de autocadastro (seções 13.12 e 13.13).

**Entregue antes do prazo: tela de administração de categorias.** Seção 13.10. A decisão pendente ficou como a intenção previa: chamado de categoria desativada continua válido, e a categoria só sai dos seletores. Implementar revelou uma armadilha no seed, que comparava por nome e por isso recriava a categoria renomeada a cada subida; ele agora só semeia em banco sem categoria nenhuma.

**Entregue: filtrar por categoria desativada.** O filtro da lista pede `/api/categories?includeInactive=true`, que só a equipe pode usar, e mostra as desativadas marcadas. Os seletores de abertura e reclassificação continuam só com as ativas.

**Entregue: testes de frontend.** Vitest com Testing Library, rodando no CI (`npm test`). Cobrem o que dói, não tudo: marcação de comentário e anexo internos, filtros da lista reconstruídos da URL, as ações respeitando `allowedNextStatuses`, o aviso de reabertura e a conversão de período para o horário de São Paulo. A marca de anexo interno ganhou texto para leitor de tela no caminho — antes era só cor e ícone.

**Entregue: teste de ponta a ponta.** Playwright, em `e2e/`, contra o perfil `web` do compose: login, abertura, resposta, nota interna fora da vista do solicitante, chamado alheio inacessível pelo endereço, o dashboard e o menu de cada perfil. Decidido: roda no CI, num job que sobe a pilha inteira.

**Entregue: reabrir chamado.** Seção 5.9. Decidido: reabre o mesmo chamado; o solicitante reabre respondendo, a equipe pela ação de status; chamado fechado reabre por sete dias; o SLA continua de onde parou. A decisão corrigiu também a volta de "Resolvido" para "Em atendimento", que já existia e fazia o chamado voltar vencido pelo tempo parado.

**Entregue: indicador de reabertura.** Decidido contar pelo histórico, numa consulta agregada, sem contador no chamado: o dado já existia e não pode divergir de si mesmo. Aparece no dashboard por período, no total e por técnico (seção 13.7).

**Entregue: filtros por responsável e período, e ordenação por última atualização.** Seção 13.6. O período viaja como instante com o deslocamento de São Paulo, e a API o converte para UTC antes da consulta — o Npgsql recusa parâmetro com deslocamento diferente de zero, e sem a conversão o filtro respondia 500.

**Entregue: busca na descrição.** A busca cobre código, título e descrição. Decidido por índice de trigramas (`pg_trgm`) com GIN sobre `lower(coluna)`, e não por `tsvector`: o trigrama acelera o mesmo `LIKE` de substring que a busca já fazia, e o resultado não muda de significado. Com `tsvector`, "impress" deixaria de achar "impressora", e código de erro e nome de máquina passariam pelo dicionário do português. Há teste conferindo pelo plano de execução que o índice é usado.

**Entregue: dashboard por período.** Recorte de 7, 30 ou 90 dias, comparação com o período anterior, cumprimento de SLA em percentual e desempenho por técnico (seção 13.7).

## Versão 1.2 — Notificações

Era a maior lacuna funcional do produto: ninguém descobria que um chamado mudou a não ser abrindo a tela. O técnico não sabia que foi atribuído, e o solicitante não sabia que a resposta chegou.

**Entregue: e-mail e notificação no portal ao solicitante, e notificação no portal ao responsável.**

Quem recebe o quê:

| Evento | Solicitante (e-mail e portal) | Responsável (portal) |
| --- | --- | --- |
| Resposta pública da equipe | sim | sim, se foi outra pessoa |
| Nota interna | **nunca** | sim, se foi outra pessoa |
| Resposta do solicitante | — | sim ("respondeu") |
| Mudança de status | sim | sim, se foi outra pessoa |
| Reabertura | — (foi ele quem reabriu) | sim ("reabriu") |
| Atribuição | — | quem recebe e quem perde o chamado |
| Prazo de SLA perto de vencer ou vencido | — | sim (ver alertas de SLA, abaixo) |

O solicitante recebe no portal os mesmos avisos do e-mail, e no portal eles chegam mesmo com o envio de e-mail desligado ou parado no spam. Quando resposta e mudança de status vêm juntas, como em "enviar e fechar", o aviso do portal é o da mudança de status — é o que muda a vida dele; a resposta ele lê ao abrir.

* **o administrador não recebe nada por ser administrador**: recebe no portal quando o chamado está no nome dele, pela mesma regra de qualquer responsável;
* **ninguém é avisado da própria ação**;
* **uma gravação, um aviso por pessoa.** "Enviar e fechar" é um e-mail com a resposta e o novo status, não dois;
* **o e-mail avisa que respostas a ele não são lidas.** Até a versão 2.0 ninguém lê a caixa de suporte, e uma resposta por e-mail se perderia sem que a pessoa soubesse. O aviso sai quando a ingestão existir;
* **abertura de chamado não gera aviso** — nem para o solicitante, que acabou de abri-lo, nem para a equipe, que o vê na fila.

**Como funciona por dentro.** Um interceptor do EF Core, irmão do que grava o histórico, olha o que mudou em cada gravação — comentário novo, status, responsável — e grava as notificações e os e-mails na mesma transação. Aviso que depende de cada serviço lembrar de chamar alguma coisa funciona até o primeiro endpoint novo; aqui o gatilho é o dado. A regra de quem recebe o quê mora numa função pura, `NotificationPlanner`, e cada destinatário passa pela mesma regra de visibilidade da API: responsável que deixou de ser da equipe não recebe nota interna, e a notificação some do sino de quem deixou de enxergar o chamado.

**Decidido: envio pelo Microsoft Graph, configurado no próprio portal.** A empresa usa Microsoft 365. O envio é pela API `sendMail` do Graph, com um aplicativo registrado no Entra ID, e não por SMTP: a Microsoft anunciou a desativação da autenticação básica no SMTP do Exchange Online, e SMTP com OAuth dá o mesmo trabalho de registro sem vantagem. O remetente é a caixa de suporte — a mesma que a versão 2.0 vai monitorar —, para que "responder" no e-mail volte para ela.

A configuração fica numa tela **Configurações → E-mail**, só para administrador, e não em variável de ambiente. O motivo decisivo é que o *client secret* do Entra ID expira, em no máximo 24 meses: em variável de ambiente, trocá-lo exige acesso ao servidor e deploy, e esquecer faz o sistema parar de mandar e-mail em silêncio. A tela tem:

* envio ligado ou desligado;
* endereço remetente e nome de exibição;
* tenant, client id e client secret;
* **enviar e-mail de teste**, que é o que de fato prova que a configuração funciona;
* situação do último envio e validade do secret, com aviso antes de vencer.

Regras da configuração:

* **o secret é só de escrita.** A API nunca o devolve: a tela mostra "configurado em" e um botão de trocar. Devolvê-lo entregaria a credencial a qualquer sessão de administrador, inclusive a um token roubado;
* **o secret é cifrado no banco** pelo Data Protection do ASP.NET, e **as chaves do Data Protection ficam em volume persistente.** Guardadas dentro do contêiner, um reinício gera chaves novas, o secret gravado deixa de ser decifrável e o e-mail para depois do deploy, sem erro que aponte a causa;
* **mudança de configuração é auditada**: quem, o quê, quando — nunca o valor do secret.

Pré-requisito do lado do Microsoft 365, que é do administrador do tenant: registrar o aplicativo com a permissão `Mail.Send` de aplicativo **e restringi-la à caixa de suporte** por política de acesso do Exchange. Sem a restrição, a permissão vale para toda caixa da empresa, e um secret vazado vira envio de e-mail em nome de qualquer pessoa.

**Decidido: fila, e não envio no mesmo request.** A notificação vira uma linha numa tabela de saída na mesma transação da mudança que a gerou, e um serviço em segundo plano envia, com novas tentativas. Comentário nunca falha porque o Microsoft 365 está fora do ar, e nenhuma notificação se perde entre gravar a mudança e enviar. A fila é uma tabela no PostgreSQL que já existe, não infraestrutura nova.

Com o envio desligado, **nenhum e-mail entra na fila** — ligar o envio não dispara uma avalanche de avisos antigos. Os que já estavam na fila esperam. Cada e-mail tem até cinco tentativas, espaçadas em 1, 5, 15 e 60 minutos; depois disso fica como desistido, contado na tela de configuração.

**Agrupar e-mails de chamado muito ativo.** Hoje cada gravação com resposta pública ou mudança de status é um e-mail. Numa conversa rápida, são vários e-mails em poucos minutos.

*A decidir:* se isso incomodar na prática, agrupar por janela de tempo (segurar o e-mail alguns minutos e juntar o que chegar nesse intervalo). Não fizemos antes de ver o uso real, porque atrasar o aviso também tem custo.

**Resolvido: despacho com mais de uma réplica.** Antes de enviar, cada réplica reserva o e-mail com uma atualização condicional — só ganha quem ainda vê o mesmo `NextAttemptAt` — e a reserva vale cinco minutos. Duas réplicas na mesma rodada mandam cada e-mail uma vez; há teste com envios concorrentes fixando isso.

**Atenção, e não é detalhe:** a invariante 2 vale em canal novo. Nota interna e anexo interno **nunca** entram no corpo de um e-mail, e o destinatário de cada mensagem precisa ser derivado da mesma regra de visibilidade que a API usa — não de uma lista montada à mão no serviço de notificação. Todo endpoint novo que exponha comentário pede teste do caso negativo; o mesmo vale para todo canal novo.

**Entregue: notificações na interface.** Sino no cabeçalho, para todos os perfis, com o número de não lidas; tela de notificações com filtro de não lidas e "marcar todas como lidas". O contador consulta a API a cada minuto com a aba visível — tempo real exigiria conexão aberta com o servidor, que fica para quando fizer falta.

**Entregue: alertas de SLA no portal.** Dois avisos por prazo — resposta e resolução —: um quando resta **25% do prazo da prioridade**, em horas úteis, e outro quando ele vence. Proporcional porque um valor fixo chegaria tarde para o crítico ou cedo para o de baixa prioridade: crítico, com 4 horas de resolução, avisa com 1 hora; média, com 30, avisa com 7h30.

* **quem recebe:** o responsável. Chamado sem responsável, ou com responsável desativado, avisa os administradores — do contrário o alerta mais importante, o do chamado que ninguém pegou, não iria para ninguém. O solicitante não recebe: o prazo é compromisso da equipe;
* **só no portal**, sem e-mail;
* **prazo que não corre não alerta:** resposta já dada, chamado resolvido, fechado ou cancelado, e resolução pausada enquanto aguarda o solicitante;
* **um aviso por prazo.** Quando o prazo se move — pausa encerrada, reabertura, reclassificação —, o prazo novo pode alertar de novo;
* **vencimento com mais de 24 horas não alerta.** Sem esse corte, a primeira verificação depois do deploy avisaria de uma vez todos os chamados vencidos da história; para eles existe o filtro de vencidos.

A verificação roda a cada cinco minutos no processo da API (`SlaAlerts:IntervalMinutes`; a fração é `SlaAlerts:WarningPercent`). Com várias réplicas, todas verificam, e um índice único no banco garante um aviso só.

## Versão 2.0 — Integrações

**Entregue: abertura de chamado por e-mail e caixa de SPAM.** Uma caixa do Microsoft 365, lida pelo Graph a cada minuto: mensagem nova vira chamado, resposta vira comentário — e reabre o chamado, pela regra da seção 5.9 —, e o que parece spam fica retido para revisão (seção 13.15). Especificação, e onde a implementação se afastou dela: [docs/integracao-email.md](integracao-email.md).

**Entregue: importação de CSV e JSON, e do Freshdesk e do Freshservice.** Pelo arquivo de exportação das duas ferramentas, com conferência antes de gravar (seção 13.14). Chamado importado fica fora dos indicadores de SLA (seção 8.3).

**Entregue: entrar com a conta Microsoft.** Botão no login, ligado pelo administrador nas configurações gerais, com o mesmo aplicativo do Entra ID do e-mail. Quem é da empresa entra sem criar senha (seção 13.1). Decisões em [docs/arquitetura.md](arquitetura.md), 4.25; o registro no Entra ID em [docs/integracao-email.md](integracao-email.md), seção 6.2.

## Infraestrutura, quando sair do ambiente local

**Entregue: anexos em Azure Blob Storage.** `AttachmentStorage:Provider = AzureBlob`, com Managed Identity, e a subida grava um blob de sonda para acusar permissão faltando. Connection string com chave de conta é recusada; só a do emulador é aceita, para desenvolvimento e teste, que rodam contra o Azurite. Configuração em [docs/instalacao.md](instalacao.md), seção 7. O que motivou, e as decisões, ficam abaixo.

O armazenamento em disco **não sobrevive a mais de uma réplica**: cada réplica tem seu próprio sistema de arquivos, e o anexo enviado numa dá 404 na outra. O sistema de arquivos de contêiner também é efêmero — um deploy leva os anexos embora. Ou seja, isto deixa de ser melhoria e passa a ser pré-requisito no momento em que a API escalar horizontalmente.

O caminho está preparado: é uma implementação nova de `IAttachmentStorage` (decisão 4.15 de [docs/arquitetura.md](arquitetura.md)), sem tocar em domínio, serviço, schema ou filtro de visibilidade. A chave de armazenamento já é um caminho hierárquico, que é o que o Blob espera.

*Decisões e cuidados:*

* **Não guardar anexo no banco.** Binário em coluna infla backup e restore, prende conexão do pool durante o streaming, e custa por volta de uma ordem de grandeza mais por GB que blob — contado de novo no backup e na réplica.
* **Managed Identity**, nunca connection string com chave de conta: chave em configuração é credencial permanente que vaza em log e em dump de variável de ambiente.
* **Como os bytes chegam ao navegador.** Hoje passam pela API, que aplica o filtro de visibilidade antes de abrir o stream. A alternativa é devolver URL SAS e deixar o navegador buscar direto — mas **SAS é portador**: quem tem o link acessa sem autenticação até expirar. Se adotar: gerar depois da verificação de visibilidade, no mesmo endpoint de download e nunca junto da listagem, com *user delegation SAS* e expiração de minutos. A recomendação é continuar transmitindo pela API e migrar quando o egresso justificar.
* **Azure Files** montado como volume é a saída sem mexer em código, com latência pior e custo maior. Serve para adiar, não para resolver.
* **Defender for Storage** com varredura de malware, *soft delete* de 7 a 30 dias, e regra de ciclo de vida para camada fria. O sistema aceita zip e documento do Office de qualquer pessoa da empresa: o anexo é o vetor de entrada mais óbvio que existe.
* A varredura de pendentes roda no processo da API. Com várias réplicas, todas varrem — é idempotente e o lote é pequeno, mas se incomodar, `CleanUpIntervalHours = 0` desliga e a limpeza migra para um job com dono único.

**Entregue: forwarded headers.** O rate limiting particiona por IP de origem nas rotas anônimas, e atrás de proxy todo pedido chegaria com o IP do proxy. `UseForwardedHeaders` é o primeiro middleware, e só confia no cabeçalho vindo das redes e proxies listados em `ForwardedHeaders:KnownNetworks` e `KnownProxies` — confiar em qualquer origem deixaria o cliente escolher a própria partição. O compose de produção configura a rede interna dele.

**Migration como etapa de deploy.** A API só aplica migration automaticamente em Development. Em qualquer outro ambiente o schema sobe como passo explícito, antes da aplicação nova subir — junto com o seed de dados de referência e o bootstrap do primeiro administrador, descritos em "Primeira execução" acima. No compose de produção, é o serviço `setup`.

## Depois da 2.0

**Entregue: classificação automática por palavras-chave.** Cada categoria tem descrição e palavras-chave. No chamado por e-mail, as palavras-chave escolhem a categoria; na abertura pelo portal, sugerem. A tela de categorias mostra o acerto (seção 7.1).

**Entregue: tags livres.** Várias por chamado, criadas pela equipe no detalhe com autocompletar, só a equipe vê. Filtro por tag na lista, eventos no histórico, e renomear, mesclar e excluir em `/tags` (seções 7.2 e 13.17).

**Entregue: categoria pelos chamados parecidos.** Quando nenhuma palavra-chave decide, a categoria vem dos chamados encerrados com título parecido, com critério rígido: três deles e dois terços dos parecidos. No e-mail aplica, no portal sugere (seção 7.3).

**Entregue: atribuição automática por categoria, com ausência.** Ligada nas configurações, o chamado novo vai para um responsável da categoria, em rodízio, ou para o rodízio dos técnicos. Quem marca ausência fica de fora, e os chamados que já eram dele aparecem com o aviso, para a equipe passá-los adiante (seção 10.1).

São as quatro etapas combinadas para organizar a fila:

1. classificação por palavras-chave;
2. tags livres;
3. categoria pelos chamados parecidos;
4. atribuição automática por categoria.

A classificação veio antes da atribuição de propósito: atribuir "Rede para fulano" só acerta se a categoria estiver certa, e antes dela todo chamado por e-mail caía na categoria padrão da caixa.

**Entregue: gerador de assinatura de e-mail.** Substitui o gerador que existia separado. A assinatura sai dos dados da conta e do modelo do administrador, que liga o gerador nas configurações; a pessoa copia ou baixa, sem nada enviado por e-mail e sem campo para editar (seção 13.19). A equipe gera a de qualquer pessoa em "Assinaturas" e grava correções por pessoa — nome, cargo, foto e altura do texto —, e o modelo ganhou o campo `{ajuste_vertical}` (seção 13.20).

## Em aberto

O que ficou para depois, com o que precisa ser decidido antes:

| Item | A decidir |
| --- | --- |
| Agrupar e-mails de chamado muito ativo | se incomodar no uso real, segurar o e-mail alguns minutos e juntar o que chegar. Atrasar o aviso também custa (versão 1.2, acima) |
| Sincronização contínua com Freshdesk ou Freshservice | só faz sentido se as duas ferramentas forem conviver. Para migrar, a importação por arquivo resolve |
| Importação do GLPI | a origem já existe no modelo; falta o mapeamento das colunas da exportação |
| Leitura de caixa por IMAP | só se aparecer caixa fora do Microsoft 365 |
| Classificação por IA | fora por ora: tem custo por chamado e manda o texto para fora da empresa, o que pesa em instalação de terceiros. Se voltar, entra como opção do administrador, com as palavras-chave como reserva (seção 7.1) |
| Imagem do frontend com endereço de API em tempo de execução | só quando existir topologia com SPA e API em domínios separados ("Primeira execução", acima) |
| Base de conhecimento | artigos de solução escritos pela equipe e consultados pelo solicitante antes de abrir chamado. Falta decidir quem publica, se há artigo só para a equipe (a mesma fronteira do comentário interno) e se um chamado resolvido vira rascunho de artigo |
| Interface em outros idiomas (inglês, para começar) | hoje todo texto da interface, das mensagens da API e dos e-mails está em português direto no código. Falta decidir se o idioma é por pessoa (escolhido no perfil) ou por instalação, se os e-mails ao solicitante seguem o idioma dele, e como ficam os textos que o administrador escreve (categorias, palavras-chave, modelos), que continuariam num idioma só |

## Critérios de sucesso da versão 1

Atendidos desde a versão 1.

A versão 1 será considerada concluída quando:

* um usuário conseguir se cadastrar e abrir chamado;
* um técnico conseguir visualizar e assumir chamado;
* um técnico conseguir responder e alterar status;
* um administrador conseguir visualizar todos os chamados;
* o sistema impedir acesso indevido por perfil;
* o chamado possuir histórico de alterações;
* o dashboard mostrar indicadores básicos;
* o projeto rodar localmente com Docker Compose;
* o README explicar como executar o sistema.
