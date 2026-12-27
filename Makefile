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

.PHONY: verify verify-backend verify-frontend verify-persistence

# Check the migration snapshot without loading the development .env or applying migrations.
CHECK_MODEL := dotnet ef migrations has-pending-model-changes --project backend/backend.csproj --configuration Release --no-build -- \
	--environment Verification --Database:ApplyMigrationsOnStartup=false \
	"--ConnectionStrings:DefaultConnection=Host=127.0.0.1;Port=1;Database=verification;Username=fixture"

verify: verify-backend verify-frontend
	$(CHECK_MODEL)

verify-backend:
	dotnet build backend/backend.csproj -c Release
	dotnet test backend.Test/backend.Test.csproj -c Release

verify-persistence:
	dotnet build backend/backend.csproj -c Release
	$(CHECK_MODEL)
	dotnet test backend.Test/backend.Test.csproj -c Release --filter "FullyQualifiedName~Persistence|FullyQualifiedName~Downgrade|FullyQualifiedName~Migration"

verify-frontend:
	npm --prefix frontend run test:types
	npm --prefix frontend run lint
	npm --prefix frontend test
	npm --prefix frontend run build
	npm --prefix frontend run test:e2e
