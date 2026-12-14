# sum-history

Upload an `.xlsx` file, pick a column, get its sum. Results are saved: users see their own history, and admins see
everyone's and manage users. A proof of concept; see [BRIEF.md](BRIEF.md) for the goal and decisions.

ASP.NET Core and Blazor WebAssembly on .NET 11, with PostgreSQL 18.

## Run it locally

Needs the .NET 11 SDK and Docker.

```bash
docker compose up -d --wait
dotnet run --project src/SumHistory        # http://localhost:5143
```

Sign in as `demo@example.com` / `throwaway`, an admin. This login exists only in Development.

```bash
dotnet test                                # starts its own PostgreSQL in a container
dotnet format --verify-no-changes
docker compose down -v                     # also deletes the local data
```

Add a migration (only additive ones: the old version keeps running against the new schema during a deploy):

```bash
dotnet tool restore
dotnet ef migrations add <Name> --project src/SumHistory -o Data/Migrations
```

Build the container with `dotnet publish src/SumHistory -c Release /t:PublishContainer`. It listens on 8080.

## Settings

The app won't start if one it needs is missing.

| Setting | Notes |
|---|---|
| `Database:Host`, `Database:Name`, `Database:Username` | Required. `Database:Port` defaults to 5432 |
| `Database:Password` or `Database:PasswordSecretArn` | Exactly one. The ARN is an RDS-managed secret, read for each new connection so that rotation doesn't break the app |
| `Database:SslMode` | Defaults to `Require` |
| `Admin:Email`, `Admin:Password` | Needed only while there is no admin. Creates the first one |

## AWS setup (once, by hand)

`infra/bootstrap` creates what the pipeline itself needs: the state bucket, image registry, GitHub sign-in and roles,
DNS zone, and alerts. Copy `terraform.tfvars.example` to `terraform.tfvars`, fill it in, then run `terraform init` and
`terraform apply` there.

- **Back up `infra/bootstrap/terraform.tfstate`.** It is the only copy, and git ignores it.
- Click the link in the email AWS sends, or no alarm is delivered.
- Create the first admin's sign-in as two `SecureString` SSM parameters: `/sum-history/dev/admin/email` and
  `/sum-history/dev/admin/password`.
- Set the GitHub repository variables `AWS_ACCOUNT_ID`, `AWS_REGION`, `AWS_PLAN_ROLE_ARN`, `AWS_APPLY_ROLE_ARN`,
  `ECR_REPOSITORY_URL`, `TF_STATE_BUCKET` and `DOMAIN_NAME`.
- Turn on Dependabot alerts and security updates for the repo.

## Not done / would do next

- Migrations run when the app starts. Safe only while a single task runs.
- The database connection is encrypted, but the server's certificate isn't checked.
- The keys that protect sign-in cookies are stored unencrypted in the database.
- The app uses the database's master user, not a separate one with fewer rights.
- Every request re-checks the user in the database, so role changes apply at once. Busier sites would cache this.
- Lists return everything, without paging.
- Anyone who knows an email address can lock that account for 5 minutes by failing to sign in.
- Users can't be deleted, only given a new password or role.
- Not built: public sign-up, email, external login, two-factor, passkeys, Aspire, Multi-AZ or read replicas, more than
  one environment or task, preview environments, NAT or private subnets for the app, WAF, fuller monitoring, tighter IAM.

## Exceptions

Requirements from [REQUIREMENTS.md](REQUIREMENTS.md) that aren't met yet. Infrastructure is added in later slices.

| ID | Why it isn't met | Risk accepted by | Revisit when |
|---|---|---|---|
| F1 | Migrations run at app startup, because only one task runs | Owner, in BRIEF.md | Slice 5 |
| H1 | Browser checks were scripted but aren't in the repo or pipeline | | The UI starts changing often |
| H3 | No accessibility checks have been run | | Before real users |
| J5 | No retention rule: results stay until someone deletes them | | Before real users |
| J6 | No security review | | Before real users |
