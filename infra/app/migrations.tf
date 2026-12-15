# Migrations run once per deploy, as their own step, before the service gets the new version. If they fail, this
# apply fails and the service keeps running the old version. Migrations must therefore only add things: the old
# version keeps running against the new schema for a while, and a rollback doesn't undo them.
resource "terraform_data" "migrations" {
  # A new task definition means a new image, so possibly new migrations.
  triggers_replace = [aws_ecs_task_definition.app.arn]

  provisioner "local-exec" {
    command = "${path.module}/migrate.sh"

    environment = {
      AWS_REGION      = var.region
      CLUSTER         = aws_ecs_cluster.main.name
      TASK_DEFINITION = aws_ecs_task_definition.app.arn
      SUBNETS         = join(",", aws_subnet.public[*].id)
      SECURITY_GROUP  = aws_security_group.app.id
      LOG_GROUP       = aws_cloudwatch_log_group.app.name
    }
  }

  # Everything the one-off task needs to reach the database and read its settings.
  depends_on = [
    aws_db_instance.main,
    aws_iam_role_policy.read_credentials,
    aws_iam_role_policy.read_database_secret,
    aws_iam_role_policy_attachment.task_execution,
    aws_route_table_association.public,
    aws_vpc_security_group_egress_rule.app_out,
    aws_vpc_security_group_egress_rule.app_to_database,
    aws_vpc_security_group_ingress_rule.database_from_app,
  ]
}
