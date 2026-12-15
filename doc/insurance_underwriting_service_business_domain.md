# Insurance Underwriting Service

## 1. Overview

### 1.1. Purpose

`insurance-underwriting-service` is responsible for evaluating insurance risks and making underwriting decisions based on submitted insurance applications.

The service determines whether an insurance risk is acceptable and under what conditions an insurer is willing to provide coverage. 

Its primary responsibilities include:

- Receiving underwriting requests from Quotation Service.
- Evaluating insurance risks based on underwriting rules.
- Determining risk classifications.
- Managing underwriting assessments.
- Supporting manual underwriting reviews.
- Making underwriting decisions.
- Recording decision history and audit trails.
- Publishing underwriting decision events.

### 1.2. Business Objectives

The service aims to:

1. Standardize insurance risk assessment.
2. Separate underwriting decisions from quotation and pricing calculations.
3. Support both automated and manual underwriting.
4. Provide traceability for every underwriting decision.
5. Allow underwriting rules to evolve independently of other services.

---

## 2. Business Context

### 2.1. What is Underwriting?

Underwriting is the process of evaluating the risks associated with insuring a customer or an insured subject.

The insurer uses underwriting to determine:

- Whether the risk is acceptable.
- Whether additional information is required.
- Whether the application needs manual review.
- Whether additional conditions should be applied.
- Whether the application should be declined.

Example:

A customer wants to purchase a health insurance product.

The customer submits an application containing:

- Personal information.
- Age.
- Medical history.
- Existing medical conditions.
- Coverage amount.
- Requested insurance benefits.

The underwriting process evaluates this information and produces a decision.

Possible outcomes:

| Decision | Description |
|---|---|
| Approved | Risk is acceptable. |
| ApprovedWithConditions | Risk is acceptable with additional conditions. |
| Referred | Requires manual underwriting review. |
| Declined | Risk is unacceptable. |
| MoreInformationRequired | Additional information is required before making a decision. |

### 2.2. Service Responsibilities

| Responsibility | Description |
|---|---|
| Underwriting Request | Receive and manage underwriting requests. |
| Risk Assessment | Evaluate insurance risks. |
| Risk Classification | Classify risks into categories. |
| Underwriting Rules | Apply underwriting rules. |
| Manual Review | Support manual review by underwriters. |
| Decision Management | Record and manage underwriting decisions. |
| Audit History | Maintain decision history. |

### 2.3. Out of Scope

The following responsibilities belong to other services:

| Responsibility | Owning Service |
|---|---|
| Customer profile management | Customer Service |
| Insurance product management | Product Service |
| Quotation management | Quotation Service |
| Premium calculation | Quotation Service |
| Payment processing | Payment Service |
| Policy issuance | Policy Service |
| Claims processing | Claims Service |

Underwriting may recommend a risk-based premium adjustment, but it should not become the owner of quotation pricing calculations.

---

## 3. Core Business Workflow

### 3.1. Standard Underwriting Workflow

1. Customer submits an insurance quotation.
2. Quotation Service creates or updates the quotation.
3. Quotation Service submits an underwriting request.
4. Underwriting Service receives the request.
5. Underwriting Service evaluates the submitted risk information.
6. The underwriting engine executes applicable rules.
7. The system produces an initial underwriting result.
8. Depending on the result:
   - Automatically approve.
   - Approve with conditions.
   - Request additional information.
   - Refer to a human underwriter.
   - Decline.
9. The underwriting decision is persisted.
10. Underwriting Service publishes the decision event.
11. Quotation Service updates the quotation status accordingly.

### 3.2. Workflow Diagram

```mermaid
flowchart TD
    A[Quotation Submitted] --> B[Create Underwriting Request]
    B --> C[Collect Risk Information]
    C --> D[Execute Underwriting Rules]

    D --> E{Risk Evaluation}

    E -->|Acceptable| F[Approved]
    E -->|Conditional| G[Approved With Conditions]
    E -->|Manual Review| H[Refer to Underwriter]
    E -->|Insufficient Data| I[More Information Required]
    E -->|Unacceptable| J[Declined]

    H --> K[Manual Assessment]
    K --> L{Final Decision}

    L -->|Approve| F
    L -->|Conditional| G
    L -->|Request Info| I
    L -->|Decline| J

    F --> M[Publish Decision Event]
    G --> M
    I --> M
    J --> M

    M --> N[Quotation Service]
```

