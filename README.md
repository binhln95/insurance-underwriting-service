# insurance-underwriting-service

Underwriting for the insurance platform: it receives submitted applications, runs a configurable rule engine
against the risk details, and either decides automatically (approve, approve with conditions, decline, ask for more
information) or refers the case to a human underwriter. Every assessment and decision is kept for audit.

Business source: [doc/insurance_underwriting_service_business_domain.md](doc/insurance_underwriting_service_business_domain.md).

.NET 8, Clean Architecture (Domain / Application / Infrastructure / Api), CQRS with MediatR, EF Core + PostgreSQL,
Hot Chocolate GraphQL with Apollo Federation, transactional outbox → SNS, SQS inbox. Same conventions as
insurance-quotation-service.

## Run locally

Prerequisites: Docker, .NET SDK (see `global.json`).

```bash
make up          # API + PostgreSQL + LocalStack (SNS/SQS); http://localhost:5004/graphql
make logs        # follow the API
make test        # unit + integration tests (Testcontainers, Docker must run)
make help        # every command
```

| What | Where |
|---|---|
| GraphQL (Nitro UI) | http://localhost:5004/graphql |
| Health | http://localhost:5004/health |
| PostgreSQL | localhost:15435, database `underwriting`, user/password `postgres` (see `.env.example`) |
| LocalStack | localhost:4567 (topics `underwriting`, `quotation`; queues `underwriting-inbox`, `quotation-inbox` observer) |

`make deps` + `make run` (or F5 in VS Code) runs the API from source against the compose database and LocalStack.
`make up-e2e` runs against Quotation's LocalStack (port 4566) instead, for end-to-end flows with insurance-quotation-service.

Auth is disabled locally (`Auth__Disabled=true`): every request is a user with all underwriting permissions.
Headers: `X-Tenant-Id` (tenant), `X-User-Id` (act as another underwriter), `X-Customer-Id` (act as a customer: only their cases).
Set `AUTH_DISABLED=false` to require real JWTs from insurance-identity-service (`IDENTITY_AUTHORITY`).

### Try it

```graphql
mutation {
  submitUnderwritingRequest(input: {
    quotationId: "0193f6a0-0000-7000-8000-000000000001"
    customerId:  "0193f6a0-0000-7000-8000-000000000002"
    productId:   "0193f6a0-0000-7000-8000-000000000003"
    idempotencyKey: "demo-1"
    applicationSnapshot: {
      sumInsured: 200000, currency: "SGD", coverageStartDate: "2027-01-01", insuredPartyCount: 1
      insureds: [{ reference: "main", dateOfBirth: "1985-04-12", smoker: true, occupationClass: 1,
                   heightCm: 175, weightKg: 72, medicalDeclaration: { completed: true, conditions: [] } }]
    }
  }) {
    id status
    currentAssessment { riskScore riskLevel ruleSetVersion ruleResults { ruleCode result resultCode } }
    decision { decisionType reasonCodes conditions { conditionType code } }
  }
}
```

A smoker gets `COMPLETED` / `APPROVED_WITH_CONDITIONS` (`SMOKER_LOADING`, 25 % premium loading).
Add `conditions: ["DIABETES"]` to get `REFERRED`, `["TERMINAL_ILLNESS"]` to get `DECLINED`, or `completed: false` for
`PENDING_INFORMATION`.

Drive the event consumer the way Quotation would:

```bash
scripts/publish-event.sh quotation ApplicationSubmitted '{"applicationId":"…","quotationId":"…","customerId":"…","productId":"…", …}'
scripts/read-queue.sh quotation-inbox        # what Quotation would receive
make queues                                  # message counts, DLQ included
```

## Case lifecycle

```
DRAFT ─► SUBMITTED ─► ASSESSING ─┬─► COMPLETED (approved / approved with conditions / declined)
                                 ├─► PENDING_INFORMATION ─(resubmit)─► SUBMITTED
                                 └─► REFERRED ─(assign, manual decision)─► COMPLETED / PENDING_INFORMATION
any open state ─► CANCELLED
```

- One open case per quotation (partial unique index); a new attempt after a final decision gets `attempt = n + 1`.
- `idempotencyKey` replays return the same case.
- Decisions are append-only; the latest is the current one. Manual decisions need the underwriter assigned to the
  referral, unless the caller has `underwriting:assign`.

## Rule engine

Pure and deterministic: `UnderwritingRuleEngine.Evaluate(ruleSet, snapshot, asOf)`. Outcome precedence:
**Decline > More information > Refer > Condition > Approve**. Risk score: condition 15, refer 30, decline 100 (summed);
level LOW < 15 ≤ MODERATE < 30 ≤ HIGH < 60 ≤ VERY_HIGH.

Rule sets are versioned per tenant and product (no product = tenant default), `DRAFT → ACTIVE → RETIRED`, with effective
dates. In force: the product's active set, else the tenant default, else the built-in `default-1`:

| Rule | Built-in behaviour |
|---|---|
| `RISK_DETAILS` | No per-insured data (cases created from events) → refer (`RISK_DETAILS_UNAVAILABLE`) |
| `REQUIRED_INFORMATION` | Missing date of birth, smoker status or completed medical declaration → more information |
| `MAX_AGE` | Age above 65 → decline |
| `MEDICAL_HISTORY` | `TERMINAL_ILLNESS` decline; `CANCER`, `HEART_DISEASE`, `STROKE`, `DIABETES`, `KIDNEY_DISEASE` refer; `ASTHMA`, `BACK_PAIN`, `ALLERGY` exclusion; anything else refer |
| `COVERAGE_LIMIT` | Above 500,000 refer; above 5,000,000 decline |
| `SMOKER` | 25 % premium loading |
| `OCCUPATION` | Class above 3 → refer |
| `BMI` | Outside 16–40 → refer |

