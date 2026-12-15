# Shortcuts for the local Docker stack. Run `make` or `make help` to list them.
# Read the same .env as docker compose, when there is one.
-include .env
export

COMPOSE := docker compose
DB_USER ?= $(or $(POSTGRES_USER),postgres)
DB_NAME ?= $(or $(POSTGRES_DB),underwriting)
LOCALSTACK := insurance-underwriting-localstack

.DEFAULT_GOAL := help
.PHONY: help env network up up-e2e deps run down restart rebuild logs logs-db logs-aws ps psql queues reset-db clean test migration

help: ## List the commands
	@grep -E '^[a-zA-Z0-9_-]+:.*?## ' $(MAKEFILE_LIST) | awk 'BEGIN {FS = ":.*?## "}; {printf "  \033[36m%-10s\033[0m %s\n", $$1, $$2}'

env: ## Create .env from .env.example (keeps an existing .env)
	@test -f .env && echo ".env already exists" || (cp .env.example .env && echo "created .env")

network: ## Create the shared docker network used with the GraphQL gateway (once)
	@docker network inspect insurance-platform >/dev/null 2>&1 || docker network create insurance-platform

up: network ## Build and start API + database + LocalStack in the background
	$(COMPOSE) up -d --build
	@echo "API: http://localhost:$${UNDERWRITING_API_PORT:-5004}/graphql   DB: localhost:$${UNDERWRITING_DB_PORT:-15435}   SNS/SQS: localhost:$${LOCALSTACK_PORT:-4567}"

up-e2e: network ## API + database on Quotation's LocalStack (start insurance-quotation-service first with `make up`)
	@docker inspect insurance-quotation-localstack >/dev/null 2>&1 || (echo "Start insurance-quotation-service first (make up there)." && exit 1)
	$(COMPOSE) up -d --build underwriting-db
	MESSAGING_SERVICE_URL=http://host.docker.internal:4566 $(COMPOSE) up -d --build --no-deps underwriting-api
	@echo "API: http://localhost:$${UNDERWRITING_API_PORT:-5004}/graphql, consuming Quotation's ApplicationSubmitted on its LocalStack (:4566)"

deps: network ## Start only the database and LocalStack (then F5 / make run)
	$(COMPOSE) up -d underwriting-db localstack

run: deps ## Run the API from source against the compose database and LocalStack
	DOTNET_ROLL_FORWARD=Major dotnet run --project src/UnderwritingService.Api

down: ## Stop and remove the containers (data is kept)
	$(COMPOSE) down

restart: ## Restart the API container (no rebuild)
	$(COMPOSE) restart underwriting-api

rebuild: ## Rebuild the API image from scratch and restart it
	$(COMPOSE) build --no-cache underwriting-api
	$(COMPOSE) up -d underwriting-api

logs: ## Follow the API logs
	$(COMPOSE) logs -f underwriting-api

logs-db: ## Follow the database logs
	$(COMPOSE) logs -f underwriting-db

logs-aws: ## Follow the LocalStack logs
	$(COMPOSE) logs -f localstack

ps: ## Show container status and health
	$(COMPOSE) ps

psql: ## Open psql in the database container
	$(COMPOSE) exec underwriting-db psql -U $(DB_USER) -d $(DB_NAME)

queues: ## Show the LocalStack queues and how many messages each holds
	@for q in underwriting-inbox underwriting-inbox-dlq quotation-inbox; do \
	  printf "%-24s " $$q; \
	  docker exec $(LOCALSTACK) awslocal sqs get-queue-attributes --region ap-southeast-1 \
	    --queue-url http://localhost:4566/000000000000/insurance-local-$$q \
	    --attribute-names ApproximateNumberOfMessages --query Attributes.ApproximateNumberOfMessages --output text; \
	done

reset-db: ## DELETE all local data, then start fresh (migrations re-run)
	@read -p "Delete all local underwriting data? [y/N] " ans && [ "$$ans" = "y" ]
	$(COMPOSE) down -v
	$(COMPOSE) up -d --build

clean: ## Stop everything and delete the volume and the local image
	$(COMPOSE) down -v --rmi local

test: ## Run unit + integration tests (Docker must be running)
	DOTNET_ROLL_FORWARD=Major dotnet test

migration: ## Add an EF Core migration: make migration NAME=AddSomething
	DOTNET_ROLL_FORWARD=Major dotnet ef migrations add $(NAME) -p src/UnderwritingService.Infrastructure -s src/UnderwritingService.Api -o Persistence/Migrations
