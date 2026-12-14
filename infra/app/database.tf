resource "aws_db_subnet_group" "main" {
  name        = local.name
  description = "Private subnets for the database"
  subnet_ids  = aws_subnet.private[*].id
}

resource "aws_db_instance" "main" {
  identifier     = local.name
  engine         = "postgres"
  engine_version = "18" # RDS picks the minor version, and applies minor updates itself
  instance_class = "db.t4g.micro"

  storage_type      = "gp3"
  allocated_storage = 20
  storage_encrypted = true

  db_name  = "sumhistory"
  username = "sumhistory"
  # RDS creates the password, keeps it in Secrets Manager and rotates it, so it never reaches Terraform state.
  manage_master_user_password = true

  db_subnet_group_name   = aws_db_subnet_group.main.name
  vpc_security_group_ids = [aws_security_group.database.id]
  port                   = local.db_port
  publicly_accessible    = false
  multi_az               = false # POC shortcut: losing its availability zone means downtime

  backup_retention_period = 7
  apply_immediately       = true

  # POC shortcut: destroying this stack to pause the site deletes the data, and its backups, for good.
  skip_final_snapshot = true
  deletion_protection = false
}
