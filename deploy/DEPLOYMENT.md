# Deployment guide: insurance-underwriting-service

How UnderwritingService.Api is deployed to the dev environment on AWS: an ECS service with one container, on the platform's shared EC2 instance. It is **internal only**: it has no public port, and other containers reach it as `http://underwriting:8080` through ECS Service Connect. The GraphQL gateway routes the `underwriting` subgraph there.

The platform (cluster, instance, database, roles, SNS topic, SQS queues) belongs to **insurance-platform-infrastructure**
(stack `Insurance-dev-Underwriting`). That repository also performs this service's first deployment. This repository
owns its own **task definition** and deploys new versions **on its own**, without touching other services.

```
Internet ─► gateway (public) ─► http://underwriting:8080/graphql ─► UnderwritingService.Api
                                                                      │  │
          SNS insurance-dev-underwriting-events ◄── outbox publisher ─┤  └──► RDS PostgreSQL, database "underwriting" (TLS)
               └─► SQS insurance-dev-quotation-inbox (Quotation)     │
          SQS insurance-dev-underwriting-inbox ──► SQS consumer ──────┘
               ▲ quotation events: ApplicationSubmitted, ApplicationWithdrawn
               └─ after 5 failed receives ─► insurance-dev-underwriting-inbox-dlq
```

## 1. How it works

| File | Role |
|---|---|
| `deploy/service.yaml` | Settings that are the same in every environment: name, port, memory, entry point |
| `deploy/environments/dev.yaml` | Settings for `dev`, deep-merged over `service.yaml`: region, cluster, environment variables, secrets |
| `.github/workflows/ci-cd.yml` | The whole pipeline: build, test, then (on `main`) the platform's reusable workflow `deploy-service.yml` |

On a deploy, the platform's `scripts/deploy-service.sh`:

1. merges the two yaml files;
2. renders an ECS task definition from them (family `insurance-dev-underwriting`);
3. replaces `{{ssm:...}}` with values published by the infrastructure;
4. builds the image for `linux/amd64`, tagged with the commit SHA, and pushes it to ECR `insurance/underwriting`;
5. updates the ECS service `underwriting` in cluster `insurance-dev` and waits until it is stable.

It fails if the new version does not become healthy; the ECS circuit breaker then rolls back to the previous version.
Secrets in yaml are **ARNs only**: ECS injects the values when the container starts. Never put a secret value in these files.

## 2. Prerequisites

- The infrastructure is deployed, in this order on a first deployment:
  `Insurance-dev-Quotation` → `Insurance-dev-Underwriting` → `Insurance-dev-Quotation` again.
  Underwriting subscribes to Quotation's topic (SSM `/insurance/dev/quotation/events-topic-arn`), and Quotation
  (`consumeUnderwritingEvents: true`) subscribes to Underwriting's topic (SSM `/insurance/dev/underwriting/events-topic-arn`).
  ```bash
  cd ../insurance-platform-infrastructure
  npx cdk deploy Insurance-dev-Ecr Insurance-dev-Underwriting   # ECR repo, ECS service, deploy role, topic, queues, SSM
  npx cdk deploy Insurance-dev-Quotation                         # subscribe Quotation's inbox to underwriting events
  ```
  The Underwriting stack creates this service's ECS service, roles, log group, the deploy role
  `insurance-dev-deploy-underwriting`, the SNS topic, the inbox queue + DLQ and the SSM parameters
  `/insurance/dev/underwriting/events-topic-arn` and `/insurance/dev/underwriting/inbox-queue-url`.
  Its task role may publish to the topic and consume the queue.
- Identity is deployed and running (JWT signing keys).
- Identity's permission catalog grants the underwriting permissions to the right roles (see the README). Only
  `underwriting:review|approve|reject|request_information` exist there today; the others must be added.
- Optional: repository variable `AWS_ACCOUNT_ID` to deploy to another account. Without it, the dev account `925126087404` is used.

## 3. Deploy

**Automatically:** every push to `main` runs **CI/CD**:

```
build ──► test ──► Deploy to dev
```

Pull requests and other branches stop after `test`. On `main` the deploy runs only if the tests pass and deploys exactly the tested commit.

**By hand from GitHub:** Actions → **CI/CD** → Run workflow (on `main`).

**From a workstation** (Docker, `jq`, `yq` v4; `insurance-platform-infrastructure` checked out next to this repository; at least one commit):

```bash
RENDER_ONLY=1 ../insurance-platform-infrastructure/scripts/deploy-service.sh . dev   # preview the task definition
../insurance-platform-infrastructure/scripts/deploy-service.sh . dev                 # deploy (clean working tree)
```

## 4. Verify

```bash
aws ecs describe-services --cluster insurance-dev --services underwriting \
  --query "services[0].deployments[0].[taskDefinition,rolloutState,runningCount]" --output table
aws logs tail /insurance/dev/underwriting --since 10m   # look for "Outbox publisher started" and "SQS consumer listening"

# Messages waiting / dead-lettered
for q in insurance-dev-underwriting-inbox insurance-dev-underwriting-inbox-dlq; do
  aws sqs get-queue-attributes --queue-url "$(aws sqs get-queue-url --queue-name $q --query QueueUrl --output text)" \
    --attribute-names ApproximateNumberOfMessages --query Attributes --output text
done
```

## 5. Changing the deployment

| Change | Where |
|---|---|
| Memory | `container.memoryReservationMiB` / `memoryLimitMiB` in `deploy/service.yaml` (the instance is shared) |
| Environment variable | `container.environment` in `deploy/environments/dev.yaml` |
| Secret | `container.secrets` in `deploy/environments/dev.yaml`; create **and grant** it in the infrastructure first |
| Consumed event types / new producer topic | `CONSUMED_EVENTS` in `UnderwritingStack` (infrastructure), and `IntegrationEventProcessor` here |
| GraphQL schema | After a schema change, `make introspect-underwriting compose` in insurance-graphql-gateway |

## 6. Notes

- **Database connection.** The entry point in `service.yaml` builds `ConnectionStrings__UnderwritingDb` from `DB_HOST`, `DB_PORT`, `DB_NAME` and the injected `DB_USER` / `DB_PASSWORD`, with `SSL Mode=Require`.
- **Migrations** run at startup (`Database__ApplyMigrationsOnStartup=true`); the service creates its database `underwriting` (schema `underwriting`).
- **Messaging.** No AWS keys: the SDK uses the task role. Events go through the transactional outbox (`underwriting.outbox_messages`), so a publish failure never loses an event; it is retried every 5 s, up to 10 attempts (`last_error` shows why). Consumed events are de-duplicated by `eventId` in `underwriting.inbox_messages`. A message that cannot be parsed or keeps failing ends in the DLQ after 5 receives.
- **Privacy.** Event payloads carry decision and reason **codes** only; free-text notes and the application snapshot (medical data) never leave the service.
- **Scaling.** The outbox publisher locks rows (`FOR UPDATE SKIP LOCKED`), so more than one task is safe.
