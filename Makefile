.PHONY: help build build-release test coverage bench clean pack setup bump-major bump-minor bump-patch all

# Variables
VERSION   := $(shell cat version)
SOLUTION  := Intern.slnx
LIB_PROJ  := src/Intern/Intern.csproj
BENCH     := benchmarks/Intern.Benchmarks/Intern.Benchmarks.csproj
OUT_DIR   := ./out
NUPKG_DIR := $(OUT_DIR)/package/release
FILTER    ?= *

help: ## Show this help message
	@echo 'Usage: make [target]'
	@echo ''
	@echo 'Available targets:'
	@grep -E '^[a-zA-Z_-]+:.*?## .*$$' $(MAKEFILE_LIST) | awk 'BEGIN {FS = ":.*?## "}; {printf "  %-20s %s\n", $$1, $$2}'

build: ## Build the solution in Debug mode
	dotnet build $(SOLUTION) -c Debug

build-release: ## Build the solution in Release mode
	dotnet build $(SOLUTION) -c Release

test: ## Run all tests
	dotnet test --solution $(SOLUTION)

coverage: ## Run tests with coverage report
	bash scripts/coverage.sh

bench: ## Run benchmarks (FILTER='*StringInterner*' to narrow)
	dotnet run --project $(BENCH) -c Release -- --filter '$(FILTER)'

clean: ## Clean build artifacts
	dotnet clean $(SOLUTION) || true
	rm -rf $(OUT_DIR)
	rm -rf */*/bin */*/obj

pack: build-release ## Pack NuGet package
	dotnet pack $(LIB_PROJ) -c Release --no-build --no-restore
	@echo ""
	@echo "Package created: $(NUPKG_DIR)/Intern.$(VERSION).nupkg"

setup: ## Initial setup (git hooks, restore packages)
	./scripts/setup-hooks.sh
	dotnet restore $(SOLUTION)

bump-major: ## Bump major version (1.0.0 -> 2.0.0)
	@echo "Current version: $(VERSION)"
	@echo $(VERSION) | awk -F. '{print $$1+1".0.0"}' > version
	@echo "New version: $$(cat version)"

bump-minor: ## Bump minor version (1.0.0 -> 1.1.0)
	@echo "Current version: $(VERSION)"
	@echo $(VERSION) | awk -F. '{print $$1"."$$2+1".0"}' > version
	@echo "New version: $$(cat version)"

bump-patch: ## Bump patch version (1.0.0 -> 1.0.1)
	@echo "Current version: $(VERSION)"
	@echo $(VERSION) | awk -F. '{print $$1"."$$2"."$$3+1}' > version
	@echo "New version: $$(cat version)"

all: clean build test ## Clean, build, and test
