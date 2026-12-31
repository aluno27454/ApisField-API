# Contrato da API

Este é o contrato entre a API e a app Android. Qualquer alteração às rotas ou aos modelos atualiza este documento no mesmo pull request.

## Convenções

- Todas as rotas começam por `/api`.
- JSON em **camelCase**. Datas em ISO 8601, em **UTC** (`2026-11-13T10:57:00Z`). IDs inteiros.
- Autenticação: header `Authorization: Bearer <token>` em todas as rotas, exceto `GET /api/health`, `POST /api/auth/register` e `POST /api/auth/login`. Os tokens são válidos durante 30 dias.
- Mensagens de erro e textos gerados (alertas) em português de Portugal (AO90).

### Códigos de estado

| Código | Significado |
|---|---|
| 200 / 201 / 204 | Sucesso |
| 400 | Validação falhou: `ValidationProblemDetails`, com os erros por campo em `errors` |
| 401 | Sem token, token inválido ou expirado |
| 404 | Não existe, **ou é de outro utilizador**. Apiários, colmeias e visitas alheios devolvem 404, para não revelar que existem |
| 409 | Conflito: email já registado, ou apagar um apiário que ainda tem colmeias |

## Modelos

```
User         { id, name, email, role: "user" | "admin" }
AuthResult   { token, user: User }

Apiary       { id, name, label, latitude, longitude, ownerId, hiveCount,
               status: "healthy" | "warning" | "danger" | "offline" | null }   // null sem colmeias

HiveLocation { latitude, longitude, label }                        // as do apiário
HiveSensors  { tempInterior, tempExterior, humidity, weight, co2 (null no modelo starter),
               battery, signal, waspDetected }
Hive         { id, name, model: "starter" | "pro",
               status: "healthy" | "warning" | "danger" | "offline",
               apiaryId, apiaryName, location: HiveLocation, sensors: HiveSensors,
               lastUpdate, ownerId }                               // ownerId = dono do apiário

SensorReading { label ("Seg".."Dom"), date ("2026-11-13"), value }   // value 0 = sem dados
HiveHistory   { temperature: SensorReading[7], weight: SensorReading[7],
                co2: SensorReading[] }                              // co2 vazio no modelo starter

Alert  { id, hiveId, hiveName, type: "wasp" | "temperature" | "weight" | "battery" | "signal" | "co2",
         severity: "warning" | "danger", message, timestamp, read }

Visit  { id, hiveId, hiveName, date, queenSeen, broodLevel: "fraca" | "media" | "forte",
         temperament: "calma" | "nervosa" | "agressiva", treatment?, notes?,
         latitude?, longitude?, photoIds: int[], authorId }
```

## Apiários

Um apiário é um terreno com várias colmeias lado a lado. O GPS do telemóvel tem 5 a 15 m de erro e as colmeias de um apiário estão a 1–2 m umas das outras, por isso a app identifica o **apiário** pelo GPS e o apicultor escolhe a colmeia. As colmeias não têm coordenadas próprias: a `location` de uma colmeia é a do apiário onde está.

Cada colmeia pertence a um apiário, e o dono da colmeia é o dono do apiário. Ao criar ou editar uma colmeia, o `apiaryId` tem de ser de um apiário do próprio utilizador; caso contrário, 400 no campo `apiaryId` (a mesma resposta para um apiário que não existe). O admin pode criar colmeias em qualquer apiário, e a colmeia fica do dono desse apiário, mas não pode mudar uma colmeia para um apiário de outro dono. Um apiário com colmeias não se apaga (409): primeiro apagam-se as colmeias ou mudam-se para outro apiário.

## Estado e alertas

O estado de uma colmeia é calculado a partir das leituras:

| Estado | Condição |
|---|---|
| `danger` | Vespa detetada **ou** temperatura interior > 37 °C |
| `warning` | CO₂ > 3500 ppm (só no modelo Pro), bateria < 20 % **ou** sinal < 30 % |
| `offline` | Sem leituras há mais de 2 horas |
| `healthy` | Nenhuma das anteriores |

O estado de um apiário é o pior entre as suas colmeias, por esta ordem: `danger`, `warning`, `offline`, `healthy`. Um apiário sem colmeias tem `status` null.

Cada limiar ultrapassado gera um `Alert`, sem duplicar enquanto a condição se mantiver. Se a condição passar e voltar, gera um alerta novo. Os alertas são gerados quando a app pede `GET /api/alerts`, com a leitura desse instante. Gravidade: `danger` para `wasp` e `temperature`, `warning` para `co2`, `battery` e `signal`. O tipo `weight` fica reservado: o contrato não define um limiar para o peso, por isso ainda não é gerado.

Nenhuma colmeia tem hardware real, nem as criadas na app nem as dos dados iniciais. As leituras são simuladas por uma função determinística: o id da colmeia serve de semente e os valores variam com a hora do dia, pouco, em torno dos valores de referência de cada colmeia. Por isso, `lastUpdate` é sempre o instante do pedido e nenhuma colmeia fica `offline`; o estado só existe para o caso de haver hardware real.

