.DEFAULT_GOAL := up

STRIPE := stripe
ifeq ($(OS),Windows_NT)
# Prefer the npm CLI used for sandbox login when a standalone CLI also exists.
STRIPE := $(if $(shell where.exe stripe.cmd 2>NUL),stripe.cmd,stripe.exe)
RUN_SERVICES := dotnet run --file scripts/WindowsDevJob.cs -- "$(MAKE)"
else
RUN_SERVICES := $(MAKE)
endif
BILLING_EVENTS := checkout.session.completed,customer.subscription.created,customer.subscription.updated,customer.subscription.deleted,invoice.paid,invoice.payment_failed

.PHONY: up backend frontend stripe test

up:
	docker compose up -d --wait postgres
	$(RUN_SERVICES) --jobs=3 backend frontend stripe

backend:
	dotnet run --project backend/backend.csproj --launch-profile http

frontend:
	npm --prefix frontend run dev

stripe:
	$(STRIPE) listen --events $(BILLING_EVENTS) --forward-to http://localhost:5123/api/billing/webhook

test:
	dotnet test backend.Test/backend.Test.csproj