### 3.3. Important Business Scenarios

#### Scenario A: Automatic Approval

A customer applies for a low-risk insurance product.

The underwriting rules determine that all conditions are satisfied.

Result:

- Underwriting status: Completed.
- Decision: Approved.
- No manual intervention required.

#### Scenario B: Manual Review

A customer applies for health insurance but declares an existing medical condition.

The underwriting engine cannot automatically determine the final decision.

Result:

- Underwriting status: Referred.
- Assigned to an underwriter.
- Underwriter reviews the case.
- Final decision is recorded.

#### Scenario C: Additional Information Required

The application does not contain sufficient information.

Result:

- Decision: MoreInformationRequired.
- Missing information is recorded.
- Quotation Service is notified.
- The customer provides additional information.
- A new assessment is performed.

#### Scenario D: Declined

The submitted risk violates a mandatory underwriting rule.

Result:

- Decision: Declined.
- Reason codes are recorded.
- Quotation Service is notified.

---

## 4. Domain Model

### 4.1. Core Domain Concepts

| Concept | Description |
|---|---|
| UnderwritingRequest | A request to evaluate an insurance risk. |
| RiskAssessment | The evaluation of the submitted risk information. |
| UnderwritingDecision | The final decision made by the underwriting process. |
| UnderwritingRule | A rule used to evaluate insurance risks. |
| RiskFactor | A specific factor that influences risk evaluation. |
| UnderwritingCondition | An additional condition attached to an approval. |
| Underwriter | A person responsible for manual underwriting reviews. |
| UnderwritingReferral | A case requiring manual assessment. |
| AssessmentHistory | Historical assessment and decision records. |

### 4.2. Aggregate Design

#### UnderwritingCase Aggregate

`UnderwritingCase` is the primary aggregate root.

It represents the complete underwriting lifecycle for a submitted insurance application.

Responsibilities:

- Create underwriting cases.
- Start risk assessments.
- Record assessment results.
- Manage underwriting status.
- Record underwriting decisions.
- Manage additional information requests.
- Manage manual review workflow.
- Maintain decision history.

Suggested structure:

```text
UnderwritingCase
 ├── Id
 ├── QuotationId
 ├── CustomerId
 ├── ProductId
 ├── Status
 ├── CurrentAssessment
 │    ├── AssessmentId
 │    ├── RiskScore
 │    ├── RiskLevel
 │    ├── EvaluatedRules
 │    └── AssessmentDate
 ├── Decision
 │    ├── DecisionType
 │    ├── DecisionDate
 │    ├── ReasonCodes
 │    └── Conditions
 ├── Referral
 │    ├── AssignedUnderwriterId
 │    ├── ReferralReason
 │    └── ReviewStatus
 └── AssessmentHistory
```

Important design considerations:

- Each underwriting case belongs to a quotation.
- A quotation may have multiple underwriting attempts over its lifecycle.
- Each reassessment should preserve historical results.
- A new assessment must not overwrite historical decisions.
- The aggregate should enforce valid state transitions.

An underwriting case should not directly own Customer or Product aggregates. It stores their identifiers and relevant assessment snapshots.

### 4.3. Domain Entities

#### UnderwritingCase

Represents the underwriting process for a quotation.

#### RiskAssessment

Represents one execution of the risk assessment process.

A case can contain multiple assessments.

#### UnderwritingCondition

Represents an additional condition attached to an underwriting approval.

Examples:

- Exclusion of a specific medical condition.
- Additional premium loading.
- Reduced coverage amount.
- Additional documentation requirements.

#### UnderwritingReferral

Represents a case requiring human intervention.

#### UnderwritingDecision

Represents an underwriting outcome.

A decision should contain:

- Decision type.
- Decision timestamp.
- Decision reason codes.
- Conditions.
- Decision source (Automated or Manual).
- Underwriter identifier when applicable.

---

## 5. Domain Status and Decision Model

### 5.1. Underwriting Case Status

