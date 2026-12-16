# ApisField API

API REST que serve a app Android [ApisField](https://github.com/aluno27454/ApisField): autenticação, apiários, colmeias e leituras dos sensores, alertas e visitas com fotografias.

Trabalho prático de **Desenvolvimento de Aplicações Móveis**, Licenciatura em Engenharia Informática, Universidade Politécnica de Tomar, 2026/27. A API dá suporte à app e não é avaliada. Os dados iniciais são fictícios, mas plausíveis (região de Tomar).

## Tecnologia

- ASP.NET Core (.NET 10), controllers
- Entity Framework Core + SQLite
- Autenticação JWT (Bearer)
- xUnit + `WebApplicationFactory` para testes de integração
- Alojamento: Azure App Service (Linux, B1, Always On)

## Como correr

```bash
dotnet run --project ApisField.Api        # http://localhost:5000
dotnet test                               # testes
```

A base de dados SQLite é criada e preenchida no primeiro arranque.

### Chave dos tokens

Os tokens JWT são assinados com a chave `Jwt:Key` (pelo menos 32 caracteres). Em desenvolvimento vem de `appsettings.Development.json`; em produção define-se na variável de ambiente `Jwt__Key` (no Azure, em **Definições → Variáveis de ambiente**). Sem chave, a API não arranca.

### Fotografias

As fotografias ficam em disco, na pasta `Photos:Path` (por omissão, `ApisField.Api/fotos`). No Azure, definir `Photos__Path` para uma pasta dentro de `/home`, a única que sobrevive a um reinício.

## Publicar no Azure

A API está em <https://apisfield-api.azurewebsites.net> (App Service Linux, plano B1, Sweden Central). Precisa da [Azure CLI](https://learn.microsoft.com/cli/azure/install-azure-cli) com a sessão iniciada (`az login`).

### Publicar uma versão nova

Na raiz do repositório, com a `main` atualizada:

```bash
rm -rf publish api.zip
dotnet publish ApisField.Api -c Release -o publish
rm publish/appsettings.Development.json
(cd publish && zip -qr ../api.zip .)
az webapp deploy -g apisfield -n apisfield-api --src-path api.zip --type zip
curl https://apisfield-api.azurewebsites.net/api/health      # {"status":"ok"}
```

No Windows, no PowerShell 7 (`pwsh`):

```powershell
Remove-Item publish, api.zip -Recurse -Force -ErrorAction SilentlyContinue
dotnet publish ApisField.Api -c Release -o publish
Remove-Item publish/appsettings.Development.json
Compress-Archive -Path publish/* -DestinationPath api.zip
az webapp deploy -g apisfield -n apisfield-api --src-path api.zip --type zip
```

Não usar o `Compress-Archive` do Windows PowerShell 5.1: pode gravar os caminhos com `\`, que o Linux do Azure não trata como pastas.

Os dados mantêm-se, porque ficam em `/home/data`, fora da pasta da aplicação. Não há migrações: se as entidades mudarem, a base de dados tem de ser apagada para ser criada de novo, e perdem-se os dados.

### Criar de raiz

```bash
az group create -n apisfield -l swedencentral
az appservice plan create -g apisfield -n apisfield-plan --is-linux --sku B1 -l swedencentral
az webapp create -g apisfield -p apisfield-plan -n apisfield-api --runtime "DOTNETCORE:10.0" --https-only true
az webapp config set -g apisfield -n apisfield-api --always-on true --ftps-state Disabled \
  --min-tls-version 1.2 --generic-configurations '{"healthCheckPath":"/api/health"}'
az webapp config appsettings set -g apisfield -n apisfield-api -o none --settings \
  ASPNETCORE_ENVIRONMENT=Production \
  "ConnectionStrings__Default=Data Source=/home/data/apisfield.db" \
  Photos__Path=/home/data/fotos \
  Jwt__Key="$(openssl rand -base64 48)" \
  Seed__AdminPassword="<palavra-passe do admin>" \
  Seed__UserPassword="<palavra-passe dos apicultores>"
```

As palavras-passe só são usadas quando a base de dados é criada; mudar as definições depois não altera as contas. O plano B1 é cobrado enquanto existir. Para apagar tudo: `az group delete -n apisfield`.

## Utilizadores iniciais

| Email | Palavra-passe (só em desenvolvimento) | Papel |
|---|---|---|
| admin@apisfield.pt | Admin2026! | admin |
| andre@apisfield.pt | Abelha2026! | apicultor (4 colmeias) |
| samuel@apisfield.pt | Abelha2026! | apicultor (2 colmeias) |

No Azure, as palavras-passe são outras: vêm das definições `Seed__AdminPassword` e `Seed__UserPassword` e não estão no repositório, que é público. Em desenvolvimento vêm de `appsettings.Development.json`.

## Documentação

- [Contrato da API](docs/CONTRATO.md): modelos JSON, rotas, validações e códigos de erro

## Autores

André Vassalo ([@aluno27454](https://github.com/aluno27454)) · Samuel Ponte ([@SamuelPonte](https://github.com/SamuelPonte))
