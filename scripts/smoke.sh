#!/usr/bin/env bash
# Smoke test do contrato HTTP — IDÊNTICO nos repos -java e -net.
# Uso: BASE_URL=http://localhost:8081 ./scripts/smoke.sh
set -euo pipefail
BASE_URL="${BASE_URL:-http://localhost:8080}"
API_KEY="${API_KEY:-lkd-demo-key}"
RUN="${RUN:-$(date +%s)}"   # SKUs e nomes únicos por execução (o índice sku_unique recusa repetidos)
fail() { echo "❌ $1" >&2; exit 1; }   # stderr: também aparece quando falha dentro de $(create ...)
ok()   { echo "✅ $1"; }

echo "Aguardando $BASE_URL/health ..."
for i in $(seq 1 60); do
  if curl -fsS "$BASE_URL/health" >/dev/null 2>&1; then break; fi
  sleep 2
  [ "$i" = 60 ] && fail "app não respondeu /health em 120s"
done
ok "/health ($(curl -fsS "$BASE_URL/health" | jq -r .stack))"

hdr=$(mktemp); body=$(mktemp)
ct='Content-Type: application/json'
get() { curl -s -o "$body" -D "$hdr" -w '%{http_code}' "$BASE_URL$1"; }
send() { # send <método> <rota> <corpo>  (com a chave)
  curl -s -o "$body" -D "$hdr" -w '%{http_code}' -X "$1" -H "$ct" -H "X-Api-Key: $API_KEY" --data-binary "$3" "$BASE_URL$2"
}
problem() { # problem <status> <title>: o ProblemDetails padrão da série (post 6)
  grep -qi '^content-type: application/problem+json' "$hdr" || fail "Content-Type não é problem+json ($1): $(grep -i '^content-type' "$hdr" || true)"
  jq -e --argjson s "$1" --arg t "$2" '.status == $s and .title == $t
    and (.type | startswith("https://tools.ietf.org/html/rfc9110#section-"))
    and (.instance | startswith("/")) and (.correlationId | length > 0)' "$body" >/dev/null \
    || fail "ProblemDetails inesperado (esperado $1 \"$2\"): $(cat "$body")"
}
errors() { # errors <json esperado>: compara o campo errors como conjunto
  jq -e --argjson e "$1" '(.errors | with_entries(.value |= sort)) == ($e | with_entries(.value |= sort))' "$body" >/dev/null \
    || fail "errors inesperado. Esperado: $1. Veio: $(jq -c .errors "$body")"
}
page_is() { # page_is <size> <number> <totalElements> <totalPages> <tamanho do content>
  jq -e --argjson s "$1" --argjson n "$2" --argjson t "$3" --argjson p "$4" --argjson c "$5" \
    '.page == {size: $s, number: $n, totalElements: $t, totalPages: $p} and (.content | length) == $c' "$body" >/dev/null \
    || fail "página inesperada (esperado size=$1 number=$2 total=$3 pages=$4 content=$5): $(jq -c '{page, n: (.content | length)}' "$body")"
}
create() { # create <nome> <sku> <preço> <estoque> -> imprime o id
  code=$(send POST /api/products "{\"name\":\"$1\",\"sku\":\"$2\",\"price\":$3,\"stock\":$4}")
  [ "$code" = 201 ] || fail "POST $2 devolveu $code: $(cat "$body")"
  jq -r .id "$body"
}

# --- CRUD, documento novo e auditoria ---------------------------------------------------------
M="smk$RUN"   # marcador no nome: a busca por q=$M acha só os produtos desta execução
id_a=$(create "Teclado $M" "SA-$RUN" 199.90 10)
grep -qi '^location:' "$hdr" || fail "201 sem header Location"
grep -q '"price":199.90' "$body" || fail "escala do decimal perdida (esperado 199.90): $(cat "$body")"
jq -e '.version == 0 and (.createdAt | endswith("Z")) and .updatedAt == .createdAt' "$body" >/dev/null \
  || fail "POST deveria nascer com version 0 e updatedAt == createdAt: $(cat "$body")"
created_at=$(jq -r .createdAt "$body")
id_b=$(create "Mouse $M" "SB-$RUN" 49.90 0)
id_c=$(create "Monitor $M" "SC-$RUN" 899.00 3)
ok "POST x3 -> 201 (version 0, createdAt == updatedAt)"

