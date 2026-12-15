locals {
  # Built from names rather than looked up, so no secret value ever reaches Terraform or its state.
  image_repository     = "${var.aws_account_id}.dkr.ecr.${var.region}.amazonaws.com/${var.project}"
  parameter_arn_prefix = "arn:aws:ssm:${var.region}:${var.aws_account_id}:parameter/${var.project}/${var.environment}/admin"
  admin_email_arn      = "${local.parameter_arn_prefix}/email"
  admin_password_arn   = "${local.parameter_arn_prefix}/password"

  # Both roles below are only for ECS tasks in this account.
  ecs_tasks_assume_role = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Effect    = "Allow"
      Action    = "sts:AssumeRole"
      Principal = { Service = "ecs-tasks.amazonaws.com" }
      Condition = {
        StringEquals = { "aws:SourceAccount" = var.aws_account_id }
      }
    }]
  })
}

resource "aws_cloudwatch_log_group" "app" {
  name              = "/ecs/${local.name}"
  retention_in_days = 14
}

resource "aws_ecs_cluster" "main" {
  name = local.name
}

# Used by ECS to start the task. The app itself can't use this one.
resource "aws_iam_role" "task_execution" {
  name        = "${local.name}-task-execution"
  description = "ECS: pull the image, write logs and read the first admin's sign-in"

  assume_role_policy = local.ecs_tasks_assume_role
}

resource "aws_iam_role_policy_attachment" "task_execution" {
  role       = aws_iam_role.task_execution.name
  policy_arn = "arn:aws:iam::aws:policy/service-role/AmazonECSTaskExecutionRolePolicy"
}

resource "aws_iam_role_policy" "read_credentials" {
  name = "read-credentials"
  role = aws_iam_role.task_execution.id

  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [
      {
        Sid      = "ReadCredentials"
        Effect   = "Allow"
        Action   = "ssm:GetParameters"
        Resource = [local.admin_email_arn, local.admin_password_arn]
      },
      {
        # The parameters use the AWS-managed aws/ssm key, whose ARN differs per account.
        Sid      = "DecryptThroughSsm"
        Effect   = "Allow"
        Action   = "kms:Decrypt"
        Resource = "arn:aws:kms:${var.region}:${var.aws_account_id}:key/*"
        Condition = {
          StringEquals = { "kms:ViaService" = "ssm.${var.region}.amazonaws.com" }
        }
      },
    ]
  })
}

# Used by the app itself. It can read the database password and nothing else.
resource "aws_iam_role" "task" {
  name               = "${local.name}-task"
  description        = "The app: read the database password"
  assume_role_policy = local.ecs_tasks_assume_role
}

resource "aws_iam_role_policy" "read_database_secret" {
  name = "read-database-secret"
  role = aws_iam_role.task.id

  # The secret uses the AWS-managed aws/secretsmanager key, which needs no separate permission.
  policy = jsonencode({
    Version = "2012-10-17"
    Statement = [{
      Sid      = "ReadDatabaseSecret"
      Effect   = "Allow"
      Action   = "secretsmanager:GetSecretValue"
      Resource = aws_db_instance.main.master_user_secret[0].secret_arn
    }]
  })
}

resource "aws_ecs_task_definition" "app" {
  family                   = local.name
  requires_compatibilities = ["FARGATE"]
  network_mode             = "awsvpc"
  cpu                      = 256
  memory                   = 1024
  execution_role_arn       = aws_iam_role.task_execution.arn
  task_role_arn            = aws_iam_role.task.arn

  container_definitions = jsonencode([{
    name         = "app"
    image        = "${local.image_repository}:${var.image_tag}"
    essential    = true
    portMappings = [{ containerPort = local.app_port, protocol = "tcp" }]

    environment = [
      # Trust the load balancer's X-Forwarded-Proto header, so cookies are marked Secure. This is safe
      # because only the load balancer can reach the task.
      { name = "ASPNETCORE_FORWARDEDHEADERS_ENABLED", value = "true" },
      { name = "Database__Host", value = aws_db_instance.main.address },
      { name = "Database__Port", value = tostring(local.db_port) },
      # Slice 5, test 4: deliberately invalid, so this version can't start. Revert after the test.
      { name = "Database__SslMode", value = "Sometimes" },
      { name = "Database__Name", value = aws_db_instance.main.db_name },
      { name = "Database__Username", value = aws_db_instance.main.username },
      # Only the secret's ARN. The app reads the password itself, so rotation doesn't need a restart.
      { name = "Database__PasswordSecretArn", value = aws_db_instance.main.master_user_secret[0].secret_arn },
    ]

    secrets = [
      # Used only while there is no admin yet.
      { name = "Admin__Email", valueFrom = local.admin_email_arn },
      { name = "Admin__Password", valueFrom = local.admin_password_arn },
    ]

    logConfiguration = {
      logDriver = "awslogs"
      options = {
        "awslogs-group"         = aws_cloudwatch_log_group.app.name
        "awslogs-region"        = var.region
        "awslogs-stream-prefix" = "app"
      }
    }
  }])
}

resource "aws_ecs_service" "app" {
  name                  = local.name
  cluster               = aws_ecs_cluster.main.id
  task_definition       = aws_ecs_task_definition.app.arn
  launch_type           = "FARGATE"
  desired_count         = 1
  wait_for_steady_state = true # make terraform apply fail if the new version doesn't become healthy

  # Migrations run before the app answers health checks.
  health_check_grace_period_seconds = 120

  deployment_circuit_breaker {
    enable   = true
    rollback = true
  }

  network_configuration {
    subnets          = aws_subnet.public[*].id
    security_groups  = [aws_security_group.app.id]
    assign_public_ip = true
  }

  load_balancer {
    target_group_arn = aws_lb_target_group.app.arn
    container_name   = "app"
    container_port   = local.app_port
  }

  depends_on = [
    aws_lb_listener.https,
    aws_iam_role_policy.read_credentials,
    aws_iam_role_policy_attachment.task_execution,
    aws_route_table_association.public,
    aws_iam_role_policy.read_database_secret,
    aws_vpc_security_group_egress_rule.app_out,
    aws_vpc_security_group_egress_rule.app_to_database,
    aws_vpc_security_group_ingress_rule.database_from_app,
  ]
}
