# Deploying on Render

One Render web service serves both the website and the API. The database is PostgreSQL on Neon.

```
browser -> Render (Docker: ASP.NET API + the built React app) -> Neon (PostgreSQL)
```

Deploy the **`postgresql`** branch, which Render watches. `main` uses PostgreSQL too. The `sqlserver` branch needs SQL
Server, which this setup does not provide.

Do the steps in order: each one needs something from the one before.

## How a push reaches Render

1. A push to `postgresql` runs [`.github/workflows/ci.yml`](.github/workflows/ci.yml): the API tests against
   PostgreSQL, the client lint and build, and a run of the Docker image until `/health/ready` answers.
2. When every job passes, a last job, **Deploy to Render**, calls the service's deploy hook for that commit. When one
   fails, nothing is deployed and the old version stays.

The last job needs the hook address: copy **Deploy Hook** from the service's **Settings** on Render, and save it on
GitHub under **Settings > Secrets and variables > Actions** as `RENDER_DEPLOY_HOOK_URL`. Anyone with that address can
deploy the service, so never commit it. Render's own auto-deploy is off (`autoDeployTrigger` in
[`render.yaml`](render.yaml)), so one push is deployed once.

A green **Deploy to Render** job means Render accepted the request. Follow the build itself under **Events** on Render.

Migrations are not applied to your database by either step: run step 1.3 below before pushing a new one.

## 1. Database

