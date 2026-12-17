# Changelog

Mudanças de cada versão do OpsDesk. A partir da 2.1.0, as entradas novas são geradas pelo release-please a partir dos commits (ver [docs/versionamento.md](docs/versionamento.md)); as anteriores foram resumidas do roadmap do README.

## [2.8.0](https://github.com/cadiguni/OpsDesk/compare/v2.7.0...v2.8.0) (2026-12-17)


### Novidades

* add roadmap documentation detailing version releases, features, and decisions for OpsDesk ([#19](https://github.com/cadiguni/OpsDesk/issues/19)) ([e92ba90](https://github.com/cadiguni/OpsDesk/commit/e92ba90d7e6af1fb7803995a3612197f51c16f8d))

## [2.7.0](https://github.com/cadiguni/OpsDesk/compare/v2.6.0...v2.7.0) (2026-12-10)


### Novidades

* **settings:** let the team generate and correct anyone's email signature ([#17](https://github.com/cadiguni/OpsDesk/issues/17)) ([9bf5c2e](https://github.com/cadiguni/OpsDesk/commit/9bf5c2ebede20c1dafe4c153d6452aa58298568c))

## [2.6.0](https://github.com/cadiguni/OpsDesk/compare/v2.5.1...v2.6.0) (2026-12-04)


### Novidades

* **tickets:** show who became the assignee in the ticket history ([#14](https://github.com/cadiguni/OpsDesk/issues/14)) ([06fc1f3](https://github.com/cadiguni/OpsDesk/commit/06fc1f39a029723c192191c0907e2b16b19748fa))

## [2.5.1](https://github.com/cadiguni/OpsDesk/compare/v2.5.0...v2.5.1) (2026-12-03)


### Correções

* **tickets:** move the bulk selection checkbox inside the ticket card ([#12](https://github.com/cadiguni/OpsDesk/issues/12)) ([0203ab0](https://github.com/cadiguni/OpsDesk/commit/0203ab0fde9b8607b76ee76a50564379bf6e6553))

## [2.5.0](https://github.com/cadiguni/OpsDesk/compare/v2.4.0...v2.5.0) (2026-12-03)


### Novidades

* **tickets:** assign new tickets automatically by category with rotation, and staff absence ([#10](https://github.com/cadiguni/OpsDesk/issues/10)) ([525083e](https://github.com/cadiguni/OpsDesk/commit/525083ed4513e1a6c26cf2092a8ce0816867761e))

## [2.4.0](https://github.com/cadiguni/OpsDesk/compare/v2.3.0...v2.4.0) (2026-12-03)


### Novidades

* **categories:** pick the category from similar closed tickets when no keyword decides ([#7](https://github.com/cadiguni/OpsDesk/issues/7)) ([a73ddc0](https://github.com/cadiguni/OpsDesk/commit/a73ddc04dfec6823b8fc3da48d2d1d8f6f3898a4))

## [2.3.0](https://github.com/cadiguni/OpsDesk/compare/v2.2.0...v2.3.0) (2026-12-03)


### Novidades

* **tags:** free tags on tickets, staff only ([#5](https://github.com/cadiguni/OpsDesk/issues/5)) ([3f31cd4](https://github.com/cadiguni/OpsDesk/commit/3f31cd4fc7a453505e8f3e0897710cceaa6c1c6b))

## [2.2.0](https://github.com/cadiguni/OpsDesk/compare/v2.1.0...v2.2.0) (2026-12-03)


### Novidades

* **categories:** classify email tickets by keywords and suggest the category on the portal ([#3](https://github.com/cadiguni/OpsDesk/issues/3)) ([ab50f79](https://github.com/cadiguni/OpsDesk/commit/ab50f79522c90b28e611978043d9a620fd313b88))

## [2.1.0](https://github.com/cadiguni/OpsDesk/compare/v2.0.0...v2.1.0) (2026-12-03)

### Novidades

* **cargos:** cargo informativo por pessoa, com administração própria; o perfil "Gestor" passa a se chamar **Administrador** (no banco e no token continua `Manager`).
* **e-mail:** caixas monitoradas são lidas mesmo sem envio de e-mail configurado.
* **e-mail:** recuperação dos anexos de e-mails lidos antes de os anexos serem trazidos, em lotes.
* **importação:** conciliação com a exportação do Spiceworks — data de abertura e fechamento dos chamados vindos por e-mail, inclusive os ainda em andamento.
* **usuários:** exclusão de conta desativada e sem histórico.
* **SLA:** prazos de resposta e resolução por prioridade configuráveis pelo administrador; valem para chamado aberto ou reclassificado dali em diante.
* **chamados:** responsável escolhido direto no cartão da lista — assumir, encaminhar ou devolver para a fila.
* **versionamento:** versão única para API e interface, mostrada na barra lateral e em `GET /api/version`, com release automatizada.

### Correções

* **lista de chamados:** ordenando por "atualizados recentemente", o cartão mostra a data de atualização em vez da abertura.
* **lista de chamados:** sair do campo de busca sem mudar o texto não volta mais para a primeira página, e duas mudanças de filtro seguidas não se sobrescrevem.
* **lista de chamados:** página que deixou de existir vai para a última; ordenação ou página inválida na URL cai no padrão em vez de responder erro.

## 2.0.0 (2026-11-26)

Integrações: abertura de chamado por e-mail pelo Microsoft Graph e caixa de SPAM; importação de CSV, JSON e das exportações do Freshdesk e do Freshservice; login com a conta Microsoft (Entra ID). Produção: compose com HTTPS, backup e restauração, anexos no Azure Blob, forwarded headers e implantação no Azure App Service.

Versões anteriores, sem tag:

* **1.2:** e-mail ao solicitante pelo Microsoft Graph com fila de saída, notificações no portal e alertas de SLA.
* **1.1:** administração de usuários, categorias e feriados; configurações gerais; reabertura; busca na descrição; filtros por responsável, período e categoria desativada; dashboard por período.
* **1.0:** chamados com máquina de estados, comentários público e interno, anexos, SLA em horas úteis com pausa, histórico, dashboard e autenticação.
