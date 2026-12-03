# Como contribuir

## Mensagens de commit

O repositório segue [Conventional Commits](https://www.conventionalcommits.org/pt-br/v1.0.0/). Não é só estilo: a versão da próxima release e o [CHANGELOG.md](CHANGELOG.md) são calculados a partir das mensagens (ver [docs/versionamento.md](docs/versionamento.md)). Uma mensagem fora do padrão não entra nas notas, e um tipo errado sobe o número errado.

### Formato

```
tipo(escopo): descrição curta

Corpo opcional: o porquê da mudança.

Rodapés opcionais
```

* **Em inglês**, como o código. A descrição fica no imperativo, com inicial minúscula e sem ponto final, em até uns 72 caracteres: `add SLA settings management`, e não `Added SLA settings.`.
* **A descrição vai para as notas da release** como está escrita. Descreva o que muda para quem usa, não como foi feito.
* **Um assunto por commit.** Um commit que corrige um bug e traz uma funcionalidade vira uma linha só nas notas, e com o tipo de um dos dois.

### Tipos

| Tipo | Quando | Versão | Nas notas |
| --- | --- | --- | --- |
| `feat` | funcionalidade nova para quem usa ou instala | MINOR | Novidades |
| `fix` | correção de comportamento errado | PATCH | Correções |
| `perf` | melhora de desempenho sem mudar comportamento | PATCH | Desempenho |
| `revert` | desfaz um commit anterior | PATCH | Reversões |
| `refactor` | reorganização de código sem efeito visível | — | não |
| `test` | só testes | — | não |
| `docs` | só documentação | — | não |
| `build` | dependências, Dockerfile, build | — | não |
| `ci` | workflows do GitHub Actions | — | não |
| `chore` | manutenção, e tudo o que não deve aparecer nas notas | — | não |

Os quatro primeiros abrem (ou atualizam) o PR de release. Os outros entram na release seguinte sem aparecer nas notas.

Atualização de dependência com correção de segurança que importa para quem instala é `fix(deps): …`, não `build`.

### Escopo

Opcional, em minúsculas, e aparece em negrito nas notas. Use a área do sistema que muda:

`tickets`, `sla`, `comments`, `attachments`, `dashboard`, `notifications`, `email`, `import`, `auth`, `users`, `categories`, `holidays`, `settings`, `deploy`, `deps`.

Escopo novo é bem-vindo quando nenhum desses descreve a mudança. Sem escopo também vale.

### Mudança que quebra (MAJOR)

Marque com `!` depois do tipo, ou com o rodapé `BREAKING CHANGE:` explicando o que fazer:

```
feat(email)!: read mailbox credentials from Key Vault

BREAKING CHANGE: set Email__KeyVaultUri before updating; the client secret
saved in the database is no longer read.
```

Aqui MAJOR significa **a atualização exige ação manual de quem instala** (variável nova obrigatória, configuração renomeada, migration com passo à mão). Contrato interno da API que só o próprio SPA consome não é motivo de `!`, porque os dois saem juntos. Ver [docs/versionamento.md](docs/versionamento.md), seção 1.

### Rodapés

| Rodapé | Para quê |
| --- | --- |
| `BREAKING CHANGE: …` | mudança que quebra, com o que fazer |
| `Release-As: 3.0.0` | força o número da próxima release |
| `Refs: #123` | liga o commit a uma issue |
| `Co-Authored-By: Nome <e-mail>` | coautoria |

### Exemplos

```
feat(tickets): assign the technician directly from the ticket card
fix(tickets): keep the current page when the search box loses focus unchanged
perf(dashboard): aggregate the period chart in a single query
docs: describe the release process
chore: bump test dependencies
```

## Pull requests

* **Merge commit** (o padrão hoje): cada commit da branch entra na `main` e é lido pelo release-please, então **todos** precisam seguir o padrão. A mensagem `Merge pull request #n …` é ignorada.
* **Squash:** o título do PR vira a mensagem do commit. Então o título precisa seguir o padrão, e os commits da branch tanto faz.
* **Mensagem errada já na `main`:** edite a descrição do PR que fez o merge e acrescente o bloco abaixo. O release-please passa a ler esse texto no lugar dos commits do PR, e o próximo PR de release sai corrigido.

  ```
  BEGIN_COMMIT_OVERRIDE
  feat(tickets): assign the technician directly from the ticket card
  fix(tickets): show the update date when sorting by recently updated
  END_COMMIT_OVERRIDE
  ```

## Antes de abrir o PR

Os comandos estão no [CLAUDE.md](CLAUDE.md), seção "Comandos". O CI roda typecheck, lint, testes de unidade e de integração e o ponta a ponta. Mudança de regra de negócio atualiza o documento correspondente na mesma alteração (tabela "Documentação" do CLAUDE.md).