## GraphQL API

| Query | Mutation |
|---|---|
| `underwritingCase(id)` | `submitUnderwritingRequest` |
| `underwritingCases(filter, skip, take)` | `reassessUnderwritingCase` |
| `riskAssessment(id)` | `assignUnderwriter` |
| `underwritingDecision(id)` | `submitManualUnderwritingDecision` |
| `underwritingRuleSet(id)`, `underwritingRuleSets` | `requestAdditionalInformation` |
| `underwritingRuleSetInForce(productId)` | `cancelUnderwritingCase` |
| | `createUnderwritingRuleSet`, `activateUnderwritingRuleSet`, `retireUnderwritingRuleSet` |

`UnderwritingCase` is a federation entity (`@key(fields: "id")`). The application snapshot and decision notes need
`underwriting:review`, and reading a snapshot is audit-logged.

### Permissions

| Permission | Allows |
|---|---|
| `underwriting:read` | Read cases, assessments, decisions (customers see only their own) |
| `underwriting:create` | Submit a request |
| `underwriting:assess` | Reassess a case |
| `underwriting:review` | Submit a manual decision (plus the permission for its type below); read snapshots and notes |
| `underwriting:approve` / `underwriting:reject` | Manual approve (with conditions) / decline |
| `underwriting:request_information` | Ask for more information (mutation, or as a manual decision) |
| `underwriting:assign` | Assign any underwriter; decide on a case assigned to someone else |
| `underwriting:cancel` | Cancel a case |
| `underwriting_rule:read` / `underwriting_rule:manage` | Read / create, activate, retire rule sets |

Only `review`, `approve`, `reject` and `request_information` exist in Identity's catalog today: add the rest there.

## Events (SNS / SQS)

Envelope: `{eventId, eventType, schemaVersion, occurredAt, source: "underwriting", tenantId, correlationId, causationId, data}`.
Every `data` carries `underwritingCaseId`, `applicationId`, `quotationId`; reasons are codes only (no notes, no medical data).

| Published (`insurance-<env>-underwriting-events`) | When |
|---|---|
| `UnderwritingRequested` | Case created |
| `UnderwritingStarted` | Assessment started |
| `UnderwritingAssessmentCompleted` | Rules evaluated (score, level, rule set version) |
| `UnderwritingApproved` | Approved; `decisionType` tells `APPROVED` from `APPROVED_WITH_CONDITIONS` |
| `UnderwritingRejected` | Declined |
| `UnderwritingMoreInformationRequired` | More information needed (`requestedItems`) |
| `UnderwritingReferred` | Sent to manual review |
| `UnderwriterAssigned` | Referral assigned |
| `UnderwritingCancelled` | Case cancelled |

| Consumed (`insurance-<env>-underwriting-inbox`, from Quotation) | Effect |
|---|---|
| `ApplicationSubmitted` | Create (or resubmit a pending) case and assess it |
| `ApplicationWithdrawn` | Cancel the open case |

## Layout

```
src/UnderwritingService.Domain          aggregates (UnderwritingCase, UnderwritingRuleSet), rule engine, events
src/UnderwritingService.Application     commands/queries, validation, permissions, rule-set provider
src/UnderwritingService.Infrastructure  EF Core (schema "underwriting"), outbox publisher, SQS consumer
src/UnderwritingService.Api             GraphQL (federation), auth, Program.cs
tests/                                  unit (domain, rule engine, architecture) + integration (Testcontainers)
deploy/                                 ECS task definition descriptors, DEPLOYMENT.md
scripts/                                LocalStack init, publish/read helpers
```

## Design notes and deviations from the business document

- **Event names** follow what insurance-quotation-service already consumes: `UnderwritingApproved` (covers approved
  with conditions), `UnderwritingRejected` (= *Declined*), `UnderwritingMoreInformationRequired` (= *InformationRequested*).
- **Typed application snapshot** (`ApplicationSnapshotInput`, stored as jsonb) instead of free JSON, so the rules have a contract.
  Its insured input is named `UnderwritingInsuredRiskInput` to avoid a supergraph clash with Quotation's `InsuredRiskInput`.
- **Cases created from `ApplicationSubmitted`** have no per-insured risk data (Quotation does not send it), so they are referred.
- **Offset paging** (`skip` / `take`, maximum 100) rather than cursors, like the other services.
- **Background workers** (outbox, SQS) run inside the API process; there is no separate worker project.
- **Underwriter ids** are strings (the `sub` claim). Cancellation is also allowed from `PENDING_INFORMATION` and `REFERRED`.
- A case submitted through the API without `applicationId` still publishes events, with `applicationId: null`;
  Quotation cannot match those to an application (its inbox records them as rejected), so pass `applicationId`.
- Only a `dev` environment is configured.

## CI/CD and AWS

- **CI/CD:** `.github/workflows/ci-cd.yml`: build → test → (on `main`) deploy to dev through the platform's reusable
  `deploy-service.yml`, using the OIDC role `insurance-dev-deploy-underwriting`.
- **AWS:** stack `Insurance-dev-Underwriting` in insurance-platform-infrastructure. See [deploy/DEPLOYMENT.md](deploy/DEPLOYMENT.md).
- **Gateway:** subgraph `underwriting` in insurance-graphql-gateway (`UNDERWRITING_SUBGRAPH_URL`).
