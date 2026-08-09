package zt.payment

default allow = false

allow = true {
    input.action == "payment:authorize"
    input.subject.client_id == "order-api"
    has_role(input.subject.roles, "payments.authorize")
    input.resource.amount > 0
}

has_role(roles, required_role) {
    roles[_] == required_role
}