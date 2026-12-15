#!/usr/bin/env bash
# Runs the new version once with "--mode migrate", as a one-off ECS task, and fails if it fails.
# Called by terraform_data.migrations in migrations.tf, with the variables below set.
set -euo pipefail
: "${CLUSTER:?}" "${TASK_DEFINITION:?}" "${SUBNETS:?}" "${SECURITY_GROUP:?}" "${LOG_GROUP:?}"

network="awsvpcConfiguration={subnets=[$SUBNETS],securityGroups=[$SECURITY_GROUP],assignPublicIp=ENABLED}"
overrides='{"containerOverrides":[{"name":"app","command":["--mode","migrate"]}]}'

task=$(aws ecs run-task --cluster "$CLUSTER" --task-definition "$TASK_DEFINITION" --launch-type FARGATE \
  --network-configuration "$network" --overrides "$overrides" --started-by migrations \
  --query 'tasks[0].taskArn' --output text)
echo "Running migrations in task ${task##*/}"

# Up to 20 minutes. The waiter gives up after 10, and a stopped task is final, so wait twice if needed.
aws ecs wait tasks-stopped --cluster "$CLUSTER" --tasks "$task" ||
  aws ecs wait tasks-stopped --cluster "$CLUSTER" --tasks "$task"

read -r exit_code reason < <(aws ecs describe-tasks --cluster "$CLUSTER" --tasks "$task" \
  --query 'tasks[0].[containers[0].exitCode, stoppedReason]' --output text)
if [ "$exit_code" != "0" ]; then
  echo "::error::Migrations failed (exit code $exit_code: $reason). The running version is unchanged."
  echo "Its output is in CloudWatch Logs: $LOG_GROUP, stream app/app/${task##*/}"
  exit 1
fi
echo "Migrations done"