code=$(send POST /api/products "{\"name\":\"Outro\",\"sku\":\"SA-$RUN\",\"price\":5,\"stock\":1}")
[ "$code" = 409 ] || fail "SKU duplicado devolveu $code (esperado 409)"
problem 409 "SKU already exists"
ok "SKU duplicado -> 409 (índice sku_unique)"

# --- Peça 1: consultas derivadas do nome -------------------------------------------------------
code=$(get "/api/products/by-sku/SA-$RUN")
[ "$code" = 200 ] || fail "by-sku devolveu $code"
jq -e --arg id "$id_a" '.id == $id' "$body" >/dev/null || fail "by-sku trouxe outro produto: $(cat "$body")"
code=$(get "/api/products/by-sku/NAO-EXISTE-$RUN")
[ "$code" = 404 ] || fail "by-sku inexistente devolveu $code"
problem 404 "Product not found"
ok "by-sku -> 200 e 404"

code=$(get "/api/products/low-stock?threshold=1")
[ "$code" = 200 ] || fail "low-stock devolveu $code"
jq -e --arg id "$id_b" 'type == "array" and length <= 20 and all(.[]; .stock < 1) and any(.[]; .id == $id)' "$body" >/dev/null \
  || fail "low-stock inesperado: $(head -c 300 "$body")"
jq -e '[.[].stock] == ([.[].stock] | sort)' "$body" >/dev/null || fail "low-stock fora de ordem de estoque"
code=$(get "/api/products/low-stock?threshold=-1")
[ "$code" = 400 ] || fail "threshold=-1 devolveu $code"
errors '{"threshold":["threshold must be between 0 and 100000"]}'
ok "low-stock -> lista ordenada por estoque e 400 fora da faixa"

# --- Peça 2: paginação (regras do resolver do Spring, iguais nos dois) -----------------------------
code=$(get "/api/products/search?q=$M&size=2&sort=price,desc")
[ "$code" = 200 ] || fail "search devolveu $code: $(cat "$body")"
page_is 2 0 3 2 2
jq -e '[.content[].price] == [899.00, 199.90]' "$body" >/dev/null || fail "ordem price desc inesperada: $(jq -c '[.content[].price]' "$body")"
code=$(get "/api/products/search?q=$M&size=2&page=1&sort=price,desc")
page_is 2 1 3 2 1
jq -e '.content[0].price == 49.90' "$body" >/dev/null || fail "página 1 inesperada: $(jq -c . "$body")"
code=$(get "/api/products/search?q=$M&size=2&page=9")
page_is 2 9 3 2 0
ok "páginas 0, 1 e além do fim com totais"

code=$(get "/api/products/search?q=$M&size=500")
page_is 100 0 3 1 3
code=$(get "/api/products/search?q=$M&size=abc&page=-1")
page_is 20 0 3 1 3
code=$(get "/api/products/search?q=$M&size=0&page=abc")
page_is 20 0 3 1 3
ok "size=500 -> 100, size abc/0 -> 20, page -1/abc -> 0"

code=$(get "/api/products/search?q=$M&sort=stock,desc&sort=name")
[ "$code" = 200 ] || fail "sort repetido devolveu $code"
jq -e '[.content[].stock] == [10, 3, 0]' "$body" >/dev/null || fail "sort=stock,desc&sort=name inesperado: $(jq -c '[.content[].stock]' "$body")"
code=$(get "/api/products/search?q=$M&sort=name,DESC")
jq -e '[.content[].name | split(" ")[0]] == ["Teclado", "Mouse", "Monitor"]' "$body" >/dev/null || fail "sort=name,DESC inesperado: $(jq -c '[.content[].name]' "$body")"
code=$(get "/api/products/search?q=$M&sort=")
[ "$code" = 200 ] || fail "sort vazio devolveu $code"
jq -e --arg a "$id_a" --arg b "$id_b" --arg c "$id_c" '[.content[].id] == [$a, $b, $c]' "$body" >/dev/null || fail "sort padrão (id asc) inesperado"
ok "sort repetido, direção sem caixa e padrão id asc"

for bad in "sort=preco" "sort=price,sideways"; do
  code=$(get "/api/products?$bad")
  [ "$code" = 400 ] || fail "$bad devolveu $code (esperado 400)"
  problem 400 "One or more validation errors occurred."
  errors '{"sort":["sort must be one of: createdAt, id, name, price, stock"]}'
done
ok "sort fora da lista branca -> 400 errors.sort"