Suggested statuses:

| Status | Description |
|---|---|
| Draft | Request created but not submitted for assessment. |
| Submitted | Request submitted for evaluation. |
| Assessing | Risk assessment is in progress. |
| PendingInformation | Waiting for additional information. |
| Referred | Waiting for manual underwriting review. |
| Completed | Underwriting process completed. |
| Cancelled | Underwriting request cancelled. |

### 5.2. Decision Types

| Decision | Description |
|---|---|
| Approved | Risk accepted without additional conditions. |
| ApprovedWithConditions | Risk accepted with additional conditions. |
| Declined | Risk rejected. |
| MoreInformationRequired | Additional information is needed. |
| Referred | Manual review is required. |

### 5.3. State Transition

```mermaid
stateDiagram-v2
    [*] --> Draft
    Draft --> Submitted
    Submitted --> Assessing
    Assessing --> Completed
    Assessing --> Referred
    Assessing --> PendingInformation
    Referred --> Assessing
    PendingInformation --> Submitted
    Draft --> Cancelled
    Submitted --> Cancelled
    Completed --> [*]
    Cancelled --> [*]
```

Note: A production implementation should define explicit rules for reopening or reassessing completed cases. Historical decisions must remain immutable.

---

## 6. Underwriting Rules Engine

### 6.1. Purpose

The underwriting engine evaluates submitted information against configurable underwriting rules.

The engine should be independent of the core underwriting aggregate.

### 6.2. Example Rules

For a health insurance product:

| Rule | Condition | Result |
|---|---|---|
| Age Rule | Age exceeds maximum eligible age | Declined |
| Medical History | Existing high-risk medical condition | Referred |
| Coverage Limit | Requested coverage exceeds automatic approval limit | Referred |
| Missing Information | Required medical information is missing | MoreInformationRequired |
| Standard Risk | All mandatory rules pass | Approved |

These are illustrative rules. Actual rules depend on the insurance product and insurer's underwriting policy.

### 6.3. Rule Execution

Suggested execution pipeline:

```text
UnderwritingRequest
        |
        v
Risk Information Validation
        |
        v
Load Applicable Rule Set
        |
        v
Execute Underwriting Rules
        |
        v
Collect Rule Results
        |
        v
Evaluate Decision
        |
        v
UnderwritingDecision
```

### 6.4. Rule Versioning

Underwriting rules must support versioning.

For example:

- Product A: Underwriting Rule Version 1.
- Product A: Underwriting Rule Version 2.

Every assessment must record the exact rule version used.

This ensures that historical underwriting decisions remain explainable and auditable even when rules change.

### 6.5. Rule Evaluation Results

Each executed rule should produce:

- Rule ID.
- Rule version.
- Evaluation result.
- Result code.
- Relevant input references.
- Evaluation timestamp.

Avoid storing unnecessary sensitive customer information in rule execution logs.

---

## 7. Database Design

Suggested relational database: PostgreSQL.

### 7.1. underwriting_cases

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| tenant_id | UUID | Tenant identifier |
| quotation_id | UUID | Related quotation |
| customer_id | UUID | Related customer |
| product_id | UUID | Related product |
| status | VARCHAR | Current case status |
| current_assessment_id | UUID | Current assessment |
| created_at | TIMESTAMPTZ | Creation timestamp |
| updated_at | TIMESTAMPTZ | Last update timestamp |
| row_version | BIGINT | Optimistic concurrency |

Suggested indexes:

- Unique (tenant_id, quotation_id, case_number or attempt_number).
- Index (tenant_id, customer_id).
- Index (tenant_id, status).

Business constraint: define whether a quotation can have multiple underwriting cases or only one active case. Historical attempts should remain queryable.

### 7.2. risk_assessments

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| underwriting_case_id | UUID | Related case |
| assessment_number | INT | Assessment sequence |
| risk_score | DECIMAL | Calculated risk score |
| risk_level | VARCHAR | Risk classification |
| rule_set_version | VARCHAR | Applied rule version |
| assessment_status | VARCHAR | Execution status |
| evaluated_at | TIMESTAMPTZ | Evaluation timestamp |
| completed_at | TIMESTAMPTZ | Completion timestamp |