1. Create a project on [Neon](https://neon.com), separate from the one you develop against. Pick a region near
   Singapore, where the service runs.
2. Under **Connect**, choose **.NET** to get the connection string:
   `Host=...;Database=...;Username=...;Password=...;SSL Mode=Require;Channel Binding=Require`. The API also reads the
   `postgresql://...` form, but the `dotnet ef` command below needs the `Host=...` one.
3. Create the tables from your computer, in the repository folder. Run it again after adding a migration, before the new
   code is deployed. Use the direct host here (the host name without `-pooler`).

```powershell
dotnet ef database update --project LibraryManagementSystem.Server --connection "Host=YOUR-DIRECT-HOST;Database=YOUR-DATABASE;Username=YOUR-USER;Password=YOUR-PASSWORD;SSL Mode=Require;Channel Binding=Require"
```

The API does not create tables itself, and it will not start against an empty database.

## 2. The service on Render

In the Render dashboard choose **New > Blueprint** and pick this repository and the `postgresql` branch. Render reads
[`render.yaml`](render.yaml), which sets up a free web service in Singapore and generates the signing key. It asks for
two values:

| Variable | Value |
| --- | --- |
| `ConnectionStrings__DefaultConnection` | The connection string from step 1 |
| `PasswordReset__ClientUrl` | The service's own address, such as `https://library-management-system.onrender.com` |

If Render gives the service a different address from the one you typed (the name was taken), correct
`PasswordReset__ClientUrl` afterwards. Never commit the connection string or the signing key.

These are optional, added under **Environment** on the service:

| Variable | Value |
| --- | --- |
| `Seed__SampleCatalogue` | `true` only if you want the sample books, rooms and tables |
| `Email__Host`, `Email__Port`, `Email__UserName`, `Email__Password`, `Email__FromAddress` | For password-reset email. Without `Email__Host` nothing is sent, and the log only notes that |
| `Firebase__ProjectId` and `VITE_FIREBASE_API_KEY`, `VITE_FIREBASE_AUTH_DOMAIN`, `VITE_FIREBASE_PROJECT_ID`, `VITE_FIREBASE_APP_ID` | Only for Google sign-in. The `VITE_` values are built into the website, so redeploy after changing them |
| `Firebase__ServiceAccount` | Removes deactivated accounts from Firebase. A secret. See "Google sign-in" |
| `Sentry__Dsn` | Server errors. See "Health checks, logs and alerts". Empty means off |
| `VITE_SENTRY_DSN` | Website crashes. Same section. Built into the website, so redeploy after changing it |
| `Reminders__SubscriptionWarnDays` | Default `30`: how many days before a subscription ends its holder gets one warning |

Leave `VITE_API_BASE_URL` unset: the website and the API share one address.

## 3. Google sign-in

Only if you use it: in the Firebase console, add the `onrender.com` domain under
**Authentication > Settings > Authorized domains**.

Deactivating an account also removes it from Firebase Authentication, which needs a service account key: in the console,
open **Project settings > Service accounts > Generate new private key**, and set the contents of the downloaded file as
`Firebase__ServiceAccount` on Render. Locally, set `Firebase__ServiceAccount` in `.env` to the path of the file. Never
commit the key. Without it accounts are still deactivated, and the audit log records that Firebase was not changed.

## 4. First administrator

Register an account on the deployed site. Then set `Seed__AdministratorUserName` on Render to that user name and
redeploy. The account becomes an administrator when the API starts.

## 5. Check the proxy count

The API limits requests per visitor, so it has to read the visitor's address through the proxies in front of it.

1. On Render, set `Serilog__MinimumLevel__Default` to `Debug` and redeploy.
2. Open the site and find a `Client address` line in Render's logs.
3. Compare that address with your public IP address. If it differs, raise `ReverseProxy__Hops` by one and repeat.
4. Stop at the first number that shows your own address, then remove `Serilog__MinimumLevel__Default`.

`render.yaml` sets `ReverseProxy__Hops` to `1`. If you need a higher number, change it there too, or the next Blueprint
sync puts it back. Do not set it higher than needed: visitors can write the extra entries themselves and pass as someone
else.

## 6. Health checks, logs and alerts

**Health checks.** The API answers three open addresses, none of which says more than a status and a check name:

| Address | Answers 200 when | Use it for |
| --- | --- | --- |
| `/health/live` | the process is up | "is it running?" It never touches the database, so a database outage cannot restart the API |
| `/health/ready` | the API can also reach the database and its tables | "can it serve people?" 503 when it cannot |
| `/health/jobs` | the background jobs are running | "are penalties and reminders still happening?" 503 when not |

`render.yaml` sets Render's health check to `/health/ready`. A new deploy then only takes
over once it can reach the database, so a wrong connection string leaves the old version running. The catch: while Neon is
down Render sees the API as unhealthy too. If that causes restarts you do not want, use `/health/live` instead.

`/health/jobs` lists `overdue-penalties`, `due-reminders`, `subscription-warnings` and `database-keep-alive`. A job turns unhealthy when its
last run failed, or when it has been silent too long (two penalty checks, or 26 hours for the other two). It stays that
way until the job next succeeds or the API restarts. Do not give this address to Render: a failed reminder run should
send you an email, not block a deploy.

**Logs.** Outside development the API writes one JSON object per line (level, message, time, and fields such as
`RequestId`, `StatusCode`, `Elapsed`), so Render's log search and any log service can filter by field. Every response
carries an `X-Request-Id` header, error responses also carry `requestId`, and the client appends it as a reference to
server error messages. Search the logs for that id to see everything one request did. The line for a signed-in
request also has `UserId`, the account's id (never a name or email address), so you can follow one person's problem. A
health address is only logged when it answers 500 or above. Locally the log stays plain text.

To keep logs longer than Render does, add a **Log Stream** under the account settings that sends them to Better Stack,
Datadog or any syslog endpoint.

**Uptime alerts.** Use a free monitor such as [UptimeRobot](https://uptimerobot.com) or [Better Stack](https://betterstack.com):

1. Add an **HTTP(s)** monitor for `https://YOUR-SERVICE.onrender.com/health/ready`.
2. Check every 5 minutes, expect status 200, and optionally require the word `Healthy` in the response.
3. Add your email as an alert contact, so you hear when it goes down and when it comes back.
4. Add a second monitor the same way for `https://YOUR-SERVICE.onrender.com/health/jobs`.

A 5-minute check keeps the free API awake (it normally sleeps after 15 idle minutes) and, through `/health/ready`, the
database too, which uses Neon's free compute allowance. To avoid that, monitor `/health/live` and accept that a
database outage then goes unnoticed.

**Errors in Sentry.** [Sentry](https://sentry.io)'s free plan emails you about new errors. The API and the website
report separately, so make one project for each and copy each project's DSN:

| Project type | Set on Render | Reports |
| --- | --- | --- |
| **ASP.NET Core** | `Sentry__Dsn` | Unexpected server errors, including failed emails, reminders, penalty checks and audit writes |
| **React** | `VITE_SENTRY_DSN` | Pages that crash in someone's browser. Redeploy after setting it |

With no DSN nothing is sent. Only errors nobody expected are reported. Failures the API answers on purpose (a broken
rule, two people changing the same record, a duplicate, a client that hung up) are dropped, and so are the website's
failed requests. Query strings are removed from addresses, because they can carry an access or password reset token,
email addresses in error messages are blanked out, and no user details are sent. Server events are tagged with the
deploy's commit.

## Free plan limits

- **Sleep:** the API stops after 15 idle minutes and takes about a minute to wake. The first request may fail; reload.
  Overdue penalties and reminders only run while it is awake.
- **Penalty checks:** the overdue check queries the database. Every 60 seconds (the default) keeps Neon from pausing
  and uses up its free compute allowance. At `21600`, penalties shown can be up to six hours old.
- **Keeping the database awake:** `DatabaseKeepAlive__Seconds` (`240` in `render.yaml`) stops Neon from pausing while
  the API is awake. Neon Free includes 100 CU-hours a month, about 400 hours at its smallest size, so a database awake
  all month (about 730 hours) is stopped by Neon around day 17 until the next month. Set it to `0` to let the database
  pause, or use a paid Neon plan.
- **News images:** they are saved in `/app/Uploads` and are lost on restart or redeploy. To keep them, use a paid
  instance with a persistent disk mounted there, and check that an upload succeeds afterwards.
- **Email:** free services block ports 25, 465 and 587. Use a provider that accepts another port, such as 2525.
- **Hours:** 750 free instance hours a month for the whole workspace. A service kept awake all month uses about 730.

## Hosting the website on Vercel instead

[`librarymanagementsystem.client/vercel.json`](librarymanagementsystem.client/vercel.json) still supports it: set the
Render address in that file, import the repository into Vercel with **Root Directory**
`librarymanagementsystem.client`, add the `VITE_FIREBASE_*` values there, and point `PasswordReset__ClientUrl` at the
Vercel address. Count the extra proxy in step 5. Vercel's Hobby plan is for non-commercial use only.
