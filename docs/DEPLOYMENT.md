# Deployment

Production runs on the free Azure tiers chosen in [ADR 0007](adr/0007-low-cost-azure-hosting.md). This guide sets it up from an empty subscription. Use the **same region** for every resource.

> **Secrets never go in the repo.** The connection string, bootstrap password and publish profile live in App Service settings and GitHub secrets only.

## 1. Resource group

Portal → **Resource groups** → **Create**: name `rg-volleyball`, pick your region.

## 2. Azure SQL Database (free offer)

Portal → **Azure SQL** → **SQL databases** → **Create**.

1. Click **Apply offer** on the free-offer banner at the top. If it isn't shown, the subscription has already used its free databases.
2. **Basics:** resource group `rg-volleyball`. Database name `volleyball`. **Server → Create new**: a globally unique name (e.g. `sql-volleyball-<something>`), same region, authentication **Use SQL authentication**, with an admin login and a strong password you store in a password manager.
3. **Free database offer:** when the free limit is reached → **Auto-pause the database until next month**. Never choose "continue using for additional charges".
4. **Networking:** connectivity **Public endpoint**. **Allow Azure services and resources to access this server → Yes**. **Add current client IP address → Yes**, so you can run migrations from your PC.
5. **Review + create.**

Then open the database → **Connection strings** → copy the **ADO.NET (SQL authentication)** string and replace `{your_password}`.

## 3. Create the schema (optional)

The Deploy workflow applies migrations automatically (step 7). To create the schema right away from your PC instead, run this from the repo root. Use **single quotes**, so characters like `$` or `!` in the password aren't changed by the shell, and never save the string to a file:

```bash
dotnet ef database update --project src/VolleyballTeam.Infrastructure --startup-project src/VolleyballTeam.Web --connection '<ADO.NET connection string>'
```

## 4. App Service (F1 Free)

Portal → **App Services** → **Create** → **Web App**.

1. **Basics:** resource group `rg-volleyball`, a name (newer apps get a unique hostname such as `<name>-<random>.<region>.azurewebsites.net`; see **Overview → Default domain**), **Publish: Code**, **Runtime stack: .NET 10 (LTS)**, **OS: Linux**, same region.
2. **Pricing plan:** create a new Linux plan and choose **Free F1**. Use *Explore pricing plans* if it defaults to a paid tier.
3. **Deployment:** leave continuous deployment **disabled**; this repo has its own workflow.
4. **Monitoring:** Application Insights **No** (it can be added later).
5. **Review + create.**

## 5. Configure the app

Open the web app:

1. **Settings → Environment variables → Connection strings → Add:** name `DefaultConnection`, value the ADO.NET string, type **SQLAzure**.
2. **Settings → Environment variables → App settings → Add** the one-time bootstrap values (the first club and your owner login):

   | Name | Value |
   |---|---|
   | `Bootstrap__ClubName` | your club's name |
   | `Bootstrap__ClubSlug` | URL name, lowercase with dashes (e.g. `lakeside-vbc`) |
   | `Bootstrap__TimeZoneId` | e.g. `America/Toronto` |
   | `Bootstrap__AdminEmail` | your login email |
   | `Bootstrap__AdminPassword` | a strong password (10+ chars, upper, lower, digit, symbol) |
   | `Bootstrap__AdminFirstName` / `Bootstrap__AdminLastName` | your name |
   | `Bootstrap__TeamName` / `Bootstrap__TeamSeason` | optional first team, e.g. `16U` / `2026-27` |

3. **Settings → Configuration → General settings:** **SCM Basic Auth Publishing Credentials → On** (required for publish-profile deploys). Under **Settings → Configuration**, also confirm **HTTPS Only → On**.
4. **Apply / Save** (the app restarts).

## 6. Connect GitHub

1. Web app **Overview → Download publish profile**.
2. GitHub repo → **Settings → Secrets and variables → Actions**:
   - **Secrets → New repository secret:** `AZURE_WEBAPP_PUBLISH_PROFILE` = the full contents of the downloaded file. Delete the file afterwards.
   - **Secrets → New repository secret:** `AZURE_SQL_CONNECTION_STRING` = the ADO.NET connection string with the real password (the same value as `DefaultConnection`).
   - **Variables → New repository variable:** `AZURE_WEBAPP_NAME` = the web app name.

## 7. Deploy

Merge to `main`. CI runs, and when it passes, the **Deploy** workflow:

1. publishes the app,
2. builds an EF Core migration bundle and applies any pending migrations to Azure SQL ([ADR 0010](adr/0010-apply-migrations-in-deploy-pipeline.md)),
3. deploys to App Service.

If the migration step fails, nothing is deployed. The workflow can also be run manually from **Actions → Deploy → Run workflow**. If the migration step reports that the client IP isn't allowed, confirm **Allow Azure services and resources to access this server** is ticked on the SQL server's **Networking** page.

