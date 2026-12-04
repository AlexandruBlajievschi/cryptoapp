.DEFAULT_GOAL := up

.PHONY: up test

up:
	docker compose up -d --wait postgres
	dotnet run --project backend/backend.csproj --launch-profile http

test:
	dotnet test backend.Test/backend.Test.csproj
