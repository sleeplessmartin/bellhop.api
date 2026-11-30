# Bellhop API — local development.
#   make up      start everything (Keycloak, storage, API) and prepare Postman
#   make down    stop everything
# Run `make` or `make help` for all targets. Logic lives in scripts/dev.sh.

DEV := ./scripts/dev.sh

.DEFAULT_GOAL := help
.PHONY: help up down restart status logs seed token test clean

help: ## Show available targets
	@awk 'BEGIN {FS = ":.*## "} /^[a-z-]+:.*## / {printf "  \033[36mmake %-8s\033[0m %s\n", $$1, $$2}' $(MAKEFILE_LIST)

up: ## Set up and start everything; then just press Send in Postman
	@$(DEV) up

down: ## Stop the API and Docker services (data is kept)
	@$(DEV) down

restart: ## Rebuild and restart the API only
	@$(DEV) restart

status: ## Show what is running
	@$(DEV) status

logs: ## Follow the API log
	@$(DEV) logs

seed: ## Re-apply the Postgres seed data (idempotent)
	@$(DEV) seed

token: ## Print a writer access token (for curl)
	@$(DEV) token

test: ## Run all tests (needs Docker running)
	@$(DEV) test

clean: ## Stop everything and delete local JSON data, logs and the Postman environment
	@$(DEV) clean