### 7.3. underwriting_decisions

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| underwriting_case_id | UUID | Related case |
| assessment_id | UUID | Related assessment |
| decision_type | VARCHAR | Decision outcome |
| decision_source | VARCHAR | Automated or Manual |
| decision_by | UUID | Underwriter identifier |
| reason_codes | JSONB | Decision reasons |
| conditions | JSONB | Approval conditions |
| decided_at | TIMESTAMPTZ | Decision timestamp |

Decisions should be append-only from a business perspective. Corrections should create new decision records rather than silently rewriting historical decisions.

### 7.4. underwriting_referrals

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| underwriting_case_id | UUID | Related case |
| assigned_underwriter_id | UUID | Assigned underwriter |
| referral_reason | TEXT | Referral reason |
| review_status | VARCHAR | Review status |
| assigned_at | TIMESTAMPTZ | Assignment timestamp |
| completed_at | TIMESTAMPTZ | Completion timestamp |

### 7.5. underwriting_conditions

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| decision_id | UUID | Related decision |
| condition_type | VARCHAR | Condition type |
| description | TEXT | Condition description |
| metadata | JSONB | Additional condition data |

### 7.6. underwriting_rule_sets

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| product_id | UUID | Related product |
| version | VARCHAR | Rule set version |
| status | VARCHAR | Draft, Active, Retired |
| effective_from | TIMESTAMPTZ | Effective date |
| effective_to | TIMESTAMPTZ | Expiration date |
| created_at | TIMESTAMPTZ | Creation timestamp |

### 7.7. underwriting_rules

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| rule_set_id | UUID | Related rule set |
| code | VARCHAR | Rule code |
| name | VARCHAR | Rule name |
| description | TEXT | Rule description |
| priority | INT | Execution priority |
| rule_definition | JSONB | Rule configuration |
| is_active | BOOLEAN | Activation status |

### 7.8. assessment_rule_results

| Column | Type | Description |
|---|---|---|
| id | UUID | Primary key |
| assessment_id | UUID | Related assessment |
| rule_id | UUID | Executed rule |
| rule_version | VARCHAR | Executed version |
| result | VARCHAR | Pass, Fail, Refer, etc. |
| result_code | VARCHAR | Result code |
| details | JSONB | Evaluation details |

---

## 8. Integration Architecture

### 8.1. Service Dependencies

| Service | Communication | Purpose |
|---|---|---|
| API Gateway | GraphQL | External API entry point |
| Identity Service | Token validation / identity context | Authentication |
| Quotation Service | GraphQL / SNS | Receive quotation and application information |
| Product Service | GraphQL / local snapshot | Retrieve product underwriting configuration |
| Policy Service | SNS | Notify underwriting completion |
| Notification Service | SNS | Notify relevant stakeholders |

The exact integration mechanism should depend on the business operation.

### 8.2. Important Architecture Decision

Underwriting Service should not query Customer Service and Product Service for every rule execution.

Instead:

1. Quotation Service submits the required underwriting information.
2. Underwriting Service stores an immutable snapshot of the relevant information.
3. Product underwriting configuration is retrieved and versioned.
4. The assessment uses these snapshots.

This provides:

- Reduced runtime coupling.
- Reproducible assessments.
- Better auditability.
- Independence from temporary downstream service failures.

The service should only store the information necessary for underwriting.

### 8.3. SNS Events

Suggested published events:

| Event | Description |
|---|---|
| UnderwritingRequested | An underwriting request has been created. |
| UnderwritingAssessmentCompleted | Risk assessment has finished. |
| UnderwritingReferred | Manual review is required. |
| UnderwritingInformationRequested | Additional information is required. |
| UnderwritingApproved | Underwriting has been approved. |
| UnderwritingApprovedWithConditions | Conditional approval has been issued. |
| UnderwritingDeclined | Underwriting has been declined. |

Suggested event payload:

```json
{
  "eventId": "uuid",
  "eventType": "UnderwritingApproved",
  "occurredAt": "2026-12-15T10:00:00Z",
  "tenantId": "uuid",
  "data": {
    "underwritingCaseId": "uuid",
    "quotationId": "uuid",
    "customerId": "uuid",
    "productId": "uuid",
    "decisionId": "uuid",
    "decisionType": "Approved"
  }
}
```

