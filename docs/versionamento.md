# Versionamento e releases

O OpsDesk tem **uma** versão, compartilhada por API e interface, no formato `MAJOR.MINOR.PATCH`. Cada release é uma tag `vX.Y.Z` no Git e uma release no GitHub, com as notas no [CHANGELOG.md](../CHANGELOG.md).

## 1. O que cada número quer dizer

A regra olha para quem instala, porque é quem precisa saber se a atualização pede trabalho.

| Sobe | Quando | Exemplo |
| --- | --- | --- |
| **MAJOR** | a atualização exige ação manual além do deploy de sempre | variável de ambiente nova obrigatória, configuração renomeada, migration que precisa de passo à mão |
| **MINOR** | funcionalidade nova, inclusive com migration que só acrescenta | nova tela, novo endpoint, coluna nova |
| **PATCH** | correção, sem funcionalidade nova | filtro que respondia errado |

Migration comum **não** é motivo de MAJOR: o `setup` do deploy já a aplica ([roadmap](roadmap.md), "Primeira execução"). Ela só vira MAJOR quando o `setup` sozinho não basta.

## 2. Onde a versão mora

| Arquivo | Para quê |
| --- | --- |
| `.release-please-manifest.json` | a versão da última release; é a fonte que o release-please consulta |
| `backend/Directory.Build.props` | versão dos assemblies, respondida em `GET /api/version` |
| `frontend/package.json` e `package-lock.json` | versão do SPA, mostrada no rodapé da barra lateral |
| `CHANGELOG.md` | o que mudou em cada versão |

**Ninguém edita esses números à mão.** Quem os muda é o PR de release, todos juntos — e há teste fixando que a API responde a versão do `Directory.Build.props`.

O commit vai junto da versão quando o build o conhece: no build local, pelo Git; nas imagens, pelo argumento `SOURCE_REVISION` dos dois Dockerfiles, que a pipeline preenche com o hash. Sem ele aparece só a versão, e nada quebra.

## 3. Como sai uma release

Tudo pelo workflow `.github/workflows/release.yml`, com o [release-please](https://github.com/googleapis/release-please):

1. **Commits no padrão Conventional Commits**: `feat:` sobe o MINOR, `fix:` e `perf:` o PATCH, e `feat!:` ou um rodapé `BREAKING CHANGE:` o MAJOR. `docs`, `test`, `ci`, `chore`, `refactor` e `build` não geram release nem aparecem nas notas. Tipos, escopos, exemplos e como corrigir uma mensagem que já entrou na `main` estão no [CONTRIBUTING.md](../CONTRIBUTING.md).
2. **A cada push na `main`**, o workflow mantém aberto um PR chamado `chore: release X.Y.Z`, com o número calculado, o CHANGELOG e os arquivos da seção 2 atualizados. Commits novos na `main` atualizam o mesmo PR.
3. **Fazer o merge desse PR é lançar a versão.** O workflow cria a tag `vX.Y.Z` e a release no GitHub com as notas do CHANGELOG.
4. **Implantar** é rodar a pipeline do repositório de deploy (`docs/azure.md`) — de preferência apontando para a tag (`refs/tags/vX.Y.Z`), e não para a ponta da `main`. Só assim as imagens ganham também a tag da versão no registro.

Não há pressa em fazer o merge do PR de release: ele pode acumular várias funcionalidades e sair quando fizer sentido implantar.

### Ajustar as notas antes de lançar

O texto do CHANGELOG vem das mensagens de commit. Para corrigir uma entrada, edite o arquivo **no próprio PR de release**, logo antes do merge — o release-please reescreve o PR a cada push na `main`, então uma edição feita antes de outro commit entrar se perde.

O que não deve aparecer nas notas — como a área que não tem link no menu — vai em commit `chore:`, que não entra no CHANGELOG.

### Forçar um número

Um commit com o rodapé `Release-As: 3.0.0` faz o próximo PR de release usar esse número.

## 4. Configuração do repositório

* **Settings → Actions → General → Workflow permissions:** "Allow GitHub Actions to create and approve pull requests" precisa estar marcado, senão o workflow não consegue abrir o PR de release.
* **CI no PR de release (opcional):** PR aberto com o `GITHUB_TOKEN` não dispara outros workflows — é uma regra do GitHub para evitar laço. Para o CI rodar nele, crie um token de granularidade fina com *Contents*, *Pull requests* e *Issues* em escrita neste repositório (*Issues* porque o release-please cria e aplica as etiquetas `autorelease: …`) e grave-o como secret `RELEASE_PLEASE_TOKEN`; o workflow o usa quando existe. O token tem validade: quando vencer, o workflow falha até o secret ser trocado — ou apague o secret, e ele volta ao `GITHUB_TOKEN`.

## 5. Ponto de partida

As versões 1.0 a 2.0 existem só como marcos do [roadmap](roadmap.md). A tag `v2.0.0` marca o commit que encerrou a 2.0 (implantação no Azure), e `v2.1.0` é a primeira release feita por este processo. O `bootstrap-sha` em `release-please-config.json` só vale até a primeira release existir; depois dela, o release-please parte sempre da última tag.