code=$(get "/api/products?size=1")
[ "$code" = 200 ] || fail "lista devolveu $code"
jq -e '.page.size == 1 and .page.number == 0 and .page.totalElements >= 3 and (.content | length) == 1' "$body" >/dev/null \
  || fail "lista paginada inesperada: $(jq -c '.page' "$body")"
ok "GET /api/products paginado"

# --- Peça 3: busca dinâmica ---------------------------------------------------------------------
code=$(get "/api/products/search?q=$M&minPrice=50&maxPrice=900")
jq -e '.page.totalElements == 2 and all(.content[]; .price >= 50 and .price <= 900)' "$body" >/dev/null || fail "faixa de preço inesperada: $(jq -c . "$body")"
code=$(get "/api/products/search?q=$M&inStock=false")
jq -e --arg id "$id_b" '.page.totalElements == 1 and .content[0].id == $id' "$body" >/dev/null || fail "inStock=false inesperado"
code=$(get "/api/products/search?q=$M&inStock=true")
jq -e '.page.totalElements == 2 and all(.content[]; .stock > 0)' "$body" >/dev/null || fail "inStock=true inesperado"
code=$(get "/api/products/search?q=$(echo "$M" | tr 'a-z' 'A-Z')")
jq -e '.page.totalElements == 3' "$body" >/dev/null || fail "q deveria ignorar maiúsculas"
code=$(get "/api/products/search?q=$M&minPrice=900&maxPrice=50")
jq -e '.page.totalElements == 0' "$body" >/dev/null || fail "minPrice > maxPrice deveria dar página vazia"
code=$(get "/api/products/search?q=.%2A")
[ "$code" = 200 ] || fail "q com metacaracteres devolveu $code"
jq -e '.page.totalElements == 0' "$body" >/dev/null || fail "q='.*' deveria ser literal (escape da regex): veio $(jq -c .page "$body")"
code=$(get "/api/products/search?minPrice=-1")
[ "$code" = 400 ] || fail "minPrice=-1 devolveu $code"
errors '{"minPrice":["minPrice must be greater than or equal to 0"]}'
code=$(get "/api/products/search?inStock=talvez")
[ "$code" = 400 ] || fail "inStock=talvez devolveu $code"
ok "busca: faixa de preço, estoque, caixa, regex literal e erros de parâmetro"

# --- Peça 4: estatísticas -------------------------------------------------------------------------
code=$(get "/api/products/stats")
[ "$code" = 200 ] || fail "stats devolveu $code"
jq -e '.count >= 3 and .totalStock >= 13 and (.avgPrice | type) == "number"
  and .minPrice <= .avgPrice and .avgPrice <= .maxPrice' "$body" >/dev/null || fail "stats inesperado: $(cat "$body")"
ok "stats ($(jq -c . "$body"))"

# --- Peça 5: concorrência otimista ----------------------------------------------------------------
sleep 1   # garante updatedAt diferente de createdAt (precisão de ms)
code=$(send PUT "/api/products/$id_a" "{\"name\":\"Teclado 2 $M\",\"sku\":\"SA-$RUN\",\"price\":149.90,\"stock\":5,\"version\":0}")
[ "$code" = 200 ] || fail "PUT com a versão certa devolveu $code: $(cat "$body")"
jq -e --arg c "$created_at" '.version == 1 and .createdAt == $c and .updatedAt != $c and .stock == 5' "$body" >/dev/null \
  || fail "PUT deveria dar version 1, manter createdAt e mudar updatedAt: $(cat "$body")"
code=$(send PUT "/api/products/$id_a" "{\"name\":\"Teclado 3 $M\",\"sku\":\"SA-$RUN\",\"price\":139.90,\"stock\":5,\"version\":0}")
[ "$code" = 409 ] || fail "PUT com versão velha devolveu $code (esperado 409): $(cat "$body")"
problem 409 "Version conflict"
jq -e '.expectedVersion == 0' "$body" >/dev/null || fail "409 sem expectedVersion: $(cat "$body")"
code=$(get "/api/products/$id_a")
jq -e '.version == 1 and .name == "Teclado 2 '"$M"'"' "$body" >/dev/null || fail "o PUT recusado não pode ter gravado: $(cat "$body")"
code=$(send PUT "/api/products/000000000000000000000000" '{"name":"X","sku":"XYZ-1","price":1,"stock":1,"version":0}')
[ "$code" = 404 ] || fail "PUT inexistente devolveu $code"
code=$(send PUT "/api/products/$id_a" '{"name":"X","sku":"XYZ-1","price":1,"stock":1}')
[ "$code" = 400 ] || fail "PUT sem version devolveu $code"
errors '{"version":["version is required"]}'
code=$(send PUT "/api/products/$id_b" "{\"name\":\"Mouse\",\"sku\":\"SA-$RUN\",\"price\":1,\"stock\":0,\"version\":0}")
[ "$code" = 409 ] || fail "PUT para SKU de outro produto devolveu $code"
problem 409 "SKU already exists"
ok "PUT: 200 com version+1, 409 de versão sem gravar, 404, 400 sem version, 409 de SKU"