Avoid publishing sensitive medical or personal information in SNS events.

Use the Transactional Outbox Pattern to ensure that database state changes and event publication are reliable.

Consumers must implement idempotency because SNS-based event delivery may result in duplicate processing.

---

## 9. GraphQL API Design

The service exposes GraphQL APIs through the unified API Gateway.

### 9.1. Queries

```graphql
type Query {
    underwritingCase(id: UUID!): UnderwritingCase
    underwritingCases(
        filter: UnderwritingCaseFilterInput
        pagination: PaginationInput
    ): UnderwritingCaseConnection

    riskAssessment(id: UUID!): RiskAssessment

    underwritingDecision(id: UUID!): UnderwritingDecision
}
```

### 9.2. Mutations

```graphql
type Mutation {
    submitUnderwritingRequest(
        input: SubmitUnderwritingRequestInput!
    ): UnderwritingCase!

    reassessUnderwritingCase(
        input: ReassessUnderwritingCaseInput!
    ): RiskAssessment!

    assignUnderwriter(
        input: AssignUnderwriterInput!
    ): UnderwritingReferral!

    submitManualUnderwritingDecision(
        input: ManualUnderwritingDecisionInput!
    ): UnderwritingDecision!

    requestAdditionalInformation(
        input: RequestAdditionalInformationInput!
    ): UnderwritingCase!

    cancelUnderwritingCase(
        id: UUID!
    ): UnderwritingCase!
}
```

### 9.3. Example Input

```graphql
input SubmitUnderwritingRequestInput {
    quotationId: UUID!
    customerId: UUID!
    productId: UUID!
    applicationSnapshot: JSON!
    idempotencyKey: String!
}
```

The actual application snapshot should be a product-specific contract rather than an unrestricted JSON structure in a mature implementation.

---

## 10. Security and Authorization

Underwriting data may contain highly sensitive personal and medical information.

Suggested permissions:

| Permission | Description |
|---|---|
| underwriting.case.read | View underwriting cases |
| underwriting.case.create | Create underwriting cases |
| underwriting.case.assess | Execute risk assessment |
| underwriting.case.review | Review referred cases |
| underwriting.case.decide | Make manual decisions |
| underwriting.case.assign | Assign underwriters |
| underwriting.rule.read | View underwriting rules |
| underwriting.rule.manage | Manage underwriting rules |

Important requirements:

- Validate JWT through the established Identity/SSO architecture.
- Enforce tenant isolation.
- Apply role-based and permission-based authorization.
- Restrict access to sensitive customer information.
- Record all manual decisions in audit logs.
- Encrypt sensitive data at rest and in transit.

---

## 11. Non-Functional Requirements

### Reliability

- Idempotent underwriting request submission.
- Transactional Outbox for event publication.
- Retry and dead-letter handling for failed event delivery.
- Optimistic concurrency for aggregate updates.

### Performance

- Rule execution should be efficient.
- Avoid synchronous calls to multiple downstream services during assessment.
- Support asynchronous processing for complex assessments.

### Auditability

Every assessment must preserve:

- Input snapshot version.
- Rule set version.
- Rule execution results.
- Final decision.
- Decision source.
- Decision timestamp.
- Manual reviewer identity when applicable.

### Security

- Tenant isolation.
- Encryption.
- Least-privilege authorization.
- Sensitive data minimization.
- Audit access to sensitive information.

---

## 12. Suggested Solution Structure

