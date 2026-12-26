# lkd-acesso-dados-7-net — Acesso a dados no MongoDB com o MongoDB.Driver (ASP.NET Core 10)

[![CI](https://github.com/LeaoSomogyi/lkd-acesso-dados-7-net/actions/workflows/ci.yml/badge.svg)](https://github.com/LeaoSomogyi/lkd-acesso-dados-7-net/actions/workflows/ci.yml)

![.NET 10](https://img.shields.io/badge/.NET-10-512BD4?logo=dotnet&logoColor=white)
![C# 14](https://img.shields.io/badge/C%23-14-239120?logo=csharp&logoColor=white)
![ASP.NET Core 10](https://img.shields.io/badge/ASP.NET%20Core-10%20MVC%20%2B%20Controllers-512BD4)
![MongoDB.Driver 3.14](https://img.shields.io/badge/MongoDB.Driver-3.14.2-47A248?logo=mongodb&logoColor=white)
![MongoDB 8](https://img.shields.io/badge/MongoDB-8-47A248?logo=mongodb&logoColor=white)
![k6](https://img.shields.io/badge/k6-load%20test-7D64FF?logo=k6&logoColor=white)
![License: MIT](https://img.shields.io/badge/License-MIT-yellow.svg)

Este repositório faz parte da série **"ASP.NET Core vs Spring Boot"** que publico no LinkedIn. A ideia **não** é eleger
um vencedor, e sim mostrar os pontos fortes de cada stack implementando **exatamente o mesmo contrato HTTP e o mesmo
documento no banco** dos dois lados. Este é o **post #7: acesso a dados no MongoDB**.

- **O Spring Data escreve o repositório por você.** Uma interface com `findTop20ByStockLessThanOrderByStockAscIdAsc` vira
  consulta, `Pageable` vira paginação, `@Version` vira concorrência otimista e `@CreatedDate` vira auditoria.
- **O MongoDB.Driver deixa o repositório com você, e o compilador confere tudo.** Filtro, valor, update e até a agregação
  são expressões C#: renomeou uma propriedade ou trocou um tipo, não compila.

Repos:

- Este repo (.NET 10): <https://github.com/LeaoSomogyi/lkd-acesso-dados-7-net>
- Repo irmão (Java 25 / Spring Boot 4.2 / Spring Data MongoDB): <https://github.com/LeaoSomogyi/lkd-acesso-dados-7-java>
- Repo central da série: <https://github.com/LeaoSomogyi/lkd-java-vs-net-posts>

---

## Sumário

1. [O que este repo demonstra](#1-o-que-este-repo-demonstra)
2. [Arquitetura](#2-arquitetura)
3. [Como rodar](#3-como-rodar)
4. [Tour pelo código](#4-tour-pelo-código)
5. [Do método à consulta](#5-do-método-à-consulta)
6. [Paginação: as regras do Spring, à mão](#6-paginação-as-regras-do-spring-à-mão)
7. [Duas requisições, a mesma versão](#7-duas-requisições-a-mesma-versão)
8. [Por que não ler, somar e gravar?](#8-por-que-não-ler-somar-e-gravar)
9. [Documentos antigos sem version](#9-documentos-antigos-sem-version)
10. [Pegadinhas](#10-pegadinhas)
11. [Lado a lado com o Spring Data MongoDB](#11-lado-a-lado-com-o-spring-data-mongodb)
12. [O que o .NET não tem pronto (e tudo bem)](#12-o-que-o-net-não-tem-pronto-e-tudo-bem)
13. [E o EF Core?](#13-e-o-ef-core)
14. [Testes](#14-testes)
15. [Performance (k6)](#15-performance-k6)
16. [Estrutura de pastas](#16-estrutura-de-pastas)
17. [Licença](#17-licença)

---

## 1. O que este repo demonstra

1. **Repositório** escrito à mão sobre `IMongoCollection<T>`, um método por consulta.
2. **Paginação com total** (`page`, `size`, `sort`), com as mesmas regras e o mesmo JSON do Spring Data.
3. **Busca dinâmica** com `Builders<Product>.Filter`: cada parâmetro presente acrescenta um filtro.
4. **Agregação em LINQ**: `GroupBy` + `Select` viram `$group` + `$project`, com o arredondamento feito no banco.
5. **Concorrência otimista**: o PUT leva a `version` que o cliente leu, e a versão velha é um 409.
6. **Atualização atômica** do estoque, sem ler antes de gravar.
7. **Índices** declarados com expressões tipadas e criados no startup.
8. **Auditoria** (`createdAt`, `updatedAt`) com `TimeProvider`.

Herdado dos posts anteriores: validação e erros em ProblemDetails (explicados no
[post #6](https://github.com/LeaoSomogyi/lkd-validacao-erros-6-net)), correlation id, API key, Swagger/OpenAPI nativo e k6.

O documento gravado, idêntico ao do Java:

```text
{ _id: ObjectId, name: string, sku: string, price: decimal128, stock: int32,
  createdAt: date, updatedAt: date, version: int64 }
```

## 2. Arquitetura

```mermaid
flowchart LR
    Client(["Cliente HTTP"]) --> PC["ProductsController"]
    PC --> PRP["PageRequestParser<br/>page, size, sort"]
    PC --> PS["ProductService<br/>datas, 404 ou 409"]
    PS --> IR["IProductRepository"]
    IR --> MR["MongoProductRepository<br/>executa"]
    MR --> PQ["ProductQueries<br/>filtros, updates e LINQ"]
    MR --> DB[("MongoDB lkd.products<br/>sku_unique, price_asc")]
    II["IndexInitializer<br/>no startup"] --> DB
```

O `ProductQueries` só **descreve** as consultas; quem as executa é o `MongoProductRepository`. Por isso os testes conseguem
conferir o BSON de cada uma sem Mongo nenhum.

## 3. Como rodar

**Pré-requisito: só Docker** (com Docker Compose v2).

```bash
docker compose up --build
```

- API: <http://localhost:8082>
- **Swagger UI: <http://localhost:8082/swagger>** (documento em <http://localhost:8082/openapi/v1.json>)
- MongoDB em `localhost:27017`. Porta ocupada? `MONGO_PORT=27018 docker compose up --build`
- API key: `lkd-demo-key` (troque com `API_KEY=minha-chave docker compose up --build`)

> Sem Docker, com o .NET 10 SDK e um Mongo local: `dotnet run --project src/Lkd.AcessoDados.Api`. O Mongo precisa estar
> no ar **antes** do app, porque os índices são criados no startup.

### Testando pelo Swagger

1. Abra <http://localhost:8082/swagger> e clique em **Authorize**.
2. Informe `lkd-demo-key`, confirme e feche a janela.
3. Em **POST /api/products**, **Try it out** → **Execute**. Depois faça dois PUTs com a mesma `version`: o segundo é um 409.

### Todos os endpoints, com `curl`

```bash
BASE=http://localhost:8082
KEY='X-Api-Key: lkd-demo-key'
CT='Content-Type: application/json'

curl -s $BASE/health

# Criar (201): nasce com version 0 e createdAt == updatedAt. Guarde o id.
ID=$(curl -s -X POST $BASE/api/products -H "$CT" -H "$KEY" \
  -d '{"name":"Teclado","sku":"KB-001","price":199.90,"stock":10}' | jq -r .id)

# Buscar por id, por SKU, e os produtos com estoque abaixo de 20
curl -s $BASE/api/products/$ID
curl -s $BASE/api/products/by-sku/KB-001
curl -s "$BASE/api/products/low-stock?threshold=20"

# Paginação
curl -s "$BASE/api/products"                                   # página 0, 20 itens, por id
curl -s "$BASE/api/products?page=1&size=5&sort=price,desc"
curl -s "$BASE/api/products?sort=price,name,desc"              # a direção vale para os dois campos
curl -s "$BASE/api/products?sort=price,desc&sort=name"         # price desc, name asc
curl -s "$BASE/api/products?size=500"                          # vira 100, sem erro
curl -s "$BASE/api/products?page=-1&size=abc"                  # vira página 0, 20 itens
curl -s "$BASE/api/products?sort=preco"                        # 400, errors.sort

# Busca dinâmica: tudo é opcional e se soma
curl -s "$BASE/api/products/search?q=tecl&minPrice=50&maxPrice=500&inStock=true&sort=price,desc"
curl -s "$BASE/api/products/search?minPrice=-1"                # 400, errors.minPrice

# Agregação na coleção inteira
curl -s $BASE/api/products/stats

# Concorrência otimista: o primeiro PUT dá 200 (version 1); o segundo, com a mesma version, 409
curl -s -X PUT $BASE/api/products/$ID -H "$CT" -H "$KEY" \
  -d '{"name":"Teclado 2","sku":"KB-001","price":149.90,"stock":5,"version":0}'
curl -s -X PUT $BASE/api/products/$ID -H "$CT" -H "$KEY" \
  -d '{"name":"Teclado 3","sku":"KB-001","price":139.90,"stock":5,"version":0}'

# Movimento de estoque: 200, e depois 409 (não há 1000 em estoque)
curl -s -X POST $BASE/api/products/$ID/stock-movements -H "$CT" -H "$KEY" -d '{"delta":-3}'
curl -s -X POST $BASE/api/products/$ID/stock-movements -H "$CT" -H "$KEY" -d '{"delta":-1000}'

# Excluir (204)
curl -s -i -X DELETE $BASE/api/products/$ID -H "$KEY"
```

O [`scripts/smoke.sh`](scripts/smoke.sh) confere o contrato inteiro e é o mesmo arquivo, byte a byte, do repo Java:
`BASE_URL=http://localhost:8082 ./scripts/smoke.sh`.

## 4. Tour pelo código

| Peça | Arquivo | O que faz |
|---|---|---|
| 1 | [`Repositories/IProductRepository.cs`](src/Lkd.AcessoDados.Api/Repositories/IProductRepository.cs) · [`MongoProductRepository.cs`](src/Lkd.AcessoDados.Api/Repositories/MongoProductRepository.cs) | O repositório, um método por operação |
| 1 a 6 | [`Repositories/ProductQueries.cs`](src/Lkd.AcessoDados.Api/Repositories/ProductQueries.cs) | **O coração do post:** filtros, updates, ordenação e a agregação |
| 2 | [`Paging/PageRequestParser.cs`](src/Lkd.AcessoDados.Api/Paging/PageRequestParser.cs) | O resolver de `Pageable` do Spring, à mão |
| 2 | [`Paging/ProductSort.cs`](src/Lkd.AcessoDados.Api/Paging/ProductSort.cs) | Lista branca do `sort` e desempate por `_id` |
| 2 | [`Paging/Page.cs`](src/Lkd.AcessoDados.Api/Paging/Page.cs) · [`Dtos/PagedResponse.cs`](src/Lkd.AcessoDados.Api/Dtos/PagedResponse.cs) | Quando o `count` é dispensável, e o envelope do JSON |
| 3 | [`Repositories/RegexEscaper.cs`](src/Lkd.AcessoDados.Api/Repositories/RegexEscaper.cs) | O `q` vira texto literal na regex |
| 3 | [`Web/ModelBindingExtensions.cs`](src/Lkd.AcessoDados.Api/Web/ModelBindingExtensions.cs) | Faz o `?minPrice=19,90` ser erro, e não 1990 |
| 4 | [`Domain/ProductStats.cs`](src/Lkd.AcessoDados.Api/Domain/ProductStats.cs) | O alvo do `Select` da agregação |
| 5 e 6 | [`Services/ProductService.cs`](src/Lkd.AcessoDados.Api/Services/ProductService.cs) | Decide entre 404 e 409 quando nada casou |
| 5 e 6 | [`Domain/VersionConflictException.cs`](src/Lkd.AcessoDados.Api/Domain/VersionConflictException.cs) · [`StockMovementRejectedException.cs`](src/Lkd.AcessoDados.Api/Domain/StockMovementRejectedException.cs) | Os 409 novos |
| 7 | [`Repositories/IndexInitializer.cs`](src/Lkd.AcessoDados.Api/Repositories/IndexInitializer.cs) | `sku_unique` e `price_asc` no startup |
| 8 | [`Services/ProductService.cs`](src/Lkd.AcessoDados.Api/Services/ProductService.cs) | `createdAt` e `updatedAt` saem do `TimeProvider` |
| extra | [`Web/GlobalExceptionHandler.cs`](src/Lkd.AcessoDados.Api/Web/GlobalExceptionHandler.cs) | Exceção de domínio → ProblemDetails |

## 5. Do método à consulta

| Método | No .NET (escrito) | No Java | O que chega ao Mongo |
|---|---|---|---|
| Por SKU | `Find(p => p.Sku == sku)` + `Sort` | `findFirstBySkuOrderByIdAsc` (só a assinatura) | `find({ sku: "KB-001" }).sort({ _id: 1 }).limit(1)` |
| Estoque baixo | `Find(p => p.Stock < threshold)` + `Sort` + `Limit` | `findTop20ByStockLessThanOrderByStockAscIdAsc` (só a assinatura) | `find({ stock: { $lt: 5 } }).sort({ stock: 1, _id: 1 }).limit(20)` |
| Página | `Find` + `Sort` + `Skip` + `Limit` + `CountDocumentsAsync` | `findAll(Pageable)` (pronto) | `find({}).sort({ price: -1, _id: 1 }).skip(20).limit(20)` e a contagem |
| Busca | `Filter.Regex(...) & Filter.Gte(p => p.Price, min)` | `Criteria.where(Product::getPrice).gte(min)` | `find({ name: /tecl/i, price: { $gte: 50, $lte: 500 }, stock: { $gt: 0 } })` |
| Estatísticas | LINQ `GroupBy` + `Select` | `@Aggregation` (texto) | `aggregate([ { $group }, { $project } ])`, abaixo |
| PUT | `FindOneAndUpdateAsync` com filtro por versão | `save()` + `@Version` (pronto) | `findAndModify` com `{ _id, version }` (no Java, um update com o mesmo filtro) |
| Movimento | `FindOneAndUpdateAsync` com filtro condicional | `mongoTemplate.findAndModify` | `findAndModify` com `$inc: { stock, version }` |

A agregação inteira é C#:

```csharp
products
    .GroupBy(_ => 1)
    .Select(g => new ProductStats
    {
        Count = g.Count(),
        TotalStock = g.Sum(p => (long)p.Stock),
        AvgPrice = Math.Round(g.Average(p => p.Price), 2),
        MinPrice = g.Min(p => p.Price),
        MaxPrice = g.Max(p => p.Price),
    });
```

E o driver traduz para:

```javascript
[
  { $group: { _id: 1, __agg0: { $sum: 1 }, __agg1: { $sum: { $toLong: "$stock" } }, __agg2: { $avg: "$price" },
              __agg3: { $min: "$price" }, __agg4: { $max: "$price" } } },
  { $project: { count: "$__agg0", totalStock: "$__agg1", avgPrice: { $round: ["$__agg2", 2] },
                minPrice: "$__agg3", maxPrice: "$__agg4", _id: 0 } }
]
```

Os nomes `__agg0`, `__agg1`... são do driver; os do contrato aparecem no `$project`.

**Por que `Builders` na busca e LINQ na agregação?** Os dois são tipados. O filtro do `Builders` serve ao mesmo tempo para o
`find` e para o `count` da página. Na agregação, o `GroupBy` em LINQ se lê melhor que o pipeline montado estágio a estágio.

### Vendo as consultas de verdade

O driver publica um evento antes de cada comando. Com `Mongo__LogCommands=true`, este repo escreve cada um no log:

```bash
docker compose up -d --wait mongo
docker compose stop app
docker compose run --rm --service-ports -e Mongo__LogCommands=true app
```

No Java, o equivalente é `logging.level.org.springframework.data.mongodb.core.MongoTemplate=DEBUG`.

## 6. Paginação: as regras do Spring, à mão

No Spring, declarar um parâmetro `Pageable` já resolve tudo isto. Aqui é o
[`PageRequestParser`](src/Lkd.AcessoDados.Api/Paging/PageRequestParser.cs), escrito a partir do código-fonte do Spring Data:

| Entrada | Resultado |
|---|---|
| `page` ausente, vazio, `abc` ou negativo | 0 |
| `size` ausente, vazio, `abc` ou menor que 1 | 20 |
| `size=500` | 100, sem erro |
| `page` além do fim | `content` vazio, com os totais certos |
| `sort=price,name,desc` | os dois campos em ordem decrescente |
| `sort=price,desc&sort=name` | `price` desc, depois `name` asc |
| `sort=price,DESC` | a direção não diferencia maiúsculas |
| `sort=` ou `sort=,` | o padrão, `id` asc |
| `sort=price,sideways` | 400: `sideways` não é direção, então é tratado como campo |
| campo fora de `createdAt, id, name, price, stock` | 400 com `errors.sort` |

```json
{
  "content": [ { "id": "...", "name": "Teclado", "...": "..." } ],
  "page": { "size": 20, "number": 0, "totalElements": 53, "totalPages": 3 }
}
```

**O `count` nem sempre acontece.** Se a página veio incompleta, ela é a última, e o total sai de uma conta. O Spring tem essa
regra pronta no `PageableExecutionUtils`; aqui é o `PageTotals.ResolveAsync`.

## 7. Duas requisições, a mesma versão

Ana e Bruno abrem o mesmo produto e salvam. Sem a `version`, a alteração da Ana sumiria sem ninguém perceber.

```mermaid
sequenceDiagram
    autonumber
    participant A as Ana
    participant B as Bruno
    participant API as API
    participant M as MongoDB

    A->>API: GET produto
    API-->>A: version 0
    B->>API: GET produto
    API-->>B: version 0
    A->>API: PUT com version 0
    API->>M: findAndModify onde _id e version = 0
    M-->>API: documento com version 1
    API-->>A: 200, version 1
    B->>API: PUT com version 0
    API->>M: findAndModify onde _id e version = 0
    M-->>API: nada casou
    API->>M: o produto existe?
    M-->>API: existe, na version 1
    API-->>B: 409 Version conflict, expectedVersion 0
    Note over B: relê o produto e decide o que fazer
```

No Spring, `@Version` na entidade faz o filtro, o incremento e a exceção. Aqui são três pedaços à vista: o filtro
(`ProductQueries.ByIdAndVersion`), o `$inc` (`ProductQueries.Replace`) e a decisão entre 404 e 409 (`ProductService.UpdateAsync`).

A evolução natural é levar a versão para os headers do HTTP: `ETag: "1"` na resposta, `If-Match: "1"` no PUT e **412** no lugar
do 409.

## 8. Por que não ler, somar e gravar?

Porque entre o "ler" e o "gravar" cabe outra requisição:

```mermaid
sequenceDiagram
    autonumber
    participant A as Venda de 3
    participant M as MongoDB
    participant B as Entrada de 2

    Note over A,B: Ler, somar e gravar: um movimento se perde
    A->>M: lê o estoque
    M-->>A: 10
    B->>M: lê o estoque
    M-->>B: 10
    A->>M: grava 7
    B->>M: grava 12
    Note over M: 12, e o certo seria 9

    Note over A,B: findAndModify com $inc: os dois valem
    A->>M: soma -3, se o estoque ficar em 0..100000
    M-->>A: 7
    B->>M: soma 2, se o estoque ficar em 0..100000
    M-->>B: 9
    Note over M: 9
```

O `FindOneAndUpdateAsync` manda a **condição** e a **soma** no mesmo comando:

```javascript
filtro: { _id: ObjectId("..."), stock: { $gte: 3, $lte: 100003 } }      // para delta = -3
update: { $inc: { stock: -3, version: 1 }, $set: { updatedAt: ISODate("...") } }
```

O Mongo aplica um update de cada vez em cada documento, então o estoque nunca fica negativo nem perde movimento. Se nada casou,
uma leitura decide: não existe (404) ou o movimento não cabe (409, com `stock` e `delta`).

O cliente não manda a `version` aqui. Dois PUTs disputam o mesmo valor, e um precisa perder; dois movimentos se somam, e os dois
valem. O k6 cobra isso: 50 usuários virtuais fazem +1 e -1 nos mesmos 5 produtos, e o estoque final precisa ser igual ao inicial.

## 9. Documentos antigos sem version

Os posts #1 a #6 gravaram produtos sem `updatedAt` e sem `version`: eles saem na API com `"updatedAt": null` e `"version": 0`.
Na escrita, o filtro da versão 0 aceita também o campo ausente (`$or` com `$exists: false`), e a primeira gravação cria `version: 1`.

## 10. Pegadinhas

1. **`ReturnDocument.Before` é o padrão.** Sem `ReturnDocument.After`, o `FindOneAndUpdateAsync` devolve o documento **antigo**,
   e o PUT responderia os valores de antes.
2. **A chave duplicada muda de exceção.** No `InsertOneAsync` ela chega como `MongoWriteException`; no `FindOneAndUpdateAsync`,
   como `MongoCommandException` (código 11000). Capturar só a primeira transforma o 409 de SKU do PUT em 500.
3. **`version == 0` não casa com campo ausente.** Na leitura o campo que falta vira 0, mas o filtro roda no banco. Sem o `$or`,
   todo PUT em documento antigo seria 409 para sempre.
4. **`?minPrice=19,90` vira 1990.** O binder de `decimal` do MVC aceita vírgula como separador de milhar. Este repo troca o
   `NumberStyles` do próprio binder, e a vírgula vira 400.
5. **`int? page` recusa `?page=abc` com 400.** Para perdoar como o Spring perdoa, `page` e `size` entram como texto.
6. **O `ValidationProblemDetails` perde o `errors`** quando sai pelo `IProblemDetailsService` num controller: o writer do MVC
   recria o objeto e copia só as extensões. O 400 do `sort` põe o `errors` como extensão.
7. **`new BsonRegularExpression("/a/i")` não é literal.** Com um argumento só, o construtor lê `/padrão/opções`. Texto do
   usuário vai no construtor de dois argumentos, já escapado.
8. **`p.Name.ToLower().Contains(q)` em LINQ também vira regex**, com o escape do driver. Funciona, mas seria uma consulta
   diferente da do Java. Por isso a busca usa `Filter.Regex` com o escape da série.
9. **`decimal` era gravado como texto.** Até a linha 2.x do driver, o padrão era string, e a faixa de preço compararia texto. Na
   3.x o padrão é Decimal128. O `[BsonRepresentation]` continua no modelo para isso não depender da versão.
10. **`Sum` de `int` estoura.** `g.Sum(p => p.Stock)` devolve `int`; com o total acima de 2^31, a leitura falha. O `(long)` resolve.
11. **`CreateManyAsync` é tudo ou nada.** Se o `sku_unique` falhar por SKUs repetidos, o `price_asc` também não é criado. Um comando
    por índice evita isso.
12. **Índice com opção diferente é erro.** Os dois repos podem usar o mesmo banco: nome, chave e opções têm de ser idênticos.
13. **Página sem desempate repete itens.** Com `sort=price` e preços iguais, a ordem entre eles não é garantida. Os dois repos
    acrescentam `_id` no fim.
14. **Texto ordena em binário**, sem collation: `Mouse` vem antes de `monitor`.
15. **O BSON guarda milissegundos.** Sem truncar o `DateTime`, o POST responderia um `createdAt` diferente do GET.

## 11. Lado a lado com o Spring Data MongoDB

| ASP.NET Core 10 + MongoDB.Driver | Spring Boot 4.2 + Spring Data MongoDB |
|---|---|
| `IProductRepository` + classe sobre `IMongoCollection<T>` (à mão) | `MongoRepository<T, ID>` |
| `Find(p => p.Sku == sku)` | derived query: `findFirstBySkuOrderByIdAsc` |
| LINQ / `Builders<T>` (tipados) | `@Query` / `@Aggregation` (texto) |
| `IMongoCollection<T>` | `MongoTemplate` |
| `FilterDefinition<T>` / `IQueryable<T>` | `Criteria` / `Query` |
| `UpdateDefinition<T>` | `Update` |
| `FindOneAndUpdateAsync` + `ReturnDocument.After` | `findAndModify` + `FindAndModifyOptions.returnNew(true)` |
| `PageRequestParser` / `PagedResponse<T>` (à mão) | `Pageable` / `Page` / `PagedModel` |
| filtro por versão + "nada casou" (à mão) | `@Version` + `OptimisticLockingFailureException` |
| `TimeProvider` (à mão) | `@CreatedDate` / `@LastModifiedDate` + `@EnableMongoAuditing` |
| `CreateIndexModel<T>` + `IndexKeys` | `@Indexed` + `MongoPersistentEntityIndexResolver` |
| `[BsonElement]` / `BsonClassMap` / conventions | `@Field` / `MappingMongoConverter` |
| `MongoWriteException` ou `MongoCommandException` com 11000 | `DuplicateKeyException` (já traduzida) |
| não precisa: a classe já é sua | fragmento `*Impl` |
| LINQ | Querydsl (com plugin de geração de código) |
| `CommandStartedEvent` | `MongoTemplate` em DEBUG |

### Pronto x à mão, nos dois sentidos

| Recurso | ASP.NET Core | Spring Boot |
|---|---|---|
| Paginação com `page`, `size`, `sort` e total | À mão: parser, envelope e a regra do `count` | **Pronto** |
| Concorrência otimista | À mão: filtro, `$inc` e 404 ou 409 | **Pronto:** `@Version` |
| Consulta a partir do nome do método | À mão: um método por consulta | **Pronto** |
| Auditoria | À mão, em cada gravação | **Pronto** no `save()`; à mão no `findAndModify` |
| Agregação tipada de ponta a ponta | **Pronto:** LINQ | À mão: texto + um teste que confere os nomes dos campos |
| Valor da consulta conferido pelo compilador | **Pronto:** `Filter.Gte(p => p.Price, "dez")` não compila | O nome do campo é conferido; o valor é `Object` |
| Atualização atômica com retorno | **Pronto** | **Pronto** (e ainda incrementa o `@Version` sozinho) |

## 12. O que o .NET não tem pronto (e tudo bem)

**Paginação.** Não existe um `Pageable` no ASP.NET Core. São três arquivos pequenos, e em troca cada regra está escrita: o teto
de 100, o que acontece com `size=abc`, quais campos podem ordenar.

**`@Version`.** O driver não sabe o que é uma versão. O filtro e o `$inc` são duas linhas; o que dá trabalho é lembrar delas em
**todo** update. No Spring, esquecer é mais difícil.

**Consultas derivadas do nome.** `Find(p => p.Sku == sku)` também é uma linha. A diferença aparece quando elas são dezenas: no
Spring são dezenas de assinaturas; aqui, dezenas de métodos.

**Auditoria.** O `TimeProvider` já vem no .NET e torna o relógio testável, mas ninguém preenche os campos por você.

No outro sentido, o repo Java tem a seção **"O que o Spring não tem pronto (e tudo bem)"**: lá, a agregação é texto, e quem
confere os nomes dos campos é um teste. ([lkd-acesso-dados-7-java](https://github.com/LeaoSomogyi/lkd-acesso-dados-7-java))

## 13. E o EF Core?

Existe um provider oficial, o [`MongoDB.EntityFrameworkCore`](https://github.com/mongodb/mongo-efcore-provider). Ele traz o
`DbContext`, o change tracking e a concorrência otimista declarativa (`[ConcurrencyCheck]` ou `[Timestamp]`), o que o deixa mais
perto do `@Version` do Spring Data. Este repo usa o driver puro porque é ele que mostra o Mongo sem camadas no meio: cada
consulta que você lê aqui é a que chega ao banco. Se o seu time já pensa em `DbContext`, vale avaliar o provider.

## 14. Testes

Pré-requisito: .NET 10 SDK.

```bash
dotnet test
```

Nenhum Mongo é necessário. São dois tipos de teste: a API inteira com `WebApplicationFactory<Program>` e um repository em
memória, e as consultas de verdade transformadas em BSON (`filter.Render(...)`), sem conectar.

| Arquivo | O que cobre |
|---|---|
| `ProductQueriesTests` | O BSON de cada filtro, update e ordenação, e o pipeline que o LINQ gera |
| `ProductDocumentTests` | Nomes, tipos e ordem dos campos gravados; leitura de documento antigo |
| `PageRequestParserTests` | A tabela da paginação e as bordas do resolver do Spring |
| `PageTotalsTests` | Quando o `count` é dispensável |
| `PagingTests` · `SearchTests` | Da query string até o repositório, o envelope e os 400 |
| `ProductsTests` | CRUD, auditoria com relógio fixo, 409 de versão, de SKU e de estoque, documento antigo |
| `CatalogQueriesTests` | `stats` e `low-stock`, inclusive com a coleção vazia |
| `RegexEscaperTests` | O escape do `q`, com a mesma tabela do repo Java |
| `MongoInfrastructureTests` | A definição dos índices e o classificador "é duplicidade?" |
| `ValidationTests` · `ErrorTests` | As regras do POST, do PUT e do movimento; 401 antes de 400; rotas literais x `{id}` |
| `OpenApiTests` · `StartupTests` | O documento OpenAPI; o app não sobe sem chave |

> O CI roda `dotnet test`, sobe o compose, executa o smoke contra um Mongo real e confere os índices e os tipos gravados.

## 15. Performance (k6)

O [`perf/load.js`](perf/load.js), idêntico nos dois repos, faz por iteração, com 50 VUs durante 30 segundos:

| Chamada | O que mede |
|---|---|
| `page` | `skip`, `limit`, `sort` e a contagem |
| `search` | Filtro dinâmico, regex e a contagem |
| `get` | A linha de base: busca por `_id` |
| `stats` | A agregação na coleção inteira |
| `move` | `findAndModify` com `$inc` em 5 produtos disputados |

No fim, o estoque dos 5 produtos tem de voltar ao valor inicial. Se não voltar, a atualização não foi atômica e o teste reprova.

```bash
mkdir -p perf/results
docker compose up --build -d --wait mongo app
docker compose --profile perf run --rm k6
docker compose down -v
```

O arquivo sai em `perf/results/summary-aspnetcore-10.json`. Não é um benchmark definitivo. Rode mais de uma vez, com `down -v`
entre as rodadas: o `stats` varre a coleção inteira e fica mais lento a cada produto acumulado. `cpus: "2"` e `mem_limit: 1g` são
iguais nos dois repos.

### Resultados

| Rodada | req/s (mín–máx) | p50 | p95 | p99 | p95 por operação (página / busca / get / stats / movimento) |
|---|---|---|---|---|---|
| Fria (mediana usada no artigo) | 7.544 (7.237–7.911) | 4,7 ms | 13,1 ms | 47,6 ms | 14,0 / 15,2 / 11,8 / 15,1 / 12,2 ms |
| Quente | 9.351 (9.001–9.769) | 4,7 ms | 9,0 ms | 21,2 ms | 9,4 / 10,4 / 7,6 / 9,2 / 7,7 ms |

Medianas das rodadas 2 a 5 (5 rodadas, `down -v` entre elas; a quente é a segunda carga no mesmo container), 25/12/2026, Apple M5 **na bateria**, Docker 29.9.3, k6 v2.4.0, 2 CPUs e 1 GB por app, .NET 10.0.16 e ASP.NET Core 10. Estoque dos 5 produtos disputados de volta a 100 em todas as cargas, sem erro HTTP.

## 16. Estrutura de pastas

```text
lkd-acesso-dados-7-net/
├── Lkd.AcessoDados.sln
├── Directory.Build.props          # TFM, nullable, implicit usings, metadados
├── Directory.Packages.props       # CPM: as versões dos pacotes, num lugar só
├── Dockerfile                     # multi-stage: sdk:10.0 -> aspnet:10.0, usuário não-root
├── docker-compose.yml             # mongo + app + k6 no profile "perf"
├── perf/
│   ├── load.js                    # k6 (idêntico ao do repo Java)
│   └── results/                   # summary-<stack>.json (gerado)
├── scripts/
│   └── smoke.sh                   # smoke test do contrato (idêntico ao do repo Java)
├── src/
│   └── Lkd.AcessoDados.Api/
│       ├── Program.cs             # registro dos serviços e a ordem do pipeline
│       ├── Configuration/         # AppOptions, JSON, Mongo (e o log dos comandos), OpenAPI
│       ├── Controllers/           # Products, Health
│       ├── Domain/                # Product, ProductStats, critérios da busca e exceções
│       ├── Dtos/                  # requests (com as regras), respostas e mapeamento
│       ├── Paging/                # PageRequest, parser, lista branca do sort, regra do count
│       ├── Repositories/          # ProductQueries, MongoProductRepository, índices, escape da regex
│       ├── Services/              # ProductService (datas, 404 ou 409)
│       ├── Validation/            # [DecimalDigits]
│       └── Web/                   # erros, API key, correlation id, model binding
└── tests/
    └── Lkd.AcessoDados.Tests/
        ├── Infrastructure/        # ApiFactory, relógio, repository em memória, BSON sem servidor
        └── *Tests.cs              # ver "Testes"
```

## 17. Licença

Distribuído sob a licença [MIT](LICENSE). © 2026 Leão Somogyi.
