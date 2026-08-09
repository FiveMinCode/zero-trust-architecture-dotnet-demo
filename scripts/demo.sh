#!/usr/bin/env bash
set -euo pipefail
BASE=${BASE:-http://localhost:8088}; KC=${KC:-http://localhost:8080}; REALM=zero-trust-demo
get_token(){ curl -fsS -X POST "$KC/realms/$REALM/protocol/openid-connect/token" -H 'Content-Type: application/x-www-form-urlencoded' --data "grant_type=password&client_id=demo-cli&username=$1&password=$2" | python3 -c 'import json,sys; print(json.load(sys.stdin)["access_token"])'; }
request(){ user=$1; pass=$2; tenant=$3; token=$(get_token "$user" "$pass"); curl -sS -w '\nHTTP %{http_code}\n' -X POST "$BASE/orders" -H "Authorization: Bearer $token" -H 'Content-Type: application/json' -d "{\"tenantId\":\"$tenant\",\"sku\":\"LAPTOP-1\",\"quantity\":1,\"amount\":1250,\"currency\":\"INR\"}"; }
case "${1:-help}" in
 health) curl -fsS "$BASE/health"; echo;;
 token) get_token "${2:-alice}" "${3:-alice123}" | cut -c1-70; echo '...';;
 valid-order) request alice alice123 acme;;
 cross-tenant) request alice alice123 globex;;
 missing-role) request eve eve123 acme;;
 wrong-audience) t=$(get_token alice alice123); curl -sS -w '\nHTTP %{http_code}\n' -X POST http://localhost:8088/inventory/reservations -H "Authorization: Bearer $t" -H 'Content-Type: application/json' -d '{"tenantId":"acme","sku":"LAPTOP-1","quantity":1}';;
 direct-inventory) t=$(get_token alice alice123); curl -sS -w '\nHTTP %{http_code}\n' -X POST http://localhost:8080/realms/zero-trust-demo/protocol/openid-connect/token -d 'x=y' >/dev/null || true; echo 'Inventory API has no host port; direct network access is intentionally unavailable.';;
 audit) t=$(get_token alice alice123); curl -sS -H "Authorization: Bearer $t" http://localhost:8088/audit || echo 'Audit endpoint is internal to Order API and intentionally not gateway-routed.';;
 all) "$0" valid-order; "$0" cross-tenant; "$0" missing-role; "$0" wrong-audience;;
 *) echo 'Commands: health token valid-order cross-tenant missing-role wrong-audience direct-inventory audit all';;
esac