# --- Peça 6: movimento de estoque atômico ----------------------------------------------------------
code=$(send POST "/api/products/$id_c/stock-movements" '{"delta":-2}')
[ "$code" = 200 ] || fail "movimento -2 devolveu $code: $(cat "$body")"
jq -e '.stock == 1 and .version == 1' "$body" >/dev/null || fail "movimento deveria dar stock 1 e version 1: $(cat "$body")"
code=$(send POST "/api/products/$id_c/stock-movements" '{"delta":-5}')
[ "$code" = 409 ] || fail "movimento além do estoque devolveu $code (esperado 409)"
problem 409 "Stock movement rejected"
jq -e '.stock == 1 and .delta == -5' "$body" >/dev/null || fail "409 de estoque sem as extensões: $(cat "$body")"
code=$(send POST "/api/products/$id_c/stock-movements" '{"delta":1001}')
[ "$code" = 400 ] || fail "delta 1001 devolveu $code"
errors '{"delta":["delta must be between -1000 and 1000"]}'
code=$(send POST "/api/products/000000000000000000000000/stock-movements" '{"delta":1}')
[ "$code" = 404 ] || fail "movimento em produto inexistente devolveu $code"
code=$(curl -s -o "$body" -D "$hdr" -w '%{http_code}' -X POST -H "$ct" --data-binary '{"delta":1}' "$BASE_URL/api/products/$id_c/stock-movements")
[ "$code" = 401 ] || fail "movimento sem chave devolveu $code"
code=$(get "/api/products/$id_c")
jq -e '.stock == 1 and .version == 1' "$body" >/dev/null || fail "o movimento recusado não pode ter gravado: $(cat "$body")"
ok "movimento: 200 atômico (version+1), 409 sem gravar, 400, 404, 401"

# --- Rotas literais x {id} e limpeza ------------------------------------------------------------------
code=$(get "/api/products/nao-e-objectid")
[ "$code" = 404 ] || fail "id inválido devolveu $code"
problem 404 "Product not found"
for id in "$id_a" "$id_b" "$id_c"; do
  code=$(curl -s -o /dev/null -w '%{http_code}' -X DELETE -H "X-Api-Key: $API_KEY" "$BASE_URL/api/products/$id")
  [ "$code" = 204 ] || fail "DELETE devolveu $code"
done
code=$(curl -s -o "$body" -D "$hdr" -w '%{http_code}' -X DELETE -H "X-Api-Key: $API_KEY" "$BASE_URL/api/products/$id_a")
[ "$code" = 404 ] || fail "DELETE repetido devolveu $code"
ok "id inválido -> 404; DELETE -> 204, repetido -> 404"

# Deixa um produto gravado para o CI mostrar o documento real no Mongo (com updatedAt e version)
keep=$(create "Teclado mecânico" "KEEP-$RUN" 199.90 10)
code=$(send POST "/api/products/$keep/stock-movements" '{"delta":1}')
[ "$code" = 200 ] || fail "movimento no produto mantido devolveu $code"
ok "produto KEEP-$RUN mantido para inspeção (version 1)"

# --- Swagger ----------------------------------------------------------------------------------------
code=$(get "/openapi/v1.json")
[ "$code" = 200 ] || fail "openapi devolveu $code"
jq -e '.paths["/api/products"] and .paths["/api/products/search"] and .paths["/api/products/{id}/stock-movements"]
  and .paths["/api/products/stats"] and .components.securitySchemes.ApiKey' "$body" >/dev/null || fail "openapi sem as rotas ou sem esquema ApiKey"
ok "openapi"
code=$(curl -s -L -o /dev/null -w '%{http_code}' "$BASE_URL/swagger")
[ "$code" = 200 ] || fail "swagger ui devolveu $code"
ok "swagger ui"

echo "🎉 smoke test OK em $BASE_URL"
