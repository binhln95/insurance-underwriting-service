#!/bin/bash
# LocalStack "ready" hook: creates the SNS topics and SQS queues the Underwriting service uses, mirroring what the CDK
# stacks create on AWS (insurance-platform-infrastructure: UnderwritingStack + QuotationStack).
#
#   Topics:  insurance-local-{underwriting,quotation}-events
#   Inbox:   insurance-local-underwriting-inbox  <- quotation topic (ApplicationSubmitted, ApplicationWithdrawn), raw delivery
#            insurance-local-underwriting-inbox-dlq  (after 5 failed receives)
#   Observer (to see what Underwriting publishes, as Quotation would):
#            insurance-local-quotation-inbox <- underwriting topic (UnderwritingStarted/Approved/Rejected/...)
#
# The names match insurance-quotation-service's LocalStack, so `make up-e2e` can use that one instead.
set -euo pipefail

REGION="${AWS_DEFAULT_REGION:-ap-southeast-1}"
ACCOUNT=000000000000
PREFIX=insurance-local

topic_arn() { echo "arn:aws:sns:${REGION}:${ACCOUNT}:${PREFIX}-$1-events"; }
queue_arn() { echo "arn:aws:sqs:${REGION}:${ACCOUNT}:$1"; }

for producer in underwriting quotation; do
  awslocal sns create-topic --region "$REGION" --name "${PREFIX}-${producer}-events" >/dev/null
done

create_queue() { # name [dlq-name]
  local attrs='{"VisibilityTimeout":"60","ReceiveMessageWaitTimeSeconds":"20"}'
  if [ -n "${2:-}" ]; then
    awslocal sqs create-queue --region "$REGION" --queue-name "$2" >/dev/null
    attrs=$(printf '{"VisibilityTimeout":"60","ReceiveMessageWaitTimeSeconds":"20","RedrivePolicy":"{\\"deadLetterTargetArn\\":\\"%s\\",\\"maxReceiveCount\\":\\"5\\"}"}' "$(queue_arn "$2")")
  fi
  awslocal sqs create-queue --region "$REGION" --queue-name "$1" --attributes "$attrs" >/dev/null
}

subscribe() { # topic-producer queue filter-json
  awslocal sns subscribe --region "$REGION" \
    --topic-arn "$(topic_arn "$1")" \
    --protocol sqs \
    --notification-endpoint "$(queue_arn "$2")" \
    --attributes "{\"RawMessageDelivery\":\"true\",\"FilterPolicy\":$(printf '%s' "$3" | python3 -c 'import json,sys;print(json.dumps(sys.stdin.read()))')}" >/dev/null
}

# Underwriting's inbox: only the events it handles.
create_queue "${PREFIX}-underwriting-inbox" "${PREFIX}-underwriting-inbox-dlq"
subscribe quotation "${PREFIX}-underwriting-inbox" '{"eventType":["ApplicationSubmitted","ApplicationWithdrawn"]}'

# What Quotation would receive from Underwriting.
create_queue "${PREFIX}-quotation-inbox"
subscribe underwriting "${PREFIX}-quotation-inbox" \
  '{"eventType":["UnderwritingStarted","UnderwritingApproved","UnderwritingRejected","UnderwritingMoreInformationRequired","UnderwritingReferred"]}'

echo "underwriting messaging ready: topics + queues created in ${REGION}"
