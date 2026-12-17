# OpsDesk

Sistema interno de chamados de TI (service desk): o usuário abre o chamado pelo portal ou por e-mail, a equipe de TI tria, atende e acompanha, e o administrador enxerga a fila e os indicadores. Inspirado em ferramentas como GLPI, Freshdesk e Freshservice.

## O que ele faz

* **Chamados** com sete status, transições controladas e histórico automático de tudo o que muda; reabertura dentro de uma janela de sete dias.
* **SLA em horas úteis**, com expediente, feriados e pausa enquanto o chamado aguarda o solicitante; alertas antes do vencimento.
* **Três perfis** — Usuário, Técnico e Administrador. A equipe vê todos os chamados; o solicitante vê só os seus, e nunca nota nem anexo interno.
* **Atendimento**: comentários públicos e internos, anexos, atribuição manual ou automática por categoria em rodízio, ausências da equipe, tags, ações em lote.
* **Classificação**: categoria sugerida por palavras-chave e pelos chamados parecidos já encerrados. Prioridade é sempre decisão da equipe.
* **E-mail pelo Microsoft 365**: mensagem nova vira chamado, resposta vira comentário, spam fica retido para revisão; avisos ao solicitante e notificações no portal.
* **Dashboard** com a foto da fila e os indicadores do período.
* **Administração**: usuários, cargos, categorias, tags, feriados, configurações, importação de chamados (CSV, JSON, Freshdesk, Freshservice) e gerador de assinatura de e-mail.
* **Login** com senha ou com a conta Microsoft (Entra ID).

As regras de cada item estão na [especificação funcional](docs/especificacao.md).

## Documentação

| Documento | Conteúdo |
| --- | --- |
| [docs/especificacao.md](docs/especificacao.md) | escopo, perfis, status, prioridades, SLA, telas, entidades e autorização |
| [docs/roadmap.md](docs/roadmap.md) | o que entrou em cada versão, as decisões tomadas e o que está em aberto |
| [docs/atendimento-e-aparencia.md](docs/atendimento-e-aparencia.md) | enviar e fechar, interface de atendimento, temas e roteiro de validação |
| [docs/arquitetura.md](docs/arquitetura.md) | stack, estrutura do repositório, decisões de arquitetura e justificativas |
| [docs/integracao-email.md](docs/integracao-email.md) | ingestão de chamados por e-mail e caixa de SPAM |
| [docs/instalacao.md](docs/instalacao.md) | instalação em produção: HTTPS, atualização, backup, Azure Blob, réplicas |
| [docs/azure.md](docs/azure.md) | implantação no Azure App Service |
| [docs/versionamento.md](docs/versionamento.md) | número de versão e releases automatizadas ([CHANGELOG.md](CHANGELOG.md)) |
| [CONTRIBUTING.md](CONTRIBUTING.md) | padrão das mensagens de commit e dos pull requests |
| [CLAUDE.md](CLAUDE.md) | instruções para agentes de IA, com a lista completa de comandos |

## Stack

.NET 10 (ASP.NET Core, EF Core, PostgreSQL) no backend; React + TypeScript (Vite, TanStack Query, shadcn/ui) no frontend. Detalhes e justificativas em [docs/arquitetura.md](docs/arquitetura.md).

## Como executar

Pré-requisitos: **.NET 10 SDK**, **Node 24 LTS** (`frontend/.nvmrc`; a faixa aceita é `^20.19` ou `>=22.12`) e **Docker**.

**Para desenvolver** — o SPA fora do compose, com recarga imediata a cada alteração:

```bash
docker compose up -d                 # PostgreSQL + API
cd frontend && npm ci && npm run dev # SPA em http://localhost:5173
```

**Para só usar o sistema** — tudo em contêiner, sem Node na máquina:

```bash
docker compose --profile web up -d --build   # banco, API e SPA em http://localhost:3000
```

No perfil `web` o SPA é compilado e servido por nginx, que também repassa `/api` para a API, na mesma origem — o desenho mais parecido com produção. Não há recarga automática: cada alteração exige `--build` de novo.

| Onde | Endereço |
| --- | --- |
| SPA, `npm run dev` | http://localhost:5173 |
| SPA, perfil `web` | http://localhost:3000 |
| API | http://localhost:8080 |
| Swagger | http://localhost:8080/swagger |
| Liveness / readiness | http://localhost:8080/health · http://localhost:8080/ready |

As portas são diferentes de propósito: com um `npm run dev` rodando, o Docker Desktop no Windows publica uma porta já ocupada **sem falhar**, e o contêiner parece no ar servindo conteúdo que não é o dele.

Em desenvolvimento, a API aplica as migrations e o seed na subida, com um usuário de cada perfil (senha `OpsDesk@123`): `gestor@opsdesk.local`, `tecnico@opsdesk.local` e `usuario@opsdesk.local`. Testes, migrations e os demais comandos estão no [CLAUDE.md](CLAUDE.md), seção "Comandos".

### Instalar fora de desenvolvimento

Fora de desenvolvimento, instalar é uma etapa explícita. O mesmo executável da API aceita comandos que fazem a tarefa e terminam, sem abrir porta:

```bash
# Schema, dados de referência e primeiro administrador, nesta ordem.
docker compose run --rm   -e OpsDesk__Bootstrap__Email=voce@empresa.com   -e OpsDesk__Bootstrap__Password='uma-senha-provisoria'   api --setup
```

| Comando | O que faz |
| --- | --- |
| `--migrate` | aplica as migrations pendentes |
| `--seed` | insere categorias (só em banco sem nenhuma), políticas de SLA e feriados (sem usuários de exemplo) |
| `--bootstrap-admin` | cria o primeiro administrador a partir de `OpsDesk:Bootstrap` |
| `--setup` | os três acima, na ordem |
| `--seed-demo` | dados de demonstração: cinco pessoas e oito chamados. Recusa banco que já tem chamado |

O administrador do bootstrap nasce com **troca de senha obrigatória**, porque a senha chegou por variável de ambiente: até a troca, a API recusa tudo fora de `/api/auth`. O bootstrap só age quando não existe nenhum administrador. Quem esquecer o `--setup` é acusado pelo `/ready`, com o comando que falta no corpo da resposta; o `/health` continua verde, porque reiniciar o contêiner não aplica migration.

**Para produção**, o caminho é a pasta [deploy/](deploy): compose com Caddy e HTTPS, segredos num `.env` fora do repositório, backup e restauração. Passo a passo em [docs/instalacao.md](docs/instalacao.md); no Azure, [docs/azure.md](docs/azure.md).
