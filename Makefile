.DEFAULT_GOAL := up

.PHONY: up backend frontend test

up:
	docker compose up -d --wait postgres
	$(MAKE) --jobs=2 backend frontend

backend:
	dotnet run --project backend/backend.csproj --launch-profile http

frontend:
	npm --prefix frontend run dev

test:
	dotnet test backend.Test/backend.Test.csproj
