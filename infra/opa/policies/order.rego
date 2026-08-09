package zt.order

default allow = false

allow = true {
    input.action == "order:create"
    input.subject.type == "user"
    has_role(input.subject.roles, "orders.create")
    input.subject.tenant_id == input.resource.tenant_id
    input.caller.service == "gateway-api"
    input.resource.amount > 0
    input.resource.amount <= 100000
}

has_role(roles, required_role) {
    roles[_] == required_role
}