The first start creates your club and owner account from the bootstrap settings. Browse to the app's **Default domain**, sign in, and confirm you land on `/<your-slug>`.

## 8. Remove the bootstrap password

Once you can sign in, delete `Bootstrap__AdminPassword` (and the other `Bootstrap__*` settings if you like) from **App settings** and save. Bootstrap never runs again once a club exists, but the password shouldn't sit in config.

## 9. Email (Azure Communication Services)

Invitations, password resets and announcements are sent through Azure Communication Services (ACS), using its free Azure-managed sender domain. Until this is set up, the app saves invitations but can't email them.

1. Portal → **Email Communication Services** → **Create**: resource group `rg-volleyball`, any name, **Data location** of your choice (e.g. Canada).
2. Open it → **Provision domains** → **Add domain** → **Azure managed domain**. It creates a domain like `xxxxxxxx.azurecomm.net` with a `DoNotReply` sender.
3. Portal → **Communication Services** → **Create**: same resource group and the same data location.
4. Open it → **Email → Domains** → **Connect domain**: choose the email service and the managed domain from step 2.
5. Open it → **Settings → Keys** → copy the **Connection string**.
6. Web app → **Environment variables → App settings**, add:

   | Name | Value |
   |---|---|
   | `Email__ConnectionString` | the connection string from step 5 |
   | `Email__SenderAddress` | `DoNotReply@xxxxxxxx.azurecomm.net` (the managed domain from step 2) |

7. **Apply** and save. Invite yourself at a second address to check delivery; check spam the first time.

Each email costs a fraction of a cent. The managed domain allows 5 emails a minute and 10 an hour per subscription, and that can't be raised. Announcements go out as one BCC email per team to stay within it, but invitations, password resets and announcements all share those 10 an hour ([ADR 0013](adr/0013-guardians-as-contacts.md)).

### Custom sender domain (optional)

A domain you own raises the limits to 30 emails a minute and 100 an hour (more on request), and its email is less likely to land in spam. Use a subdomain such as `mail.example.com`. It gets its own SPF record, so it doesn't clash with any email forwarding on the main domain. It also keeps spam complaints about announcements from affecting the main domain's reputation.

1. Email Communication Service → **Provision domains** → **Add domain** → **Custom domain**, and enter `mail.example.com`.
2. Add the records the portal shows at your DNS provider:
   - the domain-verification TXT record
   - an SPF TXT record
   - two DKIM CNAME records

   On Cloudflare, set the CNAMEs to **DNS only** (grey cloud), or DKIM verification fails.
3. Add a DMARC TXT record at `_dmarc.mail.example.com`: `v=DMARC1; p=none; rua=mailto:<an address you read>`. Gmail and Yahoo expect DMARC from bulk senders.
4. Click **Verify** for each record. DNS can take minutes to hours.
5. Optionally, under **MailFrom addresses**, set the display name people see (one name for every club, since the app has one sender).
6. Communication Service → **Email → Domains** → **Connect domain**, and choose the custom domain.
7. Change `Email__SenderAddress` to `DoNotReply@mail.example.com` and save.

Locally, leave `Email` empty: `appsettings.Development.json` sets `Email:LogBodyWhenNotConfigured`, so emails (including invitation and reset links) are written to the console instead.

## 10. File storage (club logos)

Club logos are stored in a private Blob Storage container and shown through short-lived read-only links. Until this is set up, Club settings says logo uploads aren't available; everything else works.

1. Portal → **Storage accounts** → **Create**: resource group `rg-volleyball`, a globally unique name (lowercase letters and digits), same region, **Primary service: Azure Blob Storage**, **Performance: Standard**, **Redundancy: LRS**. Leave **Allow enabling anonymous access on individual containers** off.
2. Open it → **Security + networking → Access keys** → copy **Connection string** (key1).
3. Web app → **Environment variables → App settings**, add `Storage__ConnectionString` with that value, and **Apply**.

The app creates its private `club-files` container on the first upload. A logo costs fractions of a cent a month.

Locally, `appsettings.Development.json` points at the Azurite storage emulator (`UseDevelopmentStorage=true`). Start it in PowerShell with `npx azurite --silent --location "$env:TEMP/azurite"` before uploading a logo; without it, the upload reports an error after a few seconds.

## Expected behaviour on the free tier

- The first request after a quiet period can take 30–60 seconds while the app and database wake up. The database connection retries automatically.
- F1 allows 60 CPU-minutes a day, which is plenty for one club.
- Monthly cost should stay at $0. The $5 budget alert is the safety net.

## Future migrations

Create the migration locally (`dotnet ef migrations add <Name> ...`), test it against LocalDB, and commit it with the model change. Pushing to `main` applies it to production before the new code goes live. Keep migrations backward compatible: add first, drop or rename in a later release. The app never migrates itself at startup.
