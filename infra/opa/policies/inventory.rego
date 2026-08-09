package zt.inventory

default allow = false

allow = true {
    input.action == "inventory:reserve"
    input.subject.client_id == "order-api"
    has_role(input.subject.roles, "inventory.reserve")
}

has_role(roles, required_role) {
    roles[_] == required_role
}