```text
src/
├── Insurance.Underwriting.Api/
│   ├── GraphQL/
│   ├── Mutations/
│   ├── Queries/
│   └── Authorization/
│
├── Insurance.Underwriting.Application/
│   ├── Commands/
│   │   ├── SubmitUnderwritingRequest/
│   │   ├── AssessUnderwritingCase/
│   │   ├── ReassessUnderwritingCase/
│   │   ├── AssignUnderwriter/
│   │   └── SubmitManualDecision/
│   ├── Queries/
│   ├── DTOs/
│   ├── Interfaces/
│   └── Behaviors/
│
├── Insurance.Underwriting.Domain/
│   ├── Aggregates/
│   │   └── UnderwritingCaseAggregate/
│   ├── Entities/
│   ├── ValueObjects/
│   ├── Enums/
│   ├── Events/
│   ├── Rules/
│   └── Exceptions/
│
├── Insurance.Underwriting.Infrastructure/
│   ├── Persistence/
│   │   ├── Configurations/
│   │   └── Migrations/
│   ├── Messaging/
│   ├── RuleEngine/
│   ├── ExternalServices/
│   └── Repositories/
│
└── Insurance.Underwriting.Worker/
    ├── Consumers/
    ├── Jobs/
    └── Outbox/
```

### Testing

```text
tests/
├── Insurance.Underwriting.UnitTests/
├── Insurance.Underwriting.IntegrationTests/
├── Insurance.Underwriting.ArchitectureTests/
└── Insurance.Underwriting.ContractTests/
```

---

## 13. Deployment

Target infrastructure:

- AWS EC2.
- PostgreSQL.
- AWS SNS.
- AWS SQS for durable asynchronous consumption where required.
- AWS CDK.
- Docker.

Suggested deployment configuration:

```text
deployment/
├── docker/
│   └── Dockerfile
├── aws/
│   ├── cdk/
│   └── environments/
│       ├── development.yaml
│       ├── staging.yaml
│       └── production.yaml
└── README.md
```

The service should have independent deployment and database ownership.

---

## 14. Important Business Decisions

The following decisions should be finalized before implementation.

| # | Question | Recommendation |
|---|---|---|
| 1 | Can one quotation have multiple underwriting attempts? | Yes, preserve assessment history. |
| 2 | Should underwriting support automatic and manual review? | Yes. |
| 3 | Should underwriting own premium calculation? | No. |
| 4 | Should underwriting store customer information? | Only the required immutable assessment snapshot. |
| 5 | Should rules be configurable? | Yes, with versioning. |
| 6 | Can an approved case be reassessed? | Yes, under explicit business conditions. |
| 7 | Should decisions be overwritten? | No, maintain decision history. |
| 8 | Should underwriting call Product Service for every assessment? | No, use versioned product configuration snapshots. |
| 9 | Should underwriting run synchronously? | Support synchronous simple cases and asynchronous complex cases. |

---

## 15. Implementation Scope

### Phase 1: Core Underwriting

- [ ] Define UnderwritingCase aggregate.
- [ ] Implement underwriting request submission.
- [ ] Implement risk assessment.
- [ ] Implement basic rule engine.
- [ ] Implement underwriting decisions.
- [ ] Persist assessment history.
- [ ] Publish underwriting events.

### Phase 2: Manual Underwriting

- [ ] Implement underwriting referrals.
- [ ] Implement underwriter assignment.
- [ ] Implement manual decisions.
- [ ] Implement additional information requests.
- [ ] Implement audit history.

### Phase 3: Advanced Underwriting

- [ ] Configurable rule management.
- [ ] Rule versioning.
- [ ] Advanced risk classification.
- [ ] Product-specific underwriting policies.
- [ ] Advanced reporting and analytics.

---

## 16. Definition of Done

The service is considered complete when:

- Underwriting requests can be submitted.
- Risk assessments can be executed.
- Rules can determine underwriting outcomes.
- Manual underwriting is supported.
- Decisions and conditions are persisted.
- Assessment history is preserved.
- Events are published reliably.
- Quotation Service can consume underwriting decisions.
- Authentication and authorization are enforced.
- Unit and integration tests are implemented.
- AWS deployment configuration is available.
- README documents business rules, APIs, architecture, and deployment.

---

## 17. Summary

`insurance-underwriting-service` owns the insurance risk evaluation and underwriting decision process.

Its central domain concept is `UnderwritingCase`.

Its primary responsibility is answering:

**Should the insurer accept this risk, and under what conditions?**

It must remain independent from:

- Customer management.
- Product management.
- Quotation management.
- Premium calculation.
- Policy issuance.

The service should be designed around explicit domain rules, immutable assessment history, versioned underwriting policies, and reliable event-driven integration.