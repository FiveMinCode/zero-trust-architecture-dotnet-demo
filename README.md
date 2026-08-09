# Zero-Trust .NET Microservices Demo

A Docker Compose demo of zero-trust controls for an Order Fulfilment flow.

## Components
- **Keycloak 26**: OIDC/OAuth2 user and workload identities
- **Gateway**: ASP.NET Core + YARP, validates user tokens for `gateway-api`
- **Order API**: validates `order-api` audience, tenant claim, calls OPA, orchestrates downstream calls
- **Inventory / Payment APIs**: validate their own audience, `azp=order-api`, required service role and tenant; call OPA
- **OPA**: deny-by-default Rego decisions
- **PostgreSQL**: isolated databases/users per service
- **Jaeger**: optional trace UI; services emit Activity spans

> Docker Compose demonstrates identity, audience isolation, scopes/roles, tenant enforcement, policy decisions and audit logs. Workload mTLS/SPIRE is intentionally a Kubernetes follow-on because it requires node/workload attestation and a mesh or proxy data plane.

## Prerequisites
Docker Desktop with Compose v2, 8 GB RAM recommended. No local .NET SDK is required.

## Run
```bash
docker compose up --build -d
docker compose ps
./scripts/demo.sh health
./scripts/demo.sh token alice
./scripts/demo.sh valid-order
```
Windows PowerShell: `./scripts/demo.ps1 valid-order`.

## URLs
- Keycloak: http://localhost:8080 (admin/admin)
- Gateway: http://localhost:8088
- Jaeger: http://localhost:16686
- OPA: http://localhost:8181

## Demo users
| User | Password | Tenant | Realm role |
|---|---|---|---|
| alice | alice123 | acme | orders.create, orders.read |
| bob | bob123 | globex | orders.create, orders.read |
| eve | eve123 | acme | orders.read |

## Scenarios
```bash
./scripts/demo.sh valid-order       # 201; user, tenant, OPA and service checks pass
./scripts/demo.sh cross-tenant      # 403; alice token cannot create globex order
./scripts/demo.sh missing-role      # 403; eve lacks orders.create
./scripts/demo.sh wrong-audience    # 401; order-only user token rejected by Inventory
./scripts/demo.sh direct-inventory  # 401/403; browser user cannot reserve stock
./scripts/demo.sh audit             # audit records collected by Order API
./scripts/demo.sh all               # run the complete suite
```

## Tear down
```bash
docker compose down -v --remove-orphans
```
This removes containers, networks, and named volumes, including demo data.

## Security notes
- Secrets are deliberately visible demo values; never use them in production.
- APIs validate tokens locally; gateway validation is not treated as sufficient.
- The `aud` validation differs at every API. Inventory and Payment only accept client-credential tokens where `azp` is `order-api` and the requisite role is present.
- OPA failure is fail-closed for writes (returns 503).