O histórico (`HiveHistory`) tem um valor por dia, dos últimos 7 dias, do mais antigo para hoje: a leitura do meio-dia (UTC) ou, hoje antes do meio-dia, a de agora. `temperature` é a temperatura interior. Os dias antes do registo da colmeia têm `value` 0.

## Envios repetidos

Se a app enviar uma visita ou uma fotografia e a resposta se perder, tem de a enviar outra vez. Para não ficar repetida, a app cria um UUID quando a grava no telemóvel e manda-o como `clientId` em todas as tentativas: nas visitas, no corpo; nas fotografias, no endereço, porque o corpo é a imagem. É opcional: sem ele, cada envio cria um registo novo.

| | Visita | Fotografia |
|---|---|---|
| Único por | Autor | Visita |
| `clientId` novo | 201 com a `Visit` criada | 201 `{ id }` |
| `clientId` já usado | 200 com a `Visit` que existe, sem a alterar | 200 com o `{ id }` da que existe, mesmo que a visita já tenha 5 |

O pedido repetido é validado como o primeiro, por isso tem de ir completo. Se a visita ou a fotografia tiver sido apagada entretanto, o `clientId` volta a contar como novo. O `clientId` não aparece nas respostas.

## Rotas

| Método | Rota | Corpo | Resposta |
|---|---|---|---|
| GET | `/api/health` | — | 200 `{ "status": "ok" }` |
| POST | `/api/auth/register` | `{ name, email, password }` | 201 `AuthResult` · 409 |
| POST | `/api/auth/login` | `{ email, password }` | 200 `AuthResult` · 401 |
| GET | `/api/me` | — | `User` |
| GET | `/api/apiaries` | — | `Apiary[]` do utilizador (o admin vê todos) |
| GET | `/api/apiaries/{id}` | — | `Apiary` |
| POST | `/api/apiaries` | `{ name, label, latitude, longitude }` | 201 `Apiary` |
| PUT | `/api/apiaries/{id}` | igual ao POST | `Apiary` |
| DELETE | `/api/apiaries/{id}` | — | 204 · 409 se ainda tiver colmeias |
| GET | `/api/hives?apiaryId=` | — | `Hive[]` do utilizador (o admin vê todas); `apiaryId` é opcional (404 se o apiário for de outro utilizador) |
| GET | `/api/hives/{id}` | — | `Hive` |
| GET | `/api/hives/{id}/history` | — | `HiveHistory` |
| POST | `/api/hives` | `{ name, model, apiaryId }` | 201 `Hive` |
| PUT | `/api/hives/{id}` | igual ao POST | `Hive` |
| DELETE | `/api/hives/{id}` | — | 204; apaga também as visitas, as fotos e os alertas |
| GET | `/api/alerts` | — | `Alert[]`, do mais recente para o mais antigo |
| PATCH | `/api/alerts/{id}/read` | — | `Alert` |
| PATCH | `/api/alerts/read-all` | — | 204 |
| GET | `/api/visits?hiveId=` | — | `Visit[]`, do mais recente para o mais antigo; `hiveId` é opcional (404 se a colmeia for de outro utilizador) |
| GET | `/api/visits/{id}` | — | `Visit` |
| POST | `/api/hives/{hiveId}/visits` | `{ date, queenSeen, broodLevel, temperament, treatment, notes, latitude, longitude, clientId }` | 201 `Visit` · 200 se o envio for repetido (ver [Envios repetidos](#envios-repetidos)) |
| PUT | `/api/visits/{id}` | igual ao POST; o `clientId` é ignorado | `Visit` |
| DELETE | `/api/visits/{id}` | — | 204 |
| POST | `/api/visits/{id}/photos?clientId=` | corpo binário `image/jpeg` | 201 `{ id }` · 200 se o envio for repetido (ver [Envios repetidos](#envios-repetidos)) |
| GET | `/api/photos/{id}` | — | `image/jpeg` |
| DELETE | `/api/photos/{id}` | — | 204 |

## Validação (400)

| Campo | Regra |
|---|---|
| `name` | 2–60 caracteres |
| `email` | Formato válido, até 120 caracteres |
| `password` | Pelo menos 8 caracteres, com pelo menos uma letra e um dígito |
| `model` | `starter` ou `pro` |
| `apiaryId` (colmeia) | Obrigatório; um apiário do utilizador |
| `latitude` / `longitude` | Obrigatórias no apiário, opcionais na visita. Entre −90 e 90 / entre −180 e 180 |
| `label` | Até 100 caracteres |
| `date` (visita) | No máximo 5 minutos no futuro |
| `broodLevel` / `temperament` | Valores do contrato |
| `treatment` | Até 200 caracteres |
| `notes` | Até 500 caracteres |
| `clientId` | Opcional; um UUID com hífenes (`0f8fad5b-d9cb-469f-a165-70867728950e`) |
| Fotos | JPEG, até 2 MB; no máximo 5 por visita. O erro vem no campo `photo` |
