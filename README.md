# sum-history

Upload an `.xlsx` file, pick a column, get its sum. Results are saved: users see their own history, and admins see
everyone's and manage users. A proof of concept; see [BRIEF.md](BRIEF.md) for the goal and decisions.

ASP.NET Core and Blazor WebAssembly on .NET 11, with PostgreSQL 18.

Built from the [poc](https://github.com/lunky/poc) template, as its second experiment. poc holds the reusable
template and the process for starting a new project; this repo adds what it lacks: a database (PostgreSQL on RDS),
migrations as their own deploy step, and a tested rollback, restore and password rotation.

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

## Deploying

Merging to `main` is the only step. `deploy.yml` runs the tests, pushes an image tagged with the commit, applies
`infra/app` and checks that the new version is the one running. Pull requests run the tests and post the Terraform
plan as a comment. Every merge deploys, including documentation changes.

The first deploy creates everything, including the database, and takes much longer than later ones.

Database migrations run as their own step, before the new version starts: `infra/app/migrations.tf` runs the new image
once with `--mode migrate`. If that fails, the deploy stops and the old version keeps running. Outside Development,
the app refuses to start if migrations are missing; `dotnet run` migrates when it starts.

## Going back to an earlier version

If a release is wrong but running, undo it the same way it arrived:

1. On GitHub, open the merged pull request and click **Revert**. That opens a new pull request.
2. Wait for its checks, then merge it. The pipeline deploys the previous code as a new version.

This takes about 10 minutes: around 2 for the checks and 5 to 6 for the deploy. Things to know:

- **The database isn't reverted.** The previous version runs against the newer schema, which is why migrations may
  only add things, such as nullable columns. If a migration has to be undone, write a new one.
- A version that **can't start** needs no action to keep the site up: ECS rolls back by itself and the pipeline fails.
  Revert it anyway, or the next merge deploys it again.
- Faster in an emergency: re-run the deploy workflow of the last good commit from the Actions tab. That redeploys its
  image and infrastructure, but `main` still holds the bad change, so revert it too.

## Cost, pausing and teardown

Roughly $56 USD a month while running. Paused, about 50 to 60 cents, mostly the DNS zone.

**Pausing deletes every user, result and database backup.** In `infra/app`, with `AWS_PROFILE=sum-history-dev` and a
`terraform.tfvars` made from the example:

```bash
terraform init -backend-config="bucket=<state bucket>"
terraform destroy -var image_tag=none
gh workflow disable deploy.yml      # or the next merge brings the site back
```

To bring it back, run `gh workflow enable deploy.yml`, then `gh workflow run deploy.yml`. The first admin is recreated
from the SSM parameters. Expect two emails, "ALARM" and then "OK": the alarm goes off until the new load balancer has
reported its first healthy minutes.

To remove everything:

1. Destroy `infra/app` as above. This is where the money goes.
2. Empty the ECR repository and the state bucket, including old object versions, then run `terraform destroy` in
   `infra/bootstrap`. This also removes the NS record from the parent domain.
3. Delete the two SSM parameters.
4. Optionally, close the AWS account.

## Not done / would do next

- The database connection is encrypted, but the server's certificate isn't checked.
- The keys that protect sign-in cookies are stored unencrypted in the database.
- The app uses the database's master user, not a separate one with fewer rights.
- Every request re-checks the user in the database, so role changes apply at once. Busier sites would cache this.
- Lists return everything, without paging.
- Anyone who knows an email address can lock that account for 5 minutes by failing to sign in.
- Users can't be deleted, only given a new password or role.
- Pausing the site deletes its data, because the database has no deletion protection or final snapshot.
- One task and a single-AZ database, so losing either means downtime.
- The site-down alarm took about 10 minutes to fire when no task was left, not the 3 it is set for. The metric stops
  reporting then, and missing data already counts as down, so the cause isn't known yet. A second alarm on the load
  balancer's 5xx count, which keeps reporting while the site is down, would be the next thing to try.
- The app runs in public subnets with a public IP, to avoid paying for NAT. Only the load balancer can reach it.
- Traffic between the load balancer and the app is plain HTTP, inside the VPC.
- Image tags can be overwritten, and the pipeline's roles are broader than they should be (see `infra/bootstrap`).
- Not built: public sign-up, email, external login, two-factor, passkeys, Aspire, Multi-AZ or read replicas, more than
  one environment or task, preview environments, NAT or private subnets for the app, WAF, fuller monitoring, tighter IAM.

## Exceptions

Requirements from [REQUIREMENTS.md](REQUIREMENTS.md) that aren't met yet.

| ID | Why it isn't met | Risk accepted by | Revisit when |
|---|---|---|---|
| F6 | Destroying the database needs no extra step: pausing the site relies on it | Owner, in BRIEF.md | Before real users |
| H1 | Browser checks were scripted but aren't in the repo or pipeline | | The UI starts changing often |
| H3 | No accessibility checks have been run | | Before real users |
| J5 | No retention rule: results stay until someone deletes them | | Before real users |
| J6 | No security review | | Before real users |
