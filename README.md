# Alexandria: Library Management System

A web app for running a library: readers search the catalogue, find books on an interactive 3D map, reserve and borrow
them, and book study tables and rooms. Staff manage the collection, the building and the people.

## Features

**Readers**

- Browse and reserve books, and follow current loans, returns and penalties
- Find books, tables and rooms on a 3D map of the library
- Request study tables and rooms
- Announcements, news and due-date reminders
- Sign in with a password or with Google, reset a forgotten password, and sign out other devices

**Staff** (librarians and administrators)

- Approve reservations and returns, with a calendar of room bookings
- Manage books, authors, genres and languages, and export the book list as CSV or PDF
- Set up floors, shelves, rows, sections, reading rooms and tables
- Publish announcements and news, and keep time cards

**Administrators**

- Manage users and roles, and read the audit log

Overdue penalties update live. Only accounts with the **Student** or **Visitor** role can borrow books.

## Built with

| Part | Technology |
| --- | --- |
| API | ASP.NET Core (.NET 10), Entity Framework Core, ASP.NET Identity, JWT, SignalR, Serilog |
| Database | SQL Server |
| Client | React 19, TypeScript, Vite, Tailwind CSS with daisyUI, TanStack Query, React Three Fiber |
| Tests | xUnit |

## Run it locally

You need the .NET 10 SDK, Node.js 22, SQL Server, and the Entity Framework tool
(`dotnet tool install --global dotnet-ef`). Run these from the repository folder.

1. In `LibraryManagementSystem.Server/appsettings.Development.json`, point `DefaultConnection` at your SQL Server.
2. Set a signing key for sign-in tokens, any random text of at least 32 characters:

```powershell
dotnet user-secrets set "Jwt:SigningKey" "REPLACE-WITH-AT-LEAST-32-RANDOM-CHARACTERS" --project LibraryManagementSystem.Server
```

3. Create the database:

```powershell
dotnet ef database update --project LibraryManagementSystem.Server
```

4. Install the client's packages and trust the development certificate:

```powershell
npm install --prefix librarymanagementsystem.client
```

```powershell
dotnet dev-certs https --trust
```

5. Start the API and the client, each in its own terminal:

```powershell
dotnet run --project LibraryManagementSystem.Server --launch-profile https
```

```powershell
npm run dev --prefix librarymanagementsystem.client
```

6. Open <https://localhost:64038>.

In development the API adds sample books, reading rooms and tables when it starts.

### First administrator

Register an account with the user name in `Seed:AdministratorUserName` (`demo` in the development settings), then
restart the API. That account becomes an administrator and can give roles to others.

### Optional

- **Google sign-in:** copy `librarymanagementsystem.client/.env.example` to `.env`, fill it in from your Firebase
  project, and set the same project id with `Firebase:ProjectId` (user secrets).
- **Email:** set the `Email` values (user secrets) to send mail. Without them, development messages, including
  password reset links, are written to the API's log.

## Tests

Stop the API first, then:

```powershell
dotnet test LibraryManagementSystem.Server.Tests
```

The database concurrency tests are skipped unless `LMS_TEST_SQLSERVER` holds a SQL Server connection string without a
database name.

For the client, `npm run build` type-checks and builds, and `npm run lint` lints.

## Deployment

The client can be hosted on Vercel and the API on Render, with SQL Server elsewhere. See [DEPLOY.md](DEPLOY.md).

## Layout

| Folder | Contents |
| --- | --- |
| `LibraryManagementSystem.Server` | The API: controllers, services, models, migrations |
| `LibraryManagementSystem.Server.Tests` | Server tests |
| `librarymanagementsystem.client` | The React app |
